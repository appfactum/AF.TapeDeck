# AF.TAPEDECK

## Bedienungsanleitung

*Eine englische Fassung dieser Anleitung finden Sie in [Manual.en.md](Manual.en.md).*

---

## Einleitung

**AF.TAPEDECK** ist ein Musikplayer für die Musikdateien auf Ihrem Computer. Statt eines nüchternen Listenfensters bringt er das Gefühl eines Kassettendecks der späten 80er-Jahre zurück: eine schwarze Frontplatte, ein leuchtendes LED-Display und eine Kassette, deren Spulen sich drehen, während die Musik läuft.

Die Anwendung beruht auf drei Ideen:

* **Ihre Playlist ist eine Kassette.** Sie „bespielen" sie, indem Sie Dateien oder ganze Ordner hineinziehen, und ordnen die Titel auf der handbeschriebenen Einlegekarte nach Belieben an.
* **Fertige Playlists werden zu Mixtapes.** Sie stehen in einem Regal und lassen sich mit einem Klick wieder abspielen – so, wie man früher eine Kassette aus dem Regal gegriffen hat.
* **Mixtapes lassen sich weitergeben.** Ein aufgenommenes *Tape* enthält die Playlist und die komplette Musik in einer einzigen Datei. So kann ein Freund Ihr Mixtape in seinem eigenen AF.TAPEDECK abspielen.

AF.TAPEDECK ist ein einzelnes, rahmenloses Gerät, das wenig Platz auf dem Desktop braucht und sich auf das Wesentliche beim Hören konzentriert: Wiedergabe, ein Display mit Spektrum-Analyzer oder VU-Meter, Lautstärke, Equalizer-Profile und das Mixtape-Regal.

> **Hinweis zur Sprache:** Die Beschriftungen am Gerät sind englisch – wie bei vielen HiFi-Geräten dieser Zeit. Diese Anleitung nennt sie daher so, wie sie auf dem Bildschirm stehen, z. B. **EJECT** oder **Load mixtape …**.

---

## 1. Auf einen Blick

**Unterstützte Audioformate:** MP3, FLAC, AAC (`.aac`, `.m4a`) und Ogg Vorbis (`.ogg`).

**Voraussetzungen:** Windows 10 (ab Version 2004) oder Windows 11 – weitere Software ist nicht nötig, die .NET-Laufzeit ist enthalten. Für den Radio-Tuner ist eine Internetverbindung nötig. Den Mitschnitt einer einzelnen Anwendung mit dem Recorder gibt es ab Windows 11.

Die Frontplatte von links nach rechts:

| Bereich | Inhalt |
|---|---|
| Oben links | Netztaste (⏻) – beendet den Player |
| Oben rechts | **STRIP MODE** – schmale Leiste statt des Racks (Abschnitt 4.8) |
| Links | Kassettenfach, Tasten **⏏** (EJECT), **MIXTAPES**, **TUNER** und **RECORDER** |
| Mitte | LED-Display, darunter die Laufwerkstasten |
| Rechts | Drehregler **VOLUME** und **EQUALIZER** mit ihren Anzeigen; darunter vier Funktionstasten mit Symbolen in zwei Reihen: ▮▯ AUTO LEVEL (ungleiche Pegelbalken werden gleich hoch) und 🔀 RANDOM, 🔂 REPEAT und 🔁 AUTO REVERSE |

---

## 2. Erste Schritte

**Installation:** Starten Sie `AF.TapeDeck-Setup-<Version>.exe` und folgen Sie dem Assistenten. Administratorrechte sind nicht nötig – AF.TAPEDECK wird für Sie installiert; auf Wunsch wählen Sie im ersten Dialog die Installation für alle Benutzer. Danach erscheint AF.TAPEDECK im Startmenü, und `.tape`- und `.mixtape`-Dateien öffnen sich per Doppelklick. Deinstallieren Sie es über *Einstellungen → Apps*; Ihre Tapes, Mixtapes und Einstellungen bleiben erhalten. Alternativ gibt es ein MSIX-Paket (`AF.TapeDeck_<Version>_x64.msix`, Doppelklick → **Installieren**); meldet Windows, dass ihm nicht vertraut wird, muss zuerst das Herausgeberzertifikat installiert werden.

1. Starten Sie AF.TAPEDECK über das Startmenü (oder `AF.TapeDeck.exe`).
2. Ziehen Sie Musikdateien oder einen ganzen Ordner auf den Player. Ordner werden einschließlich aller Unterordner durchsucht.
3. Der erste Titel startet automatisch.

Sie können Dateien, Ordner, ein Mixtape oder ein Tape auch beim Programmstart übergeben, zum Beispiel:

```
AF.TapeDeck.exe "D:\Musik\Mein Album"
```

Nach der Installation öffnet ein Doppelklick auf eine `.mixtape`- oder `.tape`-Datei sie direkt; Audiodateien und M3U-Playlisten öffnen Sie über **Öffnen mit → AF.TAPEDECK**. Die Zuordnungen können Sie im Setup unter *Zusätzliche Aufgaben* abwählen.

AF.TAPEDECK läuft nur einmal. Starten Sie es erneut – oder öffnen Sie Dateien im Explorer, während es läuft –, kommt der laufende Player nach vorn und übernimmt die Dateien: Ein Mixtape oder Tape wird eingelegt, Audiodateien kommen auf die Kassette, und die erste startet. Mehrere gemeinsam im Explorer geöffnete Dateien landen alle auf derselben Kassette.

---

## 3. Begriffe

| Begriff | Bedeutung |
|---|---|
| **Kassette** | Die aktuelle Playlist. Sie ist im Kassettenfach zu sehen und wird im Kassettenfenster bearbeitet. |
| **Mixtape** (`.mixtape`) | Eine gespeicherte Playlist. Sie verweist nur auf Ihre Musikdateien und ist daher sehr klein. |
| **Tape** (`.tape`) | Ein aufgenommenes Mixtape: die Playlist **und alle Musikdateien** in einer Datei – ideal zum Weitergeben. |
| **M3U-Playlist** (`.m3u`, `.m3u8`) | Das verbreitete Playlist-Format anderer Player (VLC, Winamp, foobar2000, Windows Media Player …). AF.TAPEDECK lädt und speichert es wie ein Mixtape. |
| **Regal** | Zeigt alle Mixtapes und Tapes, die Sie gespeichert, geladen oder aufgenommen haben. Ein Klick legt die Kassette ein und startet die Wiedergabe. |

---

## 4. Bedienung des Players

### 4.1 Verschieben, Minimieren, Beenden und Fortsetzen

* **Verschieben:** Der Player hat keinen Fensterrahmen. Halten Sie die linke Maustaste auf einer freien Stelle der Frontplatte gedrückt und ziehen Sie.
* **Minimieren:** Klicken Sie auf das Symbol des Players in der Windows-Taskleiste.
* **Beenden:** Drücken Sie die Netztaste ⏻ (oben links) oder Alt+F4. Die LED in der Netztaste zeigt an, dass das Gerät eingeschaltet ist.
* **Fortsetzen:** Beim Ausschalten merkt sich der Player die Kassette (einschließlich der Titelreihenfolge), den aktuellen Titel und die Bandposition sowie Lautstärke, AUTO LEVEL, Equalizer und die Tasten RANDOM, REPEAT und AUTO REVERSE. Beim nächsten Start liegt die Kassette genau an dieser Stelle wieder im Deck – drücken Sie ▶, und es geht weiter. Fehlende Dateien werden übersprungen. Starten Sie den Player mit Dateien (z. B. per Doppelklick auf ein `.mixtape`), werden stattdessen diese geladen; Lautstärke und Klangeinstellungen werden trotzdem übernommen.
* **Hilfe zu jedem Bedienelement:** Lassen Sie den Mauszeiger auf einer Taste, einem Drehregler oder einer Schaltfläche ruhen. Ein Tooltip zeigt den Namen, die Funktion und – wo sinnvoll – einen **TIP**. Tooltips erscheinen auch auf Tasten, die gerade deaktiviert sind.

