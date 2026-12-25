; --== SNIPPING-TOOL INSTALLER (INNO SETUP) ==--
; Build: ISCC /DAppVersion=1.0.0 installer.iss  (expects the built app in pkg)

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

[Setup]
AppId={{5E1B7D90-3C4A-4F26-8A7B-D2C96E0F1B35}
AppName=Snipping-Tool
AppVersion={#AppVersion}
AppVerName=Snipping-Tool {#AppVersion}
AppPublisher=MerrickBro
AppPublisherURL=https://github.com/MerrickBro/Snipping-Tool
AppUpdatesURL=https://github.com/MerrickBro/Snipping-Tool/releases
DefaultDirName={autopf}\Snipping-Tool
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=.
OutputBaseFilename=Snipping-Tool Installer
SetupIconFile=assets\icon.ico
UninstallDisplayIcon={app}\Snipping-Tool.exe
UninstallDisplayName=Snipping-Tool
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=no

[Tasks]
Name: "autostart"; Description: "Start with Windows"
Name: "windowsone"; Description: "Uninstall the Windows Snipping Tool (its screen recorder goes too)"; Flags: unchecked; Check: HasWindowsOne
Name: "desktopicon"; Description: "Add a desktop shortcut"; Flags: unchecked

[Files]
Source: "pkg\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Snipping-Tool"; Filename: "{app}\Snipping-Tool.exe"
Name: "{autodesktop}\Snipping-Tool"; Filename: "{app}\Snipping-Tool.exe"; Tasks: desktopicon

[InstallDelete]
Type: files; Name: "{app}\Snipping-Tool.exe.config"
Type: filesandordirs; Name: "{app}\update"

[UninstallDelete]
Type: filesandordirs; Name: "{app}\update"

[Run]
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -Command ""Get-AppxPackage Microsoft.ScreenSketch | Remove-AppxPackage"""; StatusMsg: "Uninstalling the Windows Snipping Tool..."; Flags: runhidden runasoriginaluser; Tasks: windowsone; Check: not Updated
Filename: "{dotnet4064}\ngen.exe"; Parameters: "install ""{app}\Snipping-Tool-Window.exe"" /nologo /silent"; StatusMsg: "Getting it ready to open fast..."; Flags: runhidden
Filename: "{app}\Snipping-Tool-Window.exe"; Parameters: "--task update"; Flags: runhidden
Filename: "{app}\Snipping-Tool-Window.exe"; Parameters: "{code:Startup}"; Flags: runasoriginaluser; Check: not Updated
Filename: "{app}\Snipping-Tool.exe"; Parameters: "--quiet"; Flags: nowait runasoriginaluser; Check: not Updated
Filename: "{win}\explorer.exe"; Parameters: """{app}\Snipping-Tool.exe"""; Flags: nowait; Check: Updated

[Code]
const
  Packages = 'Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages';

// -= Started by the app's own update button =-
function Updated(): Boolean;
begin
  Result := ExpandConstant('{param:updated|0}') = '1';
end;

// -= The first install sets whether it starts with Windows =-
function Startup(Param: String): String;
begin
  if WizardIsTaskSelected('autostart') then
    Result := '--startup-on'
  else
    Result := '--startup-off';
end;

function HasWindowsOne(): Boolean;
var
  Names: TArrayOfString;
  I: Integer;
begin
  Result := False;
  if RegGetSubkeyNames(HKCU, Packages, Names) then
    for I := 0 to GetArrayLength(Names) - 1 do
      if Pos('Microsoft.ScreenSketch_', Names[I]) = 1 then
        Result := True;
end;

// -= Close the app so files can be replaced =-
procedure StopOurs();
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM Snipping-Tool.exe /IM Snipping-Tool-Window.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopOurs();
  Result := '';
end;

// -= Remember that the Windows one was removed =-
procedure RegisterPreviousData(PreviousDataKey: Integer);
begin
  if (not Updated() and WizardIsTaskSelected('windowsone')) or (GetPreviousData('windowsone', '') = '1') then
    SetPreviousData(PreviousDataKey, 'windowsone', '1');
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Code: Integer;
begin
  if Step <> usUninstall then
    exit;
  StopOurs();
  Exec(ExpandConstant('{app}\Snipping-Tool-Window.exe'), '--remove', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Exec(ExpandConstant('{dotnet4064}\ngen.exe'), ExpandConstant('uninstall "{app}\Snipping-Tool-Window.exe" /nologo /silent'), '', SW_HIDE, ewWaitUntilTerminated, Code);
  if (GetPreviousData('windowsone', '') = '1') and not HasWindowsOne() then
    if SuppressibleMsgBox('Get the Windows Snipping Tool back from the Microsoft Store?', mbConfirmation, MB_YESNO, IDNO) = IDYES then
      ShellExec('open', 'ms-windows-store://pdp/?productid=9MZ95KL8MR0L', '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;
