; WinMedic installer (Inno Setup 6). Built by .github/workflows/release.yml:
;   ISCC.exe /DAppVersion=0.7.0 /DSourceDir=..\..\out\WinMedic /DOutputDir=..\..\out packaging\installer\WinMedic.iss
; Installs for the current user (no administrator prompt), adds a Start menu entry and an uninstaller.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\..\out\WinMedic"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\out"
#endif

[Setup]
AppId={{6D3F2C8A-4E1B-4B7A-9C55-2F0E8B1D7A41}
AppName=WinMedic
AppVersion={#AppVersion}
AppVerName=WinMedic {#AppVersion}
AppPublisher=WinMedic contributors
AppPublisherURL=https://github.com/bogdanturcu13/winmedic
AppSupportURL=https://github.com/bogdanturcu13/winmedic/issues
AppUpdatesURL=https://github.com/bogdanturcu13/winmedic/releases
DefaultDirName={autopf}\WinMedic
DefaultGroupName=WinMedic
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir={#OutputDir}
OutputBaseFilename=WinMedic-Setup-x64
SetupIconFile=..\..\src\WinMedic.App\Assets\WinMedic.ico
UninstallDisplayIcon={app}\WinMedic.exe
UninstallDisplayName=WinMedic
LicenseFile=..\..\LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\WinMedic"; Filename: "{app}\WinMedic.exe"
Name: "{autodesktop}\WinMedic"; Filename: "{app}\WinMedic.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\WinMedic.exe"; Description: "{cm:LaunchProgram,WinMedic}"; Flags: nowait postinstall skipifsilent
; An update started from inside WinMedic installs silently and opens the app again.
Filename: "{app}\WinMedic.exe"; Flags: nowait runasoriginaluser; Check: WizardSilent

[UninstallRun]
; What WinMedic set up to run on its own: the weekly cleanup task and the sign-in check. Settings you changed in
; Windows stay as they are; undo them from the Changes page before uninstalling if you want them back.
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""WinMedic\Weekly cleanup"" /F"; Flags: runhidden; RunOnceId: "DeleteCleanupTask"
Filename: "{sys}\reg.exe"; Parameters: "delete ""HKCU\Software\Microsoft\Windows\CurrentVersion\Run"" /v ""WinMedic Guardian"" /f"; Flags: runhidden; RunOnceId: "DeleteGuard"
