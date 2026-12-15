using System.Diagnostics;
using System.Drawing.Imaging;
using System.Security;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace DiskSaglik;

/// <summary>
/// Kurulum programının yönetici hakkıyla çağırdığı adımlar (yalnız kurulu kipte):
///   --kur     ölçüm klasörünü kilitler, SYSTEM ölçüm görevini kaydeder, ilk ölçümü başlatır
///   --durdur  aynı yoldaki tepsiyi kapatır, süren ölçümü durdurur (güncelleme öncesi)
///   --kaldir  görevi siler, tepsiyi kapatır
/// </summary>
static class Kurulum
{
    public static int Kur()
    {
        if (!Yollar.Kurulu) { Gunluk.Yaz("kurulum", "kurulu.txt yok; --kur yalnız kurulu kipte çalışır"); return 2; }
        if (!Yetki.Yonetici()) { Gunluk.Yaz("kurulum", "--kur yönetici hakkı ister"); return 5; }
        try
        {
            KlasoruKilitle(Yollar.Veri);
            Yollar.Hazirla();
            var ayar = Ayarlar.Yukle(); // ayarlar.json yoksa (SYSTEM/yönetici) varsayılanla yazar
            int aralik = Math.Clamp(ayar.AralikDakika, 5, 240);

            var xml = GorevXml(Path.Combine(Yollar.Kok, "DiskSaglik.exe"), Yollar.Kok, aralik);
            var xmlYol = Path.Combine(Path.GetTempPath(), "DiskSaglik_gorev_" + Environment.ProcessId + ".xml");
            File.WriteAllText(xmlYol, xml, Encoding.Unicode);
            var (k, cikti) = Komut("schtasks.exe", $"/create /tn \"{Yollar.KuruluGorev}\" /xml \"{xmlYol}\" /f");
            try { File.Delete(xmlYol); } catch { }
            Gunluk.Yaz("kurulum", $"görev kaydı: çıkış={k} {cikti.Trim()}");
            if (k != 0) return 10;

            GuvenlikAyarla();
            var (r, rc) = Komut("schtasks.exe", $"/run /tn \"{Yollar.KuruluGorev}\"");
            Gunluk.Yaz("kurulum", $"ilk ölçüm tetiklendi: çıkış={r} {rc.Trim()}");
            return 0;
        }
        catch (Exception ex)
        {
            Gunluk.Yaz("kurulum", "HATA: " + ex);
            return 1;
        }
    }

    public static int Durdur()
    {
        Komut("schtasks.exe", $"/end /tn \"{Yollar.KuruluGorev}\"");
        TepsileriKapat();
        return 0;
    }

    public static int Kaldir()
    {
        Komut("schtasks.exe", $"/end /tn \"{Yollar.KuruluGorev}\"");
        var (k, c) = Komut("schtasks.exe", $"/delete /tn \"{Yollar.KuruluGorev}\" /f");
        Gunluk.Yaz("kurulum", $"görev silindi: çıkış={k} {c.Trim()}");
        TepsileriKapat();
        return 0;
    }

