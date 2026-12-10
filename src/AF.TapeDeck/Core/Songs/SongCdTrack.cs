using AF.TapeDeck.Core.AudioCd;
using NAudio.Wave;

namespace AF.TapeDeck.Core.Songs;

/// <summary>
/// Titel einer Audio-CD, adressiert über seine *.cda-Datei (z. B.
/// "D:\Track03.cda"). Die Audiodaten werden beim Abspielen direkt vom
/// Laufwerk gelesen (<see cref="CdAudioTrackReader"/>). Als Metadaten dienen
/// Titelname, Interpret und Album aus dem Internet (<see cref="AudioCdCatalog"/>,
/// sobald bekannt), sonst "Track NN" und der Name der CD – jeweils mit der
/// Laufzeit aus dem Inhaltsverzeichnis.
/// </summary>
/// <param name="filePath">Pfad der *.cda-Datei.</param>
/// <param name="content">Nicht verwendet (CD-Titel liegen nie in einem Tape).</param>
public sealed class SongCdTrack(string filePath, SongContent? content = null) : Song(filePath, content)
{
    /// <inheritdoc/>
    public override string FormatName => "CD audio";

    /// <summary>
    /// Öffnet den Titel auf der CD.
    /// </summary>
    /// <returns>PCM-Datenstrom direkt vom Laufwerk.</returns>
    public override WaveStream CreateReader() => new CdAudioTrackReader(CdaFile.Read(FilePath));

    /// <summary>
    /// Internet- bzw. CD-Text-Angaben der CD, sofern bekannt (z. B. für Tags
    /// beim Umwandeln: Album-Interpret, Jahr), sonst <c>null</c>.
    /// </summary>
    public AudioCdMetadata? DiscMetadata
    {
        get
        {
            try
            {
                return AudioCdCatalog.TryGet(CdaFile.Read(FilePath), out AudioCdMetadata disc, out _) ? disc : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Audio-CDs haben kein eingebettetes Cover.
    /// </summary>
    /// <returns>Immer <c>null</c>.</returns>
    public override byte[]? LoadAlbumArt() => null;

    /// <summary>
    /// Übernimmt die Internet-Angaben der CD für diesen Titel (sofern er dazugehört).
    /// </summary>
    /// <param name="disc">Angaben zur CD.</param>
    /// <param name="toc">Inhaltsverzeichnis der CD.</param>
    /// <returns>True, wenn die Angaben übernommen wurden.</returns>
    public bool ApplyCdMetadata(AudioCdMetadata disc, DiscToc toc)
    {
        try
        {
            CdaFile track = CdaFile.Read(FilePath);
            if (!toc.Matches(track) || disc.FindTrack(track.TrackNumber) is not { } trackMetadata)
            {
                return false;
            }

            ReplaceMetadata(createMetadata(disc, trackMetadata, track));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>
    /// Liefert die Internet-Angaben (falls die CD schon bekannt ist), sonst
    /// "Track NN" und den Namen der CD – jeweils mit Laufzeit (ohne TagLib).
    /// </summary>
    /// <returns>Die Metadaten; bei Lesefehlern leer.</returns>
    protected override SongMetadata ReadMetadata()
    {
        try
        {
            CdaFile track = CdaFile.Read(FilePath);
            if (AudioCdCatalog.TryGet(track, out AudioCdMetadata disc, out CdTrackMetadata trackMetadata))
            {
                return createMetadata(disc, trackMetadata, track);
            }

            string? label = new DriveInfo(track.DriveRoot).VolumeLabel;
            return new SongMetadata($"Track {track.TrackNumber:00}", string.IsNullOrWhiteSpace(label) ? null : label.Trim(), null, track.Duration);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return SongMetadata.Empty;
        }
    }

    /// <summary>
    /// Baut die Metadaten eines Titels aus den Internet-Angaben.
    /// </summary>
    /// <param name="disc">Angaben zur CD.</param>
    /// <param name="trackMetadata">Angaben zum Titel.</param>
    /// <param name="track">Lage des Titels (für die Laufzeit).</param>
    /// <returns>Titel, Album, Interpret und Laufzeit.</returns>
    private static SongMetadata createMetadata(AudioCdMetadata disc, CdTrackMetadata trackMetadata, CdaFile track) =>
        new(trackMetadata.Title, disc.Album, trackMetadata.Artist ?? disc.Artist, track.Duration);
}
