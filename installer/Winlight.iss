#define MyAppName "Winlight"
#define MyAppPublisher "Winlight Contributors"
#ifndef MyAppVersion
#define MyAppVersion "dev"
#endif
#ifndef PublishDir
#define PublishDir "..\artifacts\publish\win-x64"
#endif

[Setup]
AppId={{69C0EE65-A737-4C32-B731-0B4D780E7588}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\artifacts\release
OutputBaseFilename=Winlight-{#MyAppVersion}-win-x64-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
SetupIconFile=..\Winlight\Assets\App Icons\Winlight.ico
UninstallDisplayIcon={app}\Winlight.exe
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Winlight"; Filename: "{app}\Winlight.exe"
Name: "{group}\Uninstall Winlight"; Filename: "{uninstallexe}"
Name: "{group}\Remove Winlight user data"; Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\Remove-WinlightUserData.ps1"""; WorkingDir: "{app}"; IconFilename: "{app}\Winlight.exe"
Name: "{autodesktop}\Winlight"; Filename: "{app}\Winlight.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Winlight.exe"; Description: "Launch Winlight"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\Remove-WinlightUserData.ps1"" -StartupOnly -Force"; Flags: runhidden; RunOnceId: "RemoveWinlightStartupEntry"

[Code]
function InitializeUninstall(): Boolean;
var
  ResultCode: Integer;
begin
  Result := True;

  if MsgBox('Do you also want to remove Winlight user data for this Windows user?' + #13#10#13#10 +
    'This deletes settings, logs, and the local search index from %LOCALAPPDATA%\Winlight and %APPDATA%\Winlight.' + #13#10#13#10 +
    'It does not delete any files you indexed.',
    mbConfirmation, MB_YESNO) = IDYES then
  begin
    Exec(
      ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
      '-NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{app}\Remove-WinlightUserData.ps1') + '" -Force',
      ExpandConstant('{app}'),
      SW_HIDE,
      ewWaitUntilTerminated,
      ResultCode);
  end;
end;
