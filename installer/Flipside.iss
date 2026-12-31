; Flipside's installer, made with Inno Setup (https://jrsoftware.org/isinfo.php). Built by build.ps1.
; Everything goes in your own user folder, so it never needs an administrator. "/VERYSILENT" does it without a window.

#ifndef Payload
  #define Payload "..\dist\Flipside.exe"
#endif
#ifndef Out
  #define Out "..\dist"
#endif
; These four are only changed to try the installer out next to a real Flipside.
#ifndef Id
  #define Id "Flipside"
#endif
#ifndef Host
  #define Host "FlipsideHost"
#endif
#ifndef RunName
  #define RunName "Flipside"
#endif
#ifndef SetupName
  #define SetupName "Flipside-Setup"
#endif
#define Full GetVersionNumbersString(Payload)
#define Short GetStringFileInfo(Payload, "ProductVersion")

[Setup]
AppId={#Id}
AppName={#Id}
AppVersion={#Short}
AppVerName={#Id} {#Short}
AppPublisher=Flipside Studios
AppPublisherURL=https://github.com/blixfncs123-blip/Flipside
AppSupportURL=https://github.com/blixfncs123-blip/Flipside
AppUpdatesURL=https://github.com/blixfncs123-blip/Flipside/releases
VersionInfoVersion={#Full}
VersionInfoProductName=Flipside
VersionInfoDescription=Flipside installer
DefaultDirName={localappdata}\Programs\{#Id}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
CloseApplications=no
RestartApplications=no
UninstallDisplayIcon={app}\Flipside.exe
OutputDir={#Out}
OutputBaseFilename={#SetupName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern dynamic
SetupIconFile=..\src\Flipside.ico
WizardSmallImageFile=..\src\Logo.png
WizardSmallImageFileDynamicDark=..\src\Logo.png
WizardImageFile=
WizardImageFileDynamicDark=

[Messages]
SetupWindowTitle=Install %1
WizardSelectTasks=Install Flipside
SelectTasksDesc=A glass dock, menu bar, control centre and search.
FinishedHeadingLabel=Flipside is ready
FinishedLabel=You'll find it in the Start menu too.
FinishedLabelNoIcons=You'll find it in the Start menu too.
ClickFinish=
SelectTasksLabel2=It goes in your own user folder, so it doesn't need an administrator. You can take it off again in Windows Settings, under Apps.

[Tasks]
Name: desktop; Description: "Add a shortcut to the desktop"; Flags: unchecked

[Files]
Source: "{#Payload}"; DestDir: "{app}"; DestName: "Flipside.exe"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#Id}"; Filename: "{app}\Flipside.exe"; WorkingDir: "{app}"; Comment: "A glass dock, menu bar, control centre and search"
Name: "{userdesktop}\{#Id}"; Filename: "{app}\Flipside.exe"; WorkingDir: "{app}"; Comment: "A glass dock, menu bar, control centre and search"; Tasks: desktop
Name: "{userdesktop}\{#Id}"; Filename: "{app}\Flipside.exe"; WorkingDir: "{app}"; Comment: "A glass dock, menu bar, control centre and search"; Check: HadDesktop

; Tidies up after the installer that came with 1.1 and 1.1.1
[InstallDelete]
Type: files; Name: "{app}\Uninstall.exe"
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Uninstall\{#Id}"; Flags: deletekey

[Run]
Filename: "{app}\Flipside.exe"; WorkingDir: "{app}"; Description: "Open Flipside"; Flags: postinstall nowait skipifsilent

; What updating from inside the app can leave behind
[UninstallDelete]
Type: files; Name: "{app}\Flipside.exe.old"
Type: files; Name: "{app}\Flipside.exe.new"
Type: dirifempty; Name: "{app}"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  StillOpen = 'Flipside is still open. Quit it from the circle at the top left, then try again.';
var
  Desktop: Boolean;

{ The program can't be opened for writing while it's running. }
function InUse(const F: String): Boolean;
var S: TFileStream;
begin
  Result := False;
  if not FileExists(F) then Exit;
  try
    S := TFileStream.Create(F, fmOpenReadWrite or fmShareExclusive);
    S.Free;
  except
    Result := True;
  end;
end;

{ Asks a Flipside that's open to quit, which also puts the normal taskbar back. It is never forced. }
procedure AskToQuit;
var Code: Integer;
begin
  if FindWindowByClassName('{#Host}') <> 0 then
    Exec(ExpandConstant('{app}\Flipside.exe'), 'quit', '', SW_SHOWNORMAL, ewWaitUntilTerminated, Code);
end;

function Closed: Boolean;
var I: Integer; Exe: String;
begin
  Exe := ExpandConstant('{app}\Flipside.exe');
  for I := 0 to 59 do
  begin
    Result := not InUse(Exe);
    if Result then Exit;
    if I mod 20 = 0 then AskToQuit;
    Sleep(250);
  end;
end;

{ Windows gets its own lock screen back before Flipside.exe goes. Copies from before 1.3 don't have one, and would open instead. }
procedure GiveBackLockScreen;
var Exe: String; High, Low: Cardinal; Code: Integer;
begin
  Exe := ExpandConstant('{app}\Flipside.exe');
  if GetVersionNumbers(Exe, High, Low) and (High >= $00010003) then
    Exec(Exe, '--lock-off', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

function HadDesktop: Boolean;
begin
  Result := Desktop and not WizardIsTaskSelected('desktop');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Desktop := RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#Id}') and FileExists(ExpandConstant('{userdesktop}\{#Id}.lnk'));
  if not Closed then Result := StillOpen;
end;

{ There's no picture down the side of the last page, so its words start where the first page's do. }
procedure InitializeWizard;
var Room: Integer;
begin
  Room := WizardForm.FinishedPage.ClientWidth - 2 * ScaleX(40);
  WizardForm.FinishedHeadingLabel.Left := ScaleX(40);
  WizardForm.FinishedHeadingLabel.Width := Room;
  WizardForm.FinishedLabel.Left := ScaleX(40);
  WizardForm.FinishedLabel.Width := Room;
  WizardForm.RunList.Left := ScaleX(40);
  WizardForm.RunList.Width := Room;
end;

procedure CurPageChanged(Page: Integer);
begin
  if Page = wpSelectTasks then WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall);
end;

procedure CurStepChanged(Step: TSetupStep);
var Was: String;
begin
  if Step <> ssPostInstall then Exit;
  { A copy running from somewhere else makes way for this one. }
  AskToQuit;
  { If it already opened at sign-in from somewhere else, open this one instead. }
  if RegQueryStringValue(HKCU, RunKey, '{#RunName}', Was) then
    RegWriteStringValue(HKCU, RunKey, '{#RunName}', '"' + ExpandConstant('{app}\Flipside.exe') + '"');
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var Was, Folder: String;
begin
  if Step = usUninstall then
  begin
    if not Closed then
    begin
      SuppressibleMsgBox(StillOpen, mbError, MB_OK, IDOK);
      Abort;
    end;
    GiveBackLockScreen;
    if RegQueryStringValue(HKCU, RunKey, '{#RunName}', Was) and (Pos(Lowercase(ExpandConstant('{app}\')), Lowercase(Was)) > 0) then
      RegDeleteValue(HKCU, RunKey, '{#RunName}');
    if SuppressibleMsgBox('Delete your Flipside settings too?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
    begin
      Folder := ExpandConstant('{localappdata}\{#Id}');
      DeleteFile(Folder + '\config.json');
      DeleteFile(Folder + '\flipside.log');
      DeleteFile(Folder + '\ai-keys.dat');
      DeleteFile(Folder + '\config.json.bad');
      DeleteFile(Folder + '\lock screen 1.png');
      DeleteFile(Folder + '\lock screen 2.png');
      DeleteFile(Folder + '\lock screen before.img');
      DelTree(Folder + '\Icons', True, True, True);
      RemoveDir(Folder);
    end;
  end;
end;
