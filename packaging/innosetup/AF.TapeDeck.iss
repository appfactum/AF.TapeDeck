; ============================================================================
; AF.TAPEDECK – Setup-Skript für Inno Setup 7
;
; Wird beim Release-Build automatisch übersetzt (Postbuild-Ziel
; CreateSetupAfterReleaseBuild in AF.TapeDeck.csproj; ISCC.exe kommt dort
; immer aus der Umgebungsvariablen INNOSETUP_ISCC). Von dort kommen:
;   /DAppVersion=<Version>   Produktversion aus <Version> im Projekt
;   /DSourceDir=<Ordner>     Build-Ausgabe (bin\Release\net10.0-windows10.0.19041.0\win-x64)
;   /DFfmpegDir=<Ordner>     Ordner mit ffmpeg.exe (third-party\ffmpeg)
;   /O<Ordner>               Zielordner des Setups (artifacts\setup)
;
; Manuell (aus diesem Ordner):
;   "%INNOSETUP_ISCC%" AF.TapeDeck.iss
;
; Das Setup installiert die self-contained Build-Ausgabe (mit .NET-10-Laufzeit,
; auf dem Ziel-PC muss nichts vorinstalliert sein) und ffmpeg.exe.
;
; Grafiken (Assets\, Vorlagen in Assets\Source\*.svg):
;   SetupIcon.ico             Symbol der Setup-Datei (Kassette mit Download-Pfeil)
;   WizardImage-*.png         großes Bild links im Assistenten, je DPI-Stufe 100–250 %
;   WizardSmallImage-*.png    kleines Bild oben rechts, je DPI-Stufe 100–250 %
; ============================================================================

#if Ver < EncodeVer(7, 0, 0)
  #error Dieses Skript benötigt Inno Setup 7 oder neuer (INNOSETUP_ISCC zeigt auf eine ältere ISCC.exe).
#endif

#ifndef SourceDir
  #define SourceDir "..\..\src\AF.TapeDeck\bin\Release\net10.0-windows10.0.19041.0\win-x64"
#endif

#ifndef AppVersion
  ; Ohne Vorgabe: Version aus der EXE lesen
  #define AppVersion GetVersionNumbersString(AddBackslash(SourceDir) + "AF.TapeDeck.exe")
#endif

#ifndef FfmpegDir
  #define FfmpegDir "..\..\third-party\ffmpeg"
#endif

; ffmpeg.exe gehört zwingend ins Setup: fehlt sie, bricht die Übersetzung ab
#ifnexist AddBackslash(FfmpegDir) + "ffmpeg.exe"
  #error ffmpeg.exe fehlt – bitte nach third-party\ffmpeg\ffmpeg.exe legen (siehe README.md dort).
#endif

#define AppName       "AF.TAPEDECK"
#define AppPublisher  "AppFactum"
#define AppUrl        "https://www.appfactum.de"
#define AppExeName    "AF.TapeDeck.exe"

