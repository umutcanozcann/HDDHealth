using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;

namespace HDDHealth;

/// <summary>Colors, fonts and drawing helpers.</summary>
static class Theme
{
    public static readonly Color Background = Color.FromArgb(243, 245, 249);
    public static readonly Color CardColor = Color.White;
    public static readonly Color Border = Color.FromArgb(226, 230, 236);
    public static readonly Color TextColor = Color.FromArgb(17, 24, 39);
    public static readonly Color Muted = Color.FromArgb(107, 114, 128);
    public static readonly Color Accent = Color.FromArgb(37, 99, 235);
    public static readonly Color Good = Color.FromArgb(22, 163, 74);
    public static readonly Color Caution = Color.FromArgb(217, 119, 6);
    public static readonly Color Critical = Color.FromArgb(220, 38, 38);
    public static readonly Color Unknown = Color.FromArgb(148, 163, 184);
    public static readonly Color Asleep = Color.FromArgb(99, 102, 241);

    public static Color Level(int s) => s switch { 2 => Critical, 1 => Caution, 0 => Good, _ => Unknown };
    public static Color LightFill(int s) => s switch
    {
        2 => Color.FromArgb(254, 226, 226), 1 => Color.FromArgb(254, 243, 199), 0 => Color.FromArgb(220, 252, 231), _ => Color.FromArgb(241, 245, 249),
    };
    public static Color DarkInk(int s) => s switch
    {
        2 => Color.FromArgb(153, 27, 27), 1 => Color.FromArgb(146, 64, 14), 0 => Color.FromArgb(21, 128, 61), _ => Color.FromArgb(71, 85, 105),
    };

    public static Font F(float size, FontStyle st = FontStyle.Regular, string name = "Segoe UI") => new(name, size, st, GraphicsUnit.Point);
    public static readonly Font Normal = F(9.75f);
    public static readonly Font Small = F(8.5f);
    public static readonly Font SmallBold = F(8.5f, FontStyle.Bold);
    public static readonly Font Title = F(10.5f, FontStyle.Regular, "Segoe UI Semibold");
    public static readonly Font Large = F(19f, FontStyle.Regular, "Segoe UI Semibold");
    public static readonly Font Temperature = F(18f, FontStyle.Regular, "Segoe UI Light");
    public static readonly Font Medium = F(16f, FontStyle.Regular, "Segoe UI Semibold");

    public static GraphicsPath Rounded(RectangleF r, float y)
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

    public static void DrawText(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags flags = 0) =>
        TextRenderer.DrawText(g, s, f, r, c, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | flags);

    public static Size Measure(Graphics g, string s, Font f) =>
        TextRenderer.MeasureText(g, s, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);

    /// <summary>Pill/chip: short text on a rounded background. Returns its width.</summary>
    public static int Pill(Graphics g, string s, Font f, Color fill, Color ink, int x, int y, int height)
    {
        var o = Measure(g, s, f);
        int w = o.Width + 16;
        using (var p = Rounded(new RectangleF(x, y, w, height), height / 2f))
        using (var b = new SolidBrush(fill))
            g.FillPath(b, p);
        DrawText(g, s, f, ink, new Rectangle(x, y, w, height), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        return w;
    }

    /// <summary>State symbol: colored circle with a white mark (✓, !, ✕, –).</summary>
    public static void StateCircle(Graphics g, RectangleF r, int s)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var b = new SolidBrush(Level(s))) g.FillEllipse(b, r);
        float k = r.Width;
        using var pen = new Pen(Color.White, Math.Max(1.6f, k * 0.13f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        float x = r.X, y = r.Y;
        switch (s)
        {
            case 0:
                g.DrawLines(pen, new[] { new PointF(x + k * .28f, y + k * .52f), new PointF(x + k * .44f, y + k * .67f), new PointF(x + k * .72f, y + k * .35f) });
                break;
            case 1:
                g.DrawLine(pen, x + k * .5f, y + k * .26f, x + k * .5f, y + k * .56f);
                using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, x + k * .5f - k * .075f, y + k * .68f, k * .15f, k * .15f);
                break;
            case 2:
                g.DrawLine(pen, x + k * .33f, y + k * .33f, x + k * .67f, y + k * .67f);
                g.DrawLine(pen, x + k * .67f, y + k * .33f, x + k * .33f, y + k * .67f);
                break;
            default:
                g.DrawLine(pen, x + k * .3f, y + k * .5f, x + k * .7f, y + k * .5f);
                break;
        }
    }

