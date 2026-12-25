; Inno Setup for ZoomClear.
; At the start it asks: install only for me (no administrator, in %LOCALAPPDATA%\Programs, the default)
; or for all users (administrator, in Program Files). Command line: /CURRENTUSER or /ALLUSERS.
; The app updates itself by replacing its files in this folder (it downloads the portable release file
; by its exact name, never the Setup), so in an all-users install the folder is made writable for users.
#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\app"
#endif

[Setup]
AppId={{44A27111-2906-48B8-9EC3-AD9AE873F2F5}
AppName=ZoomClear
AppVersion={#AppVersion}
AppVerName=ZoomClear {#AppVersion}
AppPublisher=polemarxos
AppPublisherURL=https://polemarxos.github.io/app/zoomclear/
AppSupportURL=https://github.com/polemarxos/ZoomClear/issues
DefaultDirName={autopf}\ZoomClear
DefaultGroupName=ZoomClear
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
UsePreviousPrivileges=yes
OutputDir=..\dist
OutputBaseFilename=ZoomClear-Setup-{#AppVersion}
SetupIconFile=..\ZoomClear\app.ico
UninstallDisplayIcon={app}\ZoomClear.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no

[Languages]
#if FileExists(CompilerPath + "Languages\Unofficial\Greek.isl")
Name: "greek"; MessagesFile: "compiler:Languages\Unofficial\Greek.isl"
#elif FileExists(CompilerPath + "Languages\Greek.isl")
Name: "greek"; MessagesFile: "compiler:Languages\Greek.isl"
#endif
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Dirs]
; Self-update writes here, also in an all-users install.
Name: "{app}"; Permissions: users-modify

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[UninstallDelete]
; Files the app made itself.
Type: files; Name: "{app}\ZoomClear*.old*"
Type: files; Name: "{app}\*.old.exe"
Type: filesandordirs; Name: "{app}\tools"

[Icons]
Name: "{group}\ZoomClear"; Filename: "{app}\ZoomClear.exe"
Name: "{group}\{cm:UninstallProgram,ZoomClear}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\ZoomClear"; Filename: "{app}\ZoomClear.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\ZoomClear.exe"; Description: "{cm:LaunchProgram,ZoomClear}"; Flags: nowait postinstall skipifsilent
