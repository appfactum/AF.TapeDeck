using AF.TapeDeck.Core.Recording;

namespace AF.TapeDeck.Core.Tagging;

/// <summary>
/// Fortschritt der Coversuche.
/// </summary>
/// <param name="Done">Bearbeitete Dateien.</param>
/// <param name="Total">Anzahl der Dateien.</param>
/// <param name="CurrentName">Gerade bearbeiteter Titel ("Interpret - Titel" bzw. Dateiname).</param>
/// <param name="Updated">Bisher mit neuem Cover versehene Dateien.</param>
public sealed record CoverUpdateProgress(int Done, int Total, string CurrentName, int Updated);

/// <summary>
/// Ergebnis der Coversuche.
/// </summary>
/// <param name="Updated">Dateien mit neu geschriebenem Cover.</param>
/// <param name="NotFound">Dateien, für die kein Cover gefunden wurde (oder ohne Interpret/Titel).</param>
/// <param name="Skipped">Übersprungene Dateien (hatten schon ein Cover, kein Tag-Format, gerade in Wiedergabe).</param>
/// <param name="Failed">Dateien, die nicht geschrieben werden konnten (schreibgeschützt, gesperrt).</param>
/// <param name="WasCancelled">True, wenn abgebrochen wurde.</param>
public sealed record CoverUpdateResult(int Updated, int NotFound, int Skipped, int Failed, bool WasCancelled);

/// <summary>
/// Sucht für Musikdateien das Cover neu und schreibt es als Frontcover in die
/// Datei – dieselbe Suche wie beim Recorder: MusicBrainz (mit Interpret,
/// Titel, Länge und – falls in den Tags vorhanden – dem Album, das dann
/// Vorrang hat) und das Cover Art Archive.
/// <list type="bullet">
/// <item>Interpret, Titel, Album und Länge stammen aus den Tags; fehlen
/// Interpret oder Titel, wird der Dateiname "Interpret - Titel" ausgewertet.</item>
/// <item>Titel desselben Albums teilen sich ein Ergebnis: Pro Album wird nur
/// einmal gesucht (MusicBrainz erlaubt eine Anfrage je Sekunde).</item>
/// <item>Andere eingebettete Bilder (z. B. Rückseite) bleiben erhalten; nur das
/// Frontcover wird ersetzt. Ohne Fund bleibt das bisherige Cover unverändert.</item>
/// </list>
/// </summary>
/// <example>
/// <code>
/// var progress = new Progress&lt;CoverUpdateProgress&gt;(state => Console.WriteLine($"{state.Done}/{state.Total} {state.CurrentName}"));
/// CoverUpdateResult result = await CoverArtUpdater.UpdateAsync(paths, onlyMissing: false, skipPath: null, progress, token);
/// Console.WriteLine($"{result.Updated} covers written");
/// </code>
/// </example>
public static class CoverArtUpdater
{
    /// <summary>
    /// Sucht und schreibt die Cover der Reihe nach.
    /// </summary>
    /// <param name="paths">Musikdateien.</param>
    /// <param name="onlyMissing">True: nur Dateien ohne eingebettetes Cover bearbeiten.</param>
    /// <param name="skipPath">Datei, die gerade abgespielt wird und daher nicht geändert werden kann (optional).</param>
    /// <param name="progress">Fortschritt (optional).</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Zusammenfassung.</returns>
    public static async Task<CoverUpdateResult> UpdateAsync(IReadOnlyList<string> paths, bool onlyMissing, string? skipPath,
        IProgress<CoverUpdateProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paths);

        // Ergebnis je Album merken (Interpret|Album → Tags mit Cover oder null)
        var albumResults = new Dictionary<string, TrackTags?>(StringComparer.OrdinalIgnoreCase);
        int updated = 0, notFound = 0, skipped = 0, failed = 0;

        try
        {
            for (int index = 0; index < paths.Count; index++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return new CoverUpdateResult(updated, notFound, skipped, failed, WasCancelled: true);
                }

                string path = paths[index];
                FileDescription? description = await Task.Run(() => describe(path), cancellationToken).ConfigureAwait(false);
                progress?.Report(new CoverUpdateProgress(index, paths.Count, description?.DisplayName ?? Path.GetFileName(path), updated));

                if (description is null || (onlyMissing && description.HasCover)
                    || (skipPath is not null && string.Equals(Path.GetFullPath(path), Path.GetFullPath(skipPath), StringComparison.OrdinalIgnoreCase)))
                {
                    skipped++;
                    continue;
                }

                if (description.Artist is null || description.Title is null)
                {
                    notFound++;
                    continue;
                }

                TrackTags? tags = await findCoverAsync(description, albumResults, cancellationToken).ConfigureAwait(false);
                if (tags?.Cover is not { } cover)
                {
                    notFound++;
                    continue;
                }

                bool written = await Task.Run(() => writeCover(path, cover, tags.CoverMimeType ?? "image/jpeg"), cancellationToken).ConfigureAwait(false);
                if (written)
                {
                    updated++;
                }
                else
                {
                    failed++;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return new CoverUpdateResult(updated, notFound, skipped, failed, WasCancelled: true);
        }

        progress?.Report(new CoverUpdateProgress(paths.Count, paths.Count, string.Empty, updated));
        return new CoverUpdateResult(updated, notFound, skipped, failed, WasCancelled: false);
    }

