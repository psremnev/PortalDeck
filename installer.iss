[Setup]
AppName=PortalDeck
AppVersion=1.0.0
DefaultDirName={autopf}\PortalDeck
DefaultGroupName=PortalDeck
OutputDir=installer_output
OutputBaseFilename=PortalDeck-Setup
SetupIconFile=app.ico
UninstallDisplayIcon={app}\PortalDeck.exe
Compression=lzma2
SolidCompression=yes
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[Files]
Source: "publish\PortalDeck.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\PortalDeck"; Filename: "{app}\PortalDeck.exe"

[Run]
Filename: "{app}\PortalDeck.exe"; Description: "Запустить PortalDeck"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{userappdata}\PortalDeck"
