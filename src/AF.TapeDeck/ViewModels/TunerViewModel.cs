using System.ComponentModel;
using System.Net.Http;
using System.Windows.Input;
using System.Windows.Threading;
using AF.TapeDeck.Core;
using AF.TapeDeck.Core.Radio;
using AF.TapeDeck.Infrastructure;

namespace AF.TapeDeck.ViewModels;

/// <summary>
/// Ein Senderspeicher (Taste 1–16) des Tuners.
/// </summary>
public sealed class TunerPresetViewModel : ObservableObject
{
    /// <summary>
    /// Erstellt den Speicherplatz.
    /// </summary>
    /// <param name="index">Platz 0–15.</param>
    /// <param name="select">Wird beim Drücken der Taste mit dem Platz aufgerufen.</param>
    public TunerPresetViewModel(int index, Action<int> select)
    {
        Index = index;
        SelectCommand = new RelayCommand(() => select(index));
    }

    /// <summary>Platz 0–15.</summary>
    public int Index { get; }

    /// <summary>Tastenbeschriftung "1"–"8".</summary>
    public string Number => (Index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Gespeicherter Sender oder <c>null</c>.</summary>
    public RadioStation? Station
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(Name));
            }
        }
    }

    /// <summary>Name unter der Taste ("—" für einen leeren Speicher).</summary>
    public string Name => Station?.Name ?? "—";

    /// <summary>Zustand der LED (gesetzt nur über <see cref="SetActive"/>).</summary>
    private bool isLit;

    /// <summary>
    /// True, wenn dieser Speicher gerade läuft (LED der Taste). Der Setter
    /// verwirft Werte der Taste selbst: Die LED folgt nur dem Tuner.
    /// </summary>
    public bool IsActive
    {
        get => isLit;
        set => OnPropertyChanged();
    }

    /// <summary>Setzt die LED der Taste (nur der Tuner).</summary>
    /// <param name="isActive">True: leuchtet.</param>
    internal void SetActive(bool isActive)
    {
        if (isLit != isActive)
        {
            isLit = isActive;
            OnPropertyChanged(nameof(IsActive));
        }
    }

    /// <summary>Taste gedrückt.</summary>
    public ICommand SelectCommand { get; }
}

/// <summary>
/// Radio-Tuner: Sender suchen, abspielen, in 16 Speichern ablegen. Der Ton
/// läuft über den Live-Eingang des Players (<see cref="AudioPlayer.PlayLive"/>),
/// also durch Lautstärke, Equalizer, AUTO LEVEL und Spektrum des Decks.
/// Der aktuelle Titel kommt aus den ICY-Metadaten im Strom und erscheint genau
/// dann, wenn er zu hören ist. Den gehörten Ton und den Titel gibt der Tuner an
/// seinen Ausgang (<see cref="RadioOutput"/>) weiter – dort nimmt der Recorder auf.
/// <para>
/// Bedienung wie bei einem HiFi-Tuner: Speichertaste = Sender einschalten;
/// MEMORY und danach eine Speichertaste = aktuellen Sender dort ablegen;
/// der Drehknopf blättert durch die Speicher.
/// </para>
/// </summary>
public sealed class TunerViewModel : ObservableObject, IDisposable
{
    /// <summary>Takt für Instrumente und Lampen.</summary>
    private static readonly TimeSpan DisplayInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>Player mit Live-Eingang.</summary>
    private readonly AudioPlayer player;

    /// <summary>Gespeicherte Einstellungen (Speicher, letzter Sender).</summary>
    private readonly RadioSettings settings;

    /// <summary>Takt für Instrumente und Lampen.</summary>
    private readonly DispatcherTimer displayTimer;

    /// <summary>Ausgang für den Recorder (Ton und Titel).</summary>
    private readonly RadioOutput output;

    /// <summary>Sendersuche (bei Bedarf angelegt).</summary>
    private RadioBrowserClient? searchClient;

