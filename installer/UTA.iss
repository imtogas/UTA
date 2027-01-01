#ifndef UtaRuntime
  #error "Define UtaRuntime with the clean release runtime directory"
#endif
#ifndef OutDir
  #error "Define OutDir with the release output directory"
#endif
#ifndef UtaVersion
  #define UtaVersion "2.1.9"
#endif

[Setup]
AppId={code:InstallIdentity}
AppName=UTA
AppVersion={#UtaVersion}
AppPublisher=UTA contributors
VersionInfoVersion={#UtaVersion}.0
VersionInfoDescription=UTA Setup
VersionInfoProductName=UTA
DefaultDirName={localappdata}\Programs\UTA 1.7
DefaultGroupName=UTA
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.22000
DisableDirPage=no
DisableProgramGroupPage=yes
UsePreviousLanguage=no
CloseApplications=no
RestartApplications=no
UninstallDisplayIcon={app}\UTA.exe
SetupIconFile=..\src\UTA\Assets\Branding\UTA.ico
LicenseFile=..\LICENSE
OutputDir={#OutDir}
OutputBaseFilename=UTA-{#UtaVersion}-Setup
Compression=lzma2/fast
SolidCompression=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"

[Files]
Source: "{#UtaRuntime}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\UTA"; Filename: "{app}\UTA.exe"; WorkingDir: "{app}"; Check: NormalSetup
Name: "{userdesktop}\UTA {#UtaVersion}"; Filename: "{app}\UTA.exe"; WorkingDir: "{app}"; Tasks: desktopicon; Check: FreeDesktopName

[Run]
Filename: "{app}\UTA.exe"; WorkingDir: "{app}"; Flags: nowait; Check: RestartAfterUpdate

[Code]
function NormalSetup: Boolean;
begin
  Result := ExpandConstant('{param:UTASmoke|0}') <> '1';
end;

function RestartAfterUpdate: Boolean;
begin
  Result := NormalSetup and (ExpandConstant('{param:UTAUpdate|0}') = '1');
end;

function InstallIdentity(Param: String): String;
begin
  Result := 'UTA.Release';
  if not NormalSetup then Result := 'UTA.Release.Smoke';
end;

function FreeDesktopName: Boolean;
begin
  Result := NormalSetup and not FileExists(ExpandConstant('{userdesktop}\UTA 1.7.0.lnk')) and
    not FileExists(ExpandConstant('{userdesktop}\UTA {#UtaVersion}.lnk'));
end;

function PresentRuntime: Boolean;
var
  Installed, Minor: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM64, 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64', 'Installed', Installed) and (Installed = 1) and
            RegQueryDWordValue(HKLM64, 'SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64', 'Minor', Minor) and (Minor >= 50);
end;

function HasOtherContents(const Folder: String): Boolean;
var
  Entry: TFindRec;
begin
  Result := False;
  if FindFirst(AddBackslash(Folder) + '*', Entry) then begin
    try
      repeat
        if (Entry.Name <> '.') and (Entry.Name <> '..') then begin
          Result := True;
          Break;
        end;
      until not FindNext(Entry);
    finally
      FindClose(Entry);
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Target: String;
  ResultCode, Attempts: Integer;
begin
  Result := '';
  if NormalSetup then begin
    Attempts := 0;
    while CheckForMutexes('Local\UTA.Release.InUse') and (Attempts < 20) do begin
      Sleep(250);
      Attempts := Attempts + 1;
    end;
    if CheckForMutexes('Local\UTA.Release.InUse') then begin
      Result := 'Save any replay and close UTA and its Capture tray icon before updating. No recordings have been stopped.';
      Exit;
    end;
  end;
  Target := ExpandConstant('{app}');
  if HasOtherContents(Target) and not FileExists(AddBackslash(Target) + 'UTA.release') then begin
    Result := 'Choose an empty folder. Existing UTA, UTA Dev, Kairos and personal folders are protected.';
    Exit;
  end;
  if FileExists(AddBackslash(Target) + 'UTA.portable') then begin
    Result := 'Choose another folder for Setup. The selected directory contains a portable copy.';
    Exit;
  end;
  if NormalSetup and not PresentRuntime then begin
    Result := 'Install Microsoft Visual C++ x64 (14.50 or newer) from https://aka.ms/vc14/vc_redist.x64.exe then retry Setup.';
    if not WizardSilent then
      if MsgBox('UTA needs Microsoft Visual C++ x64. Open the official Microsoft download in your browser?', mbConfirmation, MB_YESNO) = IDYES then
        ShellExec('open', 'https://aka.ms/vc14/vc_redist.x64.exe', '', '', SW_SHOWNORMAL, ewNoWait, ResultCode);
  end;
end;
