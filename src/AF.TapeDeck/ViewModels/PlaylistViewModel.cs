using System.Collections.ObjectModel;
using System.Globalization;
using System.Net.Http;
using System.Windows.Input;
using AF.TapeDeck.Core;
using AF.TapeDeck.Core.AudioCd;
using AF.TapeDeck.Core.Encoders;
using AF.TapeDeck.Core.Playlists;
using AF.TapeDeck.Core.Songs;
using AF.TapeDeck.Infrastructure;

namespace AF.TapeDeck.ViewModels;

/// <summary>
/// ViewModel der Kassette (Playlist). Spiegelt die Core-Playlist in eine
/// ObservableCollection und lädt die Metadaten neuer Titel parallel im
/// Hintergrund nach – die Liste erscheint sofort, die Beschriftung
/// aktualisiert sich anschließend.
/// </summary>
public sealed class PlaylistViewModel : ObservableObject
{
    private readonly AudioPlayer player;

    /// <summary>Aufdruck einer leeren Kassette bzw. bei unbekannter Laufzeit.</summary>
    private const string EmptyCassetteLengthText = "C-90";

    /// <summary>Rundungsschritt der Bandlänge in Minuten.</summary>
    private const int CassetteLengthStepMinutes = 5;

    /// <summary>Wartezeit nach einer Laufwerksmeldung, bevor gesucht wird (Windows meldet oft mehrfach).</summary>
    private static readonly TimeSpan AudioCdScanDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>Zurzeit eingelegte Audio-CDs (stehen links im Regal).</summary>
    private IReadOnlyList<AudioCdInfo> audioCds = [];

    /// <summary>Zähler der Suchläufe – nur das Ergebnis des neuesten wird übernommen.</summary>
    private int audioCdScanVersion;

    /// <summary>Bricht laufendes Vorladen ab, wenn die Kassette geleert wird.</summary>
    private CancellationTokenSource preloadCancellation = new();

    /// <summary>Aktuell markierter Titel.</summary>
    private TrackViewModel? currentTrack;

    /// <summary>Abbruch einer laufenden Aufnahme.</summary>
    private CancellationTokenSource? recordingCancellation;

