using NAudio.Wave;

namespace AF.TapeDeck.Core.Songs;

/// <summary>
/// AAC-Titel, entweder als roher ADTS-Stream (.aac) oder im MP4-Container
/// (.m4a); dekodiert über die Windows Media Foundation (Datei bzw. Speicherstrom).
/// </summary>
/// <param name="filePath">Pfad zur AAC- bzw. M4A-Datei (bei Paket-Titeln virtuell).</param>
/// <param name="content">Inhaltsquelle im Speicher oder <c>null</c>.</param>
public sealed class SongAac(string filePath, SongContent? content = null) : Song(filePath, content)
{
    /// <summary>True bei rohem ADTS-Stream ohne Container (und damit ohne Tags).</summary>
    private bool isRawStream => Path.GetExtension(FilePath).Equals(".aac", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public override string FormatName => isRawStream ? "AAC (ADTS)" : "AAC (M4A)";

    /// <inheritdoc/>
    public override WaveStream CreateReader() =>
        IsPackaged ? new StreamMediaFoundationReader(OpenContentStream()) : new MediaFoundationReader(FilePath);

    /// <summary>
    /// Rohe ADTS-Streams besitzen kein Tag-Format und damit nie ein Cover.
    /// </summary>
    /// <returns>Bilddaten oder <c>null</c>.</returns>
    public override byte[]? LoadAlbumArt() => isRawStream ? null : base.LoadAlbumArt();
}