### 4.2 Das Display

| Element | Bedeutung |
|---|---|
| `TRACK 03/12` | Aktueller Titel / Anzahl der Titel. `NO TAPE` bedeutet: Die Kassette ist leer. |
| Großes Zählwerk | Abgelaufene Spielzeit des aktuellen Titels. |
| `TOTAL 05:31` | Länge des aktuellen Titels. |
| Textzeile | `INTERPRET – TITEL` aus den Tags der Datei, sonst der Dateiname. Bei leerer Kassette erscheint `INSERT CASSETTE`. |
| Pegelanzeige | Spektrum-Analyzer oder VU-Meter (siehe Abschnitt 10). |
| Musikkalender (rechts) | 5 × 5 Titelnummern wie bei CD-Playern: **leuchtend** = Titel auf der Kassette, **gedimmt** = freie Position, **blinkend** = aktueller Titel. Ein Klick auf eine Nummer spielt den Titel. |
| `OVER` · `26-50` | Unter dem Musikkalender: leuchtet, wenn die Kassette mehr als 25 Titel hat; der Kalender zeigt dann den Block mit dem aktuellen Titel (Bereich rechts). Mit dem Mausrad über dem Kalender blättern Sie weiter. |
| `▶ PLAY` · `❚❚ PAUSE` · `■ STOP` | Aktueller Zustand – die aktive Lampe leuchtet. |
| `AUTO LEVEL` | Leuchtet, wenn der automatische Lautstärkeausgleich eingeschaltet ist. |
| `● REC 45 %` | Leuchtet während der Aufnahme eines Tapes (Kapitel 7), mit Fortschritt. |
| `SPEC` · `VU` | Wahl der Pegelanzeige. |
| Drei Farbpunkte | Wahl der LED-Farbe: Rot, Grün oder Blau. |

### 4.3 Kassettenfach, EJECT und MIXTAPES

Das Fach zeigt die eingelegte Kassette. Ihr Etikett trägt den Namen des Mixtapes oder – ohne Mixtape – den Albumnamen. Während Musik läuft, drehen sich die Spulen, und das Band wandert sichtbar von der linken auf die rechte Spule; am Ende eines Titels ist die linke Spule fast leer.

* **⏏** (EJECT) oder ein Klick auf das Fach öffnet das **Kassettenfenster** (Abschnitt 5).
* **MIXTAPES** blendet das **Mixtape-Regal** unterhalb des Players ein oder aus (Abschnitt 6). Die LED in der Taste leuchtet, solange das Regal sichtbar ist.
* **TUNER** schaltet den **Radio-Tuner** ein oder aus; er steht dann als weiteres Gerät im Rack unter dem Player (Kapitel 9). Die LED in der Taste leuchtet, solange der Tuner eingeschaltet ist.
* **RECORDER** schaltet den **Kassettenrecorder** ein oder aus; er steht dann wie ein zweites Gerät in einem HiFi-Rack unter dem Player (Kapitel 8). Die LED in der Taste leuchtet, solange der Recorder eingeschaltet ist.

### 4.4 Laufwerkstasten

| Taste | Funktion |
|---|---|
| ⏮ | Vorheriger Titel (vom ersten Titel aus: Sprung zum letzten). Der Tooltip zeigt, welcher Titel gespielt wird. |
| ⏪ | 10 Sekunden zurückspulen |
| ▶ | Wiedergabe |
| ⏸ | Pause |
| ⏹ | Stopp, zurück an den Anfang des Titels |
| ⏩ | 10 Sekunden vorspulen |
| ⏭ | Nächster Titel (vom letzten Titel aus: Sprung zum ersten). Der Tooltip zeigt, welcher Titel gespielt wird. |

Am Ende eines Titels startet automatisch der nächste. Nach dem letzten Titel endet die Wiedergabe – es sei denn, AUTO REVERSE ist eingeschaltet.

### 4.4.1 RANDOM, REPEAT und AUTO REVERSE

Die drei Tasten im Tastenblock rechts (neben und unter AUTO LEVEL) tragen die gängigen Symbole und schalten Wiedergabefunktionen ein und aus; die LED in der Taste leuchtet, solange die Funktion aktiv ist. Sie lassen sich kombinieren. Ruht der Mauszeiger auf einer Taste, zeigt der Tooltip ihren Namen.

| Taste | Funktion |
|---|---|
| 🔀 **RANDOM** | Der nächste Titel wird zufällig gewählt. Jeder Titel der Kassette kommt einmal dran, bevor sich einer wiederholt. Der Tooltip von ⏭ zeigt schon, welcher Titel als Nächstes kommt; ⏮ springt zum zuvor gehörten Titel zurück. |
| 🔂 **REPEAT** | Der aktuelle Titel wird immer wieder abgespielt. ⏮ und ⏭ wechseln trotzdem den Titel – danach wird der neue Titel wiederholt. |
| 🔁 **AUTO REVERSE** | Nach dem letzten Titel geht es wieder mit dem ersten los, statt anzuhalten. Zusammen mit RANDOM beginnt eine neue Zufallsrunde. |

Die Einstellungen der drei Tasten merkt sich der Player beim Ausschalten (siehe 4.1).

### 4.5 Drehregler VOLUME

Halten Sie die linke Maustaste auf dem Regler gedrückt und ziehen Sie **nach oben** (lauter) oder **nach unten** (leiser). Alternativ drehen Sie das Mausrad, während der Mauszeiger über dem Regler steht. Die Anzeige unter dem Regler zeigt die Lautstärke, z. B. `VOL 80`.

### 4.6 Drehregler EQUALIZER

Der EQUALIZER-Regler ist ein Stufenschalter mit festen Positionen. Er wird wie der VOLUME-Regler bedient; das Mausrad springt jeweils genau eine Position weiter.

| Position | Klang |
|---|---|
| `OFF` (ganz links) | Equalizer ausgeschaltet |
| Neutral | Keine Klangveränderung |
| Rock | Kräftige Bässe und Höhen, zurückgenommene Mitten |
| Pop | Bassfundament, mehr Präsenz für Gesang |
| Funk | Druckvoller Bass, knackige Höhen |
| Classical | Weitgehend neutral, warm und mit sanftem Glanz |
| Speech | Weniger Dröhnen, klarere Sprache |
| Schlager | Warm und gefällig |
| Jazz | Warm mit seidigen Höhen |
| Dance | Tiefer Bass und brillante Höhen |
| Bass-Boost | Nur mehr Bass, sonst unverändert |

Die gewählte Position wird unter dem Regler angezeigt.

### 4.7 AUTO LEVEL

