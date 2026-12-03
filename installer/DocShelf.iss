#define AppName "DocShelf"
#define AppExe "DocShelf.Desktop.exe"
#define MarkdownProgId "DocShelf.Markdown"
#define CapabilitiesKey "Software\DocShelf\Capabilities"

[Setup]
AppId={{1C57CE4D-673F-4C02-A0F2-B5FCE79B025E}
AppName={#AppName}
AppVersion={#ReleaseVersion}
VersionInfoVersion={#ReleaseVersion}
AppPublisher=DocShelf
AppPublisherURL=https://github.com/IIBluEll/DocShelf
DefaultDirName={localappdata}\Programs\DocShelf
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#AppExe}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
ChangesAssociations=yes
OutputDir={#OutputPath}
OutputBaseFilename=DocShelf-{#ReleaseVersion}-win-x64-setup
Compression=lzma2
SolidCompression=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ko"; MessagesFile: "compiler:Languages\Korean.isl"

[CustomMessages]
en.LaunchDocShelf=Launch DocShelf
en.WebView2Required=Microsoft Edge WebView2 Runtime could not be installed. Connect to the internet or install the Evergreen WebView2 Runtime from Microsoft, then try again.
ko.LaunchDocShelf=DocShelf 실행
ko.WebView2Required=Microsoft Edge WebView2 런타임을 설치하지 못했습니다. 인터넷에 연결하거나 Microsoft의 Evergreen WebView2 런타임을 설치한 뒤 다시 시도해 주세요.

[Files]
Source: "{#PublishPath}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#BootstrapperPath}"; Flags: dontcopy

[Icons]
Name: "{autoprograms}\DocShelf"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"

[Registry]
Root: HKA; Subkey: "Software\Classes\{#MarkdownProgId}"; ValueType: string; ValueData: "DocShelf Markdown Document"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\{#MarkdownProgId}\DefaultIcon"; ValueType: string; ValueData: """{app}\{#AppExe}"",0"
Root: HKA; Subkey: "Software\Classes\{#MarkdownProgId}\shell\open\command"; ValueType: string; ValueData: """{app}\{#AppExe}"" ""%1"""
Root: HKA; Subkey: "Software\Classes\.md\OpenWithProgids"; ValueType: string; ValueName: "{#MarkdownProgId}"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\.markdown\OpenWithProgids"; ValueType: string; ValueName: "{#MarkdownProgId}"; ValueData: ""; Flags: uninsdeletevalue
Root: HKA; Subkey: "{#CapabilitiesKey}"; ValueType: string; ValueName: "ApplicationName"; ValueData: "DocShelf"; Flags: uninsdeletekey
Root: HKA; Subkey: "{#CapabilitiesKey}"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Local Markdown reader"
Root: HKA; Subkey: "{#CapabilitiesKey}\FileAssociations"; ValueType: string; ValueName: ".md"; ValueData: "{#MarkdownProgId}"
Root: HKA; Subkey: "{#CapabilitiesKey}\FileAssociations"; ValueType: string; ValueName: ".markdown"; ValueData: "{#MarkdownProgId}"
Root: HKA; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "DocShelf"; ValueData: "{#CapabilitiesKey}"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchDocShelf}"; Flags: postinstall nowait skipifsilent

[Code]
const
  BootstrapperName = 'MicrosoftEdgeWebview2Setup.exe';
  WebView2ClientKey = 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';

function HasWebView2At(RootKey: Integer): Boolean;
var
  Version: String;
  PackedVersion: Int64;
begin
  Result := RegQueryStringValue(RootKey, WebView2ClientKey, 'pv', Version) and
    StrToVersion(Version, PackedVersion) and (PackedVersion > 0);
end;

function HasWebView2: Boolean;
begin
  Result := HasWebView2At(HKLM32) or HasWebView2At(HKCU);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ExitCode: Integer;
begin
  Result := '';
  if HasWebView2 then
    Exit;

  try
    ExtractTemporaryFile(BootstrapperName);
    if Exec(ExpandConstant('{tmp}\') + BootstrapperName, '/silent /install', '',
      SW_HIDE, ewWaitUntilTerminated, ExitCode) then
      Log(Format('WebView2 bootstrapper exit code: %d', [ExitCode]))
    else
      Log(Format('Could not start the WebView2 bootstrapper: %d', [ExitCode]));
  except
    Log(GetExceptionMessage);
  end;

  if not HasWebView2 then
    Result := CustomMessage('WebView2Required');
end;
