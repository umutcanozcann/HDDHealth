using System.Globalization;
using System.Text.Json.Serialization;

namespace HDDHealth;

/// <summary>
/// Display language. English is the original: every text in the source is English and doubles as the
/// lookup key. Turkish is a table; a text without a translation is shown in English.
/// Logs, TSV files and JSON data are always English, whatever the display language is.
/// </summary>
static class L
{
    public static readonly (string Code, string Name)[] Languages = { ("en", "English"), ("tr", "Türkçe") };
    static readonly CultureInfo EnCulture = CultureInfo.GetCultureInfo("en-US"), TrCulture = CultureInfo.GetCultureInfo("tr-TR");

    public static string Lang { get; private set; } = "en";
    public static CultureInfo Culture => Lang == "tr" ? TrCulture : EnCulture;

    public static void Set(string? code) => Lang = string.Equals(code, "tr", StringComparison.OrdinalIgnoreCase) ? "tr" : "en";

    public static string T(string en) => Lang == "tr" && Turkish.TryGetValue(en, out var t) ? t : en;
    public static string F(string en, params object?[] args) => string.Format(Culture, T(en), args);

    public static string Short(DateTime? d) => d?.ToString(Lang == "tr" ? "dd.MM HH:mm" : "MMM d HH:mm", Culture) ?? "";
    public static string Long(DateTime? d) => d?.ToString(Lang == "tr" ? "dd.MM.yyyy HH:mm" : "MMM d, yyyy HH:mm", Culture) ?? "";
    public static string Day(DateTime d) => d.ToString(Lang == "tr" ? "dd.MM" : "MMM d", Culture);

