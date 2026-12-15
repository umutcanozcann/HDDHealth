using System.Security.Principal;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DiskSaglik;

/// <summary>
/// Dosya yolları. İki kip vardır:
///  - Taşınabilir (varsayılan): her şey programın yanındaki veri\ klasöründe.
///  - Kurulu (kurulum programı programın yanına "kurulu.txt" bırakır): program Program Files'ta,
///    ölçüm verisi (SYSTEM yazar, kullanıcı yalnız okur) %ProgramData%\DiskSaglik'te,
///    tepsi verisi (kullanıcı yazar) %LOCALAPPDATA%\DiskSaglik'te. Yönetici hakkıyla çalışan ölçüm,
///    kullanıcının yazabildiği hiçbir dosyadan program yolu ya da ayar okumaz.
/// </summary>
static class Yollar
{
    public static readonly string Kok = AppContext.BaseDirectory;
    public static readonly bool Kurulu = File.Exists(Path.Combine(Kok, "kurulu.txt"));
    public const string KuruluGorev = @"\DiskSaglik\KuruluOlcum";

    /// <summary>--olc / --kur / --kaldir süreçlerinde true (günlük ölçüm klasörüne yazılır).</summary>
    public static bool OlcumSureci;

    /// <summary>Ölçüm verisi: durum.json, gecmis.tsv, ham\, kilit.</summary>
    public static string Veri => Kurulu
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DiskSaglik")
        : Path.Combine(Kok, "veri");
    /// <summary>Tepsi verisi: tepsi.json, olaylar.tsv, rapor.</summary>
    public static string TepsiVeri => Kurulu
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiskSaglik")
        : Veri;
    public static string GunlukKlasoru => Path.Combine(OlcumSureci ? Veri : TepsiVeri, "gunluk");
    public static string HamKlasoru => Path.Combine(Veri, "ham");
    public static string DurumDosyasi => Path.Combine(Veri, "durum.json");
    public static string TepsiDosyasi => Path.Combine(TepsiVeri, "tepsi.json");
    public static string Gecmis => Path.Combine(Veri, "gecmis.tsv");
    public static string OlayGecmisi => Path.Combine(TepsiVeri, "olaylar.tsv");
    public static string AyarDosyasi => Path.Combine(Kok, "ayarlar.json");
    public static string OlcumKilidi => Path.Combine(Veri, "olcum.kilit");

    public static void Hazirla()
    {
        foreach (var k in OlcumSureci || !Kurulu
                     ? new[] { Veri, GunlukKlasoru, HamKlasoru }
                     : new[] { TepsiVeri, GunlukKlasoru })
            try { Directory.CreateDirectory(k); } catch { }
    }
}

sealed class Ayarlar
{
    public string SmartctlYolu { get; set; } = @"..\smartmontools\bin\smartctl.exe";
    public int AralikDakika { get; set; } = 15;
    public int OlayTaramaSaniye { get; set; } = 60;
    public int SmartctlZamanAsimiSaniye { get; set; } = 60;
    public int HddSicaklikDikkat { get; set; } = 50;
    public int HddSicaklikKritik { get; set; } = 58;
    public int SsdSicaklikDikkat { get; set; } = 70;
    public int SsdSicaklikKritik { get; set; } = 80;
    public int NvmeAsinmaDikkatYuzde { get; set; } = 90;
    public int DesteksizYenidenDenemeSaat { get; set; } = 24;
    public int CokmeOzetGun { get; set; } = 45;
    public string GorevAdi { get; set; } = @"\DiskSaglik\Olcum";

    /// <summary>Kurulu kipte smartctl yalnız programın kendi klasöründen alınır (ayar dosyasından değil).</summary>
    [JsonIgnore]
    public string SmartctlTamYol => Yollar.Kurulu
        ? Path.Combine(Yollar.Kok, "smartmontools", "bin", "smartctl.exe")
        : Path.GetFullPath(Path.Combine(Yollar.Kok, SmartctlYolu));

    public static Ayarlar Yukle()
    {
        var a = YukleHam();
        if (Yollar.Kurulu)
        {
            a.SmartctlYolu = @"smartmontools\bin\smartctl.exe";
            a.GorevAdi = Yollar.KuruluGorev;
        }
        return a;
    }

