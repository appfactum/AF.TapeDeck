using System.Globalization;
using System.Text;
using AF.TapeDeck.Core.Songs;

namespace AF.TapeDeck.Core.Playlists;

/// <summary>
/// Liest und schreibt Playlists im M3U-Format (*.m3u, *.m3u8) – das
/// verbreitete Austauschformat von Winamp, VLC, foobar2000, Windows Media
/// Player und vielen Musik-Apps.
/// <list type="bullet">
/// <item><b>Laden:</b> einfache und erweiterte M3U (#EXTM3U, #EXTINF, #PLAYLIST).
/// Relative Pfade beziehen sich auf den Ordner der Playlist; absolute Pfade,
/// UNC-Pfade und file://-URIs werden unterstützt. Internet-Streams (http …)
/// und nicht vorhandene Dateien werden übersprungen und gezählt.</item>
/// <item><b>Kodierung:</b> *.m3u8 ist UTF-8. Bei *.m3u entscheidet ein BOM; ohne
/// BOM wird gültiges UTF-8 als solches gelesen, sonst die ANSI-Codepage von
/// Windows (z. B. Windows-1252) angenommen.</item>
/// <item><b>Speichern:</b> erweiterte M3U mit Laufzeit und "Interpret - Titel"
/// (nur bereits geladene Metadaten, kein Tag-Lesen), Pfade relativ zur
/// Playlist. *.m3u8 wird als UTF-8 ohne BOM geschrieben, *.m3u in der
/// ANSI-Codepage – lässt sich ein Pfad darin nicht darstellen, als UTF-8 mit BOM.</item>
/// </list>
/// </summary>
/// <example>
/// <code>
/// await M3uPlaylistFile.SaveAsync(player.Playlist, @"D:\Musik\Party.m3u8");
/// MixtapeContent content = await M3uPlaylistFile.LoadAsync(@"D:\Musik\Party.m3u8");
/// player.Enqueue(content.FilePaths);
/// </code>
/// </example>
public static class M3uPlaylistFile
{
    /// <summary>Erweiterung für M3U in der ANSI-Codepage (klassisch).</summary>
    public const string Extension = ".m3u";

    /// <summary>Erweiterung für M3U in UTF-8.</summary>
    public const string Utf8Extension = ".m3u8";

    /// <summary>Kopfzeile erweiterter M3U-Dateien.</summary>
    private const string HeaderTag = "#EXTM3U";

    /// <summary>Titelzeile mit Laufzeit und Anzeigename.</summary>
    private const string TrackInfoTag = "#EXTINF:";

    /// <summary>Name der Playlist (erweiterte M3U).</summary>
    private const string PlaylistNameTag = "#PLAYLIST:";

    /// <summary>UTF-8 ohne BOM, das bei ungültigen Bytes eine Ausnahme auslöst (zur Erkennung).</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>UTF-8 ohne BOM zum Schreiben von *.m3u8.</summary>
    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>ANSI-Codepage von Windows für *.m3u (einmalig ermittelt).</summary>
    private static readonly Lazy<Encoding> AnsiEncoding = new(createAnsiEncoding);

