using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using AF.TapeDeck.Core.Dsp;
using AF.TapeDeck.Core.Effects;
using AF.TapeDeck.Core.Songs;

namespace AF.TapeDeck.Core.Playback;

/// <summary>
/// Wiedergabe-Engine: lädt Titel, baut je Titel die Signalkette auf
/// (Decoder → Effekte → Lautstärke → Spektrum-Abgriff → Ausgabe) und steuert
/// Wiedergabe, Spulen und Lautstärke. Statt eines Titels kann auch ein
/// Live-Eingang laufen (<see cref="LoadLive"/>, z. B. der Radio-Tuner) – mit
/// derselben Kette, also mit Equalizer, AUTO LEVEL, Lautstärke und Spektrum. Alle Zustandsänderungen werden über
/// Ereignisse gemeldet – in GUI-Anwendungen automatisch im UI-Thread
/// (siehe <see cref="PlayerComponent"/>).
/// </summary>
public sealed class PlaybackEngine : PlayerComponent, IDisposable
{
    /// <summary>Intervall der Positionsmeldungen während der Wiedergabe.</summary>
    private static readonly TimeSpan PositionInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>Effekte in Ketten-Reihenfolge.</summary>
    private readonly AudioEffect[] effects;

    /// <summary>Treibt <see cref="PositionChanged"/>; läuft nur während der Wiedergabe.</summary>
    private readonly Timer positionTimer;

    private WaveOutEvent? outputDevice;
    private WaveStream? reader;

    /// <summary>Laufender Live-Eingang oder <c>null</c> (die Engine gibt ihn nicht frei – das macht sein Besitzer).</summary>
    private IWaveProvider? liveInput;
    private VolumeSampleProvider? volumeStage;

    /// <summary>True, wenn das nächste PlaybackStopped durch Stop() ausgelöst wurde (nicht Titelende).</summary>
    private bool stopRequested;

    /// <summary>Verhindert, dass sich Positionsmeldungen bei ausgelastetem UI-Thread stauen.</summary>
    private int positionTickPending;

    private bool disposed;

    /// <summary>
    /// Erstellt die Engine.
    /// </summary>
    /// <param name="effects">Effekte in der gewünschten Ketten-Reihenfolge.</param>
    /// <param name="spectrumBandCount">Anzahl der Frequenzbänder für den Spektrum-Abgriff.</param>
    public PlaybackEngine(IEnumerable<AudioEffect> effects, int spectrumBandCount = 20)
    {
        ArgumentNullException.ThrowIfNull(effects);
        ArgumentOutOfRangeException.ThrowIfLessThan(spectrumBandCount, 1);

        this.effects = [.. effects];
        SpectrumBandCount = spectrumBandCount;
        positionTimer = new Timer(onPositionTimer);
    }

    /// <summary>Ein Titel wurde geladen bzw. entladen (<c>Song</c> = <c>null</c>).</summary>
    public event EventHandler<SongEventArgs>? CurrentSongChanged;

    /// <summary>Der Wiedergabezustand hat sich geändert.</summary>
    public event EventHandler? StateChanged;

    /// <summary>Die Wiedergabeposition hat sich geändert (periodisch und nach Sprüngen).</summary>
    public event EventHandler? PositionChanged;

    /// <summary>Die Lautstärke hat sich geändert.</summary>
    public event EventHandler? VolumeChanged;

    /// <summary>Ein Titel ist regulär bis zum Ende gelaufen (nicht bei Stop).</summary>
    public event EventHandler<SongEventArgs>? SongEnded;

    /// <summary>Ein Titel konnte nicht geladen oder abgespielt werden.</summary>
    public event EventHandler<PlaybackFailedEventArgs>? PlaybackFailed;

    /// <summary>Ein Live-Eingang wurde gestartet oder beendet (siehe <see cref="LiveInput"/>).</summary>
    public event EventHandler? LiveInputChanged;

    /// <summary>Die Ausgabe des Live-Eingangs ist ausgefallen (z. B. Audiogerät entfernt).</summary>
    public event EventHandler<Exception>? LiveInputFailed;

    /// <summary>Anzahl der Frequenzbänder des Spektrum-Abgriffs.</summary>
    public int SpectrumBandCount { get; }

