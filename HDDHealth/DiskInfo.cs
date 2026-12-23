using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace HDDHealth;

/// <summary>
/// Physical disk identity and drive letters. Devices are opened with access 0 (no read, no write);
/// only the descriptors cached by the driver are queried.
/// </summary>
static class DiskInfo
{
    /// <summary>SeekPenalty: true = spinning disk (HDD), false = SSD/flash, null = unknown.</summary>
    public sealed record Identity(int No, string Vendor, string Product, string Serial, long Bytes, string BusType, bool Removable, string Letters, bool? SeekPenalty);

    const uint FILE_SHARE_READ = 1, FILE_SHARE_WRITE = 2, OPEN_EXISTING = 3;
    const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x2D1400;
    const uint IOCTL_STORAGE_GET_DEVICE_NUMBER = 0x2D1080;
    const uint IOCTL_DISK_GET_DRIVE_GEOMETRY_EX = 0x700A0;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint attributes, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[]? inBuffer, int inSize, byte[] outBuffer, int outSize, out int returned, IntPtr ov);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern uint GetDriveTypeW(string root);

    static SafeFileHandle? Open(string path)
    {
        var h = CreateFileW(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (h.IsInvalid) { h.Dispose(); return null; }
        return h;
    }

    /// <summary>Physical disk number → letters such as "C: D:".</summary>
    public static Dictionary<int, string> Letters()
    {
        var result = new Dictionary<int, List<string>>();
        foreach (var root in Environment.GetLogicalDrives())
        {
            uint type = GetDriveTypeW(root);
            if (type != 2 && type != 3) continue; // only removable and fixed drives
            var letter = root.Substring(0, 2);
            using var h = Open(@"\\.\" + letter);
            if (h == null) continue;
            var output = new byte[12];
            if (!DeviceIoControl(h, IOCTL_STORAGE_GET_DEVICE_NUMBER, null, 0, output, output.Length, out _, IntPtr.Zero)) continue;
            int no = BitConverter.ToInt32(output, 4);
            if (!result.TryGetValue(no, out var l)) result[no] = l = new List<string>();
            l.Add(letter);
        }
        return result.ToDictionary(k => k.Key, k => string.Join(" ", k.Value.OrderBy(x => x)));
    }

    public static Identity? Read(int no, Dictionary<int, string> letters)
    {
        using var h = Open(@"\\.\PhysicalDrive" + no);
        if (h == null) return null;

        string vendor = "", product = "", serial = "", busType = "?";
        bool removable = false;
        var query = new byte[12]; // PropertyId=0 (StorageDeviceProperty), QueryType=0
        var output = new byte[4096];
        if (DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, query, query.Length, output, output.Length, out int n, IntPtr.Zero) && n >= 32)
        {
            removable = output[10] != 0;
            vendor = ReadString(output, BitConverter.ToInt32(output, 12), n);
            product = ReadString(output, BitConverter.ToInt32(output, 16), n);
            serial = ReadString(output, BitConverter.ToInt32(output, 24), n);
            busType = BitConverter.ToInt32(output, 28) switch
            {
                1 => "SCSI", 3 => "ATA", 7 => "USB", 8 => "RAID", 10 => "SAS", 11 => "SATA", 12 => "SD", 13 => "MMC",
                14 => "Virtual", 15 => "Virtual disk", 16 => "Spaces", 17 => "NVMe", 18 => "SCM", 19 => "UFS",
                var x => "type " + x
            };
        }
        long bytes = 0;
        var geo = new byte[256];
        if (DeviceIoControl(h, IOCTL_DISK_GET_DRIVE_GEOMETRY_EX, null, 0, geo, geo.Length, out int g, IntPtr.Zero) && g >= 32)
            bytes = BitConverter.ToInt64(geo, 24);
        bool? penalty = null;
        var sp = new byte[12];
        sp[0] = 7; // StorageDeviceSeekPenaltyProperty
        var spc = new byte[16];
        if (DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, sp, sp.Length, spc, spc.Length, out int sn, IntPtr.Zero) && sn >= 9)
            penalty = spc[8] != 0;
        return new Identity(no, vendor, product, serial, bytes, busType, removable, letters.TryGetValue(no, out var hf) ? hf : "", penalty);
    }

    static string ReadString(byte[] b, int ofs, int n)
    {
        if (ofs <= 0 || ofs >= n) return "";
        int last = ofs;
        while (last < n && b[last] != 0) last++;
        return new string(Encoding.ASCII.GetString(b, ofs, last - ofs).Where(c => c >= ' ' && c < 127).ToArray()).Trim();
    }
}
