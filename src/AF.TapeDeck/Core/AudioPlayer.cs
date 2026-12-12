using AF.TapeDeck.Core.Analysis;
using AF.TapeDeck.Core.AudioCd;
using AF.TapeDeck.Core.Effects;
using AF.TapeDeck.Core.Encoders;
using AF.TapeDeck.Core.Playback;
using AF.TapeDeck.Core.Playlists;
using AF.TapeDeck.Core.Sessions;
using AF.TapeDeck.Core.Songs;

namespace AF.TapeDeck.Core;

/// <summary>
/// Fassade und Einstiegspunkt der Player-API. Verbindet Engine, Playlist,
/// Effekte und Spectrum-Analyzer und übernimmt das Zusammenspiel
/// (automatisches Weiterschalten, Vor/Zurück). Funktioniert vollständig ohne
/// GUI; eine Oberfläche bindet sich ausschließlich über die Ereignisse der
/// Komponenten.
/// <para>
/// Wichtig für GUI-Anwendungen: Die Instanz im UI-Thread erzeugen, nachdem
/// das erste Steuerelement existiert – dann kommen alle Ereignisse im
/// UI-Thread an.
/// </para>
/// </summary>
public sealed class AudioPlayer : IDisposable
{
    /// <summary>Anzahl der Frequenzbänder von Analyzer und Equalizer.</summary>
    public const int SpectrumBandCount = 20;

    /// <summary>Aktuell geöffnetes Tape-Paket (dessen Titel in der Playlist stehen) oder <c>null</c>.</summary>
    private MixtapePackage? currentPackage;

    /// <summary>Titel der Kassette, der vor dem Live-Eingang geladen war (für die Rückkehr mit ▶).</summary>
    private Song? resumeSong;

    /// <summary>Bandposition von <see cref="resumeSong"/> beim Umschalten auf den Live-Eingang.</summary>
    private TimeSpan resumePosition;

    /// <summary>
    /// Erstellt den Player mit allen Komponenten.
    /// </summary>
    /// <param name="mixtapeLibrary">Mixtape-Verzeichnis; <c>null</c> = Standardverzeichnis im Benutzerprofil.</param>
    public AudioPlayer(MixtapeLibrary? mixtapeLibrary = null)
    {
        Mixtapes = mixtapeLibrary ?? new MixtapeLibrary();

        Karaoke = new KaraokeEffect();
        Echo = new EchoEffect();
        Flanger = new FlangerEffect();
        Equalizer = new EqualizerEffect(SpectrumBandCount);
        Normalizer = new NormalizerEffect();

        // Ketten-Reihenfolge: Karaoke zuerst (braucht das unveränderte Stereobild),
        // Normalisierung zuletzt (gleicht auch Pegeländerungen durch EQ/Effekte aus)
        Engine = new PlaybackEngine([Karaoke, Echo, Flanger, Equalizer, Normalizer], SpectrumBandCount);
        Spectrum = new SpectrumAnalyzer(Engine);
        Playlist = new Playlist();
        Order = new PlaybackOrder(Playlist);

        Engine.SongEnded += onSongEnded;
        Engine.LiveInputChanged += onEngineLiveInputChanged;
    }

    /// <summary>
    /// Mixtape- oder Tape-Datei, aus der die eingelegte Kassette stammt (bzw.
    /// unter der sie zuletzt gespeichert wurde), sonst <c>null</c>. Wird stets
    /// vor <see cref="Playlist.Name"/> gesetzt – wer auf
    /// <see cref="Playlist.NameChanged"/> reagiert, sieht bereits den neuen Pfad.
    /// </summary>
    public string? CurrentMixtapePath { get; private set; }

    /// <summary>
    /// Name der Kassette für Etikett und Farbe: Dateiname der Quelle (wie im
    /// Regal), sonst der Name der Playlist.
    /// </summary>
    public string CassetteName =>
        CurrentMixtapePath is not null ? Path.GetFileNameWithoutExtension(CurrentMixtapePath) : Playlist.Name;

    /// <summary>Wiedergabe-Engine (Play/Pause/Stop, Spulen, Lautstärke).</summary>
    public PlaybackEngine Engine { get; }

    /// <summary>Wiedergabeliste.</summary>
    public Playlist Playlist { get; }

