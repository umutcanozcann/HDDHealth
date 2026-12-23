using System.Globalization;
using System.Text;

namespace HDDHealth;

/// <summary>Plain-text summary used by the status window and by --report.</summary>
static class Report
{
    public static string StateText(DiskState d)
    {
        switch (d.State)
        {
            case "measured":
                var s = Levels.Name(d.Level);
                if (d.Temperature is int t) s += $" · {t}°C";
                if (d.Reasons.Count > 0) s += " · " + d.Reasons.Values.First().Show();
                return s;
            case "asleep":
                return L.T("asleep") + (d.Level >= 0 ? " " + L.F("(last: {0} {1})", Levels.Name(d.Level), L.Short(d.LastReadTime)) : "");
            case "no permission": return L.T("SMART could not be read (no administrator rights)");
            case "not supported": return L.T("SMART not supported");
            case "timeout": return L.T("smartctl did not answer");
            case "unreadable": return L.T("SMART can no longer be read (it used to work)");
            case "disconnected": return L.T("disconnected") + (d.LastSeen is DateTime g ? " " + L.F("(last seen: {0})", L.Short(g)) : "");
            default: return d.State;
        }
    }

    public static string FormatSize(long b)
    {
        if (b <= 0) return "?";
        double tb = b / 1e12;
        return tb >= 1 ? tb.ToString("0.0", L.Culture) + " TB" : (b / 1e9).ToString("0", L.Culture) + " GB";
    }

    public static string Build(StatusFile? status, TrayState? trayState, EventWatcher.Summary? summary, Settings settings)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"HDDHealth — {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine(new string('=', 78));
        if (status == null)
        {
            sb.AppendLine(L.T("No SMART measurement yet (status.json not found)."));
        }
        else
        {
            sb.AppendLine(L.F("Last SMART check: {0:yyyy-MM-dd HH:mm:ss}  ({1:0.0} s, administrator rights: {2})", status.LastMeasurement, status.DurationMs / 1000.0, L.T(status.Elevated ? "yes" : "NO")));
            sb.AppendLine(L.F("smartctl: {0}   interval: {1} min   (sleeping disks are not woken: -n standby)", status.SmartctlVersion, settings.IntervalMinutes));
            sb.AppendLine();
            sb.AppendLine(L.T("DISKS"));
            foreach (var d in Sort(status.Disks.Values))
            {
                sb.AppendLine($"  [{(d.State == "measured" ? Levels.Name(d.Level) : "—")}] {d.Name}");
                sb.AppendLine($"      {L.T(d.BusType)} · {FormatSize(d.Bytes)} · {d.Device} -d {d.DeviceType} · {(string.IsNullOrEmpty(d.RotationRate) ? "" : d.RotationRate + " · ")}fw {d.Firmware}");
                sb.AppendLine("      " + L.F("state: {0}", StateText(d)) + (d.LastReadTime is DateTime z ? " · " + L.F("last read {0}", L.Short(z)) : ""));
                if (d.Values.Count > 0 || d.Temperature != null)
                {
                    var parts = new List<string>();
                    if (d.HealthPassed != null) parts.Add(L.T(d.HealthPassed == true ? "health PASSED" : "health FAILED"));
                    if (d.Temperature != null) parts.Add($"{d.Temperature}°C");
                    if (d.PowerOnHours != null) parts.Add(L.F("{0:N0} h", d.PowerOnHours));
                    foreach (var (k, v) in d.Values) parts.Add($"{k}={v}");
                    sb.AppendLine("      " + string.Join("  ", parts));
                }
                var motor = string.Join(" · ", new[] { d.MotorText(), d.ParkText(DateTime.Now) }.Where(x => x != null));
                if (motor.Length > 0) sb.AppendLine("      " + motor + (string.IsNullOrEmpty(d.PowerMode) ? "" : "  [" + L.F("power mode: {0}", d.PowerMode) + "]"));
                foreach (var n in d.Reasons.Values) sb.AppendLine("      ! " + n.Show());
            }
            sb.AppendLine();
            sb.AppendLine(L.T("LATEST SMART WARNINGS"));
            var su = status.Warnings.AsEnumerable().Reverse().Take(15).ToList();
            if (su.Count == 0) sb.AppendLine("  " + L.T("(none)"));
            foreach (var u in su)
                sb.AppendLine($"  {(trayState != null && u.No <= trayState.AcknowledgedSmartNo ? " " : "*")} {L.Short(u.Time)} [{Levels.Name(u.Level)}] {u.Disk}: {u.Text.Show()}");
        }

        sb.AppendLine();
        sb.AppendLine(L.T("EVENT LOG — DISK AND FILE SYSTEM RECORDS SINCE THE PROGRAM FIRST RAN"));
        var ou = trayState?.EventWarnings.AsEnumerable().Reverse().Take(25).ToList() ?? new();
        if (ou.Count == 0) sb.AppendLine("  " + L.T("(none)"));
        foreach (var u in ou)
            sb.AppendLine($"  {(u.No <= (trayState?.AcknowledgedEventNo ?? 0) ? " " : "*")} {L.Short(u.Time)} [{Levels.Name(u.Level)}] {u.Disk}: {u.Text.Show()}");

        if (summary != null)
        {
            sb.AppendLine();
            sb.AppendLine(L.F("LAST {0} DAYS (System log, as of {1:HH:mm})", summary.Days, summary.ComputedAt));
            sb.AppendLine("  " + L.F("Blue screens (WER 1001): {0}   Unexpected shutdowns (Kernel-Power 41): {1}   Crash dumps created (volmgr 162): {2}   failed (161): {3}", summary.Bugcheck, summary.UnexpectedShutdowns, summary.DumpsCreated, summary.DumpsFailed));
            foreach (var g in summary.Bugchecks.GroupBy(x => x.Code).OrderByDescending(x => x.Count()))
                sb.AppendLine($"    {g.Key,-8} ×{g.Count()}  " + L.F("latest {0}", L.Long(g.Max(x => x.Time))));
            sb.AppendLine("  " + L.T("Disk / file system records (provider, id, disk at the time of the event):"));
            foreach (var g in summary.DiskGroups.OrderByDescending(x => x.Level).ThenByDescending(x => x.Count).Take(40))
                sb.AppendLine($"    [{Levels.Name(g.Level)}] {g.Provider} {g.Id} {L.T(EventWatcher.Describe(g.Provider, g.Id))} ×{g.Count}  {L.Day(g.FirstTime)}–{L.Day(g.LastTime)}  {g.Target}");
            sb.AppendLine("  " + L.T("Note: \"Disk N = …\" is based on the last Partition/Diagnostic 1006 (disk connected) record before the event;"));
            sb.AppendLine("  " + L.T("the serial number of a USB dock can appear the same for several disks."));
        }
        return sb.ToString();
    }

    public static IEnumerable<DiskState> Sort(IEnumerable<DiskState> d) =>
        d.OrderBy(x => x.State == "disconnected" ? 1 : 0)
         .ThenBy(x => string.IsNullOrEmpty(x.Letters) ? "~" : x.Letters)
         .ThenBy(x => x.Model);
}
