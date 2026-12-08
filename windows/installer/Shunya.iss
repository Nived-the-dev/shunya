[Setup]
AppId={{B7B593D9-174E-48C2-AB34-5B9A2528A392}
AppName=SHUNYA
AppVersion=0.2.0
DefaultDirName={localappdata}\Programs\SHUNYA
DefaultGroupName=SHUNYA
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=SHUNYA-Windows-Setup
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern
UninstallDisplayIcon={app}\Shunya.exe
[Files]
Source: "..\dist\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{group}\SHUNYA"; Filename: "{app}\Shunya.exe"
[Run]
Filename: "{app}\Shunya.exe"; Description: "Launch SHUNYA"; Flags: nowait postinstall skipifsilent
