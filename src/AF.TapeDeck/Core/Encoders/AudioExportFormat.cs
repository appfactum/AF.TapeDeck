namespace AF.TapeDeck.Core.Encoders;

/// <summary>
/// Format, in das Titel einer Audio-CD beim Aufnehmen umgewandelt werden.
/// </summary>
public enum AudioExportFormat
{
    /// <summary>AAC (*.m4a, 192 kbit/s) – klein, sehr gute Qualität (Windows-Encoder).</summary>
    Aac,

    /// <summary>MP3 (*.mp3, 320 kbit/s) – läuft überall (Windows-Encoder).</summary>
    Mp3,

    /// <summary>FLAC (*.flac) – verlustfrei, etwa halb so groß wie die CD.</summary>
    Flac,

    /// <summary>Ogg Vorbis (*.ogg, Qualität 6 ≈ 190 kbit/s) – freies Format.</summary>
    OggVorbis
}

/// <summary>
/// Angaben zu den Exportformaten (Erweiterung, Anzeigename, Beschreibung).
/// </summary>
public static class AudioExportFormats
{
    /// <summary>
    /// Dateierweiterung mit Punkt.
    /// </summary>
    /// <param name="format">Format.</param>
    /// <returns>Z. B. ".flac".</returns>
    /// <example><c>AudioExportFormat.Flac.GetExtension()</c> liefert ".flac".</example>
    public static string GetExtension(this AudioExportFormat format) => format switch
    {
        AudioExportFormat.Mp3 => ".mp3",
        AudioExportFormat.Flac => ".flac",
        AudioExportFormat.OggVorbis => ".ogg",
        _ => ".m4a"
    };

    /// <summary>
    /// Kurzer Anzeigename.
    /// </summary>
    /// <param name="format">Format.</param>
    /// <returns>Z. B. "FLAC".</returns>
    public static string GetDisplayName(this AudioExportFormat format) => format switch
    {
        AudioExportFormat.Mp3 => "MP3",
        AudioExportFormat.Flac => "FLAC",
        AudioExportFormat.OggVorbis => "Ogg Vorbis",
        _ => "AAC"
    };

    /// <summary>
    /// Beschreibung für die Auswahl im Dialog.
    /// </summary>
    /// <param name="format">Format.</param>
    /// <returns>Kurzbeschreibung mit Qualität und Größe.</returns>
    public static string GetDescription(this AudioExportFormat format) => format switch
    {
        AudioExportFormat.Mp3 => "MP3, 320 kbit/s – plays everywhere, about 2.4 MB per minute.",
        AudioExportFormat.Flac => "FLAC – lossless, exactly like the CD, about 5–6 MB per minute.",
        AudioExportFormat.OggVorbis => "Ogg Vorbis, about 190 kbit/s – free format, about 1.4 MB per minute.",
        _ => "AAC, 192 kbit/s – small and very good quality, about 1.4 MB per minute."
    };
}
