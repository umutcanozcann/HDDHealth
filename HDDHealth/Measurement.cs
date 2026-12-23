using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace HDDHealth;

/// <summary>
/// SMART measurement (HDDHealth.exe --measure). Runs from the scheduled task with highest privileges;
/// without administrator rights it reads only the disks it can open and marks the others "no permission".
/// Disks receive only smartctl read commands; with -n standby a sleeping disk is not woken.
/// </summary>
static class Measurement
{
    const int AsleepCode = 99;

    static readonly (string Key, int Id, string Name)[] AtaAttributes =
    {
        ("a5", 5, "Reallocated sectors (5)"),
        ("a187", 187, "Reported uncorrectable errors (187)"),
        ("a188", 188, "Command timeouts (188)"),
        ("a197", 197, "Pending sectors (197)"),
        ("a198", 198, "Offline uncorrectable sectors (198)"),
        ("a199", 199, "UDMA CRC errors (199, cable/USB bridge)"),
        // Display only (cause no warnings): motor/head counters
        ("a4", 4, "Start/stop count (4)"),
        ("a192", 192, "Power-off retracts (192)"),
        ("a193", 193, "Head load cycles (193)"),
    };

    /// <summary>Values whose rise causes a warning, and the level of that warning.</summary>
    static readonly Dictionary<string, (int Level, string Name)> RiseRules = new()
    {
        ["a5"] = (2, "Reallocated sectors (5)"),
        ["a187"] = (2, "Reported uncorrectable errors (187)"),
        ["a197"] = (2, "Pending sectors (197)"),
        ["a198"] = (2, "Offline uncorrectable sectors (198)"),
        ["a188"] = (1, "Command timeouts (188)"),
        ["a199"] = (1, "UDMA CRC errors (199, cable/USB bridge)"),
        ["nvme_media"] = (2, "NVMe media/data integrity errors"),
        ["scsi_defects"] = (2, "SCSI grown defect list"),
    };

    public const string TsvHeader = "time\tkey\tletters\tmodel\tserial\tdevice\ttype\tstate\tlevel\thealth\ttemperature\ta5\ta187\ta188\ta197\ta198\ta199\tnvme_critical\tnvme_media\tnvme_wear\tnvme_spare\tscsi_defects\tpower_on_hours\treasons";