[Setup]
; AppId nie ändern – sie verbindet Updates und Deinstallation mit der Installation
AppId={{B888E059-170D-4090-A0D3-6E5EC2FCE6B2}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppUrl}
AppSupportURL={#AppUrl}
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoCompany={#AppPublisher}
DefaultDirName={autopf}\AF.TapeDeck
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Ohne Administratorrechte für den aktuellen Benutzer, auf Wunsch für alle Benutzer
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog commandline
; x64-Programm (läuft auf ARM64 per Emulation)
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..\..\artifacts\setup
OutputBaseFilename=AF.TapeDeck-Setup-{#AppVersion}
SetupIconFile=Assets\SetupIcon.ico
UninstallDisplayIcon={app}\{#AppExeName}
UninstallDisplayName={#AppName}
WizardStyle=modern
; Bilder im Deck-Stil; Setup wählt je Bildschirmskalierung das passende
WizardImageFile=Assets\WizardImage-202x386.png,Assets\WizardImage-269x515.png,Assets\WizardImage-336x643.png,Assets\WizardImage-403x772.png,Assets\WizardImage-430x824.png,Assets\WizardImage-498x953.png,Assets\WizardImage-534x1022.png
WizardSmallImageFile=Assets\WizardSmallImage-58.png,Assets\WizardSmallImage-77.png,Assets\WizardSmallImage-97.png,Assets\WizardSmallImage-116.png,Assets\WizardSmallImage-124.png,Assets\WizardSmallImage-143.png,Assets\WizardSmallImage-159.png
Compression=lzma2/ultra64
SolidCompression=yes
; Laufende Instanz vor dem Kopieren schließen (Restart Manager)
CloseApplications=yes
RestartApplications=no
; Explorer nach Änderung der Dateizuordnungen benachrichtigen
ChangesAssociations=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german";  MessagesFile: "compiler:Languages\German.isl"

[CustomMessages]
english.FileAssociations=File associations:
german.FileAssociations=Dateizuordnungen:
english.AssociateTapeFiles=Open .tape and .mixtape files with {#AppName}
german.AssociateTapeFiles=.tape- und .mixtape-Dateien mit {#AppName} öffnen
english.AudioOpenWith=Show {#AppName} in "Open with" for audio files and M3U playlists
german.AudioOpenWith={#AppName} unter "Öffnen mit" für Audiodateien und M3U-Playlisten anbieten
english.TapeFileType={#AppName} tape
german.TapeFileType={#AppName}-Tape
english.MixtapeFileType={#AppName} mixtape
german.MixtapeFileType={#AppName}-Mixtape
english.AudioFileType=Audio file
german.AudioFileType=Audiodatei
english.PlaylistFileType=M3U playlist
german.PlaylistFileType=M3U-Playlist

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "associate";   Description: "{cm:AssociateTapeFiles}"; GroupDescription: "{cm:FileAssociations}"
Name: "openwith";    Description: "{cm:AudioOpenWith}"; GroupDescription: "{cm:FileAssociations}"

[Files]
; Build-Ausgabe ohne Debug-Symbole und XML-Dokumentation; ffmpeg.exe kommt
; unten direkt aus third-party\ffmpeg (die Kopie in der Build-Ausgabe wird übersprungen)
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "*.pdb,AF.TapeDeck.xml,\ffmpeg.exe"; Flags: ignoreversion recursesubdirs createallsubdirs
; ffmpeg (neben AF.TapeDeck.exe) und – falls vorhanden – seine Lizenztexte
Source: "{#FfmpegDir}\ffmpeg.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#FfmpegDir}\LICENSE*"; DestDir: "{app}\licenses\ffmpeg"; Flags: ignoreversion skipifsourcedoesntexist
; Symbole der Dateitypen
Source: "Assets\TapeFile.ico";    DestDir: "{app}"; Flags: ignoreversion
Source: "Assets\MixtapeFile.ico"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{autodesktop}\{#AppName}";  Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Registry]
; HKA = HKLM bei Installation für alle Benutzer, sonst HKCU
; --- .tape: Kassette mit allen Titeln ---
Root: HKA; Subkey: "Software\Classes\.tape"; ValueType: string; ValueName: ""; ValueData: "AFTapeDeck.tape"; Flags: uninsdeletevalue uninsdeletekeyifempty; Tasks: associate
Root: HKA; Subkey: "Software\Classes\.tape\OpenWithProgids"; ValueType: string; ValueName: "AFTapeDeck.tape"; ValueData: ""; Flags: uninsdeletevalue uninsdeletekeyifempty; Tasks: associate
Root: HKA; Subkey: "Software\Classes\AFTapeDeck.tape"; ValueType: string; ValueName: ""; ValueData: "{cm:TapeFileType}"; Flags: uninsdeletekey; Tasks: associate
Root: HKA; Subkey: "Software\Classes\AFTapeDeck.tape\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\TapeFile.ico,0"; Tasks: associate
Root: HKA; Subkey: "Software\Classes\AFTapeDeck.tape\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExeName}"" ""%1"""; Tasks: associate
; --- .mixtape: Titelliste ---
Root: HKA; Subkey: "Software\Classes\.mixtape"; ValueType: string; ValueName: ""; ValueData: "AFTapeDeck.mixtape"; Flags: uninsdeletevalue uninsdeletekeyifempty; Tasks: associate
Root: HKA; Subkey: "Software\Classes\.mixtape\OpenWithProgids"; ValueType: string; ValueName: "AFTapeDeck.mixtape"; ValueData: ""; Flags: uninsdeletevalue uninsdeletekeyifempty; Tasks: associate
Root: HKA; Subkey: "Software\Classes\AFTapeDeck.mixtape"; ValueType: string; ValueName: ""; ValueData: "{cm:MixtapeFileType}"; Flags: uninsdeletekey; Tasks: associate
Root: HKA; Subkey: "Software\Classes\AFTapeDeck.mixtape\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\MixtapeFile.ico,0"; Tasks: associate
Root: HKA; Subkey: "Software\Classes\AFTapeDeck.mixtape\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExeName}"" ""%1"""; Tasks: associate
; --- Audiodateien: nur "Öffnen mit", das Standardprogramm bleibt unverändert ---
Root: HKA; Subkey: "Software\Classes\AFTapeDeck.audio"; ValueType: string; ValueName: ""; ValueData: "{cm:AudioFileType}"; Flags: uninsdeletekey; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\AFTapeDeck.audio\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#AppExeName},0"; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\AFTapeDeck.audio\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExeName}"" ""%1"""; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\.mp3\OpenWithProgids";  ValueType: string; ValueName: "AFTapeDeck.audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\.flac\OpenWithProgids"; ValueType: string; ValueName: "AFTapeDeck.audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\.aac\OpenWithProgids";  ValueType: string; ValueName: "AFTapeDeck.audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\.m4a\OpenWithProgids";  ValueType: string; ValueName: "AFTapeDeck.audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\.ogg\OpenWithProgids";  ValueType: string; ValueName: "AFTapeDeck.audio"; ValueData: ""; Flags: uninsdeletevalue; Tasks: openwith
; --- M3U-Playlisten: ebenfalls nur "Öffnen mit" ---
Root: HKA; Subkey: "Software\Classes\AFTapeDeck.playlist"; ValueType: string; ValueName: ""; ValueData: "{cm:PlaylistFileType}"; Flags: uninsdeletekey; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\AFTapeDeck.playlist\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\MixtapeFile.ico,0"; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\AFTapeDeck.playlist\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExeName}"" ""%1"""; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\.m3u\OpenWithProgids";  ValueType: string; ValueName: "AFTapeDeck.playlist"; ValueData: ""; Flags: uninsdeletevalue; Tasks: openwith
Root: HKA; Subkey: "Software\Classes\.m3u8\OpenWithProgids"; ValueType: string; ValueName: "AFTapeDeck.playlist"; ValueData: ""; Flags: uninsdeletevalue; Tasks: openwith

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

; Hinweis: Regal, Einstellungen und Tapes (%AppData%\AF.TapeDeck, Musikordner)
; gehören dem Benutzer und bleiben beim Deinstallieren bewusst erhalten.
