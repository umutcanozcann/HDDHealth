using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace DiskSaglik;

/// <summary>Sistem tepsisi uygulaması: durumu gösterir, olay günlüğünü izler, bildirim verir.</summary>
sealed class Tepsi : ApplicationContext
{
    readonly NotifyIcon _ikon;
    readonly ContextMenuStrip _menu = new();
    readonly System.Windows.Forms.Timer _zamanlayici = new() { Interval = 5000 };
    readonly Ayarlar _ayar = Ayarlar.Yukle();
    readonly OlayIzleyici _olay = new();
    readonly Icon[] _ikonlar; // 0 gri, 1 yeşil, 2 sarı, 3 kırmızı
    readonly Dictionary<string, DateTime> _sonBalon = new();

    TepsiDurumu _td;
    DurumDosyasi? _durum;
    DateTime _durumYazimi = DateTime.MinValue;
    OlayIzleyici.Ozet? _ozet;
    DateTime _sonOlayTarama = DateTime.MinValue, _sonOzet = DateTime.MinValue, _sonTetik = DateTime.MinValue, _gorevSorgu = DateTime.MinValue;
    bool _olayMesgul, _ozetMesgul, _gorevVar;
    string _sonOlayHata = "";
    DurumFormu? _form;

    public Tepsi()
    {
        Yollar.Hazirla();
        int ikonBoy = Math.Max(16, SystemInformation.SmallIconSize.Width);
        _ikonlar = Enumerable.Range(-1, 4).Select(s => Tema.Ikon(s, ikonBoy)).ToArray();
        _menu.Renderer = new MenuCizici();
        _menu.Font = Tema.Normal;
        _menu.ImageScalingSize = new Size(14, 14);
        _td = Json.Oku<TepsiDurumu>(Yollar.TepsiDosyasi) ?? new TepsiDurumu();
        if (_td.SonOlayKaydi < 0)
        {
            // İlk çalışma: geçmiş kayıtlar uyarı doğurmasın; yer imi bugünkü son kayıt.
            try { _td.SonOlayKaydi = OlayIzleyici.SonKayitNo(); } catch { _td.SonOlayKaydi = 0; }
            var d = Json.Oku<DurumDosyasi>(Yollar.DurumDosyasi);
            // Eski SMART uyarıları ilk açılışta yeniden bildirilmesin (son 24 saattekiler hariç)
            if (d != null) _td.SonBildirilenSmartNo = d.Uyarilar.Where(u => u.Zaman < DateTime.Now.AddHours(-24)).Select(u => u.No).DefaultIfEmpty(0).Max();
            TepsiKaydet();
        }

        _ikon = new NotifyIcon { Icon = _ikonlar[0], Text = "DiskSaglik: başlıyor", ContextMenuStrip = _menu, Visible = true };
        _ikon.DoubleClick += (_, _) => FormuAc();
        _ikon.BalloonTipClicked += (_, _) => FormuAc();
        _menu.Opening += (_, _) => MenuKur();
        _zamanlayici.Tick += async (_, _) => await Tik();
        _zamanlayici.Start();
        Gunluk.Yaz("tepsi", $"başladı (yönetici={Yetki.Yonetici()})");
        MenuKur();
        _ = Tik();
    }

    // ---------------- döngü ----------------

    async Task Tik()
    {
        try
        {
            DurumOku();
            var simdi = DateTime.Now;

            if (!_olayMesgul && (simdi - _sonOlayTarama).TotalSeconds >= _ayar.OlayTaramaSaniye)
            {
                _olayMesgul = true;
                _sonOlayTarama = simdi;
                try
                {
                    var balon = await Task.Run(OlayTara);
                    if (balon.Count > 0) { Bildir("Olay günlüğü", balon); _form?.Yenile(); }
                }
                finally { _olayMesgul = false; }
            }
            if (!_ozetMesgul && (simdi - _sonOzet).TotalMinutes >= 60)
            {
                _ozetMesgul = true;
                _sonOzet = simdi;
                try { _ozet = await Task.Run(() => _olay.OzetCikar(_ayar.CokmeOzetGun, HarfCoz)); _form?.Yenile(); }
                catch (Exception ex) { Gunluk.Yaz("tepsi", "özet hatası: " + ex.Message); }
                finally { _ozetMesgul = false; }
            }
            OlcumGerekirseBaslat(simdi);
            Guncelle();
        }
        catch (Exception ex) { Gunluk.Yaz("tepsi", "döngü hatası: " + ex); }
    }

