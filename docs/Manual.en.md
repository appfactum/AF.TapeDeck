# AF.TAPEDECK

## User Manual

*A German version of this manual is available in [Handbuch.de.md](Handbuch.de.md).*

---

## Introduction

**AF.TAPEDECK** is a music player for the music files on your computer. Instead of a technical list window, it brings back the feel of a late-1980s cassette deck: a black front panel, a glowing LED display and a cassette whose reels turn while the music plays.

The application is built around three ideas:

* **Your playlist is a cassette.** You "load" music onto it by dragging in files or whole folders, and you can rearrange the tracks on its handwritten inlay card.
* **Finished playlists become mixtapes.** You keep them on a shelf and play them again with a single click – just like picking a tape off the shelf in the old days.
* **Mixtapes can be passed on.** A recorded *tape* contains the playlist and all of its music in one file, so a friend can play your mixtape in their own AF.TAPEDECK.

AF.TAPEDECK is a single, frameless device that takes up little space on the desktop and concentrates on what matters for listening: playing, a display with spectrum analyzer or VU meter, volume, equalizer presets and the mixtape shelf.

---

## 1. At a glance

**Supported audio formats:** MP3, FLAC, AAC (`.aac`, `.m4a`) and Ogg Vorbis (`.ogg`).

**Requirements:** Windows 10 (version 2004 or later) or Windows 11 – nothing else is needed, the .NET runtime is included. The radio tuner needs an internet connection. Recording a single application with the recorder needs Windows 11.

The front panel, from left to right:

| Area | Contents |
|---|---|
| Top left | Power key (⏻) – quits the player |
| Top right | **STRIP MODE** – a slim strip instead of the rack (section 4.8) |
| Left | Cassette compartment, **⏏** (EJECT), **MIXTAPES**, **TUNER** and **RECORDER** keys |
| Centre | LED display, below it the transport keys |
| Right | **VOLUME** and **EQUALIZER** knobs with their displays; below them four function keys with symbols in two rows: ▮▯ AUTO LEVEL (uneven level bars becoming even) and 🔀 RANDOM, 🔂 REPEAT and 🔁 AUTO REVERSE |

---

## 2. Getting started

**Installation:** run `AF.TapeDeck-Setup-<version>.exe` and follow the wizard. No administrator rights are needed – AF.TAPEDECK is installed for you; if you like, choose the installation for all users in the first dialog. AF.TAPEDECK then appears in the Start menu, and `.tape` and `.mixtape` files open with a double-click. Uninstall it via *Settings → Apps*; your tapes, mixtapes and settings are kept. Alternatively, there is an MSIX package (`AF.TapeDeck_<version>_x64.msix`, double-click → **Install**); if Windows reports that the package is not trusted, the publisher certificate must be installed first.

1. Start AF.TAPEDECK from the Start menu (or `AF.TapeDeck.exe`).
2. Drag music files or a whole folder onto the player. Folders are searched including all subfolders.
3. The first track starts automatically.

You can also pass files, folders, a mixtape or a tape on the command line, for example:

```
AF.TapeDeck.exe "D:\Music\My Album"
```

After installation, a double-click on a `.mixtape` or `.tape` file opens it directly; audio files and M3U playlists can be opened via **Open with → AF.TAPEDECK**. You can deselect these associations in the setup under *Additional tasks*.

AF.TAPEDECK runs only once. If you start it again – or open files from Explorer while it is running – the running player comes to the front and takes over the files: a mixtape or tape is inserted, audio files are added to the cassette and the first one starts. Several files opened together in Explorer all end up on the same cassette.

---

## 3. Terms

| Term | Meaning |
|---|---|
| **Cassette** | The current playlist. It is shown in the cassette compartment and edited in the cassette window. |
| **Mixtape** (`.mixtape`) | A saved playlist. It only refers to your music files and is therefore very small. |
| **Tape** (`.tape`) | A recorded mixtape: the playlist **and all music files** in a single file – ideal for passing on. |
| **M3U playlist** (`.m3u`, `.m3u8`) | The common playlist format of other players (VLC, Winamp, foobar2000, Windows Media Player …). AF.TAPEDECK loads and saves it like a mixtape. |
| **Shelf** | Shows all mixtapes and tapes you have saved, loaded or recorded. A click inserts the cassette and starts playing. |

---

## 4. Operating the player

### 4.1 Moving, minimising, quitting and resuming

* **Move:** the player has no window frame. Hold the left mouse button on any free area of the front panel and drag.
* **Minimise:** click the player's icon in the Windows taskbar.
* **Quit:** press the power key ⏻ (top left) or Alt+F4. The LED in the power key shows that the device is switched on.
* **Resume:** when you switch the player off, it remembers the cassette (including the order of the tracks), the current track and the tape position, as well as volume, AUTO LEVEL, the equalizer and the keys RANDOM, REPEAT and AUTO REVERSE. On the next start the cassette is back in the deck at exactly that position – press ▶ and it carries on. Missing files are skipped. If you start the player with files (e.g. by double-clicking a `.mixtape`), those files are loaded instead; volume and sound settings are still restored.
* **Help on every control:** rest the mouse pointer on a key, knob or button. A tooltip shows its name, what it does and – where useful – a **TIP**. Tooltips also appear on keys that are currently disabled.

