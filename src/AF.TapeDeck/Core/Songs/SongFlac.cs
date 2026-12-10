using NAudio.Wave;

namespace AF.TapeDeck.Core.Songs;

/// <summary>
/// FLAC-Titel; dekodiert über die Windows Media Foundation (Datei bzw. Speicherstrom).
/// </summary>
/// <param name="filePath">Pfad zur FLAC-Datei (bei Paket-Titeln virtuell).</param>
/// <param name="content">Inhaltsquelle im Speicher oder <c>null</c>.</param>
public sealed class SongFlac(string filePath, SongContent? content = null) : Song(filePath, content)
{
    /// <inheritdoc/>
    public override string FormatName => "FLAC";

    /// <inheritdoc/>
    public override WaveStream CreateReader() =>
        IsPackaged ? new StreamMediaFoundationReader(OpenContentStream()) : new MediaFoundationReader(FilePath);
}