    static Ayarlar YukleHam()
    {
        try
        {
            if (File.Exists(Yollar.AyarDosyasi))
                return JsonSerializer.Deserialize<Ayarlar>(File.ReadAllText(Yollar.AyarDosyasi), Json.Secenek) ?? new Ayarlar();
            var a = new Ayarlar();
            if (Yollar.Kurulu) { a.SmartctlYolu = @"smartmontools\bin\smartctl.exe"; a.GorevAdi = Yollar.KuruluGorev; }
            try { File.WriteAllText(Yollar.AyarDosyasi, JsonSerializer.Serialize(a, Json.Secenek), new UTF8Encoding(false)); } catch { }
            return a;
        }
        catch (Exception ex)
        {
            Gunluk.Yaz("ayar", "ayarlar.json okunamadı, varsayılanlar kullanılıyor: " + ex.Message);
            return new Ayarlar();
        }
    }
}

static class Json
{
    public static readonly JsonSerializerOptions Secenek = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static T? Oku<T>(string yol) where T : class
    {
        for (int i = 0; i < 5; i++)
        {
            try
            {
                if (!File.Exists(yol)) return null;
                using var fs = new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return JsonSerializer.Deserialize<T>(fs, Secenek);
            }
            catch (IOException) { Thread.Sleep(200); }
            catch (JsonException) { Thread.Sleep(200); }
        }
        return null;
    }

    /// <summary>Önce .tmp'ye yazar, sonra yerine taşır (yarım dosya okunmaz).</summary>
    public static void Yaz<T>(string yol, T nesne)
    {
        var tmp = yol + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(nesne, Secenek), new UTF8Encoding(false));
        for (int i = 0; ; i++)
        {
            try { File.Move(tmp, yol, true); return; }
            catch (IOException) when (i < 10) { Thread.Sleep(200); }
            catch (UnauthorizedAccessException) when (i < 10) { Thread.Sleep(200); }
        }
    }
}

static class Gunluk
{
    static readonly object Kilit = new();

    public static void Yaz(string kaynak, string mesaj)
    {
        var satir = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}\t{Environment.ProcessId}\t{kaynak}\t{mesaj.Replace('\r', ' ').Replace('\n', ' ')}{Environment.NewLine}";
        lock (Kilit)
        {
            for (int i = 0; i < 10; i++)
            {
                try
                {
                    Directory.CreateDirectory(Yollar.GunlukKlasoru);
                    var yol = Path.Combine(Yollar.GunlukKlasoru, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                    using var fs = new FileStream(yol, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                    var b = Encoding.UTF8.GetBytes(satir);
                    fs.Write(b, 0, b.Length);
                    return;
                }
                catch (IOException) { Thread.Sleep(100); }
                catch { return; }
            }
        }
    }

    /// <summary>TSV dosyasına satır ekler; dosya yoksa başlığı yazar.</summary>
    public static void TsvEkle(string yol, string baslik, IEnumerable<string> satirlar)
    {
        for (int i = 0; i < 10; i++)
        {
            try
            {
                bool yeni = !File.Exists(yol);
                using var fs = new FileStream(yol, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                using var sw = new StreamWriter(fs, new UTF8Encoding(yeni));
                if (yeni) sw.WriteLine(baslik);
                foreach (var s in satirlar) sw.WriteLine(s);
                return;
            }
            catch (IOException) { Thread.Sleep(150); }
        }
    }
}

static class Yetki
{
    public static bool Yonetici()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }
}

// ---------- durum.json (yalnız ölçüm süreci yazar) ----------

sealed class DiskDurum
{
    public string Anahtar { get; set; } = "";
    public string Model { get; set; } = "";
    public string Seri { get; set; } = "";
    public string Firmware { get; set; } = "";
    public string Veriyolu { get; set; } = "";
    public bool Cikarilabilir { get; set; }
    public long Boyut { get; set; }
    public string Aygit { get; set; } = "";
    public int FizikselNo { get; set; } = -1;
    public string Tur { get; set; } = "";
    public string Harfler { get; set; } = "";
    public string DonmeHizi { get; set; } = "";
    public bool Ssd { get; set; }
    public bool? Destek { get; set; }
    public DateTime? SonDeneme { get; set; }
    /// <summary>ölçüldü / uykuda / yetki yok / desteklenmiyor / açılamadı / zaman aşımı / bağlı değil</summary>
    public string SonDurum { get; set; } = "";
    public DateTime? SonOlcumZamani { get; set; }
    public DateTime? SonGorulme { get; set; }
    public bool? SaglikGecti { get; set; }
    public int? Sicaklik { get; set; }
    public long? GucAcikSaat { get; set; }
    public Dictionary<string, long> Degerler { get; set; } = new();
    /// <summary>-1 bilinmiyor, 0 iyi, 1 dikkat, 2 kritik</summary>
    public int Seviye { get; set; } = -1;
    public Dictionary<string, string> Nedenler { get; set; } = new();
    /// <summary>smartctl power_mode adı (ACTIVE or IDLE, IDLE_B, STANDBY …) ve ATA değeri; yalnız döner diskte.</summary>
    public string GucModu { get; set; } = "";
    public int? GucModuKodu { get; set; }
    public DateTime? GucModuZamani { get; set; }
    /// <summary>193 (kafa park) sayacının son ~26 saatlik örnekleri.</summary>
    public List<SayacOrnegi> ParkOrnekleri { get; set; } = new();

