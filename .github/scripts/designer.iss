#ifndef AppVersion
  #error AppVersion must be supplied
#endif
#ifndef PublishDir
  #error PublishDir must be supplied
#endif
#ifndef ArtifactsDir
  #error ArtifactsDir must be supplied
#endif

[Setup]
AppId=AReport.Designer
AppName=A-Report Designer
AppVersion={#AppVersion}
AppPublisher=A-Report
DefaultDirName={localappdata}\Programs\AReport.Designer
DefaultGroupName=A-Report Designer
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#ArtifactsDir}
OutputBaseFilename=AReport.Designer-{#AppVersion}-win-x64-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\AReport.Designer.exe

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\A-Report Designer"; Filename: "{app}\AReport.Designer.exe"

[Run]
Filename: "{app}\AReport.Designer.exe"; Description: "Launch A-Report Designer"; Flags: nowait postinstall skipifsilent
