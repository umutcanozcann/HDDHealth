using System.Text;

namespace HDDHealth;

static class Program
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool AllowSetForegroundWindow(int processId);

    /// <summary>
    /// HDDHealth.exe            → system tray (normal rights)
    /// HDDHealth.exe --window    → tray, with the status window open
    /// HDDHealth.exe --measure   → one SMART measurement, updates status.json and exits
    /// HDDHealth.exe --report    → writes the state and the event summary to report.txt and exits
    /// </summary>
    [STAThread]
    static int Main(string[] args)
    {
        bool Has(string s) => args.Any(a => a.Equals(s, StringComparison.OrdinalIgnoreCase));
        Paths.MeasurementProcess = Has("--measure") || Has("--install") || Has("--uninstall") || Has("--stop");
        if (Has("--uninstall")) return Setup.Uninstall();
        if (Has("--stop")) return Setup.Stop();
        int ii = Array.FindIndex(args, a => a.Equals("--write-icon", StringComparison.OrdinalIgnoreCase));
        if (ii >= 0 && ii + 1 < args.Length) return Setup.WriteIcon(args[ii + 1]);
        if (Has("--install")) return Setup.Install();

        Paths.Prepare();
        // Language: --lang en|tr for one run, otherwise the choice saved by the tray (default: English)
        int li = Array.FindIndex(args, a => a.Equals("--lang", StringComparison.OrdinalIgnoreCase));
        L.Set(li >= 0 && li + 1 < args.Length ? args[li + 1] : Paths.MeasurementProcess ? "en" : Json.Read<TrayState>(Paths.TrayFile)?.Language);
        if (Has("--measure"))
            return Measurement.Run();

        if (args.Any(a => a.Equals("--report", StringComparison.OrdinalIgnoreCase)))
        {
            var settings = Settings.Load();
            var status = Json.Read<StatusFile>(Paths.StatusFile);
            var trayState = Json.Read<TrayState>(Paths.TrayFile);
            string? LetterToDisk(char h)
            {
                var d = status?.Disks.Values.FirstOrDefault(x => x.Letters.Split(' ').Contains(h + ":"));
                return d == null ? null : $"{d.Model} ({d.Serial})";
            }
            EventWatcher.Summary? summary = null;
            try { summary = new EventWatcher().Summarize(settings.CrashSummaryDays, LetterToDisk); } catch (Exception ex) { Log.Write("report", ex.Message); }
            File.WriteAllText(Path.Combine(Paths.TrayDir, "report.txt"), Report.Build(status, trayState, summary, settings), new UTF8Encoding(true));
            return 0;
        }

        int gi = Array.FindIndex(args, a => a.Equals("--screenshot", StringComparison.OrdinalIgnoreCase));
        if (gi >= 0)
        {
            // Draws the status window to a PNG without showing it (for checking or sharing the layout).
            ApplicationConfiguration.Initialize();
            var target = gi + 1 < args.Length ? args[gi + 1] : Path.Combine(Paths.TrayDir, "window.png");
            var settings = Settings.Load();
            var status = Json.Read<StatusFile>(Paths.StatusFile);
            var trayState = Json.Read<TrayState>(Paths.TrayFile) ?? new TrayState();
            string? LetterToDisk(char h)
            {
                var d = status?.Disks.Values.FirstOrDefault(x => x.Letters.Split(' ').Contains(h + ":"));
                return d == null ? null : $"{d.Model} ({d.Serial})";
            }
            EventWatcher.Summary? summary = null;
            if (!Has("--no-events"))
                try { summary = new EventWatcher().Summarize(settings.CrashSummaryDays, LetterToDisk); } catch { }
            int level = status?.Disks.Values.Where(d => d.State is "measured" or "asleep").Select(d => d.Level).DefaultIfEmpty(-1).Max() ?? -1;
            using var f = new StatusForm(() => new WindowData(status, trayState, summary, true, level), () => { }, () => { }, _ => { }, Theme.MakeIcon(level, 32))
            {
                StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000), ShowInTaskbar = false,
            };
            int tab = 0;
            var si = Array.FindIndex(args, a => a.Equals("--tab", StringComparison.OrdinalIgnoreCase));
            if (si >= 0 && si + 1 < args.Length) int.TryParse(args[si + 1], out tab);
            f.Show();
            f.SelectTab(tab);
            f.RefreshView();
            Application.DoEvents();
            using var bmp = new Bitmap(f.Width, f.Height);
            f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
            bmp.Save(target, System.Drawing.Imaging.ImageFormat.Png);
            return 0;
        }

        using var single = new Mutex(true, Paths.Installed ? @"Local\HDDHealth_Tray_Installed" : @"Local\HDDHealth_Tray", out bool first);
        // Starting the program again (Start menu) opens the window of the copy that is already running.
        using var show = new EventWaitHandle(false, EventResetMode.AutoReset, Paths.Installed ? @"Local\HDDHealth_Show_Installed" : @"Local\HDDHealth_Show");
        if (!first)
        {
            AllowSetForegroundWindow(-1); // lets the running copy come to the front
            show.Set();
            return 0;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new Tray(show, openWindow: Has("--window")));
        return 0;
    }
}
