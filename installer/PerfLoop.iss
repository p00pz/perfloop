; Inno Setup script. Build with installer\build.ps1 (publishes the app first).
#define AppName "PerfLoop"
#define AppVer "1.0.0"
[Setup]
AppId={{7C0E2B3A-5D41-4E6B-9B7A-3F1D8C2A9E40}
AppMutex=PerfLoop-7C0E2B3A-single
AppName={#AppName}
AppVersion={#AppVer}
AppPublisher=PerfLoop
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
OutputDir=..\release
OutputBaseFilename=PerfLoop-Setup-{#AppVer}
Compression=lzma2
SolidCompression=yes
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64compatible
ArchitecturesAllowed=x64compatible
SetupIconFile=..\src\PerfLoop.App\app.ico
UninstallDisplayIcon={app}\PerfLoop.exe
LicenseFile=..\NOTICE.md
WizardStyle=modern
[Languages]
Name: "arabic"; MessagesFile: "compiler:Languages\Arabic.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
[Files]
Source: "..\release\app\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion
Source: "..\NOTICE.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\PRIVACY.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\PerfLoop.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\PerfLoop.exe"; Tasks: desktopicon
[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"
[Run]
Filename: "{app}\PerfLoop.exe"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
[Code]
var
  KeepData: Boolean;

// True only when the undo journal really holds changes (after a full revert the file stays behind as an empty list).
function HasJournaledChanges: Boolean;
var Journal: AnsiString;
begin
  Result := LoadStringFromFile(ExpandConstant('{commonappdata}\PerfLoop\journal.json'), Journal) and (Pos('"TweakId"', String(Journal)) > 0);
end;

procedure CurUninstallStepChanged(S: TUninstallStep);
var Code: Integer;
begin
  if S = usUninstall then
    if HasJournaledChanges then
    begin
      // The journal is the only way back to the original settings, so it is deleted only after a revert that really succeeded.
      KeepData := True;
      if MsgBox('PerfLoop changed some Windows settings. Revert them to their original values before uninstalling? (Recommended)' + #13#10 + #13#10 +
                'غيّر PerfLoop بعض إعدادات ويندوز. هل تريد إرجاعها لقيمها الأصلية قبل الإزالة؟ (يُنصح)', mbConfirmation, MB_YESNO) = IDYES then
        if Exec(ExpandConstant('{app}\PerfLoop.exe'), '--revert-all', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0) then
          KeepData := False;
    end;
  if S = usPostUninstall then
    if not KeepData then
      DelTree(ExpandConstant('{commonappdata}\PerfLoop'), True, True, True);
end;
