using AF.TapeDeck.Core.Recording;

namespace AF.TapeDeck.Core.Radio;

/// <summary>
/// Ausgang des Radio-Tuners für den Recorder – wie die Aufnahmebuchse eines
/// Tuners: Der Tuner speist den gerade gehörten Ton (vor Equalizer und
/// Lautstärke) und den aktuellen Titel ein, der Recorder schließt sich mit
/// <see cref="Connect"/> an. Ist kein Sender eingeschaltet, kommt kein Ton.
/// Lebt so lange wie der Player, damit der Recorder unabhängig vom
/// Ein- und Ausschalten des Tuners angeschlossen bleiben kann.
/// </summary>
/// <example>
/// <code>
/// using IAudioCapture capture = tunerOutput.Connect(pcm => Console.WriteLine(pcm.Length));
/// string? title = tunerOutput.CurrentTitle;   // z. B. "a-ha - Take On Me"
/// </code>
/// </example>
public sealed class RadioOutput
{
    /// <summary>Angeschlossener Empfänger oder <c>null</c>.</summary>
    private volatile CaptureDataHandler? listener;

    /// <summary>Der Zustand des Tuners hat sich geändert (Sender, Titel, Aufnahme); im UI-Thread.</summary>
    public event EventHandler? Changed;

    /// <summary>Name des eingeschalteten Senders oder leer.</summary>
    public string StationName { get; private set; } = string.Empty;

    /// <summary>Gerade zu hörender Titel (z. B. "a-ha - Take On Me") oder <c>null</c>.</summary>
    public string? CurrentTitle { get; private set; }

    /// <summary>
    /// True, solange der aktuelle Abschnitt Werbung oder eine Senderkennung ist
    /// (<see cref="RadioAdDetector"/>); der Recorder nimmt ihn dann nicht auf.
    /// Wird aus dem Aufnahme-Thread gelesen.
    /// </summary>
    public bool IsAdvertisement => isAdvertisement;

    /// <summary>Wert von <see cref="IsAdvertisement"/> (threadübergreifend gelesen).</summary>
    private volatile bool isAdvertisement;

    /// <summary>True, solange ein Sender läuft.</summary>
    public bool IsOnAir { get; private set; }

    /// <summary>True, solange der Recorder vom Tuner aufnimmt (Lampe REC am Tuner).</summary>
    public bool IsRecording { get; private set; }

    /// <summary>
    /// Schließt einen Empfänger an (ein bereits angeschlossener wird ersetzt).
    /// </summary>
    /// <param name="handler">Empfängt den Ton im Wiedergabe-Thread; muss schnell sein.</param>
    /// <returns>Der Anschluss; Dispose trennt ihn.</returns>
    public IAudioCapture Connect(CaptureDataHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        listener = handler;
        return new Connection(this, handler);
    }

    /// <summary>
    /// Speist Ton ein (vom Tuner, im Wiedergabe-Thread).
    /// </summary>
    /// <param name="pcm">PCM-Daten im Format des Recorders.</param>
    public void Publish(ReadOnlySpan<byte> pcm) => listener?.Invoke(pcm);

    /// <summary>
    /// Meldet Sender und Titel (vom Tuner, im UI-Thread).
    /// </summary>
    /// <param name="stationName">Sender oder leer.</param>
    /// <param name="isOnAir">True, wenn er läuft.</param>
    /// <param name="currentTitle">Aktueller Titel oder <c>null</c>.</param>
    public void Update(string stationName, bool isOnAir, string? currentTitle)
    {
        if (StationName == stationName && IsOnAir == isOnAir && CurrentTitle == currentTitle)
        {
            return;
        }

        StationName = stationName;
        IsOnAir = isOnAir;
        CurrentTitle = currentTitle;
        isAdvertisement = isOnAir && RadioAdDetector.IsAdvertisement(currentTitle, stationName);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Meldet, ob der Recorder gerade vom Tuner aufnimmt (vom Recorder, im UI-Thread).
    /// </summary>
    /// <param name="isRecording">True während der Aufnahme.</param>
    public void SetRecording(bool isRecording)
    {
        if (IsRecording != isRecording)
        {
            IsRecording = isRecording;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Ein angeschlossener Empfänger; Dispose trennt ihn (nur, wenn er noch angeschlossen ist).
    /// </summary>
    /// <param name="output">Ausgang.</param>
    /// <param name="handler">Empfänger.</param>
    private sealed class Connection(RadioOutput output, CaptureDataHandler handler) : IAudioCapture
    {
        /// <inheritdoc/>
        public event EventHandler<Exception>? Failed
        {
            add { }
            remove { }
        }

        /// <inheritdoc/>
        public void Dispose() => Interlocked.CompareExchange(ref output.listener, null, handler);
    }
}