AUTO LEVEL gleicht die Lautstärke unterschiedlicher Titel in Echtzeit an: Leise Titel werden angehoben, laute abgesenkt. Die Taste mit dem Pegelbalken-Symbol (ungleiche Balken → gleich hohe Balken) sitzt direkt unter der Lautstärkeanzeige (oben links im Tastenblock) und schaltet die Funktion ein und aus; der LED-Balken in der Taste leuchtet, solange sie aktiv ist. Zu Beginn eines Titels kann es ein bis zwei Sekunden dauern, bis sich der Pegel eingependelt hat.

### 4.8 Strip-Modus

Brauchen Sie den Platz auf dem Bildschirm, macht **STRIP MODE** (oben rechts neben dem Schriftzug, oder Strg+M) aus dem Rack eine schmale Leiste, die immer im Vordergrund bleibt – gedacht für den Bildschirmrand oder den Platz über der Taskleiste. Das Rack verschwindet; Wiedergabe, Radio und eine laufende Aufnahme gehen ohne Unterbrechung weiter.

Die Leiste zeigt eine Mini-Kassette mit drehenden Spulen, im LED-Fenster den Titel und darunter Titelnummer, Zeit und Lautstärke sowie die Tasten **⏮**, **▶/⏸** und **⏭**. **⤢**, Strg+M oder Alt+F4 bringen das große Deck zurück.

Verschieben Sie die Leiste, indem Sie eine freie Stelle ziehen. Ein Klick auf die Mini-Kassette öffnet das Kassettenfenster, und Dateien lassen sich wie beim Deck auf die Leiste ziehen. Läuft das Radio, zeigt sie **TUNER** und den Sender; **▶/⏸** schaltet dann zurück zur Kassette. Die Position merkt sich AF.TAPEDECK; beim ersten Mal erscheint die Leiste unten rechts über der Taskleiste.

---

## 5. Das Kassettenfenster (Playlist)

Öffnen Sie das Kassettenfenster mit **⏏** (EJECT) oder einem Klick auf das Kassettenfach. Es sieht aus wie eine aufgeklappte Kassettenhülle:

* **Oben:** die Titelleiste mit **✕**, das das Fenster schließt.
* **Links:** die Einlegekarte mit der handgeschriebenen Titelliste und den Bedienelementen.
* **Rechts:** die Kassette mit ihren laufenden Spulen.

Ziehen Sie an einer freien Stelle, um das Fenster zu verschieben.

| Aktion | So geht's |
|---|---|
| Dateien hinzufügen | **+ Files** oder Dateien auf das Fenster ziehen |
| Ordner hinzufügen | **+ Folder** oder einen Ordner auf das Fenster ziehen (einschließlich Unterordnern) |
| Titel abspielen | Doppelklick auf den Titel. Der laufende Titel ist mit einem roten ▶ markiert und farbig hinterlegt. |
| Reihenfolge ändern | Titel nach oben oder unten ziehen. Eine rote Linie zeigt, wo er eingefügt wird; am oberen und unteren Rand scrollt die Liste automatisch. |
| Titel entfernen | Titel auf den Papierkorb (**REMOVE**) rechts unten auf der Einlegekarte ziehen. Der Titel verschwindet nur von der Kassette – die Musikdatei bleibt erhalten. Läuft der Titel gerade, geht es mit dem nächsten weiter. |
| Kassette leeren | **Clear** |
| Mixtape, Tape oder M3U-Playlist laden | **Load mixtape …**, ein Klick im Regal oder die Datei auf das Fenster ziehen |
| Als Mixtape, Tape oder M3U-Playlist speichern | **Save mixtape …** (Abschnitt 6.1) |
| Von einer anderen Anwendung aufnehmen | **● Recorder …** schaltet den Recorder unter dem Player ein (Kapitel 8) |
| Cover neu suchen | **Find covers …** (siehe unten) |

Interpret und Titel erscheinen auf der Einlegekarte, sobald der Player die Tags gelesen hat; bis dahin steht dort der Dateiname.

**Find covers …** sucht für alle Musikdateien der Kassette das Cover neu – mit derselben Suche wie der Recorder (MusicBrainz und Cover Art Archive, Abschnitt 8.4) – und schreibt es als Frontcover in die Dateien. Interpret, Titel und Album stammen aus den Tags (ohne Tags aus einem Dateinamen wie `Interpret - Titel.mp3`); das Album aus den Tags hat Vorrang, ein Song von einem Sampler erhält also das Cover des Samplers. Songs desselben Albums werden nur einmal gesucht. Mit **ONLY MISSING COVERS** bleiben Songs mit vorhandenem Cover unberührt; sonst wird ein vorhandenes Frontcover ersetzt (andere eingebettete Bilder bleiben erhalten, und ohne Fund behält ein Song sein Cover). Das LED-Display zeigt den Fortschritt, **CANCEL** bricht nach dem laufenden Song ab, und eine Meldung fasst das Ergebnis zusammen. Titel aus einem Tape oder von einer Audio-CD sowie der gerade gespielte Song werden übersprungen; schreibgeschützte Dateien werden gemeldet.

---

## 6. Mixtapes und das Regal

### 6.1 Mixtape speichern (`.mixtape`, `.tape` oder `.m3u8`)

**Save mixtape …** im Kassettenfenster speichert die aktuelle Kassette. Das Format wählen Sie im Dialog unter **Dateityp**:

| Dateityp | Ergebnis |
|---|---|
| **Mixtape list (\*.mixtape)** | Speichert nur die Playlist (Verweise auf die Musikdateien). |
| **Tape with tracks (\*.tape)** | Nimmt ein Tape mit allen Musikdateien auf (Kapitel 7). Der Fortschritt erscheint im Display des Players. |
| **M3U playlist (\*.m3u8;\*.m3u)** | Speichert die Playlist für andere Player und Geräte. Ohne Endung wird `.m3u8` (UTF-8) verwendet – empfohlen, weil Namen mit Umlauten und anderen Sonderzeichen immer richtig gespeichert werden. Für ältere Geräte geben Sie am Namensende `.m3u` ein (klassisches Format). |

Der Dateiname wird zum Namen des Mixtapes und erscheint auf dem Kassettenetikett. Der Dialog öffnet `%AppData%\Music`. Enthält die Kassette Titel aus einem Tape, ist **Tape with tracks** vorausgewählt, da sich solche Titel nicht als Liste speichern lassen.

Ein Mixtape speichert die Pfade der Musikdateien **relativ** zu seinem eigenen Speicherort. Liegt das Mixtape in Ihrem Musikordner, können Sie beides gemeinsam verschieben oder kopieren – zum Beispiel auf einen USB-Stick.

Beim Laden werden Titel, deren Dateien nicht mehr existieren, übersprungen; eine Meldung nennt deren Anzahl.

**M3U-Playlisten** laden Sie mit **Load mixtape …**, aus dem Regal, durch Ziehen auf das Fenster oder über **Öffnen mit → AF.TAPEDECK**; sie erscheinen danach wie Mixtapes im Regal. Relative und absolute Pfade sowie `file://`-Adressen werden verstanden; Internet-Streams (`http://…`) werden übersprungen. Beim Speichern schreibt AF.TAPEDECK auch Titelnamen und Spieldauer mit, damit andere Player sie sofort anzeigen. Wie Mixtapes speichern M3U-Playlisten die Pfade relativ zur Playlist.

### 6.2 Das Regal benutzen

Mit **MIXTAPES** blenden Sie das Regal unterhalb des Players ein. Die Kassetten stehen aufrecht in ihren Hüllen; auf den Rücken stehen die Namen der Mixtapes.

