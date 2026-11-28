#ifndef Payload
  #error "Run installer/build.ps1"
#endif
[Setup]
AppId=APEXCameraD.Desktop
AppName=APEX CameraD
AppVersion={#ReleaseVersion}
VersionInfoVersion={#ReleaseVersion}.0
DefaultDirName={localappdata}\Programs\APEX CameraD
DefaultGroupName=APEX CameraD
PrivilegesRequired=lowest
MinVersion=10.0.19041
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
AppMutex=Local\APEXCameraD.Desktop
CloseApplications=yes
RestartApplications=no
WizardStyle=modern
SetupIconFile=..\Assets\app-icon.ico
UninstallDisplayIcon={app}\APEX CameraD.exe
OutputDir=..\artifacts
OutputBaseFilename=APEX-CameraD-Setup-{#ReleaseVersion}-x64
Compression=lzma2/fast
SolidCompression=yes
[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked
[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "language-en.txt"; DestDir: "{app}"; DestName: "install-language.txt"; Languages: en; Flags: ignoreversion
Source: "language-ru.txt"; DestDir: "{app}"; DestName: "install-language.txt"; Languages: ru; Flags: ignoreversion
[Icons]
Name: "{group}\APEX CameraD"; Filename: "{app}\APEX CameraD.exe"
Name: "{autodesktop}\APEX CameraD"; Filename: "{app}\APEX CameraD.exe"; Tasks: desktopicon
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "APEX CameraD"; Flags: uninsdeletevalue dontcreatekey
[Run]
Filename: "{app}\APEX CameraD.exe"; Description: "{cm:LaunchProgram,APEX CameraD}"; Flags: nowait postinstall skipifsilent

[CustomMessages]
en.ComponentCleanupFailed=Could not remove the virtual camera component. Uninstallation has been canceled; the application is still installed.
ru.ComponentCleanupFailed=Не удалось удалить компонент виртуальной камеры. Удаление отменено; приложение осталось установленным.

[Code]
var ComponentRestartRequired: Boolean;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var ExitCode: Integer;
begin
  if CurUninstallStep = usUninstall then begin
    if RegKeyExists(HKLM64, 'SOFTWARE\Classes\CLSID\{D7F90BB3-C29C-4F31-A7DD-79F40334B106}') then begin
      if not ShellExec('runas', ExpandConstant('{app}\APEX CameraD.exe'), '--remove-vcam', '', SW_HIDE, ewWaitUntilTerminated, ExitCode) then begin
        MsgBox(CustomMessage('ComponentCleanupFailed'), mbError, MB_OK);
        Abort;
      end;
      if (ExitCode <> 0) and (ExitCode <> 3010) then begin
        MsgBox(CustomMessage('ComponentCleanupFailed'), mbError, MB_OK);
        Abort;
      end;
      ComponentRestartRequired := ExitCode = 3010;
    end;
  end;
end;

function UninstallNeedRestart: Boolean;
begin
  Result := ComponentRestartRequired;
end;
