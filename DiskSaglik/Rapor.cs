using System.Globalization;
using System.Text;

namespace DiskSaglik;

/// <summary>Durum penceresinde ve --rapor çıktısında kullanılan düz metin özet.</summary>
static class Rapor
{
    static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");

    public static string DurumMetni(DiskDurum d)
    {
        switch (d.SonDurum)
        {
            case "ölçüldü":
                var s = Seviyeler.Ad(d.Seviye);
                if (d.Sicaklik is int t) s += $" · {t}°C";
                if (d.Nedenler.Count > 0) s += " · " + d.Nedenler.Values.First();
                return s;
            case "uykuda":
                return "uykuda" + (d.Seviye >= 0 ? $" (son: {Seviyeler.Ad(d.Seviye)} {d.SonOlcumZamani:dd.MM HH:mm})" : "");
            case "yetki yok": return "SMART okunamadı (yönetici hakkı yok)";
            case "desteklenmiyor": return "SMART desteklenmiyor";
            case "zaman aşımı": return "smartctl yanıt vermedi";
            case "okunamadı": return "SMART artık okunamıyor (önceden okunuyordu)";
            case "bağlı değil": return "bağlı değil" + (d.SonGorulme is DateTime g ? $" (son: {g:dd.MM HH:mm})" : "");
            default: return d.SonDurum;
        }
    }

    public static string Boyut(long b)
    {
        if (b <= 0) return "?";
        double tb = b / 1e12;
        return tb >= 1 ? tb.ToString("0.0", Tr) + " TB" : (b / 1e9).ToString("0", Tr) + " GB";
    }

