using System.Text;

namespace DiskSaglik;

static class Program
{
    /// <summary>
    /// DiskSaglik.exe            → sistem tepsisi (normal yetki)
    /// DiskSaglik.exe --olc      → bir SMART ölçümü yapar, veri\durum.json'u günceller, çıkar
    /// DiskSaglik.exe --rapor    → durum + son N gün olay özeti veri\rapor.txt'ye yazılır, çıkar
    /// </summary>
    [STAThread]
    static int Main(string[] args)
    {
        bool Var(string s) => args.Any(a => a.Equals(s, StringComparison.OrdinalIgnoreCase));
        Yollar.OlcumSureci = Var("--olc") || Var("--kur") || Var("--kaldir") || Var("--durdur");
        if (Var("--kaldir")) return Kurulum.Kaldir();
        if (Var("--durdur")) return Kurulum.Durdur();
        int ii = Array.FindIndex(args, a => a.Equals("--ikon-yaz", StringComparison.OrdinalIgnoreCase));
        if (ii >= 0 && ii + 1 < args.Length) return Kurulum.IkonYaz(args[ii + 1]);
        if (Var("--kur")) return Kurulum.Kur();

        Yollar.Hazirla();
        if (Var("--olc"))
            return Olcum.Calistir();

        if (args.Any(a => a.Equals("--rapor", StringComparison.OrdinalIgnoreCase)))
        {
            var ayar = Ayarlar.Yukle();
            var durum = Json.Oku<DurumDosyasi>(Yollar.DurumDosyasi);
            var td = Json.Oku<TepsiDurumu>(Yollar.TepsiDosyasi);
            string? Harf(char h)
            {
                var d = durum?.Diskler.Values.FirstOrDefault(x => x.Harfler.Split(' ').Contains(h + ":"));
                return d == null ? null : $"{d.Model} ({d.Seri})";
            }
            OlayIzleyici.Ozet? ozet = null;
            try { ozet = new OlayIzleyici().OzetCikar(ayar.CokmeOzetGun, Harf); } catch (Exception ex) { Gunluk.Yaz("rapor", ex.Message); }
            File.WriteAllText(Path.Combine(Yollar.TepsiVeri, "rapor.txt"), Rapor.Olustur(durum, td, ozet, ayar), new UTF8Encoding(true));
            return 0;
        }

        int gi = Array.FindIndex(args, a => a.Equals("--goruntu", StringComparison.OrdinalIgnoreCase));
        if (gi >= 0)
        {
            // Durum penceresini ekrana getirmeden PNG'ye çizer (görünüm denetimi / paylaşım için).
            ApplicationConfiguration.Initialize();
            var hedef = gi + 1 < args.Length ? args[gi + 1] : Path.Combine(Yollar.TepsiVeri, "pencere.png");
            var ayar = Ayarlar.Yukle();
            var durum = Json.Oku<DurumDosyasi>(Yollar.DurumDosyasi);
            var td = Json.Oku<TepsiDurumu>(Yollar.TepsiDosyasi) ?? new TepsiDurumu();
            string? Harf(char h)
            {
                var d = durum?.Diskler.Values.FirstOrDefault(x => x.Harfler.Split(' ').Contains(h + ":"));
                return d == null ? null : $"{d.Model} ({d.Seri})";
            }
            OlayIzleyici.Ozet? ozet = null;
            try { ozet = new OlayIzleyici().OzetCikar(ayar.CokmeOzetGun, Harf); } catch { }
            int sev = durum?.Diskler.Values.Where(d => d.SonDurum is "ölçüldü" or "uykuda").Select(d => d.Seviye).DefaultIfEmpty(-1).Max() ?? -1;
            using var f = new DurumFormu(() => new PencereVerisi(durum, td, ozet, true, sev), () => { }, () => { }, Tema.Ikon(sev, 32))
            {
                StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false,
            };
            int sekme = 0;
            var si = Array.FindIndex(args, a => a.Equals("--sekme", StringComparison.OrdinalIgnoreCase));
            if (si >= 0 && si + 1 < args.Length) int.TryParse(args[si + 1], out sekme);
            f.Show();
            f.SekmeSec(sekme);
            f.Yenile();
            Application.DoEvents();
            using var bmp = new Bitmap(f.Width, f.Height);
            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
            bmp.Save(hedef, System.Drawing.Imaging.ImageFormat.Png);
            return 0;
        }

        using var tekil = new Mutex(true, Yollar.Kurulu ? @"Local\DiskSaglik_Tepsi_Kurulu" : @"Local\DiskSaglik_Tepsi", out bool ilk);
        if (!ilk) return 0;
        ApplicationConfiguration.Initialize();
        Application.Run(new Tepsi());
        return 0;
    }
}
