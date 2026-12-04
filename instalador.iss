; PURGEX - Instalador Inno Setup
; Compile com Inno Setup 6. Requer: Assets\app.ico, LICENSE, EULA.txt e os arquivos do pacote.

#ifndef AppVersion
  #define AppVersion "0.73.235"
#endif
#ifndef SourcePkg
  #define SourcePkg "..\PurgeX-para-mim\PurgeX-v" + AppVersion
#endif

[Setup]
AppId={{A9D7F6F2-6D2D-4D8A-BE2A-0D1B3A9F4C11}}
AppName=PURGEX
AppVersion={#AppVersion}
AppVerName=PURGEX {#AppVersion}
AppPublisher=Srpapai
AppPublisherURL=https://github.com/srpapai/purgex
AppSupportURL=https://github.com/srpapai/purgex/issues
AppUpdatesURL=https://github.com/srpapai/purgex/releases/latest
DefaultDirName={autopf}\PurgeX
DefaultGroupName=PURGEX
DisableProgramGroupPage=yes
LicenseFile=EULA.txt
InfoBeforeFile=LEIA-ME.txt
; O contrato de licenÃ§a tambÃ©m Ã© mostrado pelo app no primeiro uso.
OutputDir=..\PurgeX-para-mim
OutputBaseFilename=PURGEX-Setup-{#AppVersion}
SetupIconFile=Assets\app.ico
WizardImageFile=Assets\installer-wizard.bmp
WizardSmallImageFile=Assets\installer-small.bmp
UninstallDisplayIcon={app}\PurgeX.exe
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
RestartApplications=no
AllowCancelDuringInstall=yes
VersionInfoVersion={#AppVersion}
VersionInfoCompany=Srpapai
VersionInfoDescription=Instalador do PurgeX
VersionInfoProductName=PURGEX
VersionInfoProductVersion={#AppVersion}

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "Atalhos:"; Flags: unchecked
Name: "launchafter"; Description: "Abrir o PURGEX ao finalizar a instalaÃ§Ã£o"; GroupDescription: "FinalizaÃ§Ã£o:";

[Files]
Source: "{#SourcePkg}\PurgeX.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourcePkg}\LEIA-ME.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourcePkg}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourcePkg}\SHA256.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourcePkg}\EULA.txt"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "{#SourcePkg}\update-feed.txt"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "{#SourcePkg}\sem-update.txt"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "{#SourcePkg}\desinstalar.ps1"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "{#SourcePkg}\desinstalar.bat"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist

[Icons]
Name: "{group}\PURGEX"; Filename: "{app}\PurgeX.exe"; WorkingDir: "{app}"
Name: "{group}\Desinstalar PURGEX"; Filename: "{uninstallexe}"
Name: "{autodesktop}\PURGEX"; Filename: "{app}\PurgeX.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\PurgeX.exe"; Description: "Abrir o PurgeX agora"; Flags: nowait postinstall skipifsilent; Tasks: launchafter
Filename: "https://github.com/srpapai/purgex/releases/latest"; Description: "Abrir pÃ¡gina de versÃµes e suporte"; Flags: nowait postinstall shellexec runasoriginaluser unchecked skipifsilent

[Code]
function InitializeSetup(): Boolean;
begin
  Result := True;
end;
