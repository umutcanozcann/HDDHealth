using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace DiskSaglik;

/// <summary>
/// SMART ölçümü (DiskSaglik.exe --olc). Görev zamanlayıcıdaki "en yüksek ayrıcalık" görevinden
/// çalışır; yönetici hakkı yoksa yalnız erişebildiği diskleri okur, ötekileri "yetki yok" diye işaretler.
/// Disklere yalnız smartctl okuma komutları gider; -n standby ile uyuyan disk uyandırılmaz.
/// </summary>
static class Olcum
{
    const int UykuKodu = 99;

    static readonly (string Anahtar, int Id, string Ad)[] AtaOznitelik =
    {
        ("a5", 5, "Yeniden atanmış sektör (5)"),
        ("a187", 187, "Bildirilen düzeltilemeyen hata (187)"),
        ("a188", 188, "Komut zaman aşımı (188)"),
        ("a197", 197, "Bekleyen sektör (197)"),
        ("a198", 198, "Çevrimdışı düzeltilemeyen sektör (198)"),
        ("a199", 199, "UDMA CRC hatası (199, kablo/USB köprüsü)"),
        // Yalnız gösterim (uyarı doğurmaz): motor/kafa sayaçları
        ("a4", 4, "Motor durdurma/başlatma (4)"),
        ("a192", 192, "Güç kesilmesinde acil park (192)"),
        ("a193", 193, "Kafa park/yükleme döngüsü (193)"),
    };

    /// <summary>Artışı uyarı doğuran değerler ve uyarı seviyesi.</summary>
    static readonly Dictionary<string, (int Seviye, string Ad)> ArtisKurali = new()
    {
        ["a5"] = (2, "Yeniden atanmış sektör (5)"),
        ["a187"] = (2, "Bildirilen düzeltilemeyen hata (187)"),
        ["a197"] = (2, "Bekleyen sektör (197)"),
        ["a198"] = (2, "Çevrimdışı düzeltilemeyen sektör (198)"),
        ["a188"] = (1, "Komut zaman aşımı (188)"),
        ["a199"] = (1, "UDMA CRC hatası (199, kablo/USB köprüsü)"),
        ["nvme_medya"] = (2, "NVMe ortam/veri bütünlüğü hatası"),
        ["scsi_kusur"] = (2, "SCSI büyüyen kusur listesi"),
    };

    public const string TsvBaslik = "zaman\tanahtar\tharfler\tmodel\tseri\taygit\ttur\tdurum\tseviye\tsaglik\tsicaklik\ta5\ta187\ta188\ta197\ta198\ta199\tnvme_kritik\tnvme_medya\tnvme_asinma\tnvme_yedek\tscsi_kusur\tguc_acik_saat\tnedenler";

