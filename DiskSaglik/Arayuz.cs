using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;

namespace DiskSaglik;

/// <summary>Renkler, yazı tipleri ve çizim yardımcıları.</summary>
static class Tema
{
    public static readonly Color Zemin = Color.FromArgb(243, 245, 249);
    public static readonly Color Kart = Color.White;
    public static readonly Color Kenar = Color.FromArgb(226, 230, 236);
    public static readonly Color YaziRengi = Color.FromArgb(17, 24, 39);
    public static readonly Color Soluk = Color.FromArgb(107, 114, 128);
    public static readonly Color Vurgu = Color.FromArgb(37, 99, 235);
    public static readonly Color Iyi = Color.FromArgb(22, 163, 74);
    public static readonly Color Dikkat = Color.FromArgb(217, 119, 6);
    public static readonly Color Kritik = Color.FromArgb(220, 38, 38);
    public static readonly Color Belirsiz = Color.FromArgb(148, 163, 184);
    public static readonly Color Uyku = Color.FromArgb(99, 102, 241);

    public static Color Seviye(int s) => s switch { 2 => Kritik, 1 => Dikkat, 0 => Iyi, _ => Belirsiz };
    public static Color AcikZemin(int s) => s switch
    {
        2 => Color.FromArgb(254, 226, 226), 1 => Color.FromArgb(254, 243, 199), 0 => Color.FromArgb(220, 252, 231), _ => Color.FromArgb(241, 245, 249),
    };
    public static Color KoyuYazi(int s) => s switch
    {
        2 => Color.FromArgb(153, 27, 27), 1 => Color.FromArgb(146, 64, 14), 0 => Color.FromArgb(21, 128, 61), _ => Color.FromArgb(71, 85, 105),
    };

    public static Font F(float boy, FontStyle st = FontStyle.Regular, string ad = "Segoe UI") => new(ad, boy, st, GraphicsUnit.Point);
    public static readonly Font Normal = F(9.75f);
    public static readonly Font Kucuk = F(8.5f);
    public static readonly Font KucukKalin = F(8.5f, FontStyle.Bold);
    public static readonly Font Baslik = F(10.5f, FontStyle.Regular, "Segoe UI Semibold");
    public static readonly Font Buyuk = F(19f, FontStyle.Regular, "Segoe UI Semibold");
    public static readonly Font Sicaklik = F(18f, FontStyle.Regular, "Segoe UI Light");
    public static readonly Font Dev = F(16f, FontStyle.Regular, "Segoe UI Semibold");

