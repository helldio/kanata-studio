[Setup]
AppId={{50981DD1-F171-4556-925D-4BCC0489890F}
AppName=Kanata Studio
AppVersion={#AppVersion}
AppPublisher=helldio
AppPublisherURL=https://github.com/helldio/kanata-studio
AppSupportURL=https://github.com/helldio/kanata-studio/issues
DefaultDirName={localappdata}\Programs\Kanata Studio
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.19045
OutputBaseFilename=KanataStudio-{#AppVersion}-win-x64-setup
SetupIconFile=..\..\src\KanataGui\Assets\KanataStudio.ico
UninstallDisplayIcon={app}\KanataGui.exe
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName=Kanata Studio

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Kanata Studio"; Filename: "{app}\KanataGui.exe"; WorkingDir: "{app}"