    /// <summary>Verzeichnis der bekannten Mixtapes ("Regal").</summary>
    public MixtapeLibrary Mixtapes { get; }

    /// <summary>Internet-Suche nach Interpret, Album und Titelnamen von Audio-CDs (MusicBrainz).</summary>
    public CdInfoService CdInfo { get; } = new();

    /// <summary>
    /// Für Titel auf der Kassette sind Internet-Angaben einer Audio-CD
    /// eingetroffen (Titelnamen haben sich geändert).
    /// </summary>
    public event EventHandler? AudioCdMetadataApplied;

    /// <summary>Abspielreihenfolge mit RANDOM, REPEAT und AUTO REVERSE.</summary>
    public PlaybackOrder Order { get; }

    /// <summary>Spectrum-Analyzer.</summary>
    public SpectrumAnalyzer Spectrum { get; }

    /// <summary>Karaoke-Effekt (Gesangsunterdrückung).</summary>
    public KaraokeEffect Karaoke { get; }

    /// <summary>Echo-/Hall-Effekt.</summary>
    public EchoEffect Echo { get; }

    /// <summary>Flanger-Effekt.</summary>
    public FlangerEffect Flanger { get; }

    /// <summary>20-Band-Equalizer.</summary>
    public EqualizerEffect Equalizer { get; }

    /// <summary>Lautstärke-Normalisierung.</summary>
    public NormalizerEffect Normalizer { get; }

    /// <summary>Meldung, wenn die CD während ihrer Aufnahme abgespielt werden soll.</summary>
    public const string AudioCdBusyMessage =
        "The audio CD is being recorded on a tape right now. You can play the CD again as soon as the recording has finished – or click “■ Stop recording” in the cassette window to cancel it.";

    /// <summary>Meldung, wenn eine laufende CD aufgenommen werden soll.</summary>
    public const string StopAudioCdFirstMessage =
        "The audio CD is playing. Please stop playback (■) first and then start the recording.";

    /// <summary>True, solange Titel einer Audio-CD auf ein Tape aufgenommen werden (CD-Wiedergabe gesperrt).</summary>
    public bool IsRecordingAudioCd { get; private set; }

    /// <summary>True, wenn gerade ein Titel einer Audio-CD läuft (dann ist keine Aufnahme möglich).</summary>
    public bool IsAudioCdPlaying => Engine.State == PlayerState.Playing && Engine.CurrentSong is SongCdTrack;

    /// <summary>
    /// Eine Wiedergabe wurde verhindert (z. B. CD-Titel während der Aufnahme
    /// der CD); enthält den Grund zur Anzeige.
    /// </summary>
    public event EventHandler<string>? PlaybackBlocked;

    /// <summary>Der letzte Titel der Playlist ist zu Ende gespielt.</summary>
    public event EventHandler? PlaylistFinished;

    /// <summary>
    /// Der Live-Eingang (Radio) wurde gestartet oder beendet, oder sein Titel hat
    /// sich geändert (<see cref="IsLiveInput"/>, <see cref="LiveInputName"/>, <see cref="LiveInputTitle"/>).
    /// </summary>
    public event EventHandler? LiveInputChanged;

    /// <summary>True, solange statt der Kassette ein Live-Eingang (Radio) über die Signalkette läuft.</summary>
    public bool IsLiveInput => Engine.IsLive;

    /// <summary>Name des Live-Eingangs, z. B. des Radiosenders (leer ohne Live-Eingang).</summary>
    public string LiveInputName { get; private set; } = string.Empty;

    /// <summary>
    /// Aktueller Titel des Live-Eingangs, z. B. "a-ha - Take On Me" (leer, wenn
    /// unbekannt). Wird vom Besitzer des Eingangs gesetzt.
    /// </summary>
    public string LiveInputTitle
    {
        get;
        set
        {
            string text = value ?? string.Empty;
            if (field == text)
            {
                return;
            }

            field = text;
            LiveInputChanged?.Invoke(this, EventArgs.Empty);
        }
    } = string.Empty;

