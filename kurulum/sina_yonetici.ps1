# Kurulum sınaması (YÖNETİCİ olarak bir kez çalışır). Mevcut taşınabilir kuruluma (D:\AdliAraclar\DiskSaglik,
# \DiskSaglik\Olcum, HKCU Run) dokunmaz; kurulu sürüm ayrı görev/mutex/klasör kullanır.
# 1) sessiz kurulum ve denetim  2) "devam.flag" gelene kadar bekler (yetkisiz denetimler bu arada yapılır)
# 3) sessiz kaldırma ve temizlik denetimi. Çıktı: sina_sonuc.txt
param([string]$Kurulum)
$ErrorActionPreference = 'Continue'
$d = $PSScriptRoot
$o = Join-Path $d 'sina_sonuc.txt'
$app = Join-Path $env:ProgramFiles 'DiskSaglik'
$pd = Join-Path $env:ProgramData 'DiskSaglik'
function Y($s) { "$(Get-Date -Format HH:mm:ss) $s" | Out-File -LiteralPath $o -Append -Encoding utf8 }
Remove-Item $o, (Join-Path $d 'kuruldu.flag'), (Join-Path $d 'devam.flag') -ErrorAction SilentlyContinue

Y "== KURULUM: $Kurulum"
$p = Start-Process -FilePath $Kurulum -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/LOG=`"$d\kurulum_log.txt`"" -Wait -PassThru
Y "kurulum cikis kodu: $($p.ExitCode)"
Y "kurulu.txt: $(Test-Path "$app\kurulu.txt")  smartctl: $(Test-Path "$app\smartmontools\bin\smartctl.exe")  dosya: $((Get-ChildItem -Recurse $app -File).Count)"
Y "HKLM Run: $((Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Run' -Name DiskSaglik -ErrorAction SilentlyContinue).DiskSaglik)"
$t = Get-ScheduledTask -TaskPath '\DiskSaglik\' -TaskName 'KuruluOlcum' -ErrorAction SilentlyContinue
Y "gorev: $(if ($t) { "var, kullanici=$($t.Principal.UserId) seviye=$($t.Principal.RunLevel) eylem=$($t.Actions[0].Execute) $($t.Actions[0].Arguments) tetik=$(($t.Triggers | ForEach-Object { $_.CimClass.CimClassName + ' ' + $_.Repetition.Interval }) -join '; ')" } else { 'YOK' })"
try { $svc = New-Object -ComObject Schedule.Service; $svc.Connect(); Y "gorev SDDL: $($svc.GetFolder('\DiskSaglik').GetTask('KuruluOlcum').GetSecurityDescriptor(4))" } catch { Y "SDDL okunamadi: $_" }
Y "ProgramData ACL:"; (icacls $pd) | ForEach-Object { Y "   $_" }
Y "Program Files ayarlar.json: $(Test-Path "$app\ayarlar.json")"
Y "eski gorev (dokunulmamali) \DiskSaglik\Olcum: $([bool](Get-ScheduledTask -TaskPath '\DiskSaglik\' -TaskName 'Olcum' -ErrorAction SilentlyContinue))"

# İlk ölçümü bekle
$bas = Get-Date
while (-not (Test-Path "$pd\durum.json") -and ((Get-Date) - $bas).TotalSeconds -lt 300) { Start-Sleep 3 }
Start-Sleep 3
if (Test-Path "$pd\durum.json") {
    $j = Get-Content "$pd\durum.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    Y "ilk olcum: $($j.SonOlcum) yetkili=$($j.Yetkili) surum=$($j.SmartctlSurum) sure=$($j.OlcumSuresiMs) ms"
    foreach ($k in $j.Diskler.PSObject.Properties) { $x = $k.Value; Y ("   {0,-6} {1,-28} {2,-14} seviye={3} sicaklik={4}" -f $x.Harfler, $x.Model, $x.SonDurum, $x.Seviye, $x.Sicaklik) }
} else { Y "ilk olcum: durum.json 300 sn icinde OLUSMADI" }
Get-ChildItem "$pd\gunluk" -ErrorAction SilentlyContinue | ForEach-Object { Get-Content $_.FullName -Encoding UTF8 | ForEach-Object { Y "   log: $_" } }

'1' | Out-File (Join-Path $d 'kuruldu.flag')
Y "== yetkisiz denetimler icin bekleniyor (devam.flag)"
$bas = Get-Date
while (-not (Test-Path (Join-Path $d 'devam.flag')) -and ((Get-Date) - $bas).TotalMinutes -lt 20) { Start-Sleep 3 }

Y "== KALDIRMA"
$p = Start-Process -FilePath "$app\unins000.exe" -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' -Wait -PassThru
Start-Sleep 5
Y "kaldirma cikis kodu: $($p.ExitCode)"
Y "Program Files\DiskSaglik var mi: $(Test-Path $app)"
Y "ProgramData\DiskSaglik var mi: $(Test-Path $pd)"
Y "HKLM Run kaldi mi: $([bool](Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Run' -Name DiskSaglik -ErrorAction SilentlyContinue))"
Y "KuruluOlcum gorevi kaldi mi: $([bool](Get-ScheduledTask -TaskPath '\DiskSaglik\' -TaskName 'KuruluOlcum' -ErrorAction SilentlyContinue))"
Y "eski gorev \DiskSaglik\Olcum duruyor mu: $([bool](Get-ScheduledTask -TaskPath '\DiskSaglik\' -TaskName 'Olcum' -ErrorAction SilentlyContinue))"
Y "calisan DiskSaglik surecleri: $((Get-Process DiskSaglik -ErrorAction SilentlyContinue | ForEach-Object { "$($_.Id)=$($_.Path)" }) -join '; ')"
Y "== BITTI"
