; Inno Setup script for WallNote  (compile with build-installer.ps1)
#define AppName "WallNote"
#define AppVersion "1.0.0"

[Setup]
AppId={{6F1C2E4A-7B1D-4C55-9A1E-0F3A5B7C9D21}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=WallNote
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=WallNote-Setup
SetupIconFile=..\Assets\app.ico
UninstallDisplayIcon={app}\WallNote.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"

[Files]
Source: "..\publish\WallNote.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\WallNote.exe"
Name: "{autoprograms}\{#AppName} - Edit wallpaper"; Filename: "{app}\WallNote.exe"; Parameters: "--edit"
Name: "{autoprograms}\{#AppName} - Apply notes"; Filename: "{app}\WallNote.exe"; Parameters: "--apply"
Name: "{autoprograms}\{#AppName} - Black page"; Filename: "{app}\WallNote.exe"; Parameters: "--black"
Name: "{autoprograms}\{#AppName} - White page"; Filename: "{app}\WallNote.exe"; Parameters: "--white"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\WallNote.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\WallNote.exe"; Description: "Launch {#AppName}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""WallNote Auto"" /F"; Flags: runhidden
