using System.Security.Principal;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HDDHealth;

/// <summary>
/// File locations. There are two modes:
///  - Portable (default): everything is in the data\ folder next to the program.
///  - Installed (the installer puts "installed.txt" next to the program): the program is in Program Files,
///    measurement data (written by SYSTEM, read-only for users) in %ProgramData%\HDDHealth,
///    tray data (written by the user) in %LOCALAPPDATA%\HDDHealth. The measurement, which runs elevated,
///    never takes a program path or a setting from a file the user can write.
/// </summary>
static class Paths
{
    public static readonly string Root = AppContext.BaseDirectory;
    public static readonly bool Installed = File.Exists(Path.Combine(Root, "installed.txt"));
    public const string InstalledTask = @"\HDDHealth\Measure";

    /// <summary>True in --measure / --install / --uninstall processes (they log to the measurement folder).</summary>
    public static bool MeasurementProcess;

    /// <summary>Measurement data: status.json, history.tsv, raw\, lock file.</summary>
    public static string DataDir => Installed
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "HDDHealth")
        : Path.Combine(Root, "data");
    /// <summary>Tray data: tray.json, events.tsv, report.txt.</summary>
    public static string TrayDir => Installed
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HDDHealth")
        : DataDir;
    public static string LogDir => Path.Combine(MeasurementProcess ? DataDir : TrayDir, "logs");
    public static string RawDir => Path.Combine(DataDir, "raw");
    public static string StatusFile => Path.Combine(DataDir, "status.json");
    public static string TrayFile => Path.Combine(TrayDir, "tray.json");
    public static string HistoryFile => Path.Combine(DataDir, "history.tsv");
    public static string EventFile => Path.Combine(TrayDir, "events.tsv");
    public static string SettingsFile => Path.Combine(Root, "settings.json");
    public static string LockFile => Path.Combine(DataDir, "measure.lock");

    public static void Prepare()
    {
        foreach (var k in MeasurementProcess || !Installed
                     ? new[] { DataDir, LogDir, RawDir }
                     : new[] { TrayDir, LogDir })
            try { Directory.CreateDirectory(k); } catch { }
    }
}

sealed class Settings
{
    public string SmartctlPath { get; set; } = @"..\smartmontools\bin\smartctl.exe";
    public int IntervalMinutes { get; set; } = 15;
    public int EventScanSeconds { get; set; } = 60;
    public int SmartctlTimeoutSeconds { get; set; } = 60;
    public int HddTemperatureCaution { get; set; } = 50;
    public int HddTemperatureCritical { get; set; } = 58;
    public int SsdTemperatureCaution { get; set; } = 70;
    public int SsdTemperatureCritical { get; set; } = 80;
    public int NvmeWearCautionPercent { get; set; } = 90;
    public int UnsupportedRetryHours { get; set; } = 24;
    public int CrashSummaryDays { get; set; } = 45;
    public string TaskName { get; set; } = @"\HDDHealth\PortableMeasure";

    /// <summary>An installed copy takes smartctl only from its own folder, never from the settings file.</summary>
    [JsonIgnore]
    public string SmartctlFullPath => Paths.Installed
        ? Path.Combine(Paths.Root, "smartmontools", "bin", "smartctl.exe")
        : Path.GetFullPath(Path.Combine(Paths.Root, SmartctlPath));

    public static Settings Load()
    {
        var a = LoadRaw();
        if (Paths.Installed)
        {
            a.SmartctlPath = @"smartmontools\bin\smartctl.exe";
            a.TaskName = Paths.InstalledTask;
        }
        return a;
    }

    static Settings LoadRaw()
    {
        try
        {
            if (File.Exists(Paths.SettingsFile))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(Paths.SettingsFile), Json.Options) ?? new Settings();
            var a = new Settings();
            if (Paths.Installed) { a.SmartctlPath = @"smartmontools\bin\smartctl.exe"; a.TaskName = Paths.InstalledTask; }
            try { File.WriteAllText(Paths.SettingsFile, JsonSerializer.Serialize(a, Json.Options), new UTF8Encoding(false)); } catch { }
            return a;
        }
        catch (Exception ex)
        {
            Log.Write("settings", "settings.json could not be read, using defaults: " + ex.Message);
            return new Settings();
        }
    }
}

static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static T? Read<T>(string path) where T : class
    {
        for (int i = 0; i < 5; i++)
        {
            try
            {
                if (!File.Exists(path)) return null;
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return JsonSerializer.Deserialize<T>(fs, Options);
            }
            catch (IOException) { Thread.Sleep(200); }
            catch (JsonException) { Thread.Sleep(200); }
        }
        return null;
    }

    /// <summary>Writes to .tmp first and then moves it into place, so a half-written file is never read.</summary>
    public static void Write<T>(string path, T value)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(value, Options), new UTF8Encoding(false));
        for (int i = 0; ; i++)
        {
            try { File.Move(tmp, path, true); return; }
            catch (IOException) when (i < 10) { Thread.Sleep(200); }
            catch (UnauthorizedAccessException) when (i < 10) { Thread.Sleep(200); }
        }
    }
}

static class Log
{
    static readonly object Gate = new();

