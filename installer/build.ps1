# Builds the HDDHealth installer from scratch: clean package folder + Inno Setup.
# Output: ..\dist\HDDHealth_Setup_<version>.exe
# Needs the .NET 9 SDK, Inno Setup 7 and an extracted smartmontools 7.5 (folders bin\ and doc\).
param(
    [string]$Smartmontools = $env:SMARTMONTOOLS_DIR,
    [string]$Iscc = (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 7\ISCC.exe'),
    # Extra texts that must not appear in the package, for example local folder names
    [string[]]$Forbidden = @()
)
$ErrorActionPreference = 'Stop'
if (-not $Smartmontools -or -not (Test-Path "$Smartmontools\bin\smartctl.exe")) { throw 'smartctl.exe not found: pass -Smartmontools <folder> or set SMARTMONTOOLS_DIR' }
$root = $PSScriptRoot
$pkg = Join-Path $root 'package'

if (Test-Path $pkg) { Remove-Item -Recurse -Force $pkg }
New-Item -ItemType Directory -Force "$pkg\app\smartmontools\bin", "$pkg\app\smartmontools\doc" | Out-Null

& dotnet publish (Join-Path $root '..\HDDHealth\HDDHealth.csproj') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=false -p:DebugType=None -p:DebugSymbols=false -p:ContinuousIntegrationBuild=true -o "$pkg\app" -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

Copy-Item "$Smartmontools\bin\smartctl.exe", "$Smartmontools\bin\drivedb.h" "$pkg\app\smartmontools\bin\"
Copy-Item "$Smartmontools\doc\COPYING.txt", "$Smartmontools\doc\README.txt", "$Smartmontools\doc\AUTHORS.txt" "$pkg\app\smartmontools\doc\"
'left by the setup; makes the program run as an installed copy' | Out-File "$pkg\app\installed.txt" -Encoding ascii

# Personal data check: no user name or local path may end up in the package (UTF-8 and UTF-16)
$marks = @($env:USERNAME, (Split-Path $root -Parent)) + $Forbidden | Where-Object { $_ }
$latin = [Text.Encoding]::GetEncoding(28591)
$hits = foreach ($f in Get-ChildItem -Recurse "$pkg\app" -File) {
    $text = $latin.GetString([IO.File]::ReadAllBytes($f.FullName))
    foreach ($m in $marks) {
        foreach ($enc in [Text.Encoding]::UTF8, [Text.Encoding]::Unicode) {
            if ($text.IndexOf($latin.GetString($enc.GetBytes($m)), [StringComparison]::OrdinalIgnoreCase) -ge 0) { "$($f.FullName): $m" }
        }
    }
}
if ($hits) { $hits; throw 'The package contains personal data' }

& $Iscc /Q (Join-Path $root 'HDDHealth.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC failed: $LASTEXITCODE" }
Get-ChildItem (Join-Path $root '..\dist') -Filter *.exe | ForEach-Object {
    '{0}  {1:N1} MB  SHA256 {2}' -f $_.Name, ($_.Length / 1MB), (Get-FileHash $_.FullName -Algorithm SHA256).Hash
}
