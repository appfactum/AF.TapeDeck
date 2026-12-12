<p align="center">
  <img src="assets/hero.png" alt="AF.TAPEDECK – the cassette player and the stereo cassette recorder stacked like a hi-fi rack" width="100%">
</p>

# AF.TAPEDECK

**AF.TAPEDECK** is a music player for Windows that brings back the feel of a late-80s hi-fi cassette deck. Instead of a sober list window you get a black front panel with a glowing LED display, a spectrum analyzer, real knobs and a cassette whose reels turn while the music plays.

Your playlist *is* the cassette: drag files or whole folders onto the deck, sort the tracks on a handwritten J-card and put finished playlists on the mixtape shelf. Record a mixtape as a single **tape** file – playlist and music in one – and hand it to a friend who plays it in their own AF.TAPEDECK. Audio CDs play and rip like in a real tape deck, a **stereo tuner** brings thousands of internet radio stations into the rack, and the built-in **stereo cassette recorder** tapes any application that is playing, just like taping songs off the radio.

Built with C# 14 / .NET 10 and WPF, with a custom device look throughout.

## Features

### Player
- **Cassette-deck interface** – compact, borderless device with LED display in red, green or blue, 20-band spectrum analyzer or stereo VU meter, CD-style music calendar (track numbers 1–25 and beyond) and animated reels whose tape moves from one reel to the other.
- **Formats:** MP3, FLAC, AAC (`.aac`, `.m4a`) and Ogg Vorbis.
- **Volume and equalizer knobs** with ten sound profiles (Rock, Pop, Funk, Classical, Speech, Schlager, Jazz, Dance, Bass Boost, Neutral).
- **AUTO LEVEL** evens out the loudness of different tracks in real time.
- **RANDOM**, **REPEAT** and **AUTO REVERSE** – combinable; random plays every track once before repeating.
- **Resume** – on the next start the cassette is back at the exact track and position, with all sound settings.
- **Strip mode** – the rack folds into a slim always-on-top strip with mini cassette, title, time and the most important keys; playback, radio and recordings keep running.
- **Single instance** – files opened in Explorer go to the running player.
- Tooltips with a short explanation and tip on every control.

### Cassettes, mixtapes and tapes
- **Cassette window (playlist):** add files and folders (including subfolders) by drag and drop, reorder by dragging, remove via the bin.
- **Mixtapes** (`.mixtape`) store the playlist with paths relative to the file – move the mixtape together with the music, e.g. to a USB stick.
- **Mixtape shelf** below the deck: every mixtape gets its own colour and a length label like a real tape (C-45, C-60, …); one click inserts it and starts playback.
- **Tapes** (`.tape`) contain the playlist **and all music** in one file – lossless copies including tags and covers, recorded in seconds, played straight from memory. Ideal for sharing.
- **M3U / M3U8** playlists load and save, compatible with VLC, Winamp, foobar2000 and others.
- **Find covers** – looks up and embeds the front cover for every music file on the cassette (MusicBrainz and Cover Art Archive), optionally only where a cover is missing.

### Audio CDs
- Inserted audio CDs appear on the shelf and play like any cassette.
- **Track names** from CD-Text, MusicBrainz or – with a contact e-mail – GnuDB; correct them by hand at any time.
- **Rip** a CD as a tape or as single files plus a mixtape list, in **AAC**, **MP3**, **FLAC** or **Ogg Vorbis**, with complete tags.