    /// <summary>
    /// Erstellt das ViewModel und übernimmt bereits vorhandene Titel.
    /// </summary>
    /// <param name="player">Player-API.</param>
    public PlaylistViewModel(AudioPlayer player)
    {
        this.player = player;
        ClearCommand = new RelayCommand(player.Clear, () => Tracks.Count > 0);
        CancelRecordingCommand = new RelayCommand(() => recordingCancellation?.Cancel(), () => IsRecording);

        string patterns = string.Join(";", Song.SupportedExtensions.Select(static extension => "*" + extension));
        FileDialogFilter = $"Audio files ({patterns})|{patterns}|All files (*.*)|*.*";

        player.Playlist.Changed += onPlaylistChanged;
        player.Playlist.CurrentIndexChanged += (_, _) => updateCurrentTrack();
        player.Playlist.NameChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(MixtapeName));
            OnPropertyChanged(nameof(SuggestedFileName));
        };
        player.Mixtapes.Changed += (_, _) => rebuildShelf();
        player.AudioCdMetadataApplied += (_, _) => refreshAllTrackNames();
        rebuildShelf();

        appendTracks(0, player.Playlist.Count);

        // Bereits eingelegte Audio-CDs gleich beim Start ins Regal stellen
        _ = RefreshAudioCdsAsync(TimeSpan.Zero);
    }

    /// <summary>Alle Titel auf der Kassette.</summary>
    public ObservableCollection<TrackViewModel> Tracks { get; } = [];

    /// <summary>Kassette leeren.</summary>
    public ICommand ClearCommand { get; }

    /// <summary>Filter für den Dateidialog (aus den unterstützten Formaten erzeugt).</summary>
    public string FileDialogFilter { get; }

    /// <summary>Handschriftliche Angabe auf dem Etikett, z. B. "12 Titel".</summary>
    public string CountText => Tracks.Count == 1 ? "1 track" : $"{Tracks.Count} tracks";

    /// <summary>
    /// Bandlänge für den Aufdruck auf der Kassette: Gesamtlaufzeit aller
    /// Titel in Minuten, auf 5 Minuten aufgerundet, z. B. "C-65". Eine leere
    /// Kassette (oder unbekannte Laufzeit) zeigt "C-90".
    /// </summary>
    public string CassetteLengthText { get; private set => SetProperty(ref field, value); } = EmptyCassetteLengthText;

    /// <summary>True, solange die Kassette leer ist (Hinweistext).</summary>
    public bool IsEmpty => Tracks.Count == 0;

    /// <summary>True, sobald Titel vorhanden sind (z. B. für "Speichern").</summary>
    public bool HasTracks => Tracks.Count > 0;

    /// <summary>True, wenn aufgenommen werden kann (Titel vorhanden, keine Aufnahme aktiv).</summary>
    public bool CanRecord => HasTracks && !IsRecording;

    /// <summary>True, wenn „Save mixtape …“ bzw. „■ Stop recording“ bedienbar ist (Titel vorhanden oder Aufnahme läuft).</summary>
    public bool CanToggleRecording => HasTracks || IsRecording;

    /// <summary>Text der REC-Lampe im Display, z. B. "● REC 45 %".</summary>
    public string RecordingLedText => IsRecording
        ? $"● REC {RecordingProgress.ToString("P0", CultureInfo.InvariantCulture)}"
        : "● REC";

    /// <summary>True, solange eine Aufnahme läuft.</summary>
    public bool IsRecording
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(CanRecord));
                OnPropertyChanged(nameof(CanToggleRecording));
                OnPropertyChanged(nameof(RecordingLedText));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    /// <summary>Fortschritt der Aufnahme (0..1).</summary>
    public double RecordingProgress
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(RecordingLedText));
            }
        }
    }

    /// <summary>Statustext der Aufnahme, z. B. "Titel 3/12: … (45 %)".</summary>
    public string RecordingText { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>Laufende Aufnahme abbrechen.</summary>
    public ICommand CancelRecordingCommand { get; }

    /// <summary>Dateierweiterung von Tapes (für Dateidialoge).</summary>
    public string TapeExtension => MixtapePackage.Extension;

    /// <summary>Filter für den Aufnahme-Dialog.</summary>
    public string TapeDialogFilter => $"Tape with tracks (*{MixtapePackage.Extension})|*{MixtapePackage.Extension}";

    /// <summary>Muster beider M3U-Erweiterungen für Dateidialoge.</summary>
    private const string M3uPatterns = $"*{M3uPlaylistFile.Utf8Extension};*{M3uPlaylistFile.Extension}";

    /// <summary>Filter für den Lade-Dialog: Mixtape-Listen, Tapes und M3U-Playlisten.</summary>
    public string MixtapeOpenFilter =>
        $"Mixtapes and playlists (*{MixtapeFile.Extension};*{MixtapePackage.Extension};{M3uPatterns})|*{MixtapeFile.Extension};*{MixtapePackage.Extension};{M3uPatterns}"
        + $"|Mixtape list (*{MixtapeFile.Extension})|*{MixtapeFile.Extension}"
        + $"|Tape with tracks (*{MixtapePackage.Extension})|*{MixtapePackage.Extension}"
        + $"|M3U playlist ({M3uPatterns})|{M3uPatterns}";

    /// <summary>Name des Mixtapes für die Einlegekarte.</summary>
    public string MixtapeName => player.Playlist.Name.Length > 0 ? player.Playlist.Name : "New Mixtape";

    /// <summary>Vorschlag für den Dateinamen beim Speichern.</summary>
    public string SuggestedFileName => player.Playlist.Name.Length > 0 ? player.Playlist.Name : "My Mixtape";

    /// <summary>Dateierweiterung von Mixtapes (für Dateidialoge).</summary>
    public string MixtapeExtension => MixtapeFile.Extension;

    /// <summary>Filter für Mixtape-Dateidialoge.</summary>
    public string MixtapeDialogFilter => $"Mixtape (*{MixtapeFile.Extension})|*{MixtapeFile.Extension}";

    /// <summary>
    /// Filter für den Speichern-Dialog der Playlist: Index 1 = Mixtape-Liste,
    /// Index 2 = Tape mit Titeln (Aufnahme), Index 3 = M3U-Playlist
    /// (Standard *.m3u8 in UTF-8; *.m3u wird beim Eintippen ebenfalls angenommen).
    /// </summary>
    public string MixtapeSaveFilter =>
        $"Mixtape list (*{MixtapeFile.Extension})|*{MixtapeFile.Extension}"
        + $"|Tape with tracks (*{MixtapePackage.Extension})|*{MixtapePackage.Extension}"
        + $"|M3U playlist ({M3uPatterns})|{M3uPatterns}";

    /// <summary>
    /// True, wenn die Kassette Titel aus einem Tape enthält. Solche Titel liegen
    /// nicht als Datei vor und lassen sich daher nur als Tape speichern.
    /// </summary>
    public bool HasPackagedTracks
    {
        get
        {
            // Einfache Schleife statt LINQ: keine Allokation
            foreach (TrackViewModel track in Tracks)
            {
                if (track.Song.IsPackaged)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>Kassettenhüllen im Regal (zuletzt verwendete Mixtapes zuerst).</summary>
    public ObservableCollection<MixtapeShelfItemViewModel> Shelf { get; } = [];

    /// <summary>True, solange das Regal leer ist (Hinweistext).</summary>
    public bool IsShelfEmpty => Shelf.Count == 0;

    /// <summary>Fehler oder Hinweis für den Benutzer (Meldungstext).</summary>
    public event EventHandler<string>? ErrorOccurred;

    /// <summary>
    /// Eine Tape-Aufnahme ist fertig oder wurde abgebrochen – gleich, ob sie
    /// über "Save mixtape …" (als *.tape oder aus einer Audio-CD) gestartet wurde.
    /// </summary>
    public event EventHandler<TapeRecordingResult>? RecordingFinished;

    /// <summary>Eine Audio-CD wurde eingelegt (z. B. um das Regal einzublenden).</summary>
    public event EventHandler<AudioCdInfo>? AudioCdInserted;

    /// <summary>
    /// Sucht die CD-Laufwerke nach Audio-CDs ab (im Hintergrund, da ein
    /// anlaufendes Laufwerk einige Sekunden braucht) und aktualisiert das
    /// Regal: Neue CDs erscheinen als Kassette, entnommene verschwinden – lief
    /// gerade ein Titel einer entnommenen CD, wird er ausgeworfen. Aufruf z. B.
    /// bei jeder Laufwerksmeldung von Windows (WM_DEVICECHANGE).
    /// </summary>
    /// <param name="delay">Wartezeit vor der Suche; <c>null</c> = Standard (fasst Mehrfachmeldungen zusammen).</param>
    /// <returns>Task der Suche.</returns>
    public async Task RefreshAudioCdsAsync(TimeSpan? delay = null)
    {
        int version = ++audioCdScanVersion;
        TimeSpan wait = delay ?? AudioCdScanDelay;
        if (wait > TimeSpan.Zero)
        {
            await Task.Delay(wait);
        }

        IReadOnlyList<AudioCdInfo> scanned = await Task.Run(AudioCdDrives.Scan);
        if (version != audioCdScanVersion)
        {
            return; // inzwischen neue Meldung – deren Suche gilt
        }

        // Bereits bekannte CDs behalten (samt ihrer Internet-Angaben)
        IReadOnlyList<AudioCdInfo> previous = audioCds;
        var found = new List<AudioCdInfo>(scanned.Count);
        foreach (AudioCdInfo cd in scanned)
        {
            found.Add(previous.FirstOrDefault(known => known.IsSameDisc(cd)) ?? cd);
        }

        audioCds = found;

        foreach (AudioCdInfo removed in previous.Where(cd => !containsCd(found, cd)))
        {
            player.EjectAudioCd(removed);
        }

        bool changed = previous.Count != found.Count || found.Any(cd => !containsCd(previous, cd));
        if (changed)
        {
            rebuildShelf();
            OnPropertyChanged(nameof(IsAudioCdCassette));
        }

        foreach (AudioCdInfo inserted in found.Where(cd => !containsCd(previous, cd)))
        {
            AudioCdInserted?.Invoke(this, inserted);
            _ = lookUpAudioCdAsync(inserted);
        }
    }

    /// <summary>
    /// Die eingelegte Audio-CD, aus der die Kassette besteht (alle Titel von
    /// dieser CD), sonst <c>null</c>. Dafür gibt es im Kassettenfenster "CD info …".
    /// </summary>
    public AudioCdInfo? CurrentAudioCd
    {
        get
        {
            IReadOnlyList<Song> songs = player.Playlist.Songs;
            if (songs.Count == 0)
            {
                return null;
            }

            foreach (AudioCdInfo cd in audioCds)
            {
                if (songs.All(song => cd.Contains(song.FilePath)))
                {
                    return cd;
                }
            }

            return null;
        }
    }

    /// <summary>True, wenn gerade ein Titel einer Audio-CD läuft (dann ist keine Aufnahme möglich).</summary>
    public bool IsAudioCdPlaying => player.IsAudioCdPlaying;

    /// <summary>True, wenn die Kassette Titel einer Audio-CD enthält.</summary>
    public bool HasAudioCdTracks => Tracks.Any(static track => track.Song is SongCdTrack);

    /// <summary>True, wenn die Kassette eine eingelegte Audio-CD ist.</summary>
    public bool IsAudioCdCassette => CurrentAudioCd is not null;

    /// <summary>Dienst für CD-Informationen (Quellen, GnuDB-Kontakt, Zwischenspeicher).</summary>
    public CdInfoService CdInfo => player.CdInfo;

    /// <summary>
    /// Sucht die CD-Informationen erneut in allen Quellen (ohne Zwischenspeicher)
    /// und übernimmt einen Treffer.
    /// </summary>
    /// <param name="cd">Eingelegte CD.</param>
    /// <returns>Die gefundenen Angaben oder <c>null</c>.</returns>
    public async Task<AudioCdMetadata?> LookUpAudioCdAgainAsync(AudioCdInfo cd)
    {
        AudioCdMetadata? metadata = await player.CdInfo.LookupAsync(cd, ignoreCache: true);
        if (metadata is not null)
        {
            applyAudioCdMetadata(cd, metadata);
        }

        return metadata;
    }

    /// <summary>
    /// Übernimmt von Hand eingegebene CD-Informationen: Sie werden gespeichert
    /// (haben künftig Vorrang) und gelten sofort für Regal, Deck und Titelliste.
    /// </summary>
    /// <param name="cd">Eingelegte CD.</param>
    /// <param name="metadata">Eingegebene Angaben.</param>
    public void SaveManualCdInfo(AudioCdInfo cd, AudioCdMetadata metadata)
    {
        if (cd.Toc is null)
        {
            return;
        }

        applyAudioCdMetadata(cd, player.CdInfo.SaveManual(cd.Toc, metadata));
    }

    /// <summary>
    /// Sucht Interpret, Album und Titelnamen einer neuen CD (Zwischenspeicher,
    /// CD-Text, MusicBrainz, GnuDB). Bei Erfolg trägt die Kassette im Regal
    /// und im Deck "Interpret – Album", und die Titel erhalten ihre Namen –
    /// auch wenn die CD schon läuft. Ohne Treffer bleibt es still bei
    /// "Audio CD" und "Track NN".
    /// </summary>
    /// <param name="cd">Neu eingelegte CD.</param>
    /// <returns>Task der Suche.</returns>
    private async Task lookUpAudioCdAsync(AudioCdInfo cd)
    {
        AudioCdMetadata? metadata;
        try
        {
            metadata = await player.CdInfo.LookupAsync(cd);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or System.Text.Json.JsonException)
        {
            return; // alle Quellen gestört
        }

        if (metadata is not null)
        {
            applyAudioCdMetadata(cd, metadata);
        }
    }

    /// <summary>
    /// Überträgt CD-Informationen auf die CD im Regal und auf die Titel der
    /// Kassette (sofern die CD noch eingelegt ist).
    /// </summary>
    /// <param name="cd">Betroffene CD.</param>
    /// <param name="metadata">Neue Angaben.</param>
    private void applyAudioCdMetadata(AudioCdInfo cd, AudioCdMetadata metadata)
    {
        int index = -1;
        for (int position = 0; position < audioCds.Count; position++)
        {
            if (audioCds[position].IsSameDisc(cd))
            {
                index = position;
                break;
            }
        }

        if (index < 0)
        {
            return; // inzwischen entnommen
        }

        AudioCdInfo current = audioCds[index];
        AudioCdInfo enriched = current with { Name = metadata.DisplayName, Metadata = metadata };
        audioCds = new List<AudioCdInfo>(audioCds) { [index] = enriched };

        player.ApplyAudioCdMetadata(current, enriched);
        rebuildShelf();
        OnPropertyChanged(nameof(IsAudioCdCassette));
    }

    /// <summary>
    /// Gleicht das Regal mit der Festplatte ab: Mixtapes, deren Datei nicht
    /// mehr existiert, werden entfernt (beim Öffnen des Kassettenfensters
    /// bzw. Einblenden des Regals).
    /// </summary>
    public void RefreshShelf() => player.Mixtapes.Refresh();

    /// <summary>
    /// Nimmt Mixtape-Listen (*.mixtape), M3U-Playlisten (*.m3u, *.m3u8) und Tapes (*.tape) ins Regal auf (z. B.
    /// per Drag-and-drop auf das Regal) und startet die erste davon sofort –
    /// wie ein Klick auf den Kassettenrücken. Andere oder nicht vorhandene
    /// Dateien werden ignoriert; die übrigen Kassetten stehen danach im Regal bereit.
    /// </summary>
    /// <param name="paths">Dateipfade.</param>
    /// <returns>Anzahl der aufgenommenen Mixtapes.</returns>
    public async Task<int> AddToShelfAsync(IReadOnlyList<string> paths)
    {
        string[] mixtapes = [.. paths.Where(static path =>
            PlaylistListFiles.IsCassetteFile(path) && File.Exists(path))];

        if (mixtapes.Length == 0)
        {
            return 0;
        }

        // Rückwärts registrieren: Jede Registrierung stellt an die erste Stelle,
        // so bleibt die Reihenfolge der fallengelassenen Dateien erhalten
        for (int i = mixtapes.Length - 1; i >= 0; i--)
        {
            player.Mixtapes.Register(mixtapes[i]);
        }

        // Erste Kassette sofort einlegen und abspielen (Fehler meldet LoadMixtapeAsync selbst)
        await LoadMixtapeAsync(mixtapes[0]);
        return mixtapes.Length;
    }

    /// <summary>
    /// Entfernt eine Kassette nur aus dem Regal (z. B. über den Papierkorb).
    /// Die Mixtape- bzw. Tape-Datei bleibt dabei erhalten.
    /// </summary>
    /// <param name="item">Zu entfernende Kassette.</param>
    public void RemoveFromShelf(MixtapeShelfItemViewModel item)
    {
        // Eine Audio-CD steht nur im Regal, solange sie im Laufwerk liegt
        if (!item.IsAudioCd)
        {
            player.Mixtapes.Remove(item.FilePath);
        }
    }

    /// <summary>
    /// Bespielt die Kassette mit Dateien/Ordnern.
    /// </summary>
    /// <param name="paths">Datei- und Ordnerpfade.</param>
    /// <param name="playImmediately">True: ersten neuen Titel sofort abspielen.</param>
    public void AddPaths(IEnumerable<string> paths, bool playImmediately = false) =>
        player.Enqueue(paths, playImmediately);

    /// <summary>
    /// Hängt Dateien an die Kassette an, ohne die Wiedergabe zu starten (Mitschnitte des Recorders).
    /// </summary>
    /// <param name="paths">Dateipfade.</param>
    public void AppendWithoutPlaying(IEnumerable<string> paths) => player.Append(paths);

    /// <summary>
    /// Musikdateien der Kassette, deren Tags sich ändern lassen: echte Dateien
    /// (keine Titel aus einem Tape, keine CD-Titel), jede nur einmal.
    /// </summary>
    /// <returns>Dateipfade in Playlist-Reihenfolge.</returns>
    public IReadOnlyList<string> GetTaggableFiles() =>
        player.Playlist.Songs
            .Where(static song => !song.IsPackaged && song is not SongCdTrack && File.Exists(song.FilePath))
            .Select(static song => song.FilePath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    /// <summary>Datei, die der Player gerade geöffnet hat (wird beim Schreiben von Tags übersprungen).</summary>
    public string? PlayingFilePath => player.PlayingFilePath;

    /// <summary>
    /// Verarbeitet geöffnete oder fallengelassene Pfade: Ein einzelnes Mixtape,
    /// Tape oder eine M3U-Playlist wird geladen (ersetzt die Kassette), alles
    /// andere wird hinzugefügt.
    /// </summary>
    /// <param name="paths">Datei-, Ordner- oder Mixtape-Pfade.</param>
    /// <param name="playImmediately">True: den ersten hinzugefügten Titel sofort spielen
    /// (sonst nur, wenn gerade nichts eingelegt ist).</param>
    /// <returns>Task des Vorgangs (Fehler werden als Meldung ausgegeben).</returns>
    public Task OpenPathsAsync(IReadOnlyList<string> paths, bool playImmediately = false)
    {
        if (paths.Count == 1 && PlaylistListFiles.IsCassetteFile(paths[0]))
        {
            return LoadMixtapeAsync(paths[0]);
        }

        AddPaths(paths.Where(static path => !PlaylistListFiles.IsCassetteFile(path)), playImmediately);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Speichert die Kassette als Mixtape; Fehler werden als Meldung ausgegeben.
    /// </summary>
    /// <param name="filePath">Zieldatei.</param>
    /// <returns>Task des Speichervorgangs.</returns>
    public async Task SaveMixtapeAsync(string filePath)
    {
        try
        {
            await player.SaveMixtapeAsync(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ErrorOccurred?.Invoke(this, $"The mixtape could not be saved:\n{ex.Message}");
        }
    }

    /// <summary>
    /// Speichert die Kassette abhängig von der Dateierweiterung: *.tape wird
    /// als Tape samt aller Titel aufgenommen, alles
    /// andere als Titelliste (*.mixtape bzw. *.m3u/*.m3u8) gespeichert.
    /// </summary>
    /// <param name="filePath">Zieldatei (*.mixtape, *.m3u, *.m3u8 oder *.tape).</param>
    /// <returns>Task des Speichervorgangs bzw. der Aufnahme.</returns>
    public Task SaveAsync(string filePath) =>
        MixtapePackage.IsPackage(filePath) ? RecordTapeAsync(filePath) : SaveMixtapeAsync(filePath);

    /// <summary>
    /// Bricht eine laufende Aufnahme ab (die unfertige Datei wird verworfen).
    /// </summary>
    public void CancelRecording() => recordingCancellation?.Cancel();

    /// <summary>
    /// Standardformat für Titel einer Audio-CD (AAC). Andere Formate wählt der
    /// Benutzer im Aufnahmedialog unter "Advanced options".
    /// </summary>
    public const AudioExportFormat DefaultCdExportFormat = AudioExportFormat.Aac;

    /// <summary>
    /// Nimmt die Kassette als Tape (Titelliste plus alle Titel in einer Datei)
    /// auf. Fortschritt und Status erscheinen in der REC-Anzeige der Player; Fehler und
    /// Abbruch werden als Meldung ausgegeben.
    /// </summary>
    /// <param name="filePath">Zieldatei (*.tape).</param>
    /// <param name="cdFormat">Format für Titel einer Audio-CD; <c>null</c> = <see cref="DefaultCdExportFormat"/>.</param>
    /// <returns>Task der Aufnahme.</returns>
    public Task RecordTapeAsync(string filePath, AudioExportFormat? cdFormat = null)
    {
        AudioExportFormat format = cdFormat ?? DefaultCdExportFormat;
        int trackCount = Tracks.Count;
        return runRecordingAsync(filePath, isFolderExport: false, async (progress, token) =>
        {
            await player.RecordTapeAsync(filePath, progress, token, format);
            return new TapeRecordingResult(filePath, trackCount, tryGetFileSize(filePath), Cancelled: false);
        });
    }

    /// <summary>
    /// Speichert die Kassette als einzelne Dateien plus Mixtape-Liste im
    /// Ordner (Titel einer Audio-CD im gewählten Format). Fortschritt, Fehler
    /// und Ergebnis wie bei <see cref="RecordTapeAsync"/>.
    /// </summary>
    /// <param name="folder">Zielordner.</param>
    /// <param name="name">Name des Mixtapes.</param>
    /// <param name="cdFormat">Format für Titel einer Audio-CD.</param>
    /// <returns>Task des Vorgangs.</returns>
    public Task ExportCassetteAsync(string folder, string name, AudioExportFormat cdFormat)
    {
        int trackCount = Tracks.Count;
        bool hasCdTracks = HasAudioCdTracks;
        return runRecordingAsync(folder, isFolderExport: true, async (progress, token) =>
        {
            CassetteExportResult export = await player.ExportCassetteAsync(folder, name, cdFormat, progress, token);
            long size = export.Files.Append(export.MixtapePath).Sum(tryGetFileSize);
            return new TapeRecordingResult(export.MixtapePath, trackCount, size, Cancelled: false,
                IsFolderExport: true, CdFormatName: hasCdTracks ? cdFormat.GetDisplayName() : null);
        });
    }

    /// <summary>
    /// Gemeinsamer Ablauf von Aufnahme und Export: REC-Anzeige mit
    /// Fortschritt, Abbruch über „■ Stop recording“, Fehlermeldungen und abschließend das
    /// Ereignis <see cref="RecordingFinished"/>.
    /// </summary>
    /// <param name="targetPath">Ziel (für die Abbruchmeldung).</param>
    /// <param name="isFolderExport">True bei Dateien plus Mixtape-Liste (für die Abbruchmeldung).</param>
    /// <param name="work">Eigentlicher Vorgang; liefert das Ergebnis.</param>
    /// <returns>Task des Vorgangs.</returns>
    private async Task runRecordingAsync(string targetPath, bool isFolderExport,
        Func<IProgress<TapeRecordingProgress>, CancellationToken, Task<TapeRecordingResult>> work)
    {
        if (IsRecording)
        {
            return;
        }

        recordingCancellation = new CancellationTokenSource();
        int trackCount = Tracks.Count;
        RecordingProgress = 0;
        RecordingText = "Recording …";
        IsRecording = true;

        // Progress<T> stellt die Meldungen im UI-Thread zu
        var progress = new Progress<TapeRecordingProgress>(report =>
        {
            RecordingProgress = report.Fraction;
            RecordingText = report.Fraction >= 1.0
                ? "Recording complete"
                : $"Track {report.TrackNumber}/{report.TrackCount}: {report.Title}  ({report.Fraction.ToString("P0", CultureInfo.InvariantCulture)})";
        });

        // Ergebnis erst nach dem Aufräumen melden – die Meldung ist modal, die REC-Lampe soll dann schon aus sein
        TapeRecordingResult? result = null;
        try
        {
            result = await work(progress, recordingCancellation.Token);
        }
        catch (OperationCanceledException)
        {
            result = new TapeRecordingResult(targetPath, trackCount, 0, Cancelled: true, IsFolderExport: isFolderExport);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
                                       or InvalidDataException or ObjectDisposedException or NotSupportedException
                                       or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            ErrorOccurred?.Invoke(this, $"The recording failed:\n{ex.Message}");
        }
        finally
        {
            recordingCancellation.Dispose();
            recordingCancellation = null;
            IsRecording = false;
        }

        if (result is not null)
        {
            RecordingFinished?.Invoke(this, result);
        }
    }

    /// <summary>
    /// Lädt ein Mixtape und startet den ersten Titel. Fehlende Titel und
    /// Fehler werden als Meldung ausgegeben.
    /// </summary>
    /// <param name="filePath">Mixtape-Datei.</param>
    /// <returns>Task des Ladevorgangs.</returns>
    public async Task LoadMixtapeAsync(string filePath)
    {
        try
        {
            MixtapeLoadResult result = await player.LoadMixtapeAsync(filePath, playImmediately: true);
            if (result.MissingCount > 0)
            {
                ErrorOccurred?.Invoke(this,
                    $"{result.MissingCount} track(s) of the mixtape could not be found and were skipped ({result.LoadedCount} loaded).");
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // Inzwischen verschwunden → auch aus dem Regal nehmen
            player.Mixtapes.Remove(filePath);
            ErrorOccurred?.Invoke(this, $"The mixtape no longer exists:\n{filePath}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            ErrorOccurred?.Invoke(this, $"The mixtape could not be loaded:\n{ex.Message}");
        }
    }

    /// <summary>
    /// Spiegelt das Entfernen eines Titels aus der Core-Playlist.
    /// </summary>
    /// <param name="index">Position des entfernten Titels.</param>
    private void removeTrackViewModel(int index)
    {
        if (ReferenceEquals(Tracks[index], currentTrack))
        {
            currentTrack = null;
        }

        Tracks.RemoveAt(index);

        // Nachfolgende Zeilen rücken nach vorn → Nummern ab der Lücke neu vergeben
        for (int i = index; i < Tracks.Count; i++)
        {
            Tracks[i].Index = i;
        }
    }

    /// <summary>
    /// Spiegelt eine Verschiebung der Core-Playlist und nummeriert die
    /// betroffenen Zeilen neu (nur der Bereich zwischen alter und neuer Position).
    /// </summary>
    /// <param name="oldIndex">Bisherige Position.</param>
    /// <param name="newIndex">Neue Position.</param>
    private void moveTrackViewModel(int oldIndex, int newIndex)
    {
        Tracks.Move(oldIndex, newIndex);

        int first = Math.Min(oldIndex, newIndex);
        int last = Math.Max(oldIndex, newIndex);
        for (int i = first; i <= last; i++)
        {
            Tracks[i].Index = i;
        }
    }

    /// <summary>
    /// Baut das Regal aus dem Mixtape-Verzeichnis neu auf (wenige Einträge,
    /// daher vollständiger Neuaufbau statt Einzelabgleich).
    /// </summary>
    private void rebuildShelf()
    {
        Shelf.Clear();

        // Eingelegte Audio-CDs zuerst (ganz links), danach die Mixtapes
        foreach (AudioCdInfo audioCd in audioCds)
        {
            Shelf.Add(new MixtapeShelfItemViewModel(audioCd, loadFromShelf));
        }

        foreach (MixtapeEntry entry in player.Mixtapes.Entries)
        {
            Shelf.Add(new MixtapeShelfItemViewModel(entry, loadFromShelf));
        }

        OnPropertyChanged(nameof(IsShelfEmpty));
    }

    /// <summary>
    /// Klick auf einen Kassettenrücken: Audio-CD einlegen bzw. Mixtape laden
    /// (wie "Mixtape laden"). Fehler behandelt LoadMixtapeAsync selbst, daher
    /// genügt Fire-and-forget.
    /// </summary>
    /// <param name="item">Gewählte Kassette.</param>
    private void loadFromShelf(MixtapeShelfItemViewModel item)
    {
        if (item.AudioCd is { } audioCd)
        {
            player.LoadAudioCd(audioCd);
        }
        else
        {
            _ = LoadMixtapeAsync(item.FilePath);
        }
    }

    /// <summary>
    /// Prüft, ob dieselbe CD (Laufwerk und Disc-ID) in der Liste steht.
    /// </summary>
    /// <param name="cds">Liste der CDs.</param>
    /// <param name="cd">Gesuchte CD.</param>
    /// <returns>True, wenn enthalten.</returns>
    private static bool containsCd(IReadOnlyList<AudioCdInfo> cds, AudioCdInfo cd) => cds.Any(other => other.IsSameDisc(cd));

    /// <summary>
    /// Entfernt einen Titel aus der Kassette (z. B. über den Papierkorb). Die
    /// Musikdatei bleibt erhalten; läuft der Titel gerade, geht es mit dem
    /// nachrückenden weiter.
    /// </summary>
    /// <param name="track">Zu entfernender Titel.</param>
    public void RemoveTrack(TrackViewModel track) => player.RemoveTrack(track.Index);

    /// <summary>
    /// Verschiebt einen Titel an eine Einfügeposition (z. B. aus Drag-and-drop).
    /// Die Einfügeposition bezieht sich auf die Liste vor dem Verschieben
    /// (0 = vor den ersten Titel, Anzahl = hinter den letzten).
    /// </summary>
    /// <param name="track">Zu verschiebender Titel.</param>
    /// <param name="insertionIndex">Einfügeposition.</param>
    public void MoveTrack(TrackViewModel track, int insertionIndex)
    {
        int oldIndex = track.Index;

        // Durch das Entfernen rücken alle späteren Positionen um eins nach vorn
        int newIndex = insertionIndex > oldIndex ? insertionIndex - 1 : insertionIndex;
        newIndex = Math.Clamp(newIndex, 0, Tracks.Count - 1);

        if (newIndex != oldIndex)
        {
            player.Playlist.Move(oldIndex, newIndex);
        }
    }

    /// <summary>
    /// Spielt einen Titel der Kassette ab.
    /// </summary>
    /// <param name="track">Gewählter Titel.</param>
    public void Play(TrackViewModel track) => player.PlayAt(track.Index);

    /// <summary>
    /// Spiegelt Hinzufügen und Leeren der Core-Playlist.
    /// </summary>
    private void onPlaylistChanged(object? sender, PlaylistChangedEventArgs e)
    {
        if (e.Kind == PlaylistChangeKind.Cleared)
        {
            preloadCancellation.Cancel();
            preloadCancellation.Dispose();
            preloadCancellation = new CancellationTokenSource();

            Tracks.Clear();
            currentTrack = null;
        }
        else if (e.Kind == PlaylistChangeKind.Moved)
        {
            moveTrackViewModel(e.StartIndex, e.NewIndex);
        }
        else if (e.Kind == PlaylistChangeKind.Removed)
        {
            removeTrackViewModel(e.StartIndex);
        }
        else
        {
            appendTracks(e.StartIndex, e.Count);
        }

        updateCassetteLength();
        OnPropertyChanged(nameof(IsAudioCdCassette));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasTracks));
        OnPropertyChanged(nameof(CanRecord));
        OnPropertyChanged(nameof(CanToggleRecording));
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>
    /// Übernimmt einen Bereich der Playlist und startet das Vorladen der Metadaten.
    /// </summary>
    /// <param name="startIndex">Erster Index.</param>
    /// <param name="count">Anzahl.</param>
    private void appendTracks(int startIndex, int count)
    {
        if (count == 0)
        {
            return;
        }

        var newTracks = new TrackViewModel[count];
        for (int i = 0; i < count; i++)
        {
            newTracks[i] = new TrackViewModel(player.Playlist.Songs[startIndex + i], startIndex + i);
            Tracks.Add(newTracks[i]);
        }

        updateCurrentTrack();
        preloadMetadata(newTracks, preloadCancellation.Token);
    }

    /// <summary>
    /// Lädt die Metadaten parallel im Hintergrund und aktualisiert danach die Zeilen.
    /// </summary>
    /// <param name="tracks">Neue Zeilen.</param>
    /// <param name="cancellationToken">Abbruch beim Leeren der Kassette.</param>
    private async void preloadMetadata(TrackViewModel[] tracks, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Run(() => Song.PreloadMetadata(tracks.Select(static track => track.Song), cancellationToken), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        foreach (TrackViewModel track in tracks)
        {
            track.RefreshMetadata();
        }

        // Jetzt sind auch die Laufzeiten der neuen Titel bekannt
        updateCassetteLength();
    }

    /// <summary>
    /// Summiert die Laufzeiten aller Titel, deren Metadaten bereits geladen
    /// sind (kein Datei-Zugriff im UI-Thread; noch ladende Titel kommen nach
    /// dem Vorladen hinzu), und rundet auf 5 Minuten auf.
    /// </summary>
    private void updateCassetteLength()
    {
        TimeSpan total = TimeSpan.Zero;
        foreach (TrackViewModel track in Tracks)
        {
            if (track.Song.IsMetadataLoaded && track.Song.Metadata.Duration is { } duration)
            {
                total += duration;
            }
        }

        CassetteLengthText = formatCassetteLength(total);
    }

    /// <summary>
    /// Formatiert eine Gesamtlaufzeit als Bandlänge, aufgerundet auf volle
    /// <see cref="CassetteLengthStepMinutes"/> Minuten.
    /// </summary>
    /// <param name="total">Gesamtlaufzeit.</param>
    /// <returns>Z. B. "C-45" für 41:10 Minuten; "C-90" bei unbekannter Laufzeit.</returns>
    private static string formatCassetteLength(TimeSpan total)
    {
        if (total <= TimeSpan.Zero)
        {
            return EmptyCassetteLengthText;
        }

        int minutes = (int)Math.Ceiling(total.TotalMinutes / CassetteLengthStepMinutes) * CassetteLengthStepMinutes;
        return $"C-{minutes}";
    }

    /// <summary>
    /// Aktualisiert die Beschriftung aller Zeilen (z. B. nach dem Eintreffen
    /// der Titelnamen einer Audio-CD).
    /// </summary>
    private void refreshAllTrackNames()
    {
        foreach (TrackViewModel track in Tracks)
        {
            track.RefreshMetadata();
        }

        updateCassetteLength();
    }

    /// <summary>
    /// Verschiebt die Markierung des laufenden Titels.
    /// </summary>
    private void updateCurrentTrack()
    {
        int index = player.Playlist.CurrentIndex;
        TrackViewModel? track = index >= 0 && index < Tracks.Count ? Tracks[index] : null;
        if (ReferenceEquals(track, currentTrack))
        {
            return;
        }

        currentTrack?.IsCurrent = false;
        currentTrack = track;
        currentTrack?.IsCurrent = true;
    }

    /// <summary>
    /// Liefert die Größe der aufgenommenen Datei (0, wenn sie nicht lesbar ist).
    /// </summary>
    /// <param name="filePath">Pfad der Datei.</param>
    /// <returns>Größe in Bytes.</returns>
    private static long tryGetFileSize(string filePath)
    {
        try
        {
            return new FileInfo(filePath).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}

/// <summary>
/// Ergebnis einer Tape-Aufnahme.
/// </summary>
/// <param name="FilePath">Pfad des Tapes.</param>
/// <param name="TrackCount">Anzahl aufgenommener Titel.</param>
/// <param name="FileSize">Größe der Datei in Bytes (0 bei Abbruch).</param>
/// <param name="Cancelled">True, wenn die Aufnahme abgebrochen wurde.</param>
/// <param name="IsFolderExport">True: Dateien plus Mixtape-Liste im Ordner (statt eines Tapes); <paramref name="FilePath"/> ist dann die Mixtape-Liste.</param>
/// <param name="CdFormatName">Format der umgewandelten CD-Titel (z. B. "FLAC") oder <c>null</c>.</param>
public sealed record TapeRecordingResult(string FilePath, int TrackCount, long FileSize, bool Cancelled,
    bool IsFolderExport = false, string? CdFormatName = null)
{
    /// <summary>Name des Tapes (Dateiname ohne Erweiterung).</summary>
    public string Name => Path.GetFileNameWithoutExtension(FilePath);

    /// <summary>Ordner des Tapes.</summary>
    public string Folder => Path.GetDirectoryName(FilePath) ?? string.Empty;

    /// <summary>Dateigröße als Text, z. B. "84.3 MB".</summary>
    public string SizeText => FileSize >= 1024 * 1024
        ? $"{FileSize / (1024.0 * 1024.0):0.0} MB"
        : $"{Math.Max(1, FileSize / 1024)} KB";
}
