using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wave;

namespace AF.TapeDeck.Core.Recording;

/// <summary>
/// Empfänger der aufgenommenen Daten (wird im Aufnahme-Thread aufgerufen).
/// </summary>
/// <param name="pcm">Audiodaten im Aufnahmeformat; nur während des Aufrufs gültig.</param>
public delegate void CaptureDataHandler(ReadOnlySpan<byte> pcm);

/// <summary>
/// Mitschnitt über WASAPI-Loopback in einem festen Format (44,1 kHz, 16 Bit,
/// Stereo – Windows wandelt Abtastrate und Format selbst um):
/// <list type="bullet">
/// <item><see cref="StartProcessAsync"/>: nur der Ton einer Anwendung samt
/// Unterprozessen (Windows 11).</item>
/// <item><see cref="StartSystemMix"/>: alles, was auf dem Standardgerät
/// ausgegeben wird (jede Windows-Version).</item>
/// </list>
/// Ein eigener Thread wartet auf die Daten der Audio-Engine. Gibt die
/// Anwendung zeitweise nichts aus (manche Anwendungen schließen ihren Stream
/// in Pausen), füllt der Mitschnitt die Lücke mit Stille auf – so bleibt die
/// Pausenerkennung zuverlässig, und die Pegelanzeige fällt ab.
/// </summary>
/// <example>
/// <code>
/// using AudioCaptureSession capture = await AudioCaptureSession.StartProcessAsync(processId, pcm => splitter.Process(pcm, null));
/// capture.Failed += (_, error) => Console.WriteLine(error.Message);
/// </code>
/// </example>
public sealed class AudioCaptureSession : IAudioCapture
{
    /// <summary>Puffergröße der Audio-Engine (1 s, in 100-ns-Einheiten) – fängt Aussetzer des Threads ab; die Latenz spielt beim Aufnehmen keine Rolle.</summary>
    private const long BufferDuration = 10_000_000;

    /// <summary>Wartezeit auf neue Daten, bevor Stille ergänzt wird.</summary>
    private const int WaitTimeoutMilliseconds = 100;

    /// <summary>Lücke ohne Daten, ab der Stille ergänzt wird.</summary>
    private static readonly TimeSpan GapBeforeSilence = TimeSpan.FromMilliseconds(250);

    /// <summary>Aufnahmeformat: 44,1 kHz, 16 Bit, Stereo (wie Audio-CD; passt zu allen Encodern).</summary>
    public static WaveFormat Format { get; } = new(44100, 16, 2);

    /// <summary>Audioclient (initialisiert).</summary>
    private readonly AudioClient audioClient;

    /// <summary>Empfänger der Daten.</summary>
    private readonly CaptureDataHandler handler;

    /// <summary>Signal der Audio-Engine: neue Daten liegen bereit.</summary>
    private readonly EventWaitHandle dataReady = new(false, EventResetMode.AutoReset);

    /// <summary>Beendet den Thread.</summary>
    private readonly CancellationTokenSource stopping = new();

    /// <summary>Aufnahme-Thread.</summary>
    private readonly Thread captureThread;

    /// <summary>1, sobald <see cref="Dispose"/> aufgerufen wurde (0 = aktiv).</summary>
    private int disposeState;

    /// <summary>
    /// True, wenn <see cref="Dispose"/> im Aufnahme-Thread selbst aufgerufen wurde
    /// (z. B. aus der Ausfallmeldung): Dann gibt der Thread beim Verlassen der
    /// Schleife auch die Signale frei.
    /// </summary>
    private bool isDisposedOnCaptureThread;

    /// <summary>Puffer für ergänzte Stille (100 ms, nur Nullen).</summary>
    private readonly byte[] silenceBlock = new byte[Format.AverageBytesPerSecond / 10];

    /// <summary>Arbeitspuffer für die Daten eines Pakets.</summary>
    private byte[] packetBuffer = new byte[Format.AverageBytesPerSecond / 10];