    /// <summary>
    /// Prüft anhand der Erweiterung, ob es sich um eine M3U-Playlist handelt.
    /// </summary>
    /// <param name="filePath">Zu prüfender Pfad.</param>
    /// <returns>True bei *.m3u und *.m3u8.</returns>
    public static bool IsM3u(string filePath)
    {
        ReadOnlySpan<char> extension = Path.GetExtension(filePath.AsSpan());
        return extension.Equals(Extension, StringComparison.OrdinalIgnoreCase)
            || extension.Equals(Utf8Extension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Speichert die Playlist als erweiterte M3U. Geschrieben wird zunächst in
    /// eine temporäre Datei, die erst nach Erfolg die Zieldatei ersetzt.
    /// </summary>
    /// <param name="playlist">Zu speichernde Playlist.</param>
    /// <param name="filePath">Zieldatei (*.m3u oder *.m3u8).</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Task des Speichervorgangs.</returns>
    /// <exception cref="InvalidOperationException">Die Kassette enthält Titel aus einem Tape.</exception>
    public static async Task SaveAsync(Playlist playlist, string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(playlist);
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        // Titel aus einem Tape liegen nicht als Datei vor – eine Liste könnte sie nicht referenzieren
        if (playlist.Songs.Any(static song => song.IsPackaged))
        {
            throw new InvalidOperationException(
                "The cassette contains tracks from a tape. They cannot be saved as an M3U playlist – please record a tape instead.");
        }

        string fullPath = Path.GetFullPath(filePath);
        string baseDirectory = Path.GetDirectoryName(fullPath) ?? string.Empty;

        // Momentaufnahme vor dem ersten await (die Playlist ist nicht threadsicher)
        string text = buildText(playlist, Path.GetFileNameWithoutExtension(fullPath), baseDirectory);
        byte[] bytes = encode(text, isUtf8File: Path.GetExtension(fullPath).Equals(Utf8Extension, StringComparison.OrdinalIgnoreCase));

        string temporaryPath = fullPath + ".tmp";
        await File.WriteAllBytesAsync(temporaryPath, bytes, cancellationToken).ConfigureAwait(false);
        File.Move(temporaryPath, fullPath, overwrite: true);
    }

    /// <summary>
    /// Lädt eine M3U-Playlist und löst die Titelpfade auf.
    /// </summary>
    /// <param name="filePath">M3U-Datei.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Name, gefundene Titel-/Ordnerpfade und Anzahl übersprungener Einträge.</returns>
    public static async Task<MixtapeContent> LoadAsync(string filePath, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        string fullPath = Path.GetFullPath(filePath);
        byte[] bytes = await File.ReadAllBytesAsync(fullPath, cancellationToken).ConfigureAwait(false);
        string text = decode(bytes, isUtf8File: Path.GetExtension(fullPath).Equals(Utf8Extension, StringComparison.OrdinalIgnoreCase));

        string baseDirectory = Path.GetDirectoryName(fullPath) ?? string.Empty;
        string? name = null;
        var filePaths = new List<string>();
        int missingCount = 0;

        foreach (ReadOnlySpan<char> rawLine in text.AsSpan().EnumerateLines())
        {
            ReadOnlySpan<char> line = rawLine.Trim();
            if (line.IsEmpty)
            {
                continue;
            }

            if (line[0] == '#')
            {
                // Nur der Playlist-Name wird ausgewertet; #EXTINF und andere Tags sind Zusatzinfos
                if (line.StartsWith(PlaylistNameTag, StringComparison.OrdinalIgnoreCase))
                {
                    ReadOnlySpan<char> value = line[PlaylistNameTag.Length..].Trim();
                    if (!value.IsEmpty)
                    {
                        name = value.ToString();
                    }
                }

                continue;
            }

            string? resolvedPath = resolveEntry(line.ToString(), baseDirectory);
            if (resolvedPath is not null && (File.Exists(resolvedPath) || Directory.Exists(resolvedPath)))
            {
                filePaths.Add(resolvedPath);
            }
            else
            {
                missingCount++;
            }
        }

        return new MixtapeContent(name ?? Path.GetFileNameWithoutExtension(fullPath), filePaths, missingCount);
    }

    /// <summary>
    /// Erzeugt den Dateiinhalt (erweiterte M3U, Zeilenende CRLF).
    /// </summary>
    /// <param name="playlist">Playlist.</param>
    /// <param name="name">Name der Playlist.</param>
    /// <param name="baseDirectory">Ordner der Playlist (Bezug der relativen Pfade).</param>
    /// <returns>Text der Datei.</returns>
    private static string buildText(Playlist playlist, string name, string baseDirectory)
    {
        var builder = new StringBuilder(64 + playlist.Count * 128);
        builder.Append(HeaderTag).Append("\r\n");
        builder.Append(PlaylistNameTag).Append(name).Append("\r\n");

        foreach (Song song in playlist.Songs)
        {
            // Nur bereits geladene Metadaten verwenden – kein Tag-Lesen beim Speichern
            SongMetadata? metadata = song.IsMetadataLoaded ? song.Metadata : null;
            int seconds = metadata?.Duration is { } duration ? (int)Math.Round(duration.TotalSeconds) : -1;

            builder.Append(TrackInfoTag).Append(seconds.ToString(CultureInfo.InvariantCulture)).Append(',');
            appendDisplayName(builder, song, metadata);
            builder.Append("\r\n");
            builder.Append(Path.GetRelativePath(baseDirectory, song.FilePath)).Append("\r\n");
        }

        return builder.ToString();
    }

    /// <summary>
    /// Hängt "Interpret - Titel" an (ohne Metadaten den Dateinamen). Zeilenumbrüche
    /// in Tags werden durch Leerzeichen ersetzt, damit die Datei gültig bleibt.
    /// </summary>
    /// <param name="builder">Ziel.</param>
    /// <param name="song">Titel.</param>
    /// <param name="metadata">Geladene Metadaten oder <c>null</c>.</param>
    private static void appendDisplayName(StringBuilder builder, Song song, SongMetadata? metadata)
    {
        int start = builder.Length;
        if (metadata is null || string.IsNullOrWhiteSpace(metadata.Title))
        {
            builder.Append(Path.GetFileNameWithoutExtension(song.FilePath));
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(metadata.Artist))
            {
                builder.Append(metadata.Artist).Append(" - ");
            }

            builder.Append(metadata.Title);
        }

        for (int index = start; index < builder.Length; index++)
        {
            if (builder[index] is '\r' or '\n')
            {
                builder[index] = ' ';
            }
        }
    }

    /// <summary>
    /// Wandelt einen Eintrag in einen vollständigen lokalen Pfad um.
    /// </summary>
    /// <param name="entry">Zeile der Playlist (Pfad oder URI).</param>
    /// <param name="baseDirectory">Ordner der Playlist.</param>
    /// <returns>Vollständiger Pfad oder <c>null</c> bei nicht unterstützten Einträgen (z. B. Streams).</returns>
    private static string? resolveEntry(string entry, string baseDirectory)
    {
        try
        {
            if (entry.Contains("://", StringComparison.Ordinal))
            {
                // Nur file://-URIs sind lokale Dateien; http(s) usw. sind Streams
                return Uri.TryCreate(entry, UriKind.Absolute, out Uri? uri) && uri.IsFile ? uri.LocalPath : null;
            }

            // Absolute Pfade bleiben bei Path.Combine erhalten, relative beziehen sich auf die Playlist
            return Path.GetFullPath(Path.Combine(baseDirectory, entry));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // Ungültige Zeichen o. Ä.: Eintrag überspringen
            return null;
        }
    }

    /// <summary>
    /// Dekodiert den Dateiinhalt (BOM, sonst UTF-8 bzw. ANSI, siehe Klassenbeschreibung).
    /// </summary>
    /// <param name="bytes">Dateiinhalt.</param>
    /// <param name="isUtf8File">True bei *.m3u8.</param>
    /// <returns>Text.</returns>
    private static string decode(byte[] bytes, bool isUtf8File)
    {
        ReadOnlySpan<byte> data = bytes;
        switch (data)
        {
            case [0xEF, 0xBB, 0xBF, ..]:
                return Encoding.UTF8.GetString(data[3..]);
            case [0xFF, 0xFE, ..]:
                return Encoding.Unicode.GetString(data[2..]);
            case [0xFE, 0xFF, ..]:
                return Encoding.BigEndianUnicode.GetString(data[2..]);
        }

        if (isUtf8File)
        {
            return Encoding.UTF8.GetString(data);
        }

        try
        {
            return StrictUtf8.GetString(data);
        }
        catch (DecoderFallbackException)
        {
            // Kein gültiges UTF-8: klassische M3U in der ANSI-Codepage
            return AnsiEncoding.Value.GetString(data);
        }
    }

    /// <summary>
    /// Kodiert den Dateiinhalt (siehe Klassenbeschreibung).
    /// </summary>
    /// <param name="text">Text der Datei.</param>
    /// <param name="isUtf8File">True bei *.m3u8.</param>
    /// <returns>Bytes der Datei.</returns>
    private static byte[] encode(string text, bool isUtf8File)
    {
        if (isUtf8File)
        {
            return Utf8WithoutBom.GetBytes(text);
        }

        try
        {
            return AnsiEncoding.Value.GetBytes(text);
        }
        catch (EncoderFallbackException)
        {
            // Zeichen außerhalb der Codepage (z. B. japanische Titel): UTF-8 mit BOM, damit Player es erkennen
            byte[] preamble = Encoding.UTF8.GetPreamble();
            byte[] bytes = new byte[preamble.Length + Utf8WithoutBom.GetByteCount(text)];
            preamble.CopyTo(bytes, 0);
            Utf8WithoutBom.GetBytes(text, 0, text.Length, bytes, preamble.Length);
            return bytes;
        }
    }

    /// <summary>
    /// Liefert die ANSI-Codepage des Systems mit Ausnahme bei nicht darstellbaren Zeichen.
    /// </summary>
    /// <returns>Kodierung, z. B. Windows-1252.</returns>
    private static Encoding createAnsiEncoding()
    {
        // Unter .NET sind die Windows-Codepages erst nach Registrierung verfügbar
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        int codePage = CultureInfo.CurrentCulture.TextInfo.ANSICodePage;
        try
        {
            return Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            return Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
        }
    }
}