    void DurumOku()
    {
        try
        {
            if (!File.Exists(Yollar.DurumDosyasi)) return;
            var t = File.GetLastWriteTimeUtc(Yollar.DurumDosyasi);
            if (t == _durumYazimi) return;
            var d = Json.Oku<DurumDosyasi>(Yollar.DurumDosyasi);
            if (d == null) return;
            _durum = d;
            _durumYazimi = t;
            if (d.SonUyariNo < _td.SonBildirilenSmartNo)
            {
                // durum.json yeniden oluşmuş (silinmiş/bozulmuş): numaralar baştan başladı, sayaçları sıfırla
                Gunluk.Yaz("tepsi", $"durum.json uyarı numarası geriledi ({_td.SonBildirilenSmartNo} → {d.SonUyariNo}); sayaçlar sıfırlandı");
                _td.SonBildirilenSmartNo = 0;
                _td.OnaylananSmartNo = 0;
            }
            var yeni = d.Uyarilar.Where(u => u.No > _td.SonBildirilenSmartNo).ToList();
            if (yeni.Count > 0)
            {
                _td.SonBildirilenSmartNo = yeni.Max(u => u.No);
                TepsiKaydet();
                Bildir("SMART", yeni);
            }
            _form?.Yenile();
        }
        catch (Exception ex) { Gunluk.Yaz("tepsi", "durum okunamadı: " + ex.Message); }
    }

