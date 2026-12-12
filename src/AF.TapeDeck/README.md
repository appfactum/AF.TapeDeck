# Installationspakete für AF.TAPEDECK

Es gibt zwei Wege, AF.TAPEDECK zu verteilen:

| | Setup (Inno Setup) | MSIX-Paket |
|---|---|---|
| Erstellung | **automatisch bei jedem Release-Build** | manuell mit `Build-Msix.ps1` |
| Ergebnis | `artifacts\setup\AF.TapeDeck-Setup-<Version>.exe` | `artifacts\AF.TapeDeck_<Version>_<Arch>.msix` |
| Zertifikat nötig | nein (Signieren optional) | ja, sonst nicht installierbar |
| .NET-Laufzeit | wird bei Bedarf vom Setup nachgeladen | im Paket enthalten |

```
packaging/
├─ innosetup/
│  ├─ AF.TapeDeck.iss       Setup-Skript für Inno Setup
│  └─ Assets/               Setup-Symbol, Assistentenbilder (PNG je DPI-Stufe), Dateisymbole (.tape, .mixtape)
│     └─ Source/            SVG-Vorlagen von Setup-Symbol und Assistentenbildern
├─ Build-Msix.ps1            Baut das MSIX-Paket (publish → Layout → resources.pri → MSIX → Signatur)
├─ New-DevCertificate.ps1    Erzeugt ein selbstsigniertes Entwicklerzertifikat
├─ certificates/             (wird erzeugt) PFX zum Signieren, CER für Test-PCs
└─ msix/
   ├─ AppxManifest.xml       Paketmanifest (Vorlage mit Platzhaltern)
   └─ Assets/                Logos und Dateisymbole (PNG, je Skalierung/Größe)
      └─ Source/             SVG-Vorlagen der Logos (zum Nachbearbeiten)
```

# Setup mit Inno Setup

## Voraussetzungen

