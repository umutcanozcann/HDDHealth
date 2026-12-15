using System.Diagnostics.Eventing.Reader;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DiskSaglik;

/// <summary>
/// Windows Sistem günlüğündeki disk/dosya sistemi hataları ve çökme kayıtları.
/// İlk çalışmada son kayıt numarası yer imi olarak alınır; yalnız ondan sonra gelen kayıtlar uyarı doğurur.
/// </summary>
sealed class OlayIzleyici
{
    public sealed record Olay(long Kayit, DateTime Zaman, string Saglayici, int Id, int Seviye, string Hedef, string Mesaj);
    public sealed record Grup(string Saglayici, int Id, string Hedef, int Seviye, int Adet, DateTime Ilk, DateTime Son, string Ornek);
    public sealed record Ozet(DateTime Hesaplandi, int Gun, int Bugcheck, int BeklenmedikKapanma, List<(DateTime Zaman, string Kod)> SonBugcheckler, List<Grup> DiskGruplari, int DokumOlustu, int DokumOlusmadi);

    static readonly string[] Saglayicilar =
    {
        "disk", "Ntfs", "Microsoft-Windows-Ntfs", "volmgr", "UASPStor", "USBSTOR", "storahci", "stornvme", "partmgr",
        "Microsoft-Windows-Kernel-Power", "Microsoft-Windows-WER-SystemErrorReporting",
    };

