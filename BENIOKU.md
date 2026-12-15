# DiskSağlık — disk ve sistem sağlığı izleyicisi

Sistem tepsisinde çalışan küçük bir program. Bilgisayara bağlı bütün diskleri (NVMe, SATA, USB) **15 dakikada bir** SMART ile okur, Windows Sistem günlüğündeki disk ve dosya sistemi hatalarını **dakikada bir** izler, sorun çıkınca Windows bildirimi gösterir ve tepsi simgesinin rengini değiştirir.

- Kaynak kod: `D:\CODE\Claude\HDDHealth_r1\DiskSaglik` (C# .NET 9 WinForms)
- Program: `D:\AdliAraclar\DiskSaglik\DiskSaglik.exe` (tek dosya, ~260 KB; .NET 9 Masaüstü çalışma zamanı gerekir)
- smartctl: `D:\AdliAraclar\smartmontools\bin\smartctl.exe` (smartmontools 7.5)

Disklere **yalnız okuma komutları** gider (smartctl `-a`). Döner disklerde `-n standby` kullanılır, yani uykudaki HDD uyandırılmaz ve son değerleri gösterilir. Program hiçbir diske yazmaz. Kendi verisini yalnız `D:\AdliAraclar\DiskSaglik\veri\` altına yazar.

## Yapı (iki parça)

| Parça | Nasıl çalışır | Yetki | Görevi |
|---|---|---|---|
| Tepsi | `DiskSaglik.exe`, oturum açılışında HKCU `Run\DiskSaglik` ile başlar | normal kullanıcı | Durumu gösterir, olay günlüğünü izler, bildirim verir |
| Ölçüm | `DiskSaglik.exe --olc`, Görev Zamanlayıcı'daki `\DiskSaglik\Olcum` görevi | en yüksek ayrıcalık (yönetici) | smartctl ile SMART okur, `veri\durum.json`'u günceller, çıkar |

USB/SATA diskler için SMART okumak yönetici hakkı ister. Bu yüzden ölçüm ayrı bir görevdir: oturum açılışından 2 dk sonra ve 15 dakikada bir çalışır. Görev, kullanıcının yönetici olmadan tetikleyebileceği biçimde (GR+GX izni) kaydedildi. Tepsideki **"Şimdi kontrol et"** bu görevi `schtasks /run` ile çalıştırır. Görev silinirse tepsi yönetici hakkı olmadan ölçüm yapar; o durumda yalnız NVMe okunur, USB diskler "yetki yok" diye görünür (yeşil gösterilmez).

## Tepsi menüsü ve pencere

- **Simge rengi:** yeşil (iyi), sarı (dikkat), kırmızı (kritik), gri (veri yok). Renk, bağlı disklerin durumu ve onaylanmamış uyarıların en yükseği ile belirlenir.
- **Menü:** disk listesi (renkli nokta, harf, model, durum), son SMART kontrol saati, olay günlüğünün son tarama saati, son 45 günün mavi ekran / beklenmedik kapanma sayısı, ardından şu komutlar: *Durum penceresi*, *Şimdi kontrol et*, *Uyarıları onayla*, *Geçmişi aç*, *Olay kayıtlarını aç*, *Bugünün günlüğünü aç*, *Veri klasörünü aç*, *Çıkış*.
- **Durum penceresi** (simgeye çift tık):
  - Üst bant: genel durum.
  - Her disk için bir kart: harf, model, seri, veri yolu, boyut, devir, açık kalma saati, sıcaklık ve öznitelik çipleri (sarı/kırmızı vurgulu).
  - Alt sekmeler:
    - *Uyarılar*: onaylanmamışlar kalın yazılır.
    - *Disk ve dosya sistemi kayıtları*: son 45 gün; her kaydın yanında olay anındaki disk gösterilir.
    - *Mavi ekranlar*: kod ve adıyla, çökme dökümü yazılamayan sayısıyla birlikte.
- **Geçmişi aç:** `gecmis.tsv`'nin geçici bir kopyasını açar. Excel asıl dosyayı kilitlemez, ölçümler yazılmaya devam eder.

## İzlenen değerler ve uyarı kuralları

İlk ölçüm taban çizgisidir; "arttı" uyarısı ikinci ölçümden itibaren verilir. İlk ölçümde sıfırdan büyük bulunan kritik öznitelikler bir kez "İlk ölçüm: …" uyarısıyla bildirilir.

| Değer | Sıfırdan büyükse | Artarsa |
|---|---|---|
| 5 Reallocated Sector | DİKKAT | KRİTİK uyarı |
| 187 Reported Uncorrectable | DİKKAT | KRİTİK uyarı |
| 197 Current Pending Sector | DİKKAT | KRİTİK uyarı |
| 198 Offline Uncorrectable | DİKKAT | KRİTİK uyarı |
| 188 Command Timeout | — | DİKKAT uyarı |
| 199 UDMA CRC (kablo/USB köprüsü) | — | DİKKAT uyarı |
| Sıcaklık (194 / temperature.current) | HDD ≥50°C DİKKAT, ≥58°C KRİTİK · SSD ≥70°C / ≥80°C | — |
| SMART genel sağlık BAŞARISIZ, bir özniteliğin eşik altına düşmesi | KRİTİK | — |
| NVMe critical_warning ≠ 0 | KRİTİK | — |
| NVMe media_errors | DİKKAT | KRİTİK uyarı |
| NVMe percentage_used | ≥%90 DİKKAT, ≥%100 KRİTİK | — |
| NVMe available_spare < eşik | KRİTİK | — |
| SCSI grown defect list | DİKKAT | KRİTİK uyarı |

Eşikler `ayarlar.json`'da değiştirilebilir. Tepsiyi yeniden başlatmak gerekir; ölçüm görevi dosyayı her çalışmada yeniden okur.

**Olay günlüğü (Sistem):** disk 7/11/154 (KRİTİK); disk 51/153/157/158; Ntfs 55/137 ve hata seviyesindeki 98 (KRİTİK); Ntfs 50/130/136/140/141; volmgr (162 "döküm oluşturuldu" hariç), partmgr, UASPStor, USBSTOR, storahci ve stornvme uyarı/hataları; Kernel-Power 41; WER 1001 (mavi ekran).

- Program ilk açıldığında günlüğün son kaydı yer imi olarak alınır, yalnız ondan sonrakiler uyarı doğurur.
- Bir taramadaki kayıtlar sağlayıcı/kimlik/disk bazında tek uyarıda toplanır.
- Aynı grup en fazla şu sıklıkta balon açar: KRİTİK 30 dakikada, DİKKAT 6 saatte bir. Her kayıt yine `olaylar.tsv`'ye yazılır.
- "Disk N = …" eşlemesi şöyle yapılır: olay anındaki disk numarası, o andan önceki son `Microsoft-Windows-Partition/Diagnostic` 1006 ("disk bağlandı") kaydıyla model ve seriye çevrilir. USB yuvası (dock) seri numarası birden çok diskte aynı görünebileceği için bu eşleme yaklaşıktır.

## Dosyalar

| Dosya | İçerik |
|---|---|
| `veri\durum.json` | Son ölçüm: diskler, değerler, nedenler, SMART uyarıları (yalnız ölçüm görevi yazar) |
| `veri\tepsi.json` | Tepsinin durumu: olay yer imi, bildirilen/onaylanan uyarı numaraları, olay uyarıları |
| `veri\gecmis.tsv` | Her ölçümde her disk için bir satır (zaman, harf, model, seri, durum, sıcaklık, 5/187/188/197/198/199, NVMe değerleri) |
| `veri\olaylar.tsv` | Program açıldıktan sonra gelen her ilgili olay kaydı |
| `veri\gunluk\YYYY-AA-GG.log` | Günlük işlem kaydı (ölçüm, uyarı, bildirim, tepsi) |
| `veri\ham\*.json` | Her diskin son `smartctl -a -j` çıktısı |
| `ayarlar.json` | Aralık, eşikler, smartctl yolu, görev adı |

Komut satırı:

- `DiskSaglik.exe --rapor`: `veri\rapor.txt` düz metin özetini yazar.
- `DiskSaglik.exe --goruntu dosya.png --sekme 0|1|2`: durum penceresini PNG olarak kaydeder.

## Kurulum (30.11.2026'da yapıldı)

1. **smartmontools 7.5** GitHub resmî sürüm sayfasından indirildi: `smartmontools-7.5.win32-setup.exe`, 1.508.408 bayt.
   - MD5 `bb1e199ad6a3db3e1c27ae54b835cbd5`, yayımlanan `.md5` ile **eşleşti**.
   - GPG imzası **geçerli** ("Good signature"). İmzalayan anahtar: "Smartmontools Signing Key (through 2025)", parmak izi `0C95 77FD 2C4C FCB4 B9A5 9964 0A30 812E FF3A EFF5`. İmza 30.04.2025'te atılmış, anahtarın süresi 31.12.2025'te dolmuş, yani imza tarihinde anahtar geçerliydi.
   - Not: anahtar yalnız keyserver.ubuntu.com'dan alınabildi (keys.openpgp.org'da yok; smartmontools.org sayfası otomatik erişimi engelliyor). **Anahtar tek kanaldan doğrulandı.**
   - Proje SHA-256 yayımlamıyor. Kurulum dosyasının SHA-256'sı `896337FCC253220614CF8CDBD5CF2321C5AA326A37A04160A672A281E6104C70`. Paketin içindeki `doc\checksums64.txt` ile açılan bütün ikili dosyaların SHA-256'ları **birebir eşleşti**.
   - Kurulum programı **çalıştırılmadı**; 7-Zip ile `D:\AdliAraclar\smartmontools` altına açıldı. Kayıt defteri ve sistem ayarı değişmedi. İndirilen dosyalar `D:\AdliAraclar\_indir\smartmontools_7.5\` altında.
2. `kur_disari.ps1`, Claude uygulama paketinin **dışından** (WMI `Win32_Process Create`) çalıştırıldı: HKCU `Run\DiskSaglik` yazıldı, tepsi başlatıldı. Sonuç `kur_disari.txt`'de.
3. `kur_yonetici.ps1` kullanıcının UAC onayıyla bir kez yönetici olarak çalıştı: `\DiskSaglik\Olcum` görevi kaydedildi, ilk ölçüm yapıldı. Sonuç `kur_yonetici.txt`'de.

Yeniden kurmak için aynı iki betik yeterlidir. **Kaldırmak** için `kaldir_yonetici.ps1`'i yönetici olarak çalıştırın. Bu betik görevi ve Run kaydını siler; program dosyalarına ve `veri\` klasörüne dokunmaz.

## İlk SMART raporu (30.11.2026 16:10–16:19)

| Harf | Model (iç disk) | Seri | Bağlantı | Sonuç |
|---|---|---|---|---|
| C: D: | [REDACTED] 2TB SSD | (gizli) | NVMe | İYİ: 49°C, aşınma %13, ortam hatası 0, yedek %100, 44.204 saat, güvensiz kapanma 385 |
| **E:** | **WDC [REDACTED] serisi** (WD Elements, 4 TB, 2,5", 5400 rpm) | (gizli) | USB, `-d sat` | **DİKKAT: 197 Current Pending Sector = 7.** 5=0, 198=0, 199=0, sağlık testi GEÇTİ. 46°C, 34.362 saat, 193 Load Cycle 423.031 |
| X: | WDC [REDACTED] serisi (WD Elements, 2 TB, 2,5", 4800 rpm) | (gizli) | USB, `-d sat` | İYİ: 5/197/198/199 hepsi 0, 37°C, 97 saat (yeni disk) |
| G: | [REDACTED] | (gizli) | USB, NVMe köprüsü (`-d sntasmedia`) | İYİ: aşınma %4, ortam hatası 0, 3.724 saat |
| F: I: J: L: | [REDACTED] 3.0 (×3) / General UDisk | — | USB flash | SMART desteklenmiyor. I: ve J: yalnız SCSI genel durum biti veriyor; bu SMART sayılmaz. 24 saatte bir yeniden denenir, arada sorgulanmaz. |

**E: hakkında:** Bekleyen 7 sektör, diskin okuyamadığı ve henüz yeniden atamadığı sektörlerdir. Olay günlüğünde de bu disk için 29.10.2026'da 3 adet `disk 7` ("bad block") kaydı var; bu kayıtlar olay anındaki disk numarası Partition/Diagnostic kaydıyla eşlenerek bulundu. E:'deki dosyalar okunurken bu sektörlere denk gelen dosyalarda okuma hatası çıkabilir. 197 artarsa ya da 5'e geçerse program KRİTİK uyarı verir.

**SMR: kaynakla doğrulanamadı, güçlü olasılık.**
- [HDDScan'in WD SMR listesi](https://hddscan.com/blog/2020/hdd-wd-smr.html) yalnız **[REDACTED]-??GX6S?** varyantını USB DM-SMR olarak listeliyor. Bizdeki **-[REDACTED]** varyantı listede yok.
- **[REDACTED]** listede hiç yok.
- İki disk de döner disk (HDD) olduğu halde SMART çıktısında **TRIM desteği** bildiriyor. Bu, sürücü yönetimli SMR (DM-SMR) disklerin tipik bir işaretidir, ama doğrudan kanıt değildir.

## Sınama (30.11.2026)

- **8 disk listelendi:** NVMe, 2 WD Elements, ADATA, 4 flash. Harfler, fiziksel disk numarasından eşlendi.
- **X: ve E:'nin SMART değerleri** yönetici göreviyle okundu. Ölçümden sonraki dakikalarda USB sıfırlanması (UASPStor 129) ya da disk 153 kaydı **görülmedi**, yani robocopy kopyasını etkileyen bir belirti yok.
- **Yetki:** `schtasks /run` yönetici hakkı olmadan çalıştı, böylece "Şimdi kontrol et" yönetici görevini tetikleyebiliyor.
- **Yapay eşik denemesi:** `durum.json`'da X:'in önceki 199 değeri -1'e indirildi ve ölçüm tetiklendi. Sonuç: "UDMA CRC hatası (199) arttı: **-1 → 0**" uyarısı (16:19:29) ve tepsi bildirimi çağrısı (16:19:35). Bu kayıt **yapaydır**; gerçek CRC hatası yoktur. Uyarılar listesinde görünür, "Uyarıları onayla" ile kapatılabilir.
- **Canlı olay günlüğü yolu:** `tepsi.json`'daki yer imi 300 kayıt geri alınıp tepsi yeniden başlatıldı. 16:24:10'da 14:15–14:16 çökmesine ait kayıtlar (WER 1001 0x50, Kernel-Power 41, disk 158) uyarı olarak toplandı, `olaylar.tsv`'ye yazıldı ve bildirim çağrısı yapıldı.
- **Doğrulanmayan kısımlar:**
  - Balonun ekranda göründüğünü programdan doğrulayamadım; günlük yalnız çağrının yapıldığını kanıtlar.
  - Gerçek bir oturum açılışında kendiliğinden başlama henüz denenmedi; Run kaydı ve görev tetikleyicisi doğrulandı.
  - `-n standby` uyku yolu da denenmedi, çünkü iki WD disk de ölçüm sırasında etkindi.

## Bilinen sınırlar

- Flash belleklerin çoğu SMART vermez; onlar için yalnız olay günlüğü izlenir.
  - Günlükte, şu an I: harfini taşıyan diske bağlanan yaklaşık 9.600 Ntfs 140 kaydı (21.11–30.11) ve 3.400 Ntfs 141 kaydı (29.11–30.11) var. En son kayıt 30.11 14:15'te, 14:16 çökmesinden hemen önce.
  - Ntfs kayıtları sürücü harfiyle eşlenir; harf, kayıt anında başka bir diske ait olabilir.
- Disk numarası → model eşlemesi olay anının kaydına dayanır; yuva (dock) üzerinden takılan disklerde seri yuvanınki olabilir.
- Son 45 günde:
  - 12 mavi ekran (WER 1001)
  - 17 beklenmedik kapanma (Kernel-Power 41)
  - 12 kez "döküm oluşturuldu" (volmgr 162; hata seviyesinde yazılsa da başarı kaydıdır)
  - 8 kez "döküm oluşturulamadı" (volmgr 161)
  
  `C:\Windows\Minidump` altında 28.11 ve 30.11 tarihli 4 minidump var.
