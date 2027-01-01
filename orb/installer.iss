#define MyAppName "Grok Orb"
#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif
#define MyAppExeName "GrokOrb.exe"

[Setup]
AppId={{8F3C2A91-6B47-4E1D-9C08-5A7E2D4B91F0}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher=Corgi Grok
AppCopyright=Copyright (c) 2027 Corgi Grok
VersionInfoVersion={#MyAppVersion}
VersionInfoProductVersion={#MyAppVersion}
VersionInfoProductName={#MyAppName}
VersionInfoCompany=Corgi Grok
VersionInfoDescription=Grok Orb Setup
DefaultDirName={localappdata}\Programs\Grok Orb
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=GrokOrbSetup
Compression=lzma
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
SetupLogging=no
UsedUserAreasWarning=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked
Name: "startup"; Description: "Start Grok Orb when I sign in to Windows"; GroupDescription: "Startup:"; Flags: unchecked

[Files]
Source: "GrokOrb.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\Grok Orb"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Uninstall Grok Orb"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Grok Orb"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon
Name: "{userstartup}\Grok Orb"; Filename: "{app}\{#MyAppExeName}"; Tasks: startup

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Start Grok Orb"; Flags: nowait postinstall skipifsilent