    static readonly Regex HarddiskRx = new(@"Harddisk(\d+)\\DR", RegexOptions.Compiled);
    static readonly Regex DiskRx = new(@"\bDisk (\d+)\b", RegexOptions.Compiled);
    static readonly Regex HarfRx = new(@"(?<![A-Za-z])([A-Z]):(?=[\s\\,).]|$)", RegexOptions.Compiled);
    static readonly Regex BugcheckRx = new(@"bugcheck was:\s*(0x[0-9a-fA-F]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Partition/Diagnostic 1006: her disk bağlanışında disk numarası + model + seri.
    readonly List<(long Kayit, DateTime Zaman, int No, string Ad)> _eslesme = new();
    long _sonEslesmeKaydi = -1;

    /// <summary>İlgilenilen kayıt mı; seviyesi (2 kritik, 1 dikkat) nedir.</summary>
    public static int? Siniflandir(string saglayici, int id, int seviye)
    {
        bool hataSeviyesi = seviye is 1 or 2; // Critical / Error
        bool uyariSeviyesi = seviye is 1 or 2 or 3;
        switch (saglayici)
        {
            case "disk":
                return id switch { 7 or 11 or 154 => 2, 51 or 153 or 157 or 158 => 1, _ => null };
            case "Ntfs":
            case "Microsoft-Windows-Ntfs":
                return id switch
                {
                    55 or 137 => 2,
                    98 => hataSeviyesi ? 2 : null, // 98 "sağlıklı" bilgi kaydı da yazar; yalnız hata seviyesi
                    50 or 130 or 136 or 140 or 141 => 1,
                    _ => null,
                };
            case "volmgr":
                // 162 = "Dump file generation succeeded" (hata seviyesinde yazılsa da başarıdır); 161 = döküm oluşturulamadı
                return id == 162 ? null : uyariSeviyesi ? 1 : null;
            case "partmgr":
            case "UASPStor":
            case "USBSTOR":
            case "storahci":
            case "stornvme":
                return uyariSeviyesi ? 1 : null;
            case "Microsoft-Windows-Kernel-Power":
                return id == 41 ? 1 : null;
            case "Microsoft-Windows-WER-SystemErrorReporting":
                return id == 1001 ? 1 : null;
        }
        return null;
    }

    public static string Aciklama(string saglayici, int id) => (saglayici, id) switch
    {
        ("disk", 7) => "bozuk blok (bad block)",
        ("disk", 11) => "denetleyici hatası",
        ("disk", 51) => "sayfalama (paging) G/Ç hatası",
        ("disk", 153) => "G/Ç yeniden denendi",
        ("disk", 154) => "G/Ç donanım hatasıyla başarısız",
        ("disk", 157) => "disk beklenmedik biçimde çıkarıldı",
        ("disk", 158) => "aynı disk kimliği (çakışma)",
        (_, 50) => "gecikmeli yazma başarısız (delayed write failed)",
        (_, 55) => "dosya sistemi yapısı bozuk",
        (_, 98) => "birim chkdsk gerektiriyor",
        (_, 130) => "dosya sistemi onarıldı",
        (_, 136) => "birim çevrimdışı/bozuk",
        (_, 137) => "işlem kaynak yöneticisi hatası",
        (_, 140) => "işlem günlüğüne yazılamadı (bozulma olabilir)",
        (_, 141) => "işlem günlüğü hatası",
        ("volmgr", 161) => "çökme dökümü oluşturulamadı",
        ("volmgr", 162) => "çökme dökümü oluşturuldu",
        ("UASPStor", 129) => "USB (UASP) aygıtı sıfırlandı",
        (_, 129) => "aygıt sıfırlandı (zaman aşımı)",
        ("Microsoft-Windows-Kernel-Power", 41) => "beklenmedik kapanma/yeniden başlama",
        ("Microsoft-Windows-WER-SystemErrorReporting", 1001) => "mavi ekran (bugcheck)",
        _ => "",
    };

    static string XPath(long sonrasi) =>
        "*[System[(" + string.Join(" or ", Saglayicilar.Select(s => $"Provider[@Name='{s}']")) + ")" +
        (sonrasi >= 0 ? $" and EventRecordID > {sonrasi}" : "") + "]]";

    public static long SonKayitNo()
    {
        var q = new EventLogQuery("System", PathType.LogName) { ReverseDirection = true };
        using var r = new EventLogReader(q);
        using var e = r.ReadEvent();
        return e?.RecordId ?? 0;
    }

    /// <summary>Yer iminden sonraki ilgili kayıtları okur.</summary>
    public List<Olay> Yeniler(long sonrasi, Func<char, string?> harfCozucu, out long yeniSon, int azami = 20000)
    {
        var liste = new List<Olay>();
        yeniSon = sonrasi;
        var q = new EventLogQuery("System", PathType.LogName, XPath(sonrasi));
        using var r = new EventLogReader(q);
        EventRecord? e;
        while ((e = r.ReadEvent()) != null && liste.Count < azami)
        {
            using (e)
            {
                long kayit = e.RecordId ?? 0;
                if (kayit > yeniSon) yeniSon = kayit;
                int lvl = e.Level ?? 0;
                if (Siniflandir(e.ProviderName, e.Id, lvl) is not int sv) continue;
                liste.Add(Donustur(e, sv, harfCozucu));
            }
        }
        return liste;
    }

    Olay Donustur(EventRecord e, int sv, Func<char, string?> harfCozucu)
    {
        string mesaj;
        try { mesaj = e.FormatDescription() ?? ""; } catch { mesaj = ""; }
        if (string.IsNullOrEmpty(mesaj))
            mesaj = string.Join(" ", e.Properties.Select(p => p.Value?.ToString()));
        var zaman = e.TimeCreated ?? DateTime.Now;
        string hedef = "";
        var m = HarddiskRx.Match(mesaj);
        if (!m.Success) m = DiskRx.Match(mesaj);
        if (m.Success) hedef = DiskAdi(int.Parse(m.Groups[1].Value), zaman);
        else if (e.ProviderName.Contains("Ntfs") && HarfRx.Match(mesaj) is { Success: true } hm)
        {
            var h = hm.Groups[1].Value[0];
            var ad = harfCozucu(h);
            hedef = h + ":" + (ad != null ? " " + ad : "");
        }
        else if (e.ProviderName.Contains("WER") && BugcheckRx.Match(mesaj) is { Success: true } bm)
            hedef = KisaKod(bm.Groups[1].Value);
        return new Olay(e.RecordId ?? 0, zaman, e.ProviderName, e.Id, sv, hedef, mesaj.Trim());
    }

    public static string KisaKod(string hex)
    {
        try { return "0x" + Convert.ToUInt64(hex, 16).ToString("X"); } catch { return hex; }
    }

    /// <summary>Olay anındaki disk numarasını, o ana kadarki son "disk bağlandı" kaydıyla model/seriye çevirir.</summary>
    string DiskAdi(int no, DateTime zaman)
    {
        EslesmeGuncelle();
        var x = _eslesme.Where(k => k.No == no && k.Zaman <= zaman).OrderByDescending(k => k.Zaman).FirstOrDefault();
        return x.Ad != null ? $"Disk {no} = {x.Ad}" : $"Disk {no}";
    }

    void EslesmeGuncelle()
    {
        try
        {
            var q = new EventLogQuery("Microsoft-Windows-Partition/Diagnostic", PathType.LogName,
                $"*[System[EventID=1006{(_sonEslesmeKaydi >= 0 ? $" and EventRecordID > {_sonEslesmeKaydi}" : "")}]]");
            using var r = new EventLogReader(q);
            EventRecord? e;
            while ((e = r.ReadEvent()) != null)
            {
                using (e)
                {
                    _sonEslesmeKaydi = Math.Max(_sonEslesmeKaydi, e.RecordId ?? 0);
                    try
                    {
                        var x = XDocument.Parse(e.ToXml());
                        XNamespace ns = x.Root!.Name.Namespace;
                        var d = x.Descendants(ns + "Data").ToDictionary(k => (string?)k.Attribute("Name") ?? "", k => k.Value.Trim());
                        if (!d.TryGetValue("DiskNumber", out var nos) || !int.TryParse(nos, out var no)) continue;
                        d.TryGetValue("Model", out var model);
                        d.TryGetValue("SerialNumber", out var seri);
                        d.TryGetValue("Manufacturer", out var ur);
                        static string Temiz(string? s) => s == null || s.Equals("NULL", StringComparison.OrdinalIgnoreCase) ? "" : new string(s.Where(c => c >= ' ').ToArray()).Trim();
                        ur = Temiz(ur); model = Temiz(model); seri = Temiz(seri).TrimEnd('.');
                        var ad = ($"{ur} {model}".Trim() + (string.IsNullOrEmpty(seri) ? "" : $" [{seri}]")).Trim();
                        _eslesme.Add((e.RecordId ?? 0, e.TimeCreated ?? DateTime.MinValue, no, ad));
                    }
                    catch { }
                }
            }
            if (_eslesme.Count > 5000) _eslesme.RemoveRange(0, _eslesme.Count - 5000);
        }
        catch { }
    }

    /// <summary>Son N günün çökme ve disk hatası özeti (yalnız gösterim; uyarı doğurmaz).</summary>
    public Ozet OzetCikar(int gun, Func<char, string?> harfCozucu)
    {
        var bas = DateTime.Now.AddDays(-gun);
        string zaman = bas.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.000Z");
        var q = new EventLogQuery("System", PathType.LogName,
            "*[System[(" + string.Join(" or ", Saglayicilar.Select(s => $"Provider[@Name='{s}']")) + $") and TimeCreated[@SystemTime >= '{zaman}']]]");
        int bug = 0, kp = 0, dokumVar = 0, dokumYok = 0;
        var bugler = new List<(DateTime, string)>();
        var gruplar = new Dictionary<(string, int, string), (int Sv, int Adet, DateTime Ilk, DateTime Son, string Ornek)>();
        using var r = new EventLogReader(q);
        EventRecord? e;
        while ((e = r.ReadEvent()) != null)
        {
            using (e)
            {
                int lvl = e.Level ?? 0;
                if (e.ProviderName == "volmgr" && e.Id == 162) { dokumVar++; continue; }
                if (e.ProviderName == "volmgr" && e.Id == 161) dokumYok++;
                if (Siniflandir(e.ProviderName, e.Id, lvl) is not int sv) continue;
                if (e.ProviderName == "Microsoft-Windows-Kernel-Power") { kp++; continue; }
                var o = Donustur(e, sv, harfCozucu);
                if (e.ProviderName.Contains("WER")) { bug++; bugler.Add((o.Zaman, o.Hedef)); continue; }
                var k = (o.Saglayici, o.Id, o.Hedef);
                gruplar[k] = gruplar.TryGetValue(k, out var g)
                    ? (Math.Max(g.Sv, sv), g.Adet + 1, g.Ilk < o.Zaman ? g.Ilk : o.Zaman, g.Son > o.Zaman ? g.Son : o.Zaman, g.Ornek)
                    : (sv, 1, o.Zaman, o.Zaman, o.Mesaj);
            }
        }
        return new Ozet(DateTime.Now, gun, bug, kp,
            bugler.OrderByDescending(x => x.Item1).ToList(),
            gruplar.Select(x => new Grup(x.Key.Item1, x.Key.Item2, x.Key.Item3, x.Value.Sv, x.Value.Adet, x.Value.Ilk, x.Value.Son, x.Value.Ornek))
                   .OrderByDescending(x => x.Son).ToList(), dokumVar, dokumYok);
    }
}