    List<Uyari> OlayTara()
    {
        var balon = new List<Uyari>();
        try
        {
            var olaylar = _olay.Yeniler(_td.SonOlayKaydi, HarfCoz, out var son);
            _sonOlayHata = "";
            if (son == _td.SonOlayKaydi) return balon;
            _td.SonOlayKaydi = son;
            if (olaylar.Count > 0)
            {
                Gunluk.TsvEkle(Yollar.OlayGecmisi, "zaman\tkayit\tsaglayici\tid\tseviye\thedef\tmesaj",
                    olaylar.Select(o => string.Join("\t", o.Zaman.ToString("yyyy-MM-dd HH:mm:ss"), o.Kayit, o.Saglayici, o.Id,
                        Seviyeler.Ad(o.Seviye), o.Hedef, Kisalt(o.Mesaj.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '), 400))));
                var yeni = new List<Uyari>();
                foreach (var g in olaylar.GroupBy(o => (o.Saglayici, o.Id, o.Hedef)))
                {
                    var ilk = g.First();
                    var u = new Uyari
                    {
                        No = ++_td.SonOlayUyariNo,
                        Zaman = g.Max(o => o.Zaman),
                        Kaynak = "Olay",
                        Disk = string.IsNullOrEmpty(g.Key.Hedef) ? "-" : g.Key.Hedef,
                        Seviye = g.Max(o => o.Seviye),
                        Metin = $"{OlayIzleyici.Aciklama(g.Key.Saglayici, g.Key.Id)} ({g.Key.Saglayici} {g.Key.Id}) ×{g.Count()}",
                    };
                    _td.OlayUyarilari.Add(u);
                    yeni.Add(u);
                    Gunluk.Yaz("olay", $"[{Seviyeler.Ad(u.Seviye)}] {u.Disk}: {u.Metin}");
                }
                if (_td.OlayUyarilari.Count > 300) _td.OlayUyarilari.RemoveRange(0, _td.OlayUyarilari.Count - 300);
                // Aynı grup 30 dakikada bir kez balon gösterir (kayıt yine tutulur)
                balon = yeni.Where(u =>
                {
                    var k = u.Disk + "|" + u.Metin.Split('×')[0];
                    // Aynı grup: KRİTİK 30 dakikada, DİKKAT 6 saatte bir balon (kayıt her seferinde tutulur)
                    if (_sonBalon.TryGetValue(k, out var t) && (DateTime.Now - t).TotalMinutes < (u.Seviye >= 2 ? 30 : 360)) return false;
                    _sonBalon[k] = DateTime.Now;
                    return true;
                }).ToList();
                if (yeni.Any(u => u.Metin.Contains("bugcheck") || u.Metin.Contains("Kernel-Power"))) _sonOzet = DateTime.MinValue;
            }
            TepsiKaydet();
        }
        catch (Exception ex)
        {
            _sonOlayHata = ex.Message;
            Gunluk.Yaz("tepsi", "olay günlüğü okunamadı: " + ex.Message);
        }
        return balon;
    }

    void OlcumGerekirseBaslat(DateTime simdi)
    {
        if ((simdi - _gorevSorgu).TotalMinutes >= 10)
        {
            _gorevSorgu = simdi;
            _gorevVar = Komut("schtasks.exe", $"/query /tn \"{_ayar.GorevAdi}\"") == 0;
        }
        var son = _durum?.SonOlcum;
        bool bayat = son == null || (simdi - son.Value).TotalMinutes > _ayar.AralikDakika + 5;
        if (!bayat || (simdi - _sonTetik).TotalMinutes < _ayar.AralikDakika) return;
        _sonTetik = simdi;
        OlcumTetikle(otomatik: true);
    }

    void OlcumTetikle(bool otomatik)
    {
        if (_gorevVar && Komut("schtasks.exe", $"/run /tn \"{_ayar.GorevAdi}\"") == 0)
        {
            Gunluk.Yaz("tepsi", (otomatik ? "ölçüm bayat, " : "") + "yönetici görevi tetiklendi");
            return;
        }
        if (Yollar.Kurulu)
        {
            // Kurulu kipte ölçüm klasörüne yalnız SYSTEM yazar; görev yoksa yetkisiz ölçüm yapılamaz.
            Gunluk.Yaz("tepsi", "ölçüm görevi bulunamadı veya başlatılamadı (" + _ayar.GorevAdi + "); programı yeniden kurun");
            return;
        }
        // Görev yoksa: yetkisiz ölçüm (NVMe gibi erişilebilen diskler; USB/SATA "yetki yok" kalır)
        try
        {
            Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--olc") { UseShellExecute = false, CreateNoWindow = true });
            Gunluk.Yaz("tepsi", "yönetici görevi yok; yetkisiz ölçüm başlatıldı");
        }
        catch (Exception ex) { Gunluk.Yaz("tepsi", "ölçüm başlatılamadı: " + ex.Message); }
    }

    static int Komut(string exe, string arg)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, arg) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { } return -1; }
            return p.ExitCode;
        }
        catch { return -1; }
    }

    // ---------------- gösterim ----------------

    string? HarfCoz(char h)
    {
        var d = _durum?.Diskler.Values.FirstOrDefault(x => x.Harfler.Split(' ').Contains(h + ":"));
        return d == null ? null : $"{d.Model} ({d.Seri})";
    }

    IEnumerable<DiskDurum> BagliDiskler => _durum?.Diskler.Values.Where(d => d.SonDurum != "bağlı değil") ?? Enumerable.Empty<DiskDurum>();

    int GenelSeviye()
    {
        int s = -1;
        foreach (var d in BagliDiskler)
            if (d.SonDurum is "ölçüldü" or "uykuda" && d.Seviye > s) s = d.Seviye;
            else if (d.SonDurum is "okunamadı" or "zaman aşımı") s = Math.Max(s, 1);
        foreach (var u in _durum?.Uyarilar.Where(u => u.No > _td.OnaylananSmartNo) ?? Enumerable.Empty<Uyari>())
            s = Math.Max(s, u.Seviye);
        foreach (var u in _td.OlayUyarilari.Where(u => u.No > _td.OnaylananOlayNo))
            s = Math.Max(s, u.Seviye);
        return s;
    }

    int Onaysiz => (_durum?.Uyarilar.Count(u => u.No > _td.OnaylananSmartNo) ?? 0) + _td.OlayUyarilari.Count(u => u.No > _td.OnaylananOlayNo);