    /// <summary>Motor ve kafa durumunu düz metin olarak verir (SSD'de null).</summary>
    public string? MotorMetni()
    {
        if (Ssd || GucModuZamani is not DateTime z) return null;
        string m = GucModuKodu switch
        {
            0 or 1 => "Motor durmuş (uykuda)",
            0x82 => "Motor dönüyor · kafalar park halinde",
            0x83 => "Motor yavaşlatılmış · kafalar park halinde",
            0x80 or 0x81 or 0xFF => "Motor dönüyor",
            _ => string.IsNullOrEmpty(GucModu) ? "Motor durumu bilinmiyor" : GucModu,
        };
        return $"{m} ({z:HH:mm})";
    }

    /// <summary>"Park 423.041 · son 24 sa +31" (örnek yoksa yalnız sayı).</summary>
    public string? ParkMetni(DateTime simdi)
    {
        if (Ssd || !Degerler.TryGetValue("a193", out var p)) return null;
        var s = $"Park {p:N0}".Replace(",", ".");
        var ilk = ParkOrnekleri.Where(o => o.Zaman >= simdi.AddHours(-24.25)).OrderBy(o => o.Zaman).FirstOrDefault();
        var son = ParkOrnekleri.OrderBy(o => o.Zaman).LastOrDefault();
        if (ilk != null && son != null && son.Zaman > ilk.Zaman)
        {
            var sure = son.Zaman - ilk.Zaman;
            var ss = sure.TotalHours >= 1 ? $"{Math.Round(sure.TotalHours):0} sa" : $"{Math.Max(1, Math.Round(sure.TotalMinutes)):0} dk";
            s += $" · son {ss} +{son.Deger - ilk.Deger:N0}".Replace(",", ".");
        }
        return s;
    }

    public string Ad => (string.IsNullOrEmpty(Harfler) ? "" : Harfler + " ") + (string.IsNullOrWhiteSpace(Model) ? "?" : Model) + (string.IsNullOrWhiteSpace(Seri) ? "" : $" ({Seri})");
}

sealed class SayacOrnegi
{
    public DateTime Zaman { get; set; }
    public long Deger { get; set; }
}

sealed class Uyari
{
    public long No { get; set; }
    public DateTime Zaman { get; set; }
    public string Kaynak { get; set; } = "SMART";
    public string Disk { get; set; } = "";
    public int Seviye { get; set; }
    public string Metin { get; set; } = "";
}

sealed class DurumDosyasi
{
    public DateTime? SonOlcum { get; set; }
    public bool Yetkili { get; set; }
    public string SmartctlSurum { get; set; } = "";
    public int OlcumSuresiMs { get; set; }
    public long SonUyariNo { get; set; }
    public Dictionary<string, DiskDurum> Diskler { get; set; } = new();
    public List<Uyari> Uyarilar { get; set; } = new();
}

// ---------- tepsi.json (yalnız tepsi süreci yazar) ----------

sealed class TepsiDurumu
{
    public long SonBildirilenSmartNo { get; set; }
    public long OnaylananSmartNo { get; set; }
    public long SonOlayKaydi { get; set; } = -1;
    public long SonOlayUyariNo { get; set; }
    public long OnaylananOlayNo { get; set; }
    public List<Uyari> OlayUyarilari { get; set; } = new();
}

static class Seviyeler
{
    public static string Ad(int s) => s switch { 2 => "KRİTİK", 1 => "DİKKAT", 0 => "İYİ", _ => "BİLİNMİYOR" };
}
