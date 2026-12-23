; Meerkat EOS installer.
; Per-user install: no administrator rights required, and the in-app updater can
; continue to replace files in the install directory.
;
; Build the app first:
;   dotnet publish src\Canon70DWebcam.App\Canon70DWebcam.App.csproj -c Release -r win-x64 --self-contained true -o dist\MeerkatEOS-win-x64
; Then compile this script with Inno Setup 6:
;   "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" installer\MeerkatEOS.iss

#define MyAppName "Meerkat EOS"
#define MyAppVersion "1.5.0"
#define MyAppPublisher "Meerkat EOS"
#define MyAppURL "https://github.com/Yeti822/meerkat-eos"
#define MyAppExeName "MeerkatEOS.exe"

[Setup]
AppId={{3216FBF2-84B4-4B09-B40E-A5864637A73B}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}/releases
AppCopyright=Meerkat EOS
VersionInfoVersion=1.5.0.0
VersionInfoProductVersion=1.5.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} installer
VersionInfoProductName={#MyAppName}
DefaultDirName={localappdata}\Programs\MeerkatEOS
DefaultGroupName={#MyAppName}
DisableDirPage=yes
DisableProgramGroupPage=yes
AllowNoIcons=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.19041
CloseApplications=yes
RestartApplications=no
AppMutex=MeerkatEOS.SingleInstance
SetupMutex=MeerkatEOS.Setup
UsePreviousAppDir=no
UsePreviousGroup=no
OutputDir=..\dist
OutputBaseFilename=MeerkatEOS-Setup
SetupIconFile=..\src\Canon70DWebcam.App\Assets\app.ico
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
SetupLogging=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
; The full self-contained app: runtime, EDSDK, virtual-camera filter, notices, README.
Source: "..\dist\MeerkatEOS-win-x64\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Comment: "{#MyAppName} - Canon EOS live view and virtual camera"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Comment: "{#MyAppName} - Canon EOS live view and virtual camera"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
; The setup-mode registration in [Code] runs first; this exposes the normal launcher.
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Inno Setup processes [UninstallRun] before deleting files, so the app can remove
; its per-user DirectShow registration.
Filename: "{app}\{#MyAppExeName}"; Parameters: "--unregister-virtual-camera"; Flags: runhidden waituntilterminated; RunOnceId: "MeerkatEOSUnregisterVirtualCamera"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Messages]
FinishedLabel=Setup has installed {#MyAppName}. If OBS was already running, close and reopen it so it can see "Meerkat EOS Virtual Camera".

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
begin
  if CurStep = ssPostInstall then
  begin
    { Register from the installed path, even if the user previously disabled auto-registration. }
    if (not Exec(ExpandConstant('{app}\{#MyAppExeName}'), '--register-virtual-camera', '', SW_HIDE, ewWaitUntilTerminated, ResultCode)) or (ResultCode <> 0) then
    begin
      MsgBox('Meerkat EOS was installed, but its virtual camera could not be registered automatically.' + #13#10#13#10 +
        'Open Meerkat EOS, go to the Output tab, and click "Reinstall virtual camera".',
        mbError, MB_OK);
    end;
  end;
end;
