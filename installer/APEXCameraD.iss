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
[Icons]
Name: "{group}\APEX CameraD"; Filename: "{app}\APEX CameraD.exe"
Name: "{autodesktop}\APEX CameraD"; Filename: "{app}\APEX CameraD.exe"; Tasks: desktopicon
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "APEX CameraD"; Flags: uninsdeletevalue dontcreatekey
[Run]
Filename: "{app}\APEX CameraD.exe"; Description: "{cm:LaunchProgram,APEX CameraD}"; Flags: nowait postinstall skipifsilent