Jedes Mixtape hat eine eigene Farbe, die sich aus seinem Namen ergibt. Die Kassette im Deck, der Farbstreifen auf der Einlegekarte des Kassettenfensters und der Aufnahmedialog zeigen dieselbe Farbe wie der Rücken im Regal. Eine neue, noch nicht gespeicherte Kassette ist blau.

Der Farbstreifen der Kassette zeigt außerdem wie bei einem echten Band die Länge: die Gesamtlaufzeit aller Titel, auf 5 Minuten aufgerundet – zum Beispiel **C-45** bei 41 Minuten. Eine leere Kassette zeigt **C-90**.

| Aktion | Ergebnis |
|---|---|
| Klick auf einen Rücken | Legt die Kassette ein und startet die Wiedergabe. |
| Mausrad über dem Regal | Blättert seitwärts, wenn das Regal voll ist. |
| `.tape`-, `.mixtape`- oder `.m3u`/`.m3u8`-Dateien auf das Regal ziehen | Nimmt sie ins Regal auf; die erste startet sofort. |
| Klick auf die leere Hülle **+ ADD TAPE** (immer die letzte im Regal) | Öffnet eine Dateiauswahl für `.tape`-, `.mixtape`- und `.m3u`/`.m3u8`-Dateien; die gewählten Dateien kommen ins Regal, die erste startet sofort. |
| Kassette auf den Papierkorb (**REMOVE**) ziehen | Entfernt die Kassette **nur aus dem Regal** – die Datei bleibt erhalten. Beim Ziehen wandert der Kassettenrücken mit dem Mauszeiger, und der Deckel des Papierkorbs öffnet sich. |

Jedes Mal, wenn das Regal angezeigt wird, prüft der Player, ob die Dateien noch existieren, und entfernt fehlende Einträge automatisch.

### 6.3 Audio-CDs

Hat Ihr Computer ein CD-, DVD- oder Blu-ray-Laufwerk, spielt AF.TAPEDECK auch Audio-CDs:

1. Legen Sie eine Audio-CD ein. Nach wenigen Sekunden öffnet sich das Regal, und die CD steht ganz links als Kassette – mit der Kennung **CD** auf dem Rücken und dem Laufwerk im Namen, z. B. *Audio CD (D:)*.
2. Klicken Sie auf den Rücken: Die CD wird als Kassette eingelegt, und der erste Titel startet. Die Titel tragen ihre Namen (siehe unten) oder heißen *Track 01*, *Track 02* …; die Kassette zeigt die Spielzeit der ganzen CD.
3. Nehmen Sie die CD heraus, verschwindet sie aus dem Regal. Lief sie gerade, wird die Kassette ausgeworfen.

**Interpret, Album und Titelnamen:** Sobald eine CD eingelegt wird, sucht AF.TAPEDECK ihre Namen – eine Quelle nach der anderen, bis eine die CD kennt:

