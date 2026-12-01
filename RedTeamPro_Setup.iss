; RedTeamPro v2.0 — Inno Setup Installer

[Setup]
AppId={{F3A7B2C1-D4E5-4F67-89AB-CD1234EF5678}
AppName=RedTeamPro
AppVersion=5.5.0
AppVerName=RedTeamPro v5.5.0
DefaultDirName={autopf}\RedTeamPro
DefaultGroupName=RedTeamPro
OutputDir=installer_output
OutputBaseFilename=RedTeamPro_Setup_v5.5.0
SetupIconFile=RedTeamPro\Assets\app.ico
UninstallDisplayIcon={app}\RedTeamPro.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
CloseApplications=yes

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon";  Description: "Crear acceso directo en el escritorio"; GroupDescription: "Opciones adicionales:"
Name: "autostart";    Description: "Iniciar con Windows (inicio automatico)"; GroupDescription: "Opciones adicionales:"; Flags: unchecked

[Files]
Source: "publish\RedTeamPro.exe";   DestDir: "{app}"; Flags: ignoreversion
Source: "RedTeamPro\Assets\*";      DestDir: "{app}\Assets"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autodesktop}\RedTeamPro";          Filename: "{app}\RedTeamPro.exe"; Tasks: desktopicon
Name: "{autostartmenu}\RedTeamPro\RedTeamPro"; Filename: "{app}\RedTeamPro.exe"
Name: "{autostartmenu}\RedTeamPro\Desinstalar RedTeamPro"; Filename: "{uninstallexe}"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "RedTeamPro"; ValueData: """{app}\RedTeamPro.exe"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\RedTeamPro.exe"; Description: "Iniciar RedTeamPro ahora"; Flags: nowait postinstall skipifsilent unchecked
