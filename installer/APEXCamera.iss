#ifndef Payload
  #error "Run installer/build.ps1"
#endif
[Setup]
AppId=APEXCamera.Desktop
AppName=APEX Camera
AppVersion={#ReleaseVersion}
VersionInfoVersion={#ReleaseVersion}.0
DefaultDirName={localappdata}\Programs\APEX Camera
DefaultGroupName=APEX Camera
PrivilegesRequired=lowest
MinVersion=10.0.19041
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
AppMutex=Local\APEXCamera.Desktop
CloseApplications=yes
RestartApplications=no
WizardStyle=modern
SetupIconFile=..\Assets\app-icon.ico
UninstallDisplayIcon={app}\APEX Camera.exe
OutputDir=..\artifacts
OutputBaseFilename=APEX-Camera-Setup-{#ReleaseVersion}-x64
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
Name: "{group}\APEX Camera"; Filename: "{app}\APEX Camera.exe"
Name: "{autodesktop}\APEX Camera"; Filename: "{app}\APEX Camera.exe"; Tasks: desktopicon
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "APEX Camera"; Flags: uninsdeletevalue dontcreatekey
[Run]
Filename: "{app}\APEX Camera.exe"; Description: "{cm:LaunchProgram,APEX Camera}"; Flags: nowait postinstall skipifsilent
