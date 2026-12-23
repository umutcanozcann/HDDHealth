using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace HDDHealth;

/// <summary>Tray application: shows the state, watches the event log, raises notifications.</summary>
sealed class Tray : ApplicationContext
{
    readonly NotifyIcon _icon;
    readonly ContextMenuStrip _menu = new();
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 5000 };
    readonly Settings _settings = Settings.Load();
    readonly EventWatcher _events = new();
    readonly Icon[] _icons; // 0 gray, 1 green, 2 yellow, 3 red
    readonly Dictionary<string, DateTime> _lastBalloon = new();

    TrayState _trayState;
    StatusFile? _status;
    DateTime _statusWritten = DateTime.MinValue;
    EventWatcher.Summary? _summary;
    DateTime _lastEventScan = DateTime.MinValue, _lastSummary = DateTime.MinValue, _lastTrigger = DateTime.MinValue, _taskQueried = DateTime.MinValue;
    bool _eventsBusy, _summaryBusy, _taskExists;
    string _lastEventError = "";
    StatusForm? _form;

    public Tray(EventWaitHandle show, bool openWindow = false)
    {
        Paths.Prepare();
        int iconSize = Math.Max(16, SystemInformation.SmallIconSize.Width);
        _icons = Enumerable.Range(-1, 4).Select(s => Theme.MakeIcon(s, iconSize)).ToArray();
        _menu.Renderer = new MenuRenderer();
        _menu.Font = Theme.Normal;
        _menu.ImageScalingSize = new Size(14, 14);
        _trayState = Json.Read<TrayState>(Paths.TrayFile) ?? new TrayState();
        if (_trayState.LastEventRecord < 0)
        {
            // First run: old records must not cause warnings; the bookmark is the latest record.
            try { _trayState.LastEventRecord = EventWatcher.LastRecordNo(); } catch { _trayState.LastEventRecord = 0; }
            var d = Json.Read<StatusFile>(Paths.StatusFile);
            // Old SMART warnings are not announced again at the first start (except those of the last 24 hours)
            if (d != null) _trayState.LastNotifiedSmartNo = d.Warnings.Where(u => u.Time < DateTime.Now.AddHours(-24)).Select(u => u.No).DefaultIfEmpty(0).Max();
            SaveTray();
        }

        _icon = new NotifyIcon { Icon = _icons[0], Text = L.T("HDDHealth: starting"), ContextMenuStrip = _menu, Visible = true };
        _icon.DoubleClick += (_, _) => OpenWindow();
        _icon.BalloonTipClicked += (_, _) => OpenWindow();
        _menu.Opening += (_, _) => BuildMenu();
        _timer.Tick += async (_, _) => await OnTick();
        _timer.Start();
        Log.Write("tray", $"started (admin={Privilege.IsAdmin()})");
        BuildMenu();
        if (openWindow) OpenWindow();
        // The menu's handle is created here, on the UI thread, so that the signal can be handed over to it
        _ = _menu.Handle;
        ThreadPool.RegisterWaitForSingleObject(show, (_, _) =>
        {
            try { _menu.BeginInvoke(OpenWindow); } catch (InvalidOperationException) { }
        }, null, Timeout.Infinite, executeOnlyOnce: false);
        _ = OnTick();
    }

    // ---------------- loop ----------------

    async Task OnTick()
    {
        try
        {
            ReadStatus();
            var now = DateTime.Now;

            if (!_eventsBusy && (now - _lastEventScan).TotalSeconds >= _settings.EventScanSeconds)
            {
                _eventsBusy = true;
                _lastEventScan = now;
                try
                {
                    var toShow = await Task.Run(ScanEvents);
                    if (toShow.Count > 0) { Notify(L.T("Event log"), toShow); _form?.RefreshView(); }
                }
                finally { _eventsBusy = false; }
            }
            if (!_summaryBusy && (now - _lastSummary).TotalMinutes >= 60)
            {
                _summaryBusy = true;
                _lastSummary = now;
                try { _summary = await Task.Run(() => _events.Summarize(_settings.CrashSummaryDays, ResolveLetter)); _form?.RefreshView(); }
                catch (Exception ex) { Log.Write("tray", "summary error: " + ex.Message); }
                finally { _summaryBusy = false; }
            }
            MeasureIfStale(now);
            UpdateIcon();
        }
        catch (Exception ex) { Log.Write("tray", "loop error: " + ex); }
    }

    void ReadStatus()
    {
        try
        {
            if (!File.Exists(Paths.StatusFile)) return;
            var t = File.GetLastWriteTimeUtc(Paths.StatusFile);
            if (t == _statusWritten) return;
            var d = Json.Read<StatusFile>(Paths.StatusFile);
            if (d == null) return;
            _status = d;
            _statusWritten = t;
            if (d.LastWarningNo < _trayState.LastNotifiedSmartNo)
            {
                // status.json was created again (deleted or damaged): numbering restarted, so reset the counters
                Log.Write("tray", $"warning number in status.json went back ({_trayState.LastNotifiedSmartNo} → {d.LastWarningNo}); counters reset");
                _trayState.LastNotifiedSmartNo = 0;
                _trayState.AcknowledgedSmartNo = 0;
            }
            var fresh = d.Warnings.Where(u => u.No > _trayState.LastNotifiedSmartNo).ToList();
            if (fresh.Count > 0)
            {
                _trayState.LastNotifiedSmartNo = fresh.Max(u => u.No);
                SaveTray();
                Notify("SMART", fresh);
            }
            _form?.RefreshView();
        }
        catch (Exception ex) { Log.Write("tray", "status could not be read: " + ex.Message); }
    }

    List<Warning> ScanEvents()
    {
        var toShow = new List<Warning>();
        try
        {
            var events = _events.ReadNew(_trayState.LastEventRecord, ResolveLetter, out var last);
            _lastEventError = "";
            if (last == _trayState.LastEventRecord) return toShow;
            _trayState.LastEventRecord = last;
            if (events.Count > 0)
            {
                Log.AppendTsv(Paths.EventFile, "time\trecord\tprovider\tid\tlevel\ttarget\tmessage",
                    events.Select(o => string.Join("\t", o.Time.ToString("yyyy-MM-dd HH:mm:ss"), o.RecordNo, o.Provider, o.Id,
                        Levels.En(o.Level), o.Target, Shorten(o.Message.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '), 400))));
                var fresh = new List<Warning>();
                foreach (var g in events.GroupBy(o => (o.Provider, o.Id, o.Target)))
                {
                    var first = g.First();
                    var u = new Warning
                    {
                        No = ++_trayState.LastEventWarningNo,
                        Time = g.Max(o => o.Time),
                        Source = "Event",
                        Disk = string.IsNullOrEmpty(g.Key.Target) ? "-" : g.Key.Target,
                        Level = g.Max(o => o.Level),
                        Text = new Msg("{0} ({1} {2}) ×{3}", EventWatcher.Describe(g.Key.Provider, g.Key.Id), g.Key.Provider, g.Key.Id, g.Count()),
                    };
                    _trayState.EventWarnings.Add(u);
                    fresh.Add(u);
                    Log.Write("event", $"[{Levels.En(u.Level)}] {u.Disk}: {u.Text.En()}");
                }
                if (_trayState.EventWarnings.Count > 300) _trayState.EventWarnings.RemoveRange(0, _trayState.EventWarnings.Count - 300);
                // The same group shows a balloon only once in a while (every record is still kept)
                toShow = fresh.Where(u =>
                {
                    var k = u.Disk + "|" + string.Join(" ", u.Text.Args.Take(3));
                    // Same group: CRITICAL every 30 minutes, CAUTION every 6 hours
                    if (_lastBalloon.TryGetValue(k, out var t) && (DateTime.Now - t).TotalMinutes < (u.Level >= 2 ? 30 : 360)) return false;
                    _lastBalloon[k] = DateTime.Now;
                    return true;
                }).ToList();
                if (events.Any(o => o.Provider.Contains("WER") || o.Provider.Contains("Kernel-Power"))) _lastSummary = DateTime.MinValue;
            }
            SaveTray();
        }
        catch (Exception ex)
        {
            _lastEventError = ex.Message;
            Log.Write("tray", "event log could not be read: " + ex.Message);
        }
        return toShow;
    }

    void MeasureIfStale(DateTime now)
    {
        if ((now - _taskQueried).TotalMinutes >= 10)
        {
            _taskQueried = now;
            _taskExists = RunCommand("schtasks.exe", $"/query /tn \"{_settings.TaskName}\"") == 0;
        }
        var last = _status?.LastMeasurement;
        bool stale = last == null || (now - last.Value).TotalMinutes > _settings.IntervalMinutes + 5;
        if (!stale || (now - _lastTrigger).TotalMinutes < _settings.IntervalMinutes) return;
        _lastTrigger = now;
        TriggerMeasurement(automatic: true);
    }

    void TriggerMeasurement(bool automatic)
    {
        if (_taskExists && RunCommand("schtasks.exe", $"/run /tn \"{_settings.TaskName}\"") == 0)
        {
            Log.Write("tray", (automatic ? "measurement is stale, " : "") + "administrator task triggered");
            return;
        }
        if (Paths.Installed)
        {
            // In an installed copy only SYSTEM writes the data folder; without the task there is no unelevated measurement.
            Log.Write("tray", "measurement task not found or could not be started (" + _settings.TaskName + "); reinstall the program");
            return;
        }
        // No task: measure without elevation (disks that can be opened, such as NVMe; USB/SATA stay "no permission")
        try
        {
            Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--measure") { UseShellExecute = false, CreateNoWindow = true });
            Log.Write("tray", "no administrator task; measurement started without elevation");
        }
        catch (Exception ex) { Log.Write("tray", "measurement could not be started: " + ex.Message); }
    }

    static int RunCommand(string exe, string arg)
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

    // ---------------- display ----------------

    string? ResolveLetter(char h)
    {
        var d = _status?.Disks.Values.FirstOrDefault(x => x.Letters.Split(' ').Contains(h + ":"));
        return d == null ? null : $"{d.Model} ({d.Serial})";
    }

    IEnumerable<DiskState> ConnectedDisks => _status?.Disks.Values.Where(d => d.State != "disconnected") ?? Enumerable.Empty<DiskState>();

    int OverallLevel()
    {
        int s = -1;
        foreach (var d in ConnectedDisks)
            if (d.State is "measured" or "asleep" && d.Level > s) s = d.Level;
            else if (d.State is "unreadable" or "timeout") s = Math.Max(s, 1);
        foreach (var u in _status?.Warnings.Where(u => u.No > _trayState.AcknowledgedSmartNo) ?? Enumerable.Empty<Warning>())
            s = Math.Max(s, u.Level);
        foreach (var u in _trayState.EventWarnings.Where(u => u.No > _trayState.AcknowledgedEventNo))
            s = Math.Max(s, u.Level);
        return s;
    }

    int Unacknowledged => (_status?.Warnings.Count(u => u.No > _trayState.AcknowledgedSmartNo) ?? 0) + _trayState.EventWarnings.Count(u => u.No > _trayState.AcknowledgedEventNo);

    void UpdateIcon()
    {
        int s = OverallLevel();
        _icon.Icon = _icons[s + 1];
        int noPermission = ConnectedDisks.Count(d => d.State == "no permission");
        var text = $"HDDHealth: {Levels.Name(s)}";
        if (_status?.LastMeasurement is DateTime z) text += $" · {z:HH:mm}";
        if (Unacknowledged > 0) text += " · " + L.F("{0} warning(s)", Unacknowledged);
        if (noPermission > 0) text += " · " + L.F("{0} disk(s) without permission", noPermission);
        _icon.Text = text.Length > 127 ? text[..127] : text;
    }

    void BuildMenu()
    {
        _menu.SuspendLayout();
        _menu.Items.Clear();
        int s = OverallLevel();
        var start = new ToolStripMenuItem($"HDDHealth — {Levels.Name(s)}") { Enabled = false, Font = new Font(_menu.Font, FontStyle.Bold) };
        _menu.Items.Add(start);
        _menu.Items.Add(new ToolStripSeparator());

        if (_status == null || _status.Disks.Count == 0)
            _menu.Items.Add(new ToolStripMenuItem(L.T("No SMART measurement yet")) { Enabled = false });
        else
            foreach (var d in Report.Sort(_status.Disks.Values))
            {
                if (d.State == "disconnected" && d.LastSeen < DateTime.Now.AddDays(-7)) continue;
                int sv = d.State switch { "measured" or "asleep" => d.Level, "unreadable" or "timeout" => 1, _ => -1 };
                var name = $"{(string.IsNullOrEmpty(d.Letters) ? "—" : d.Letters)}  {d.Model}";
                var it = new ToolStripMenuItem($"{name} — {Report.StateText(d)}") { Image = Theme.Dot(sv, 14) };
                it.Click += (_, _) => OpenWindow();
                _menu.Items.Add(it);
            }

        _menu.Items.Add(new ToolStripSeparator());
        var lastCheck = _status?.LastMeasurement is DateTime z ? L.F("Last SMART check: {0}", L.Short(z)) + (_status.Elevated ? "" : " " + L.T("(NO administrator rights)")) : L.F("Last SMART check: {0}", "—");
        _menu.Items.Add(new ToolStripMenuItem(lastCheck) { Enabled = false });
        if (!_taskExists) _menu.Items.Add(new ToolStripMenuItem(L.T("The administrator measurement task is not installed (see README)")) { Enabled = false });
        var eventText = L.F("Event log: last scan {0:HH:mm:ss}", _lastEventScan) + (_lastEventError != "" ? " " + L.T("(ERROR)") : "") +
                        " · " + L.F("new warnings: {0}", Unacknowledged);
        _menu.Items.Add(new ToolStripMenuItem(eventText) { Enabled = false });
        if (_summary != null)
        {
            var last = _summary.Bugchecks.FirstOrDefault();
            var c = L.F("Last {0} days: {1} blue screen(s) · {2} unexpected shutdown(s)", _summary.Days, _summary.Bugcheck, _summary.UnexpectedShutdowns);
            if (last.Code != null) c += " · " + L.F("latest {0} ({1})", last.Code, L.Short(last.Time));
            _menu.Items.Add(new ToolStripMenuItem(c) { Enabled = false });
        }
        _menu.Items.Add(new ToolStripSeparator());

        var form = new ToolStripMenuItem(L.T("Status window…")) { Font = new Font(_menu.Font, FontStyle.Bold) };
        form.Click += (_, _) => OpenWindow();
        _menu.Items.Add(form);
        _menu.Items.Add(L.T("Check now"), null, (_, _) =>
        {
            _lastTrigger = DateTime.Now;
            _taskExists = RunCommand("schtasks.exe", $"/query /tn \"{_settings.TaskName}\"") == 0;
            TriggerMeasurement(automatic: false);
            _lastEventScan = DateTime.MinValue;
            _icon.ShowBalloonTip(3000, "HDDHealth", L.T("SMART check started; the result appears in a few seconds."), ToolTipIcon.Info);
        });
        var acknowledge = new ToolStripMenuItem(L.F("Acknowledge warnings ({0})", Unacknowledged)) { Enabled = Unacknowledged > 0 };
        acknowledge.Click += (_, _) => Acknowledge();
        _menu.Items.Add(acknowledge);
        _menu.Items.Add(L.T("Open history (history.tsv)"), null, (_, _) => OpenHistory(Paths.HistoryFile));
        _menu.Items.Add(L.T("Open event records (events.tsv)"), null, (_, _) => OpenHistory(Paths.EventFile));
        _menu.Items.Add(L.T("Open today's log"), null, (_, _) =>
            Open("notepad.exe", Path.Combine(Paths.LogDir, DateTime.Now.ToString("yyyy-MM-dd") + ".log")));
        _menu.Items.Add(L.T("Open data folder"), null, (_, _) => Open("explorer.exe", Paths.DataDir));
        _menu.Items.Add(new ToolStripSeparator());
        var lang = new ToolStripMenuItem("Language / Dil");
        foreach (var (code, name) in L.Languages)
        {
            var it = new ToolStripMenuItem(name) { Checked = L.Lang == code };
            it.Click += (_, _) => SetLanguage(code);
            lang.DropDownItems.Add(it);
        }
        _menu.Items.Add(lang);
        _menu.Items.Add(L.T("Exit"), null, (_, _) => Quit());
        _menu.ResumeLayout();
    }

    /// <summary>Saves the language and redraws everything; the window is rebuilt because its texts are set when it is created.</summary>
    void SetLanguage(string code)
    {
        if (code == L.Lang) return;
        L.Set(code);
        _trayState.Language = L.Lang;
        SaveTray();
        Log.Write("tray", "language: " + L.Lang);
        UpdateIcon();
        if (_form is { IsDisposed: false } old)
        {
            bool open = old.Visible;
            var bounds = old.WindowState == FormWindowState.Normal ? old.Bounds : old.RestoreBounds;
            var state = old.WindowState;
            _form = null;
            old.Dispose();
            if (!open) return;
            OpenWindow();
            _form!.Bounds = bounds;
            if (state == FormWindowState.Maximized) _form.WindowState = state;
        }
    }

    void Acknowledge()
    {
        if (_status != null) _trayState.AcknowledgedSmartNo = _status.LastWarningNo;
        _trayState.AcknowledgedEventNo = _trayState.LastEventWarningNo;
        SaveTray();
        Log.Write("tray", "warnings acknowledged");
        UpdateIcon();
        _form?.RefreshView();
    }

    void Notify(string source, List<Warning> warnings)
    {
        int s = warnings.Max(u => u.Level);
        var title = $"HDDHealth — {Levels.Name(s)} ({source})";
        var lines = warnings.OrderByDescending(u => u.Level).Take(3).Select(u => $"{u.Disk}: {u.Text.Show()}").ToList();
        if (warnings.Count > 3) lines.Add(L.F("… and {0} more", warnings.Count - 3));
        var text = string.Join("\n", lines);
        Log.Write("notification", $"{title}: {text.Replace("\n", " | ")}");
        _icon.ShowBalloonTip(15000, title.Length > 63 ? title[..63] : title, text.Length > 255 ? text[..254] + "…" : text,
            s >= 2 ? ToolTipIcon.Error : ToolTipIcon.Warning);
        UpdateIcon();
    }

    void OpenWindow()
    {
        if (_form == null || _form.IsDisposed)
            _form = new StatusForm(() => new WindowData(_status, _trayState, _summary, _taskExists, OverallLevel()), Acknowledge,
                () => { _lastTrigger = DateTime.Now; TriggerMeasurement(false); _lastEventScan = DateTime.MinValue; },
                code => SynchronizationContext.Current!.Post(_ => SetLanguage(code), null), Theme.MakeIcon(0, 32));
        _form.Show();
        _form.WindowState = FormWindowState.Normal;
        _form.Activate();
        _form.RefreshView();
    }

    static void OpenHistory(string path)
    {
        if (!File.Exists(path)) { MessageBox.Show(L.T("No records yet:") + "\n" + path, "HDDHealth"); return; }
        // A temporary copy is opened so that Excel does not lock the original, which measurements keep writing to.
        var copy = Path.Combine(Path.GetTempPath(), $"HDDHealth_{Path.GetFileNameWithoutExtension(path)}_{DateTime.Now:yyyyMMdd_HHmmss}.tsv");
        File.Copy(path, copy, true);
        try { Process.Start(new ProcessStartInfo(copy) { UseShellExecute = true }); }
        catch { Open("notepad.exe", copy); }
    }

    static void Open(string exe, string arg)
    {
        try { Process.Start(new ProcessStartInfo(exe, "\"" + arg + "\"") { UseShellExecute = true }); } catch { }
    }

    void SaveTray()
    {
        try { lock (_trayState) Json.Write(Paths.TrayFile, _trayState); } catch (Exception ex) { Log.Write("tray", "tray.json could not be written: " + ex.Message); }
    }

    void Quit()
    {
        Log.Write("tray", "closed by the user");
        _timer.Stop();
        _icon.Visible = false;
        _icon.Dispose();
        _form?.Close();
        ExitThread();
    }

    static string Shorten(string s, int n) => s.Length <= n ? s : s[..n] + "…";
}
