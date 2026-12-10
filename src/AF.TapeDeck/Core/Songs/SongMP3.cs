using System.Runtime.InteropServices;
using NAudio.Wave;

namespace AF.TapeDeck.Core.Songs;

/// <summary>
/// MP3-Titel; dekodiert über die Windows Media Foundation – Dateien direkt,
/// Paket-Titel aus dem Speicher. Damit verhalten sich MP3s aus einem Tape
/// genauso tolerant wie lokale Dateien.
/// </summary>
/// <param name="filePath">Pfad zur MP3-Datei (bei Paket-Titeln virtuell).</param>
/// <param name="content">Inhaltsquelle im Speicher oder <c>null</c>.</param>
public sealed class SongMP3(string filePath, SongContent? content = null) : Song(filePath, content)
{
    /// <inheritdoc/>
    public override string FormatName => "MP3";

    /// <summary>
    /// Öffnet den Decoder. Paket-Titel laufen über die Media Foundation, denn
    /// NAudios Mp3FileReader bricht bei MP3s mit wechselnder Abtastrate ab
    /// ("does not support sample rate changes") – etwa bei zusammengesetzten
    /// Dateien oder scheinbaren Frames in eingebetteten Daten (Cover,
    /// APE-Tags). Nur wenn die Media Foundation den Datenstrom nicht erkennt,
    /// dient der Mp3FileReader als Rückfall.
    /// </summary>
    /// <returns>Der geöffnete Decoder.</returns>
    public override WaveStream CreateReader()
    {
        if (!IsPackaged)
        {
            return new MediaFoundationReader(FilePath);
        }

        Stream contentStream = OpenContentStream();
        try
        {
            return new StreamMediaFoundationReader(contentStream);
        }
        catch (COMException)
        {
            // Datenstrom nicht als MP3 erkannt: mit NAudios eigenem MP3-Decoder versuchen
            contentStream.Dispose();
            return new Mp3FileReader(OpenContentStream());
        }
    }
}
