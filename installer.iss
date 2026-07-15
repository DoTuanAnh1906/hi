; Inno Setup script for the WPF build of ExacodeQuickRevise.
; Publish the FRAMEWORK-DEPENDENT build first (small), then compile this:
;   dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
;   ISCC installer.iss
;
; This installer checks for the .NET 10 Desktop Runtime and, if it's missing,
; downloads and installs it silently during setup (needs internet at install time).
; Requires Inno Setup 6.1+ (for the built-in download page).

#define AppName "ExacodeQuickRevise"
#define AppVersion "1.0.0"
#define AppPublisher "anh9.do"
#define AppExe "ExacodeQuickRevise.exe"
#define PublishDir "bin\Release\net10.0-windows\win-x64\publish"

; Floating aka.ms link to the latest .NET 10 Desktop Runtime (x64) installer.
; If it ever 404s, replace it with the current link from
; https://dotnet.microsoft.com/download/dotnet/10.0 (".NET Desktop Runtime" x64).
#define DotNetUrl "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe"
#define DotNetInstaller "windowsdesktop-runtime-10-win-x64.exe"

[Setup]
AppId={{B3F1B7A2-6C4E-4E2E-9F2A-EXAQREVWPF001}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
; Name shown in Windows "Installed apps" / Add-Remove Programs. Without this, Inno
; defaults to AppVerName ("{#AppName} version {#AppVersion}") — we want just the name;
; the version is already shown separately in the list's own Version column.
UninstallDisplayName={#AppName}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#AppExe}
SetupIconFile=Assets\icons\blue-256.ico
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Show the branded Welcome page. Inno Setup 6 hides it by default (opens straight on
; "Select destination"), which is what made the wizard look plain/native — with this on,
; the blue banner Welcome page from the UI mockup appears as the first screen.
DisableWelcomePage=no
; Branded wizard art (PNG needs Inno Setup 6.3+): blue accent banner on the
; Welcome/Finished pages, small logo on the inner-page headers.
WizardImageFile=Assets\installer\wizard-large.png
WizardSmallImageFile=Assets\installer\wizard-small.png
WizardImageStretch=yes
ArchitecturesInstallIn64BitMode=x64compatible
ArchitecturesAllowed=x64compatible
OutputDir=dist
OutputBaseFilename=ExacodeQuickRevise-Setup
PrivilegesRequired=admin

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"
Name: "startup"; Description: "Launch {#AppName} when Windows starts"; GroupDescription: "Startup:"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; \
    Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\Uninstall {#AppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Optional "launch at startup" — writes the same per-user Run key that the app's
; Settings → Behavior toggle manages, so the two stay in sync. Note: this installer runs
; elevated (PrivilegesRequired=admin), so HKCU here is the hive of whoever approved the UAC
; prompt; if that isn't the end user, they can flip the toggle in Settings afterwards.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; \
    ValueType: string; ValueName: "{#AppName}"; ValueData: """{app}\{#AppExe}"""; \
    Tasks: startup; Flags: uninsdeletevalue

[Run]
; Silently install the runtime we downloaded in NextButtonClick (only when it was missing).
Filename: "{tmp}\{#DotNetInstaller}"; Parameters: "/install /quiet /norestart"; \
    StatusMsg: "Installing the .NET 10 Desktop Runtime..."; Check: DotNetMissing; \
    Flags: waituntilterminated
Filename: "{app}\{#AppExe}"; Description: "Launch {#AppName} now"; Flags: nowait postinstall skipifsilent

[Code]
var
  DownloadPage: TDownloadWizardPage;

// True if no Microsoft.WindowsDesktop.App 10.x runtime folder exists under the
// default dotnet install location (that shared framework is what WPF/WinForms need).
function IsDotNet10DesktopInstalled: Boolean;
var
  BaseDir: String;
  FindRec: TFindRec;
begin
  Result := False;
  BaseDir := ExpandConstant('{commonpf}\dotnet\shared\Microsoft.WindowsDesktop.App');
  if FindFirst(BaseDir + '\10.*', FindRec) then
  try
    repeat
      if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
      begin
        Result := True;
        Break;
      end;
    until not FindNext(FindRec);
  finally
    FindClose(FindRec);
  end;
end;

// Check used by [Run]: we only run the runtime installer when it's actually missing.
function DotNetMissing: Boolean;
begin
  Result := not IsDotNet10DesktopInstalled;
end;

function OnDownloadProgress(const Url, FileName: String; const Progress, ProgressMax: Int64): Boolean;
begin
  Result := True;
end;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing),
    SetupMessage(msgPreparingDesc), @OnDownloadProgress);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  // On the "Ready to install" page: if the runtime is missing, fetch it now.
  if (CurPageID = wpReady) and DotNetMissing then
  begin
    DownloadPage.Clear;
    DownloadPage.Add('{#DotNetUrl}', '{#DotNetInstaller}', '');
    DownloadPage.Show;
    try
      try
        DownloadPage.Download;
      except
        if not DownloadPage.AbortedByUser then
          SuppressibleMsgBox(AddPeriod(GetExceptionMessage), mbCriticalError, MB_OK, IDOK);
        Result := False;  // stay on this page so the user can retry
      end;
    finally
      DownloadPage.Hide;
    end;
  end;
end;
