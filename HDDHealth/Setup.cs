using System.Diagnostics;
using System.Drawing.Imaging;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace HDDHealth;

/// <summary>
/// Steps the installer runs with administrator rights (installed copies only):
///   --install    locks the data folder, registers the SYSTEM measurement task, starts the first measurement
///   --stop       closes the tray started from the same path and stops a running measurement (before an update)
///   --uninstall  deletes the task and closes the tray
/// </summary>
static class Setup
{
    public static int Install()
    {
        if (!Paths.Installed) { Log.Write("setup", "installed.txt is missing; --install only works in an installed copy"); return 2; }
        if (!Privilege.IsAdmin()) { Log.Write("setup", "--install needs administrator rights"); return 5; }
        try
        {
            LockFolder(Paths.DataDir);
            Paths.Prepare();
            var settings = Settings.Load(); // writes the defaults if settings.json is missing (SYSTEM/administrator)
            int minutes = Math.Clamp(settings.IntervalMinutes, 5, 240);

            var xml = TaskXml(Path.Combine(Paths.Root, "HDDHealth.exe"), Paths.Root, minutes);
            var xmlPath = Path.Combine(Path.GetTempPath(), "HDDHealth_task_" + Environment.ProcessId + ".xml");
            File.WriteAllText(xmlPath, xml, Encoding.Unicode);
            var (k, output) = RunCommand("schtasks.exe", $"/create /tn \"{Paths.InstalledTask}\" /xml \"{xmlPath}\" /f");
            try { File.Delete(xmlPath); } catch { }
            Log.Write("setup", $"task registration: exit={k} {output.Trim()}");
            if (k != 0) return 10;

            SetTaskSecurity();
            var (r, rc) = RunCommand("schtasks.exe", $"/run /tn \"{Paths.InstalledTask}\"");
            Log.Write("setup", $"first measurement triggered: exit={r} {rc.Trim()}");
            return 0;
        }
        catch (Exception ex)
        {
            Log.Write("setup", "ERROR: " + ex);
            return 1;
        }
    }

    public static int Stop()
    {
        RunCommand("schtasks.exe", $"/end /tn \"{Paths.InstalledTask}\"");
        CloseTrays();
        return 0;
    }

    public static int Uninstall()
    {
        RunCommand("schtasks.exe", $"/end /tn \"{Paths.InstalledTask}\"");
        var (k, c) = RunCommand("schtasks.exe", $"/delete /tn \"{Paths.InstalledTask}\" /f");
        Log.Write("setup", $"task deleted: exit={k} {c.Trim()}");
        CloseTrays();
        return 0;
    }