    static readonly Dictionary<string, string> Turkish = new()
    {
        // levels
        ["CRITICAL"] = "KRİTİK", ["CAUTION"] = "DİKKAT", ["GOOD"] = "İYİ", ["UNKNOWN"] = "BİLİNMİYOR",
        // disk card
        ["Serial"] = "Seri", ["Firmware"] = "Firmware", ["Device"] = "Aygıt", ["Bus"] = "Veri yolu",
        ["Virtual"] = "Sanal", ["Virtual disk"] = "Sanal disk",
        ["Power mode (ATA CHECK POWER MODE): {0}"] = "Güç modu (ATA CHECK POWER MODE): {0}",
        ["If this disk does not report \"spinning, heads parked\" separately (0xFF/0x80),\nparking shows only as a rise of counter 193."] =
            "Bu disk \"dönüyor ama kafalar park\" durumunu ayrıca bildirmiyorsa (0xFF/0x80),\npark etme yalnız 193 sayacının artışından anlaşılır.",
        ["ASLEEP"] = "UYKUDA", ["NO PERMISSION"] = "YETKİ YOK", ["NO SMART"] = "SMART YOK", ["DISCONNECTED"] = "BAĞLI DEĞİL",
        ["UNREADABLE"] = "OKUNAMADI", ["NO ANSWER"] = "YANIT YOK",
        ["Reallocated  {0}"] = "Yeniden atanan  {0}", ["Pending  {0}"] = "Bekleyen  {0}", ["Uncorrectable  {0}"] = "Düzeltilemeyen  {0}",
        ["Reported errors  {0}"] = "Bildirilen hata  {0}", ["Timeouts  {0}"] = "Zaman aşımı  {0}", ["Wear  {0}%"] = "Aşınma  %{0}",
        ["Media errors  {0}"] = "Ortam hatası  {0}", ["Spare  {0}%"] = "Yedek alan  %{0}", ["Critical flags  {0}"] = "Kritik bayrak  {0}",
        ["Unsafe shutdowns  {0:N0}"] = "Güvensiz kapanma  {0:N0}", ["Defect list  {0}"] = "Kusur listesi  {0}",
        ["{0:N0} h"] = "{0:N0} sa", ["{0:0} h"] = "{0:0} sa", ["{0:0} min"] = "{0:0} dk",
        ["Spun down (asleep)"] = "Motor durmuş (uykuda)", ["Spinning · heads parked"] = "Motor dönüyor · kafalar park halinde",
        ["Reduced speed · heads parked"] = "Motor yavaşlatılmış · kafalar park halinde", ["Spinning"] = "Motor dönüyor",
        ["Spin state unknown"] = "Motor durumu bilinmiyor", ["Parks {0:N0}"] = "Park {0:N0}", ["last {0} +{1:N0}"] = "son {0} +{1:N0}",
        ["Only an overall health bit (no detailed SMART)"] = "Yalnız genel durum biti var (ayrıntılı SMART yok)",
        ["SMART health test failed"] = "SMART sağlık testi başarısız",
        ["No problems found · SMART health test passed"] = "Sorun görülmedi · SMART sağlık testi geçti", ["No problems found"] = "Sorun görülmedi",
        ["Disk is asleep and was not woken (showing the last values)"] = "Disk uykuda; uyandırılmadı (son değerler gösteriliyor)",
        ["The administrator measurement task is not installed; SMART could not be read"] = "Yönetici ölçüm görevi kurulu değil; SMART okunamadı",
        ["This device or USB bridge provides no SMART data"] = "Bu aygıt/USB köprüsü SMART bilgisi vermiyor",
        ["Not connected right now"] = "Şu anda bağlı değil",
        ["SMART data can no longer be read; retrying at every check"] = "Önceden okunan SMART verisi artık okunamıyor; her döngüde yeniden deneniyor",
        ["smartctl did not answer (the disk or USB bridge may be hanging)"] = "smartctl yanıt vermedi (disk/USB köprüsü takılıyor olabilir)",
        ["Last read {0}"] = "Son okuma {0}", ["Not read yet"] = "Henüz okunmadı", ["Last seen {0}"] = "Son görülme {0}",
        // status window
        ["Time"] = "Zaman", ["Level"] = "Durum", ["Source"] = "Kaynak", ["Disk"] = "Disk", ["Description"] = "Açıklama", ["Latest"] = "Son",
        ["Count"] = "Adet", ["Record"] = "Kayıt", ["Disk at the time of the event"] = "Olay anındaki disk", ["Date"] = "Tarih", ["Code"] = "Kod", ["Meaning"] = "Anlamı",
        ["Check now"] = "Şimdi kontrol et", ["Acknowledge warnings"] = "Uyarıları onayla", ["Data folder"] = "Veri klasörü",
        ["SMART check started; the result appears in a few seconds."] = "SMART kontrolü başlatıldı; sonuç birkaç saniyede görünür.",
        ["Warnings"] = "Uyarılar", ["Warnings ({0} new)"] = "Uyarılar ({0} yeni)", ["No warnings"] = "Uyarı yok", ["Event log"] = "Olay günlüğü",
        ["Disk and file system records"] = "Disk ve dosya sistemi kayıtları",
        ["Disk and file system records (last {0} days)"] = "Disk ve dosya sistemi kayıtları (son {0} gün)",
        ["Blue screens"] = "Mavi ekranlar", ["Blue screens ({0})"] = "Mavi ekranlar ({0})",
        ["Disk health: {0}"] = "Disk sağlığı: {0}", ["waiting for data"] = "veri bekleniyor",
        ["Last SMART check {0}  ·  every {1} minutes  ·  smartctl {2}"] = "Son SMART kontrolü {0}  ·  her {1} dakikada bir  ·  smartctl {2}",
        ["NO administrator rights"] = "yönetici hakkı YOK", ["No SMART measurement yet"] = "Henüz SMART ölçümü yok",
        ["{0} connected"] = "{0} disk bağlı", ["{0} good"] = "{0} iyi", ["{0} caution"] = "{0} dikkat", ["{0} critical"] = "{0} kritik",
        ["{0} asleep"] = "{0} uykuda", ["{0} without SMART"] = "{0} SMART okunamıyor", ["administrator task not installed"] = "yönetici görevi kurulu değil",
        ["BLUE SCREENS"] = "MAVİ EKRAN", ["last {0} days · WER 1001"] = "son {0} gün · WER 1001", ["UNEXPECTED SHUTDOWNS"] = "BEKLENMEDİK KAPANMA",
        ["FAILED CRASH DUMPS"] = "DÖKÜM OLUŞTURULAMADI", ["volmgr 161 · created: {0} (162)"] = "volmgr 161 · oluşturulan: {0} (162)",
        // tray
        ["HDDHealth: starting"] = "HDDHealth: başlıyor", ["{0} warning(s)"] = "{0} uyarı", ["{0} disk(s) without permission"] = "{0} disk yetkisiz",
        ["Last SMART check: {0}"] = "Son SMART kontrolü: {0}", ["(NO administrator rights)"] = "(yönetici hakkı YOK)",
        ["The administrator measurement task is not installed (see README)"] = "Yönetici ölçüm görevi kurulu değil (bkz. README)",
        ["Event log: last scan {0:HH:mm:ss}"] = "Olay günlüğü: son tarama {0:HH:mm:ss}", ["(ERROR)"] = "(HATA)", ["new warnings: {0}"] = "onaysız uyarı {0}",
        ["Last {0} days: {1} blue screen(s) · {2} unexpected shutdown(s)"] = "Son {0} gün: {1} mavi ekran · {2} beklenmedik kapanma",
        ["latest {0} ({1})"] = "son {0} ({1})", ["Status window…"] = "Durum penceresi…", ["Acknowledge warnings ({0})"] = "Uyarıları onayla ({0})",
        ["Open history (history.tsv)"] = "Geçmişi aç (history.tsv)", ["Open event records (events.tsv)"] = "Olay kayıtlarını aç (events.tsv)",
        ["Open today's log"] = "Bugünün günlüğünü aç", ["Open data folder"] = "Veri klasörünü aç", ["Exit"] = "Çıkış",
        ["… and {0} more"] = "… ve {0} uyarı daha", ["No records yet:"] = "Henüz kayıt yok:",
        // state texts and report
        ["asleep"] = "uykuda", ["(last: {0} {1})"] = "(son: {0} {1})", ["disconnected"] = "bağlı değil", ["(last seen: {0})"] = "(son: {0})",
        ["SMART could not be read (no administrator rights)"] = "SMART okunamadı (yönetici hakkı yok)", ["SMART not supported"] = "SMART desteklenmiyor",
        ["smartctl did not answer"] = "smartctl yanıt vermedi", ["SMART can no longer be read (it used to work)"] = "SMART artık okunamıyor (önceden okunuyordu)",
        ["No SMART measurement yet (status.json not found)."] = "Henüz SMART ölçümü yok (status.json bulunamadı).",
        ["Last SMART check: {0:yyyy-MM-dd HH:mm:ss}  ({1:0.0} s, administrator rights: {2})"] = "Son SMART ölçümü: {0:dd.MM.yyyy HH:mm:ss}  ({1:0.0} sn, yönetici hakkı: {2})",
        ["yes"] = "var", ["NO"] = "YOK",
        ["smartctl: {0}   interval: {1} min   (sleeping disks are not woken: -n standby)"] = "smartctl: {0}   ölçüm aralığı: {1} dk   (uyuyan disk uyandırılmaz: -n standby)",
        ["DISKS"] = "DİSKLER", ["state: {0}"] = "durum: {0}", ["last read {0}"] = "son okuma {0}", ["health PASSED"] = "sağlık GEÇTİ", ["health FAILED"] = "sağlık BAŞARISIZ",
        ["power mode: {0}"] = "güç modu: {0}", ["LATEST SMART WARNINGS"] = "SON SMART UYARILARI", ["(none)"] = "(yok)",
        ["EVENT LOG — DISK AND FILE SYSTEM RECORDS SINCE THE PROGRAM FIRST RAN"] = "OLAY GÜNLÜĞÜ — PROGRAM ÇALIŞTIKTAN SONRA GELEN DİSK/DOSYA SİSTEMİ KAYITLARI",
        ["LAST {0} DAYS (System log, as of {1:HH:mm})"] = "SON {0} GÜN ÖZETİ (Sistem günlüğü, {1:HH:mm} itibarıyla)",
        ["Blue screens (WER 1001): {0}   Unexpected shutdowns (Kernel-Power 41): {1}   Crash dumps created (volmgr 162): {2}   failed (161): {3}"] =
            "Mavi ekran (WER 1001): {0}   Beklenmedik kapanma (Kernel-Power 41): {1}   Döküm oluşturuldu (volmgr 162): {2}   oluşturulamadı (161): {3}",
        ["latest {0}"] = "son {0}",
        ["Disk / file system records (provider, id, disk at the time of the event):"] = "Disk / dosya sistemi kayıtları (sağlayıcı, kimlik, olay anındaki disk):",
        ["Note: \"Disk N = …\" is based on the last Partition/Diagnostic 1006 (disk connected) record before the event;"] =
            "Not: \"Disk N = …\" eşlemesi, olay anından önceki son Partition/Diagnostic 1006 (disk bağlandı) kaydına dayanır;",
        ["the serial number of a USB dock can appear the same for several disks."] = "USB yuvası (dock) seri numarası birden çok diske aynı görünebilir.",
        // warnings (stored as template + arguments, see Msg)
        ["First reading: {0}"] = "İlk ölçüm: {0}", ["{0}: {1}"] = "{0}: {1}", ["{0} increased: {1} → {2}"] = "{0} arttı: {1} → {2}", ["{0} ({1} {2}) ×{3}"] = "{0} ({1} {2}) ×{3}",
        ["Reallocated sectors (5)"] = "Yeniden atanmış sektör (5)", ["Reported uncorrectable errors (187)"] = "Bildirilen düzeltilemeyen hata (187)",
        ["Command timeouts (188)"] = "Komut zaman aşımı (188)", ["Pending sectors (197)"] = "Bekleyen sektör (197)",
        ["Offline uncorrectable sectors (198)"] = "Çevrimdışı düzeltilemeyen sektör (198)", ["UDMA CRC errors (199, cable/USB bridge)"] = "UDMA CRC hatası (199, kablo/USB köprüsü)",
        ["NVMe media/data integrity errors"] = "NVMe ortam/veri bütünlüğü hatası", ["SCSI grown defect list"] = "SCSI büyüyen kusur listesi",
        ["SMART overall health test FAILED"] = "SMART genel sağlık testi BAŞARISIZ",
        ["Attribute {0} ({1}) fell below its threshold ({2})"] = "Öznitelik {0} ({1}) eşiğin altına düştü ({2})",
        ["NVMe critical warning flags: {0}"] = "NVMe kritik uyarı bayrağı: {0}", ["NVMe endurance used: {0}%"] = "NVMe ömür kullanımı %{0}",
        ["NVMe available spare {0}% (threshold {1}%)"] = "NVMe yedek alan %{0} (eşik %{1})",
        ["Temperature {0}°C (critical from {1}°C)"] = "Sıcaklık {0}°C (kritik eşik {1}°C)", ["Temperature {0}°C (caution from {1}°C)"] = "Sıcaklık {0}°C (dikkat eşiği {1}°C)",
        ["SMART reading did not answer within {0} s (the disk or USB bridge may be hanging)"] = "SMART okuması {0} sn içinde yanıt vermedi (disk/USB köprüsü takılıyor olabilir)",
        ["SMART data that used to be readable can no longer be read"] = "Önceden okunabilen SMART verisi artık okunamıyor",
        // event log descriptions
        ["bad block"] = "bozuk blok (bad block)", ["controller error"] = "denetleyici hatası", ["paging I/O error"] = "sayfalama (paging) G/Ç hatası",
        ["I/O was retried"] = "G/Ç yeniden denendi", ["I/O failed with a hardware error"] = "G/Ç donanım hatasıyla başarısız",
        ["disk was removed unexpectedly"] = "disk beklenmedik biçimde çıkarıldı", ["duplicate disk identifier"] = "aynı disk kimliği (çakışma)",
        ["delayed write failed"] = "gecikmeli yazma başarısız", ["file system structure is corrupt"] = "dosya sistemi yapısı bozuk",
        ["volume needs chkdsk"] = "birim chkdsk gerektiriyor", ["file system was repaired"] = "dosya sistemi onarıldı", ["volume offline or corrupt"] = "birim çevrimdışı/bozuk",
        ["transaction resource manager error"] = "işlem kaynak yöneticisi hatası", ["transaction log write failed (possible corruption)"] = "işlem günlüğüne yazılamadı (bozulma olabilir)",
        ["transaction log error"] = "işlem günlüğü hatası", ["crash dump could not be created"] = "çökme dökümü oluşturulamadı", ["crash dump created"] = "çökme dökümü oluşturuldu",
        ["USB (UASP) device was reset"] = "USB (UASP) aygıtı sıfırlandı", ["device was reset (timeout)"] = "aygıt sıfırlandı (zaman aşımı)",
        ["unexpected shutdown or restart"] = "beklenmedik kapanma/yeniden başlama", ["blue screen (bugcheck)"] = "mavi ekran (bugcheck)",
    };
}

/// <summary>
/// A warning or reason, stored as an English template and its arguments. The measurement runs as SYSTEM and
/// does not know the user's language, so the text is put together only when it is shown.
/// </summary>
sealed class Msg
{
    public string Text { get; set; } = "";
    public string[] Args { get; set; } = Array.Empty<string>();
    /// <summary>Found by the first reading of this disk (shown as "First reading: …").</summary>
    public bool First { get; set; }

    [JsonConstructor]
    public Msg() { }
    public Msg(string text, params object[] args)
    {
        Text = text;
        Args = args.Select(a => Convert.ToString(a, CultureInfo.InvariantCulture) ?? "").ToArray();
    }

    public Msg With(bool first) => new() { Text = Text, Args = Args, First = first };
    public string Show() => Build(L.T);
    public string En() => Build(s => s);

    string Build(Func<string, string> t)
    {
        string s;
        try { s = string.Format(t(Text), Args.Select(a => (object)t(a)).ToArray()); }
        catch (FormatException) { s = Text + " " + string.Join(" ", Args); }
        return First ? string.Format(t("First reading: {0}"), s) : s;
    }
}
