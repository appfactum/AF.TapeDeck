using AF.TapeDeck.Core.Dsp;
using AF.TapeDeck.Core.Playback;

namespace AF.TapeDeck.Core.Analysis;

/// <summary>
/// Spectrum-Analyzer und VU-Meter: ermittelt rund 30-mal pro Sekunde die
/// Bandpegel sowie die Kanalpegel links/rechts des
/// laufenden Titels und glättet sie ballistisch (sofortiger Anstieg, gebremster
/// Abfall, Peak-Hold). Eine Oberfläche muss die Werte nur noch zeichnen.
/// Nach Pause/Stop laufen die Pegel sanft aus; danach ruht der Timer.
/// </summary>
public sealed class SpectrumAnalyzer : PlayerComponent, IDisposable
{
    /// <summary>Abfallrate der Pegel pro Frame.</summary>
    private const float BarRelease = 0.06f;

    /// <summary>Abfallrate der Peak-Marker pro Frame.</summary>
    private const float PeakRelease = 0.008f;

    /// <summary>Untere Grenze der VU-Skala in dB (0 dB = Vollaussteuerung).</summary>
    private const float VuMinDb = -48f;

    /// <summary>Abfallrate der VU-Balken pro Frame (ruhiger als beim Spektrum).</summary>
    private const float VuRelease = 0.035f;

    /// <summary>Unterhalb dieses Pegels gilt ein Band als nicht mehr sichtbar.</summary>
    private const float VisibilityThreshold = 0.001f;

    /// <summary>Bildintervall (≈ 30 Bilder pro Sekunde).</summary>
    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(33);

    private readonly PlaybackEngine engine;
    private readonly float[] rawLevels;
    private readonly float[] levels;
    private readonly float[] peakLevels;
    private readonly Timer frameTimer;
    private readonly Lock timerLock = new();
    private bool timerRunning;
    private bool disposed;

    /// <summary>Verhindert, dass sich Frames bei ausgelastetem UI-Thread stauen.</summary>
    private int framePending;

    /// <summary>
    /// Erstellt den Analyzer für die angegebene Engine.
    /// </summary>
    /// <param name="engine">Wiedergabe-Engine, deren Signal analysiert wird.</param>
    public SpectrumAnalyzer(PlaybackEngine engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        this.engine = engine;

        BandCount = engine.SpectrumBandCount;
        rawLevels = new float[BandCount];
        levels = new float[BandCount];
        peakLevels = new float[BandCount];

        frameTimer = new Timer(onFrameTimer);
        engine.StateChanged += onEngineStateChanged;
    }

    /// <summary>Anzahl der Frequenzbänder.</summary>
    public int BandCount { get; }

    /// <summary>Geglättete Pegel je Band (0..1).</summary>
    public IReadOnlyList<float> Levels => levels;

    /// <summary>Peak-Hold-Pegel je Band (0..1).</summary>
    public IReadOnlyList<float> PeakLevels => peakLevels;

    /// <summary>VU-Pegel links (Effektivwert, 0..1 entsprechend −48..0 dB).</summary>
    public float LeftLevel { get; private set; }

    /// <summary>VU-Pegel rechts (Effektivwert, 0..1 entsprechend −48..0 dB).</summary>
    public float RightLevel { get; private set; }

    /// <summary>Spitzenwert-Anzeige links (Peak-Hold, 0..1).</summary>
    public float LeftPeak { get; private set; }

    /// <summary>Spitzenwert-Anzeige rechts (Peak-Hold, 0..1).</summary>
    public float RightPeak { get; private set; }

    /// <summary>Neue Pegel liegen vor (≈ 30-mal pro Sekunde während der Anzeige).</summary>
    public event EventHandler? LevelsUpdated;

    /// <summary>
    /// Gibt den Timer frei und meldet sich von der Engine ab.
    /// </summary>
    public void Dispose()
    {
        engine.StateChanged -= onEngineStateChanged;
        lock (timerLock)
        {
            disposed = true;
            frameTimer.Dispose();
        }
    }

    /// <summary>
    /// Startet die Analyse, sobald die Wiedergabe beginnt.
    /// </summary>
    private void onEngineStateChanged(object? sender, EventArgs e)
    {
        if (engine.State == PlayerState.Playing)
        {
            setTimerRunning(true);
        }
    }

    /// <summary>
    /// Startet oder stoppt den Bild-Timer.
    /// </summary>
    /// <param name="run">True zum Starten.</param>
    private void setTimerRunning(bool run)
    {
        lock (timerLock)
        {
            if (disposed || timerRunning == run)
            {
                return;
            }

            timerRunning = run;
            frameTimer.Change(run ? FrameInterval : Timeout.InfiniteTimeSpan, FrameInterval);
        }
    }

    /// <summary>
    /// Timer-Rückruf: stellt die Berechnung im Ereignis-Kontext zu.
    /// </summary>
    private void onFrameTimer(object? state)
    {
        if (Interlocked.Exchange(ref framePending, 1) == 0)
        {
            PostEvent(processFrame);
        }
    }

    /// <summary>
    /// Berechnet ein Bild: FFT-Pegel holen (oder Null bei Pause), ballistisch
    /// glätten, Ereignis auslösen und den Timer anhalten, sobald alles ausgelaufen ist.
    /// </summary>
    private void processFrame()
    {
        Volatile.Write(ref framePending, 0);

        SpectrumTapSampleProvider? tap = engine.SpectrumTap;
        bool playing = engine.State == PlayerState.Playing && tap is not null;

        ChannelLevels channelLevels = default;
        if (playing)
        {
            tap!.ComputeBands(rawLevels);
            channelLevels = tap.ReadChannelLevels();
        }
        else
        {
            Array.Clear(rawLevels);
        }

        // VU-Meter: Effektivwert als Balken (Anstieg sofort, Abfall gebremst),
        // Spitzenwert als langsam fallende Markierung
        LeftLevel = MathF.Max(toVuScale(channelLevels.RmsLeft), LeftLevel - VuRelease);
        RightLevel = MathF.Max(toVuScale(channelLevels.RmsRight), RightLevel - VuRelease);
        LeftPeak = MathF.Max(MathF.Max(LeftPeak - PeakRelease, toVuScale(channelLevels.PeakLeft)), LeftLevel);
        RightPeak = MathF.Max(MathF.Max(RightPeak - PeakRelease, toVuScale(channelLevels.PeakRight)), RightLevel);

        bool anyVisible = LeftPeak > VisibilityThreshold || RightPeak > VisibilityThreshold;
        for (int band = 0; band < BandCount; band++)
        {
            // Anstieg sofort, Abfall gebremst; Peak fällt langsamer und nie unter den Pegel
            levels[band] = MathF.Max(rawLevels[band], levels[band] - BarRelease);
            peakLevels[band] = MathF.Max(peakLevels[band] - PeakRelease, levels[band]);
            anyVisible |= peakLevels[band] > VisibilityThreshold;
        }

        LevelsUpdated?.Invoke(this, EventArgs.Empty);

        if (!playing && !anyVisible)
        {
            setTimerRunning(false);
        }
    }

    /// <summary>
    /// Rechnet eine lineare Amplitude in die VU-Skala um (−48..0 dB → 0..1).
    /// </summary>
    /// <param name="amplitude">Lineare Amplitude.</param>
    /// <returns>Skalenwert 0..1.</returns>
    private static float toVuScale(float amplitude)
    {
        float db = 20f * MathF.Log10(MathF.Max(amplitude, 1e-6f));
        return Math.Clamp((db - VuMinDb) / -VuMinDb, 0f, 1f);
    }
}