    /// <summary>Data folder: only SYSTEM and Administrators write, Users read. No permissions are inherited.</summary>
    static void LockFolder(string path)
    {
        Directory.CreateDirectory(path);
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        const InheritanceFlags m = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        var g = new DirectorySecurity();
        g.SetAccessRuleProtection(true, false);
        g.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl, m, PropagationFlags.None, AccessControlType.Allow));
        g.AddAccessRule(new FileSystemAccessRule(admins, FileSystemRights.FullControl, m, PropagationFlags.None, AccessControlType.Allow));
        g.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.ReadAndExecute, m, PropagationFlags.None, AccessControlType.Allow));
        try { g.SetOwner(admins); } catch { }
        try { new DirectoryInfo(path).SetAccessControl(g); }
        catch
        {
            g = new DirectorySecurity();
            g.SetAccessRuleProtection(true, false);
            g.AddAccessRule(new FileSystemAccessRule(system, FileSystemRights.FullControl, m, PropagationFlags.None, AccessControlType.Allow));
            g.AddAccessRule(new FileSystemAccessRule(admins, FileSystemRights.FullControl, m, PropagationFlags.None, AccessControlType.Allow));
            g.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.ReadAndExecute, m, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(path).SetAccessControl(g);
        }
        Log.Write("setup", "permissions set on the data folder: " + path);
    }

    /// <summary>Lets interactive users read and run the task ("Check now").</summary>
    const string TaskSddl = "D:(A;;FA;;;BA)(A;;FA;;;SY)(A;;GRGX;;;IU)";

    static void SetTaskSecurity()
    {
        try
        {
            var type = Type.GetTypeFromProgID("Schedule.Service")!;
            dynamic svc = Activator.CreateInstance(type)!;
            svc.Connect();
            int slash = Paths.InstalledTask.LastIndexOf('\\');
            dynamic task = svc.GetFolder(Paths.InstalledTask[..slash]).GetTask(Paths.InstalledTask[(slash + 1)..]);
            task.SetSecurityDescriptor(TaskSddl, 0);
            Log.Write("setup", "task security: " + (string)task.GetSecurityDescriptor(4));
        }
        catch (Exception ex) { Log.Write("setup", "task security could not be set: " + ex.Message); }
    }

    static string TaskXml(string exe, string folder, int minutes)
    {
        string e(string s) => SecurityElement.Escape(s);
        var start = DateTime.Now.AddMinutes(1).ToString("yyyy-MM-ddTHH:mm:ss");
        var repeat = $"<Repetition><Interval>PT{minutes}M</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>";
        return $"""
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>HDDHealth SMART measurement (smartctl, read-only, sleeping disks are not woken)</Description>
    <SecurityDescriptor>{TaskSddl}</SecurityDescriptor>
  </RegistrationInfo>
  <Triggers>
    <BootTrigger><Enabled>true</Enabled>{repeat}<Delay>PT2M</Delay></BootTrigger>
    <TimeTrigger><Enabled>true</Enabled>{repeat}<StartBoundary>{start}</StartBoundary></TimeTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <StartWhenAvailable>true</StartWhenAvailable>
    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
    <Hidden>true</Hidden>
    <ExecutionTimeLimit>PT10M</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec><Command>"{e(exe)}"</Command><Arguments>--measure</Arguments><WorkingDirectory>{e(folder.TrimEnd('\\'))}</WorkingDirectory></Exec>
  </Actions>
</Task>
""";
    }

    /// <summary>Closes other processes (the tray) started from the same path; other copies are left alone.</summary>
    static void CloseTrays()
    {
        var me = Path.GetFullPath(Environment.ProcessPath ?? Path.Combine(Paths.Root, "HDDHealth.exe"));
        foreach (var p in Process.GetProcessesByName("HDDHealth"))
        {
            try
            {
                if (p.Id == Environment.ProcessId) continue;
                string? path = null;
                try { path = p.MainModule?.FileName; } catch { }
                if (path == null || !string.Equals(Path.GetFullPath(path), me, StringComparison.OrdinalIgnoreCase)) continue;
                p.Kill();
                p.WaitForExit(5000);
                Log.Write("setup", $"process closed: {p.Id}");
            }
            catch (Exception ex) { Log.Write("setup", $"process could not be closed {p.Id}: {ex.Message}"); }
            finally { p.Dispose(); }
        }
    }

    static (int, string) RunCommand(string exe, string arg)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, arg)
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
            var o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(60000);
            return (p.ExitCode, o);
        }
        catch (Exception ex) { return (-1, ex.Message); }
    }

    /// <summary>Writes the program icon (green check circle) as a multi-size PNG .ico file.</summary>
    public static int WriteIcon(string target)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };
        var pngler = sizes.Select(b =>
        {
            using var bmp = new Bitmap(b, b, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                float p = b >= 48 ? b * 0.04f : 0.5f;
                Theme.StateCircle(g, new RectangleF(p, p, b - 2 * p - 1f, b - 2 * p - 1f), 0);
            }
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }).ToList();
        using var fs = File.Create(target);
        using var w = new BinaryWriter(fs);
        w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
        int ofs = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
            w.Write(pngler[i].Length); w.Write(ofs);
            ofs += pngler[i].Length;
        }
        foreach (var p in pngler) w.Write(p);
        return 0;
    }
}