    public static Icon MakeIcon(int s, int size)
    {
        using var bmp = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            StateCircle(g, new RectangleF(0.5f, 0.5f, size - 1.5f, size - 1.5f), s);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    public static Bitmap Dot(int s, int size = 12)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var b = new SolidBrush(Level(s));
        g.FillEllipse(b, 1, 1, size - 2, size - 2);
        return bmp;
    }
}

/// <summary>Plain, light renderer for the tray menu.</summary>
sealed class MenuRenderer : ToolStripProfessionalRenderer
{
    public MenuRenderer() : base(new Palette()) { RoundedEdges = false; }

    sealed class Palette : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Color.White;
        public override Color ImageMarginGradientBegin => Color.White;
        public override Color ImageMarginGradientMiddle => Color.White;
        public override Color ImageMarginGradientEnd => Color.White;
        public override Color MenuBorder => Theme.Border;
        public override Color MenuItemBorder => Color.FromArgb(191, 219, 254);
        public override Color MenuItemSelected => Color.FromArgb(239, 246, 255);
        public override Color SeparatorDark => Theme.Border;
        public override Color SeparatorLight => Color.White;
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (!e.Item.Enabled) e.TextColor = Theme.Muted;
        base.OnRenderItemText(e);
    }
}

/// <summary>Card of one disk.</summary>
sealed class DiskCard : Control
{
    DiskState? _d;
    readonly ToolTip _tip = new() { InitialDelay = 300, AutoPopDelay = 30000 };
    public const int CardWidth = 372, CardHeight = 236;