### 4.2 The display

| Element | Meaning |
|---|---|
| `TRACK 03/12` | Current track / number of tracks. `NO TAPE` means the cassette is empty. |
| Large counter | Elapsed playing time of the current track. |
| `TOTAL 05:31` | Length of the current track. |
| Text line | `ARTIST – TITLE` from the tags of the file, otherwise the file name. `INSERT CASSETTE` appears when the cassette is empty. |
| Level display | Spectrum analyzer or VU meter (see section 10). |
| Music calendar (right) | 5 × 5 track numbers as on CD players: **lit** = track on the cassette, **dimmed** = free position, **flashing** = current track. Click a number to play that track. |
| `OVER` · `26-50` | Below the music calendar: lit when the cassette has more than 25 tracks; the calendar then shows the block with the current track (range on the right). Turn the mouse wheel over the calendar to page through. |
| `▶ PLAY` · `❚❚ PAUSE` · `■ STOP` | Current state – the active lamp is lit. |
| `AUTO LEVEL` | Lit when automatic volume normalisation is switched on. |
| `● REC 45 %` | Lit while a tape is being recorded (chapter 7), with progress. |
| `SPEC` · `VU` | Selects the level display. |
| Three coloured dots | Selects the LED colour: red, green or blue. |

### 4.3 Cassette compartment, EJECT and MIXTAPES

The compartment shows the inserted cassette. Its label shows the name of the mixtape or – without a mixtape – the album name. While music is playing, the reels turn and the tape visibly moves from the left reel to the right one; at the end of a track the left reel is almost empty.

* **⏏** (EJECT) or a click on the compartment opens the **cassette window** (section 5).
* **MIXTAPES** shows or hides the **mixtape shelf** below the player (section 6). The LED in the key is lit while the shelf is visible.
* **TUNER** switches the **radio tuner** on or off; it then stands as another device in the rack below the player (chapter 9). The LED in the key is lit while the tuner is on.
* **RECORDER** switches the **cassette recorder** on or off; it then stands below the player like a second device in a hi-fi rack (chapter 8). The LED in the key is lit while the recorder is on.

### 4.4 Transport keys

| Key | Function |
|---|---|
| ⏮ | Previous track (from the first track: jump to the last one). The tooltip shows which track will play. |
| ⏪ | Rewind 10 seconds |
| ▶ | Play |
| ⏸ | Pause |
| ⏹ | Stop and return to the beginning of the track |
| ⏩ | Fast forward 10 seconds |
| ⏭ | Next track (from the last track: jump to the first one). The tooltip shows which track will play. |

At the end of a track the next one starts automatically. After the last track, playback stops – unless AUTO REVERSE is switched on.

### 4.4.1 RANDOM, REPEAT and AUTO REVERSE

The three keys in the key block on the right (next to and below AUTO LEVEL) carry the usual symbols and switch playback functions on and off; the LED in each key is lit while the function is active. They can be combined. Resting the mouse pointer on a key shows its name.

| Key | Function |
|---|---|
| 🔀 **RANDOM** | The next track is chosen at random. Every track of the cassette is played once before one repeats. The tooltip of ⏭ already shows which track comes next; ⏮ jumps back to the track you heard before. |
| 🔂 **REPEAT** | The current track is repeated over and over. ⏮ and ⏭ still change the track – the new track is then repeated. |
| 🔁 **AUTO REVERSE** | After the last track, playback starts again from the first one instead of stopping. Together with RANDOM, a new random round begins. |

The settings of the three keys are remembered when you switch the player off (see 4.1).

### 4.5 VOLUME knob

Hold the left mouse button on the knob and drag **up** (louder) or **down** (quieter). Alternatively, turn the mouse wheel while the pointer is over the knob. The display below the knob shows the volume, for example `VOL 80`.

### 4.6 EQUALIZER knob

The EQUALIZER knob is a step switch with fixed positions. Operate it like the VOLUME knob; the mouse wheel moves exactly one position at a time.

| Position | Sound |
|---|---|
| `OFF` (far left) | Equalizer switched off |
| Neutral | No change to the sound |
| Rock | Strong bass and treble, reduced mids |
| Pop | Bass foundation, more presence for vocals |
| Funk | Punchy bass, crisp treble |
| Classical | Mostly neutral, warm and with a soft shine |
| Speech | Less rumble, clearer speech |
| Schlager | Warm and smooth |
| Jazz | Warm with silky treble |
| Dance | Deep bass and brilliant treble |
| Bass-Boost | Bass only, everything else unchanged |

The selected position is shown below the knob.

### 4.7 AUTO LEVEL