    public static GraphicsPath Yuvarlak(RectangleF r, float y)
    {
        var p = new GraphicsPath();
        float d = Math.Min(y * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Yazi(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags ek = 0) =>
        TextRenderer.DrawText(g, s, f, r, c, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | ek);

    public static Size Olc(Graphics g, string s, Font f) =>
        TextRenderer.MeasureText(g, s, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

    /// <summary>Rozet/çip: yuvarlak zeminli kısa metin. Genişliği döner.</summary>
    public static int Rozet(Graphics g, string s, Font f, Color zemin, Color yazi, int x, int y, int yuk)
    {
        var o = Olc(g, s, f);
        int w = o.Width + 16;
        using (var p = Yuvarlak(new RectangleF(x, y, w, yuk), yuk / 2f))
        using (var b = new SolidBrush(zemin))
            g.FillPath(b, p);
        Yazi(g, s, f, yazi, new Rectangle(x, y, w, yuk), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        return w;
    }

    /// <summary>Durum simgesi: renkli daire + beyaz işaret (✓, !, ✕, ?).</summary>
    public static void DurumDairesi(Graphics g, RectangleF r, int s)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var b = new SolidBrush(Seviye(s))) g.FillEllipse(b, r);
        float k = r.Width;
        using var kalem = new Pen(Color.White, Math.Max(1.6f, k * 0.13f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        float x = r.X, y = r.Y;
        switch (s)
        {
            case 0:
                g.DrawLines(kalem, new[] { new PointF(x + k * .28f, y + k * .52f), new PointF(x + k * .44f, y + k * .67f), new PointF(x + k * .72f, y + k * .35f) });
                break;
            case 1:
                g.DrawLine(kalem, x + k * .5f, y + k * .26f, x + k * .5f, y + k * .56f);
                using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, x + k * .5f - k * .075f, y + k * .68f, k * .15f, k * .15f);
                break;
            case 2:
                g.DrawLine(kalem, x + k * .33f, y + k * .33f, x + k * .67f, y + k * .67f);
                g.DrawLine(kalem, x + k * .67f, y + k * .33f, x + k * .33f, y + k * .67f);
                break;
            default:
                g.DrawLine(kalem, x + k * .3f, y + k * .5f, x + k * .7f, y + k * .5f);
                break;
        }
    }

    public static Icon Ikon(int s, int boy)
    {
        using var bmp = new Bitmap(boy, boy);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            DurumDairesi(g, new RectangleF(0.5f, 0.5f, boy - 1.5f, boy - 1.5f), s);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    public static Bitmap Nokta(int s, int boy = 12)
    {
        var bmp = new Bitmap(boy, boy);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var b = new SolidBrush(Seviye(s));
        g.FillEllipse(b, 1, 1, boy - 2, boy - 2);
        return bmp;
    }
}

/// <summary>Tepsi menüsü için sade, açık renkli çizici.</summary>
sealed class MenuCizici : ToolStripProfessionalRenderer
{
    public MenuCizici() : base(new Renkler()) { RoundedEdges = false; }

    sealed class Renkler : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Color.White;
        public override Color ImageMarginGradientBegin => Color.White;
        public override Color ImageMarginGradientMiddle => Color.White;
        public override Color ImageMarginGradientEnd => Color.White;
        public override Color MenuBorder => Tema.Kenar;
        public override Color MenuItemBorder => Color.FromArgb(191, 219, 254);
        public override Color MenuItemSelected => Color.FromArgb(239, 246, 255);
        public override Color SeparatorDark => Tema.Kenar;
        public override Color SeparatorLight => Color.White;
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (!e.Item.Enabled) e.TextColor = Tema.Soluk;
        base.OnRenderItemText(e);
    }
}

/// <summary>Tek disk kartı.</summary>
sealed class DiskKarti : Control
{
    DiskDurum? _d;
    readonly ToolTip _ipucu = new() { InitialDelay = 300, AutoPopDelay = 30000 };
    public const int Gen = 372, Yuk = 236;

    public DiskKarti()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(Gen, Yuk);
        Margin = new Padding(8);
        BackColor = Tema.Zemin;
    }

    public void Ayarla(DiskDurum d)
    {
        _d = d;
        var ipucu = $"{d.Model}\nSeri: {d.Seri}\nFirmware: {d.Firmware}\nAygıt: {d.Aygit} -d {d.Tur}\nVeri yolu: {d.Veriyolu} · {Rapor.Boyut(d.Boyut)}";
        if (d.Degerler.Count > 0) ipucu += "\n\n" + string.Join("\n", d.Degerler.Select(x => $"{x.Key} = {x.Value}"));
        if (d.MotorMetni() != null)
            ipucu += $"\n\nGüç modu (ATA CHECK POWER MODE): {d.GucModu} (0x{d.GucModuKodu ?? 0:X2})" +
                     "\nBu disk \"dönüyor ama kafalar park\" durumunu ayrıca bildirmiyorsa (0xFF/0x80)," +
                     "\npark etme yalnız 193 sayacının artışından anlaşılır.";
        _ipucu.SetToolTip(this, ipucu);
        Invalidate();
    }

    static int GorunenSeviye(DiskDurum d) => d.SonDurum switch { "ölçüldü" or "uykuda" => d.Seviye, "okunamadı" or "zaman aşımı" => 1, _ => -1 };

    (string Metin, Color Zemin, Color Yazi) Hap(DiskDurum d) => d.SonDurum switch
    {
        "ölçüldü" => (Seviyeler.Ad(d.Seviye), Tema.AcikZemin(d.Seviye), Tema.KoyuYazi(d.Seviye)),
        "uykuda" => ("UYKUDA", Color.FromArgb(224, 231, 255), Color.FromArgb(55, 48, 163)),
        "yetki yok" => ("YETKİ YOK", Tema.AcikZemin(-1), Tema.KoyuYazi(-1)),
        "desteklenmiyor" => ("SMART YOK", Tema.AcikZemin(-1), Tema.KoyuYazi(-1)),
        "bağlı değil" => ("BAĞLI DEĞİL", Tema.AcikZemin(-1), Tema.KoyuYazi(-1)),
        "okunamadı" => ("OKUNAMADI", Tema.AcikZemin(1), Tema.KoyuYazi(1)),
        "zaman aşımı" => ("YANIT YOK", Tema.AcikZemin(1), Tema.KoyuYazi(1)),
        _ => (d.SonDurum.ToUpper(new CultureInfo("tr-TR")), Tema.AcikZemin(-1), Tema.KoyuYazi(-1)),
    };

    List<(string Metin, int Seviye)> Cipler(DiskDurum d)
    {
        var l = new List<(string, int)>();
        long? V(string k) => d.Degerler.TryGetValue(k, out var v) ? v : null;
        if (V("a5") is long a5) l.Add(($"Yeniden atanan  {a5}", a5 > 0 ? 2 : 0));
        if (V("a197") is long a197) l.Add(($"Bekleyen  {a197}", a197 > 0 ? 1 : 0));
        if (V("a198") is long a198) l.Add(($"Düzeltilemeyen  {a198}", a198 > 0 ? 2 : 0));
        if (V("a199") is long a199) l.Add(($"CRC  {a199}", a199 > 0 ? 1 : 0));
        if (V("a187") is long a187 && a187 > 0) l.Add(($"Bildirilen hata  {a187}", 2));
        if (V("a188") is long a188 && a188 > 0) l.Add(($"Zaman aşımı  {a188}", 1));
        if (V("nvme_asinma") is long u) l.Add(($"Aşınma  %{u}", u >= 100 ? 2 : u >= 90 ? 1 : 0));
        if (V("nvme_medya") is long m) l.Add(($"Ortam hatası  {m}", m > 0 ? 1 : 0));
        if (V("nvme_yedek") is long y) l.Add(($"Yedek alan  %{y}", 0));
        if (V("nvme_kritik") is long kw) l.Add(($"Kritik bayrak  {kw}", kw != 0 ? 2 : 0));
        if (V("nvme_guvensiz_kapanma") is long gk) l.Add(($"Güvensiz kapanma  {gk:N0}".Replace(",", "."), -1));
        if (V("scsi_kusur") is long sk) l.Add(($"Kusur listesi  {sk}", sk > 0 ? 1 : 0));
        return l;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Tema.Zemin);
        if (_d == null) return;
        var d = _d;
        bool soluk = d.SonDurum == "bağlı değil";
        int s = GorunenSeviye(d);

        var kart = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
        using (var p = Tema.Yuvarlak(kart, 10))
        {
            using (var b = new SolidBrush(soluk ? Color.FromArgb(248, 250, 252) : Tema.Kart)) g.FillPath(b, p);
            var oncekiKirp = g.Clip;
            g.SetClip(p);
            using (var b = new SolidBrush(Tema.Seviye(s))) g.FillRectangle(b, 0, 0, 6, Height);
            g.Clip = oncekiKirp;
            using var k = new Pen(Tema.Kenar);
            g.DrawPath(k, p);
        }

        int x0 = 22, sag = Width - 16;
        // durum hapı
        var hap = Hap(d);
        var hapOl = Tema.Olc(g, hap.Metin, Tema.KucukKalin);
        int hapX = sag - hapOl.Width - 16;
        Tema.Rozet(g, hap.Metin, Tema.KucukKalin, hap.Zemin, hap.Yazi, hapX, 16, 22);

        // harf(ler)
        var harf = string.IsNullOrEmpty(d.Harfler) ? "—" : d.Harfler;
        var harfFont = harf.Length > 3 ? Tema.Dev : Tema.Buyuk;
        var harfOl = Tema.Olc(g, harf, harfFont);
        Tema.Yazi(g, harf, harfFont, soluk ? Tema.Soluk : Tema.YaziRengi, new Rectangle(x0, 12, harfOl.Width + 2, 36), TextFormatFlags.VerticalCenter);

        int mx = x0 + harfOl.Width + 12;
        Tema.Yazi(g, string.IsNullOrWhiteSpace(d.Model) ? "?" : d.Model, Tema.Baslik, soluk ? Tema.Soluk : Tema.YaziRengi, new Rectangle(mx, 13, hapX - mx - 8, 20));
        Tema.Yazi(g, d.Seri, Tema.Kucuk, Tema.Soluk, new Rectangle(mx, 33, hapX - mx - 8, 16));

        // sıcaklık
        if (d.SonDurum == "ölçüldü" && d.Sicaklik is int t && t > 0)
        {
            int ts = d.Nedenler.ContainsKey("sicaklik") ? d.Seviye : 0;
            var tm = $"{t}°C";
            var to = Tema.Olc(g, tm, Tema.Sicaklik);
            Tema.Yazi(g, tm, Tema.Sicaklik, ts > 0 ? Tema.Seviye(ts) : Tema.YaziRengi, new Rectangle(sag - to.Width - 2, 44, to.Width + 4, 34));
        }

        // bilgi satırı
        var bilgi = new List<string> { d.Veriyolu, Rapor.Boyut(d.Boyut) };
        if (!string.IsNullOrEmpty(d.DonmeHizi)) bilgi.Add(d.DonmeHizi);
        else if (d.Ssd && d.SonDurum == "ölçüldü") bilgi.Add("SSD");
        if (d.GucAcikSaat is long h && h > 0) bilgi.Add($"{h:N0} sa".Replace(",", "."));
        Tema.Yazi(g, string.Join(" · ", bilgi.Where(x => !string.IsNullOrEmpty(x))), Tema.Normal, Tema.Soluk, new Rectangle(x0, 60, sag - x0 - 66, 20));

        // çipler
        int cx = x0, cy = 90;
        foreach (var (m, cs) in Cipler(d))
        {
            var w = Tema.Olc(g, m, Tema.Kucuk).Width + 16;
            if (cx + w > sag) { cx = x0; cy += 28; }
            if (cy > Height - 94) break;
            var zemin = cs > 0 ? Tema.AcikZemin(cs) : Color.FromArgb(241, 245, 249);
            var yazi = cs > 0 ? Tema.KoyuYazi(cs) : Color.FromArgb(51, 65, 85);
            cx += Tema.Rozet(g, m, Tema.Kucuk, zemin, yazi, cx, cy, 22) + 6;
        }

        // motor / kafa park satırı (yalnız döner disk)
        var motor = d.MotorMetni();
        var parkM = d.ParkMetni(DateTime.Now);
        if ((motor != null || parkM != null) && d.SonDurum is "ölçüldü" or "uykuda")
        {
            bool duruyor = d.GucModuKodu is 0 or 1;
            int my = Height - 74;
            var renk = duruyor ? Tema.Uyku : Color.FromArgb(14, 116, 144);
            using (var b = new SolidBrush(renk)) g.FillEllipse(b, x0, my + 5, 8, 8);
            var parca = string.Join("  ·  ", new[] { motor, parkM }.Where(x => x != null));
            Tema.Yazi(g, parca, Tema.Kucuk, Color.FromArgb(51, 65, 85), new Rectangle(x0 + 14, my, sag - x0 - 14, 18));
        }

        // açıklama
        string aciklama;
        Color ar;
        switch (d.SonDurum)
        {
            case "ölçüldü":
                if (d.Nedenler.Count == 0 && d.Tur == "scsi" && d.Degerler.Count == 0)
                { aciklama = "Yalnız genel durum biti var (ayrıntılı SMART yok)"; ar = Tema.Soluk; }
                else if (d.Nedenler.Count == 0) { aciklama = d.SaglikGecti == false ? "SMART sağlık testi başarısız" : "Sorun görülmedi · SMART sağlık testi geçti"; ar = Tema.Iyi; }
                else { aciklama = string.Join(" · ", d.Nedenler.Values); ar = Tema.Seviye(d.Seviye); }
                break;
            case "uykuda": aciklama = "Disk uykuda; uyandırılmadı (son değerler gösteriliyor)"; ar = Tema.Uyku; break;
            case "yetki yok": aciklama = "Yönetici ölçüm görevi kurulu değil; SMART okunamadı"; ar = Tema.Soluk; break;
            case "desteklenmiyor": aciklama = "Bu aygıt/USB köprüsü SMART bilgisi vermiyor"; ar = Tema.Soluk; break;
            case "bağlı değil": aciklama = "Şu anda bağlı değil"; ar = Tema.Soluk; break;
            case "okunamadı": aciklama = "Önceden okunan SMART verisi artık okunamıyor; her döngüde yeniden deneniyor"; ar = Tema.Dikkat; break;
            case "zaman aşımı": aciklama = "smartctl yanıt vermedi (disk/USB köprüsü takılıyor olabilir)"; ar = Tema.Dikkat; break;
            default: aciklama = d.SonDurum; ar = Tema.Soluk; break;
        }
        Tema.Yazi(g, aciklama, d.SonDurum == "ölçüldü" && d.Nedenler.Count > 0 ? Tema.KucukKalin : Tema.Kucuk, ar, new Rectangle(x0, Height - 50, sag - x0, 18));

        var alt = (d.SonOlcumZamani is DateTime z ? $"Son okuma {z:dd.MM.yyyy HH:mm}" : "Henüz okunmadı") + $"   ·   {d.Aygit}{(string.IsNullOrEmpty(d.Tur) ? "" : " -d " + d.Tur)}";
        if (d.SonDurum == "bağlı değil" && d.SonGorulme is DateTime sg) alt = $"Son görülme {sg:dd.MM.yyyy HH:mm}";
        Tema.Yazi(g, alt, Tema.Kucuk, Color.FromArgb(156, 163, 175), new Rectangle(x0, Height - 28, sag - x0, 16));
    }
}

/// <summary>Üst bant: genel durum, özet ve düğmeler.</summary>
sealed class BaslikBandi : Panel
{
    public int Seviye = -1;
    public string Baslik = "", Alt = "";
    public List<(string Metin, int Seviye)> Ozet = new();