- [Inno Setup 7](https://jrsoftware.org/isinfo.php) auf dem Build-PC (das Skript prüft die Version und bricht mit älteren Versionen ab):

  ```powershell
  winget install JRSoftware.InnoSetup
  ```

- Umgebungsvariable **`INNOSETUP_ISCC`** mit dem Pfad zu `ISCC.exe` – der Build liest ISCC.exe **ausschließlich** daraus und sucht nicht selbst:

  ```powershell
  setx INNOSETUP_ISCC "C:\Program Files\Inno Setup 7\ISCC.exe"
  ```

  Der Installationsordner allein (`C:\Program Files\Inno Setup 7\`) geht auch; Anführungszeichen werden entfernt. **Danach Visual Studio neu starten** – es übernimmt Umgebungsvariablen nur beim Start.

- **`third-party\ffmpeg\ffmpeg.exe`** – wird in das Setup aufgenommen (siehe `third-party\ffmpeg\README.md`, auch zur Lizenz).

## Automatisch beim Release-Build

Das Postbuild-Ziel `CreateSetupAfterReleaseBuild` in `AF.TapeDeck.csproj` übersetzt nach jedem Build in der Konfiguration **Release** das Skript `innosetup\AF.TapeDeck.iss` – in Visual Studio wie mit `dotnet build -c Release`.

- **Quelle** ist die Build-Ausgabe `bin\Release\net10.0-windows10.0.19041.0` (ohne `.pdb` und XML-Dokumentation). Es gibt also kein zweites, verschachteltes Publish.
- **ffmpeg.exe** kommt direkt aus `third-party\ffmpeg` und wird neben `AF.TapeDeck.exe` installiert; vorhandene `LICENSE*`-Dateien landen in `licenses\ffmpeg`. Bei jedem Build (auch Debug) wird `ffmpeg.exe` außerdem in die Build-Ausgabe kopiert.
- **Version** kommt aus `<Version>` im Projekt.
- **Fehlermeldungen** in der Fehlerliste:

  | Code | Ursache |
  |---|---|
  | `AFSETUP001` | `INNOSETUP_ISCC` ist nicht gesetzt (oder Visual Studio wurde danach nicht neu gestartet) |
  | `AFSETUP002` | `INNOSETUP_ISCC` zeigt auf keine vorhandene `ISCC.exe` |
  | `AFSETUP003` | `third-party\ffmpeg\ffmpeg.exe` fehlt |
  | `Error on line …` | Fehler im Skript, z. B. „benötigt Inno Setup 7“ bei einer älteren `ISCC.exe` |

- **Abschalten** für einen einzelnen Build: `dotnet build -c Release -p:SkipSetup=true`.
- Builds mit RuntimeIdentifier (z. B. `dotnet publish -r win-x64`, auch das MSIX-Skript) lösen das Setup nicht aus.

Manuell übersetzen (nach einem Release-Build):

```powershell
& $env:INNOSETUP_ISCC packaging\innosetup\AF.TapeDeck.iss
```

## Grafiken des Setups

| Datei | Verwendung |
|---|---|
| `Assets\SetupIcon.ico` | Symbol der Setup-Datei: die Kassette mit blauem Download-Pfeil (16–256 px) |
| `Assets\WizardImage-*.png` | großes Bild links im Assistenten: Frontplatte mit LED-Display, Kassette und Tasten, je DPI-Stufe 100–250 % (202×386 bis 534×1022) |
| `Assets\WizardSmallImage-*.png` | kleines Bild oben rechts: Kassette auf der Frontplatte, 58–159 px |

Die Vorlagen liegen als SVG in `Assets\Source`. Nach einer Änderung die PNGs in genau diesen Größen neu exportieren (z. B. mit Inkscape oder `rsvg-convert -w <Breite> -h <Höhe>`).

## Was das Setup macht

- **Installation ohne Administratorrechte** für den aktuellen Benutzer (`%LocalAppData%\Programs\AF.TapeDeck`); auf Wunsch im Dialog für alle Benutzer (`Programme`, dann mit UAC).
- **Sprachen:** Englisch und Deutsch (Auswahl nach Systemsprache).
- **.NET 10 Desktop Runtime:** Fehlt sie, zeigt die Zusammenfassung einen Hinweis; das Setup lädt die aktuelle x64-Runtime von Microsoft (`aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe`) herunter und installiert sie mit Fortschrittsanzeige (eigener UAC-Dialog). Scheitert das, kann der Benutzer abbrechen oder trotzdem fortfahren.
- **ffmpeg.exe** neben `AF.TapeDeck.exe` (mit Lizenztexten in `licenses\ffmpeg`, falls abgelegt).
- **Startmenü**, optional **Desktopsymbol**, Start nach der Installation.
- **Dateizuordnungen** (Aufgaben, standardmäßig an):
  - `.tape` und `.mixtape` öffnen per Doppelklick im Player, mit eigenen Symbolen.
  - `.mp3`, `.flac`, `.aac`, `.m4a`, `.ogg` – nur unter **Öffnen mit**; das Standardprogramm bleibt unverändert.
- **Läuft AF.TAPEDECK** beim Update, bietet das Setup an, es zu schließen.
- **Deinstallation** über *Einstellungen → Apps*; Regal, Einstellungen und Tapes (`%AppData%\AF.TapeDeck`, Musikordner) bleiben erhalten.
- Die **AppId** in `AF.TapeDeck.iss` nie ändern – sonst gilt ein neues Setup nicht mehr als Update.

**Signieren (optional):** In Inno Setup unter *Tools → Configure Sign Tools* ein Signaturwerkzeug `signtool` anlegen und im Skript unter `[Setup]` `SignTool=signtool` ergänzen. Ein unsigniertes Setup funktioniert, SmartScreen zeigt aber beim ersten Start eine Warnung.

# MSIX-Paket (optional, manuell)

Das MSIX-Paket landet in `artifacts\AF.TapeDeck_<Version>_<Architektur>.msix`.

## Voraussetzungen (MSIX)

- Windows 10 2004 (19041) oder neuer, empfohlen Windows 11
- .NET 10 SDK
- Windows SDK (enthält `makeappx.exe`, `makepri.exe`, `signtool.exe`), z. B. über den Visual Studio Installer oder:

  ```powershell
  winget install Microsoft.WindowsSDK.10.0.26100
  ```

Das Skript sucht die Werkzeuge automatisch in der neuesten installierten SDK-Version.

## Schnellstart (Test und interne Verteilung)

```powershell
cd packaging

# 1. Einmalig: Entwicklerzertifikat erzeugen und auf diesem PC als vertrauenswürdig eintragen
#    (PowerShell als Administrator)
.\New-DevCertificate.ps1 -Trust

# 2. Paket bauen und signieren
.\Build-Msix.ps1 -Version 1.3.0.0

# 3. Installieren (oder Doppelklick auf die .msix-Datei)
Add-AppxPackage ..\artifacts\AF.TapeDeck_1.3.0.0_x64.msix
```

Für ARM-Geräte: `.\Build-Msix.ps1 -Version 1.3.0.0 -Architecture arm64`.

**Weitere Test-PCs:** Dort einmalig `packaging\certificates\AF.TapeDeck.Dev.cer` als Administrator importieren, dann die `.msix` per Doppelklick installieren:

```powershell
Import-Certificate -FilePath AF.TapeDeck.Dev.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

> Die **PFX-Datei enthält den privaten Schlüssel** – nicht weitergeben und nicht einchecken (`.gitignore` schließt sie aus). Weitergegeben wird nur die `.cer`.

## Ohne Rückfragen (Skripte, CI)

`-NonInteractive` fragt nichts ab: Das Zertifikatskennwort kommt aus der Umgebungsvariablen `AFTAPEDECK_CERT_PASSWORD`; fehlen Zertifikat oder Kennwort, entsteht ein **unsigniertes** Paket. Ohne erreichbaren Zeitstempeldienst wird ohne Zeitstempel signiert.

### Fehlersuche

Mit `-NonInteractive` steht die Ursache als `error MSIX0001: …` in der Ausgabe (Hinweise als `warning MSIX0002: …`). Häufige Ursachen:

| Meldung | Abhilfe |
|---|---|
| `makeappx.exe wurde nicht gefunden` | Windows SDK installieren (VS Installer → *Einzelne Komponenten* → *Windows 11 SDK*) |
| `dotnet publish ist fehlgeschlagen` | Darüberstehende Compilerfehler prüfen |
| `SignTool ist fehlgeschlagen` | Kennwort in `AFTAPEDECK_CERT_PASSWORD` prüfen |
| `Zertifikat-Antragsteller … passt nicht` | `-Publisher` bzw. Zertifikat angleichen |

## Parameter von Build-Msix.ps1

| Parameter | Standard | Bedeutung |
|---|---|---|
| `-Version` | `1.3.0.0` | Paketversion (vierteilig). Für Updates immer erhöhen; für den Store muss die letzte Stelle `0` sein. |
| `-Architecture` | `x64` | `x64` oder `arm64` |
| `-Publisher` | `CN=AppFactum` | Herausgeber – muss **exakt** dem Antragsteller des Zertifikats entsprechen (das Skript prüft das). |
| `-PublisherName` | `AppFactum` | Angezeigter Herausgeber |
| `-PackageName` | `AppFactum.AFTapeDeck` | Paketname (Identity Name) |
| `-CertificatePath` | `certificates\AF.TapeDeck.Dev.pfx` | Signaturzertifikat (PFX) |
| `-CertificatePassword` | (Abfrage) | Kennwort der PFX als SecureString |
| `-TimestampUrl` | DigiCert | Zeitstempeldienst; leer = ohne Zeitstempel (offline) |
| `-NoSign` | – | Nicht signieren (Store-Einreichung) |
| `-NonInteractive` | – | Keine Rückfragen; Kennwort aus `AFTAPEDECK_CERT_PASSWORD`, sonst unsigniert |

Beispiel mit eigenem Zertifikat einer Zertifizierungsstelle:

```powershell
$password = Read-Host -AsSecureString
.\Build-Msix.ps1 -Version 1.3.0.0 -Publisher 'CN=AppFactum GmbH, O=AppFactum GmbH, C=DE' `
                 -CertificatePath C:\Keys\AppFactum-CodeSigning.pfx -CertificatePassword $password
```

## Was das Paket enthält

- **Self-contained:** Die .NET-10-Laufzeit ist im Paket enthalten; auf dem Ziel-PC muss nichts vorinstalliert sein. ReadyToRun beschleunigt den Start.
- **Startmenü und Kacheln** mit den Kassettenlogos; Taskleistensymbole in 16–256 px, auch ohne Kachelhintergrund (*unplated*).
- **Dateizuordnungen:**
  - `.tape` (rote Kassette) und `.mixtape` (gelbe Kassette mit Listensymbol) – Doppelklick legt die Kassette im Player ein.
  - `.mp3`, `.flac`, `.aac`, `.m4a`, `.ogg` – nur unter **Öffnen mit**; das Standardprogramm wird nicht geändert.
- **Daten außerhalb des Pakets (Windows 11):** Normalerweise leitet Windows Schreibzugriffe auf `%AppData%` in einen privaten Paketordner um. Für `%AppData%\AF.TapeDeck` (Regal, Einstellungen, „Fortsetzen“) und `%AppData%\Music` (Standardordner der Tapes) ist das abgeschaltet (*flexible virtualization*). So bleiben Tapes im Explorer sichtbar, und die Einstellungen gelten für die MSIX- wie für eine direkt gestartete Version gleichermaßen. Beim Deinstallieren bleiben diese Daten erhalten.
  Unter **Windows 10** greift die Ausnahme nicht: Dort landen neu geschriebene Dateien in diesen Ordnern im privaten Paketordner und werden beim Deinstallieren entfernt.

## Microsoft Store

1. In Partner Center die App reservieren und unter *Produktidentität* `Package/Identity/Name`, `Publisher` und den Anzeigenamen des Herausgebers ablesen.
2. Bauen ohne Signatur – der Store signiert selbst:

   ```powershell
   .\Build-Msix.ps1 -Version 1.3.0.0 -NoSign -PackageName '<Identity Name>' -Publisher '<Publisher>' -PublisherName '<Anzeigename>'
   ```

3. Für mehrere Architekturen beide Pakete einreichen (oder mit `makeappx bundle` zu einem `.msixbundle` zusammenfassen).

Hinweis: `runFullTrust` und `unvirtualizedResources` sind *eingeschränkte Funktionen*. Bei der Einreichung fragt Partner Center nach einer Begründung (Desktop-App bzw. „Tapes und Einstellungen müssen für den Benutzer im Dateisystem sichtbar bleiben“).

## Logos ändern

Die PNG-Dateien in `msix/Assets` sind aus den SVG-Vorlagen in `msix/Assets/Source` gerendert (Kassette in Originalproportionen; blau = App, rot = Tape, gelb mit Liste = Mixtape). Nach einer Änderung alle Varianten neu erzeugen – die Dateinamen müssen erhalten bleiben:

| Datei | Größen |
|---|---|
| `Square44x44Logo` | `scale-100/200` (44/88 px), `targetsize-16/24/32/48/256` und `…_altform-unplated` |
| `Square71x71Logo`, `Square150x150Logo`, `Square310x310Logo`, `Wide310x150Logo`, `StoreLogo` | `scale-100/200` |
| `TapeFile`, `MixtapeFile` | `scale-100/200`, `targetsize-16/24/32/48/256` |

Das Programmsymbol der EXE (`src/AF.TapeDeck/AF.TapeDeck.ico`) stammt aus derselben Vorlage.

## Hinweise

- Einzelinstanz: Werden im Explorer mehrere Dateien gleichzeitig geöffnet, startet Windows je Datei kurz einen eigenen Prozess; diese übergeben ihre Datei an den bereits laufenden Player (Named Pipe) und beenden sich sofort.
- Updates: Ein neues Paket mit höherer Version einfach installieren; Einstellungen und Regal bleiben erhalten.