    public static int Run()
    {
        Paths.Prepare();
        FileStream lockFile;
        try { lockFile = new FileStream(Paths.LockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { Log.Write("measure", "another measurement is running, exiting"); return 0; }
        catch (UnauthorizedAccessException ex) { Log.Write("measure", "lock file could not be opened: " + ex.Message); return 3; }

        using (lockFile)
        {
            try { return Measure(); }
            catch (Exception ex) { Log.Write("measure", "ERROR: " + ex); return 1; }
        }
    }

    static int Measure()
    {
        var sw = Stopwatch.StartNew();
        var settings = Settings.Load();
        bool elevated = Privilege.IsAdmin();
        var status = Json.Read<StatusFile>(Paths.StatusFile) ?? new StatusFile();
        var now = DateTime.Now;
        Log.Write("measure", $"measurement started (admin={elevated})");

        if (!File.Exists(settings.SmartctlFullPath))
        {
            Log.Write("measure", "smartctl not found: " + settings.SmartctlFullPath);
            return 2;
        }

        var (_, scanOutput, _) = Smartctl(settings, "--scan -j");
        var scan = JsonNode.Parse(scanOutput);
        var version = scan?["smartctl"]?["version"]?.AsArray();
        if (version != null) status.SmartctlVersion = string.Join(".", version.Select(x => x?.ToString()));

        var letters = DiskInfo.Letters();
        var seen = new HashSet<string>();
        var tsv = new List<string>();

        foreach (var device in scan?["devices"]?.AsArray() ?? new JsonArray())
        {
            var name = device?["name"]?.GetValue<string>() ?? "";
            var scanType = device?["type"]?.GetValue<string>() ?? "";
            int no = PhysicalNo(name);
            var identity = no >= 0 ? DiskInfo.Read(no, letters) : null;

            string key = identity != null ? $"{identity.Product}|{identity.Serial}|{identity.Bytes}" : name;
            if (seen.Contains(key)) key += "#" + no; // two sticks with the same serial and size (for example serial "0")
            seen.Add(key);

            if (!status.Disks.TryGetValue(key, out var ds))
                status.Disks[key] = ds = new DiskState { Key = key };

            ds.Device = name;
            ds.PhysicalNo = no;
            ds.LastSeen = now;
            if (identity != null)
            {
                ds.Letters = identity.Letters;
                ds.BusType = identity.BusType;
                ds.Removable = identity.Removable;
                ds.Bytes = identity.Bytes;
                if (string.IsNullOrWhiteSpace(ds.Model)) ds.Model = (identity.Vendor + " " + identity.Product).Trim();
                if (string.IsNullOrWhiteSpace(ds.Serial)) ds.Serial = identity.Serial;
                if (identity.SeekPenalty == false) ds.Ssd = true; // SSD/flash: no sleep check needed
            }

            MeasureDisk(settings, status, ds, scanType, now);
            ds.Serial = new string(ds.Serial.Where(c => c >= ' ' && c != '\u007f').ToArray()).Trim();
            ds.Model = new string(ds.Model.Where(c => c >= ' ' && c != '\u007f').ToArray()).Trim();
            tsv.Add(TsvRow(ds, now));
        }

        foreach (var ds in status.Disks.Values.Where(d => !seen.Contains(d.Key)))
            if (ds.State != "disconnected") { ds.State = "disconnected"; ds.Letters = ""; }

        status.LastMeasurement = now;
        status.Elevated = elevated;
        status.DurationMs = (int)sw.ElapsedMilliseconds;
        if (status.Warnings.Count > 300) status.Warnings.RemoveRange(0, status.Warnings.Count - 300);
        Json.Write(Paths.StatusFile, status);
        Log.AppendTsv(Paths.HistoryFile, TsvHeader, tsv);
        Log.Write("measure", $"measurement finished: {seen.Count} device(s), {sw.ElapsedMilliseconds} ms");
        return 0;
    }

    static int PhysicalNo(string name)
    {
        // /dev/sda = PhysicalDrive0, /dev/sdz = 25, /dev/sdaa = 26
        if (!name.StartsWith("/dev/sd")) return -1;
        var k = name.Substring(7);
        if (k.Length == 1) return k[0] - 'a';
        if (k.Length == 2) return (k[0] - 'a' + 1) * 26 + (k[1] - 'a');
        return -1;
    }

    static void MeasureDisk(Settings settings, StatusFile status, DiskState ds, string scanType, DateTime now)
    {
        if (ds.Supported == false && ds.LastAttempt is DateTime sd && (now - sd).TotalHours < settings.UnsupportedRetryHours)
        {
            ds.State = "not supported";
            return;
        }

        List<string> types;
        if (ds.Supported == true && !string.IsNullOrEmpty(ds.DeviceType)) types = new() { ds.DeviceType };
        else if (scanType is "nvme" or "sat" or "ata") types = new() { scanType };
        else if (ds.Removable) types = new() { "scsi" }; // flash sticks get only the standard SCSI query
        else types = new() { "sat", "sntasmedia", "sntjmicron", "sntrealtek", "scsi" };

        bool noPermission = false, anyTimeout = false;
        foreach (var type in types)
        {
            // Spinning disks use -n standby so that a sleeping disk is not woken. Not needed for SSD/flash (some USB bridges report a wrong "standby").
            var asleep = ds.Ssd ? "" : $"-n standby,{AsleepCode} ";
            var (code, output, timedOut) = Smartctl(settings, $"-a -j {asleep}-d {type} {ds.Device}");
            if (timedOut) { anyTimeout = true; break; }
            if (code == AsleepCode)
            {
                ds.State = "asleep";
                ds.PowerMode = "STANDBY";
                ds.PowerModeCode = 0;
                ds.PowerModeTime = now;
                if (ds.Supported != true) { ds.DeviceType = type; }
                return;
            }
            JsonNode? j = null;
            try { j = JsonNode.Parse(output); } catch { }
            var messages = string.Join(" | ", j?["smartctl"]?["messages"]?.AsArray().Select(m => m?["string"]?.ToString()) ?? Array.Empty<string>());
            if (messages.Contains("Error=5") || messages.Contains("Access is denied", StringComparison.OrdinalIgnoreCase))
            {
                noPermission = true;
                break;
            }
            if (j != null && HasData(j, type))
            {
                ds.DeviceType = type;
                ds.Supported = true;
                ds.LastAttempt = now;
                try { File.WriteAllText(Path.Combine(Paths.RawDir, FileNameFor(ds.Key) + ".json"), output, new UTF8Encoding(false)); } catch { }
                Evaluate(settings, status, ds, j, now);
                return;
            }
            Log.Write("measure", $"{ds.Device} -d {type}: no data (exit {code}) {Shorten(messages, 200)}");
        }

        if (noPermission) { ds.State = "no permission"; return; }
        bool readBefore = ds.Supported == true && ds.Values.Count > 0;
        if (anyTimeout)
        {
            if (ds.State != "timeout" && readBefore)
                AddWarning(status, ds, 1, new Msg("SMART reading did not answer within {0} s (the disk or USB bridge may be hanging)", settings.SmartctlTimeoutSeconds), now);
            ds.State = "timeout";
            Log.Write("measure", $"{ds.Name}: smartctl did not answer within {settings.SmartctlTimeoutSeconds} s");
            return;
        }
        if (readBefore)
        {
            // A disk that used to answer gives no data any more: it is not silently marked "not supported" but retried at every check.
            if (ds.State != "unreadable")
                AddWarning(status, ds, 1, new Msg("SMART data that used to be readable can no longer be read"), now);
            ds.State = "unreadable";
            return;
        }
        ds.Supported = false;
        ds.LastAttempt = now;
        ds.State = "not supported";
        ds.Level = -1;
        Log.Write("measure", $"{ds.Name}: SMART not supported (tried: {string.Join(",", types)}); next try in {settings.UnsupportedRetryHours} h");
    }

    static bool HasData(JsonNode j, string type)
    {
        if (j["ata_smart_attributes"]?["table"] is JsonArray t && t.Count > 0) return true;
        if (j["nvme_smart_health_information_log"] != null) return true;
        // Flash sticks that only report the overall state bit (smart_status) count as not supported.
        if (type == "scsi" && (j["scsi_grown_defect_list"] != null || j["scsi_error_counter_log"] != null ||
                              (Number(j["temperature"]?["current"]) ?? 0) > 0)) return true;
        return false;
    }

    static void Evaluate(Settings settings, StatusFile status, DiskState ds, JsonNode j, DateTime now)
    {
        var previous = new Dictionary<string, long>(ds.Values);
        var previousReasons = new Dictionary<string, Msg>(ds.Reasons);
        bool firstReading = ds.LastReadTime == null;

        var model = j["model_name"]?.ToString() ?? j["scsi_model_name"]?.ToString();
        if (!string.IsNullOrWhiteSpace(model)) ds.Model = model.Trim();
        var serial = j["serial_number"]?.ToString();
        if (!string.IsNullOrWhiteSpace(serial)) ds.Serial = serial.Trim();
        ds.Firmware = j["firmware_version"]?.ToString() ?? ds.Firmware;
        var rr = j["rotation_rate"];
        if (rr != null && long.TryParse(rr.ToString(), out var rpm)) { ds.RotationRate = rpm == 0 ? "SSD" : rpm + " rpm"; ds.Ssd = rpm == 0; }
        if (ds.DeviceType == "nvme" || ds.DeviceType.StartsWith("snt")) ds.Ssd = true;

        // ATA CHECK POWER MODE (queried with -n BEFORE the reading, so the reading does not affect it)
        if (!ds.Ssd && j["power_mode"] is JsonNode pm)
        {
            ds.PowerMode = pm["name"]?.ToString() ?? "";
            ds.PowerModeCode = (int?)Number(pm["ata_value"]);
            ds.PowerModeTime = now;
        }
        else if (ds.Ssd) { ds.PowerMode = ""; ds.PowerModeCode = null; ds.PowerModeTime = null; }

        ds.HealthPassed = j["smart_status"]?["passed"]?.GetValue<bool>();
        ds.Temperature = Number(j["temperature"]?["current"]) is long tc && tc > 0 ? (int)tc : null; // 0 = not reported by the device
        ds.PowerOnHours = Number(j["power_on_time"]?["hours"]);

        var fresh = new Dictionary<string, long>();
        var reasons = new Dictionary<string, (int Level, Msg Text)>();

        if (ds.HealthPassed == false) reasons["health"] = (2, new Msg("SMART overall health test FAILED"));

        if (j["ata_smart_attributes"]?["table"] is JsonArray table)
        {
            foreach (var a in table)
            {
                if (a == null) continue;
                int id = (int)(Number(a["id"]) ?? -1);
                long? raw = Number(a["raw"]?["value"]);
                var attribute = AtaAttributes.FirstOrDefault(x => x.Id == id);
                if (attribute.Key != null && raw != null)
                {
                    // Some raw values such as 187 and 188 pack several counters; the low 32 bits are the counter.
                    long v = id is 188 or 187 or 199 ? raw.Value & 0xFFFFFFFF : raw.Value;
                    fresh[attribute.Key] = v;
                }
                var failed = a["when_failed"]?.ToString();
                if (!string.IsNullOrEmpty(failed))
                    reasons["threshold" + id] = (2, new Msg("Attribute {0} ({1}) fell below its threshold ({2})", id, a["name"]?.ToString() ?? "", failed));
            }
            foreach (var k in new[] { "a5", "a187", "a197", "a198" })
                if (fresh.TryGetValue(k, out var v) && v > 0)
                    reasons[k] = (1, new Msg("{0}: {1}", RiseRules[k].Name, v));
        }

        if (j["nvme_smart_health_information_log"] is JsonNode n)
        {
            long kw = Number(n["critical_warning"]) ?? 0;
            fresh["nvme_critical"] = kw;
            if (Number(n["media_errors"]) is long me) fresh["nvme_media"] = me;
            if (Number(n["percentage_used"]) is long pu) fresh["nvme_wear"] = pu;
            if (Number(n["available_spare"]) is long sp) fresh["nvme_spare"] = sp;
            if (Number(n["unsafe_shutdowns"]) is long us) fresh["nvme_unsafe_shutdowns"] = us;
            long threshold = Number(n["available_spare_threshold"]) ?? 0;
            ds.PowerOnHours ??= Number(n["power_on_hours"]);

            if (kw != 0) reasons["nvme_critical"] = (2, new Msg("NVMe critical warning flags: {0}", $"0x{kw:X2}"));
            if (fresh.TryGetValue("nvme_media", out var m) && m > 0) reasons["nvme_media"] = (1, new Msg("{0}: {1}", "NVMe media/data integrity errors", m));
            if (fresh.TryGetValue("nvme_wear", out var y))
            {
                if (y >= 100) reasons["nvme_wear"] = (2, new Msg("NVMe endurance used: {0}%", y));
                else if (y >= settings.NvmeWearCautionPercent) reasons["nvme_wear"] = (1, new Msg("NVMe endurance used: {0}%", y));
            }
            if (fresh.TryGetValue("nvme_spare", out var s) && threshold > 0 && s < threshold)
                reasons["nvme_spare"] = (2, new Msg("NVMe available spare {0}% (threshold {1}%)", s, threshold));
        }

        if (Number(j["scsi_grown_defect_list"]) is long gd)
        {
            fresh["scsi_defects"] = gd;
            if (gd > 0) reasons["scsi_defects"] = (1, new Msg("{0}: {1}", "SCSI grown defect list", gd));
        }

        if (ds.Temperature is int t)
        {
            int caution = ds.Ssd ? settings.SsdTemperatureCaution : settings.HddTemperatureCaution;
            int critical = ds.Ssd ? settings.SsdTemperatureCritical : settings.HddTemperatureCritical;
            if (t >= critical) reasons["temperature"] = (2, new Msg("Temperature {0}°C (critical from {1}°C)", t, critical));
            else if (t >= caution) reasons["temperature"] = (1, new Msg("Temperature {0}°C (caution from {1}°C)", t, caution));
        }

        // --- warnings: risen values + newly found reasons ---
        var risen = new HashSet<string>();
        if (!firstReading)
        {
            foreach (var (k, rule) in RiseRules)
            {
                if (fresh.TryGetValue(k, out var v) && previous.TryGetValue(k, out var o) && v > o)
                {
                    AddWarning(status, ds, rule.Level, new Msg("{0} increased: {1} → {2}", rule.Name, o, v), now);
                    risen.Add(k);
                }
            }
            if (fresh.TryGetValue("a197", out var p) && previous.TryGetValue("a197", out var po) && p < po)
                Log.Write("measure", $"{ds.Name}: pending sectors went down {po} → {p} (they may have been reallocated; watch attribute 5)");
        }
        foreach (var (k, reason) in reasons)
        {
            if (risen.Contains(k) || previousReasons.ContainsKey(k)) continue;
            AddWarning(status, ds, reason.Level, reason.Text.With(first: firstReading), now);
        }
        foreach (var k in previousReasons.Keys.Where(k => !reasons.ContainsKey(k)))
            Log.Write("measure", $"{ds.Name}: condition cleared: {previousReasons[k]}");

        ds.Values = fresh;
        if (!ds.Ssd && fresh.TryGetValue("a193", out var park))
        {
            ds.ParkSamples.Add(new CounterSample { Time = now, Value = park });
            ds.ParkSamples.RemoveAll(o => o.Time < now.AddHours(-26) || o.Value > park);
        }
        ds.Reasons = reasons.ToDictionary(x => x.Key, x => x.Value.Text);
        ds.Level = reasons.Count == 0 ? 0 : reasons.Values.Max(x => x.Level);
        ds.State = "measured";
        ds.LastReadTime = now;
    }

    /// <summary>Every warning goes through here.</summary>
    static void AddWarning(StatusFile status, DiskState ds, int level, Msg text, DateTime now)
    {
        var u = new Warning { No = ++status.LastWarningNo, Time = now, Source = "SMART", Disk = ds.Name, Level = level, Text = text };
        status.Warnings.Add(u);
        Log.Write("warning", $"[{Levels.En(level)}] {ds.Name}: {text.En()}");
    }

    static string TsvRow(DiskState d, DateTime z)
    {
        string V(string k) => d.State == "measured" && d.Values.TryGetValue(k, out var v) ? v.ToString(CultureInfo.InvariantCulture) : "";
        bool measured = d.State == "measured";
        return string.Join("\t", new[]
        {
            z.ToString("yyyy-MM-dd HH:mm:ss"), d.Key, d.Letters, d.Model, d.Serial, d.Device, d.DeviceType, d.State,
            measured ? Levels.En(d.Level) : "",
            measured ? (d.HealthPassed switch { true => "PASSED", false => "FAILED", _ => "" }) : "",
            measured ? d.Temperature?.ToString() ?? "" : "",
            V("a5"), V("a187"), V("a188"), V("a197"), V("a198"), V("a199"),
            V("nvme_critical"), V("nvme_media"), V("nvme_wear"), V("nvme_spare"), V("scsi_defects"),
            measured ? d.PowerOnHours?.ToString() ?? "" : "",
            measured ? string.Join("; ", d.Reasons.Values.Select(m => m.En())) : "",
        }.Select(s => (s ?? "").Replace('\t', ' ')));
    }

    static long? Number(JsonNode? n)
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

    static string FileNameFor(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s) sb.Append(char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_');
        return sb.ToString();
    }

    static string Shorten(string s, int n) => s.Length <= n ? s : s[..n] + "…";

    public static (int Code, string Output, bool TimedOut) Smartctl(Settings settings, string arguments)
    {
        var psi = new ProcessStartInfo(settings.SmartctlFullPath, arguments)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEndAsync();
        _ = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(settings.SmartctlTimeoutSeconds * 1000))
        {
            try { p.Kill(true); } catch { }
            return (-1, "", true);
        }
        p.WaitForExit();
        return (p.ExitCode, output.Result, false);
    }
}
