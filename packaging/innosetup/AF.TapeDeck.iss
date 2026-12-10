; ============================================================================
; AF.TAPEDECK – Setup-Skript für Inno Setup 7
;
; Wird beim Release-Build automatisch übersetzt (Postbuild-Ziel
; CreateSetupAfterReleaseBuild in AF.TapeDeck.csproj; ISCC.exe kommt dort
; immer aus der Umgebungsvariablen INNOSETUP_ISCC). Von dort kommen:
;   /DAppVersion=<Version>   Produktversion aus <Version> im Projekt
;   /DSourceDir=<Ordner>     Build-Ausgabe (bin\Release\net10.0-windows10.0.19041.0)
;   /DFfmpegDir=<Ordner>     Ordner mit ffmpeg.exe (third-party\ffmpeg)
;   /O<Ordner>               Zielordner des Setups (artifacts\setup)
;
; Manuell (aus diesem Ordner):
;   "%INNOSETUP_ISCC%" AF.TapeDeck.iss
;
; Das Setup installiert die framework-abhängige Build-Ausgabe (klein, schnell
; zu bauen) und ffmpeg.exe. Fehlt auf dem Ziel-PC die .NET 10 Desktop Runtime,
; lädt das Setup sie von Microsoft herunter und installiert sie vorab.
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
  #define SourceDir "..\..\src\AF.TapeDeck\bin\Release\net10.0-windows10.0.19041.0"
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
; Neueste .NET 10 Desktop Runtime (x64) – fester Microsoft-Link
#define RuntimeUrl    "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe"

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
english.RuntimeMemo=.NET 10 Desktop Runtime (will be downloaded from Microsoft and installed)
german.RuntimeMemo=.NET 10 Desktop Runtime (wird von Microsoft heruntergeladen und installiert)
english.RuntimeInstalling=Installing the .NET 10 Desktop Runtime ...
german.RuntimeInstalling=.NET 10 Desktop Runtime wird installiert ...
english.RuntimeFailed=The .NET 10 Desktop Runtime could not be installed (%1).%n%n{#AppName} needs it to start. Continue anyway?
german.RuntimeFailed=Die .NET 10 Desktop Runtime konnte nicht installiert werden (%1).%n%n{#AppName} benötigt sie zum Start. Trotzdem fortfahren?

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

[Code]
var
  { Fortschrittsseite für Download und Installation der Runtime }
  RuntimeDownloadPage: TDownloadWizardPage;
  { True, wenn die .NET 10 Desktop Runtime fehlt }
  NeedsRuntime: Boolean;

{ Prüft, ob eine .NET 10 Desktop Runtime (x64) installiert ist. Auf ARM64
  liegt die x64-Runtime im Unterordner dotnet\x64. }
function IsDesktopRuntimeInstalled: Boolean;
var
  FindRec: TFindRec;
  SharedDir: String;
begin
  Result := False;
  if IsArm64 then
    SharedDir := ExpandConstant('{commonpf64}\dotnet\x64\shared\Microsoft.WindowsDesktop.App\')
  else
    SharedDir := ExpandConstant('{commonpf64}\dotnet\shared\Microsoft.WindowsDesktop.App\');

  if FindFirst(SharedDir + '10.*', FindRec) then
  begin
    try
      repeat
        if (FindRec.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0 then
        begin
          Result := True;
          Break;
        end;
      until not FindNext(FindRec);
    finally
      FindClose(FindRec);
    end;
  end;
end;

{ Ermittelt einmalig, ob die Runtime fehlt, und legt die Downloadseite an. }
procedure InitializeWizard;
begin
  NeedsRuntime := not IsDesktopRuntimeInstalled;
  RuntimeDownloadPage := CreateDownloadPage(SetupMessage(msgWizardPreparing), SetupMessage(msgPreparingDesc), nil);
end;

{ Ergänzt die Zusammenfassung vor der Installation um den Runtime-Hinweis. }
function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := '';
  if MemoDirInfo <> '' then Result := Result + MemoDirInfo + NewLine + NewLine;
  if MemoGroupInfo <> '' then Result := Result + MemoGroupInfo + NewLine + NewLine;
  if MemoTasksInfo <> '' then Result := Result + MemoTasksInfo + NewLine + NewLine;
  if NeedsRuntime then Result := Result + Space + CustomMessage('RuntimeMemo');
end;

{ Lädt die Runtime herunter und installiert sie (eigener UAC-Dialog von Microsoft).
  Liefert True, wenn das Setup fortgesetzt werden soll. }
function InstallDesktopRuntime: Boolean;
var
  ResultCode: Integer;
begin
  Result := True;
  RuntimeDownloadPage.Clear;
  RuntimeDownloadPage.Add('{#RuntimeUrl}', 'windowsdesktop-runtime-win-x64.exe', '');
  RuntimeDownloadPage.Show;
  try
    try
      RuntimeDownloadPage.Download;
      RuntimeDownloadPage.SetText(CustomMessage('RuntimeInstalling'), '');
      RuntimeDownloadPage.ProgressBar.Style := npbstMarquee;

      { 0 = OK, 1641/3010 = OK, Neustart nötig }
      if not Exec(ExpandConstant('{tmp}\windowsdesktop-runtime-win-x64.exe'), '/install /passive /norestart',
                  '', SW_SHOW, ewWaitUntilTerminated, ResultCode) then
        ResultCode := -1;

      if (ResultCode = 0) or (ResultCode = 1641) or (ResultCode = 3010) then
        NeedsRuntime := False
      else
        Result := SuppressibleMsgBox(FmtMessage(CustomMessage('RuntimeFailed'), [IntToStr(ResultCode)]),
                                     mbConfirmation, MB_YESNO, IDYES) = IDYES;
    except
      if RuntimeDownloadPage.AbortedByUser then
        Result := False
      else
        Result := SuppressibleMsgBox(FmtMessage(CustomMessage('RuntimeFailed'), [GetExceptionMessage]),
                                     mbConfirmation, MB_YESNO, IDYES) = IDYES;
    end;
  finally
    RuntimeDownloadPage.ProgressBar.Style := npbstNormal;
    RuntimeDownloadPage.Hide;
  end;
end;

{ Vor dem Kopieren der Dateien (Seite "Bereit"): fehlende Runtime nachinstallieren. }
function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpReady) and NeedsRuntime then
    Result := InstallDesktopRuntime;
end;
