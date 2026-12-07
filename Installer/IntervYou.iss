; Interv_You installer (Inno Setup 6)
;
; In Unity: menu Interv_You > Build Windows + installer (does steps 1 and 2 with the version of Player Settings).
; By hand:
; 1. Build the game in Unity: File > Build Profiles > Windows, output folder Build\Windows (file Interv_You.exe).
; 2. Compile this script with ISCC.exe (Inno Setup 6):  ISCC.exe /DAppVersion=1.0.0 Installer\IntervYou.iss
;    Other build folder:  ISCC.exe /DAppVersion=1.0.1 /DBuildDir="D:\MyBuild" Installer\IntervYou.iss
; 3. Result: Installer\Output\IntervYou_Setup_<version>.exe, to attach to the GitHub release.
;
; Installed for all users (Program Files + Start menu and desktop shortcuts for every account): IT installs it
; once per lab PC, silently if needed:  IntervYou_Setup_1.0.0.exe /VERYSILENT /ALLUSERS
; Without admin rights, the setup offers "install for me only" (user's AppData\Local\Programs).
; Each student's data stays in their own Windows profile (AppData\LocalLow\Lykos Innovations\Interv_You):
; the app never writes in its install folder, and uninstalling never deletes that data.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef BuildDir
  #define BuildDir "..\Build\Windows"
#endif
#define AppName "Interv_You"
#define AppExe "Interv_You.exe"

[Setup]
; Never change AppId: Windows uses it to recognise an update of the installed app.
AppId={{CE3A955E-63D9-4654-880C-9522A283D7D6}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Lykos Innovations
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputDir=Output
OutputBaseFilename=IntervYou_Setup_{#AppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[InstallDelete]
; An update replaces the whole game folder (no old files left behind)
Type: filesandordirs; Name: "{app}\Interv_You_Data"

[Files]
Source: "{#BuildDir}\*"; DestDir: "{app}"; \
  Excludes: "*_BurstDebugInformation_DoNotShip,*_BackUpThisFolder_ButDontShipItWithYourGame,*.pdb"; \
  Flags: ignoreversion recursesubdirs createallsubdirs
; Database creation script (documentation: the app creates its tables by itself at first launch)
Source: "database\create_database.sql"; DestDir: "{app}\database"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
