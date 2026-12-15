using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace DiskSaglik;

/// <summary>
/// Fiziksel disk kimliği ve sürücü harfleri. Aygıtlar erişim hakkı 0 ile açılır
/// (okuma/yazma yok); yalnız sürücünün önbellekteki tanımlayıcıları sorgulanır.
/// </summary>
static class DiskBilgi
{
    /// <summary>ArayaGecmeCezasi: true = döner disk (HDD), false = SSD/flash, null = bilinmiyor.</summary>
    public sealed record Kimlik(int No, string Uretici, string Urun, string Seri, long Boyut, string Veriyolu, bool Cikarilabilir, string Harfler, bool? ArayaGecmeCezasi);

    const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, OPEN_EXISTING = 3;
    const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x2D1400;
    const uint IOCTL_STORAGE_GET_DEVICE_NUMBER = 0x2D1080;
    const uint IOCTL_DISK_GET_DRIVE_GEOMETRY_EX = 0x700A0;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string ad, uint erisim, uint paylasim, IntPtr guvenlik, uint olusturma, uint bayrak, IntPtr sablon);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint kod, byte[]? giris, int girisBoy, byte[] cikis, int cikisBoy, out int donen, IntPtr ov);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern uint GetDriveTypeW(string kok);

    static SafeFileHandle? Ac(string yol)
    {
        var h = CreateFileW(yol, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (h.IsInvalid) { h.Dispose(); return null; }
        return h;
    }

    /// <summary>Fiziksel disk numarası → "C: D:" biçiminde harfler.</summary>
    public static Dictionary<int, string> Harfler()
    {
        var sonuc = new Dictionary<int, List<string>>();
        foreach (var kok in Environment.GetLogicalDrives())
        {
            uint tur = GetDriveTypeW(kok);
            if (tur != 2 && tur != 3) continue; // yalnız çıkarılabilir ve sabit
            var harf = kok.Substring(0, 2);
            using var h = Ac(@"\\.\" + harf);
            if (h == null) continue;
            var cik = new byte[12];
            if (!DeviceIoControl(h, IOCTL_STORAGE_GET_DEVICE_NUMBER, null, 0, cik, cik.Length, out _, IntPtr.Zero)) continue;
            int no = BitConverter.ToInt32(cik, 4);
            if (!sonuc.TryGetValue(no, out var l)) sonuc[no] = l = new List<string>();
            l.Add(harf);
        }
        return sonuc.ToDictionary(k => k.Key, k => string.Join(" ", k.Value.OrderBy(x => x)));
    }

    public static Kimlik? Oku(int no, Dictionary<int, string> harfler)
    {
        using var h = Ac(@"\\.\PhysicalDrive" + no);
        if (h == null) return null;

        string uretici = "", urun = "", seri = "", veriyolu = "?";
        bool cikarilabilir = false;
        var sorgu = new byte[12]; // PropertyId=0 (StorageDeviceProperty), QueryType=0
        var cik = new byte[4096];
        if (DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, sorgu, sorgu.Length, cik, cik.Length, out int n, IntPtr.Zero) && n >= 32)
        {
            cikarilabilir = cik[10] != 0;
            uretici = Dizgi(cik, BitConverter.ToInt32(cik, 12), n);
            urun = Dizgi(cik, BitConverter.ToInt32(cik, 16), n);
            seri = Dizgi(cik, BitConverter.ToInt32(cik, 24), n);
            veriyolu = BitConverter.ToInt32(cik, 28) switch
            {
                1 => "SCSI", 3 => "ATA", 7 => "USB", 8 => "RAID", 10 => "SAS", 11 => "SATA", 12 => "SD", 13 => "MMC",
                14 => "Sanal", 15 => "SanalDosya", 16 => "Spaces", 17 => "NVMe", 18 => "SCM", 19 => "UFS",
                var x => "tür" + x
            };
        }
        long boyut = 0;
        var geo = new byte[256];
        if (DeviceIoControl(h, IOCTL_DISK_GET_DRIVE_GEOMETRY_EX, null, 0, geo, geo.Length, out int g, IntPtr.Zero) && g >= 32)
            boyut = BitConverter.ToInt64(geo, 24);
        bool? ceza = null;
        var sp = new byte[12];
        sp[0] = 7; // StorageDeviceSeekPenaltyProperty
        var spc = new byte[16];
        if (DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, sp, sp.Length, spc, spc.Length, out int sn, IntPtr.Zero) && sn >= 9)
            ceza = spc[8] != 0;
        return new Kimlik(no, uretici, urun, seri, boyut, veriyolu, cikarilabilir, harfler.TryGetValue(no, out var hf) ? hf : "", ceza);
    }

    static string Dizgi(byte[] b, int ofs, int n)
    {
        if (ofs <= 0 || ofs >= n) return "";
        int son = ofs;
        while (son < n && b[son] != 0) son++;
        return new string(Encoding.ASCII.GetString(b, ofs, son - ofs).Where(c => c >= ' ' && c < 127).ToArray()).Trim();
    }
}