AUTO LEVEL evens out the volume of different songs in real time: quiet songs are raised, loud ones lowered. The key with the level-bar symbol (uneven bars → even bars) sits directly below the volume display (top left in the key block) and switches the function on and off; the LED bar in the key is lit while it is active. It may take one or two seconds at the start of a song until the level has settled.

### 4.8 Strip mode

If you need the space on your screen, **STRIP MODE** (top right next to the brand name, or Ctrl+M) turns the rack into a slim strip that always stays on top – made for the edge of the screen or the space above the taskbar. The rack disappears; playback, the radio and a running recording carry on without interruption.

The strip shows a mini cassette with turning reels, the title in its LED window with track number, time and volume below, and the keys **⏮**, **▶/⏸** and **⏭**. **⤢**, Ctrl+M or Alt+F4 bring the full deck back.

Move the strip by dragging a free spot. Clicking the mini cassette opens the cassette window, and files can be dropped onto the strip just like onto the deck. While the radio plays, it shows **TUNER** and the station; **▶/⏸** then switches back to the cassette. AF.TAPEDECK remembers the position; the first time, the strip appears at the bottom right above the taskbar.

---

## 5. The cassette window (playlist)

Open the cassette window with **⏏** (EJECT) or a click on the cassette compartment. It looks like an opened cassette case:

* **Top:** the title bar with **✕**, which closes the window.
* **Left:** the inlay card with the handwritten track list and the controls.
* **Right:** the cassette with its turning reels.

Drag a free area to move the window.

| Action | How |
|---|---|
| Add files | **+ Files**, or drag files onto the window |
| Add a folder | **+ Folder**, or drag a folder onto the window (including subfolders) |
| Play a track | Double-click it. The current track is marked with a red ▶ and highlighted. |
| Change the order | Drag a track up or down. A red line shows where it will be inserted; the list scrolls automatically at the top and bottom edge. |
| Remove a track | Drag it onto the bin (**REMOVE**) at the bottom right of the inlay card. The track is only removed from the cassette – the music file is kept. If the track is playing, playback continues with the next one. |
| Empty the cassette | **Clear** |
| Load a mixtape, tape or M3U playlist | **Load mixtape …**, a click on the shelf, or drag the file onto the window |
| Save as mixtape, tape or M3U playlist | **Save mixtape …** (section 6.1) |
| Record from another application | **● Recorder …** switches on the recorder below the player (chapter 8) |
| Find covers again | **Find covers …** (see below) |

Artist and title appear on the inlay card as soon as the player has read the tags; until then, the file name is shown.

**Find covers …** looks up the cover of every music file on the cassette again – with the same search as the recorder (MusicBrainz and Cover Art Archive, section 8.4) – and writes it into the files as front cover. Artist, title and album come from the tags (without tags, from a file name like `Artist - Title.mp3`); the album in the tags has priority, so a song from a compilation gets the compilation's cover. Songs of the same album are looked up only once. With **ONLY MISSING COVERS**, songs that already have a cover are left alone; otherwise an existing front cover is replaced (other embedded pictures are kept, and a song keeps its cover if nothing is found). The LED display shows the progress, **CANCEL** stops after the current song, and a message sums up the result. Tracks from a tape or an audio CD and the song that is currently playing are skipped; read-only files are reported.

---

## 6. Mixtapes and the shelf

### 6.1 Saving a mixtape (`.mixtape`, `.tape` or `.m3u8`)

**Save mixtape …** in the cassette window saves the current cassette. Choose the format with **Save as type** in the dialog:

| Type | Result |
|---|---|
| **Mixtape list (\*.mixtape)** | Saves only the playlist (references to the music files). |
| **Tape with tracks (\*.tape)** | Records a tape with all music files (chapter 7). Progress is shown in the player's display. |
| **M3U playlist (\*.m3u8;\*.m3u)** | Saves the playlist for other players and devices. Without an extension, `.m3u8` (UTF-8) is used – recommended, because names with umlauts and other special characters are always stored correctly. Type `.m3u` at the end of the name for the classic format for older devices. |

The file name becomes the name of the mixtape and appears on the cassette label. The dialog opens in `%AppData%\Music`. If the cassette contains tracks from a tape, **Tape with tracks** is preselected, because such tracks cannot be saved as a list.

A mixtape stores the paths of the music files **relative** to its own location. If you keep the mixtape in your music folder, you can move or copy both together – for example to a USB stick.

When a mixtape is loaded, tracks whose files no longer exist are skipped; a message tells you how many.

**M3U playlists** are loaded with **Load mixtape …**, from the shelf, by dragging them onto the window or via **Open with → AF.TAPEDECK**; they then appear on the shelf like mixtapes. Relative and absolute paths as well as `file://` addresses are understood; internet streams (`http://…`) are skipped. When saving, AF.TAPEDECK also writes the track names and playing times, so other players show them right away. Like mixtapes, M3U playlists store the paths relative to the playlist.

### 6.2 Using the shelf

Press **MIXTAPES** to show the shelf below the player. The cassettes stand upright in their cases; their spines show the names of the mixtapes.