    public DiskCard()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(CardWidth, CardHeight);
        Margin = new Padding(8);
        BackColor = Theme.Background;
    }

    public void SetDisk(DiskState d)
    {
        _d = d;
        var tip = $"{d.Model}\n{L.T("Serial")}: {d.Serial}\n{L.T("Firmware")}: {d.Firmware}\n{L.T("Device")}: {d.Device} -d {d.DeviceType}\n{L.T("Bus")}: {L.T(d.BusType)} · {Report.FormatSize(d.Bytes)}";
        if (d.Values.Count > 0) tip += "\n\n" + string.Join("\n", d.Values.Select(x => $"{x.Key} = {x.Value}"));
        if (d.MotorText() != null)
            tip += "\n\n" + L.F("Power mode (ATA CHECK POWER MODE): {0}", $"{d.PowerMode} (0x{d.PowerModeCode ?? 0:X2})") +
                     "\n" + L.T("If this disk does not report \"spinning, heads parked\" separately (0xFF/0x80),\nparking shows only as a rise of counter 193.");
        _tip.SetToolTip(this, tip);
        Invalidate();
    }

    static int ShownLevel(DiskState d) => d.State switch { "measured" or "asleep" => d.Level, "unreadable" or "timeout" => 1, _ => -1 };

    (string Text, Color Background, Color Ink) StatePill(DiskState d) => d.State switch
    {
        "measured" => (Levels.Name(d.Level), Theme.LightFill(d.Level), Theme.DarkInk(d.Level)),
        "asleep" => (L.T("ASLEEP"), Color.FromArgb(224, 231, 255), Color.FromArgb(55, 48, 163)),
        "no permission" => (L.T("NO PERMISSION"), Theme.LightFill(-1), Theme.DarkInk(-1)),
        "not supported" => (L.T("NO SMART"), Theme.LightFill(-1), Theme.DarkInk(-1)),
        "disconnected" => (L.T("DISCONNECTED"), Theme.LightFill(-1), Theme.DarkInk(-1)),
        "unreadable" => (L.T("UNREADABLE"), Theme.LightFill(1), Theme.DarkInk(1)),
        "timeout" => (L.T("NO ANSWER"), Theme.LightFill(1), Theme.DarkInk(1)),
        _ => (d.State.ToUpperInvariant(), Theme.LightFill(-1), Theme.DarkInk(-1)),
    };

    List<(string Text, int Level)> Chips(DiskState d)
    {
        var l = new List<(string, int)>();
        long? V(string k) => d.Values.TryGetValue(k, out var v) ? v : null;
        if (V("a5") is long a5) l.Add((L.F("Reallocated  {0}", a5), a5 > 0 ? 2 : 0));
        if (V("a197") is long a197) l.Add((L.F("Pending  {0}", a197), a197 > 0 ? 1 : 0));
        if (V("a198") is long a198) l.Add((L.F("Uncorrectable  {0}", a198), a198 > 0 ? 2 : 0));
        if (V("a199") is long a199) l.Add(($"CRC  {a199}", a199 > 0 ? 1 : 0));
        if (V("a187") is long a187 && a187 > 0) l.Add((L.F("Reported errors  {0}", a187), 2));
        if (V("a188") is long a188 && a188 > 0) l.Add((L.F("Timeouts  {0}", a188), 1));
        if (V("nvme_wear") is long u) l.Add((L.F("Wear  {0}%", u), u >= 100 ? 2 : u >= 90 ? 1 : 0));
        if (V("nvme_media") is long m) l.Add((L.F("Media errors  {0}", m), m > 0 ? 1 : 0));
        if (V("nvme_spare") is long y) l.Add((L.F("Spare  {0}%", y), 0));
        if (V("nvme_critical") is long kw) l.Add((L.F("Critical flags  {0}", kw), kw != 0 ? 2 : 0));
        if (V("nvme_unsafe_shutdowns") is long gk) l.Add((L.F("Unsafe shutdowns  {0:N0}", gk), -1));
        if (V("scsi_defects") is long sk) l.Add((L.F("Defect list  {0}", sk), sk > 0 ? 1 : 0));
        return l;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Background);
        if (_d == null) return;
        var d = _d;
        bool dimmed = d.State == "disconnected";
        int s = ShownLevel(d);

        var card = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
        using (var p = Theme.Rounded(card, 10))
        {
            using (var b = new SolidBrush(dimmed ? Color.FromArgb(248, 250, 252) : Theme.CardColor)) g.FillPath(b, p);
            var previousClip = g.Clip;
            g.SetClip(p);
            using (var b = new SolidBrush(Theme.Level(s))) g.FillRectangle(b, 0, 0, 6, Height);
            g.Clip = previousClip;
            using var k = new Pen(Theme.Border);
            g.DrawPath(k, p);
        }

        int x0 = 22, right = Width - 16;
        // state pill
        var pill = StatePill(d);
        var pillSize = Theme.Measure(g, pill.Text, Theme.SmallBold);
        int pillX = right - pillSize.Width - 16;
        Theme.Pill(g, pill.Text, Theme.SmallBold, pill.Background, pill.Ink, pillX, 16, 22);

        // drive letters
        var letter = string.IsNullOrEmpty(d.Letters) ? "—" : d.Letters;
        var letterFont = letter.Length > 3 ? Theme.Medium : Theme.Large;
        var letterSize = Theme.Measure(g, letter, letterFont);
        Theme.DrawText(g, letter, letterFont, dimmed ? Theme.Muted : Theme.TextColor, new Rectangle(x0, 12, letterSize.Width + 2, 36), TextFormatFlags.VerticalCenter);

        int mx = x0 + letterSize.Width + 12;
        Theme.DrawText(g, string.IsNullOrWhiteSpace(d.Model) ? "?" : d.Model, Theme.Title, dimmed ? Theme.Muted : Theme.TextColor, new Rectangle(mx, 13, pillX - mx - 8, 20));
        Theme.DrawText(g, d.Serial, Theme.Small, Theme.Muted, new Rectangle(mx, 33, pillX - mx - 8, 16));

        // temperature
        if (d.State == "measured" && d.Temperature is int t && t > 0)
        {
            int ts = d.Reasons.ContainsKey("temperature") ? d.Level : 0;
            var tm = $"{t}°C";
            var to = Theme.Measure(g, tm, Theme.Temperature);
            Theme.DrawText(g, tm, Theme.Temperature, ts > 0 ? Theme.Level(ts) : Theme.TextColor, new Rectangle(right - to.Width - 2, 44, to.Width + 4, 34));
        }

        // info line
        var info = new List<string> { L.T(d.BusType), Report.FormatSize(d.Bytes) };
        if (!string.IsNullOrEmpty(d.RotationRate)) info.Add(d.RotationRate);
        else if (d.Ssd && d.State == "measured") info.Add("SSD");
        if (d.PowerOnHours is long h && h > 0) info.Add(L.F("{0:N0} h", h));
        Theme.DrawText(g, string.Join(" · ", info.Where(x => !string.IsNullOrEmpty(x))), Theme.Normal, Theme.Muted, new Rectangle(x0, 60, right - x0 - 66, 20));

        // chips
        int cx = x0, cy = 90;
        foreach (var (m, cs) in Chips(d))
        {
            var w = Theme.Measure(g, m, Theme.Small).Width + 16;
            if (cx + w > right) { cx = x0; cy += 28; }
            if (cy > Height - 94) break;
            var fill = cs > 0 ? Theme.LightFill(cs) : Color.FromArgb(241, 245, 249);
            var ink = cs > 0 ? Theme.DarkInk(cs) : Color.FromArgb(51, 65, 85);
            cx += Theme.Pill(g, m, Theme.Small, fill, ink, cx, cy, 22) + 6;
        }

        // motor / head parking line (spinning disks only)
        var motor = d.MotorText();
        var parkText = d.ParkText(DateTime.Now);
        if ((motor != null || parkText != null) && d.State is "measured" or "asleep")
        {
            bool stopped = d.PowerModeCode is 0 or 1;
            int my = Height - 74;
            var color = stopped ? Theme.Asleep : Color.FromArgb(14, 116, 144);
            using (var b = new SolidBrush(color)) g.FillEllipse(b, x0, my + 5, 8, 8);
            var parts = string.Join("  ·  ", new[] { motor, parkText }.Where(x => x != null));
            Theme.DrawText(g, parts, Theme.Small, Color.FromArgb(51, 65, 85), new Rectangle(x0 + 14, my, right - x0 - 14, 18));
        }

        // description
        string description;
        Color descriptionColor;
        switch (d.State)
        {
            case "measured":
                if (d.Reasons.Count == 0 && d.DeviceType == "scsi" && d.Values.Count == 0)
                { description = L.T("Only an overall health bit (no detailed SMART)"); descriptionColor = Theme.Muted; }
                else if (d.Reasons.Count == 0) { description = L.T(d.HealthPassed == false ? "SMART health test failed" : d.HealthPassed == true ? "No problems found · SMART health test passed" : "No problems found"); descriptionColor = Theme.Good; }
                else { description = string.Join(" · ", d.Reasons.Values.Select(n => n.Show())); descriptionColor = Theme.Level(d.Level); }
                break;
            case "asleep": description = L.T("Disk is asleep and was not woken (showing the last values)"); descriptionColor = Theme.Asleep; break;
            case "no permission": description = L.T("The administrator measurement task is not installed; SMART could not be read"); descriptionColor = Theme.Muted; break;
            case "not supported": description = L.T("This device or USB bridge provides no SMART data"); descriptionColor = Theme.Muted; break;
            case "disconnected": description = L.T("Not connected right now"); descriptionColor = Theme.Muted; break;
            case "unreadable": description = L.T("SMART data can no longer be read; retrying at every check"); descriptionColor = Theme.Caution; break;
            case "timeout": description = L.T("smartctl did not answer (the disk or USB bridge may be hanging)"); descriptionColor = Theme.Caution; break;
            default: description = d.State; descriptionColor = Theme.Muted; break;
        }
        Theme.DrawText(g, description, d.State == "measured" && d.Reasons.Count > 0 ? Theme.SmallBold : Theme.Small, descriptionColor, new Rectangle(x0, Height - 50, right - x0, 18));

        var lower = (d.LastReadTime is DateTime z ? L.F("Last read {0}", L.Long(z)) : L.T("Not read yet")) + $"   ·   {d.Device}{(string.IsNullOrEmpty(d.DeviceType) ? "" : " -d " + d.DeviceType)}";
        if (d.State == "disconnected" && d.LastSeen is DateTime sg) lower = L.F("Last seen {0}", L.Long(sg));
        Theme.DrawText(g, lower, Theme.Small, Color.FromArgb(156, 163, 175), new Rectangle(x0, Height - 28, right - x0, 16));
    }
}

