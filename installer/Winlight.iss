#define MyAppName "Winlight"
#define MyAppPublisher "grp"
#ifndef MyAppVersion
#define MyAppVersion "dev"
#endif
; x64, x86 or arm64
#ifndef Arch
#define Arch "x64"
#endif
#ifndef PublishDir
#define PublishDir "..\artifacts\publish\win-" + Arch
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
OutputBaseFilename=Winlight-{#MyAppVersion}-win-{#Arch}-setup
; Stops with a message on a PC that cannot run this build. ARM PCs with Windows 11 can also run x64 programs.
#if Arch == "arm64"
ArchitecturesAllowed=arm64
#elif Arch == "x86"
ArchitecturesAllowed=x86compatible
#else
ArchitecturesAllowed=x64compatible
#endif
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

; Parts of the Windows App SDK that came with older versions. Setup only adds files, so updates have to remove them.
[InstallDelete]
Type: files; Name: "{app}\DirectML.dll"
Type: files; Name: "{app}\onnxruntime.dll"
Type: files; Name: "{app}\NPUDetect.dll"
Type: files; Name: "{app}\SessionHandleIPCProxyStub.dll"
Type: files; Name: "{app}\workloads*.json"
Type: files; Name: "{app}\Microsoft.ML.OnnxRuntime.dll"
Type: files; Name: "{app}\Microsoft.Graphics.Imaging*"
Type: files; Name: "{app}\Microsoft.Graphics.Internal.Imaging.winmd"
Type: files; Name: "{app}\Microsoft.Windows.AI.*"
Type: files; Name: "{app}\Microsoft.Windows.ImageCreationInternal.winmd"
Type: files; Name: "{app}\Microsoft.Windows.Internal.*.winmd"
Type: files; Name: "{app}\Microsoft.Windows.Private*.winmd"
Type: files; Name: "{app}\Microsoft.Windows.SemanticSearch*.winmd"
Type: files; Name: "{app}\Microsoft.Windows.Vision*.winmd"
Type: files; Name: "{app}\Microsoft.Windows.Widgets*"
Type: files; Name: "{app}\Microsoft.Windows.Workloads*"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Winlight"; Filename: "{app}\Winlight.exe"
Name: "{group}\Uninstall Winlight"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Winlight"; Filename: "{app}\Winlight.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Winlight.exe"; Description: "Launch Winlight"; Flags: nowait postinstall skipifsilent

[Code]
// Removes the texts in other languages, one folder each, that came with older versions.
procedure CurStepChanged(CurStep: TSetupStep);
var
  Folder: TFindRec;
  Path: String;
begin
  if (CurStep <> ssInstall) or not FindFirst(ExpandConstant('{app}\*'), Folder) then
    Exit;

  try
    repeat
      Path := ExpandConstant('{app}\') + Folder.Name;
      if (Folder.Attributes and FILE_ATTRIBUTE_DIRECTORY <> 0) and FileExists(Path + '\Microsoft.ui.xaml.dll.mui') then
      begin
        DeleteFile(Path + '\Microsoft.ui.xaml.dll.mui');
        DeleteFile(Path + '\Microsoft.UI.Xaml.Phone.dll.mui');
        RemoveDir(Path);
      end;
    until not FindNext(Folder);
  finally
    FindClose(Folder);
  end;
end;

// Runs after the user has confirmed the uninstall, and before any file is removed.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Options: String;
  ResultCode: Integer;
begin
  if CurUninstallStep <> usUninstall then
    Exit;

  Options := '-Force -KeepUserData';
  if not UninstallSilent and
    (MsgBox('Do you also want to remove Winlight user data for this Windows user?' + #13#10#13#10 +
    'This deletes settings, logs, and the local search index from %LOCALAPPDATA%\Winlight and %APPDATA%\Winlight.' + #13#10#13#10 +
    'It does not delete any files you indexed.',
    mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
    Options := '-Force';

  // Also closes Winlight, whose files could not be removed while it runs, and turns off "Run at startup".
  Exec(
    ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{app}\Remove-WinlightUserData.ps1') + '" ' + Options,
    ExpandConstant('{app}'),
    SW_HIDE,
    ewWaitUntilTerminated,
    ResultCode);
end;
