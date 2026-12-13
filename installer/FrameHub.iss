#define MyAppName "FrameHub"
#ifndef MyAppVersion
  #error "MyAppVersion must be provided by installer\\Build-Installer.ps1."
#endif
#define MyAppPublisher "9Erza"
#define MyAppURL "https://github.com/9Erza/FrameHub"
#define MyAppExeName "FrameHub.App.exe"
#define PresentMonVersion "2.5.1"
#define PresentMonMsiFileName "PresentMon-v" + PresentMonVersion + ".msi"
#define PresentMonMsiPath "..\artifacts\prerequisites\PresentMon\PresentMon-v2.5.1.msi"

#ifnexist PresentMonMsiPath
  #error "Pinned PresentMon prerequisite is missing. Run installer\\Build-Installer.ps1."
#endif

[Setup]
; NIE ZMIENIAĆ - AppId używany od FrameHub 0.4.0
AppId={{A073F5F3-E7D0-45C7-A233-8A98B033385B}

AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}

AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}

DefaultDirName={autopf}\FrameHub
DefaultGroupName=FrameHub

PrivilegesRequired=admin
UsePreviousAppDir=yes

ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

OutputDir=..\artifacts\installer
OutputBaseFilename=FrameHub-Setup-{#MyAppVersion}

SetupIconFile=..\FrameHub.App\Assets\FrameHub.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName=FrameHub

Compression=lzma2
SolidCompression=yes

WizardStyle=modern

CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "desktopicon"; Description: "Utwórz skrót na pulpicie"; GroupDescription: "Dodatkowe skróty:"; Flags: unchecked
Name: "presentmon"; Description: "Intel PresentMon 2.5.1 — monitoring FPS i benchmarki (zalecane)"; GroupDescription: "Opcjonalne komponenty:"; Flags: checkablealone

[Files]
Source: "..\artifacts\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\docs\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\licenses\PresentMon-LICENSE.txt"; DestDir: "{app}\licenses"; Flags: ignoreversion
Source: "..\licenses\Barlow-OFL.txt"; DestDir: "{app}\licenses"; Flags: ignoreversion
Source: "{#PresentMonMsiPath}"; DestDir: "{tmp}"; Flags: dontcopy

[Icons]
Name: "{autoprograms}\FrameHub"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{autodesktop}\FrameHub"; Filename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Uruchom FrameHub"; WorkingDir: "{app}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[Registry]
; FrameHub writes this value itself when "start with Windows" is on; remove it with the application.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "FrameHub"; ValueType: none; Flags: dontcreatekey uninsdeletevalue

[UninstallRun]
; The elevated logon task must not outlive the executable it starts.
Filename: "{sys}\schtasks.exe"; Parameters: "/delete /tn ""FrameHub"" /f"; Flags: runhidden; RunOnceId: "DeleteFrameHubStartupTask"

[Code]
const
  PresentMonServiceRegistryPath = 'SYSTEM\CurrentControlSet\Services\PresentMonSharedService';
  PresentMonApiDllName = 'PresentMonAPI2.dll';
  RequiredPresentMonVersionMS = $00020005;
  RequiredPresentMonVersionLS = $00010000;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo,
  MemoTypeInfo, MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := MemoDirInfo + NewLine + NewLine + MemoGroupInfo + NewLine +
    MemoTasksInfo + NewLine + NewLine +
    'FrameHub includes Intel PresentMon 2.5.1 as a benchmark prerequisite. ';
  if WizardIsTaskSelected('presentmon') then
    Result := Result +
      'Setup installs or repairs it automatically when required.'
  else
    Result := Result +
      'PresentMon installation was deselected: Setup will not install, repair or start it. ' +
      'FrameHub runs normally, but FPS monitoring and PresentMon-based benchmarks report the missing dependency.';
end;

function ServiceExecutableFromImagePath(const ImagePath: String): String;
var
  Value: String;
  QuotePosition: Integer;
  SpacePosition: Integer;
begin
  Value := Trim(ImagePath);
  if (Length(Value) > 0) and (Value[1] = '"') then begin
    Delete(Value, 1, 1);
    QuotePosition := Pos('"', Value);
    if QuotePosition > 0 then begin
      Result := Copy(Value, 1, QuotePosition - 1);
      exit;
    end;
  end;

  SpacePosition := Pos(' ', Value);
  if SpacePosition > 0 then
    Result := Copy(Value, 1, SpacePosition - 1)
  else
    Result := Value;
end;

function TryGetPresentMonApiPath(var ApiPath: String): Boolean;
var
  ImagePath: String;
  ServiceExecutable: String;
begin
  Result := False;
  if RegQueryStringValue(HKLM64, PresentMonServiceRegistryPath, 'ImagePath', ImagePath) then begin
    ServiceExecutable := ServiceExecutableFromImagePath(ImagePath);
    ApiPath := AddBackslash(ExtractFileDir(ServiceExecutable)) + PresentMonApiDllName;
    if FileExists(ApiPath) then begin
      Result := True;
      exit;
    end;
  end;

  ApiPath := ExpandConstant('{autopf}\Intel\PresentMonSharedService\' + PresentMonApiDllName);
  Result := FileExists(ApiPath);
end;

function TryGetPresentMonVersion(var ApiPath: String; var Version: String; var VersionMS: Cardinal; var VersionLS: Cardinal): Boolean;
begin
  Result := TryGetPresentMonApiPath(ApiPath) and GetVersionNumbers(ApiPath, VersionMS, VersionLS) and GetVersionNumbersString(ApiPath, Version);
end;

function IsCompatiblePresentMonInstalled(): Boolean;
var
  ApiPath: String;
  Version: String;
  VersionMS: Cardinal;
  VersionLS: Cardinal;
begin
  Result := TryGetPresentMonVersion(ApiPath, Version, VersionMS, VersionLS) and (VersionMS = RequiredPresentMonVersionMS) and (VersionLS = RequiredPresentMonVersionLS);
  if Result then
    Log(Format('Reusing PresentMon Shared Service/API %s at %s.', [Version, ApiPath]));
end;

function HasNewerPresentMonInstalled(): Boolean;
var
  ApiPath: String;
  Version: String;
  VersionMS: Cardinal;
  VersionLS: Cardinal;
begin
  Result := TryGetPresentMonVersion(ApiPath, Version, VersionMS, VersionLS) and ((VersionMS > RequiredPresentMonVersionMS) or ((VersionMS = RequiredPresentMonVersionMS) and (VersionLS > RequiredPresentMonVersionLS)));
  if Result then
    Log(Format('A non-pinned PresentMon Shared Service/API version is already installed: %s at %s.', [Version, ApiPath]));
end;

function HasUnverifiedPresentMonInstalled(): Boolean;
var
  ApiPath: String;
  Version: String;
  VersionMS: Cardinal;
  VersionLS: Cardinal;
begin
  Result := TryGetPresentMonApiPath(ApiPath) and not TryGetPresentMonVersion(ApiPath, Version, VersionMS, VersionLS);
  if Result then
    Log(Format('An unverifiable PresentMon Shared Service/API file is already installed at %s.', [ApiPath]));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  MsiPath: String;
  ResultCode: Integer;
begin
  Result := '';
  { Optional PresentMon component: deselected means no install, no repair and
    no msiexec involvement at all. An already installed PresentMon is left
    untouched and may still be used by FrameHub. }
  if not WizardIsTaskSelected('presentmon') then begin
    Log('PresentMon task deselected: skipping PresentMon verification and MSI installation.');
    exit;
  end;

  if IsCompatiblePresentMonInstalled() then
    exit;

  if HasNewerPresentMonInstalled() or HasUnverifiedPresentMonInstalled() then begin
    Result := 'A newer or unverified Intel PresentMon Shared Service/API is already installed. FrameHub Setup will not downgrade or replace this shared component automatically.';
    exit;
  end;

  ExtractTemporaryFile('{#PresentMonMsiFileName}');
  MsiPath := ExpandConstant('{tmp}\{#PresentMonMsiFileName}');
  if not Exec(ExpandConstant('{sys}\msiexec.exe'), '/i "' + MsiPath + '" /qn /norestart', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then begin
    Result := 'FrameHub Setup could not start the embedded Intel PresentMon prerequisite installer.';
    exit;
  end;

  if (ResultCode <> 0) and (ResultCode <> 3010) then begin
    Result := Format('The embedded Intel PresentMon prerequisite installation failed with Windows Installer exit code %d.', [ResultCode]);
    exit;
  end;

  if ResultCode = 3010 then
    Log('PresentMon MSI returned 3010. FrameHub will not restart Windows automatically.');

  if not IsCompatiblePresentMonInstalled() then
    Result := 'Intel PresentMon was installed, but the required PresentMon Shared Service/API v2.5.1 could not be verified.';
end;
