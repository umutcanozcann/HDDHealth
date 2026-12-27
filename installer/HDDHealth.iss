; HDDHealth installer (Inno Setup 7)
; Build with build.ps1, which prepares package\app first.

#define AppVer "1.1.0"
; Version 1.0.1 was installed under another name (DiskSaglik) with this id
#define OldKey "Software\Microsoft\Windows\CurrentVersion\Uninstall\{8E0C5B1A-3F4D-4C7B-9A26-5D1E2F3A4B6C}_is1"

[Setup]
AppId={{B7F2D6A4-51C8-4E0F-8D93-2A6C9E7F1B35}
AppName=HDDHealth
AppVersion={#AppVer}
AppVerName=HDDHealth {#AppVer}
AppPublisher=HopeTech
AppPublisherURL=https://hopetech.tr
AppCopyright=Copyright (c) 2026 Umut Can ÖZCAN (HopeTech)
VersionInfoVersion={#AppVer}
VersionInfoDescription=HDDHealth Setup
DefaultDirName={autopf}\HDDHealth
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=..\dist
OutputBaseFilename=HDDHealth_Setup_{#AppVer}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\HDDHealth\app.ico
UninstallDisplayIcon={app}\HDDHealth.exe
UninstallDisplayName=HDDHealth
InfoBeforeFile=info.txt
CloseApplications=yes
RestartApplications=no
UsedUserAreasWarning=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "package\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "README.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; DestName: "THIRD-PARTY-NOTICES.txt"; Flags: ignoreversion
Source: "..\DOTNET-THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\HDDHealth"; Filename: "{app}\HDDHealth.exe"
Name: "{autoprograms}\HDDHealth - Read me"; Filename: "{app}\README.txt"

[Registry]
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "HDDHealth"; ValueData: """{app}\HDDHealth.exe"""; Flags: uninsdeletevalue

[Run]
Filename: "{app}\HDDHealth.exe"; Parameters: "--window"; Description: "Start HDDHealth now"; Flags: postinstall nowait runasoriginaluser skipifsilent
Filename: "{app}\README.txt"; Description: "Open the read-me file"; Flags: postinstall shellexec runasoriginaluser skipifsilent unchecked

[UninstallRun]
Filename: "{app}\HDDHealth.exe"; Parameters: "--uninstall"; Flags: runhidden waituntilterminated; RunOnceId: "HDDHealthUninstall"

[UninstallDelete]
Type: files; Name: "{app}\settings.json"
Type: filesandordirs; Name: "{commonappdata}\HDDHealth"
Type: filesandordirs; Name: "{localappdata}\HDDHealth"

[Code]
function OldHistoryCopy: String;
begin
  Result := ExpandConstant('{tmp}\history-1.0.1.tsv');
end;

{ Version 1.0.1 (DiskSaglik) would otherwise keep running next to this one. Its uninstaller deletes
  its data folder, so the measurement history is copied first. }
procedure RemoveOldVersion;
var
  U, H: String;
  R: Integer;
begin
  if not RegQueryStringValue(HKLM, '{#OldKey}', 'UninstallString', U) then Exit;
  H := ExpandConstant('{commonappdata}\DiskSaglik\gecmis.tsv');
  if FileExists(H) and not CopyFile(H, OldHistoryCopy, False) then
  begin
    Log('Old history could not be copied; version 1.0.1 is left in place');
    SuppressibleMsgBox('The measurement history of version 1.0.1 (DiskSaglik) could not be copied, so that version was not removed. ' +
      'You can uninstall it from Settings > Apps.', mbInformation, MB_OK, IDOK);
    Exit;
  end;
  if not Exec(RemoveQuotes(U), '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, R) then
    R := -1;
  Log('Version 1.0.1 uninstalled, exit code ' + IntToStr(R));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  R: Integer;
begin
  Result := '';
  { Update: stop the running tray and measurement (only the copy in this folder) }
  if FileExists(ExpandConstant('{app}\HDDHealth.exe')) then
    Exec(ExpandConstant('{app}\HDDHealth.exe'), '--stop', '', SW_HIDE, ewWaitUntilTerminated, R);
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  R: Integer;
begin
  if CurStep = ssInstall then
    RemoveOldVersion;
  if CurStep = ssPostInstall then
  begin
    WizardForm.StatusLabel.Caption := 'Registering the SMART measurement task...';
    if not Exec(ExpandConstant('{app}\HDDHealth.exe'), '--install', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, R) then
      R := -1;
    if R <> 0 then
      SuppressibleMsgBox('The SMART measurement task could not be registered (code ' + IntToStr(R) + ').' + #13#10 +
        'The program will start but cannot read the disks. Details: ' + ExpandConstant('{commonappdata}') + '\HDDHealth\logs',
        mbError, MB_OK, IDOK);
    if FileExists(OldHistoryCopy) then
      CopyFile(OldHistoryCopy, ExpandConstant('{commonappdata}\HDDHealth\history-1.0.1.tsv'), False);
  end;
end;