    /// <summary>
    /// Erstellt den Mitschnitt für einen aktivierten Audioclient und startet den Thread.
    /// </summary>
    /// <param name="audioClient">Audioclient (noch nicht initialisiert).</param>
    /// <param name="handler">Empfänger der Daten.</param>
    /// <param name="description">Bezeichnung der Quelle (für den Thread-Namen).</param>
    /// <param name="failedHandler">Empfänger von Ausfällen (vor dem Start angemeldet, damit kein früher Ausfall verloren geht).</param>
    private AudioCaptureSession(AudioClient audioClient, CaptureDataHandler handler, string description, EventHandler<Exception>? failedHandler)
    {
        this.audioClient = audioClient;
        this.handler = handler;
        Failed += failedHandler;

        try
        {
            // Loopback mit Ereignissteuerung; Windows wandelt Abtastrate und Format um (AUTOCONVERTPCM)
            audioClient.Initialize(AudioClientShareMode.Shared,
                AudioClientStreamFlags.Loopback | AudioClientStreamFlags.EventCallback
                    | AudioClientStreamFlags.AutoConvertPcm | AudioClientStreamFlags.SrcDefaultQuality,
                BufferDuration, 0, Format, Guid.Empty);
            audioClient.SetEventHandle(dataReady.SafeWaitHandle.DangerousGetHandle());
        }
        catch
        {
            // Unvollständig erzeugt: eigene Ressourcen freigeben, den Audioclient räumt der Aufrufer ab
            dataReady.Dispose();
            stopping.Dispose();
            throw;
        }

        captureThread = new Thread(captureLoop)
        {
            IsBackground = true,
            Name = $"AF.TapeDeck recorder ({description})",
            Priority = ThreadPriority.AboveNormal
        };
        audioClient.Start();
        captureThread.Start();
    }

    /// <summary>
    /// Der Mitschnitt ist ausgefallen (z. B. Gerät entfernt); der Thread ist beendet.
    /// Wird im Aufnahme-Thread ausgelöst.
    /// </summary>
    public event EventHandler<Exception>? Failed;

    /// <summary>
    /// Startet den Mitschnitt einer Anwendung (Windows 11).
    /// </summary>
    /// <param name="processId">Prozess der Anwendung; Unterprozesse (z. B. der Audiodienst eines Browsers) sind eingeschlossen.</param>
    /// <param name="handler">Empfänger der Daten.</param>
    /// <param name="failedHandler">Empfänger von Ausfällen (optional).</param>
    /// <returns>Der laufende Mitschnitt.</returns>
    public static async Task<AudioCaptureSession> StartProcessAsync(int processId, CaptureDataHandler handler,
        EventHandler<Exception>? failedHandler = null)
    {
        ArgumentNullException.ThrowIfNull(handler);

        // Aktivierung in einem MTA-Thread: Der Audioclient wird später im eigenen Aufnahme-Thread benutzt
        IAudioClient client = await Task.Run(() => ProcessLoopbackActivator.ActivateAsync(processId)).ConfigureAwait(false);
        return createStarted(new AudioClient(client), handler, $"process {processId}", failedHandler);
    }

    /// <summary>
    /// Startet den Mitschnitt des gesamten Tons des Standard-Wiedergabegeräts.
    /// </summary>
    /// <param name="handler">Empfänger der Daten.</param>
    /// <param name="failedHandler">Empfänger von Ausfällen (optional).</param>
    /// <returns>Der laufende Mitschnitt.</returns>
    public static AudioCaptureSession StartSystemMix(CaptureDataHandler handler, EventHandler<Exception>? failedHandler = null)
    {
        ArgumentNullException.ThrowIfNull(handler);

        using var enumerator = new MMDeviceEnumerator();
        using MMDevice device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        return createStarted(device.AudioClient, handler, "system", failedHandler);
    }

    /// <summary>
    /// Erstellt und startet den Mitschnitt; schlägt das fehl, wird der Audioclient freigegeben.
    /// </summary>
    /// <param name="audioClient">Audioclient (noch nicht initialisiert).</param>
    /// <param name="handler">Empfänger der Daten.</param>
    /// <param name="description">Bezeichnung der Quelle.</param>
    /// <param name="failedHandler">Empfänger von Ausfällen.</param>
    /// <returns>Der laufende Mitschnitt.</returns>
    private static AudioCaptureSession createStarted(AudioClient audioClient, CaptureDataHandler handler, string description,
        EventHandler<Exception>? failedHandler)
    {
        try
        {
            return new AudioCaptureSession(audioClient, handler, description, failedHandler);
        }
        catch
        {
            audioClient.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Beendet den Mitschnitt und wartet auf das Ende des Threads. Darf aus jedem
    /// Thread aufgerufen werden – auch aus dem UI-Thread: Den Audioclient stoppt und
    /// freigibt ausschließlich der Aufnahme-Thread (siehe <see cref="releaseAudioClient"/>).
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposeState, 1) != 0)
        {
            return;
        }

