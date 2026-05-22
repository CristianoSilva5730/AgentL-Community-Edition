#define MyAppName "AgentL"
#define MyAppVersion "3.34.0"
#define MyAppPublisher "AgentL Community"
#define MyAppExeName "desktop\AgentL.Desktop.exe"
#define MyWorkerExe "worker\AgentL.Worker.exe"
#define MyAppIcon "desktop\Assets\Icons\agentl.ico"

[Setup]
AppId={{5B8B22E9-79A0-4D8D-BE1F-FE8D72E7A101}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\AgentL
DefaultGroupName=AgentL
OutputDir=output
OutputBaseFilename=AgentL-Community-Setup
Compression=lzma
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
SetupIconFile={#MyAppIcon}
UninstallDisplayIcon={app}\{#MyAppIcon}
DisableProgramGroupPage=yes
CloseApplications=yes
RestartApplications=no

[Dirs]
Name: "{commonappdata}\AgentL"
Name: "{commonappdata}\AgentL\data"
Name: "{commonappdata}\AgentL\logs"
Name: "{commonappdata}\AgentL\pki"

[InstallDelete]
Type: filesandordirs; Name: "{app}\desktop"
Type: filesandordirs; Name: "{app}\worker"

[Files]
Source: "desktop\*"; DestDir: "{app}\desktop"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "worker\*"; DestDir: "{app}\worker"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "Iniciar-AgentL.bat"; DestDir: "{app}"; Flags: ignoreversion
Source: "Desinstalar-AgentL.bat"; DestDir: "{app}"; Flags: ignoreversion
Source: "Service-Utils.ps1"; DestDir: "{app}"; Flags: ignoreversion
Source: "desktop\Assets\Icons\agentl.ico"; DestDir: "{app}\desktop\Assets\Icons"; Flags: ignoreversion

[Icons]
Name: "{group}\AgentL"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppIcon}"
Name: "{group}\Iniciar AgentL"; Filename: "{app}\Iniciar-AgentL.bat"; IconFilename: "{app}\{#MyAppIcon}"
Name: "{group}\Desinstalar AgentL"; Filename: "{app}\Desinstalar-AgentL.bat"; IconFilename: "{app}\{#MyAppIcon}"
Name: "{group}\Remover AgentL"; Filename: "{uninstallexe}"
Name: "{commondesktop}\AgentL"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppIcon}"

[Run]
Filename: "{cmd}"; Parameters: "/C if not exist ""{commonappdata}\AgentL\config.json"" (copy /Y ""{app}\worker\appsettings.template.json"" ""{commonappdata}\AgentL\config.json"")"; Flags: runhidden waituntilterminated
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\Service-Utils.ps1"" -Action install -AppHome ""{app}"""; Flags: runhidden waituntilterminated
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\Service-Utils.ps1"" -Action start -AppHome ""{app}"""; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Description: "Abrir AgentL agora"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\Service-Utils.ps1"" -Action stop -AppHome ""{app}"""; Flags: runhidden waituntilterminated
Filename: "powershell.exe"; Parameters: "-NoProfile -ExecutionPolicy Bypass -File ""{app}\Service-Utils.ps1"" -Action remove -AppHome ""{app}"""; Flags: runhidden waituntilterminated

[UninstallDelete]
; remove pastas do aplicativo mesmo se houver arquivos gerados em runtime
Type: filesandordirs; Name: "{app}\worker"
Type: filesandordirs; Name: "{app}\desktop"
Type: filesandordirs; Name: "{app}"
