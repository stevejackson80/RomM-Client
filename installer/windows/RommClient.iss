; Windows installer for RomM Client (Inno Setup 6).
;
;   iscc installer\windows\RommClient.iss /DAppVersion=1.2.3 /DSourceDir=<folder with the native build> /DOutputDir=<folder>
;
; Two ways to install, chosen on the first page:
;   Normal   - program in %LOCALAPPDATA%\Programs\RomM-Client (or Program Files when run as administrator), shortcuts and an
;              uninstaller, and all data (settings, library, games, saves) in %LOCALAPPDATA%\RomM-Client. An "installed.marker"
;              file next to the program tells the app to use that per-user data folder.
;   Portable - any folder (default <system drive>\Games\RomM-Client) holding the program and a "data" folder next to it.
;              No marker and no uninstaller (delete the folder to remove it); Start menu and desktop shortcuts are optional.
; Silent installs: /VERYSILENT /PORTABLE=1 for portable; add /DIR="path" to choose the folder, and /TASKS="portablestartmenu,portabledesktop"
; to create the optional shortcuts. /RELAUNCH=1 starts the app again when the install is done (used by the in-app update).

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\..\app-native"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\installer-out"
#endif

#define AppName "RomM Client"
#define AppExe "RommFrontend.exe"

[Setup]
AppId={{6B0F4E0C-2D5A-4C57-9A41-7A2D0D3C8E91}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=RomM Client
DefaultDirName={code:DefaultDir}
DisableProgramGroupPage=yes
DisableDirPage=no
UsePreviousAppDir=yes
; A normal install needs no administrator rights (everything is per user); the dialog offers an all-users install.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
Uninstallable=not IsPortable
CreateUninstallRegKey=not IsPortable
UninstallDisplayIcon={app}\{#AppExe}
SetupIconFile=..\..\src\RommFrontend.Desktop\Assets\app.ico
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
OutputDir={#OutputDir}
OutputBaseFilename=RommClient-Setup-{#AppVersion}

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; Flags: unchecked; Check: not IsPortable
; A portable install touches nothing outside its folder unless you ask: these shortcuts are optional, and because a portable
; copy has no uninstaller they stay until you delete them yourself.
Name: "portablestartmenu"; Description: "Create a &Start menu shortcut (not removed if you delete the folder)"; Flags: unchecked; Check: IsPortable
Name: "portabledesktop"; Description: "Create a &desktop shortcut (not removed if you delete the folder)"; Flags: unchecked; Check: IsPortable

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Check: not IsPortable
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon; Check: not IsPortable
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: portablestartmenu; Check: IsPortable
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: portabledesktop; Check: IsPortable

[Run]
Filename: "{app}\{#AppExe}"; Description: "Start {#AppName}"; Flags: nowait postinstall skipifsilent
; An update started from inside the app (silent, /RELAUNCH=1) starts the new version when it is done.
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: RelaunchRequested

[UninstallDelete]
Type: files; Name: "{app}\installed.marker"

[Code]
var
  ModePage: TInputOptionWizardPage;

function RelaunchRequested: Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;

function IsPortable: Boolean;
begin
  if ModePage <> nil then
    Result := ModePage.Values[1]
  else
    Result := ExpandConstant('{param:PORTABLE|0}') = '1';
end;

function DefaultDir(Param: String): String;
begin
  if IsPortable then
    Result := ExpandConstant('{sd}\Games\RomM-Client')
  else
    Result := ExpandConstant('{autopf}\RomM-Client');
end;

procedure InitializeWizard;
begin
  ModePage := CreateInputOptionPage(wpWelcome, 'Installation type', 'How do you want to install {#AppName}?',
    'Choose where the program and your data (settings, library, downloaded games and saves) will live.',
    True, False);
  ModePage.Add('Normal: install for this user; your data is kept in %LOCALAPPDATA%\RomM-Client');
  ModePage.Add('Portable: one folder you choose holds the program and its data, nothing else is touched');
  ModePage.Values[0] := ExpandConstant('{param:PORTABLE|0}') <> '1';
  ModePage.Values[1] := not ModePage.Values[0];
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  // Offer the folder that suits the chosen type; the player can still change it on the next page.
  // (Not when the folder was given with /DIR=, which silent installs rely on.)
  if (CurPageID = ModePage.ID) and (ExpandConstant('{param:DIR|}') = '') then
    WizardForm.DirEdit.Text := DefaultDir('');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if (CurStep = ssPostInstall) and (not IsPortable) then
    SaveStringToFile(ExpandConstant('{app}\installed.marker'),
      'Written by the installer: this copy keeps its data in %LOCALAPPDATA%\RomM-Client.' + #13#10, False);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{localappdata}\RomM-Client');
    if DirExists(DataDir) and (not UninstallSilent) then
      if MsgBox('Also delete your settings, library, downloaded games, saves and installed emulators in' + #13#10 +
                DataDir + ' ?' + #13#10#13#10 + 'Choose No to keep them for a later reinstall.',
                mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(DataDir, True, True, True);
  end;
end;