    /// <summary>
    /// Schaltet auf einen Live-Eingang um (z. B. den Radio-Tuner) – wie der
    /// Eingangswahlschalter eines Verstärkers. Der Ton läuft durch dieselbe Kette
    /// wie die Kassette (Lautstärke, Equalizer, AUTO LEVEL, Spektrum). Titel und
    /// Bandposition der Kassette werden gemerkt; ▶ am Deck kehrt dorthin zurück.
    /// </summary>
    /// <param name="source">Tonquelle; bleibt im Besitz des Aufrufers (er gibt sie frei, wenn <see cref="LiveInputChanged"/> ihr Ende meldet).</param>
    /// <param name="name">Name zur Anzeige im Deck, z. B. der Sender.</param>
    /// <returns>True, wenn die Wiedergabe gestartet wurde.</returns>
    public bool PlayLive(NAudio.Wave.IWaveProvider source, string name)
    {
        ArgumentNullException.ThrowIfNull(source);

        // Kassettenstand nur beim Wechsel von der Kassette merken (nicht beim Senderwechsel)
        if (!Engine.IsLive && Engine.CurrentSong is { } song)
        {
            resumeSong = song;
            resumePosition = Engine.Position;
        }

        // Erst umschalten (meldet dabei ggf. das Ende des vorigen Senders), dann den Namen setzen
        if (!Engine.LoadLive(source))
        {
            return false;
        }

        LiveInputName = name;
        LiveInputTitle = string.Empty;
        LiveInputChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// Beendet den Live-Eingang und legt die Kassette wieder an der gemerkten
    /// Stelle ein, ohne sie zu starten.
    /// </summary>
    public void StopLive()
    {
        if (!Engine.IsLive)
        {
            return;
        }

        Engine.Unload();
        restoreCassette(autoPlay: false);
    }

    /// <summary>
    /// Fügt Dateien/Ordner zur Playlist hinzu. Der erste neue Titel startet,
    /// wenn <paramref name="playImmediately"/> gesetzt ist oder gerade nichts
    /// geladen ist.
    /// </summary>
    /// <param name="paths">Datei- und Ordnerpfade.</param>
    /// <param name="playImmediately">True: ersten neuen Titel sofort abspielen.</param>
    /// <returns>Index des ersten neuen Titels oder -1.</returns>
    public int Enqueue(IEnumerable<string> paths, bool playImmediately = false)
    {
        int firstNewIndex = Playlist.Add(paths);
        if (firstNewIndex >= 0 && (playImmediately || !Engine.IsLoaded))
        {
            PlayAt(firstNewIndex);
        }

        return firstNewIndex;
    }

    /// <summary>
    /// Hängt Dateien an die Playlist an, ohne die Wiedergabe zu starten – auch
    /// wenn gerade nichts geladen ist (z. B. für Mitschnitte des Recorders, die
    /// sonst in die laufende Aufnahme hineinspielen würden).
    /// </summary>
    /// <param name="paths">Datei- und Ordnerpfade.</param>
    /// <returns>Index des ersten neuen Titels oder -1.</returns>
    public int Append(IEnumerable<string> paths) => Playlist.Add(paths);

    /// <summary>
    /// Datei, die gerade abgespielt wird oder angehalten ist (vom Player geöffnet,
    /// darf daher nicht umgeschrieben werden), sonst <c>null</c>.
    /// </summary>
    public string? PlayingFilePath => Engine.State != PlayerState.Stopped ? Engine.CurrentSong?.FilePath : null;

    /// <summary>
    /// Entfernt einen Titel aus der Playlist (die Musikdatei bleibt unberührt).
    /// Wird der gerade geladene Titel entfernt, geht es mit dem nachrückenden
    /// Titel weiter – lief die Wiedergabe, wird er sofort abgespielt, sonst nur
    /// eingelegt. Gibt es keinen nachrückenden Titel, wird der Titel entladen.
    /// </summary>
    /// <param name="index">Position des Titels.</param>
    /// <returns>True, wenn ein Titel entfernt wurde.</returns>
    public bool RemoveTrack(int index)
    {
        if ((uint)index >= (uint)Playlist.Count)
        {
            return false;
        }

        bool wasCurrent = index == Playlist.CurrentIndex;
        bool wasPlaying = Engine.State == PlayerState.Playing;

        Playlist.RemoveAt(index);

        if (!wasCurrent)
        {
            return true;
        }

        // Der nachrückende Titel steht jetzt am selben Index
        Song? next = Playlist.Select(index);
        if (next is null)
        {
            Engine.Unload();
        }
        else
        {
            Engine.Load(next, autoPlay: wasPlaying);
        }

        return true;
    }

    /// <summary>
    /// Spielt den Playlist-Eintrag am Index.
    /// </summary>
    /// <param name="index">Index innerhalb der Playlist.</param>
    /// <returns>True, wenn der Titel geladen werden konnte.</returns>
    public bool PlayAt(int index)
    {
        if ((uint)index < (uint)Playlist.Count && isPlaybackBlocked(Playlist.Songs[index]))
        {
            return false;
        }

        Song? song = Playlist.Select(index);
        return song is not null && Engine.Load(song, autoPlay: true);
    }

    /// <summary>
    /// Startet bzw. setzt die Wiedergabe des geladenen Titels fort (Taste ▶) –
    /// außer bei einem CD-Titel, während die CD aufgenommen wird.
    /// </summary>
    /// <returns>True, wenn die Wiedergabe gestartet wurde.</returns>
    public bool Play()
    {
        // Läuft der Live-Eingang: zurück zur Kassette (wie der Wahlschalter am Verstärker)
        if (Engine.IsLive)
        {
            Engine.Unload();
            return restoreCassette(autoPlay: true);
        }

        if (isPlaybackBlocked(Engine.CurrentSong))
        {
            return false;
        }

        Engine.Play();
        return true;
    }

    /// <summary>
    /// Springt zum nächsten Titel (nach dem letzten wieder zum ersten; mit
    /// RANDOM zum bereits ausgewürfelten Zufallstitel).
    /// </summary>
    /// <returns>True bei Erfolg.</returns>
    public bool Next()
    {
        int index = Order.GetNextIndex();
        return index >= 0 && PlayAt(index);
    }

    /// <summary>
    /// Springt zum vorherigen Titel (vor dem ersten zum letzten; mit RANDOM
    /// zum zuvor gehörten Titel).
    /// </summary>
    /// <returns>True bei Erfolg.</returns>
    public bool Previous()
    {
        int index = Order.TakePreviousIndex();
        return index >= 0 && PlayAt(index);
    }

    /// <summary>
    /// Speichert die Playlist als Titelliste – je nach Erweiterung als Mixtape
    /// (*.mixtape) oder M3U-Playlist (*.m3u, *.m3u8). Danach trägt die
    /// Playlist den Dateinamen als Namen, und die Liste steht im Regal.
    /// </summary>
    /// <param name="filePath">Zieldatei.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Task des Speichervorgangs.</returns>
    public async Task SaveMixtapeAsync(string filePath, CancellationToken cancellationToken = default)
    {
        await PlaylistListFiles.SaveAsync(Playlist, filePath, cancellationToken);
        CurrentMixtapePath = Path.GetFullPath(filePath);
        Playlist.Name = Path.GetFileNameWithoutExtension(filePath);
        Mixtapes.Register(filePath);
    }

    /// <summary>
    /// Lädt ein Mixtape, eine M3U-Playlist oder ein Tape: Die bisherige Playlist wird ersetzt, nicht mehr
    /// vorhandene Titel werden übersprungen. Das Lesen der Datei läuft
    /// asynchron; die Fortsetzung erfolgt im Kontext des Aufrufers (in einer
    /// GUI also im UI-Thread), daher kein ConfigureAwait(false).
    /// </summary>
    /// <param name="filePath">Mixtape-Datei.</param>
    /// <param name="playImmediately">True: ersten Titel sofort abspielen.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Anzahl geladener und fehlender Titel.</returns>
    public async Task<MixtapeLoadResult> LoadMixtapeAsync(string filePath, bool playImmediately = true, CancellationToken cancellationToken = default)
    {
        if (MixtapePackage.IsPackage(filePath))
        {
            return await loadPackageAsync(filePath, playImmediately, cancellationToken);
        }

        MixtapeContent content = await PlaylistListFiles.LoadAsync(filePath, cancellationToken);
        Mixtapes.Register(filePath);

        Clear();
        CurrentMixtapePath = Path.GetFullPath(filePath);
        Playlist.Name = content.Name;
        if (content.FilePaths.Count > 0)
        {
            Enqueue(content.FilePaths, playImmediately);
        }

        return new MixtapeLoadResult(content.FilePaths.Count, content.MissingCount);
    }

    /// <summary>
    /// Nimmt die aktuelle Kassette als Tape-Paket (*.tape) auf: alle Titel
    /// werden samt Titelliste in eine Datei überspielt, die sich komplett
    /// weitergeben lässt – Musikdateien verlustfrei, Titel einer Audio-CD im
    /// gewählten Format (von der CD gelesen und umgewandelt). Läuft im
    /// Hintergrund; das Tape kommt anschließend ins Regal.
    /// </summary>
    /// <param name="filePath">Zieldatei.</param>
    /// <param name="progress">Optionaler Fortschrittsempfänger.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <param name="cdFormat">Format für Titel einer Audio-CD.</param>
    /// <returns>Task der Aufnahme.</returns>
    /// <exception cref="InvalidOperationException">Die Kassette ist leer oder die CD läuft gerade.</exception>
    public async Task RecordTapeAsync(string filePath, IProgress<TapeRecordingProgress>? progress = null,
        CancellationToken cancellationToken = default, AudioExportFormat cdFormat = AudioExportFormat.Aac)
    {
        string name = Path.GetFileNameWithoutExtension(filePath);
        await runRecordingAsync(songs => MixtapePackage.Record(songs, name, filePath, progress, cancellationToken, cdFormat), cancellationToken);
        Mixtapes.Register(filePath);
    }

    /// <summary>
    /// Speichert die aktuelle Kassette als einzelne Dateien plus Mixtape-Liste
    /// in einem Ordner (Titel einer Audio-CD im gewählten Format, alle anderen
    /// unverändert). Die Mixtape-Liste kommt anschließend ins Regal.
    /// </summary>
    /// <param name="folder">Zielordner (wird bei Bedarf angelegt).</param>
    /// <param name="name">Name des Mixtapes.</param>
    /// <param name="cdFormat">Format für Titel einer Audio-CD.</param>
    /// <param name="progress">Optionaler Fortschrittsempfänger.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Mixtape-Liste und geschriebene Dateien.</returns>
    /// <exception cref="InvalidOperationException">Die Kassette ist leer oder die CD läuft gerade.</exception>
    /// <example><c>CassetteExportResult result = await player.ExportCassetteAsync(@"C:\Musik\Album", "Album", AudioExportFormat.Flac);</c></example>
    public async Task<CassetteExportResult> ExportCassetteAsync(string folder, string name, AudioExportFormat cdFormat,
        IProgress<TapeRecordingProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        CassetteExportResult? result = null;
        await runRecordingAsync(songs => result = CassetteExporter.Export(songs, folder, name, cdFormat, progress, cancellationToken), cancellationToken);
        Mixtapes.Register(result!.MixtapePath);
        return result!;
    }

    /// <summary>
    /// Gemeinsamer Ablauf von Aufnahme und Export: Momentaufnahme der Titel,
    /// Prüfungen (leer, laufende CD) und Sperre der CD-Wiedergabe während der
    /// Arbeit im Hintergrund.
    /// </summary>
    /// <param name="work">Eigentliche Arbeit mit den Titeln (läuft im Hintergrund).</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Task des Vorgangs.</returns>
    private async Task runRecordingAsync(Action<Song[]> work, CancellationToken cancellationToken)
    {
        // Momentaufnahme im Aufruferthread (die Playlist ist nicht threadsicher)
        Song[] songs = [.. Playlist.Songs];
        if (songs.Length == 0)
        {
            throw new InvalidOperationException("The cassette is empty – there is nothing to record.");
        }

        // Eine laufende CD lässt sich nicht gleichzeitig lesen und abspielen
        bool fromAudioCd = Array.Exists(songs, static song => song is SongCdTrack);
        if (fromAudioCd && IsAudioCdPlaying)
        {
            throw new InvalidOperationException(StopAudioCdFirstMessage);
        }

        IsRecordingAudioCd = fromAudioCd;
        try
        {
            await Task.Run(() => work(songs), cancellationToken);
        }
        finally
        {
            IsRecordingAudioCd = false;
        }
    }

    /// <summary>
    /// Legt eine Audio-CD als Kassette ein und spielt den ersten Titel. Die CD
    /// erscheint nicht im Mixtape-Verzeichnis (sie ist nur da, solange sie im
    /// Laufwerk liegt).
    /// </summary>
    /// <param name="cd">Eingelegte Audio-CD.</param>
    /// <returns>True, wenn der erste Titel gestartet wurde.</returns>
    /// <example><c>player.LoadAudioCd(AudioCdDrives.Scan()[0]);</c></example>
    public bool LoadAudioCd(AudioCdInfo cd)
    {
        ArgumentNullException.ThrowIfNull(cd);

        // Während eine CD aufgenommen wird, bleibt die Kassette unverändert
        if (IsRecordingAudioCd)
        {
            PlaybackBlocked?.Invoke(this, AudioCdBusyMessage);
            return false;
        }

        Clear();
        Playlist.Name = cd.Name;
        return Enqueue(cd.TrackPaths, playImmediately: true) >= 0;
    }

    /// <summary>
    /// Übernimmt die Internet-Angaben einer Audio-CD: Sie gelten ab sofort für
    /// alle Titel dieser CD – auch für die, die schon auf der Kassette liegen.
    /// Stammt die Kassette von dieser CD, erhält sie den neuen Namen
    /// ("Interpret – Album").
    /// </summary>
    /// <param name="previous">CD mit den bisherigen Angaben (Name vor der Suche).</param>
    /// <param name="enriched">Dieselbe CD mit <see cref="AudioCdInfo.Metadata"/> und neuem Namen.</param>
    public void ApplyAudioCdMetadata(AudioCdInfo previous, AudioCdInfo enriched)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(enriched);
        if (enriched.Metadata is not { } metadata || enriched.Toc is not { } toc)
        {
            return;
        }

        AudioCdCatalog.Set(enriched.DriveRoot, toc, metadata);

        bool changed = false;
        foreach (Song song in Playlist.Songs)
        {
            if (song is SongCdTrack cdTrack && enriched.Contains(song.FilePath))
            {
                changed |= cdTrack.ApplyCdMetadata(metadata, toc);
            }
        }

        if (Playlist.Name == previous.Name)
        {
            Playlist.Name = enriched.Name;
        }

        if (changed)
        {
            AudioCdMetadataApplied?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Reagiert auf eine entnommene Audio-CD: Besteht die Kassette nur aus
    /// ihren Titeln, wird sie ausgeworfen (geleert); läuft sonst gerade ein
    /// Titel der CD, wird er entladen.
    /// </summary>
    /// <param name="cd">Entnommene CD.</param>
    public void EjectAudioCd(AudioCdInfo cd)
    {
        ArgumentNullException.ThrowIfNull(cd);
        AudioCdCatalog.Remove(cd.DriveRoot);

        if (Playlist.Count > 0 && Playlist.Songs.All(song => cd.Contains(song.FilePath)))
        {
            Clear();
        }
        else if (Engine.CurrentSong is { } current && cd.Contains(current.FilePath))
        {
            Engine.Unload();
        }
    }

    /// <summary>
    /// Beendet die Wiedergabe, leert die Playlist und schließt ein geöffnetes Tape.
    /// </summary>
    public void Clear()
    {
        CurrentMixtapePath = null;
        resumeSong = null;
        Engine.Unload();
        Playlist.Clear();
        releasePackage();
    }

    /// <summary>
    /// Hält den aktuellen Zustand für "Fortsetzen" fest: Kassette mit allen
    /// Titeln, aktueller Titel, Bandposition und Klangeinstellungen.
    /// </summary>
    /// <returns>Momentaufnahme des Players.</returns>
    /// <example>
    /// <code>PlayerSessionStore.Save(player.CaptureSession());</code>
    /// </example>
    public PlayerSession CaptureSession()
    {
        var tracks = new List<string>(Playlist.Count);
        foreach (Song song in Playlist.Songs)
        {
            tracks.Add(song.FilePath);
        }

        return new PlayerSession
        {
            MixtapePath = CurrentMixtapePath,
            Name = Playlist.Name,
            Tracks = tracks,
            TrackIndex = Playlist.CurrentIndex,
            TrackPath = Playlist.CurrentSong?.FilePath,
            // Läuft das Radio, gilt die gemerkte Stelle der Kassette
            PositionSeconds = Engine.IsLive && ReferenceEquals(resumeSong, Playlist.CurrentSong) ? resumePosition.TotalSeconds
                            : Engine.IsLoaded ? Engine.Position.TotalSeconds : 0.0,
            Volume = Engine.Volume,
            AutoLevel = Normalizer.Enabled,
            EqualizerPreset = Equalizer.PresetName,
            Random = Order.IsRandom,
            Repeat = Order.IsRepeat,
            AutoReverse = Order.IsAutoReverse
        };
    }

    /// <summary>
    /// Stellt einen gespeicherten Zustand wieder her. Die Klangeinstellungen
    /// gelten immer; die Kassette nur mit <paramref name="restoreCassette"/>.
    /// Der zuletzt gespielte Titel wird an der gespeicherten Bandposition
    /// eingelegt, aber nicht gestartet (wie ein Tapedeck nach dem
    /// Einschalten: ▶ drücken, und es geht weiter). Nicht mehr vorhandene
    /// Dateien werden übersprungen; fehlt ein Tape, entfallen nur dessen Titel.
    /// </summary>
    /// <param name="session">Gespeicherter Zustand.</param>
    /// <param name="restoreCassette">True: auch Kassette und Position wiederherstellen.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>True, wenn eine Kassette eingelegt wurde.</returns>
    public async Task<bool> RestoreSessionAsync(PlayerSession session, bool restoreCassette = true, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);

        Engine.Volume = session.Volume;
        Normalizer.Enabled = session.AutoLevel;
        Order.IsRandom = session.Random;
        Order.IsRepeat = session.Repeat;
        Order.IsAutoReverse = session.AutoReverse;
        if (session.EqualizerPreset is { } preset)
        {
            Equalizer.ApplyPreset(preset);
        }

        if (!restoreCassette || session.Tracks is not { Count: > 0 } tracks)
        {
            return false;
        }

        // Titel aus einem Tape: Tape im Hintergrund öffnen und über den virtuellen Pfad zuordnen
        MixtapePackage? package = await tryOpenPackageAsync(session.MixtapePath, cancellationToken);
        Dictionary<string, Song>? packagedSongs = null;
        if (package is not null)
        {
            packagedSongs = new Dictionary<string, Song>(package.Songs.Count, StringComparer.OrdinalIgnoreCase);
            foreach (Song song in package.Songs)
            {
                packagedSongs.TryAdd(song.FilePath, song);
            }
        }

        var songs = new List<Song>(tracks.Count);
        int currentIndex = -1;
        for (int index = 0; index < tracks.Count; index++)
        {
            string path = tracks[index];
            Song? song = packagedSongs is not null && packagedSongs.TryGetValue(path, out Song? packaged)
                ? packaged
                : File.Exists(path) && Song.TryCreate(path, out Song? file) ? file : null;

            if (song is null)
            {
                continue;
            }

            // Aktuellen Titel über Pfad und Index finden (fehlende Titel verschieben den Index)
            if (index == session.TrackIndex && string.Equals(path, session.TrackPath, StringComparison.OrdinalIgnoreCase))
            {
                currentIndex = songs.Count;
            }

            songs.Add(song);
        }

        if (songs.Count == 0)
        {
            package?.Dispose();
            return false;
        }

        Clear();
        currentPackage = package;
        CurrentMixtapePath = session.MixtapePath;
        Playlist.Name = session.Name;
        Playlist.AddSongs(songs);

        // Fehlt der zuletzt gespielte Titel, liegt die Kassette am Anfang bereit
        Song? current = Playlist.Select(currentIndex >= 0 ? currentIndex : 0);
        if (current is not null && Engine.Load(current, autoPlay: false) && currentIndex >= 0)
        {
            Engine.Seek(TimeSpan.FromSeconds(Math.Max(0.0, session.PositionSeconds)));
        }

        return true;
    }

    /// <summary>
    /// Gibt alle Ressourcen frei.
    /// </summary>
    public void Dispose()
    {
        Engine.SongEnded -= onSongEnded;
        Engine.LiveInputChanged -= onEngineLiveInputChanged;
        Spectrum.Dispose();
        Engine.Dispose();
        releasePackage();
    }

    /// <summary>
    /// Lädt ein Tape-Paket: Das Öffnen (Kopf prüfen, Inhaltsverzeichnis und
    /// Titelliste lesen) läuft im Hintergrund, das Übernehmen in die Playlist
    /// im Kontext des Aufrufers. Die Titel werden erst beim Abspielen einzeln
    /// in den Speicher entpackt.
    /// </summary>
    private async Task<MixtapeLoadResult> loadPackageAsync(string filePath, bool playImmediately, CancellationToken cancellationToken)
    {
        // Vollständiger Pfad: Die virtuellen Titelpfade müssen beim Fortsetzen wieder übereinstimmen
        string fullPath = Path.GetFullPath(filePath);
        MixtapePackage package = await Task.Run(() => MixtapePackage.Open(fullPath), cancellationToken);
        Mixtapes.Register(fullPath);

        Clear();
        currentPackage = package;
        CurrentMixtapePath = fullPath;
        Playlist.Name = package.Name;

        int firstIndex = Playlist.AddSongs(package.Songs);
        if (firstIndex >= 0 && (playImmediately || !Engine.IsLoaded))
        {
            PlayAt(firstIndex);
        }

        return new MixtapeLoadResult(package.Songs.Count, package.SkippedCount);
    }

    /// <summary>
    /// Öffnet ein Tape für die Wiederherstellung im Hintergrund. Fehlt die
    /// Datei oder ist sie unlesbar, wird <c>null</c> geliefert.
    /// </summary>
    /// <param name="filePath">Pfad der Quelle (Mixtape, Tape oder <c>null</c>).</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Geöffnetes Tape oder <c>null</c>.</returns>
    private static async Task<MixtapePackage?> tryOpenPackageAsync(string? filePath, CancellationToken cancellationToken)
    {
        if (filePath is null || !MixtapePackage.IsPackage(filePath) || !File.Exists(filePath))
        {
            return null;
        }

        try
        {
            return await Task.Run(() => MixtapePackage.Open(filePath), cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>
    /// Prüft, ob ein Titel gerade nicht abgespielt werden darf (CD-Titel
    /// während der Aufnahme einer CD), und meldet das.
    /// </summary>
    /// <param name="song">Abzuspielender Titel.</param>
    /// <returns>True, wenn die Wiedergabe verhindert wurde.</returns>
    private bool isPlaybackBlocked(Song? song)
    {
        if (!IsRecordingAudioCd || song is not SongCdTrack)
        {
            return false;
        }

        PlaybackBlocked?.Invoke(this, AudioCdBusyMessage);
        return true;
    }

    /// <summary>
    /// Schließt das aktuell geöffnete Tape-Paket.
    /// </summary>
    private void releasePackage()
    {
        currentPackage?.Dispose();
        currentPackage = null;
    }

    /// <summary>
    /// Schaltet am Titelende automatisch weiter (REPEAT, RANDOM und AUTO
    /// REVERSE berücksichtigt <see cref="PlaybackOrder"/>); endet die
    /// Kassette, wird <see cref="PlaylistFinished"/> gemeldet.
    /// </summary>
    /// <summary>
    /// Legt nach dem Live-Eingang wieder die Kassette ein: den gemerkten Titel an
    /// der gemerkten Stelle, sonst den aktuellen Titel der Playlist.
    /// </summary>
    /// <param name="autoPlay">True: Wiedergabe gleich starten.</param>
    /// <returns>True, wenn ein Titel geladen wurde.</returns>
    private bool restoreCassette(bool autoPlay)
    {
        Song? song = resumeSong is not null && Playlist.Songs.Contains(resumeSong) ? resumeSong : Playlist.CurrentSong;
        TimeSpan position = ReferenceEquals(song, resumeSong) ? resumePosition : TimeSpan.Zero;
        resumeSong = null;

        if (song is null || isPlaybackBlocked(song) || !Engine.Load(song, autoPlay: false))
        {
            return false;
        }

        if (position > TimeSpan.Zero)
        {
            Engine.Seek(position);
        }

        if (autoPlay)
        {
            Engine.Play();
        }

        return true;
    }

    /// <summary>
    /// Live-Eingang gestartet oder beendet: Anzeigenamen zurücksetzen und weitermelden.
    /// </summary>
    private void onEngineLiveInputChanged(object? sender, EventArgs e)
    {
        if (!Engine.IsLive)
        {
            LiveInputName = string.Empty;
            LiveInputTitle = string.Empty;
        }

        LiveInputChanged?.Invoke(this, EventArgs.Empty);
    }

    private void onSongEnded(object? sender, SongEventArgs e)
    {
        int nextIndex = Order.GetFollowingIndex();
        if (nextIndex >= 0)
        {
            PlayAt(nextIndex);
        }
        else
        {
            PlaylistFinished?.Invoke(this, EventArgs.Empty);
        }
    }
}