| Reihenfolge | Quelle | Hinweis |
|---|---|---|
| 1 | Bereits auf Ihrem Computer gespeicherte Namen | einschließlich selbst eingegebener |
| 2 | **CD-Text** auf der CD selbst | offline; nicht jede CD hat ihn |
| 3 | [MusicBrainz](https://musicbrainz.org) | freie Online-Musikdatenbank |
| 4 | [GnuDB](https://gnudb.org) (Nachfolger von freedb/CDDB) | nur mit hinterlegter Kontakt-E-Mail (siehe unten) |

Findet eine Quelle die CD, heißt die Kassette *Interpret – Album* (im Regal und im Deck), und die Titel erhalten ihre echten Namen – auch wenn die CD schon läuft. Ist eine Quelle nicht erreichbar (offline, Serverprobleme), wird die nächste gefragt. Die Online-Quellen erhalten nur das Inhaltsverzeichnis der CD (ihre *Disc-ID*); GnuDB zusätzlich die Kontakt-E-Mail. Die Ergebnisse werden auf Ihrem Computer gespeichert; eine CD wird also nur einmal gesucht und behält ihre Namen auch offline. Kennt keine Quelle die CD, bleibt es einfach bei *Audio CD* mit *Track 01*, *Track 02* … Der Tooltip einer CD im Regal zeigt, woher ihre Namen stammen.

**Namen korrigieren – CD info …:** Ist eine Audio-CD die Kassette, zeigt das Kassettenfenster die Schaltfläche **CD info …**. Der Dialog zeigt Interpret, Album, Jahr und alle Titelnamen:

* Korrigieren Sie beliebige Felder und drücken Sie **SAVE**. Ihre Namen werden gespeichert und haben ab sofort Vorrang vor allen Quellen.
* **SEARCH AGAIN** sucht die CD noch einmal in allen Quellen (ohne gespeicherte Namen) – hilfreich, wenn Sie vorher offline waren oder ein falsches Album gefunden wurde.
* **CONTACT E-MAIL FOR GNUDB:** GnuDB beantwortet nur Anfragen mit einer gültigen E-Mail-Adresse. Tragen Sie Ihre ein, um GnuDB als weitere Quelle zu nutzen; bleibt das Feld leer, werden nur CD-Text und MusicBrainz verwendet. Die Adresse geht ausschließlich an gnudb.org und wird nur auf diesem Computer gespeichert.

Gut zu wissen:

* Die CD steht nur im Regal, solange sie im Laufwerk liegt; auf den Papierkorb lässt sie sich nicht ziehen.
* Alle Funktionen arbeiten wie gewohnt – RANDOM, REPEAT, AUTO REVERSE, der Musikkalender und das Fortsetzen nach einem Neustart (wenn die CD noch im Laufwerk liegt).
* **CD speichern – als Tape oder als Dateien:** Klicken Sie im Kassettenfenster auf **Save mixtape …**, während die CD die Kassette ist. Standardmäßig nimmt AF.TAPEDECK **ein Tape mit AAC** auf. Mit **▸ Advanced options** im Dialog wählen Sie anders:

  | Auswahl | Möglichkeiten |
  |---|---|
  | **SAVE AS** | **Tape (one file)** – alles in einer `.tape`-Datei. **Files + mixtape list** – je Titel eine Audiodatei plus eine `.mixtape`-Liste in einem Unterordner mit dem Namen der Kassette, z. B. `Music\Interpret – Album\01 - Titel.flac`. |
  | **FORMAT OF THE CD TRACKS** | **AAC** (`.m4a`, 192 kbit/s, ≈ 1,4 MB/min) · **MP3** (320 kbit/s, ≈ 2,4 MB/min) · **FLAC** (verlustfrei, exakt wie die CD, ≈ 5–6 MB/min) · **Ogg Vorbis** (≈ 190 kbit/s, ≈ 1,4 MB/min) |

  AF.TAPEDECK liest jeden Titel von der CD, wandelt ihn um und speichert ihn mit den Namen; Audiodateien erhalten zusätzlich Tags (Titel, Interpret, Album, Titelnummer, Jahr), damit auch andere Player sie richtig anzeigen. Das Ergebnis spielt ohne CD. Das dauert je nach Laufwerk und Format einige Minuten; die Anzeige `● REC` im Display zeigt den Fortschritt. CD-Titel lassen sich auch mit Musikdateien auf einer Kassette mischen – Musikdateien werden unverändert kopiert.
* Das Laufwerk kann eine CD nicht gleichzeitig abspielen und aufnehmen: Läuft die CD beim Speichern, bittet eine Meldung darum, die Wiedergabe zuerst zu stoppen (■). Während die CD aufgenommen wird, lässt sie sich nicht abspielen – versuchen Sie es trotzdem (▶, ⏮/⏭, Musikkalender, Titelliste oder die CD im Regal), erklärt eine Meldung den Grund. **■ Stop recording** im Kassettenfenster bricht die Aufnahme ab.
* Eine Mixtape-Liste (`.mixtape`) mit CD-Titeln funktioniert nur, solange die CD im Laufwerk liegt.
* Daten-Discs sowie Video-DVDs und -Blu-rays werden ignoriert.

---

## 7. Ein Tape aufnehmen (`.tape`)

Ein Tape enthält die Playlist **und** alle Musikdateien der Kassette in einer Datei. So können Sie ein Mixtape vollständig weitergeben.

1. Stellen Sie die Kassette zusammen und öffnen Sie das Kassettenfenster (**⏏** oder Klick auf das Kassettenfach).
2. Klicken Sie auf **Save mixtape …**.
3. Wählen Sie unter **Dateityp** **Tape with tracks (\*.tape)**, geben Sie einen Namen ein und wählen Sie den Ordner (Standard: `%AppData%\Music`).
4. Klicken Sie auf **Speichern**.

Während der Aufnahme zeigt das Display des Players `● REC` mit dem Fortschritt, und im Kassettenfenster wird aus **Save mixtape …** die Notiz **■ Stop recording** – ein Klick darauf bricht die Aufnahme ab; es bleibt keine unvollständige Datei zurück. Das fertige Tape erscheint automatisch im Regal, und eine Meldung nennt Name, Titelzahl, Dateigröße und Ordner. Auch ein Abbruch wird per Meldung bestätigt.

Ist die Kassette eine **Audio-CD**, öffnet **Save mixtape …** stattdessen den Aufnahmedialog: Dort geben Sie den **TAPE NAME** ein (das Kassettenetikett zeigt ihn schon während der Eingabe), sehen den **FOLDER** (**Change …** wählt einen anderen) und starten mit **● RECORD** (oder Enter); **CANCEL** (oder Esc) schließt ohne Aufnahme. Gibt es im Ordner schon ein Tape mit diesem Namen, weist der Dialog darauf hin, dass es ersetzt wird. Namen mit den Zeichen `\ / : * ? " < > |` sind nicht erlaubt.

**Gut zu wissen:**

* Die Aufnahme kopiert die Musikdateien **verlustfrei**, einschließlich Tags und Covern. Sie dauert deshalb nur Sekunden, nicht die Spielzeit des Mixtapes. Bei einer kurzen Playlist blitzt die Lampe `● REC` unter Umständen nur kurz auf.
* Titel einer **Audio-CD** werden von der Disc gelesen und ins gewählte Format umgewandelt (AAC, MP3, FLAC oder Ogg Vorbis) – das dauert einige Minuten pro CD (Abschnitt 6.3). Bei einer Kassette mit CD-Titeln kann der Aufnahmedialog unter **Advanced options** statt eines Tapes auch **Dateien plus Mixtape-Liste** speichern und ein anderes Format wählen.
* Equalizer-Einstellung und AUTO LEVEL werden **nicht** mit aufgenommen. Der Empfänger wählt sie in seinem eigenen Player.
* Ein Tape lässt sich nur mit AF.TAPEDECK öffnen, nicht als ZIP-Archiv.
* Beim Abspielen wird jeder Titel **nur im Arbeitsspeicher** entpackt – auf die Festplatte wird nichts extrahiert.
* Eine Kassette mit Titeln aus einem Tape lässt sich nicht als `.mixtape` oder M3U-Playlist speichern, da diese Titel nicht als einzelne Dateien vorliegen. Nehmen Sie sie stattdessen als neues Tape auf.

> **Bitte beachten Sie das Urheberrecht.** Geben Sie Tapes nur mit Musik weiter, die Sie weitergeben dürfen.

---

## 8. Der Recorder (Mitschnitt anderer Anwendungen)

Wie früher das Mitschneiden vom Radio: Der Recorder nimmt den Ton **jeder Anwendung auf, die gerade auf Ihrem PC spielt** – eine Streaming-App, ein Webradio oder ein Video im Browser. Die Aufnahme wird in **eine Datei je Song** geteilt, nach Möglichkeit mit dem Namen des Songs, und die Dateien kommen **automatisch auf die aktuelle Kassette**.

Sie schalten den Recorder mit der Taste **RECORDER** am Player ein (oder mit **● Recorder …** im Kassettenfenster). Er erscheint dann **unter dem Player als zweites Gerät, wie in einem HiFi-Rack** – mit derselben schwarzen Frontplatte, denselben Tasten und demselben LED-Display wie der Player und derselben Aufteilung:

| Bereich | Inhalt |
|---|---|
| Oben links | Netztaste (⏻) – schaltet den Recorder aus |
| Links | Kassettenfach (die Spulen drehen sich während der Aufnahme), darunter **REC**, **❚❚** und **■** |
| Mitte | LED-Display mit den Lampen **● REC**, **SYNC**, **PAUSE**, **SAVE** und **AD SKIP** (nur beim Tuner, Abschnitt 9.4), dem Format, dem Zählwerk (Titelnummer **TRK** und Länge), dem erkannten Titel, dem Signalmonitor und einer Statuszeile (zuletzt gespeicherte Datei, Anzahl **SAVED**); darunter die Quellenwahl **SOURCE** |
| Rechts | Zwei analoge VU-Meter (**LEVEL**), darunter die Formattasten **MP3**, **FLAC**, **AAC** und **OGG** |
| Unten | **SPLIT AT PAUSES**, **SPLIT ON NEW TITLE**, **AUTO TAGS** und der Speicherort (**SAVE TO**) |

Der Recorder gehört zum Player: Er läuft weiter, wenn Sie das Kassettenfenster schließen, und das Fenster des Players wächst um den Recorder, solange er eingeschaltet ist. Ausgeschaltet wird er mit seiner Netztaste ⏻ oder erneut mit **RECORDER**; eine laufende Aufnahme wird vorher beendet und der letzte Titel gespeichert.

### 8.1 Aufnehmen

1. Starten Sie die Wiedergabe in der anderen Anwendung.
2. Wählen Sie unter **SOURCE** das Fenster dieser Anwendung. Ein **♪** kennzeichnet Anwendungen, die gerade Ton ausgeben. **All system sound** nimmt alles auf, was Sie hören. **AF.TAPEDECK Tuner** nimmt das eigene Radio auf (Abschnitt 9.4). VU-Meter und Signalmonitor zeigen den Pegel, sobald eine Quelle gewählt ist – schon vor der Aufnahme.
3. Wählen Sie das **FORMAT** (**MP3**, **FLAC**, **AAC** oder **OGG**) und unter **SAVE TO** den Ordner (**CHANGE …**; **OPEN** zeigt ihn im Explorer). Standard ist `Musik\AF.TapeDeck Recorder`.
4. Drücken Sie **REC** am Recorder. Die Lampe **SYNC** blinkt, bis Ton kommt; dann beginnt der erste Titel, die Spulen drehen sich, und das Zählwerk zeigt die Titelnummer (**TRK**) und die Länge.
5. **■** beendet die Aufnahme und speichert den laufenden Titel.

Jeder fertige Titel wird im Hintergrund umgewandelt (Lampe **SAVE**) und hinten an die Kassette angehängt – ohne die Wiedergabe zu starten, damit der Player nicht in die Aufnahme gerät. Die Statuszeile nennt die zuletzt gespeicherte Datei und zählt die Titel.

### 8.2 In Songs aufteilen

| Taste | Wirkung |
|---|---|
| **SPLIT AT PAUSES** | Nach **2 Sekunden Stille** endet der Titel (ohne die Stille); der nächste beginnt mit dem nächsten Ton. Kürzere Pausen bleiben im Song erhalten. |
| **SPLIT ON NEW TITLE** | Ein neuer Titel beginnt, sobald die Quelle einen neuen Titel anzeigt – auch bei Songs ohne Pause dazwischen. |
| **❚❚** (Pausentaste) | Beendet den laufenden Titel und hält an (Lampe **PAUSE**). Erneut drücken: Der nächste Titel beginnt mit dem nächsten Ton. Nützlich, wenn die automatische Trennung aus ist – oder um Werbung auszulassen. |

Der Anfang eines Songs bleibt erhalten, auch wenn er einblendet: Der Recorder speichert die Viertelsekunde vor dem Einsetzen des Tons mit. Titel unter 3 Sekunden (Klicks, kurze Hinweistöne) werden verworfen. Gestrichelte Linien im Signalmonitor markieren Anfang und Ende der Titel.

### 8.3 Titelnamen

Der Recorder liest den aktuellen Titel aus der Quelle – zuerst über die Mediensteuerung von Windows (die Angaben aus der Lautstärke-Einblendung von Windows; Spotify, Browser, Apple Music und viele weitere Player liefern dort Interpret und Titel), sonst aus dem Fenstertitel (z. B. `Interpret - Titel - YouTube`). Das Display zeigt den erkannten Titel. Die Datei heißt dann `Interpret - Titel.mp3`, Titel und Interpret stehen auch in den Tags.

Lässt sich kein Titel ermitteln, werden die Titel nummeriert: `Titel001_03_45.mp3` = Titel 1, 3 Minuten 45 Sekunden. Die Nummerierung setzt mit der nächsten freien Nummer im Ordner fort. Zeigt ein Fenster über mehrere Titel hinweg denselben Text (z. B. nur den Namen eines Radiosenders), gelten ebenfalls die nummerierten Namen. Dateien werden nie überschrieben – ein doppelter Name erhält ` (2)`.

### 8.4 Tags: Album, Jahr und Cover

Mit eingeschaltetem **AUTO TAGS** (Standard) erhält jeder aufgenommene Titel zusätzlich **Album, Albuminterpret, Jahr, Titelnummer, Genre und das Cover**:

1. Zuerst aus der Quellanwendung selbst – viele Player melden Album und Cover an Windows (z. B. Spotify). Weil manche Player das Cover erst einen Moment nach dem Titel aktualisieren, liest der Recorder es in den ersten Sekunden jedes Songs mehrfach; ein Cover, das noch zum vorigen Album gehört, wird verworfen.
2. Fehlende Angaben kommen aus der freien Musikdatenbank **MusicBrainz** (dieselbe Quelle wie bei Audio-CDs), das Cover aus dem **Cover Art Archive**. Gesucht wird die Originalveröffentlichung: ein offizielles Album statt eines Samplers oder Live-Albums, damit Album, Jahr und Titelnummer zum Original passen. Zusätze wie „(feat. …)“ oder „- Remastered 2011“ bleiben bei der Suche außen vor, und die Länge muss passen.

Die Suche braucht einen erkannten **Interpreten und Titel**; nummerierte Titel (`Titel001_…`) erhalten keine Tags. Sie läuft im Hintergrund, während der Titel umgewandelt wird; ohne Internetverbindung wird der Titel ohne die zusätzlichen Tags gespeichert. Die Statuszeile zeigt, was gefunden wurde, z. B. `Saved: a-ha - Take On Me.mp3  (Hunting High and Low · 1985 · cover)`.

> Für die Online-Suche werden Interpret und Titel an MusicBrainz übermittelt. Schalten Sie **AUTO TAGS** aus, wenn Sie das nicht möchten – dann werden nur die Angaben der Anwendung selbst übernommen.

**Gut zu wissen:**

* Den Mitschnitt **einer einzelnen Anwendung** gibt es ab **Windows 11** (der eigene Tuner wird immer einzeln aufgenommen). Unter Windows 10 nimmt der Recorder immer den gesamten Systemton auf (ein Hinweis zeigt das an); die Titel werden trotzdem aus dem gewählten Fenster gelesen. Schalten Sie andere Anwendungen und AF.TAPEDECK selbst während der Aufnahme stumm.
* Unter Windows 11 spielt die Lautstärke der Quellanwendung für den Aufnahmepegel keine Rolle – der Pegel kommt direkt aus der Anwendung. 0 VU auf den Instrumenten entspricht −12 dBFS; die rote LED **PEAK** leuchtet bei Vollaussteuerung.
* Wird die Quellanwendung während der Aufnahme beendet, hält der Recorder an und speichert den letzten Titel.
* Schalten Sie den Recorder aus oder beenden Sie den Player, wird eine laufende Aufnahme beendet; der Recorder bleibt sichtbar (Lampe **SAVE**), bis die letzten Titel gespeichert sind.
* Lässt sich ein Titel nicht umwandeln, bleibt er als `.wav`-Datei im Ordner erhalten, und eine Meldung weist darauf hin.
* Wurde AF.TAPEDECK während einer Aufnahme unerwartet beendet, wird der unfertige Titel beim nächsten Einschalten des Recorders als `Recovered recording ….wav` im Ordner gerettet.
* Sehr lange Aufnahmen ohne Trennung werden alle 3 Stunden nahtlos in einer neuen Datei fortgesetzt.

> **Bitte beachten Sie das Urheberrecht.** Mitschnitte von Streaming-Diensten sind in der Regel nur für den privaten Gebrauch erlaubt – beachten Sie die Bedingungen des Dienstes.

---

## 9. Der Radio-Tuner (Internetradio)

Mit **TUNER** am Player schalten Sie den Radio-Tuner ein. Er steht als weiteres Gerät im Rack unter dem Player – über dem Recorder, falls dieser eingeschaltet ist – und empfängt Tausende Internetradio-Sender aus aller Welt.

Der Ton läuft durch den Player wie bei einem Verstärker mit Eingangswahlschalter: **VOLUME**, **EQUALIZER** und **AUTO LEVEL** gelten auch für das Radio, und Spektrum bzw. VU-Meter zeigen den Radioton. Das Display des Players zeigt dabei **TUNER**, den laufenden Titel und statt der Spielzeit **LIVE**; die Kassette steht. **▶** am Player schaltet zurück zur Kassette – sie läuft an der Stelle weiter, an der Sie zum Radio gewechselt haben. **■** am Player schaltet das Radio ab.

| Bereich | Inhalt |
| --- | --- |
| Oben links | Netztaste (⏻) – schaltet den Tuner aus |
| Links | Die Instrumente **SIGNAL** (Füllstand des Empfangspuffers) und **TUNING** (pendelt beim Verbinden, steht in der Mitte, sobald der Sender empfangen wird); darunter **SEARCH …** und **MEMORY** |
| Mitte | LED-Display mit den Lampen **● LIVE**, **STEREO**, **BUFFER**, **MEMORY** und **● REC**, dem Speicherplatz (z. B. **P3**), Sendername, laufendem Titel sowie Genre, Format und Land (Spektrum bzw. VU-Meter zeigt das Display des Players); darunter die **Senderskala** |
| Rechts | Drehknopf **TUNING** mit Kanalanzeige (z. B. `CH 03/16`), darunter **REC** (Radio aufnehmen) |
| Unten | Die Senderspeicher **1–16** in zwei Reihen, mit den Namen der gespeicherten Sender; links unter **PRESET** die Taste **LIST …** (Preset-Liste) |

### 9.1 Sender suchen und hören

1. **SEARCH …** öffnet die Sendersuche. Geben Sie einen Sendernamen, eine Stadt oder ein Genre ein (z. B. `jazz`, `Hamburg`, `80s`) und drücken Sie **SEARCH** (oder Enter).
2. Die Treffer erscheinen in einem LED-Display, die beliebtesten zuerst, jeweils mit Genre, Land und Format.
3. Ein Doppelklick (oder **TUNE IN**) schaltet den Sender ein. Nach ein bis zwei Sekunden Vorpuffern (Lampe **BUFFER**) leuchtet **● LIVE**, und der Ton beginnt.

Die Suche bleibt geöffnet, solange Sie möchten – so können Sie in Ruhe durch die Sender hören.

### 9.2 Senderspeicher

- **Speichern:** Sender hören, **MEMORY** drücken (die Lampe blinkt), dann eine Speichertaste **1–16**. Der Name erscheint unter der Taste. Ein Sender steht immer nur in einem Speicher; ein belegter Speicher wird überschrieben. **MEMORY** erneut drücken bricht ab.
- **Hören:** eine Speichertaste drücken – ihre LED leuchtet, solange der Sender läuft.
- **Reihenfolge ändern:** **LIST …** unter **PRESET** öffnet die Preset-Liste mit allen 16 Speichern. Ziehen Sie einen Sender an eine andere Stelle – eine rote Linie zeigt, wo er landet; die Sender dazwischen rücken nach, leere Plätze wandern mit. Ein Doppelklick (oder **TUNE IN**) schaltet einen Sender ein. Die neue Reihenfolge wird sofort gespeichert.
- **Drehknopf TUNING:** blättert durch die Speicher 1–16; der Tuner schaltet um, sobald der Knopf kurz stillsteht.
- Die Speicher und der zuletzt gehörte Sender bleiben erhalten. Beim Einschalten spielt der Tuner gleich den zuletzt gehörten Sender.

### 9.3 Die Senderskala

Statt Frequenzen trägt die Skala Genre-Bereiche: **POP**, **ROCK**, **NEWS · TALK**, **JAZZ · SOUL**, **CLASSICAL**, **ELECTRONIC** und **ALTERNATIVE**. Die Punkte sind Ihre gespeicherten Sender; der rote Zeiger fährt beim Umschalten zum gehörten Sender. Die Einordnung ergibt sich aus den Schlagwörtern des Senders; Sender ohne passendes Schlagwort stehen bei ALTERNATIVE.

### 9.4 Radio aufnehmen

**REC** am Tuner schaltet den Recorder ein und nimmt sofort das Radio auf; die LED in der Taste und die Lampe **● REC** im Display leuchten. Erneutes Drücken beendet die Aufnahme und speichert den laufenden Titel. Im Recorder können Sie dasselbe auch von Hand einstellen: Quelle **AF.TAPEDECK Tuner**, dann **● REC**.

- Aufgenommen wird der Ton direkt vom Tuner – unabhängig von **VOLUME**, **EQUALIZER** und **AUTO LEVEL** und auch unter Windows 10 nur das Radio, ohne andere Geräusche des PCs.
- **Titelnamen** kommen vom Sender. Mit **SPLIT ON NEW TITLE** wird jeder Song eine eigene Datei, benannt nach Interpret und Titel; mit **AUTO TAGS** kommen Album, Jahr und Cover dazu (Abschnitt 8.4). Der Tuner ordnet jeden Titelwechsel genau der Stelle im Ton zu, an der er zu hören ist; wie gut das zum Song passt, hängt davon ab, wie pünktlich der Sender den Titel meldet.
- **Werbung wird ausgelassen:** Der Recorder erkennt Werbung und Senderkennungen an den Angaben des Senders und nimmt sie nicht auf – die Lampe **AD SKIP** leuchtet, und im Display steht `ADVERTISING – NOT RECORDED`. Der Song davor wird abgeschlossen; der nächste beginnt, sobald wieder Musik läuft. Als Werbung gilt, was der Sender selbst als Werbung kennzeichnet (z. B. Werbe-Server großer Sender), was als Titel „Werbung“, „Advertisement“, „Commercial break“, „Promo“, „Jingle“ o. Ä. trägt, und was nur den Sendernamen zeigt (z. B. „Radio Hamburg“ oder „1LIVE – Mehr Musik“). Am Ton selbst lässt sich Werbung nicht sicher erkennen; sendet ein Sender während der Werbung weiter den letzten Songtitel, bleibt sie im Mitschnitt – meist fällt sie dann aber unter die Mindestlänge.
- **Mindestlänge eine Minute:** Stücke vom Tuner unter 60 Sekunden werden nicht gespeichert (Einspieler, Wetter, Verkehr, angeschnittene Songs beim Start). Die Statuszeile meldet, was ausgelassen wurde. Bei anderen Quellen gilt die Grenze nicht.
- Sender ohne Titelangaben nimmt der Recorder ebenfalls auf; die Dateien heißen dann `Titel001_…`, und **SPLIT AT PAUSES** oder die Pausentaste trennen die Songs. Werbung kann der Recorder dann nicht erkennen.
- Wechseln Sie während der Aufnahme den Sender, läuft die Aufnahme weiter. Übernimmt die Kassette am Player, pausiert der Mitschnitt, bis das Radio wieder läuft.

> **Bitte beachten Sie das Urheberrecht.** Mitschnitte von Radiosendungen sind in der Regel nur für den privaten Gebrauch erlaubt.

**Gut zu wissen:**

- Der Tuner braucht eine Internetverbindung. Die Senderliste stammt aus der freien Datenbank [radio-browser.info](https://www.radio-browser.info); dorthin geht nur Ihr Suchbegriff. Beim Hören verbindet sich AF.TAPEDECK direkt mit dem Server des Senders.
- Den laufenden Titel liefern die Sender selbst; nicht jeder Sender sendet ihn. Er erscheint, sobald der neue Song zu hören ist.
- Bricht die Verbindung kurz ab, verbindet sich der Tuner selbst neu; der Puffer überbrückt kleine Aussetzer. Ist ein Sender nicht erreichbar, erscheint **NO SIGNAL** mit einer Meldung, und der Player kehrt zur Kassette zurück.
- Wählen Sie am Player einen Titel (Doppelklick, Musikkalender, ⏮/⏭), übernimmt die Kassette; der Tuner geht in Bereitschaft.
- Den Ton dekodiert ffmpeg, das mit AF.TAPEDECK installiert wird – MP3, AAC, Ogg Vorbis, Opus und HLS-Ströme.
- Ausgeschaltet wird der Tuner mit seiner Netztaste ⏻ oder erneut mit **TUNER**. Läuft gerade das Radio, kehrt der Player zur Kassette zurück.

## 10. Anzeige-Einstellungen

* **LED-Farbe:** Die drei Punkte im Display wählen Rot, Grün oder Blau. Die Farbe gilt gleichzeitig für das Display, die Drehregler, die Pegelanzeige und die LEDs in den Tasten.
* **Pegelanzeige:** `SPEC` zeigt den Spektrum-Analyzer mit 20 Frequenzbändern; `VU` zeigt das VU-Meter mit getrennten Balken für den linken (`L`) und rechten (`R`) Kanal. Die obersten Segmente des VU-Meters entsprechen dem roten Bereich eines klassischen VU-Meters; eine helle Markierung zeigt den letzten Spitzenwert.

Beide Einstellungen werden gespeichert und beim nächsten Start wiederhergestellt.

---

## 11. Dateien und Speicherorte

| Datei | Speicherort | Inhalt |
|---|---|---|
| Mixtape-Regal | `%AppData%\AF.TapeDeck\mixtapes.json` | Pfade aller Mixtapes und Tapes im Regal |
| Radio-Tuner | `%AppData%\AF.TapeDeck\radio.json` | Senderspeicher 1–16 und zuletzt gehörter Sender |
| Fehlerprotokoll | `%LocalAppData%\AF.TapeDeck\error.log` | Unerwartete Fehler (für die Fehlersuche) |
| Anzeige-Einstellungen | `%AppData%\AF.TapeDeck\display.json` | LED-Farbe, Pegelanzeige, Recorder-Einstellungen (Quelle, Format, Ordner, Trennung) und Position der Leiste im Strip-Modus |
| Fortsetzen | `%AppData%\AF.TapeDeck\session.json` | Letzte Kassette, Titel, Bandposition und Klangeinstellungen |
| CD-Informationen | `%AppData%\AF.TapeDeck\cdinfo.json` | Interpret, Album und Titelnamen von Audio-CDs (gefunden oder von Hand eingegeben) |
| Aufgenommene Tapes | `%AppData%\Music` (Standard) | Ihre `.tape`-Dateien |
| Recorder-Titel | `Musik\AF.TapeDeck Recorder` (Standard) | Mitschnitte anderer Anwendungen |

`%AppData%` steht in der Regel für `C:\Users\<Name>\AppData\Roaming`. Löschen Sie `display.json`, werden die Anzeige-Einstellungen zurückgesetzt; löschen Sie `mixtapes.json`, ist das Regal leer (die Mixtape- und Tape-Dateien selbst bleiben erhalten).

Haben Sie den Vorgänger *Simple Audio Player* genutzt, übernimmt AF.TAPEDECK beim ersten Start automatisch Ihr Regal und Ihre Anzeige-Einstellungen. Damit erstellte Tapes und Mixtapes lassen sich weiterhin öffnen.

---

## 12. Fehlerbehebung

| Problem | Lösung |
|---|---|
| Eine Datei wird beim Hineinziehen ignoriert | Unterstützt werden nur MP3, FLAC, AAC/M4A und Ogg Vorbis. `.ogg`-Dateien mit Opus-Audio lassen sich nicht abspielen. |
| „… could not be played" | Die Datei ist beschädigt oder nutzt eine nicht unterstützte Variante des Formats. Die übrigen Titel spielen weiter. |
| Ein Mixtape lädt mit fehlenden Titeln | Die Musikdateien wurden verschoben oder gelöscht. Verschieben Sie sie zurück oder stellen Sie die Kassette neu zusammen und speichern Sie sie. |
| Ein Eintrag im Regal ist verschwunden | Die Datei wurde gelöscht oder verschoben. Ziehen Sie sie vom neuen Speicherort aus erneut auf das Regal. |
| Die REC-Lampe blitzt nur kurz auf | Die Aufnahme war bereits fertig – siehe Abschnitt 7. |
| Der Recorder zeigt keinen Pegel | Starten Sie die Wiedergabe in der Quellanwendung und prüfen Sie das gewählte Fenster (**⟳** liest die Liste neu ein). Manche Anwendungen geben nur Ton aus, solange sie im Vordergrund oder nicht stummgeschaltet sind. |
| Aufgenommene Titel heißen `Titel001_…` | Die Quelle liefert keinen Titel – siehe Abschnitt 8.3. |
| Die Aufnahme enthält fremde Töne | Unter Windows 10 wird der gesamte Systemton aufgenommen – schalten Sie andere Anwendungen stumm (Kapitel 8). |
| Der Tuner zeigt **NO SIGNAL** | Der Sender ist gerade nicht erreichbar oder hat seine Adresse geändert. Probieren Sie es später erneut oder suchen Sie den Sender mit **SEARCH …** neu und speichern Sie ihn noch einmal. |
| Die Sendersuche meldet, die Datenbank sei nicht erreichbar | Prüfen Sie die Internetverbindung. radio-browser.info ist gelegentlich kurz überlastet – einfach später erneut suchen. |
| Kein Titel im Display des Tuners | Der Sender liefert keine Titelinformationen. |
| „ffmpeg was not found“ | AF.TAPEDECK neu installieren – ffmpeg gehört zum Setup. |
| Der Player ist nicht mehr zu sehen | Im Strip-Modus ist das Rack ausgeblendet: **⤢** an der Leiste oder Strg+M bringt es zurück. Sonst klicken Sie auf sein Symbol in der Taskleiste. Wurde er aus dem Bildschirm geschoben, beenden Sie ihn mit Alt+F4 (nach einem Klick auf das Taskleistensymbol) und starten Sie ihn neu – er öffnet sich immer in der Bildschirmmitte. |

---

## Kurzübersicht

| Aktion | Maus / Tastatur |
|---|---|
| Player verschieben | Freie Stelle der Frontplatte ziehen |
| Beenden | Netztaste ⏻ oder Alt+F4 |
| Drehregler bedienen | Gedrückt halten und nach oben/unten ziehen oder Mausrad |
| Kassettenfenster öffnen | **⏏** (EJECT) oder Klick auf das Kassettenfach |
| Regal ein-/ausblenden | **MIXTAPES** |
| Titel abspielen | Doppelklick im Kassettenfenster |
| Titel entfernen | Titel auf den Papierkorb der Einlegekarte ziehen |
| Reihenfolge ändern | Titel im Kassettenfenster ziehen |
| Mixtape abspielen | Klick auf den Rücken im Regal |
| Aus dem Regal entfernen | Kassette auf den Papierkorb ziehen |
| Tape aufnehmen | Kassettenfenster → **Save mixtape …** → Dateityp *Tape with tracks* |
| Aufnahme abbrechen | **■ Stop recording** im Kassettenfenster |
| Andere Anwendung mitschneiden | **RECORDER** → Quelle wählen → **REC** am Recorder |
| Song beenden / neuen beginnen | Pausentaste **❚❚** im Recorder |
| Radio hören | **TUNER** → **SEARCH …** → Doppelklick auf einen Sender |
| Sender speichern | **MEMORY** → Speichertaste **1–16** |
| Senderspeicher umsortieren | **LIST …** unter **PRESET** → Sender in der Liste ziehen |
| Radio aufnehmen | **REC** am Tuner (erneut drücken beendet) |
| Zurück zur Kassette | **▶** am Player |
| Strip-Modus ein/aus | **STRIP MODE** bzw. **⤢** oder Strg+M |
