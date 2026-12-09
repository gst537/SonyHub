; Per-user installer (no admin prompt). Built by CI:
;   ISCC /DMyArch=x64|arm64 /DMyVersion=1.2.3 /DSourceDir=<published app dir> /DOutDir=<dir> SonyHub.iss
#ifndef MyArch
  #error Pass /DMyArch=x64 or /DMyArch=arm64
#endif
#ifndef MyVersion
  #define MyVersion "0.0.0"
#endif

[Setup]
; AppId must never change: it is how upgrades and uninstall find the previous install.
AppId={{6B3F7C52-1D4E-4B8A-9C0E-5A2F8E7D1C34}
AppName=Sony Hub
AppVersion={#MyVersion}
AppPublisher=Sony Hub
AppPublisherURL=https://github.com/gst537/SonyHub
DefaultDirName={localappdata}\Programs\Sony Hub
DefaultGroupName=Sony Hub
PrivilegesRequired=lowest
UninstallDisplayIcon={app}\SonyHub.exe
OutputDir={#OutDir}
OutputBaseFilename=Sony-Hub-v{#MyVersion}-Windows-{#MyArch}-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
; The app holds this mutex while running: Setup asks the user to close it instead of failing on locked files.
AppMutex=Global\SonyHub_WinUI_SingleInstance
CloseApplications=yes
MinVersion=10.0.17763
#if MyArch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\Sony Hub"; Filename: "{app}\SonyHub.exe"

[Run]
Filename: "{app}\SonyHub.exe"; Description: "Launch Sony Hub"; Flags: nowait postinstall skipifsilent