    void Guncelle()
    {
        int s = GenelSeviye();
        _ikon.Icon = _ikonlar[s + 1];
        int yetkisiz = BagliDiskler.Count(d => d.SonDurum == "yetki yok");
        var metin = $"DiskSaglik: {Seviyeler.Ad(s)}";
        if (_durum?.SonOlcum is DateTime z) metin += $" · {z:HH:mm}";
        if (Onaysiz > 0) metin += $" · {Onaysiz} uyarı";
        if (yetkisiz > 0) metin += $" · {yetkisiz} disk yetkisiz";
        _ikon.Text = metin.Length > 127 ? metin[..127] : metin;
    }

    void MenuKur()
    {
        _menu.SuspendLayout();
        _menu.Items.Clear();
        int s = GenelSeviye();
        var bas = new ToolStripMenuItem($"DiskSaglik — {Seviyeler.Ad(s)}") { Enabled = false, Font = new Font(_menu.Font, FontStyle.Bold) };
        _menu.Items.Add(bas);
        _menu.Items.Add(new ToolStripSeparator());

        if (_durum == null || _durum.Diskler.Count == 0)
            _menu.Items.Add(new ToolStripMenuItem("Henüz SMART ölçümü yok") { Enabled = false });
        else
            foreach (var d in Rapor.Sirala(_durum.Diskler.Values))
            {
                if (d.SonDurum == "bağlı değil" && d.SonGorulme < DateTime.Now.AddDays(-7)) continue;
                int sv = d.SonDurum switch { "ölçüldü" or "uykuda" => d.Seviye, "okunamadı" or "zaman aşımı" => 1, _ => -1 };
                var ad = $"{(string.IsNullOrEmpty(d.Harfler) ? "—" : d.Harfler)}  {d.Model}";
                var it = new ToolStripMenuItem($"{ad} — {Rapor.DurumMetni(d)}") { Image = Tema.Nokta(sv, 14) };
                it.Click += (_, _) => FormuAc();
                _menu.Items.Add(it);
            }

        _menu.Items.Add(new ToolStripSeparator());
        var olcum = _durum?.SonOlcum is DateTime z ? $"Son SMART kontrolü: {z:dd.MM HH:mm}" + (_durum.Yetkili ? "" : " (yönetici hakkı YOK)") : "Son SMART kontrolü: —";
        _menu.Items.Add(new ToolStripMenuItem(olcum) { Enabled = false });
        if (!_gorevVar) _menu.Items.Add(new ToolStripMenuItem("Yönetici ölçüm görevi kurulu değil (BENIOKU)") { Enabled = false });
        var olayMetin = $"Olay günlüğü: son tarama {_sonOlayTarama:HH:mm:ss}" + (_sonOlayHata != "" ? " (HATA)" : "") +
                        $" · onaysız uyarı {Onaysiz}";
        _menu.Items.Add(new ToolStripMenuItem(olayMetin) { Enabled = false });
        if (_ozet != null)
        {
            var son = _ozet.SonBugcheckler.FirstOrDefault();
            var c = $"Son {_ozet.Gun} gün: {_ozet.Bugcheck} mavi ekran · {_ozet.BeklenmedikKapanma} beklenmedik kapanma";
            if (son.Kod != null) c += $" · son {son.Kod} ({son.Zaman:dd.MM HH:mm})";
            _menu.Items.Add(new ToolStripMenuItem(c) { Enabled = false });
        }
        _menu.Items.Add(new ToolStripSeparator());

        var form = new ToolStripMenuItem("Durum penceresi…") { Font = new Font(_menu.Font, FontStyle.Bold) };
        form.Click += (_, _) => FormuAc();
        _menu.Items.Add(form);
        _menu.Items.Add("Şimdi kontrol et", null, (_, _) =>
        {
            _sonTetik = DateTime.Now;
            _gorevVar = Komut("schtasks.exe", $"/query /tn \"{_ayar.GorevAdi}\"") == 0;
            OlcumTetikle(otomatik: false);
            _sonOlayTarama = DateTime.MinValue;
            _ikon.ShowBalloonTip(3000, "DiskSaglik", "SMART kontrolü başlatıldı; sonuç birkaç saniye içinde menüde görünür.", ToolTipIcon.Info);
        });
        var onay = new ToolStripMenuItem($"Uyarıları onayla ({Onaysiz})") { Enabled = Onaysiz > 0 };
        onay.Click += (_, _) => Onayla();
        _menu.Items.Add(onay);
        _menu.Items.Add("Geçmişi aç (gecmis.tsv)", null, (_, _) => GecmisiAc(Yollar.Gecmis));
        _menu.Items.Add("Olay kayıtlarını aç (olaylar.tsv)", null, (_, _) => GecmisiAc(Yollar.OlayGecmisi));
        _menu.Items.Add("Bugünün günlüğünü aç", null, (_, _) =>
            Ac("notepad.exe", Path.Combine(Yollar.GunlukKlasoru, DateTime.Now.ToString("yyyy-MM-dd") + ".log")));
        _menu.Items.Add("Veri klasörünü aç", null, (_, _) => Ac("explorer.exe", Yollar.Veri));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Çıkış", null, (_, _) => Cik());
        _menu.ResumeLayout();
    }