        stopping.Cancel();
        dataReady.Set();
        if (Thread.CurrentThread == captureThread)
        {
            // Aufruf aus dem Aufnahme-Thread (Ausfallmeldung): Er räumt beim Verlassen der Schleife selbst auf
            isDisposedOnCaptureThread = true;
            return;
        }

        captureThread.Join();
        dataReady.Dispose();
        stopping.Dispose();
    }

    /// <summary>
    /// Stoppt den Audioclient und gibt ihn frei – im Aufnahme-Thread, also im
    /// selben COM-Apartment (MTA), in dem er benutzt wurde. Aus dem UI-Thread (STA)
    /// aufgerufen, scheitern diese Aufrufe je nach Audioclient mit einer
    /// InvalidCastException, die früher das ganze Programm beendet hat.
    /// </summary>
    private void releaseAudioClient()
    {
        try
        {
            audioClient.Stop();
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidComObjectException)
        {
            // Gerät bereits entfernt oder Client unbrauchbar – nichts mehr zu stoppen
        }

        try
        {
            audioClient.Dispose();
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or InvalidComObjectException)
        {
            // Freigabe gescheitert: Der Laufzeit-Wrapper wird mit dem Objekt aufgeräumt
        }
    }

    /// <summary>
    /// Aufnahme-Thread: holt alle bereitliegenden Pakete ab und ergänzt bei
    /// längerem Ausbleiben Stille.
    /// </summary>
    private void captureLoop()
    {
        CancellationToken token = stopping.Token;
        var silenceClock = Stopwatch.StartNew();
        try
        {
            AudioCaptureClient captureClient = audioClient.AudioCaptureClient;
            while (!token.IsCancellationRequested)
            {
                bool signalled = dataReady.WaitOne(WaitTimeoutMilliseconds);
                if (token.IsCancellationRequested)
                {
                    break;
                }

                if (signalled && readPackets(captureClient))
                {
                    silenceClock.Restart();
                }
                else if (silenceClock.Elapsed >= GapBeforeSilence)
                {
                    // Keine Daten: die verstrichene Zeit als Stille weitergeben
                    deliverSilence(silenceClock.Elapsed);
                    silenceClock.Restart();
                }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or ObjectDisposedException)
        {
            if (!token.IsCancellationRequested)
            {
                Failed?.Invoke(this, ex);
            }
        }
        finally
        {
            // Audioclient im eigenen Thread stoppen und freigeben (nie im UI-Thread)
            releaseAudioClient();
            if (isDisposedOnCaptureThread)
            {
                dataReady.Dispose();
                stopping.Dispose();
            }
        }
    }

    /// <summary>
    /// Liest alle bereitliegenden Pakete und reicht sie weiter.
    /// </summary>
    /// <param name="captureClient">Capture-Client.</param>
    /// <returns>True, wenn Daten kamen.</returns>
    private bool readPackets(AudioCaptureClient captureClient)
    {
        int blockAlign = Format.BlockAlign;
        bool hasData = false;
        while (captureClient.GetNextPacketSize() > 0)
        {
            IntPtr data = captureClient.GetBuffer(out int frameCount, out AudioClientBufferFlags flags);
            int byteCount = frameCount * blockAlign;
            if (packetBuffer.Length < byteCount)
            {
                packetBuffer = new byte[byteCount];
            }

            if ((flags & AudioClientBufferFlags.Silent) != 0)
            {
                // Laut Audio-Engine Stille: Puffer nicht lesen, sondern Nullen liefern
                Array.Clear(packetBuffer, 0, byteCount);
            }
            else
            {
                Marshal.Copy(data, packetBuffer, 0, byteCount);
            }

            captureClient.ReleaseBuffer(frameCount);
            handler(packetBuffer.AsSpan(0, byteCount));
            hasData |= byteCount > 0;
        }

        return hasData;
    }

    /// <summary>
    /// Liefert Stille für die angegebene Dauer (in Blöcken zu 100 ms).
    /// </summary>
    /// <param name="duration">Dauer der Lücke.</param>
    private void deliverSilence(TimeSpan duration)
    {
        long remainingBytes = (long)(duration.TotalSeconds * Format.SampleRate) * Format.BlockAlign;
        while (remainingBytes > 0)
        {
            int length = (int)Math.Min(remainingBytes, silenceBlock.Length);
            handler(silenceBlock.AsSpan(0, length));
            remainingBytes -= length;
        }
    }
}