    /// <summary>Ölçüm klasörü: yalnız SYSTEM ve Yöneticiler yazar, Kullanıcılar okur. Üst klasörden izin devralınmaz.</summary>
    static void KlasoruKilitle(string yol)
    {
        Directory.CreateDirectory(yol);
        var sistem = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var yonetici = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        var kullanici = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
        const InheritanceFlags m = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        var g = new DirectorySecurity();
        g.SetAccessRuleProtection(true, false);
        g.AddAccessRule(new FileSystemAccessRule(sistem, FileSystemRights.FullControl, m, PropagationFlags.None, AccessControlType.Allow));
        g.AddAccessRule(new FileSystemAccessRule(yonetici, FileSystemRights.FullControl, m, PropagationFlags.None, AccessControlType.Allow));
        g.AddAccessRule(new FileSystemAccessRule(kullanici, FileSystemRights.ReadAndExecute, m, PropagationFlags.None, AccessControlType.Allow));
        try { g.SetOwner(yonetici); } catch { }
        try { new DirectoryInfo(yol).SetAccessControl(g); }
        catch
        {
            g = new DirectorySecurity();
            g.SetAccessRuleProtection(true, false);
            g.AddAccessRule(new FileSystemAccessRule(sistem, FileSystemRights.FullControl, m, PropagationFlags.None, AccessControlType.Allow));
            g.AddAccessRule(new FileSystemAccessRule(yonetici, FileSystemRights.FullControl, m, PropagationFlags.None, AccessControlType.Allow));
            g.AddAccessRule(new FileSystemAccessRule(kullanici, FileSystemRights.ReadAndExecute, m, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(yol).SetAccessControl(g);
        }
        Gunluk.Yaz("kurulum", "ölçüm klasörü izinleri ayarlandı: " + yol);
    }

    /// <summary>Etkileşimli kullanıcılar görevi okuyup çalıştırabilsin ("Şimdi kontrol et").</summary>
    const string GorevSddl = "D:(A;;FA;;;BA)(A;;FA;;;SY)(A;;GRGX;;;IU)";

    static void GuvenlikAyarla()
    {
        try
        {
            var tur = Type.GetTypeFromProgID("Schedule.Service")!;
            dynamic svc = Activator.CreateInstance(tur)!;
            svc.Connect();
            int ayrac = Yollar.KuruluGorev.LastIndexOf('\\');
            dynamic gorev = svc.GetFolder(Yollar.KuruluGorev[..ayrac]).GetTask(Yollar.KuruluGorev[(ayrac + 1)..]);
            gorev.SetSecurityDescriptor(GorevSddl, 0);
            Gunluk.Yaz("kurulum", "görev güvenliği: " + (string)gorev.GetSecurityDescriptor(4));
        }
        catch (Exception ex) { Gunluk.Yaz("kurulum", "görev güvenliği ayarlanamadı: " + ex.Message); }
    }

    static string GorevXml(string exe, string klasor, int aralik)
    {
        string e(string s) => SecurityElement.Escape(s);
        var bas = DateTime.Now.AddMinutes(1).ToString("yyyy-MM-ddTHH:mm:ss");
        var tekrar = $"<Repetition><Interval>PT{aralik}M</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>";
        return $"""
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Description>DiskSaglik SMART olcumu (smartctl, salt okuma, uyuyan disk uyandirilmaz)</Description>
    <SecurityDescriptor>{GorevSddl}</SecurityDescriptor>
  </RegistrationInfo>
  <Triggers>
    <BootTrigger><Enabled>true</Enabled>{tekrar}<Delay>PT2M</Delay></BootTrigger>
    <TimeTrigger><Enabled>true</Enabled>{tekrar}<StartBoundary>{bas}</StartBoundary></TimeTrigger>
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
    <Exec><Command>"{e(exe)}"</Command><Arguments>--olc</Arguments><WorkingDirectory>{e(klasor.TrimEnd('\\'))}</WorkingDirectory></Exec>
  </Actions>
</Task>
""";
    }

    /// <summary>Bu programla aynı yoldan çalışan öbür süreçleri (tepsi) kapatır; başka kopyalara dokunmaz.</summary>
    static void TepsileriKapat()
    {
        var ben = Path.GetFullPath(Environment.ProcessPath ?? Path.Combine(Yollar.Kok, "DiskSaglik.exe"));
        foreach (var p in Process.GetProcessesByName("DiskSaglik"))
        {
            try
            {
                if (p.Id == Environment.ProcessId) continue;
                string? yol = null;
                try { yol = p.MainModule?.FileName; } catch { }
                if (yol == null || !string.Equals(Path.GetFullPath(yol), ben, StringComparison.OrdinalIgnoreCase)) continue;
                p.Kill();
                p.WaitForExit(5000);
                Gunluk.Yaz("kurulum", $"süreç kapatıldı: {p.Id}");
            }
            catch (Exception ex) { Gunluk.Yaz("kurulum", $"süreç kapatılamadı {p.Id}: {ex.Message}"); }
            finally { p.Dispose(); }
        }
    }

    static (int, string) Komut(string exe, string arg)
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

    /// <summary>Program simgesini (yeşil onay dairesi) çok boyutlu PNG'li .ico olarak yazar.</summary>
    public static int IkonYaz(string hedef)
    {
        int[] boylar = { 16, 20, 24, 32, 40, 48, 64, 256 };
        var pngler = boylar.Select(b =>
        {
            using var bmp = new Bitmap(b, b, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                float p = b >= 48 ? b * 0.04f : 0.5f;
                Tema.DurumDairesi(g, new RectangleF(p, p, b - 2 * p - 1f, b - 2 * p - 1f), 0);
            }
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }).ToList();
        using var fs = File.Create(hedef);
        using var w = new BinaryWriter(fs);
        w.Write((short)0); w.Write((short)1); w.Write((short)boylar.Length);
        int ofs = 6 + 16 * boylar.Length;
        for (int i = 0; i < boylar.Length; i++)
        {
            w.Write((byte)(boylar[i] >= 256 ? 0 : boylar[i])); w.Write((byte)(boylar[i] >= 256 ? 0 : boylar[i]));
            w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
            w.Write(pngler[i].Length); w.Write(ofs);
            ofs += pngler[i].Length;
        }
        foreach (var p in pngler) w.Write(p);
        return 0;
    }
}