### Radio tuner
- An **internet radio tuner** as another device in the hi-fi rack – switched on with the **TUNER** key.
- **Station search** in the free [radio-browser.info](https://www.radio-browser.info) database by name, city or genre; the most popular stations first.
- **Sixteen presets** in two rows like a real tuner: **MEMORY**, then a preset key, stores the station; the **TUNING** knob steps through them; a preset list reorders them by drag and drop.
- **Station dial by genre** instead of frequency (Pop, Rock, News · Talk, Jazz · Soul, Classical, Electronic, Alternative) with a red pointer that glides to the station.
- LED display with station, **current song** (ICY metadata), genre and format; discreet **SIGNAL** and **TUNING** meters.
- Plays through the deck like an amplifier's input selector: volume, equalizer and AUTO LEVEL apply; **▶** on the deck returns to the cassette where it left off.
- **Record the radio** with one key: **REC** on the tuner records straight into the recorder – independent of volume and equalizer – and splits songs exactly where the station's title changes; ads and station jingles are left out, pieces under one minute are not saved.
- Decoded by FFmpeg (MP3, AAC, Ogg Vorbis, Opus, HLS) with automatic reconnect and a buffer that bridges short dropouts.

### Recorder
- A **stereo cassette recorder** that sits below the player like a second device in a hi-fi rack – switched on with the **RECORDER** key.
- **Records the sound of any application** – a streaming app, web radio or a video in the browser. On Windows 11 only the chosen application is recorded; on Windows 10 the system sound. The built-in tuner is always recorded directly.
- **Splits into songs** automatically at pauses or when the source shows a new title; the pause key ends a song by hand.
- **Track titles** from the Windows media controls (Spotify, browsers, Apple Music, TIDAL …) or the window title; fallback names like `Titel001_03_45`.
- **AUTO TAGS:** album, album artist, year, track number, genre and cover – from the source application first, missing details from MusicBrainz and the Cover Art Archive.
- **MP3**, **FLAC**, **AAC** or **Ogg Vorbis**; analog VU meters, live waveform, peak LED.
- Recorded tracks are added to the current cassette automatically; unfinished takes are recovered after a crash.

## Screenshots

| Player with VU meter | Cassette window |
|---|---|
| ![Player with green LED display and VU meter](docs/screenshot0.png) | ![Cassette window with handwritten track list](docs/screenshot1.png) |
| **Mixtape shelf** | **Player and recorder in the rack** |
| ![Player with the mixtape shelf below it](docs/screenshot2.png) | ![Player and stereo cassette recorder stacked](docs/screenshot3.png) |
| **Radio tuner with 16 presets** | **Recording the radio: player, tuner and recorder** |
| ![Player with the internet radio tuner below it, playing a station from preset 2](docs/screenshot4.png) | ![Player, tuner and recorder stacked, the recorder taping the radio](docs/screenshot5.png) |

**Strip mode** – the rack folded into a slim always-on-top strip:

![Strip mode: mini cassette, title, track and volume with the transport keys](docs/screenshot6.png)

## Requirements

- Windows 10 version 2004 (build 19041) or later, Windows 11 recommended. Recording a single application needs Windows 11.
- Nothing else: AF.TAPEDECK is **self-contained** – the .NET 10 runtime is included.

## Installation

Run `AF.TapeDeck-Setup-<version>.exe` and follow the wizard.

- No administrator rights needed – AF.TAPEDECK installs for the current user; all users can be chosen in the first dialog.
- English and German.
- `.tape` and `.mixtape` files open with a double click; audio files and M3U playlists appear under **Open with**.
- Uninstall via *Settings → Apps*. Your tapes, mixtapes and settings are kept.

## Documentation

- **User manual:** [English](docs/Manual.en.md) · [Deutsch](docs/Handbuch.de.md) · [PDF (Deutsch)](docs/AF.TapeDeck-Benutzerhandbuch.pdf)
- **Project documentation** (architecture, components, decisions; German): [PDF](docs/AF.TapeDeck-Projektdokumentation.pdf)
- **Packaging** (setup and MSIX in detail; German): [packaging/README.md](packaging/README.md)

## Building from source

Prerequisites: Visual Studio 2026 or the .NET 10 SDK on Windows.

```powershell
git clone https://github.com/appfactum/AF.TapeDeck.git
cd AF.TapeDeck
dotnet build -c Debug
```

Open `AF.TapeDeck.slnx` in Visual Studio to work on the code. Debug builds need nothing else.

### Setup (Inno Setup 7)

The project builds **self-contained** for `win-x64` (the output in `bin\<configuration>\net10.0-windows10.0.19041.0\win-x64` contains the .NET runtime). Every **Release** build – in Visual Studio or with `dotnet build -c Release` – also creates the setup `artifacts\setup\AF.TapeDeck-Setup-<version>.exe`. It needs:

1. **[Inno Setup 7](https://jrsoftware.org/isinfo.php)** and the environment variable **`INNOSETUP_ISCC`** with the path to `ISCC.exe`. The build takes ISCC.exe *only* from this variable and does not search for it:

   ```powershell
   winget install JRSoftware.InnoSetup
   setx INNOSETUP_ISCC "C:\Program Files\Inno Setup 7\ISCC.exe"
   ```

   Restart Visual Studio afterwards – it only reads environment variables at startup.

2. **`third-party\ffmpeg\ffmpeg.exe`** – it is shipped with the setup but not part of the repository. Put a Windows x64 build there, together with its licence text (see [third-party/ffmpeg/README.md](third-party/ffmpeg/README.md)).

Missing prerequisites stop the build with a clear message (`AFSETUP001` variable not set, `AFSETUP002` ISCC.exe not found, `AFSETUP003` ffmpeg.exe missing). Build without a setup: `dotnet build -c Release -p:SkipSetup=true`.

The setup's icon and wizard images are in `packaging/innosetup/Assets` (SVG sources in `Source/`).

### MSIX package (optional)

A self-contained MSIX package for sideloading or the Microsoft Store is built manually with `packaging\Build-Msix.ps1` (Windows SDK required). See [packaging/README.md](packaging/README.md).

## Repository layout

```
AF.TapeDeck.slnx
src/AF.TapeDeck/          WPF application
  Core/                   player logic without WPF (playback, cassette files, audio CD, encoders, radio, recorder, tagging)
  Controls/               custom controls (cassette, knobs, VU meters, spectrum, waveform …)
  ViewModels/             view models
  Infrastructure/         settings, single instance, file handling
  Themes/                 device look (faceplate, keys, LED display)
  *.xaml                  main window (deck), recorder, cassette window and dialogs
docs/                     user manuals, project documentation, screenshots
packaging/                Inno Setup script and assets, MSIX script, manifest and logos
third-party/ffmpeg/       place for ffmpeg.exe (not included)
assets/                   README graphics (hero.png; sources in assets/source)
```

## Privacy

AF.TAPEDECK works offline. Online services are used only for these features:

| Service | Used for | Data sent |
|---|---|---|
| [MusicBrainz](https://musicbrainz.org) | audio CD names, recorder tags, cover search | CD table of contents (disc ID), or artist and title |
| [Cover Art Archive](https://coverartarchive.org) | covers | release ID |
| [GnuDB](https://gnudb.org) | audio CD names – only if you enter a contact e-mail | disc ID and that e-mail |
| [radio-browser.info](https://www.radio-browser.info) | station search of the radio tuner | your search term |
| Radio stations | listening to a station (stream and current song) | a normal connection to the station's server |

Switch off **AUTO TAGS** in the recorder if artist and title should not be sent to MusicBrainz.

## Licence

AF.TAPEDECK is free software under the **GNU General Public License v3.0** – see [LICENSE.txt](LICENSE.txt).

It uses these libraries:

| Library | Licence |
|---|---|
| [NAudio](https://github.com/naudio/NAudio) | MIT |
| [NAudio.Vorbis](https://github.com/naudio/Vorbis) / [NVorbis](https://github.com/NVorbis/NVorbis) | MIT |
| [OggVorbisEncoder](https://github.com/SteveLillis/.NET-Ogg-Vorbis-Encoder) | MIT |
| [TagLib#](https://github.com/mono/taglib-sharp) | LGPL-2.1 |
| [FFmpeg](https://ffmpeg.org) (shipped with the setup, decodes the radio streams) | LGPL-2.1 or GPL, depending on the build |

Please respect copyright: share tapes and recordings only with music you are allowed to share.