    public BaslikBandi()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Height = 104;
        Dock = DockStyle.Top;
        BackColor = Color.White;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.White);
        using (var k = new Pen(Tema.Kenar)) g.DrawLine(k, 0, Height - 1, Width, Height - 1);
        Tema.DurumDairesi(g, new RectangleF(24, 22, 56, 56), Seviye);
        Tema.Yazi(g, Baslik, Tema.F(17f, FontStyle.Regular, "Segoe UI Semibold"), Tema.YaziRengi, new Rectangle(98, 16, Width - 560, 34));
        Tema.Yazi(g, Alt, Tema.Normal, Tema.Soluk, new Rectangle(100, 50, Width - 560, 20));
        int x = 100;
        foreach (var (m, s) in Ozet)
            x += Tema.Rozet(g, m, Tema.Kucuk, s >= 0 ? Tema.AcikZemin(s) : Color.FromArgb(241, 245, 249), s >= 0 ? Tema.KoyuYazi(s) : Color.FromArgb(51, 65, 85), x, 74, 20) + 6;
    }
}

/// <summary>Çökme sekmesindeki büyük sayı kutuları.</summary>
sealed class SayiKutulari : Control
{
    public List<(string Sayi, string Etiket, string Alt, int Seviye)> Kutular = new();

    public SayiKutulari()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Height = 104;
        Dock = DockStyle.Top;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.White);
        int x = 4, w = 250;
        foreach (var (sayi, etiket, alt, s) in Kutular)
        {
            var r = new RectangleF(x, 10, w, 84);
            using (var p = Tema.Yuvarlak(r, 10))
            {
                using (var b = new SolidBrush(Tema.AcikZemin(s))) g.FillPath(b, p);
            }
            Tema.Yazi(g, sayi, Tema.F(24f, FontStyle.Regular, "Segoe UI Semibold"), Tema.KoyuYazi(s), new Rectangle(x + 16, 16, w - 24, 42));
            Tema.Yazi(g, etiket, Tema.KucukKalin, Tema.KoyuYazi(s), new Rectangle(x + 18, 58, w - 24, 16));
            Tema.Yazi(g, alt, Tema.Kucuk, Tema.Soluk, new Rectangle(x + 18, 74, w - 24, 16));
            x += w + 12;
        }
    }
}