Every mixtape has its own color, which is derived from its name. The cassette in the deck, the colored stripe on the J-card of the cassette window and the recording dialog use the same color as the spine on the shelf. A new, unsaved cassette is blue.

The colored stripe on the cassette also shows its length like a real tape: the total playing time of all tracks, rounded up to 5 minutes – for example **C-45** for 41 minutes. An empty cassette shows **C-90**.

| Action | Result |
|---|---|
| Click a spine | Inserts the cassette and starts playing. |
| Mouse wheel over the shelf | Scrolls sideways when the shelf is full. |
| Drag `.tape`, `.mixtape` or `.m3u`/`.m3u8` files onto the shelf | Adds them to the shelf; the first one starts immediately. |
| Click the empty case **+ ADD TAPE** (always the last one on the shelf) | Opens a file dialog for `.tape`, `.mixtape` and `.m3u`/`.m3u8` files; the selected files are added to the shelf, the first one starts immediately. |
| Drag a cassette onto the bin (**REMOVE**) | Removes the cassette **only from the shelf** – the file is kept. While you drag, the cassette spine moves with the mouse pointer and the bin's lid opens. |

Every time the shelf is shown, the player checks whether the files still exist and removes missing entries automatically.

### 6.3 Audio CDs

If your computer has a CD, DVD or Blu-ray drive, AF.TAPEDECK plays audio CDs, too:

1. Insert an audio CD. After a few seconds the shelf opens and the CD appears on the far left as a cassette – marked **CD** on the spine and labelled with the drive, e.g. *Audio CD (D:)*.
2. Click the spine: the CD is inserted as a cassette and the first track starts. The tracks carry their titles (see below) or *Track 01*, *Track 02* …; the cassette shows the playing time of the whole CD.
3. When you take the CD out, it disappears from the shelf. If it was playing, the cassette is ejected.

**Artist, album and track titles:** As soon as a CD is inserted, AF.TAPEDECK looks for its names – one source after the other, until one knows the CD:

| Order | Source | Note |
|---|---|---|
| 1 | Names already stored on your computer | including names you entered yourself |
| 2 | **CD-Text** on the disc itself | offline; not every CD has it |
| 3 | [MusicBrainz](https://musicbrainz.org) | free online music database |
| 4 | [GnuDB](https://gnudb.org) (successor of freedb/CDDB) | only if you have entered a contact e-mail (see below) |

If a source finds the CD, the cassette is renamed to *Artist – Album* (on the shelf and in the deck) and the tracks get their real titles – even if the CD is already playing. If one source is unavailable (offline, server problems), the next one is used. The online sources only receive the CD's table of contents (its *disc ID*); GnuDB additionally receives the contact e-mail. Results are stored on your computer, so a CD is looked up only once and keeps its names offline. If no source knows the CD, it simply stays *Audio CD* with *Track 01*, *Track 02* … The shelf tooltip of a CD shows where its names came from.

**Correcting names – CD info …:** While an audio CD is the cassette, the cassette window shows the button **CD info …**. The dialog shows artist, album, year and all track names:

* Correct any field and press **SAVE**. Your names are stored and take priority over all sources from now on.
* **SEARCH AGAIN** looks the CD up in all sources once more (ignoring stored names) – useful if you were offline before or a wrong album was found.
* **CONTACT E-MAIL FOR GNUDB:** GnuDB only answers requests that include a valid e-mail address. Enter yours to use GnuDB as an additional source; leave the field empty to use CD-Text and MusicBrainz only. The address is only sent to gnudb.org and stored on this computer.

Good to know:

* The CD stays on the shelf only while it is in the drive; it cannot be dragged onto the bin.
* All functions work as usual – RANDOM, REPEAT, AUTO REVERSE, the music calendar and resuming after a restart (if the CD is still in the drive).
* **Saving a CD – as a tape or as files:** Click **Save mixtape …** in the cassette window while the CD is the cassette. By default, AF.TAPEDECK records **one tape file with AAC**. Click **▸ Advanced options** in the dialog to choose differently:

  | Choice | Options |
  |---|---|
  | **SAVE AS** | **Tape (one file)** – everything in a single `.tape` file. **Files + mixtape list** – one audio file per track plus a `.mixtape` list in a subfolder named after the cassette, e.g. `Music\Artist – Album\01 - Title.flac`. |
  | **FORMAT OF THE CD TRACKS** | **AAC** (`.m4a`, 192 kbit/s, ≈ 1.4 MB/min) · **MP3** (320 kbit/s, ≈ 2.4 MB/min) · **FLAC** (lossless, exactly like the CD, ≈ 5–6 MB/min) · **Ogg Vorbis** (≈ 190 kbit/s, ≈ 1.4 MB/min) |

  AF.TAPEDECK reads each track from the CD, converts it and stores it with the names; audio files also get tags (title, artist, album, track number, year), so other players show them correctly. The result plays without the CD. This takes a few minutes, depending on the speed of the drive and the format; the `● REC` display shows the progress. CD tracks can also be mixed with music files on one cassette – music files are copied unchanged.
* The drive cannot play and record a CD at the same time: if the CD is playing when you save, a message asks you to stop playback (■) first. While the CD is being recorded, it cannot be played – a message explains this if you try (▶, ⏮/⏭, the music calendar, the track list or the CD on the shelf). **■ Stop recording** in the cassette window cancels the recording.
* A mixtape list (`.mixtape`) with CD tracks only works while the CD is in the drive.
* Data discs and video DVDs/Blu-rays are ignored.

---

## 7. Recording a tape (`.tape`)

A tape contains the playlist **and** all music files of the cassette in one file, so you can pass a mixtape on in full.

1. Put the cassette together and open the cassette window (**⏏** or click the cassette compartment).
2. Click **Save mixtape …**.
3. Under **Save as type**, choose **Tape with tracks (\*.tape)**, enter a name and choose the folder (default: `%AppData%\Music`).
4. Click **Save**.

During recording, the player's display shows `● REC` with the progress, and in the cassette window **Save mixtape …** becomes **■ Stop recording** – click it to cancel; no incomplete file is left behind. The finished tape appears on the shelf automatically, and a message shows its name, the number of tracks, the file size and the folder. A cancelled recording is confirmed by a message, too.

If the cassette is an **audio CD**, **Save mixtape …** opens the recording dialog instead: enter the **TAPE NAME** (the cassette label shows it while you type), check the **FOLDER** (**Change …** selects another) and start with **● RECORD** (or Enter); **CANCEL** (or Esc) closes it without recording. If a tape with the same name already exists in the folder, the dialog warns you that it will be replaced. Names with the characters `\ / : * ? " < > |` are not allowed.

**Good to know:**

* Recording copies the music files **losslessly**, including their tags and covers. It therefore takes seconds, not the playing time of the mixtape. With a short playlist the `● REC` lamp may only flash briefly.
* Tracks from an **audio CD** are read from the disc and converted to the chosen format (AAC, MP3, FLAC or Ogg Vorbis) – this takes a few minutes per CD (section 6.3). For a cassette with CD tracks, **Advanced options** in the recording dialog can also save **files + a mixtape list** instead of a tape and choose another format.
* Equalizer settings and AUTO LEVEL are **not** recorded. The recipient chooses them in their own player.
* A tape can only be opened with AF.TAPEDECK; it cannot be opened as a ZIP archive.
* During playback, each track is unpacked **into memory only** – nothing is extracted to the hard disk.
* A cassette that contains tracks from a tape cannot be saved as a `.mixtape` or M3U playlist, because those tracks do not exist as separate files. Record it as a new tape instead.

> **Please respect copyright.** Pass on tapes only with music you are allowed to share.

---

## 8. The recorder (taping from other applications)

Like taping songs from the radio: the recorder records the sound of **any application that is playing on your PC** – a streaming app, a web radio or a video in the browser. The recording is split into **one file per song**, named after the song if possible, and the files are **added to the current cassette** automatically.

Switch the recorder on with the **RECORDER** key on the player (or **● Recorder …** in the cassette window). It then appears **below the player as a second device, like in a hi-fi rack** – with the same black front panel, keys and LED display as the player, and the same layout:

| Area | Content |
|---|---|
| Top left | Power key (⏻) – switches the recorder off |
| Left | Cassette compartment (the reels turn while recording), below it **REC**, **❚❚** and **■** |
| Middle | LED display with the lamps **● REC**, **SYNC**, **PAUSE**, **SAVE** and **AD SKIP** (tuner only, section 9.4), the format, the counter (**TRK** track number and length), the recognised title, the signal monitor and a status line (last saved file, **SAVED** count); below it the **SOURCE** selection |
| Right | Two analog VU meters (**LEVEL**), below them the format keys **MP3**, **FLAC**, **AAC** and **OGG** |
| Bottom | **SPLIT AT PAUSES**, **SPLIT ON NEW TITLE**, **AUTO TAGS** and the folder (**SAVE TO**) |

The recorder belongs to the player: it keeps running when you close the cassette window, and the player window grows by the recorder while it is on. Switch it off with its power key ⏻ or **RECORDER** again; a running recording is stopped and the last track saved first.

### 8.1 Recording

1. Start playback in the other application.
2. Choose the **SOURCE**: the window of that application. A **♪** marks applications that are playing sound right now; **AF.TAPEDECK Tuner** records the built-in radio (section 9.4). **All system sound** records everything you hear. The VU meters and the signal monitor show the level as soon as a source is chosen – before you record.
3. Choose the **FORMAT** (**MP3**, **FLAC**, **AAC** or **OGG**) and the folder under **SAVE TO** (**CHANGE …**; **OPEN** shows the folder in Explorer). The default is `Music\AF.TapeDeck Recorder`.
4. Press **REC** on the recorder. The **SYNC** lamp flashes until sound arrives; then the first track starts, the reels turn and the counter shows the track number (**TRK**) and its length.
5. **■** stops the recording and saves the current track.

Each finished track is converted in the background (lamp **SAVE**) and added to the end of the cassette – without starting playback, so the player does not end up in the recording. The status line names the last saved file and counts the tracks.

### 8.2 Splitting into songs

| Key | Effect |
|---|---|
| **SPLIT AT PAUSES** | After **2 seconds of silence** the track ends (without the silence); the next one starts with the next sound. Shorter pauses stay inside the song. |
| **SPLIT ON NEW TITLE** | A new track starts as soon as the source shows a new title – also for songs without a pause between them. |
| **❚❚** (pause key) | Ends the current track and pauses (lamp **PAUSE**). Press it again: the next track starts with the next sound. Use it when automatic splitting is off – or to leave out an advert. |

The beginning of a song is kept even if it fades in: the recorder also stores the quarter of a second before the sound starts. Tracks shorter than 3 seconds (clicks, short notification sounds) are discarded. Dashed lines in the signal monitor mark where tracks begin and end.

### 8.3 Track names

The recorder reads the current title from the source – first via the media controls of Windows (as shown in the Windows volume pop-up; Spotify, browsers, Apple Music and many other players provide artist and title there), otherwise from the window title (e.g. `Artist - Title - YouTube`). The display shows the recognised title. The file is then named `Artist - Title.mp3`, and the title and artist are written to the tags.

If no title can be found, the tracks are numbered: `Titel001_03_45.mp3` = track 1, 3 minutes 45 seconds. The numbering continues with the next free number in the folder. If a window keeps showing the same text for several tracks (e.g. only the name of a radio station), the numbered names are used as well. Files are never overwritten – a duplicate name gets ` (2)`.

### 8.4 Tags: album, year and cover

With **AUTO TAGS** switched on (default), each recorded track also gets **album, album artist, year, track number, genre and the cover**:

1. First from the source application itself – many players report the album and the cover to Windows (Spotify, for example). Since some players update the cover only a moment after the title, the recorder keeps reading it for the first seconds of each song; a cover still showing the previous album is discarded.
2. Missing details come from the free music database **MusicBrainz** (the same source as for audio CDs), the cover from the **Cover Art Archive**. The recorder looks for the original release: an official album rather than a compilation or live album, so album, year and track number match the original. Additions such as "(feat. …)" or "- Remastered 2011" are ignored for the search, and the length has to match.

The search needs a recognised **artist and title**; numbered tracks (`Titel001_…`) get no tags. It runs in the background while the track is converted; without an internet connection the track is saved without the extra tags. The status line shows what was found, e.g. `Saved: a-ha - Take On Me.mp3  (Hunting High and Low · 1985 · cover)`.

> For the online search, artist and title are sent to MusicBrainz. Switch **AUTO TAGS** off if you do not want that – then only the details reported by the application itself are added.

**Good to know:**

* Recording a **single application** needs **Windows 11** (the built-in tuner is always recorded on its own). On Windows 10 the recorder always records the whole system sound (a note says so); the titles are still read from the chosen window. Mute other applications and AF.TAPEDECK itself while recording.
* The volume of the source application does not matter for the recording level in Windows 11 – the level comes straight from the application. 0 VU on the meters corresponds to −12 dBFS; the red **PEAK** LED lights when the signal reaches full scale.
* If the source application is closed during a recording, the recorder stops and saves the last track.
* Switching the recorder off or closing the player stops a running recording; the recorder stays visible (lamp **SAVE**) until the last tracks are saved.
* If a track cannot be converted, it is kept as a `.wav` file in the folder and a message says so.
* If AF.TAPEDECK was ended unexpectedly during a recording, the unfinished track is recovered as `Recovered recording ….wav` in the folder the next time you switch on the recorder.
* Very long recordings without splitting are continued seamlessly in a new file every 3 hours.

> **Please respect copyright.** Recordings of streaming services are usually only allowed for private use – check the terms of the service.

---

## 9. The radio tuner (internet radio)

Press **TUNER** on the player to switch on the radio tuner. It stands as another device in the rack below the player – above the recorder, if that is switched on – and receives thousands of internet radio stations from all over the world.

The sound runs through the player like an amplifier with an input selector: **VOLUME**, **EQUALIZER** and **AUTO LEVEL** apply to the radio too, and the spectrum or VU meter shows the radio sound. Meanwhile the player's display shows **TUNER**, the current song and **LIVE** instead of the playing time; the cassette stands still. **▶** on the player switches back to the cassette – it continues where you switched to the radio. **■** on the player switches the radio off.

| Area | Content |
| --- | --- |
| Top left | Power key (⏻) – switches the tuner off |
| Left | The meters **SIGNAL** (fill level of the receive buffer) and **TUNING** (swings while connecting, stands in the middle as soon as the station is received); below them **SEARCH …** and **MEMORY** |
| Middle | LED display with the lamps **● LIVE**, **STEREO**, **BUFFER**, **MEMORY** and **● REC**, the preset (e.g. **P3**), station name, current song as well as genre, format and country (the spectrum or VU meter is shown in the player's display); below it the **station dial** |
| Right | **TUNING** knob with channel display (e.g. `CH 03/16`), below it **REC** (record the radio) |
| Bottom | The presets **1–16** in two rows, with the names of the stored stations; on the left below **PRESET** the **LIST …** key (preset list) |

### 9.1 Finding and listening to stations

1. **SEARCH …** opens the station search. Enter a station name, a city or a genre (e.g. `jazz`, `Hamburg`, `80s`) and press **SEARCH** (or Enter).
2. The results appear in an LED display, the most popular first, each with genre, country and format.
3. A double-click (or **TUNE IN**) tunes in the station. After one or two seconds of buffering (lamp **BUFFER**), **● LIVE** lights up and the sound starts.

The search stays open as long as you like – so you can browse through the stations at leisure.

### 9.2 Presets

- **Store:** listen to a station, press **MEMORY** (the lamp flashes), then a preset key **1–16**. The name appears below the key. A station is only ever stored on one key; an occupied preset is overwritten. Press **MEMORY** again to cancel.
- **Listen:** press a preset key – its LED is lit while the station is playing.
- **Changing the order:** **LIST …** below **PRESET** opens the preset list with all 16 presets. Drag a station to another place – a red line shows where it will land; the stations in between move along, empty places move too. A double-click (or **TUNE IN**) plays a station. The new order is saved right away.
- **TUNING knob:** steps through presets 1–16; the tuner switches as soon as the knob stands still.
- The presets and the last station are kept. When switched on, the tuner plays the last station right away.

### 9.3 The station dial

Instead of frequencies, the dial carries genre ranges: **POP**, **ROCK**, **NEWS · TALK**, **JAZZ · SOUL**, **CLASSICAL**, **ELECTRONIC** and **ALTERNATIVE**. The dots are your stored stations; the red pointer moves to the station you are listening to. The placement follows the station's tags; stations without a matching tag stand at ALTERNATIVE.

### 9.4 Recording the radio

**REC** on the tuner switches on the recorder and starts recording the radio right away; the LED in the key and the **● REC** lamp in the display light up. Press it again to stop; the current track is saved. You can set up the same by hand in the recorder: source **AF.TAPEDECK Tuner**, then **● REC**.

- The sound is recorded directly from the tuner – independent of **VOLUME**, **EQUALIZER** and **AUTO LEVEL**, and even on Windows 10 only the radio, without other sounds of the PC.
- **Track names** come from the station. With **SPLIT ON NEW TITLE** every song becomes its own file, named after artist and title; with **AUTO TAGS** album, year and cover are added (section 8.4). The tuner assigns every title change to exactly the point in the sound where it can be heard; how well that matches the song depends on how punctually the station announces the title.
- **Ads are left out:** the recorder recognises advertising and station jingles by the information the station sends and does not record them – the **AD SKIP** lamp is lit and the display shows `ADVERTISING – NOT RECORDED`. The song before is finished; the next one starts as soon as music plays again. Counted as advertising is what the station itself marks as an ad (e.g. the ad servers of large stations), what carries a title like “Werbung”, “Advertisement”, “Commercial break”, “Promo” or “Jingle”, and what only shows the station's name (e.g. “Radio Hamburg” or “1LIVE – Mehr Musik”). Ads cannot be recognised reliably by the sound itself; if a station keeps sending the last song title during the ads, they stay in the recording – but then they usually fall below the minimum length.
- **Minimum length one minute:** pieces from the tuner shorter than 60 seconds are not saved (jingles, weather, traffic, songs cut off at the start). The status line reports what was left out. Other sources are not affected.
- Stations without song information are recorded too; the files are then named `Titel001_…`, and **SPLIT AT PAUSES** or the pause key separate the songs. Ads cannot be recognised then.
- If you change the station while recording, the recording continues. If the cassette on the player takes over, the recording pauses until the radio plays again.

> **Please respect copyright.** Recordings of radio broadcasts are usually permitted for private use only.

**Good to know:**

- The tuner needs an internet connection. The station list comes from the free database [radio-browser.info](https://www.radio-browser.info); only your search term is sent there. While you listen, AF.TAPEDECK connects directly to the station's server.
- The current song is supplied by the stations themselves; not every station sends it. It appears as soon as the new song can be heard.
- If the connection drops briefly, the tuner reconnects by itself; the buffer bridges short gaps. If a station cannot be reached, **NO SIGNAL** appears with a message, and the player returns to the cassette.
- If you choose a track on the player (double-click, music calendar, ⏮/⏭), the cassette takes over; the tuner goes on standby.
- The sound is decoded by ffmpeg, which is installed with AF.TAPEDECK – MP3, AAC, Ogg Vorbis, Opus and HLS streams.
- Switch the tuner off with its power key ⏻ or **TUNER** again. If the radio is playing, the player returns to the cassette.

## 10. Display settings

* **LED colour:** the three dots in the display select red, green or blue. The colour applies to the display, the knobs, the level display and the LEDs in the keys at once.
* **Level display:** `SPEC` shows the spectrum analyzer with 20 frequency bands; `VU` shows the VU meter with separate bars for the left (`L`) and right (`R`) channel. The uppermost segments of the VU meter correspond to the red zone of a classic VU meter; a bright mark shows the most recent peak.

Both settings are saved and restored the next time the player starts.

---

## 11. Files and storage locations

| File | Location | Content |
|---|---|---|
| Mixtape shelf | `%AppData%\AF.TapeDeck\mixtapes.json` | Paths of all mixtapes and tapes on the shelf |
| Radio tuner | `%AppData%\AF.TapeDeck\radio.json` | Presets 1–16 and the last station |
| Error log | `%LocalAppData%\AF.TapeDeck\error.log` | Unexpected errors (for troubleshooting) |
| Display settings | `%AppData%\AF.TapeDeck\display.json` | LED colour, level display, recorder settings (source, format, folder, splitting) and the position of the strip in strip mode |
| Resume | `%AppData%\AF.TapeDeck\session.json` | Last cassette, track, tape position and sound settings |
| CD information | `%AppData%\AF.TapeDeck\cdinfo.json` | Artist, album and track titles of audio CDs (found or entered by hand) |
| Recorded tapes | `%AppData%\Music` (default) | Your `.tape` files |
| Recorder tracks | `Music\AF.TapeDeck Recorder` (default) | Tracks recorded from other applications |

`%AppData%` usually means `C:\Users\<name>\AppData\Roaming`. Deleting `display.json` resets the display settings; deleting `mixtapes.json` empties the shelf (the mixtape and tape files themselves are kept).

If you used the predecessor *Simple Audio Player*, your shelf and display settings are taken over automatically the first time AF.TAPEDECK starts. Tapes and mixtapes created with it can still be opened.

---

## 12. Troubleshooting

| Problem | Solution |
|---|---|
| A file is ignored when dragged in | Only MP3, FLAC, AAC/M4A and Ogg Vorbis are supported. `.ogg` files with Opus audio cannot be played. |
| "… could not be played" | The file is damaged or uses an unsupported variant of the format. The other tracks keep playing. |
| A mixtape loads with missing tracks | The music files were moved or deleted. Move them back, or put the cassette together again and save it. |
| A shelf entry has disappeared | The file was deleted or moved. Drag it onto the shelf again from its new location. |
| The REC lamp only flashes | The recording was already complete – see section 7. |
| The recorder shows no level | Start playback in the source application and check the selected window (**⟳** reads the list again). Some applications only produce sound while they are in the foreground or not muted. |
| Recorded tracks are named `Titel001_…` | The source provides no title – see section 8.3. |
| The recording contains other sounds | On Windows 10 the whole system sound is recorded – mute other applications (section 8). |
| The tuner shows **NO SIGNAL** | The station cannot be reached right now or has changed its address. Try again later, or find the station again with **SEARCH …** and store it once more. |
| The station search reports that the database cannot be reached | Check the internet connection. radio-browser.info is occasionally overloaded for a short time – simply search again later. |
| No song title in the tuner display | The station does not send song information. |
| “ffmpeg was not found” | Reinstall AF.TAPEDECK – ffmpeg is part of the setup. |
| The player is no longer visible | In strip mode the rack is hidden: **⤢** on the strip or Ctrl+M brings it back. Otherwise click its icon in the taskbar. If it has been moved off the screen, quit it with Alt+F4 (after clicking the taskbar icon) and start it again – it always opens in the centre of the screen. |

---

## Quick reference

| Action | Mouse / keyboard |
|---|---|
| Move the player | Drag a free area of the front panel |
| Quit | Power key ⏻ or Alt+F4 |
| Turn a knob | Hold and drag up/down, or mouse wheel |
| Open the cassette window | **⏏** (EJECT) or click the cassette compartment |
| Show/hide the shelf | **MIXTAPES** |
| Play a track | Double-click it in the cassette window |
| Remove a track | Drag it onto the bin on the inlay card |
| Reorder tracks | Drag them in the cassette window |
| Play a mixtape | Click its spine on the shelf |
| Remove from the shelf | Drag the cassette onto the bin |
| Record a tape | Cassette window → **Save mixtape …** → type *Tape with tracks* |
| Cancel a recording | **■ Stop recording** in the cassette window |
| Record another application | **RECORDER** → choose source → **REC** on the recorder |
| End a song / start a new one | Pause key **❚❚** in the recorder |
| Listen to the radio | **TUNER** → **SEARCH …** → double-click a station |
| Store a station | **MEMORY** → preset key **1–16** |
| Reorder the presets | **LIST …** below **PRESET** → drag stations in the list |
| Record the radio | **REC** on the tuner (press again to stop) |
| Back to the cassette | **▶** on the player |
| Strip mode on/off | **STRIP MODE** or **⤢**, or Ctrl+M |