    /// <summary>Laufender Empfang oder <c>null</c>.</summary>
    private RadioStream? stream;

    /// <summary>Bricht einen laufenden Verbindungsaufbau ab (bei erneutem Senderwechsel).</summary>
    private CancellationTokenSource? tuneCancellation;

    /// <summary>True, während auf einen neuen Sender umgeschaltet wird (Meldungen des Players dabei übergehen).</summary>
    private bool isTuning;

    /// <summary>Zähler für das Blinken und den Suchlauf des TUNING-Zeigers.</summary>
    private int animationTick;

    /// <summary>Schaltet nach dem Drehen des Knopfs um, sobald er kurz stillsteht (nicht bei jeder Raste).</summary>
    private readonly DispatcherTimer knobSettleTimer;

    /// <summary>Speicher, auf dem der Knopf gerade steht (-1 = keiner).</summary>
    private int knobPresetIndex = -1;

    /// <summary>
    /// Erstellt den Tuner (ausgeschaltet bleibt er stumm, bis ein Sender gewählt wird).
    /// </summary>
    /// <param name="player">Player.</param>
    /// <param name="output">Ausgang für den Recorder.</param>
    public TunerViewModel(AudioPlayer player, RadioOutput output)
    {
        this.player = player;
        this.output = output;
        settings = RadioSettingsStore.Load();
        output.Changed += onOutputChanged;

        var presets = new TunerPresetViewModel[RadioSettings.PresetCount];
        for (int index = 0; index < presets.Length; index++)
        {
            presets[index] = new TunerPresetViewModel(index, onPresetPressed) { Station = settings.Presets[index] };
        }

        Presets = presets;
        MemoryCommand = new RelayCommand(() => IsMemoryArmed = !IsMemoryArmed, () => CurrentStation is not null);

        CurrentStation = settings.LastStation;
        CurrentPresetIndex = settings.LastPresetIndex;
        refreshStationTexts();
        StatusText = CurrentStation is null ? "PRESS SEARCH TO FIND STATIONS" : "STANDBY – PRESS A PRESET KEY";

        player.LiveInputChanged += onPlayerLiveInputChanged;
        knobSettleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        knobSettleTimer.Tick += onKnobSettled;
        displayTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = DisplayInterval };
        displayTimer.Tick += onDisplayTick;
        displayTimer.Start();
    }

    /// <summary>Meldung an die Ansicht (Titel, Text, Art).</summary>
    public event Action<string, string, DeckMessageKind>? MessageRequested;


    /// <summary>Die 16 Senderspeicher (zwei Reihen à acht Tasten).</summary>
    public IReadOnlyList<TunerPresetViewModel> Presets { get; }

    /// <summary>Taste MEMORY: Speichermodus ein/aus.</summary>
    public ICommand MemoryCommand { get; }

    /// <summary>Gewählter Sender (läuft oder in Bereitschaft) oder <c>null</c>.</summary>
    public RadioStation? CurrentStation { get; private set => SetProperty(ref field, value); }

    /// <summary>Speicherplatz des gewählten Senders (0–15) oder -1.</summary>
    public int CurrentPresetIndex
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(KnobValue));
                OnPropertyChanged(nameof(PresetText));
                OnPropertyChanged(nameof(ChannelText));
                for (int index = 0; index < Presets.Count; index++)
                {
                    Presets[index].SetActive(index == value && IsOnAir);
                }
            }
        }
    } = -1;

    /// <summary>
    /// Stellung des TUNING-Knopfs (0–15 = Speicher). Drehen zeigt den Speicher
    /// sofort an und schaltet auf seinen Sender, sobald der Knopf kurz stillsteht.
    /// </summary>
    public double KnobValue
    {
        get => knobPresetIndex >= 0 ? knobPresetIndex : Math.Max(CurrentPresetIndex, 0);
        set
        {
            int index = (int)Math.Round(Math.Clamp(value, 0, RadioSettings.PresetCount - 1));
            if (index == (int)KnobValue)
            {
                return;
            }

            knobPresetIndex = index;
            OnPropertyChanged();
            StatusText = $"P{index + 1}  {settings.Presets[index]?.Name.ToUpperInvariant() ?? "EMPTY"}";
            knobSettleTimer.Stop();
            knobSettleTimer.Start();
        }
    }

    /// <summary>Speicheranzeige im Display, z. B. "P3" (leer ohne Speicherplatz).</summary>
    public string PresetText => CurrentPresetIndex >= 0 ? $"P{CurrentPresetIndex + 1}" : string.Empty;

    /// <summary>Anzeige unter dem Knopf, z. B. "CH 03/16".</summary>
    public string ChannelText => CurrentPresetIndex >= 0 ? $"CH {CurrentPresetIndex + 1:00}/{RadioSettings.PresetCount}" : $"CH --/{RadioSettings.PresetCount}";

    /// <summary>Sendername in Großbuchstaben.</summary>
    public string StationText { get; private set => SetProperty(ref field, value); } = "NO STATION";

    /// <summary>Aktueller Titel ("♪ …") bzw. Zustand (z. B. "CONNECTING …").</summary>
    public string StatusText { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>Schlagwörter, z. B. "POP · CHARTS".</summary>
    public string GenreText { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>Format, z. B. "MP3 128 KBIT/S".</summary>
    public string FormatText { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>Ländercode, z. B. "DE".</summary>
    public string CountryText { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>Lampe LIVE: der Sender läuft und Ton kommt an.</summary>
    public bool IsOnAir { get; private set => SetProperty(ref field, value); }

    /// <summary>Lampe ● REC: der Recorder nimmt vom Tuner auf.</summary>
    public bool IsRecording => output.IsRecording;

    /// <summary>Lampe BUFFER: es wird vorgepuffert (Verbindungsaufbau oder Aussetzer).</summary>
    public bool IsBuffering { get; private set => SetProperty(ref field, value); }

    /// <summary>Anzeige "BUFFER 75%".</summary>
    public string BufferText { get; private set => SetProperty(ref field, value); } = "BUFFER";

    /// <summary>Speichermodus: die nächste Speichertaste legt den aktuellen Sender ab.</summary>
    public bool IsMemoryArmed { get; private set => SetProperty(ref field, value); }

    /// <summary>Zustand der Lampe MEMORY (gesetzt nur vom Takt).</summary>
    private bool memoryLampLit;

    /// <summary>
    /// Lampe MEMORY (blinkt im Speichermodus). Der Setter verwirft Werte der
    /// Taste selbst – die Lampe folgt nur dem Tuner.
    /// </summary>
    public bool IsMemoryLampOn
    {
        get => memoryLampLit;
        set => OnPropertyChanged();
    }

    /// <summary>Instrument SIGNAL: Füllstand des Empfangspuffers (0..1).</summary>
    public double SignalLevel { get; private set => SetProperty(ref field, value); }

    /// <summary>Instrument TUNING: 0.5 = abgestimmt; pendelt beim Verbindungsaufbau.</summary>
    public double TuningLevel { get; private set => SetProperty(ref field, value); } = 0.5;

    /// <summary>Text unter SIGNAL, z. B. "100%".</summary>
    public string SignalText { get; private set => SetProperty(ref field, value); } = "--";

    /// <summary>Text unter TUNING: "LOCK", "SEEK" oder "--".</summary>
    public string TuningText { get; private set => SetProperty(ref field, value); } = "--";

    /// <summary>Stellung des Zeigers auf der Senderskala (0..1).</summary>
    public double DialPosition { get; private set => SetProperty(ref field, value); } = 0.5;

    /// <summary>Stellen der gespeicherten Sender auf der Skala (Marken).</summary>
    public IReadOnlyList<double> DialMarks { get; private set => SetProperty(ref field, value); } = [];

    /// <summary>
    /// Sucht Sender in der Datenbank radio-browser.info.
    /// </summary>
    /// <param name="searchText">Suchbegriff.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Gefundene Sender.</returns>
    /// <exception cref="HttpRequestException">Datenbank nicht erreichbar.</exception>
    public Task<IReadOnlyList<RadioStation>> SearchAsync(string searchText, CancellationToken cancellationToken)
    {
        searchClient ??= new RadioBrowserClient();
        return searchClient.SearchAsync(searchText, cancellationToken);
    }

    /// <summary>
    /// Schaltet einen Sender ein (aus der Suche oder einem Speicher). Der
    /// Verbindungsaufbau läuft im Hintergrund; ein erneuter Wechsel bricht ihn ab.
    /// </summary>
    /// <param name="station">Sender.</param>
    /// <param name="presetIndex">Speicherplatz oder -1.</param>
    public void TuneTo(RadioStation station, int presetIndex = -1)
    {
        ArgumentNullException.ThrowIfNull(station);
        IsMemoryArmed = false;

        if (presetIndex < 0)
        {
            presetIndex = Array.FindIndex(settings.Presets, stored => stored?.StreamUrl == station.StreamUrl);
        }

        CurrentStation = station;
        CurrentPresetIndex = presetIndex;
        refreshStationTexts();
        rememberLastStation();
        _ = tuneAsync(station);
    }

    /// <summary>
    /// Schaltet den zuletzt gehörten Sender ein (beim Einschalten des Tuners).
    /// Ohne gemerkten Sender bleibt der Tuner stumm und zeigt den Hinweis auf SEARCH.
    /// </summary>
    public void TuneToLastStation()
    {
        if (CurrentStation is { } station)
        {
            TuneTo(station, CurrentPresetIndex);
        }
    }

    /// <summary>
    /// Verbindet sich mit dem Sender und schaltet den Player auf ihn um.
    /// </summary>
    /// <param name="station">Sender.</param>
    /// <returns>Task des Umschaltens.</returns>
    private async Task tuneAsync(RadioStation station)
    {
        tuneCancellation?.Cancel();
        tuneCancellation?.Dispose();
        var cancellation = new CancellationTokenSource();
        tuneCancellation = cancellation;
        StatusText = "CONNECTING …";
        output.Update(station.Name, isOnAir: false, currentTitle: null);

        RadioStream newStream;
        try
        {
            newStream = await RadioStream.StartAsync(RadioStream.DefaultFfmpegPath, new Uri(station.StreamUrl), cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            // Inzwischen ein anderer Sender gewählt
            return;
        }
        catch (Exception ex) when (ex is FileNotFoundException or ArgumentException or UriFormatException or HttpRequestException
                                   or InvalidOperationException or Win32Exception)
        {
            if (!cancellation.IsCancellationRequested)
            {
                StatusText = "NO SIGNAL";
                MessageRequested?.Invoke("Station not available", $"{station.Name} cannot be played right now.\n{ex.Message}", DeckMessageKind.Warning);
            }

            return;
        }

        // Während des Verbindens anders entschieden (anderer Sender, Tuner aus). Sender sind
        // Records: Vergleich nach Wert – derselbe Sender aus Speicher und "zuletzt gehört"
        // sind zwei Instanzen, aber derselbe Sender.
        if (cancellation.IsCancellationRequested || !Equals(CurrentStation, station))
        {
            newStream.Dispose();
            return;
        }

        // Umschalten: der Player meldet dabei das Ende des alten Senders – das gilt nicht als "Deck übernimmt"
        RadioStream? oldStream = stream;
        isTuning = true;
        bool started;
        try
        {
            started = player.PlayLive(newStream, station.Name);
        }
        finally
        {
            isTuning = false;
        }

        if (oldStream is not null)
        {
            oldStream.Failed -= onStreamFailed;
            oldStream.TitleChanged -= onStreamTitleChanged;
            oldStream.Dispose();
        }

        if (!started)
        {
            newStream.Dispose();
            stream = null;
            StatusText = "NO SIGNAL";
            output.Update(string.Empty, isOnAir: false, currentTitle: null);
            return;
        }

        stream = newStream;
        newStream.Tap = output.Publish;
        newStream.Failed += onStreamFailed;
        newStream.TitleChanged += onStreamTitleChanged;
    }

    /// <summary>
    /// Schaltet das Radio ab (z. B. beim Ausschalten des Tuners): Läuft er über
    /// den Player, kehrt dieser zur Kassette zurück.
    /// </summary>
    public void TurnOff()
    {
        IsMemoryArmed = false;
        tuneCancellation?.Cancel();
        if (stream is not null && ReferenceEquals(player.Engine.LiveInput, stream))
        {
            player.StopLive();
        }

        releaseStream("STANDBY – PRESS A PRESET KEY");
    }

    /// <summary>
    /// Schaltet ab und gibt alle Ressourcen frei.
    /// </summary>
    public void Dispose()
    {
        displayTimer.Stop();
        displayTimer.Tick -= onDisplayTick;
        knobSettleTimer.Stop();
        knobSettleTimer.Tick -= onKnobSettled;
        player.LiveInputChanged -= onPlayerLiveInputChanged;
        output.Changed -= onOutputChanged;
        tuneCancellation?.Cancel();
        tuneCancellation?.Dispose();
        tuneCancellation = null;
        TurnOff();
        searchClient?.Dispose();
    }

    /// <summary>
    /// Der Knopf steht still: auf den Speicher schalten, auf dem er steht.
    /// </summary>
    private void onKnobSettled(object? sender, EventArgs e)
    {
        knobSettleTimer.Stop();
        int index = knobPresetIndex;
        knobPresetIndex = -1;
        if (index >= 0 && index != CurrentPresetIndex)
        {
            onPresetPressed(index);
        }

        OnPropertyChanged(nameof(KnobValue));
    }

    /// <summary>
    /// Speichertaste: im Speichermodus den aktuellen Sender ablegen, sonst den gespeicherten Sender einschalten.
    /// </summary>
    /// <param name="index">Speicherplatz 0–15.</param>
    private void onPresetPressed(int index)
    {
        if (IsMemoryArmed && CurrentStation is { } current)
        {
            storePreset(index, current);
            return;
        }

        if (settings.Presets[index] is { } station)
        {
            TuneTo(station, index);
        }
        else
        {
            StatusText = $"P{index + 1} EMPTY – MEMORY, THEN THIS KEY STORES A STATION";
        }
    }

    /// <summary>
    /// Verschiebt einen Senderspeicher an eine andere Stelle (Preset-Liste per
    /// Drag-and-drop). Die Speicher dazwischen rücken nach; leere Plätze wandern
    /// mit. Die LED folgt dem laufenden Sender an seinen neuen Platz.
    /// </summary>
    /// <param name="fromIndex">Bisheriger Platz 0–15.</param>
    /// <param name="insertionIndex">Einfügeposition 0–16 (vor diesem Platz; 16 = ans Ende).</param>
    public void MovePreset(int fromIndex, int insertionIndex)
    {
        RadioStation?[] stored = settings.Presets;
        if ((uint)fromIndex >= (uint)stored.Length)
        {
            return;
        }

        // Durch das Herausnehmen rücken alle späteren Plätze um eins nach vorn
        int toIndex = Math.Clamp(insertionIndex > fromIndex ? insertionIndex - 1 : insertionIndex, 0, stored.Length - 1);
        if (toIndex == fromIndex)
        {
            return;
        }

        // Im Array verschieben (ohne neue Liste): Bereich dazwischen um einen Platz versetzen
        RadioStation? moved = stored[fromIndex];
        if (fromIndex < toIndex)
        {
            Array.Copy(stored, fromIndex + 1, stored, fromIndex, toIndex - fromIndex);
        }
        else
        {
            Array.Copy(stored, toIndex, stored, toIndex + 1, fromIndex - toIndex);
        }

        stored[toIndex] = moved;
        for (int index = Math.Min(fromIndex, toIndex); index <= Math.Max(fromIndex, toIndex); index++)
        {
            Presets[index].Station = stored[index];
        }

        // Der gewählte Sender steht jetzt ggf. auf einem anderen Platz (Anzeige "P3", Knopf, LED)
        if (CurrentStation is { } current)
        {
            CurrentPresetIndex = Array.FindIndex(stored, station => station?.StreamUrl == current.StreamUrl);
        }

        updatePresetLamps();
        rememberLastStation();
    }

    /// <summary>
    /// Legt einen Sender in einem Speicher ab und speichert die Einstellungen.
    /// </summary>
    /// <param name="index">Speicherplatz.</param>
    /// <param name="station">Sender.</param>
    private void storePreset(int index, RadioStation station)
    {
        // Ein Sender steht nur in einem Speicher: alten Platz freigeben
        for (int other = 0; other < settings.Presets.Length; other++)
        {
            if (other != index && settings.Presets[other]?.StreamUrl == station.StreamUrl)
            {
                settings.Presets[other] = null;
                Presets[other].Station = null;
            }
        }

        settings.Presets[index] = station;
        Presets[index].Station = station;
        IsMemoryArmed = false;
        CurrentPresetIndex = index;
        rememberLastStation();
        refreshDialMarks();
        StatusText = $"STORED ON P{index + 1}";
    }

    /// <summary>
    /// Merkt sich den gewählten Sender für den nächsten Start und speichert.
    /// </summary>
    private void rememberLastStation()
    {
        settings.LastStation = CurrentStation;
        settings.LastPresetIndex = CurrentPresetIndex;
        RadioSettingsStore.Save(settings);
    }

    /// <summary>
    /// Aktualisiert Sendername, Genre, Format, Land und Zeigerstellung.
    /// </summary>
    private void refreshStationTexts()
    {
        RadioStation? station = CurrentStation;
        StationText = station?.Name.ToUpperInvariant() ?? "NO STATION";
        GenreText = station?.GenreText ?? string.Empty;
        FormatText = station?.FormatText ?? string.Empty;
        CountryText = station?.CountryCode ?? string.Empty;
        if (station is not null)
        {
            DialPosition = RadioDial.PositionOf(station);
        }

        refreshDialMarks();
    }

    /// <summary>
    /// Berechnet die Marken der gespeicherten Sender auf der Skala.
    /// </summary>
    private void refreshDialMarks() =>
        DialMarks = settings.Presets.Where(station => station is not null).Select(station => RadioDial.PositionOf(station!)).ToArray();

    /// <summary>
    /// Ein neuer Titel ist zu hören (aus dem Wiedergabe-Thread): anzeigen und weitergeben.
    /// </summary>
    private void onStreamTitleChanged(object? sender, string? title) =>
        displayTimer.Dispatcher.InvokeAsync(() =>
        {
            if (!ReferenceEquals(sender, stream))
            {
                return;
            }

            player.LiveInputTitle = title ?? string.Empty;
            StatusText = title is null ? "ON AIR" : "♪ " + title.ToUpperInvariant();
            output.Update(CurrentStation?.Name ?? string.Empty, IsOnAir, title);
        });

    /// <summary>
    /// Zustand des Ausgangs geändert (z. B. Recorder nimmt auf): Lampe REC nachführen.
    /// </summary>
    private void onOutputChanged(object? sender, EventArgs e) => OnPropertyChanged(nameof(IsRecording));

    /// <summary>
    /// Gibt den Empfang frei und zeigt einen Zustand an.
    /// </summary>
    /// <param name="status">Anzeige danach.</param>
    private void releaseStream(string status)
    {
        if (stream is not null)
        {
            stream.Failed -= onStreamFailed;
            stream.TitleChanged -= onStreamTitleChanged;
            stream.Tap = null;
            stream.Dispose();
            stream = null;
            StatusText = status;
        }

        IsOnAir = false;
        IsBuffering = false;
        output.Update(string.Empty, isOnAir: false, currentTitle: null);
        updatePresetLamps();
    }

    /// <summary>
    /// Der Player hat den Live-Eingang gewechselt: Hat das Deck übernommen (▶,
    /// Titelwahl), ist dieser Sender nicht mehr auf Sendung.
    /// </summary>
    private void onPlayerLiveInputChanged(object? sender, EventArgs e)
    {
        if (!isTuning && stream is not null && !ReferenceEquals(player.Engine.LiveInput, stream))
        {
            releaseStream("STANDBY – PRESS A PRESET KEY");
        }
    }

    /// <summary>
    /// Der Empfang ist ausgefallen (aus dem Lesethread): im UI-Thread abschalten und melden.
    /// </summary>
    private void onStreamFailed(object? sender, string reason) =>
        displayTimer.Dispatcher.InvokeAsync(() =>
        {
            if (!ReferenceEquals(sender, stream))
            {
                return;
            }

            if (ReferenceEquals(player.Engine.LiveInput, stream))
            {
                player.StopLive();
            }

            releaseStream("NO SIGNAL");
            MessageRequested?.Invoke("No signal", $"{CurrentStation?.Name ?? "The station"} is not available right now.\n{reason}", DeckMessageKind.Warning);
        });

    /// <summary>
    /// Takt: Lampen, Puffer, Instrumente und das Blinken von MEMORY.
    /// </summary>
    private void onDisplayTick(object? sender, EventArgs e)
    {
        animationTick++;
        bool memoryLit = IsMemoryArmed && animationTick / 4 % 2 == 0;
        if (memoryLit != memoryLampLit)
        {
            memoryLampLit = memoryLit;
            OnPropertyChanged(nameof(IsMemoryLampOn));
        }

        RadioStream? current = stream;
        if (current is null)
        {
            SignalLevel = 0;
            TuningLevel = 0.5;
            SignalText = "--";
            TuningText = "--";
            BufferText = "BUFFER";
            return;
        }

        bool buffering = current.IsBuffering;
        IsBuffering = buffering;
        bool onAir = !buffering && current.HasReceivedAudio;
        if (onAir != IsOnAir)
        {
            IsOnAir = onAir;
            updatePresetLamps();
            output.Update(CurrentStation?.Name ?? string.Empty, onAir, current.CurrentTitle);
            if (onAir && StatusText.StartsWith("CONNECTING", StringComparison.Ordinal))
            {
                StatusText = "ON AIR";
            }
        }

        double fill = Math.Clamp(current.BufferedDuration / TimeSpan.FromSeconds(6), 0, 1);
        SignalLevel = fill;
        SignalText = $"{fill * 100:0}%";
        BufferText = $"BUFFER {current.BufferLevel * 100:0}%";

        // TUNING: beim Verbindungsaufbau sucht der Zeiger, danach steht er in der Mitte
        TuningLevel = onAir ? 0.5 : 0.5 + Math.Sin(animationTick * 0.35) * 0.35;
        TuningText = onAir ? "LOCK" : "SEEK";
    }

    /// <summary>
    /// LED der Speichertasten: nur der laufende Speicher leuchtet.
    /// </summary>
    private void updatePresetLamps()
    {
        for (int index = 0; index < Presets.Count; index++)
        {
            Presets[index].SetActive(index == CurrentPresetIndex && IsOnAir);
        }
    }
}