sealed record PencereVerisi(DurumDosyasi? Durum, TepsiDurumu Tepsi, OlayIzleyici.Ozet? Ozet, bool GorevVar, int GenelSeviye);

/// <summary>Durum penceresi.</summary>
sealed class DurumFormu : Form
{
    readonly Func<PencereVerisi> _veri;
    readonly BaslikBandi _bant = new();
    readonly FlowLayoutPanel _kartlar = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(16, 12, 16, 12), BackColor = Tema.Zemin };
    readonly ListView _uyarilar = Liste(("Zaman", 120), ("Durum", 90), ("Kaynak", 110), ("Disk", 330), ("Açıklama", 520));
    readonly ListView _olaylar = Liste(("Durum", 90), ("Son", 110), ("Adet", 70), ("Kayıt", 210), ("Açıklama", 300), ("Olay anındaki disk", 420));
    readonly ListView _cokmeler = Liste(("Tarih", 140), ("Kod", 90), ("Anlamı", 420));
    readonly SayiKutulari _kutular = new();
    readonly Panel _icerik = new() { Dock = DockStyle.Fill, BackColor = Color.White };
    readonly List<Button> _sekmeler = new();
    readonly Dictionary<string, Bitmap> _noktalar = new();
    int _secili;

    static readonly Dictionary<string, string> BugcheckAdi = new()
    {
        ["0xA"] = "IRQL_NOT_LESS_OR_EQUAL", ["0x1A"] = "MEMORY_MANAGEMENT", ["0x1E"] = "KMODE_EXCEPTION_NOT_HANDLED",
        ["0x50"] = "PAGE_FAULT_IN_NONPAGED_AREA", ["0x7E"] = "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", ["0xBE"] = "ATTEMPTED_WRITE_TO_READONLY_MEMORY",
        ["0x12B"] = "FAULTY_HARDWARE_CORRUPTED_PAGE", ["0x139"] = "KERNEL_SECURITY_CHECK_FAILURE", ["0x1C7"] = "STORE_DATA_STRUCTURE_CORRUPTION",
        ["0x3B"] = "SYSTEM_SERVICE_EXCEPTION", ["0xEF"] = "CRITICAL_PROCESS_DIED", ["0x133"] = "DPC_WATCHDOG_VIOLATION",
        ["0xD1"] = "DRIVER_IRQL_NOT_LESS_OR_EQUAL", ["0x124"] = "WHEA_UNCORRECTABLE_ERROR", ["0x7A"] = "KERNEL_DATA_INPAGE_ERROR",
        ["0x77"] = "KERNEL_STACK_INPAGE_ERROR", ["0xF4"] = "CRITICAL_OBJECT_TERMINATION",
    };

    public DurumFormu(Func<PencereVerisi> veri, Action onayla, Action olc, Icon ikon)
    {
        _veri = veri;
        Text = "DiskSağlık";
        Icon = ikon;
        Font = Tema.Normal;
        BackColor = Tema.Zemin;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1250, 880);
        MinimumSize = new Size(820, 600);
        DoubleBuffered = true;

        // düğmeler (üst bandın sağında)
        var dugmeler = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Color.White, Anchor = AnchorStyles.Top | AnchorStyles.Right };
        _bant.Resize += (_, _) => dugmeler.Location = new Point(_bant.Width - dugmeler.Width - 20, 30);
        dugmeler.SizeChanged += (_, _) => dugmeler.Location = new Point(_bant.Width - dugmeler.Width - 20, 30);
        dugmeler.Controls.Add(Dugme("Şimdi kontrol et", true, () => { olc(); Bilgi("SMART kontrolü başlatıldı; sonuç birkaç saniyede görünür."); }));
        dugmeler.Controls.Add(Dugme("Uyarıları onayla", false, () => { onayla(); Yenile(); }));
        dugmeler.Controls.Add(Dugme("Veri klasörü", false, () => Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Yollar.Veri + "\"") { UseShellExecute = true })));
        _bant.Controls.Add(dugmeler);

        // alt bölüm: sekmeler
        var alt = new Panel { Dock = DockStyle.Bottom, Height = 330, BackColor = Color.White, Padding = new Padding(16, 0, 16, 12) };
        var sekmeCubugu = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Color.White, Padding = new Padding(0, 6, 0, 0) };
        foreach (var (ad, i) in new[] { ("Uyarılar", 0), ("Disk ve dosya sistemi kayıtları", 1), ("Mavi ekranlar", 2) })
        {
            var b = new Button
            {
                Text = ad, AutoSize = true, FlatStyle = FlatStyle.Flat, Font = Tema.Baslik, Cursor = Cursors.Hand,
                Padding = new Padding(10, 4, 10, 4), Margin = new Padding(0, 0, 4, 0), BackColor = Color.White, Tag = i,
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(243, 244, 246);
            b.Paint += SekmeCiz;
            b.Click += (_, _) => SekmeSec((int)b.Tag!);
            _sekmeler.Add(b);
            sekmeCubugu.Controls.Add(b);
        }
        var ust = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Tema.Kenar };
        alt.Controls.Add(_icerik);
        alt.Controls.Add(sekmeCubugu);
        alt.Controls.Add(ust);

        var bolucu = new Splitter { Dock = DockStyle.Bottom, Height = 5, BackColor = Tema.Zemin, Cursor = Cursors.HSplit };

        Controls.Add(_kartlar);
        Controls.Add(bolucu);
        Controls.Add(alt);
        Controls.Add(_bant);

        foreach (var lv in new[] { _uyarilar, _olaylar, _cokmeler })
        {
            var il = new ImageList { ImageSize = new Size(14, 26), ColorDepth = ColorDepth.Depth32Bit };
            for (int s = -1; s <= 2; s++)
            {
                var bmp = new Bitmap(14, 26);
                using (var g = Graphics.FromImage(bmp)) { g.SmoothingMode = SmoothingMode.AntiAlias; using var br = new SolidBrush(Tema.Seviye(s)); g.FillEllipse(br, 2, 8, 10, 10); }
                il.Images.Add(s.ToString(), bmp);
            }
            lv.SmallImageList = il;
        }
        SekmeSec(0);
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
    }

    static ListView Liste(params (string Ad, int Gen)[] sutunlar)
    {
        var lv = new ListView
        {
            View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
            HeaderStyle = ColumnHeaderStyle.Nonclickable, Font = Tema.Normal, ShowItemToolTips = true,
        };
        foreach (var (ad, gen) in sutunlar) lv.Columns.Add(ad, gen);
        // Son sütun kalan genişliği doldurur; boş yatay kaydırma çubuğu çıkmaz.
        void Sigdir()
        {
            if (lv.Columns.Count == 0 || lv.ClientSize.Width <= 0) return;
            int digerleri = 0;
            for (int i = 0; i < lv.Columns.Count - 1; i++) digerleri += lv.Columns[i].Width;
            lv.Columns[^1].Width = Math.Max(120, lv.ClientSize.Width - digerleri - 4);
        }
        lv.Resize += (_, _) => Sigdir();
        lv.HandleCreated += (_, _) => Sigdir();
        return lv;
    }

    Button Dugme(string metin, bool birincil, Action a)
    {
        var b = new Button
        {
            Text = metin, AutoSize = true, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Font = Tema.F(9.75f, FontStyle.Regular, "Segoe UI Semibold"),
            Padding = new Padding(12, 6, 12, 6), Margin = new Padding(8, 0, 0, 0),
            BackColor = birincil ? Tema.Vurgu : Color.White, ForeColor = birincil ? Color.White : Tema.YaziRengi,
        };
        b.FlatAppearance.BorderColor = birincil ? Tema.Vurgu : Color.FromArgb(209, 213, 219);
        b.FlatAppearance.MouseOverBackColor = birincil ? Color.FromArgb(29, 78, 216) : Color.FromArgb(243, 244, 246);
        b.Click += (_, _) => a();
        return b;
    }

    void SekmeCiz(object? s, PaintEventArgs e)
    {
        var b = (Button)s!;
        if ((int)b.Tag! != _secili) return;
        using var br = new SolidBrush(Tema.Vurgu);
        e.Graphics.FillRectangle(br, 8, b.Height - 3, b.Width - 16, 3);
    }

    public void SekmeSec(int i)
    {
        _secili = i;
        _icerik.Controls.Clear();
        if (i == 0) _icerik.Controls.Add(_uyarilar);
        else if (i == 1) _icerik.Controls.Add(_olaylar);
        else { _icerik.Controls.Add(_cokmeler); _icerik.Controls.Add(_kutular); }
        foreach (var b in _sekmeler) { b.ForeColor = (int)b.Tag! == i ? Tema.Vurgu : Tema.Soluk; b.Invalidate(); }
    }

    void Bilgi(string m) { _bant.Alt = m; _bant.Invalidate(); }

    public void Yenile()
    {
        if (IsDisposed || !Visible) return;
        var v = _veri();
        var durum = v.Durum;
        var diskler = durum == null ? new List<DiskDurum>() :
            Rapor.Sirala(durum.Diskler.Values).Where(d => d.SonDurum != "bağlı değil" || d.SonGorulme > DateTime.Now.AddDays(-7)).ToList();

        // başlık
        _bant.Seviye = v.GenelSeviye;
        _bant.Baslik = "Disk sağlığı: " + v.GenelSeviye switch { 2 => "KRİTİK", 1 => "DİKKAT", 0 => "İYİ", _ => "veri bekleniyor" };
        _bant.Alt = durum?.SonOlcum is DateTime z
            ? $"Son SMART kontrolü {z:dd.MM.yyyy HH:mm}  ·  her {Ayarlar.Yukle().AralikDakika} dakikada bir  ·  smartctl {durum.SmartctlSurum}" + (durum.Yetkili ? "" : "  ·  yönetici hakkı YOK")
            : "Henüz SMART ölçümü yapılmadı";
        var bagli = diskler.Where(d => d.SonDurum != "bağlı değil").ToList();
        _bant.Ozet = new()
        {
            ($"{bagli.Count} disk bağlı", -1),
            ($"{bagli.Count(d => d.SonDurum == "ölçüldü" && d.Seviye == 0)} iyi", 0),
        };
        int dk = bagli.Count(d => d.SonDurum is "ölçüldü" or "uykuda" && d.Seviye == 1);
        int kr = bagli.Count(d => d.SonDurum is "ölçüldü" or "uykuda" && d.Seviye == 2);
        if (dk > 0) _bant.Ozet.Add(($"{dk} dikkat", 1));
        if (kr > 0) _bant.Ozet.Add(($"{kr} kritik", 2));
        int uyku = bagli.Count(d => d.SonDurum == "uykuda");
        if (uyku > 0) _bant.Ozet.Add(($"{uyku} uykuda", -1));
        int yok = bagli.Count(d => d.SonDurum is "desteklenmiyor" or "yetki yok");
        if (yok > 0) _bant.Ozet.Add(($"{yok} SMART okunamıyor", -1));
        if (!v.GorevVar) _bant.Ozet.Add(("yönetici görevi kurulu değil", 1));
        _bant.Invalidate();

        // kartlar
        _kartlar.SuspendLayout();
        while (_kartlar.Controls.Count > diskler.Count) { var c = _kartlar.Controls[^1]; _kartlar.Controls.Remove(c); c.Dispose(); }
        while (_kartlar.Controls.Count < diskler.Count) _kartlar.Controls.Add(new DiskKarti());
        for (int i = 0; i < diskler.Count; i++) ((DiskKarti)_kartlar.Controls[i]).Ayarla(diskler[i]);
        _kartlar.ResumeLayout();

        // uyarılar
        var tum = (durum?.Uyarilar ?? new()).Select(u => (u, onayli: u.No <= v.Tepsi.OnaylananSmartNo))
            .Concat(v.Tepsi.OlayUyarilari.Select(u => (u, onayli: u.No <= v.Tepsi.OnaylananOlayNo)))
            .OrderByDescending(x => x.u.Zaman).Take(300).ToList();
        _uyarilar.BeginUpdate();
        _uyarilar.Items.Clear();
        var kalin = new Font(Tema.Normal, FontStyle.Bold);
        foreach (var (u, onayli) in tum)
        {
            var it = new ListViewItem(u.Zaman.ToString("dd.MM HH:mm"), u.Seviye.ToString());
            it.SubItems.Add(Seviyeler.Ad(u.Seviye));
            it.SubItems.Add(u.Kaynak == "SMART" ? "SMART" : "Olay günlüğü");
            it.SubItems.Add(u.Disk);
            it.SubItems.Add(u.Metin);
            it.ToolTipText = u.Metin;
            if (!onayli) it.Font = kalin; else it.ForeColor = Tema.Soluk;
            _uyarilar.Items.Add(it);
        }
        if (tum.Count == 0) _uyarilar.Items.Add(new ListViewItem("—", "0") { SubItems = { "", "", "", "Uyarı yok" } });
        _uyarilar.EndUpdate();
        int onaysiz = tum.Count(x => !x.onayli);
        _sekmeler[0].Text = onaysiz > 0 ? $"Uyarılar ({onaysiz} yeni)" : "Uyarılar";

        // olay grupları
        _olaylar.BeginUpdate();
        _olaylar.Items.Clear();
        if (v.Ozet != null)
        {
            foreach (var gr in v.Ozet.DiskGruplari.OrderByDescending(x => x.Son))
            {
                var it = new ListViewItem(Seviyeler.Ad(gr.Seviye), gr.Seviye.ToString());
                it.SubItems.Add(gr.Son.ToString("dd.MM HH:mm"));
                it.SubItems.Add(gr.Adet.ToString("N0", CultureInfo.GetCultureInfo("tr-TR")));
                it.SubItems.Add($"{gr.Saglayici} {gr.Id}");
                it.SubItems.Add(OlayIzleyici.Aciklama(gr.Saglayici, gr.Id));
                it.SubItems.Add(gr.Hedef);
                it.ToolTipText = gr.Ornek.Length > 600 ? gr.Ornek[..600] + "…" : gr.Ornek;
                _olaylar.Items.Add(it);
            }
            _sekmeler[1].Text = $"Disk ve dosya sistemi kayıtları (son {v.Ozet.Gun} gün)";
        }
        _olaylar.EndUpdate();

        // çökmeler
        _cokmeler.BeginUpdate();
        _cokmeler.Items.Clear();
        if (v.Ozet != null)
        {
            foreach (var (zaman, kod) in v.Ozet.SonBugcheckler)
            {
                var it = new ListViewItem(zaman.ToString("dd.MM.yyyy HH:mm"), "2");
                it.SubItems.Add(kod);
                it.SubItems.Add(BugcheckAdi.TryGetValue(kod, out var ad) ? ad : "");
                _cokmeler.Items.Add(it);
            }
            _kutular.Kutular = new()
            {
                (v.Ozet.Bugcheck.ToString(), "MAVİ EKRAN", $"son {v.Ozet.Gun} gün · WER 1001", v.Ozet.Bugcheck > 0 ? 2 : 0),
                (v.Ozet.BeklenmedikKapanma.ToString(), "BEKLENMEDİK KAPANMA", "Kernel-Power 41", v.Ozet.BeklenmedikKapanma > 0 ? 1 : 0),
                (v.Ozet.DokumOlusmadi.ToString(), "DÖKÜM OLUŞTURULAMADI", $"volmgr 161 · oluşturulan: {v.Ozet.DokumOlustu} (162)", v.Ozet.DokumOlusmadi > 0 ? 1 : 0),
            };
            _kutular.Invalidate();
            _sekmeler[2].Text = $"Mavi ekranlar ({v.Ozet.Bugcheck})";
        }
        _cokmeler.EndUpdate();
        foreach (var b in _sekmeler) b.Invalidate();
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); Yenile(); }
}