    /// <summary>Aktuell geladener Titel oder <c>null</c>.</summary>
    public Song? CurrentSong { get; private set; }

    /// <summary>True, wenn ein Titel geladen ist (nicht bei einem Live-Eingang).</summary>
    public bool IsLoaded => reader is not null;

    /// <summary>Laufender Live-Eingang (z. B. Radio) oder <c>null</c>.</summary>
    public IWaveProvider? LiveInput => liveInput;

    /// <summary>True, solange ein Live-Eingang statt eines Titels läuft.</summary>
    public bool IsLive => liveInput is not null;

    /// <summary>Aktuelle Wiedergabeposition.</summary>
    public TimeSpan Position => reader?.CurrentTime ?? TimeSpan.Zero;

    /// <summary>Gesamtdauer des geladenen Titels.</summary>
    public TimeSpan Duration => reader?.TotalTime ?? TimeSpan.Zero;

    /// <summary>
    /// Aktueller Wiedergabezustand. Der Positions-Timer läuft nur während der
    /// Wiedergabe (keine CPU-Last im Leerlauf).
    /// </summary>
    public PlayerState State
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            positionTimer.Change(value == PlayerState.Playing ? PositionInterval : Timeout.InfiniteTimeSpan, PositionInterval);
            RaiseEvent(() => StateChanged?.Invoke(this, EventArgs.Empty));
        }
    }

    /// <summary>
    /// Lautstärke 0..1 (linearer Reglerwert). Intern wird eine quadratische,
    /// gehörgerechte Kennlinie angewendet. Wirkt sofort und bleibt über
    /// Titelwechsel erhalten.
    /// </summary>
    public float Volume
    {
        get;
        set
        {
            float clamped = Math.Clamp(value, 0f, 1f);
            if (clamped == field)
            {
                return;
            }

            field = clamped;
            applyVolume();
            RaiseEvent(() => VolumeChanged?.Invoke(this, EventArgs.Empty));
        }
    } = 0.8f;

    /// <summary>Spektrum-Abgriff des geladenen Titels (für den <see cref="Analysis.SpectrumAnalyzer"/>).</summary>
    internal SpectrumTapSampleProvider? SpectrumTap { get; private set; }

    /// <summary>
    /// Lädt einen Titel und baut die Signalkette auf. Ein zuvor geladener
    /// Titel wird dabei entladen.
    /// </summary>
    /// <param name="song">Zu ladender Titel.</param>
    /// <param name="autoPlay">True: Wiedergabe sofort starten.</param>
    /// <returns>True bei Erfolg; bei Fehlern wird <see cref="PlaybackFailed"/> ausgelöst.</returns>
    public bool Load(Song song, bool autoPlay = true)
    {
        ArgumentNullException.ThrowIfNull(song);
        ObjectDisposedException.ThrowIf(disposed, this);

        releaseOutput();

        try
        {
            reader = song.CreateReader();

            // Effektkette: jeder Effekt erzeugt seinen Prozessor passend zum Format
            ISampleProvider chain = reader.ToSampleProvider();
            foreach (AudioEffect effect in effects)
            {
                chain = effect.Attach(chain);
            }

            volumeStage = new VolumeSampleProvider(chain);
            applyVolume();

            // Abgriff am Ende: Analyzer und Ohr "sehen" dasselbe Signal
            SpectrumTap = new SpectrumTapSampleProvider(volumeStage, SpectrumBandCount);

            outputDevice = new WaveOutEvent();
            outputDevice.PlaybackStopped += onDevicePlaybackStopped;
            outputDevice.Init(SpectrumTap);
        }
        catch (Exception ex)
        {
            releaseOutput();
            setCurrentSong(null);
            RaiseEvent(() => PlaybackFailed?.Invoke(this, new PlaybackFailedEventArgs(song, ex)));
            return false;
        }

        setCurrentSong(song);
        raisePositionChanged();

        if (autoPlay)
        {
            Play();
        }

        return true;
    }

    /// <summary>
    /// Spielt einen Live-Eingang (z. B. einen Radiostrom) über die Signalkette
    /// ab; ein geladener Titel wird dabei entladen. Ein Live-Eingang hat keine
    /// Länge und keine Position: Spulen ist nicht möglich, <see cref="Stop"/>
    /// beendet ihn. Er endet außerdem, sobald ein Titel geladen wird
    /// (<see cref="LiveInputChanged"/>).
    /// </summary>
    /// <param name="source">Tonquelle; bleibt im Besitz des Aufrufers.</param>
    /// <returns>True bei Erfolg; sonst wird <see cref="LiveInputFailed"/> ausgelöst.</returns>
    public bool LoadLive(IWaveProvider source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ObjectDisposedException.ThrowIf(disposed, this);

        releaseOutput();
        setCurrentSong(null);

        try
        {
            ISampleProvider chain = source.ToSampleProvider();
            foreach (AudioEffect effect in effects)
            {
                chain = effect.Attach(chain);
            }

            volumeStage = new VolumeSampleProvider(chain);
            applyVolume();
            SpectrumTap = new SpectrumTapSampleProvider(volumeStage, SpectrumBandCount);

            outputDevice = new WaveOutEvent();
            outputDevice.PlaybackStopped += onDevicePlaybackStopped;
            outputDevice.Init(SpectrumTap);
            liveInput = source;
        }
        catch (Exception ex)
        {
            releaseOutput();
            RaiseEvent(() => LiveInputFailed?.Invoke(this, ex));
            return false;
        }

        RaiseEvent(() => LiveInputChanged?.Invoke(this, EventArgs.Empty));
        raisePositionChanged();
        Play();
        return true;
    }

    /// <summary>
    /// Entlädt den aktuellen Titel und gibt alle Audio-Ressourcen frei.
    /// </summary>
    public void Unload()
    {
        releaseOutput();
        setCurrentSong(null);
        raisePositionChanged();
    }

    /// <summary>
    /// Startet bzw. setzt die Wiedergabe fort. Steht die Position am
    /// Titelende, beginnt der Titel von vorn.
    /// </summary>
    public void Play()
    {
        if (outputDevice is null || (reader is null && liveInput is null))
        {
            return;
        }

        if (reader is not null && reader.Position >= reader.Length)
        {
            reader.Position = 0;
            resetEffects();
        }

        outputDevice.Play();
        State = PlayerState.Playing;
    }

    /// <summary>
    /// Hält die Wiedergabe an.
    /// </summary>
    public void Pause()
    {
        if (outputDevice is null || State != PlayerState.Playing)
        {
            return;
        }

        outputDevice.Pause();
        State = PlayerState.Paused;
    }

    /// <summary>
    /// Wechselt zwischen Wiedergabe und Pause.
    /// </summary>
    public void TogglePlayPause()
    {
        if (State == PlayerState.Playing)
        {
            Pause();
        }
        else
        {
            Play();
        }
    }

    /// <summary>
    /// Stoppt die Wiedergabe und setzt die Position an den Anfang.
    /// </summary>
    public void Stop()
    {
        // Ein Live-Eingang lässt sich nicht zurückspulen: Stop beendet ihn
        if (liveInput is not null)
        {
            Unload();
            return;
        }

        if (outputDevice is null || reader is null)
        {
            return;
        }

        // Nur ein laufendes/pausiertes Gerät meldet anschließend PlaybackStopped
        if (outputDevice.PlaybackState != PlaybackState.Stopped)
        {
            stopRequested = true;
            outputDevice.Stop();
        }

        reader.CurrentTime = TimeSpan.Zero;
        resetEffects();
        State = PlayerState.Stopped;
        raisePositionChanged();
    }

    /// <summary>
    /// Springt zu einer absoluten Position (auf gültige Grenzen begrenzt).
    /// </summary>
    /// <param name="position">Zielposition.</param>
    public void Seek(TimeSpan position)
    {
        if (reader is null)
        {
            return;
        }

        TimeSpan total = reader.TotalTime;
        reader.CurrentTime = position < TimeSpan.Zero ? TimeSpan.Zero : position > total ? total : position;

        // Effektpuffer leeren, damit nichts von der alten Stelle nachklingt
        resetEffects();
        raisePositionChanged();
    }

    /// <summary>
    /// Spult relativ zur aktuellen Position (negativ = zurück).
    /// </summary>
    /// <param name="offset">Zeitversatz.</param>
    public void SeekBy(TimeSpan offset)
    {
        if (reader is not null)
        {
            Seek(reader.CurrentTime + offset);
        }
    }

    /// <summary>
    /// Gibt alle Ressourcen frei.
    /// </summary>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        releaseOutput();
        positionTimer.Dispose();
        disposed = true;
    }

    /// <summary>
    /// Setzt den aktuellen Titel und meldet die Änderung.
    /// </summary>
    /// <param name="song">Neuer Titel oder <c>null</c>.</param>
    private void setCurrentSong(Song? song)
    {
        CurrentSong = song;
        RaiseEvent(() => CurrentSongChanged?.Invoke(this, new SongEventArgs(song)));
    }

    /// <summary>
    /// Überträgt die Lautstärke mit quadratischer Kennlinie auf die Lautstärke-Stufe.
    /// </summary>
    private void applyVolume()
    {
        if (volumeStage is not null)
        {
            volumeStage.Volume = Volume * Volume;
        }
    }

    /// <summary>
    /// Leert den Zustand aller Effektprozessoren.
    /// </summary>
    private void resetEffects()
    {
        foreach (AudioEffect effect in effects)
        {
            effect.ResetState();
        }
    }

    /// <summary>
    /// Gibt Gerät, Decoder und Prozessoren frei (Gerät zuerst).
    /// </summary>
    private void releaseOutput()
    {
        if (outputDevice is not null)
        {
            outputDevice.PlaybackStopped -= onDevicePlaybackStopped;
            outputDevice.Dispose();
            outputDevice = null;
        }

        reader?.Dispose();
        reader = null;

        foreach (AudioEffect effect in effects)
        {
            effect.Detach();
        }

        volumeStage = null;
        SpectrumTap = null;
        stopRequested = false;
        State = PlayerState.Stopped;

        if (liveInput is not null)
        {
            liveInput = null;
            RaiseEvent(() => LiveInputChanged?.Invoke(this, EventArgs.Empty));
        }
    }

    /// <summary>
    /// Meldet eine Positionsänderung im Ereignis-Kontext.
    /// </summary>
    private void raisePositionChanged() =>
        RaiseEvent(() => PositionChanged?.Invoke(this, EventArgs.Empty));

    /// <summary>
    /// Rückruf von NAudio (ggf. aus dem Wiedergabe-Thread). Die Verarbeitung
    /// erfolgt immer asynchron, da das Gerät in seinem eigenen Rückruf nicht
    /// entsorgt werden darf (z. B. beim automatischen Weiterschalten).
    /// </summary>
    private void onDevicePlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (sender is WaveOutEvent device)
        {
            PostEvent(() => handleDeviceStopped(device, e));
        }
    }

    /// <summary>
    /// Unterscheidet Titelende, manuellen Stop und Fehler und meldet das Ergebnis.
    /// </summary>
    /// <param name="device">Auslösendes Gerät.</param>
    /// <param name="e">Ereignisdaten von NAudio.</param>
    private void handleDeviceStopped(WaveOutEvent device, StoppedEventArgs e)
    {
        // Veraltete Meldung eines bereits entsorgten Geräts ignorieren
        if (!ReferenceEquals(device, outputDevice))
        {
            return;
        }

        bool manualStop = stopRequested;
        stopRequested = false;

        State = PlayerState.Stopped;
        raisePositionChanged();

        // Live-Eingang: Ausgabe ausgefallen → melden und beenden
        if (liveInput is not null)
        {
            if (e.Exception is not null)
            {
                LiveInputFailed?.Invoke(this, e.Exception);
            }

            Unload();
            return;
        }

        Song? song = CurrentSong;
        if (song is null)
        {
            return;
        }

        if (e.Exception is not null)
        {
            PlaybackFailed?.Invoke(this, new PlaybackFailedEventArgs(song, e.Exception));
        }
        else if (!manualStop)
        {
            SongEnded?.Invoke(this, new SongEventArgs(song));
        }
    }

    /// <summary>
    /// Timer-Rückruf: stellt eine Positionsmeldung zu (höchstens eine gleichzeitig ausstehend).
    /// </summary>
    private void onPositionTimer(object? state)
    {
        if (Interlocked.Exchange(ref positionTickPending, 1) != 0)
        {
            return;
        }

        PostEvent(() =>
        {
            Volatile.Write(ref positionTickPending, 0);
            PositionChanged?.Invoke(this, EventArgs.Empty);
        });
    }
}
