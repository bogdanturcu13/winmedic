; WinMedic installer (Inno Setup 6). Built by .github/workflows/release.yml:
;   ISCC.exe /DAppVersion=0.7.0 /DSourceDir=..\..\out\WinMedic /DOutputDir=..\..\out packaging\installer\WinMedic.iss
; Installs in Program Files, so only an administrator can change the program (WinMedic can run as administrator itself).
; Up to 0.12 it was installed for one user in %LocalAppData%\Programs: that copy is removed, and its data is kept.
; Uninstalling asks whether to put back the Windows settings. Silent uninstall leaves them, or puts them back with /UNDO.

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
PrivilegesRequired=admin
; The user's own folders are only used to find the copy and the shortcut of earlier versions.
UsedUserAreasWarning=no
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

[CustomMessages]
spanish.UndoQuestion=WinMedic ha cambiado ajustes de Windows que siguen puestos.%n%n¿Quieres dejarlos como estaban antes de desinstalar?
english.UndoQuestion=WinMedic changed Windows settings that are still in place.%n%nDo you want to put them back before uninstalling?
spanish.UndoFailed=Algunos ajustes no se han podido deshacer. Los detalles están en:%n%1
english.UndoFailed=Some settings could not be put back. The details are in:%n%1

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\WinMedic"; Filename: "{app}\WinMedic.exe"
Name: "{autodesktop}\WinMedic"; Filename: "{app}\WinMedic.exe"; Tasks: desktopicon
Name: "{autodesktop}\WinMedic"; Filename: "{app}\WinMedic.exe"; Check: HadDesktopIcon

[Run]
Filename: "{app}\WinMedic.exe"; Description: "{cm:LaunchProgram,WinMedic}"; Flags: nowait postinstall skipifsilent
; An update started from inside WinMedic installs silently and opens the app again.
Filename: "{app}\WinMedic.exe"; Flags: nowait runasoriginaluser; Check: WizardSilent

[UninstallRun]
; What versions up to 0.11 set up to run on their own: the weekly cleanup task and the sign-in check.
Filename: "{sys}\schtasks.exe"; Parameters: "/Delete /TN ""WinMedic\Weekly cleanup"" /F"; Flags: runhidden; RunOnceId: "DeleteCleanupTask"
Filename: "{sys}\reg.exe"; Parameters: "delete ""HKCU\Software\Microsoft\Windows\CurrentVersion\Run"" /v ""WinMedic Guardian"" /f"; Flags: runhidden; RunOnceId: "DeleteGuard"

[Code]
const
  { The uninstaller of the copy that versions up to 0.12 installed for one user. Expanded by cmd as that user. }
  OldUninstaller = '%LOCALAPPDATA%\Programs\WinMedic\unins000.exe';

var
  OldDesktopIcon: Boolean;
  UndoSettings: Boolean;

function InitializeSetup: Boolean;
begin
  OldDesktopIcon := FileExists(ExpandConstant('{userdesktop}\WinMedic.lnk'));
  Result := True;
end;

function HadDesktopIcon: Boolean;
begin
  Result := OldDesktopIcon;
end;

function IsRunning: Boolean;
var
  Code: Integer;
begin
  { find returns 0 when the name is in the list. }
  Result := Exec(ExpandConstant('{cmd}'), '/C tasklist /NH /FI "IMAGENAME eq WinMedic.exe" | find /I "WinMedic.exe"', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;

procedure CloseWinMedic;
var
  Code, I: Integer;
begin
  if not IsRunning then
    Exit;
  { Asks it to close, as the X button does. If it has not closed in 10 seconds, it is ended. }
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM WinMedic.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  for I := 1 to 20 do
  begin
    Sleep(500);
    if not IsRunning then
      Exit;
  end;
  Log('WinMedic did not close by itself');
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM WinMedic.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(1000);
end;

{ Before Setup looks for files in use: otherwise it waits for Windows to close WinMedic, which can take minutes. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseWinMedic;
  Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if CurStep = ssInstall then
  begin
    { Run as the user who started the installer, never as administrator: that folder can be written by any program. }
    if ExecAsOriginalUser(ExpandConstant('{cmd}'), '/C if exist "' + OldUninstaller + '" (exit 7) else (exit 0)', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 7) then
    begin
      ExecAsOriginalUser(ExpandConstant('{cmd}'), '/C ""' + OldUninstaller + '" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART"', '', SW_HIDE, ewWaitUntilTerminated, Code);
      Log('Earlier per-user copy removed, exit code ' + IntToStr(Code));
    end;
  end;
end;

function Cli(const Parameters: String): Integer;
begin
  if not Exec(ExpandConstant('{app}\winmedic-cli.exe'), Parameters, ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Result) then
    Result := -1;
end;

function HasParam(const Name: String): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), Name) = 0 then
      Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    CloseWinMedic;
    { 10: there are settings to put back. }
    if Cli('tweaks undo-all --check') = 10 then
    begin
      UndoSettings := HasParam('/UNDO');
      if not UninstallSilent then
        UndoSettings := MsgBox(CustomMessage('UndoQuestion'), mbConfirmation, MB_YESNO) = IDYES;
      if UndoSettings and (Cli('tweaks undo-all') <> 0) and not UninstallSilent then
        MsgBox(FmtMessage(CustomMessage('UndoFailed'), [ExpandConstant('{localappdata}\WinMedic\errors.log')]), mbInformation, MB_OK);
    end;
  end;
end;