/// <summary>Top band: overall state, summary and buttons.</summary>
sealed class HeaderBand : Panel
{
    public int Level = -1;
    public string Title = "", Subtitle = "";
    public List<(string Text, int Level)> Summary = new();

    public HeaderBand()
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
        using (var k = new Pen(Theme.Border)) g.DrawLine(k, 0, Height - 1, Width, Height - 1);
        Theme.StateCircle(g, new RectangleF(24, 22, 56, 56), Level);
        Theme.DrawText(g, Title, Theme.F(17f, FontStyle.Regular, "Segoe UI Semibold"), Theme.TextColor, new Rectangle(98, 16, Width - 640, 34));
        Theme.DrawText(g, Subtitle, Theme.Normal, Theme.Muted, new Rectangle(100, 50, Width - 640, 20));
        int x = 100;
        foreach (var (m, s) in Summary)
            x += Theme.Pill(g, m, Theme.Small, s >= 0 ? Theme.LightFill(s) : Color.FromArgb(241, 245, 249), s >= 0 ? Theme.DarkInk(s) : Color.FromArgb(51, 65, 85), x, 74, 20) + 6;
    }
}

/// <summary>Large number boxes on the blue screen tab.</summary>
sealed class NumberBoxes : Control
{
    public List<(string Number, string Label, string Subtitle, int Level)> Boxes = new();