    public static string Olustur(DurumDosyasi? durum, TepsiDurumu? td, OlayIzleyici.Ozet? ozet, Ayarlar ayar)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"DiskSaglik — {DateTime.Now:dd.MM.yyyy HH:mm:ss}");
        sb.AppendLine(new string('=', 78));
        if (durum == null)
        {
            sb.AppendLine("Henüz SMART ölçümü yok (veri\\durum.json bulunamadı).");
        }
        else
        {
            sb.AppendLine($"Son SMART ölçümü : {durum.SonOlcum:dd.MM.yyyy HH:mm:ss}  ({durum.OlcumSuresiMs / 1000.0:0.0} sn, yönetici hakkı: {(durum.Yetkili ? "var" : "YOK")})");
            sb.AppendLine($"smartctl         : {durum.SmartctlSurum}   ölçüm aralığı: {ayar.AralikDakika} dk   (uyuyan disk uyandırılmaz: -n standby)");
            sb.AppendLine();
            sb.AppendLine("DİSKLER");
            foreach (var d in Sirala(durum.Diskler.Values))
            {
                sb.AppendLine($"  [{(d.SonDurum == "ölçüldü" ? Seviyeler.Ad(d.Seviye) : "—")}] {d.Ad}");
                sb.AppendLine($"      {d.Veriyolu} · {Boyut(d.Boyut)} · {d.Aygit} -d {d.Tur} · {(string.IsNullOrEmpty(d.DonmeHizi) ? "" : d.DonmeHizi + " · ")}fw {d.Firmware}");
                sb.AppendLine($"      durum: {DurumMetni(d)}" + (d.SonOlcumZamani is DateTime z ? $" · son okuma {z:dd.MM HH:mm}" : ""));
                if (d.Degerler.Count > 0 || d.Sicaklik != null)
                {
                    var parca = new List<string>();
                    if (d.SaglikGecti != null) parca.Add("sağlık " + (d.SaglikGecti == true ? "GEÇTİ" : "BAŞARISIZ"));
                    if (d.Sicaklik != null) parca.Add($"{d.Sicaklik}°C");
                    if (d.GucAcikSaat != null) parca.Add($"{d.GucAcikSaat:N0} saat".Replace(",", "."));
                    foreach (var (k, v) in d.Degerler) parca.Add($"{k}={v}");
                    sb.AppendLine("      " + string.Join("  ", parca));
                }
                var motor = string.Join(" · ", new[] { d.MotorMetni(), d.ParkMetni(DateTime.Now) }.Where(x => x != null));
                if (motor.Length > 0) sb.AppendLine("      " + motor + (string.IsNullOrEmpty(d.GucModu) ? "" : $"  [güç modu: {d.GucModu}]"));
                foreach (var n in d.Nedenler.Values) sb.AppendLine("      ! " + n);
            }
            sb.AppendLine();
            sb.AppendLine("SON SMART UYARILARI");
            var su = durum.Uyarilar.AsEnumerable().Reverse().Take(15).ToList();
            if (su.Count == 0) sb.AppendLine("  (yok)");
            foreach (var u in su)
                sb.AppendLine($"  {(td != null && u.No <= td.OnaylananSmartNo ? " " : "*")} {u.Zaman:dd.MM HH:mm} [{Seviyeler.Ad(u.Seviye)}] {u.Disk}: {u.Metin}");
        }

        sb.AppendLine();
        sb.AppendLine("OLAY GÜNLÜĞÜ — PROGRAM ÇALIŞTIKTAN SONRA GELEN DİSK/DOSYA SİSTEMİ KAYITLARI");
        var ou = td?.OlayUyarilari.AsEnumerable().Reverse().Take(25).ToList() ?? new();
        if (ou.Count == 0) sb.AppendLine("  (yok)");
        foreach (var u in ou)
            sb.AppendLine($"  {(u.No <= (td?.OnaylananOlayNo ?? 0) ? " " : "*")} {u.Zaman:dd.MM HH:mm} [{Seviyeler.Ad(u.Seviye)}] {u.Disk}: {u.Metin}");

        if (ozet != null)
        {
            sb.AppendLine();
            sb.AppendLine($"SON {ozet.Gun} GÜN ÖZETİ (Sistem günlüğü, {ozet.Hesaplandi:HH:mm} itibarıyla)");
            sb.AppendLine($"  Mavi ekran (WER 1001): {ozet.Bugcheck}   Beklenmedik kapanma (Kernel-Power 41): {ozet.BeklenmedikKapanma}   Döküm oluşturuldu (volmgr 162): {ozet.DokumOlustu}   oluşturulamadı (161): {ozet.DokumOlusmadi}");
            foreach (var g in ozet.SonBugcheckler.GroupBy(x => x.Kod).OrderByDescending(x => x.Count()))
                sb.AppendLine($"    {g.Key,-8} ×{g.Count()}  son {g.Max(x => x.Zaman):dd.MM.yyyy HH:mm}");
            sb.AppendLine("  Disk / dosya sistemi kayıtları (sağlayıcı, kimlik, olay anındaki disk):");
            foreach (var g in ozet.DiskGruplari.OrderByDescending(x => x.Seviye).ThenByDescending(x => x.Adet).Take(40))
                sb.AppendLine($"    [{Seviyeler.Ad(g.Seviye)}] {g.Saglayici} {g.Id} {OlayIzleyici.Aciklama(g.Saglayici, g.Id)} ×{g.Adet}  {g.Ilk:dd.MM}–{g.Son:dd.MM}  {g.Hedef}");
            sb.AppendLine("  Not: \"Disk N = …\" eşlemesi, olay anından önceki son Partition/Diagnostic 1006 (disk bağlandı) kaydına dayanır;");
            sb.AppendLine("  USB yuvası (dock) seri numarası birden çok diske aynı görünebilir.");
        }
        return sb.ToString();
    }

    public static IEnumerable<DiskDurum> Sirala(IEnumerable<DiskDurum> d) =>
        d.OrderBy(x => x.SonDurum == "bağlı değil" ? 1 : 0)
         .ThenBy(x => string.IsNullOrEmpty(x.Harfler) ? "~" : x.Harfler)
         .ThenBy(x => x.Model);
}
