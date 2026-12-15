# DiskSaglik kurulum programını baştan üretir: temiz paket klasörü + Inno Setup derlemesi.
# Çıktı: ..\dagitim\DiskSaglik_Kurulum_<sürüm>.exe
$ErrorActionPreference = 'Stop'
$kok = $PSScriptRoot
$st = Join-Path $kok 'paket'
$smart = 'D:\AdliAraclar\smartmontools'
$iscc = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs\Inno Setup 7\ISCC.exe'

if (Test-Path $st) { Remove-Item -Recurse -Force $st }
New-Item -ItemType Directory -Force "$st\app\smartmontools\bin", "$st\app\smartmontools\doc" | Out-Null

& dotnet publish (Join-Path $kok '..\DiskSaglik\DiskSaglik.csproj') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=false -p:DebugType=None -p:DebugSymbols=false -o "$st\app" -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish başarısız" }

Copy-Item "$smart\bin\smartctl.exe", "$smart\bin\drivedb.h" "$st\app\smartmontools\bin\"
Copy-Item "$smart\doc\COPYING.txt", "$smart\doc\README.txt", "$smart\doc\AUTHORS.txt" "$st\app\smartmontools\doc\"
'kurulum programi tarafindan birakildi; programi kurulu kipte calistirir' | Out-File "$st\app\kurulu.txt" -Encoding ascii

# Kişisel veri denetimi: paket içinde kullanıcı adı / yerel yol izi olmamalı
$izler = @($env:USERNAME, 'AdliAraclar', 'D:\CODE', 'TempSpace_r1', 'HDDHealth_r1', 'Umut', 'OZCAN', 'ÖZCAN')
$bulgu = Get-ChildItem -Recurse "$st\app" -File | Select-String -Pattern ($izler | ForEach-Object { [regex]::Escape($_) }) -CaseSensitive -List -ErrorAction SilentlyContinue
if ($bulgu) { $bulgu | ForEach-Object { "IZ: $($_.Path): $($_.Matches[0].Value)" }; throw 'Paket kişisel iz içeriyor' }

& $iscc /Q (Join-Path $kok 'DiskSaglik.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC başarısız: $LASTEXITCODE" }
Get-ChildItem (Join-Path $kok '..\dagitim') -Filter *.exe | ForEach-Object {
    '{0}  {1:N1} MB  SHA256 {2}' -f $_.Name, ($_.Length / 1MB), (Get-FileHash $_.FullName -Algorithm SHA256).Hash
}