    public NumberBoxes()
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
        foreach (var (number, label, lower, s) in Boxes)
        {
            var r = new RectangleF(x, 10, w, 84);
            using (var p = Theme.Rounded(r, 10))
            {
                using (var b = new SolidBrush(Theme.LightFill(s))) g.FillPath(b, p);
            }
            Theme.DrawText(g, number, Theme.F(24f, FontStyle.Regular, "Segoe UI Semibold"), Theme.DarkInk(s), new Rectangle(x + 16, 16, w - 24, 42));
            Theme.DrawText(g, label, Theme.SmallBold, Theme.DarkInk(s), new Rectangle(x + 18, 58, w - 24, 16));
            Theme.DrawText(g, lower, Theme.Small, Theme.Muted, new Rectangle(x + 18, 74, w - 24, 16));
            x += w + 12;
        }
    }
}

sealed record WindowData(StatusFile? Status, TrayState Tray, EventWatcher.Summary? Summary, bool TaskExists, int OverallLevel);

/// <summary>Status window.</summary>
sealed class StatusForm : Form
{
    readonly Func<WindowData> _data;
    readonly HeaderBand _header = new();
    readonly FlowLayoutPanel _cards = new() { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(16, 12, 16, 12), BackColor = Theme.Background };
    readonly ListView _warningList = MakeList(("Time", 120), ("Level", 90), ("Source", 110), ("Disk", 330), ("Description", 520));
    readonly ListView _eventList = MakeList(("Level", 90), ("Latest", 110), ("Count", 70), ("Record", 210), ("Description", 300), ("Disk at the time of the event", 420));
    readonly ListView _crashList = MakeList(("Date", 160), ("Code", 90), ("Meaning", 420));
    readonly NumberBoxes _boxes = new();
    readonly Panel _content = new() { Dock = DockStyle.Fill, BackColor = Color.White };
    readonly List<Button> _tabs = new();
    readonly Dictionary<string, Bitmap> _dots = new();
    int _selected;

    static readonly Dictionary<string, string> BugcheckNames = new()
    {
        ["0xA"] = "IRQL_NOT_LESS_OR_EQUAL", ["0x1A"] = "MEMORY_MANAGEMENT", ["0x1E"] = "KMODE_EXCEPTION_NOT_HANDLED",
        ["0x50"] = "PAGE_FAULT_IN_NONPAGED_AREA", ["0x7E"] = "SYSTEM_THREAD_EXCEPTION_NOT_HANDLED", ["0xBE"] = "ATTEMPTED_WRITE_TO_READONLY_MEMORY",
        ["0x12B"] = "FAULTY_HARDWARE_CORRUPTED_PAGE", ["0x139"] = "KERNEL_SECURITY_CHECK_FAILURE", ["0x1C7"] = "STORE_DATA_STRUCTURE_CORRUPTION",
        ["0x3B"] = "SYSTEM_SERVICE_EXCEPTION", ["0xEF"] = "CRITICAL_PROCESS_DIED", ["0x133"] = "DPC_WATCHDOG_VIOLATION",
        ["0xD1"] = "DRIVER_IRQL_NOT_LESS_OR_EQUAL", ["0x124"] = "WHEA_UNCORRECTABLE_ERROR", ["0x7A"] = "KERNEL_DATA_INPAGE_ERROR",
        ["0x77"] = "KERNEL_STACK_INPAGE_ERROR", ["0xF4"] = "CRITICAL_OBJECT_TERMINATION",
    };

