using NAudio.Vorbis;
using NAudio.Wave;

namespace AF.TapeDeck.Core.Songs;

/// <summary>
/// Ogg-Vorbis-Titel; dekodiert über NAudio.Vorbis (Datei bzw. Speicherstrom).
/// </summary>
/// <param name="filePath">Pfad zur OGG-Datei (bei Paket-Titeln virtuell).</param>
/// <param name="content">Inhaltsquelle im Speicher oder <c>null</c>.</param>
public sealed class SongOgg(string filePath, SongContent? content = null) : Song(filePath, content)
{
    /// <inheritdoc/>
    public override string FormatName => "Ogg Vorbis";

    /// <inheritdoc/>
    public override WaveStream CreateReader() =>
        IsPackaged ? new VorbisWaveReader(OpenContentStream(), closeOnDispose: true) : new VorbisWaveReader(FilePath);
}