    public static int Calistir()
    {
        Yollar.Hazirla();
        FileStream kilit;
        try { kilit = new FileStream(Yollar.OlcumKilidi, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { Gunluk.Yaz("olcum", "başka bir ölçüm sürüyor, çıkılıyor"); return 0; }
        catch (UnauthorizedAccessException ex) { Gunluk.Yaz("olcum", "kilit dosyası açılamadı: " + ex.Message); return 3; }

        using (kilit)
        {
            try { return Olc(); }
            catch (Exception ex) { Gunluk.Yaz("olcum", "HATA: " + ex); return 1; }
        }
    }

    static int Olc()
    {
        var sw = Stopwatch.StartNew();
        var ayar = Ayarlar.Yukle();
        bool yetkili = Yetki.Yonetici();
        var durum = Json.Oku<DurumDosyasi>(Yollar.DurumDosyasi) ?? new DurumDosyasi();
        var simdi = DateTime.Now;
        Gunluk.Yaz("olcum", $"ölçüm başladı (yönetici={yetkili})");

        if (!File.Exists(ayar.SmartctlTamYol))
        {
            Gunluk.Yaz("olcum", "smartctl bulunamadı: " + ayar.SmartctlTamYol);
            return 2;
        }

        var (_, taramaCikti, _) = Smartctl(ayar, "--scan -j");
        var tarama = JsonNode.Parse(taramaCikti);
        var surum = tarama?["smartctl"]?["version"]?.AsArray();
        if (surum != null) durum.SmartctlSurum = string.Join(".", surum.Select(x => x?.ToString()));

        var harfler = DiskBilgi.Harfler();
        var gorulen = new HashSet<string>();
        var tsv = new List<string>();

        foreach (var aygit in tarama?["devices"]?.AsArray() ?? new JsonArray())
        {
            var ad = aygit?["name"]?.GetValue<string>() ?? "";
            var taramaTuru = aygit?["type"]?.GetValue<string>() ?? "";
            int no = FizikselNo(ad);
            var kim = no >= 0 ? DiskBilgi.Oku(no, harfler) : null;

            string anahtar = kim != null ? $"{kim.Urun}|{kim.Seri}|{kim.Boyut}" : ad;
            if (gorulen.Contains(anahtar)) anahtar += "#" + no; // aynı seri/boyutlu iki çubuk (ör. seri "0")
            gorulen.Add(anahtar);

            if (!durum.Diskler.TryGetValue(anahtar, out var ds))
                durum.Diskler[anahtar] = ds = new DiskDurum { Anahtar = anahtar };

            ds.Aygit = ad;
            ds.FizikselNo = no;
            ds.SonGorulme = simdi;
            if (kim != null)
            {
                ds.Harfler = kim.Harfler;
                ds.Veriyolu = kim.Veriyolu;
                ds.Cikarilabilir = kim.Cikarilabilir;
                ds.Boyut = kim.Boyut;
                if (string.IsNullOrWhiteSpace(ds.Model)) ds.Model = (kim.Uretici + " " + kim.Urun).Trim();
                if (string.IsNullOrWhiteSpace(ds.Seri)) ds.Seri = kim.Seri;
                if (kim.ArayaGecmeCezasi == false) ds.Ssd = true; // SSD/flash: uyku denetimi gereksiz
            }

            DiskOlc(ayar, durum, ds, taramaTuru, simdi);
            ds.Seri = new string(ds.Seri.Where(c => c >= ' ' && c != '\u007f').ToArray()).Trim();
            ds.Model = new string(ds.Model.Where(c => c >= ' ' && c != '\u007f').ToArray()).Trim();
            tsv.Add(TsvSatiri(ds, simdi));
        }

        foreach (var ds in durum.Diskler.Values.Where(d => !gorulen.Contains(d.Anahtar)))
            if (ds.SonDurum != "bağlı değil") { ds.SonDurum = "bağlı değil"; ds.Harfler = ""; }

        durum.SonOlcum = simdi;
        durum.Yetkili = yetkili;
        durum.OlcumSuresiMs = (int)sw.ElapsedMilliseconds;
        if (durum.Uyarilar.Count > 300) durum.Uyarilar.RemoveRange(0, durum.Uyarilar.Count - 300);
        Json.Yaz(Yollar.DurumDosyasi, durum);
        Gunluk.TsvEkle(Yollar.Gecmis, TsvBaslik, tsv);
        Gunluk.Yaz("olcum", $"ölçüm bitti: {gorulen.Count} aygıt, {sw.ElapsedMilliseconds} ms");
        return 0;
    }

    static int FizikselNo(string ad)
    {
        // /dev/sda = PhysicalDrive0, /dev/sdz = 25, /dev/sdaa = 26
        if (!ad.StartsWith("/dev/sd")) return -1;
        var k = ad.Substring(7);
        if (k.Length == 1) return k[0] - 'a';
        if (k.Length == 2) return (k[0] - 'a' + 1) * 26 + (k[1] - 'a');
        return -1;
    }

    static void DiskOlc(Ayarlar ayar, DurumDosyasi durum, DiskDurum ds, string taramaTuru, DateTime simdi)
    {
        if (ds.Destek == false && ds.SonDeneme is DateTime sd && (simdi - sd).TotalHours < ayar.DesteksizYenidenDenemeSaat)
        {
            ds.SonDurum = "desteklenmiyor";
            return;
        }

        List<string> turler;
        if (ds.Destek == true && !string.IsNullOrEmpty(ds.Tur)) turler = new() { ds.Tur };
        else if (taramaTuru is "nvme" or "sat" or "ata") turler = new() { taramaTuru };
        else if (ds.Cikarilabilir) turler = new() { "scsi" }; // flash çubuklara yalnız standart SCSI sorgusu
        else turler = new() { "sat", "sntasmedia", "sntjmicron", "sntrealtek", "scsi" };

        bool yetkiYok = false, zamanAsimi = false;
        foreach (var tur in turler)
        {
            // Döner disklerde -n standby: uyuyan disk uyandırılmaz. SSD/flash'ta gerekmez (bazı USB köprüleri yanlış "standby" bildiriyor).
            var uyku = ds.Ssd ? "" : $"-n standby,{UykuKodu} ";
            var (kod, cikti, za) = Smartctl(ayar, $"-a -j {uyku}-d {tur} {ds.Aygit}");
            if (za) { zamanAsimi = true; break; }
            if (kod == UykuKodu)
            {
                ds.SonDurum = "uykuda";
                ds.GucModu = "STANDBY";
                ds.GucModuKodu = 0;
                ds.GucModuZamani = simdi;
                if (ds.Destek != true) { ds.Tur = tur; }
                return;
            }
            JsonNode? j = null;
            try { j = JsonNode.Parse(cikti); } catch { }
            var mesajlar = string.Join(" | ", j?["smartctl"]?["messages"]?.AsArray().Select(m => m?["string"]?.ToString()) ?? Array.Empty<string>());
            if (mesajlar.Contains("Error=5") || mesajlar.Contains("Access is denied", StringComparison.OrdinalIgnoreCase))
            {
                yetkiYok = true;
                break;
            }
            if (j != null && VeriVar(j, tur))
            {
                ds.Tur = tur;
                ds.Destek = true;
                ds.SonDeneme = simdi;
                try { File.WriteAllText(Path.Combine(Yollar.HamKlasoru, DosyaAdi(ds.Anahtar) + ".json"), cikti, new UTF8Encoding(false)); } catch { }
                Isle(ayar, durum, ds, j, simdi);
                return;
            }
            Gunluk.Yaz("olcum", $"{ds.Aygit} -d {tur}: veri yok (çıkış {kod}) {Kisalt(mesajlar, 200)}");
        }

        if (yetkiYok) { ds.SonDurum = "yetki yok"; return; }
        bool dahaOnceOkundu = ds.Destek == true && ds.Degerler.Count > 0;
        if (zamanAsimi)
        {
            if (ds.SonDurum != "zaman aşımı" && dahaOnceOkundu)
                UyariEkle(durum, ds, 1, $"SMART okuması {ayar.SmartctlZamanAsimiSaniye} sn içinde yanıt vermedi (disk/USB köprüsü takılıyor olabilir)", simdi);
            ds.SonDurum = "zaman aşımı";
            Gunluk.Yaz("olcum", $"{ds.Ad}: smartctl {ayar.SmartctlZamanAsimiSaniye} sn içinde yanıt vermedi");
            return;
        }
        if (dahaOnceOkundu)
        {
            // Önceden okunabilen disk artık veri vermiyor: sessizce "desteklenmiyor"a düşürülmez, her döngüde yeniden denenir.
            if (ds.SonDurum != "okunamadı")
                UyariEkle(durum, ds, 1, "Önceden okunabilen SMART verisi artık okunamıyor", simdi);
            ds.SonDurum = "okunamadı";
            return;
        }
        ds.Destek = false;
        ds.SonDeneme = simdi;
        ds.SonDurum = "desteklenmiyor";
        ds.Seviye = -1;
        Gunluk.Yaz("olcum", $"{ds.Ad}: SMART desteklenmiyor (denenen: {string.Join(",", turler)}); {ayar.DesteksizYenidenDenemeSaat} saat sonra yeniden denenecek");
    }

    static bool VeriVar(JsonNode j, string tur)
    {
        if (j["ata_smart_attributes"]?["table"] is JsonArray t && t.Count > 0) return true;
        if (j["nvme_smart_health_information_log"] != null) return true;
        // Yalnız genel durum biti (smart_status) veren flash çubuklar desteklenmiyor sayılır.
        if (tur == "scsi" && (j["scsi_grown_defect_list"] != null || j["scsi_error_counter_log"] != null ||
                              (Sayi(j["temperature"]?["current"]) ?? 0) > 0)) return true;
        return false;
    }

    static void Isle(Ayarlar ayar, DurumDosyasi durum, DiskDurum ds, JsonNode j, DateTime simdi)
    {
        var onceki = new Dictionary<string, long>(ds.Degerler);
        var oncekiNedenler = new Dictionary<string, string>(ds.Nedenler);
        bool ilkOlcum = ds.SonOlcumZamani == null;

        var model = j["model_name"]?.ToString() ?? j["scsi_model_name"]?.ToString();
        if (!string.IsNullOrWhiteSpace(model)) ds.Model = model.Trim();
        var seri = j["serial_number"]?.ToString();
        if (!string.IsNullOrWhiteSpace(seri)) ds.Seri = seri.Trim();
        ds.Firmware = j["firmware_version"]?.ToString() ?? ds.Firmware;
        var rr = j["rotation_rate"];
        if (rr != null && long.TryParse(rr.ToString(), out var rpm)) { ds.DonmeHizi = rpm == 0 ? "SSD" : rpm + " rpm"; ds.Ssd = rpm == 0; }
        if (ds.Tur == "nvme" || ds.Tur.StartsWith("snt")) ds.Ssd = true;

        // ATA CHECK POWER MODE (-n ile okumadan ÖNCE sorgulanır; okumanın kendisi bu değeri etkilemez)
        if (!ds.Ssd && j["power_mode"] is JsonNode pm)
        {
            ds.GucModu = pm["name"]?.ToString() ?? "";
            ds.GucModuKodu = (int?)Sayi(pm["ata_value"]);
            ds.GucModuZamani = simdi;
        }
        else if (ds.Ssd) { ds.GucModu = ""; ds.GucModuKodu = null; ds.GucModuZamani = null; }

        ds.SaglikGecti = j["smart_status"]?["passed"]?.GetValue<bool>();
        ds.Sicaklik = Sayi(j["temperature"]?["current"]) is long tc && tc > 0 ? (int)tc : null; // 0 = aygıt bildirmiyor
        ds.GucAcikSaat = Sayi(j["power_on_time"]?["hours"]);

        var yeni = new Dictionary<string, long>();
        var nedenler = new Dictionary<string, (int Seviye, string Metin)>();

        if (ds.SaglikGecti == false) nedenler["saglik"] = (2, "SMART genel sağlık testi BAŞARISIZ");

        if (j["ata_smart_attributes"]?["table"] is JsonArray tablo)
        {
            foreach (var a in tablo)
            {
                if (a == null) continue;
                int id = (int)(Sayi(a["id"]) ?? -1);
                long? ham = Sayi(a["raw"]?["value"]);
                var oz = AtaOznitelik.FirstOrDefault(x => x.Id == id);
                if (oz.Anahtar != null && ham != null)
                {
                    // 188 ve 187 gibi bazı ham değerler birden çok sayacı paketler; alt 32 bit sayaçtır.
                    long v = id is 188 or 187 or 199 ? ham.Value & 0xFFFFFFFF : ham.Value;
                    yeni[oz.Anahtar] = v;
                }
                var basarisiz = a["when_failed"]?.ToString();
                if (!string.IsNullOrEmpty(basarisiz))
                    nedenler["esik" + id] = (2, $"Öznitelik {id} ({a["name"]}) eşiğin altına düştü ({basarisiz})");
            }
            foreach (var k in new[] { "a5", "a187", "a197", "a198" })
                if (yeni.TryGetValue(k, out var v) && v > 0)
                    nedenler[k] = (1, $"{ArtisKurali[k].Ad}: {v}");
        }

        if (j["nvme_smart_health_information_log"] is JsonNode n)
        {
            long kw = Sayi(n["critical_warning"]) ?? 0;
            yeni["nvme_kritik"] = kw;
            if (Sayi(n["media_errors"]) is long me) yeni["nvme_medya"] = me;
            if (Sayi(n["percentage_used"]) is long pu) yeni["nvme_asinma"] = pu;
            if (Sayi(n["available_spare"]) is long sp) yeni["nvme_yedek"] = sp;
            if (Sayi(n["unsafe_shutdowns"]) is long us) yeni["nvme_guvensiz_kapanma"] = us;
            long esik = Sayi(n["available_spare_threshold"]) ?? 0;
            ds.GucAcikSaat ??= Sayi(n["power_on_hours"]);

            if (kw != 0) nedenler["nvme_kritik"] = (2, $"NVMe kritik uyarı bayrağı: 0x{kw:X2}");
            if (yeni.TryGetValue("nvme_medya", out var m) && m > 0) nedenler["nvme_medya"] = (1, $"NVMe ortam hatası: {m}");
            if (yeni.TryGetValue("nvme_asinma", out var y))
            {
                if (y >= 100) nedenler["nvme_asinma"] = (2, $"NVMe ömür kullanımı %{y}");
                else if (y >= ayar.NvmeAsinmaDikkatYuzde) nedenler["nvme_asinma"] = (1, $"NVMe ömür kullanımı %{y}");
            }
            if (yeni.TryGetValue("nvme_yedek", out var s) && esik > 0 && s < esik)
                nedenler["nvme_yedek"] = (2, $"NVMe yedek alan %{s} (eşik %{esik})");
        }

        if (Sayi(j["scsi_grown_defect_list"]) is long gd)
        {
            yeni["scsi_kusur"] = gd;
            if (gd > 0) nedenler["scsi_kusur"] = (1, $"SCSI büyüyen kusur listesi: {gd}");
        }

        if (ds.Sicaklik is int t)
        {
            int dikkat = ds.Ssd ? ayar.SsdSicaklikDikkat : ayar.HddSicaklikDikkat;
            int kritik = ds.Ssd ? ayar.SsdSicaklikKritik : ayar.HddSicaklikKritik;
            if (t >= kritik) nedenler["sicaklik"] = (2, $"Sıcaklık {t}°C (kritik eşik {kritik}°C)");
            else if (t >= dikkat) nedenler["sicaklik"] = (1, $"Sıcaklık {t}°C (dikkat eşiği {dikkat}°C)");
        }

        // --- uyarılar: artış + yeni ortaya çıkan neden ---
        var artanlar = new HashSet<string>();
        if (!ilkOlcum)
        {
            foreach (var (k, kural) in ArtisKurali)
            {
                if (yeni.TryGetValue(k, out var v) && onceki.TryGetValue(k, out var o) && v > o)
                {
                    UyariEkle(durum, ds, kural.Seviye, $"{kural.Ad} arttı: {o} → {v}", simdi);
                    artanlar.Add(k);
                }
            }
            if (yeni.TryGetValue("a197", out var p) && onceki.TryGetValue("a197", out var po) && p < po)
                Gunluk.Yaz("olcum", $"{ds.Ad}: bekleyen sektör azaldı {po} → {p} (yeniden atanmış olabilir; 5'i izleyin)");
        }
        foreach (var (k, nd) in nedenler)
        {
            if (artanlar.Contains(k) || oncekiNedenler.ContainsKey(k)) continue;
            UyariEkle(durum, ds, nd.Seviye, (ilkOlcum ? "İlk ölçüm: " : "") + nd.Metin, simdi);
        }
        foreach (var k in oncekiNedenler.Keys.Where(k => !nedenler.ContainsKey(k)))
            Gunluk.Yaz("olcum", $"{ds.Ad}: durum düzeldi: {oncekiNedenler[k]}");

        ds.Degerler = yeni;
        if (!ds.Ssd && yeni.TryGetValue("a193", out var park))
        {
            ds.ParkOrnekleri.Add(new SayacOrnegi { Zaman = simdi, Deger = park });
            ds.ParkOrnekleri.RemoveAll(o => o.Zaman < simdi.AddHours(-26) || o.Deger > park);
        }
        ds.Nedenler = nedenler.ToDictionary(x => x.Key, x => x.Value.Metin);
        ds.Seviye = nedenler.Count == 0 ? 0 : nedenler.Values.Max(x => x.Seviye);
        ds.SonDurum = "ölçüldü";
        ds.SonOlcumZamani = simdi;
    }

    /// <summary>Yapay eşik denemesi ve gerçek uyarılar aynı yoldan geçer.</summary>
    static void UyariEkle(DurumDosyasi durum, DiskDurum ds, int seviye, string metin, DateTime simdi)
    {
        var u = new Uyari { No = ++durum.SonUyariNo, Zaman = simdi, Kaynak = "SMART", Disk = ds.Ad, Seviye = seviye, Metin = metin };
        durum.Uyarilar.Add(u);
        Gunluk.Yaz("uyari", $"[{Seviyeler.Ad(seviye)}] {ds.Ad}: {metin}");
    }

    static string TsvSatiri(DiskDurum d, DateTime z)
    {
        string V(string k) => d.SonDurum == "ölçüldü" && d.Degerler.TryGetValue(k, out var v) ? v.ToString(CultureInfo.InvariantCulture) : "";
        bool olculdu = d.SonDurum == "ölçüldü";
        return string.Join("\t", new[]
        {
            z.ToString("yyyy-MM-dd HH:mm:ss"), d.Anahtar, d.Harfler, d.Model, d.Seri, d.Aygit, d.Tur, d.SonDurum,
            olculdu ? Seviyeler.Ad(d.Seviye) : "",
            olculdu ? (d.SaglikGecti switch { true => "GEÇTİ", false => "BAŞARISIZ", _ => "" }) : "",
            olculdu ? d.Sicaklik?.ToString() ?? "" : "",
            V("a5"), V("a187"), V("a188"), V("a197"), V("a198"), V("a199"),
            V("nvme_kritik"), V("nvme_medya"), V("nvme_asinma"), V("nvme_yedek"), V("scsi_kusur"),
            olculdu ? d.GucAcikSaat?.ToString() ?? "" : "",
            olculdu ? string.Join("; ", d.Nedenler.Values) : "",
        }.Select(s => (s ?? "").Replace('\t', ' ')));
    }

    static long? Sayi(JsonNode? n)
    {
        if (n == null) return null;
        try
        {
            if (n is JsonValue v)
            {
                if (v.TryGetValue<long>(out var l)) return l;
                if (v.TryGetValue<double>(out var d)) return (long)d;
                if (v.TryGetValue<bool>(out var b)) return b ? 1 : 0;
                if (long.TryParse(v.ToString(), out l)) return l;
            }
        }
        catch { }
        return null;
    }

    static string DosyaAdi(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s) sb.Append(char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_');
        return sb.ToString();
    }

    static string Kisalt(string s, int n) => s.Length <= n ? s : s[..n] + "…";

    public static (int Kod, string Cikti, bool ZamanAsimi) Smartctl(Ayarlar ayar, string argumanlar)
    {
        var psi = new ProcessStartInfo(ayar.SmartctlTamYol, argumanlar)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        using var p = Process.Start(psi)!;
        var cikti = p.StandardOutput.ReadToEndAsync();
        _ = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(ayar.SmartctlZamanAsimiSaniye * 1000))
        {
            try { p.Kill(true); } catch { }
            return (-1, "", true);
        }
        p.WaitForExit();
        return (p.ExitCode, cikti.Result, false);
    }
}
