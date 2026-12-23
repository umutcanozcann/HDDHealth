using System.Diagnostics.Eventing.Reader;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace HDDHealth;

/// <summary>
/// Disk and file system errors and crash records in the Windows System log.
/// The first run bookmarks the last record; only records after it cause warnings.
/// </summary>
sealed class EventWatcher
{
    public sealed record EventItem(long RecordNo, DateTime Time, string Provider, int Id, int Level, string Target, string Message);
    public sealed record EventGroup(string Provider, int Id, string Target, int Level, int Count, DateTime FirstTime, DateTime LastTime, string Sample);
    public sealed record Summary(DateTime ComputedAt, int Days, int Bugcheck, int UnexpectedShutdowns, List<(DateTime Time, string Code)> Bugchecks, List<EventGroup> DiskGroups, int DumpsCreated, int DumpsFailed);

    static readonly string[] Providers =
    {
        "disk", "Ntfs", "Microsoft-Windows-Ntfs", "volmgr", "UASPStor", "USBSTOR", "storahci", "stornvme", "partmgr",
        "Microsoft-Windows-Kernel-Power", "Microsoft-Windows-WER-SystemErrorReporting",
    };

    static readonly Regex HarddiskRx = new(@"Harddisk(\d+)\\DR", RegexOptions.Compiled);
    static readonly Regex DiskRx = new(@"\bDisk (\d+)\b", RegexOptions.Compiled);
    static readonly Regex LetterRx = new(@"(?<![A-Za-z])([A-Z]):(?=[\s\\,).]|$)", RegexOptions.Compiled);
    static readonly Regex BugcheckRx = new(@"bugcheck was:\s*(0x[0-9a-fA-F]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Partition/Diagnostic 1006: disk number + model + serial at every disk connection.
    readonly List<(long RecordNo, DateTime Time, int No, string Name)> _diskMap = new();
    long _lastMapRecord = -1;

    /// <summary>Whether a record matters, and its level (2 critical, 1 caution).</summary>
    public static int? Classify(string provider, int id, int level)
    {
        bool isError = level is 1 or 2; // Critical / Error
        bool isWarning = level is 1 or 2 or 3;
        switch (provider)
        {
            case "disk":
                return id switch { 7 or 11 or 154 => 2, 51 or 153 or 157 or 158 => 1, _ => null };
            case "Ntfs":
            case "Microsoft-Windows-Ntfs":
                return id switch
                {
                    55 or 137 => 2,
                    98 => isError ? 2 : null, // 98 is also written for a healthy volume; only the error level counts
                    50 or 130 or 136 or 140 or 141 => 1,
                    _ => null,
                };
            case "volmgr":
                // 162 = "Dump file generation succeeded" (a success, although logged as an error); 161 = dump failed
                return id == 162 ? null : isWarning ? 1 : null;
            case "partmgr":
            case "UASPStor":
            case "USBSTOR":
            case "storahci":
            case "stornvme":
                return isWarning ? 1 : null;
            case "Microsoft-Windows-Kernel-Power":
                return id == 41 ? 1 : null;
            case "Microsoft-Windows-WER-SystemErrorReporting":
                return id == 1001 ? 1 : null;
        }
        return null;
    }

    public static string Describe(string provider, int id) => (provider, id) switch
    {
        ("disk", 7) => "bad block",
        ("disk", 11) => "controller error",
        ("disk", 51) => "paging I/O error",
        ("disk", 153) => "I/O was retried",
        ("disk", 154) => "I/O failed with a hardware error",
        ("disk", 157) => "disk was removed unexpectedly",
        ("disk", 158) => "duplicate disk identifier",
        (_, 50) => "delayed write failed",
        (_, 55) => "file system structure is corrupt",
        (_, 98) => "volume needs chkdsk",
        (_, 130) => "file system was repaired",
        (_, 136) => "volume offline or corrupt",
        (_, 137) => "transaction resource manager error",
        (_, 140) => "transaction log write failed (possible corruption)",
        (_, 141) => "transaction log error",
        ("volmgr", 161) => "crash dump could not be created",
        ("volmgr", 162) => "crash dump created",
        ("UASPStor", 129) => "USB (UASP) device was reset",
        (_, 129) => "device was reset (timeout)",
        ("Microsoft-Windows-Kernel-Power", 41) => "unexpected shutdown or restart",
        ("Microsoft-Windows-WER-SystemErrorReporting", 1001) => "blue screen (bugcheck)",
        _ => "",
    };

    static string XPath(long after) =>
        "*[System[(" + string.Join(" or ", Providers.Select(s => $"Provider[@Name='{s}']")) + ")" +
        (after >= 0 ? $" and EventRecordID > {after}" : "") + "]]";

    public static long LastRecordNo()
    {
        var q = new EventLogQuery("System", PathType.LogName) { ReverseDirection = true };
        using var r = new EventLogReader(q);
        using var e = r.ReadEvent();
        return e?.RecordId ?? 0;
    }

    /// <summary>Reads the relevant records after the bookmark.</summary>
    public List<EventItem> ReadNew(long after, Func<char, string?> resolveLetter, out long newLast, int max = 20000)
    {
        var list = new List<EventItem>();
        newLast = after;
        var q = new EventLogQuery("System", PathType.LogName, XPath(after));
        using var r = new EventLogReader(q);
        EventRecord? e;
        while ((e = r.ReadEvent()) != null && list.Count < max)
        {
            using (e)
            {
                long recordNo = e.RecordId ?? 0;
                if (recordNo > newLast) newLast = recordNo;
                int lvl = e.Level ?? 0;
                if (Classify(e.ProviderName, e.Id, lvl) is not int sv) continue;
                list.Add(ToItem(e, sv, resolveLetter));
            }
        }
        return list;
    }

    EventItem ToItem(EventRecord e, int sv, Func<char, string?> resolveLetter)
    {
        string message;
        try { message = e.FormatDescription() ?? ""; } catch { message = ""; }
        if (string.IsNullOrEmpty(message))
            message = string.Join(" ", e.Properties.Select(p => p.Value?.ToString()));
        var time = e.TimeCreated ?? DateTime.Now;
        string target = "";
        var m = HarddiskRx.Match(message);
        if (!m.Success) m = DiskRx.Match(message);
        if (m.Success) target = DiskName(int.Parse(m.Groups[1].Value), time);
        else if (e.ProviderName.Contains("Ntfs") && LetterRx.Match(message) is { Success: true } hm)
        {
            var h = hm.Groups[1].Value[0];
            var name = resolveLetter(h);
            target = h + ":" + (name != null ? " " + name : "");
        }
        else if (e.ProviderName.Contains("WER") && BugcheckRx.Match(message) is { Success: true } bm)
            target = ShortCode(bm.Groups[1].Value);
        return new EventItem(e.RecordId ?? 0, time, e.ProviderName, e.Id, sv, target, message.Trim());
    }

    public static string ShortCode(string hex)
    {
        try { return "0x" + Convert.ToUInt64(hex, 16).ToString("X"); } catch { return hex; }
    }

    /// <summary>Turns a disk number into model/serial, using the last "disk connected" record before the event.</summary>
    string DiskName(int no, DateTime time)
    {
        UpdateDiskMap();
        var x = _diskMap.Where(k => k.No == no && k.Time <= time).OrderByDescending(k => k.Time).FirstOrDefault();
        return x.Name != null ? $"Disk {no} = {x.Name}" : $"Disk {no}";
    }

    void UpdateDiskMap()
    {
        try
        {
            var q = new EventLogQuery("Microsoft-Windows-Partition/Diagnostic", PathType.LogName,
                $"*[System[EventID=1006{(_lastMapRecord >= 0 ? $" and EventRecordID > {_lastMapRecord}" : "")}]]");
            using var r = new EventLogReader(q);
            EventRecord? e;
            while ((e = r.ReadEvent()) != null)
            {
                using (e)
                {
                    _lastMapRecord = Math.Max(_lastMapRecord, e.RecordId ?? 0);
                    try
                    {
                        var x = XDocument.Parse(e.ToXml());
                        XNamespace ns = x.Root!.Name.Namespace;
                        var d = x.Descendants(ns + "Data").ToDictionary(k => (string?)k.Attribute("Name") ?? "", k => k.Value.Trim());
                        if (!d.TryGetValue("DiskNumber", out var nos) || !int.TryParse(nos, out var no)) continue;
                        d.TryGetValue("Model", out var model);
                        d.TryGetValue("SerialNumber", out var serial);
                        d.TryGetValue("Manufacturer", out var vendor);
                        static string Clean(string? s) => s == null || s.Equals("NULL", StringComparison.OrdinalIgnoreCase) ? "" : new string(s.Where(c => c >= ' ').ToArray()).Trim();
                        vendor = Clean(vendor); model = Clean(model); serial = Clean(serial).TrimEnd('.');
                        var name = ($"{vendor} {model}".Trim() + (string.IsNullOrEmpty(serial) ? "" : $" [{serial}]")).Trim();
                        _diskMap.Add((e.RecordId ?? 0, e.TimeCreated ?? DateTime.MinValue, no, name));
                    }
                    catch { }
                }
            }
            if (_diskMap.Count > 5000) _diskMap.RemoveRange(0, _diskMap.Count - 5000);
        }
        catch { }
    }

    /// <summary>Crash and disk error summary of the last N days (display only, causes no warnings).</summary>
    public Summary Summarize(int days, Func<char, string?> resolveLetter)
    {
        var start = DateTime.Now.AddDays(-days);
        string time = start.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.000Z");
        var q = new EventLogQuery("System", PathType.LogName,
            "*[System[(" + string.Join(" or ", Providers.Select(s => $"Provider[@Name='{s}']")) + $") and TimeCreated[@SystemTime >= '{time}']]]");
        int bugcheckCount = 0, kp = 0, dumpsCreated = 0, dumpsFailed = 0;
        var bugchecks = new List<(DateTime, string)>();
        var groups = new Dictionary<(string, int, string), (int Level, int Count, DateTime FirstTime, DateTime LastTime, string Sample)>();
        using var r = new EventLogReader(q);
        EventRecord? e;
        while ((e = r.ReadEvent()) != null)
        {
            using (e)
            {
                int lvl = e.Level ?? 0;
                if (e.ProviderName == "volmgr" && e.Id == 162) { dumpsCreated++; continue; }
                if (e.ProviderName == "volmgr" && e.Id == 161) dumpsFailed++;
                if (Classify(e.ProviderName, e.Id, lvl) is not int sv) continue;
                if (e.ProviderName == "Microsoft-Windows-Kernel-Power") { kp++; continue; }
                var o = ToItem(e, sv, resolveLetter);
                if (e.ProviderName.Contains("WER")) { bugcheckCount++; bugchecks.Add((o.Time, o.Target)); continue; }
                var k = (o.Provider, o.Id, o.Target);
                groups[k] = groups.TryGetValue(k, out var g)
                    ? (Math.Max(g.Level, sv), g.Count + 1, g.FirstTime < o.Time ? g.FirstTime : o.Time, g.LastTime > o.Time ? g.LastTime : o.Time, g.Sample)
                    : (sv, 1, o.Time, o.Time, o.Message);
            }
        }
        return new Summary(DateTime.Now, days, bugcheckCount, kp,
            bugchecks.OrderByDescending(x => x.Item1).ToList(),
            groups.Select(x => new EventGroup(x.Key.Item1, x.Key.Item2, x.Key.Item3, x.Value.Level, x.Value.Count, x.Value.FirstTime, x.Value.LastTime, x.Value.Sample))
                   .OrderByDescending(x => x.LastTime).ToList(), dumpsCreated, dumpsFailed);
    }
}