    public StatusForm(Func<WindowData> data, Action acknowledge, Action check, Action<string> setLanguage, Icon icon)
    {
        _data = data;
        Text = "HDDHealth";
        Icon = icon;
        Font = Theme.Normal;
        BackColor = Theme.Background;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1250, 880);
        MinimumSize = new Size(820, 600);
        DoubleBuffered = true;

        // buttons (right side of the top band)
        var buttons = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Color.White, Anchor = AnchorStyles.Top | AnchorStyles.Right };
        _header.Resize += (_, _) => buttons.Location = new Point(_header.Width - buttons.Width - 20, 30);
        buttons.SizeChanged += (_, _) => buttons.Location = new Point(_header.Width - buttons.Width - 20, 30);
        buttons.Controls.Add(MakeButton(L.T("Check now"), true, () => { check(); ShowInfo(L.T("SMART check started; the result appears in a few seconds.")); }));
        buttons.Controls.Add(MakeButton(L.T("Acknowledge warnings"), false, () => { acknowledge(); RefreshView(); }));
        buttons.Controls.Add(MakeButton(L.T("Data folder"), false, () => Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Paths.DataDir + "\"") { UseShellExecute = true })));
        // Shows the other language, in that language: one click switches the whole program
        var other = L.Languages.First(x => x.Code != L.Lang);
        buttons.Controls.Add(MakeButton(other.Name, false, () => setLanguage(other.Code)));
        _header.Controls.Add(buttons);

        // lower part: tabs
        var lower = new Panel { Dock = DockStyle.Bottom, Height = 330, BackColor = Color.White, Padding = new Padding(16, 0, 16, 12) };
        var tabBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Color.White, Padding = new Padding(0, 6, 0, 0) };
        foreach (var (name, i) in new[] { (L.T("Warnings"), 0), (L.T("Disk and file system records"), 1), (L.T("Blue screens"), 2) })
        {
            var b = new Button
            {
                Text = name, AutoSize = true, FlatStyle = FlatStyle.Flat, Font = Theme.Title, Cursor = Cursors.Hand,
                Padding = new Padding(10, 4, 10, 4), Margin = new Padding(0, 0, 4, 0), BackColor = Color.White, Tag = i,
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(243, 244, 246);
            b.Paint += PaintTab;
            b.Click += (_, _) => SelectTab((int)b.Tag!);
            _tabs.Add(b);
            tabBar.Controls.Add(b);
        }
        var topLine = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.Border };
        lower.Controls.Add(_content);
        lower.Controls.Add(tabBar);
        lower.Controls.Add(topLine);

        var splitter = new Splitter { Dock = DockStyle.Bottom, Height = 5, BackColor = Theme.Background, Cursor = Cursors.HSplit };

        Controls.Add(_cards);
        Controls.Add(splitter);
        Controls.Add(lower);
        Controls.Add(_header);

        foreach (var lv in new[] { _warningList, _eventList, _crashList })
        {
            var il = new ImageList { ImageSize = new Size(14, 26), ColorDepth = ColorDepth.Depth32Bit };
            for (int s = -1; s <= 2; s++)
            {
                var bmp = new Bitmap(14, 26);
                using (var g = Graphics.FromImage(bmp)) { g.SmoothingMode = SmoothingMode.AntiAlias; using var br = new SolidBrush(Theme.Level(s)); g.FillEllipse(br, 2, 8, 10, 10); }
                il.Images.Add(s.ToString(), bmp);
            }
            lv.SmallImageList = il;
        }
        SelectTab(0);
        FormClosing += (_, e) => { if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); } };
    }

    static ListView MakeList(params (string Name, int Width)[] columns)
    {
        var lv = new ListView
        {
            View = View.Details, FullRowSelect = true, Dock = DockStyle.Fill, BorderStyle = BorderStyle.None,
            HeaderStyle = ColumnHeaderStyle.Nonclickable, Font = Theme.Normal, ShowItemToolTips = true,
        };
        foreach (var (name, width) in columns) lv.Columns.Add(L.T(name), width);
        // The last column fills the remaining width, so no empty horizontal scroll bar appears.
        void FitLastColumn()
        {
            if (lv.Columns.Count == 0 || lv.ClientSize.Width <= 0) return;
            int others = 0;
            for (int i = 0; i < lv.Columns.Count - 1; i++) others += lv.Columns[i].Width;
            lv.Columns[^1].Width = Math.Max(120, lv.ClientSize.Width - others - 4);
        }
        lv.Resize += (_, _) => FitLastColumn();
        lv.HandleCreated += (_, _) => FitLastColumn();
        return lv;
    }

    Button MakeButton(string text, bool primary, Action a)
    {
        var b = new Button
        {
            Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Font = Theme.F(9.75f, FontStyle.Regular, "Segoe UI Semibold"),
            Padding = new Padding(12, 6, 12, 6), Margin = new Padding(8, 0, 0, 0),
            BackColor = primary ? Theme.Accent : Color.White, ForeColor = primary ? Color.White : Theme.TextColor,
        };
        b.FlatAppearance.BorderColor = primary ? Theme.Accent : Color.FromArgb(209, 213, 219);
        b.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(29, 78, 216) : Color.FromArgb(243, 244, 246);
        b.Click += (_, _) => a();
        return b;
    }

    void PaintTab(object? s, PaintEventArgs e)
    {
        var b = (Button)s!;
        if ((int)b.Tag! != _selected) return;
        using var br = new SolidBrush(Theme.Accent);
        e.Graphics.FillRectangle(br, 8, b.Height - 3, b.Width - 16, 3);
    }

    public void SelectTab(int i)
    {
        _selected = i;
        _content.Controls.Clear();
        if (i == 0) _content.Controls.Add(_warningList);
        else if (i == 1) _content.Controls.Add(_eventList);
        else { _content.Controls.Add(_crashList); _content.Controls.Add(_boxes); }
        foreach (var b in _tabs) { b.ForeColor = (int)b.Tag! == i ? Theme.Accent : Theme.Muted; b.Invalidate(); }
    }

    void ShowInfo(string m) { _header.Subtitle = m; _header.Invalidate(); }

    public void RefreshView()
    {
        if (IsDisposed || !Visible) return;
        var v = _data();
        var status = v.Status;
        var disks = status == null ? new List<DiskState>() :
            Report.Sort(status.Disks.Values).Where(d => d.State != "disconnected" || d.LastSeen > DateTime.Now.AddDays(-7)).ToList();

        // header
        _header.Level = v.OverallLevel;
        _header.Title = L.F("Disk health: {0}", v.OverallLevel >= 0 ? Levels.Name(v.OverallLevel) : L.T("waiting for data"));
        _header.Subtitle = status?.LastMeasurement is DateTime z
            ? L.F("Last SMART check {0}  ·  every {1} minutes  ·  smartctl {2}", L.Long(z), Settings.Load().IntervalMinutes, status.SmartctlVersion) + (status.Elevated ? "" : "  ·  " + L.T("NO administrator rights"))
            : L.T("No SMART measurement yet");
        var connected = disks.Where(d => d.State != "disconnected").ToList();
        _header.Summary = new()
        {
            (L.F("{0} connected", connected.Count), -1),
            (L.F("{0} good", connected.Count(d => d.State == "measured" && d.Level == 0)), 0),
        };
        int cautionCount = connected.Count(d => d.State is "measured" or "asleep" && d.Level == 1);
        int criticalCount = connected.Count(d => d.State is "measured" or "asleep" && d.Level == 2);
        if (cautionCount > 0) _header.Summary.Add((L.F("{0} caution", cautionCount), 1));
        if (criticalCount > 0) _header.Summary.Add((L.F("{0} critical", criticalCount), 2));
        int asleep = connected.Count(d => d.State == "asleep");
        if (asleep > 0) _header.Summary.Add((L.F("{0} asleep", asleep), -1));
        int unreadable = connected.Count(d => d.State is "not supported" or "no permission");
        if (unreadable > 0) _header.Summary.Add((L.F("{0} without SMART", unreadable), -1));
        if (!v.TaskExists) _header.Summary.Add((L.T("administrator task not installed"), 1));
        _header.Invalidate();

        // cards
        _cards.SuspendLayout();
        while (_cards.Controls.Count > disks.Count) { var c = _cards.Controls[^1]; _cards.Controls.Remove(c); c.Dispose(); }
        while (_cards.Controls.Count < disks.Count) _cards.Controls.Add(new DiskCard());
        for (int i = 0; i < disks.Count; i++) ((DiskCard)_cards.Controls[i]).SetDisk(disks[i]);
        _cards.ResumeLayout();

        // warnings
        var all = (status?.Warnings ?? new()).Select(u => (u, acknowledged: u.No <= v.Tray.AcknowledgedSmartNo))
            .Concat(v.Tray.EventWarnings.Select(u => (u, acknowledged: u.No <= v.Tray.AcknowledgedEventNo)))
            .OrderByDescending(x => x.u.Time).Take(300).ToList();
        _warningList.BeginUpdate();
        _warningList.Items.Clear();
        var bold = new Font(Theme.Normal, FontStyle.Bold);
        foreach (var (u, acknowledged) in all)
        {
            var it = new ListViewItem(L.Short(u.Time), u.Level.ToString());
            it.SubItems.Add(Levels.Name(u.Level));
            it.SubItems.Add(u.Source == "SMART" ? "SMART" : L.T("Event log"));
            it.SubItems.Add(u.Disk);
            it.SubItems.Add(u.Text.Show());
            it.ToolTipText = u.Text.Show();
            if (!acknowledged) it.Font = bold; else it.ForeColor = Theme.Muted;
            _warningList.Items.Add(it);
        }
        if (all.Count == 0) _warningList.Items.Add(new ListViewItem("—", "0") { SubItems = { "", "", "", L.T("No warnings") } });
        _warningList.EndUpdate();
        int unacknowledged = all.Count(x => !x.acknowledged);
        _tabs[0].Text = unacknowledged > 0 ? L.F("Warnings ({0} new)", unacknowledged) : L.T("Warnings");

        // event groups
        _eventList.BeginUpdate();
        _eventList.Items.Clear();
        if (v.Summary != null)
        {
            foreach (var gr in v.Summary.DiskGroups.OrderByDescending(x => x.LastTime))
            {
                var it = new ListViewItem(Levels.Name(gr.Level), gr.Level.ToString());
                it.SubItems.Add(L.Short(gr.LastTime));
                it.SubItems.Add(gr.Count.ToString("N0", L.Culture));
                it.SubItems.Add($"{gr.Provider} {gr.Id}");
                it.SubItems.Add(L.T(EventWatcher.Describe(gr.Provider, gr.Id)));
                it.SubItems.Add(gr.Target);
                it.ToolTipText = gr.Sample.Length > 600 ? gr.Sample[..600] + "…" : gr.Sample;
                _eventList.Items.Add(it);
            }
            _tabs[1].Text = L.F("Disk and file system records (last {0} days)", v.Summary.Days);
        }
        _eventList.EndUpdate();

        // crashes
        _crashList.BeginUpdate();
        _crashList.Items.Clear();
        if (v.Summary != null)
        {
            foreach (var (time, code) in v.Summary.Bugchecks)
            {
                var it = new ListViewItem(L.Long(time), "2");
                it.SubItems.Add(code);
                it.SubItems.Add(BugcheckNames.TryGetValue(code, out var name) ? name : "");
                _crashList.Items.Add(it);
            }
            _boxes.Boxes = new()
            {
                (v.Summary.Bugcheck.ToString(), L.T("BLUE SCREENS"), L.F("last {0} days · WER 1001", v.Summary.Days), v.Summary.Bugcheck > 0 ? 2 : 0),
                (v.Summary.UnexpectedShutdowns.ToString(), L.T("UNEXPECTED SHUTDOWNS"), "Kernel-Power 41", v.Summary.UnexpectedShutdowns > 0 ? 1 : 0),
                (v.Summary.DumpsFailed.ToString(), L.T("FAILED CRASH DUMPS"), L.F("volmgr 161 · created: {0} (162)", v.Summary.DumpsCreated), v.Summary.DumpsFailed > 0 ? 1 : 0),
            };
            _boxes.Invalidate();
            _tabs[2].Text = L.F("Blue screens ({0})", v.Summary.Bugcheck);
        }
        _crashList.EndUpdate();
        foreach (var b in _tabs) b.Invalidate();
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); RefreshView(); }
}