    /// <summary>
    /// Sucht das Cover; bei bekanntem Album wird das Ergebnis für weitere Titel wiederverwendet.
    /// </summary>
    /// <param name="description">Angaben der Datei.</param>
    /// <param name="albumResults">Ergebnisse je Album.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Gefundene Tags (mit Cover) oder <c>null</c>.</returns>
    private static async Task<TrackTags?> findCoverAsync(FileDescription description, Dictionary<string, TrackTags?> albumResults,
        CancellationToken cancellationToken)
    {
        string? albumKey = description.Album is { } album ? $"{description.Artist}|{album}" : null;
        if (albumKey is not null && albumResults.TryGetValue(albumKey, out TrackTags? known))
        {
            return known;
        }

        TrackTags? tags = await RecordingTagLookup.LookupAsync(description.Artist!, description.Title!, description.Duration,
            cancellationToken, description.Album).ConfigureAwait(false);

        // Nur Funde merken: Ein Fehlschlag bei einem Titel heißt nicht, dass das Album keins hat
        if (albumKey is not null && tags?.Cover is not null)
        {
            albumResults[albumKey] = tags;
        }

        return tags;
    }

    /// <summary>
    /// Liest Interpret, Titel, Album, Länge und ob ein Cover vorhanden ist.
    /// </summary>
    /// <param name="path">Musikdatei.</param>
    /// <returns>Angaben oder <c>null</c>, wenn die Datei kein Tag-Format hat bzw. nicht lesbar ist.</returns>
    private static FileDescription? describe(string path)
    {
        try
        {
            using TagLib.File file = TagLib.File.Create(path);
            TagLib.Tag tag = file.Tag;
            string? artist = emptyToNull(tag.FirstPerformer) ?? emptyToNull(tag.FirstAlbumArtist);
            string? title = emptyToNull(tag.Title);

            // Ohne Tags: Dateiname "Interpret - Titel"
            if (artist is null || title is null)
            {
                string name = Path.GetFileNameWithoutExtension(path);
                int separator = name.IndexOf(" - ", StringComparison.Ordinal);
                if (separator > 0)
                {
                    artist ??= name[..separator].Trim();
                    title ??= name[(separator + 3)..].Trim();
                }
            }

            TimeSpan duration = file.Properties?.Duration ?? TimeSpan.Zero;
            return new FileDescription(artist, title, emptyToNull(tag.Album), duration > TimeSpan.Zero ? duration : null,
                tag.Pictures.Length > 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TagLib.UnsupportedFormatException
                                       or TagLib.CorruptFileException or NotImplementedException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Ersetzt das Frontcover (andere Bilder bleiben erhalten).
    /// </summary>
    /// <param name="path">Musikdatei.</param>
    /// <param name="cover">Bilddaten.</param>
    /// <param name="mimeType">MIME-Typ.</param>
    /// <returns>True bei Erfolg.</returns>
    private static bool writeCover(string path, byte[] cover, string mimeType)
    {
        try
        {
            using TagLib.File file = TagLib.File.Create(path);
            TagLib.IPicture[] others = Array.FindAll(file.Tag.Pictures, static picture => picture.Type != TagLib.PictureType.FrontCover);
            var front = new TagLib.Picture(new TagLib.ByteVector(cover))
            {
                Type = TagLib.PictureType.FrontCover,
                MimeType = mimeType,
                Description = "Cover"
            };

            file.Tag.Pictures = [front, .. others];
            file.Save();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or TagLib.UnsupportedFormatException
                                       or TagLib.CorruptFileException or NotImplementedException or ArgumentException)
        {
            // Schreibgeschützt oder von einem anderen Programm gesperrt
            return false;
        }
    }

    /// <summary>
    /// Wandelt leere Texte in <c>null</c> um.
    /// </summary>
    /// <param name="text">Text.</param>
    /// <returns>Getrimmter Text oder <c>null</c>.</returns>
    private static string? emptyToNull(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>
    /// Angaben einer Musikdatei für die Suche.
    /// </summary>
    /// <param name="Artist">Interpret.</param>
    /// <param name="Title">Titel.</param>
    /// <param name="Album">Album.</param>
    /// <param name="Duration">Länge (oder <c>null</c>).</param>
    /// <param name="HasCover">True, wenn bereits ein Bild eingebettet ist.</param>
    private sealed record FileDescription(string? Artist, string? Title, string? Album, TimeSpan? Duration, bool HasCover)
    {
        /// <summary>Anzeigename "Interpret - Titel".</summary>
        public string DisplayName => Artist is null ? Title ?? string.Empty : $"{Artist} - {Title}";
    }
}