    public static void Write(string source, string message)
    {
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\t{Environment.ProcessId}\t{source}\t{message.Replace('\r', ' ').Replace('\n', ' ')}{Environment.NewLine}";
        lock (Gate)
        {
            for (int i = 0; i < 10; i++)
            {
                try
                {
                    Directory.CreateDirectory(Paths.LogDir);
                    var path = Path.Combine(Paths.LogDir, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                    using var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                    var b = Encoding.UTF8.GetBytes(line);
                    fs.Write(b, 0, b.Length);
                    return;
                }
                catch (IOException) { Thread.Sleep(100); }
                catch { return; }
            }
        }
    }

    /// <summary>Appends rows to a TSV file; writes the header if the file is new.</summary>
    public static void AppendTsv(string path, string title, IEnumerable<string> lines)
    {
        for (int i = 0; i < 10; i++)
        {
            try
            {
                bool fresh = !File.Exists(path);
                using var fs = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                using var sw = new StreamWriter(fs, new UTF8Encoding(fresh));
                if (fresh) sw.WriteLine(title);
                foreach (var s in lines) sw.WriteLine(s);
                return;
            }
            catch (IOException) { Thread.Sleep(150); }
        }
    }
}

static class Privilege
{
    public static bool IsAdmin()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }
}

// ---------- status.json (written only by the measurement) ----------

sealed class DiskState
{
    public string Key { get; set; } = "";
    public string Model { get; set; } = "";
    public string Serial { get; set; } = "";
    public string Firmware { get; set; } = "";
    public string BusType { get; set; } = "";
    public bool Removable { get; set; }
    public long Bytes { get; set; }
    public string Device { get; set; } = "";
    public int PhysicalNo { get; set; } = -1;
    public string DeviceType { get; set; } = "";
    public string Letters { get; set; } = "";
    public string RotationRate { get; set; } = "";
    public bool Ssd { get; set; }
    public bool? Supported { get; set; }
    public DateTime? LastAttempt { get; set; }
    /// <summary>measured / asleep / no permission / not supported / unreadable / timeout / disconnected</summary>
    public string State { get; set; } = "";
    public DateTime? LastReadTime { get; set; }
    public DateTime? LastSeen { get; set; }
    public bool? HealthPassed { get; set; }
    public int? Temperature { get; set; }
    public long? PowerOnHours { get; set; }
    public Dictionary<string, long> Values { get; set; } = new();
    /// <summary>-1 unknown, 0 good, 1 caution, 2 critical</summary>
    public int Level { get; set; } = -1;
    public Dictionary<string, Msg> Reasons { get; set; } = new();
    /// <summary>smartctl power_mode name (ACTIVE or IDLE, IDLE_B, STANDBY …) and ATA value; spinning disks only.</summary>
    public string PowerMode { get; set; } = "";
    public int? PowerModeCode { get; set; }
    public DateTime? PowerModeTime { get; set; }
    /// <summary>Samples of counter 193 (head parking) from the last ~26 hours.</summary>
    public List<CounterSample> ParkSamples { get; set; } = new();

    /// <summary>Motor and head state as plain text (null for an SSD).</summary>
    public string? MotorText()
    {
        if (Ssd || PowerModeTime is not DateTime z) return null;
        string m = L.T(PowerModeCode switch
        {
            0 or 1 => "Spun down (asleep)",
            0x82 => "Spinning · heads parked",
            0x83 => "Reduced speed · heads parked",
            0x80 or 0x81 or 0xFF => "Spinning",
            _ => string.IsNullOrEmpty(PowerMode) ? "Spin state unknown" : PowerMode,
        });
        return $"{m} ({z:HH:mm})";
    }

    /// <summary>"Parks 423,041 · last 24 h +31" (only the count without samples).</summary>
    public string? ParkText(DateTime now)
    {
        if (Ssd || !Values.TryGetValue("a193", out var p)) return null;
        var s = L.F("Parks {0:N0}", p);
        var first = ParkSamples.Where(o => o.Time >= now.AddHours(-24.25)).OrderBy(o => o.Time).FirstOrDefault();
        var last = ParkSamples.OrderBy(o => o.Time).LastOrDefault();
        if (first != null && last != null && last.Time > first.Time)
        {
            var span = last.Time - first.Time;
            var ss = span.TotalHours >= 1 ? L.F("{0:0} h", Math.Round(span.TotalHours)) : L.F("{0:0} min", Math.Max(1, Math.Round(span.TotalMinutes)));
            s += " · " + L.F("last {0} +{1:N0}", ss, last.Value - first.Value);
        }
        return s;
    }

    public string Name => (string.IsNullOrEmpty(Letters) ? "" : Letters + " ") + (string.IsNullOrWhiteSpace(Model) ? "?" : Model) + (string.IsNullOrWhiteSpace(Serial) ? "" : $" ({Serial})");
}

sealed class CounterSample
{
    public DateTime Time { get; set; }
    public long Value { get; set; }
}

sealed class Warning
{
    public long No { get; set; }
    public DateTime Time { get; set; }
    public string Source { get; set; } = "SMART";
    public string Disk { get; set; } = "";
    public int Level { get; set; }
    public Msg Text { get; set; } = new();
}

sealed class StatusFile
{
    public DateTime? LastMeasurement { get; set; }
    public bool Elevated { get; set; }
    public string SmartctlVersion { get; set; } = "";
    public int DurationMs { get; set; }
    public long LastWarningNo { get; set; }
    public Dictionary<string, DiskState> Disks { get; set; } = new();
    public List<Warning> Warnings { get; set; } = new();
}

// ---------- tray.json (written only by the tray) ----------

sealed class TrayState
{
    /// <summary>Display language: "en" (default) or "tr".</summary>
    public string Language { get; set; } = "en";
    public long LastNotifiedSmartNo { get; set; }
    public long AcknowledgedSmartNo { get; set; }
    public long LastEventRecord { get; set; } = -1;
    public long LastEventWarningNo { get; set; }
    public long AcknowledgedEventNo { get; set; }
    public List<Warning> EventWarnings { get; set; } = new();
}

static class Levels
{
    public static string En(int s) => s switch { 2 => "CRITICAL", 1 => "CAUTION", 0 => "GOOD", _ => "UNKNOWN" };
    public static string Name(int s) => L.T(En(s));
}