    void Onayla()
    {
        if (_durum != null) _td.OnaylananSmartNo = _durum.SonUyariNo;
        _td.OnaylananOlayNo = _td.SonOlayUyariNo;
        TepsiKaydet();
        Gunluk.Yaz("tepsi", "uyarılar onaylandı");
        Guncelle();
        _form?.Yenile();
    }

    void Bildir(string kaynak, List<Uyari> uyarilar)
    {
        int s = uyarilar.Max(u => u.Seviye);
        var baslik = $"DiskSaglik — {Seviyeler.Ad(s)} ({kaynak})";
        var satirlar = uyarilar.OrderByDescending(u => u.Seviye).Take(3).Select(u => $"{u.Disk}: {u.Metin}").ToList();
        if (uyarilar.Count > 3) satirlar.Add($"… ve {uyarilar.Count - 3} uyarı daha");
        var metin = string.Join("\n", satirlar);
        Gunluk.Yaz("bildirim", $"{baslik}: {metin.Replace("\n", " | ")}");
        _ikon.ShowBalloonTip(15000, baslik.Length > 63 ? baslik[..63] : baslik, metin.Length > 255 ? metin[..254] + "…" : metin,
            s >= 2 ? ToolTipIcon.Error : ToolTipIcon.Warning);
        Guncelle();
    }

    void FormuAc()
    {
        if (_form == null || _form.IsDisposed)
            _form = new DurumFormu(() => new PencereVerisi(_durum, _td, _ozet, _gorevVar, GenelSeviye()), Onayla,
                () => { _sonTetik = DateTime.Now; OlcumTetikle(false); _sonOlayTarama = DateTime.MinValue; }, Tema.Ikon(0, 32));
        _form.Show();
        _form.WindowState = FormWindowState.Normal;
        _form.Activate();
        _form.Yenile();
    }

    static void GecmisiAc(string yol)
    {
        if (!File.Exists(yol)) { MessageBox.Show("Henüz kayıt yok:\n" + yol, "DiskSaglik"); return; }
        // Excel dosyayı kilitlemesin diye geçici kopya açılır; asıl dosyaya ölçümler yazmaya devam eder.
        var kopya = Path.Combine(Path.GetTempPath(), $"DiskSaglik_{Path.GetFileNameWithoutExtension(yol)}_{DateTime.Now:yyyyMMdd_HHmmss}.tsv");
        File.Copy(yol, kopya, true);
        try { Process.Start(new ProcessStartInfo(kopya) { UseShellExecute = true }); }
        catch { Ac("notepad.exe", kopya); }
    }

    static void Ac(string exe, string arg)
    {
        try { Process.Start(new ProcessStartInfo(exe, "\"" + arg + "\"") { UseShellExecute = true }); } catch { }
    }

    void TepsiKaydet()
    {
        try { lock (_td) Json.Yaz(Yollar.TepsiDosyasi, _td); } catch (Exception ex) { Gunluk.Yaz("tepsi", "tepsi.json yazılamadı: " + ex.Message); }
    }

    void Cik()
    {
        Gunluk.Yaz("tepsi", "kullanıcı çıkış yaptı");
        _zamanlayici.Stop();
        _ikon.Visible = false;
        _ikon.Dispose();
        _form?.Close();
        ExitThread();
    }

    static string Kisalt(string s, int n) => s.Length <= n ? s : s[..n] + "…";
}
