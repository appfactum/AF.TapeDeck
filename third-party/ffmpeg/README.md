# ffmpeg für AF.TAPEDECK

Hier gehört **`ffmpeg.exe`** (Windows x64) hin. Sie wird

- bei jedem Build neben `AF.TapeDeck.exe` in die Build-Ausgabe kopiert und
- beim Release-Build in das Setup aufgenommen (Installation nach `{app}\ffmpeg.exe`).

Fehlt die Datei, bricht der Release-Build mit `AFSETUP003` ab. Debug-Builds laufen ohne sie.

```
third-party/ffmpeg/
├─ ffmpeg.exe        (selbst ablegen – nicht im Paket enthalten)
├─ LICENSE*.txt      (empfohlen: Lizenztext des verwendeten Builds)
└─ README.md
```

## Bezugsquelle und Lizenz

Fertige Windows-Builds verlinkt <https://ffmpeg.org/download.html#build-windows> (z. B. gyan.dev oder BtbN). Für die Weitergabe im Setup gilt die Lizenz des **jeweiligen Builds**:

- **LGPL-Builds** (ohne GPL-Komponenten) sind für die Weitergabe zusammen mit eigener Software am einfachsten.
- **GPL-Builds** (meist „full“/„essentials“) dürfen nur unter den Bedingungen der GPL weitergegeben werden – dazu gehören der Lizenztext und das Angebot des Quellcodes von ffmpeg.

Dateien `LICENSE*` aus diesem Ordner installiert das Setup automatisch nach `{app}\licenses\ffmpeg\`. Bitte den Lizenztext des verwendeten Builds hier ablegen.
