#ifndef Payload
  #error "Run installer/build.ps1"
#endif
#if Ver < EncodeVer(6,6,0)
  #error "Inno Setup 6.6 or newer is required for the dark installer"
#endif
[Setup]
#ifdef IsolatedUpdateTest
AppId=APEXCameraD.IsolatedUpdateTest
Uninstallable=no
CreateUninstallRegKey=no
UsePreviousAppDir=no
#else
AppId=APEXCameraD.Desktop
#endif
AppName=APEX CameraD
AppVersion={#ReleaseVersion}
VersionInfoVersion={#ReleaseVersion}.0
DefaultDirName={localappdata}\Programs\APEX CameraD
DefaultGroupName=APEX CameraD
PrivilegesRequired=lowest
MinVersion=10.0.19041
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Restart Manager asks to close running copies on Preparing to Install.
; AppMutex would block Setup before that page.
CloseApplications=yes
RestartApplications=no
UsePreviousLanguage=yes
UsePreviousTasks=yes
WizardStyle=modern dark includetitlebar
SetupIconFile=..\Assets\app-icon.ico
UninstallDisplayIcon={app}\Assets\app-icon-{#ReleaseVersion}.ico
ChangesAssociations=yes
OutputDir=..\artifacts
OutputBaseFilename=APEX-CameraD-Setup-{#ReleaseVersion}-x64
Compression=lzma2/fast
SolidCompression=yes
[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked
Name: "startup"; Description: "{cm:AddToStartup}"; Flags: unchecked
Name: "virtualcamera"; Description: "{cm:InstallVirtualCamera}"
[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; A new icon path per release avoids Explorer reusing the previous cached icon.
Source: "{#Payload}\Assets\app-icon.ico"; DestDir: "{app}\Assets"; DestName: "app-icon-{#ReleaseVersion}.ico"; Flags: ignoreversion
Source: "language-en.txt"; DestDir: "{app}"; DestName: "install-language.txt"; Languages: en; Flags: ignoreversion
Source: "language-ru.txt"; DestDir: "{app}"; DestName: "install-language.txt"; Languages: ru; Flags: ignoreversion
#ifndef IsolatedUpdateTest
[Icons]
Name: "{group}\APEX CameraD"; Filename: "{app}\APEX CameraD.exe"; WorkingDir: "{app}"; IconFilename: "{app}\Assets\app-icon-{#ReleaseVersion}.ico"
Name: "{autodesktop}\APEX CameraD"; Filename: "{app}\APEX CameraD.exe"; WorkingDir: "{app}"; IconFilename: "{app}\Assets\app-icon-{#ReleaseVersion}.ico"; Check: ShouldCreateDesktopShortcut
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "APEX CameraD"; Flags: uninsdeletevalue dontcreatekey
[Run]
Filename: "{app}\APEX CameraD.exe"; Parameters: "--enable-startup"; Tasks: startup; Flags: waituntilterminated runhidden; Check: NotDirectUpdate
Filename: "{app}\APEX CameraD.exe"; Parameters: "--setup-vcam"; Tasks: virtualcamera; Flags: waituntilterminated runhidden; Check: NotDirectUpdate
Filename: "{app}\APEX CameraD.exe"; Description: "{cm:LaunchProgram,APEX CameraD}"; Flags: nowait postinstall skipifsilent
#endif

[CustomMessages]
en.AddToStartup=Add to Windows startup
ru.AddToStartup=Добавить в автозагрузку
en.InstallVirtualCamera=Install virtual camera (Windows 11)
ru.InstallVirtualCamera=Установить виртуальную камеру (Windows 11)
en.CloseBeforeUninstall=Please close APEX CameraD, then click Retry to continue uninstalling.
ru.CloseBeforeUninstall=Закройте APEX CameraD и нажмите «Повторить», чтобы продолжить удаление.
en.ComponentCleanupFailed=Could not remove the virtual camera component. Uninstallation has been canceled; the application is still installed.
ru.ComponentCleanupFailed=Не удалось удалить компонент виртуальной камеры. Удаление отменено; приложение осталось установленным.

[Code]
var ComponentRestartRequired: Boolean;

function NotDirectUpdate: Boolean;
var I: Integer;
begin
  Result := True;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/DIRECTUPDATE') = 0 then
      Result := False;
end;

function InitializeUninstall: Boolean;
begin
  Result := True;
  { Keep the previous running-app safeguard for removal only. }
  while CheckForMutexes('Local\APEXCameraD.Desktop') do begin
    if MsgBox(CustomMessage('CloseBeforeUninstall'), mbInformation, MB_RETRYCANCEL) = IDCANCEL then begin
      Result := False;
      Exit;
    end;
  end;
end;

function ShouldCreateDesktopShortcut: Boolean;
begin
  { Refresh an existing desktop shortcut even if its optional task is unchecked. }
  Result := (NotDirectUpdate and WizardIsTaskSelected('desktopicon')) or
    FileExists(ExpandConstant('{autodesktop}\APEX CameraD.lnk'));
end;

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
