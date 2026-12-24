; Installateur CaptureLE (Inno Setup 6). Construit par setup.ps1 à partir de publish\ (déjà signé).
; Installation par utilisateur, sans droits administrateur, runtime .NET embarqué (rien à installer à côté). Les réglages (%AppData%\CaptureLE) sont gardés à la désinstallation.

#define AppExe "..\publish\CaptureLE.exe"
#define AppVersion GetVersionNumbersString(AppExe)

[Setup]
AppId={{6F1C2B7E-4A8D-4C3E-9B57-CA9F2E1D0A11}
AppName=CaptureLE
AppVersion={#AppVersion}
AppPublisher=SARL IN SET
DefaultDirName={localappdata}\Programs\CaptureLE
DefaultGroupName=CaptureLE
DisableProgramGroupPage=yes
; Même AppId que CaptureIt (ancien nom) : mise à jour, mais dans le nouveau dossier.
UsePreviousAppDir=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
SetupIconFile=..\src\CaptureLE\Assets\CaptureLE.ico
UninstallDisplayIcon={app}\CaptureLE.exe
OutputDir=Output
OutputBaseFilename=CaptureLE-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; L'appli ouverte bloquerait la copie des fichiers : Inno propose de la fermer.
AppMutex=CaptureLE.SingleInstance,CaptureIt.SingleInstance
CloseApplications=yes
ChangesAssociations=yes

[Languages]
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs

[InstallDelete]
; Restes de CaptureIt (ancien nom).
Type: filesandordirs; Name: "{localappdata}\Programs\CaptureIt"
Type: files; Name: "{autoprograms}\CaptureIt.lnk"
Type: files; Name: "{autoprograms}\CaptureIt Editor.lnk"
Type: files; Name: "{autodesktop}\CaptureIt.lnk"

[Icons]
Name: "{autoprograms}\CaptureLE"; Filename: "{app}\CaptureLE.exe"
Name: "{autoprograms}\CaptureLE Editor"; Filename: "{app}\CaptureLE.exe"; Parameters: "--editor"
Name: "{autodesktop}\CaptureLE"; Filename: "{app}\CaptureLE.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\CaptureLE.exe"; Description: "{cm:LaunchProgram,CaptureLE}"; Flags: nowait postinstall skipifsilent

[Registry]
; Valeur écrite par l'option « Lancer au démarrage de Windows » : supprimée à la désinstallation.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "CaptureLE"; Flags: uninsdeletevalue dontcreatekey
; Double-clic sur un projet .capturele : ouvre CaptureLE Editor. Par utilisateur (HKCU\Software\Classes), retiré à la désinstallation.
Root: HKCU; Subkey: "Software\Classes\.capturele"; ValueType: string; ValueData: "CaptureLE.Project"; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\CaptureLE.Project"; ValueType: string; ValueData: "Projet CaptureLE"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\CaptureLE.Project\DefaultIcon"; ValueType: string; ValueData: "{app}\CaptureLE.exe,0"
Root: HKCU; Subkey: "Software\Classes\CaptureLE.Project\shell\open\command"; ValueType: string; ValueData: """{app}\CaptureLE.exe"" ""%1"""
; Images : CaptureLE est proposé dans « Ouvrir avec » (et « Ouvrir avec » seulement : l'application par défaut de Windows ne change pas).
Root: HKCU; Subkey: "Software\Classes\CaptureLE.Image"; ValueType: string; ValueData: "Image CaptureLE"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\CaptureLE.Image\DefaultIcon"; ValueType: string; ValueData: "{app}\CaptureLE.exe,0"
Root: HKCU; Subkey: "Software\Classes\CaptureLE.Image\shell\open\command"; ValueType: string; ValueData: """{app}\CaptureLE.exe"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.png\OpenWithProgids"; ValueType: string; ValueName: "CaptureLE.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.jpg\OpenWithProgids"; ValueType: string; ValueName: "CaptureLE.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.jpeg\OpenWithProgids"; ValueType: string; ValueName: "CaptureLE.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.bmp\OpenWithProgids"; ValueType: string; ValueName: "CaptureLE.Image"; ValueData: ""; Flags: uninsdeletevalue
Root: HKCU; Subkey: "Software\Classes\SystemFileAssociations\.gif\OpenWithProgids"; ValueType: string; ValueName: "CaptureLE.Image"; ValueData: ""; Flags: uninsdeletevalue
