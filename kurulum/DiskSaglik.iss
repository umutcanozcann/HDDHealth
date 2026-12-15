; DiskSağlık kurulum betiği (Inno Setup 7)
; Derleme:  ISCC.exe DiskSaglik.iss   (paket\app önce "dotnet publish" ile hazırlanır; bkz. derle.ps1)

#define Surum "1.0.1"

[Setup]
AppId={{8E0C5B1A-3F4D-4C7B-9A26-5D1E2F3A4B6C}
AppName=DiskSağlık
AppVersion={#Surum}
AppVerName=DiskSağlık {#Surum}
AppPublisher=DiskSağlık
VersionInfoVersion={#Surum}
VersionInfoDescription=DiskSağlık kurulum programı
DefaultDirName={autopf}\DiskSaglik
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\dagitim
OutputBaseFilename=DiskSaglik_Kurulum_{#Surum}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\DiskSaglik\app.ico
UninstallDisplayIcon={app}\DiskSaglik.exe
UninstallDisplayName=DiskSağlık
InfoBeforeFile=bilgi.txt
CloseApplications=yes
RestartApplications=no
UsedUserAreasWarning=no

[Languages]
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[Files]
Source: "paket\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "BENIOKU.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\DiskSağlık"; Filename: "{app}\DiskSaglik.exe"
Name: "{autoprograms}\DiskSağlık - Beni oku"; Filename: "{app}\BENIOKU.txt"

[Registry]
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "DiskSaglik"; ValueData: """{app}\DiskSaglik.exe"""; Flags: uninsdeletevalue

[Run]
Filename: "{app}\DiskSaglik.exe"; Description: "DiskSağlık'ı şimdi başlat"; Flags: postinstall nowait runasoriginaluser skipifsilent
Filename: "{app}\BENIOKU.txt"; Description: "Beni oku dosyasını aç"; Flags: postinstall shellexec runasoriginaluser skipifsilent unchecked

[UninstallRun]
Filename: "{app}\DiskSaglik.exe"; Parameters: "--kaldir"; Flags: runhidden waituntilterminated; RunOnceId: "DiskSaglikKaldir"

[UninstallDelete]
Type: files; Name: "{app}\ayarlar.json"
Type: filesandordirs; Name: "{commonappdata}\DiskSaglik"
Type: filesandordirs; Name: "{localappdata}\DiskSaglik"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  R: Integer;
begin
  Result := '';
  { Güncellemede: çalışan tepsiyi ve süren ölçümü durdur (yalnız bu kurulumun kopyası) }
  if FileExists(ExpandConstant('{app}\DiskSaglik.exe')) then
    Exec(ExpandConstant('{app}\DiskSaglik.exe'), '--durdur', '', SW_HIDE, ewWaitUntilTerminated, R);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  R: Integer;
begin
  if CurStep = ssPostInstall then
  begin
    WizardForm.StatusLabel.Caption := 'SMART ölçüm görevi kaydediliyor...';
    if not Exec(ExpandConstant('{app}\DiskSaglik.exe'), '--kur', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, R) then
      R := -1;
    if R <> 0 then
      SuppressibleMsgBox('SMART ölçüm görevi kaydedilemedi (kod ' + IntToStr(R) + ').' + #13#10 +
        'Program açılır ama diskleri okuyamaz. Ayrıntı: ' + ExpandConstant('{commonappdata}') + '\DiskSaglik\gunluk',
        mbError, MB_OK, IDOK);
  end;
end;
