using System.Diagnostics;
using System.Globalization;
using NAudio.Wave;

namespace AF.TapeDeck.Core.Radio;

/// <summary>
/// Empfängt einen Internetradio-Strom und liefert ihn als PCM-Ton
/// (44,1 kHz, 16 Bit, Stereo) für die Signalkette des Players.
/// <para>
/// Dekodiert wird mit ffmpeg (beliebige Formate: MP3, AAC, Ogg, Opus, HLS),
/// das als eigener Prozess die Rohdaten nach stdout schreibt. Ein Lesethread
/// füllt damit einen Puffer; die Wiedergabe beginnt, sobald
/// <see cref="PrerollDuration"/> gepuffert ist, und pausiert bei einem
/// Aussetzer, bis wieder genug Daten da sind (statt zu stottern).
/// </para>
/// <para>
/// ffmpeg verbindet sich bei Abbrüchen selbst neu. Endet der Prozess dennoch,
/// meldet <see cref="Failed"/> den Grund. ffmpeg wird an diese Anwendung
/// gebunden (Windows-Jobobjekt): Endet sie, endet auch ffmpeg.
/// </para>
/// </summary>
/// <example>
/// <code>
/// var stream = RadioStream.Start(RadioStream.DefaultFfmpegPath, new Uri(station.StreamUrl));
/// stream.Failed += (_, reason) => Console.WriteLine(reason);
/// player.PlayLive(stream, station.Name);
/// </code>
/// </example>
public sealed class RadioStream : IWaveProvider, IDisposable
{
    /// <summary>Ausgabeformat (wie Audio-CDs).</summary>
    public static readonly WaveFormat OutputFormat = new(44100, 16, 2);

    /// <summary>Gepufferte Zeit, bevor die Wiedergabe beginnt (bzw. nach einem Aussetzer fortsetzt).</summary>
    public static readonly TimeSpan PrerollDuration = TimeSpan.FromSeconds(1.5);

    /// <summary>Größe des Puffers; ist er voll, wartet der Lesethread (ffmpeg wird gebremst).</summary>
    private static readonly TimeSpan BufferDuration = TimeSpan.FromSeconds(10);

    /// <summary>Größe eines Lesevorgangs aus stdout von ffmpeg.</summary>
    private const int ReadChunkSize = 16 * 1024;

    /// <summary>Puffer zwischen Lesethread und Wiedergabe (threadsicher).</summary>
    private readonly BufferedWaveProvider buffer;

    /// <summary>Laufender ffmpeg-Prozess.</summary>
    private readonly Process decoder;

    /// <summary>Lesethread für stdout.</summary>
    private readonly Thread readerThread;

    /// <summary>Beendet den Lesethread.</summary>
    private readonly CancellationTokenSource stopping = new();

    /// <summary>Bindet ffmpeg an die Lebensdauer dieser Anwendung (nur Windows).</summary>
    private readonly ChildProcessJob? job;

    /// <summary>Letzte Fehlermeldung von ffmpeg (stderr).</summary>
    private volatile string lastDecoderMessage = string.Empty;

    /// <summary>1 = Vorpuffern (Ausgabe ist Stille), 0 = Wiedergabe.</summary>
    private int isPrerolling = 1;

    /// <summary>1, sobald <see cref="Dispose"/> aufgerufen wurde.</summary>
    private int disposeState;

    /// <summary>
    /// Startet ffmpeg und den Lesethread.
    /// </summary>
    /// <param name="decoder">Gestarteter ffmpeg-Prozess.</param>
    private RadioStream(Process decoder)
    {
        this.decoder = decoder;
        buffer = new BufferedWaveProvider(OutputFormat)
        {
            BufferDuration = BufferDuration,
            DiscardOnBufferOverflow = false,
            ReadFully = true
        };

        if (OperatingSystem.IsWindows())
        {
            job = ChildProcessJob.TryCreate();
            job?.Assign(decoder);
        }

        decoder.ErrorDataReceived += onDecoderMessage;
        decoder.BeginErrorReadLine();

        readerThread = new Thread(readLoop) { IsBackground = true, Name = "AF.TapeDeck radio" };
        readerThread.Start();
    }

    /// <summary>
    /// Der Strom ist ausgefallen (ffmpeg beendet, z. B. Sender nicht erreichbar).
    /// Argument: Grund in Klartext. Wird im Lesethread ausgelöst.
    /// </summary>
    public event EventHandler<string>? Failed;

    /// <summary>Pfad von ffmpeg.exe neben der Anwendung (im Setup enthalten).</summary>
    public static string DefaultFfmpegPath { get; } =
        Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");

    /// <inheritdoc/>
    public WaveFormat WaveFormat => OutputFormat;

    /// <summary>Gepufferte Zeit.</summary>
    public TimeSpan BufferedDuration => buffer.BufferedDuration;

    /// <summary>Füllstand des Puffers relativ zur Vorpufferzeit (0 = leer, 1 = genug für die Wiedergabe).</summary>
    public double BufferLevel => Math.Clamp(buffer.BufferedDuration / PrerollDuration, 0, 1);

    /// <summary>True, solange vorgepuffert wird (am Anfang und nach einem Aussetzer).</summary>
    public bool IsBuffering => Volatile.Read(ref isPrerolling) == 1;

    /// <summary>True, sobald nach dem Start einmal Ton angekommen ist.</summary>
    public bool HasReceivedAudio { get; private set; }

    /// <summary>
    /// Startet den Empfang.
    /// </summary>
    /// <param name="ffmpegPath">Pfad zu ffmpeg.</param>
    /// <param name="streamUrl">Adresse des Audiostroms (http/https).</param>
    /// <returns>Der laufende Strom (anfangs im Vorpuffern).</returns>
    /// <exception cref="FileNotFoundException">ffmpeg wurde nicht gefunden.</exception>
    /// <exception cref="ArgumentException">Die Adresse ist kein http(s)-Strom.</exception>
    public static RadioStream Start(string ffmpegPath, Uri streamUrl)
    {
        ArgumentNullException.ThrowIfNull(streamUrl);
        if (streamUrl.Scheme != Uri.UriSchemeHttp && streamUrl.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("Only http and https streams can be played.", nameof(streamUrl));
        }

        if (!File.Exists(ffmpegPath))
        {
            throw new FileNotFoundException("ffmpeg was not found next to AF.TapeDeck.exe. Please reinstall AF.TAPEDECK.", ffmpegPath);
        }

        return startDecoder(ffmpegPath, CreateArguments(streamUrl.AbsoluteUri, isNetworkSource: true));
    }

    /// <summary>
    /// Startet die Dekodierung einer lokalen Datei (für Tests und Vorschau ohne Netz).
    /// </summary>
    /// <param name="ffmpegPath">Pfad zu ffmpeg.</param>
    /// <param name="filePath">Audiodatei.</param>
    /// <returns>Der laufende Strom.</returns>
    internal static RadioStream StartFile(string ffmpegPath, string filePath) =>
        startDecoder(ffmpegPath, CreateArguments(Path.GetFullPath(filePath), isNetworkSource: false));

    /// <summary>
    /// Baut die Argumente für ffmpeg: Eingabe lesen, nur Ton, als 16-Bit-PCM
    /// mit 44,1 kHz Stereo nach stdout. Bei Netzquellen mit automatischem
    /// Neuverbinden und eigenem User-Agent.
    /// </summary>
    /// <param name="input">Adresse oder Dateipfad.</param>
    /// <param name="isNetworkSource">True für Internetströme.</param>
    /// <returns>Argumentliste.</returns>
    internal static List<string> CreateArguments(string input, bool isNetworkSource)
    {
        var arguments = new List<string> { "-hide_banner", "-nostdin", "-loglevel", "error" };
        if (isNetworkSource)
        {
            arguments.AddRange([
                "-user_agent", RadioUserAgent.Value,
                "-reconnect", "1", "-reconnect_streamed", "1", "-reconnect_on_network_error", "1",
                "-reconnect_delay_max", "10", "-rw_timeout", "15000000"
            ]);
        }

        arguments.AddRange([
            "-i", input, "-vn", "-sn", "-dn",
            "-f", "s16le", "-acodec", "pcm_s16le",
            "-ar", OutputFormat.SampleRate.ToString(CultureInfo.InvariantCulture),
            "-ac", OutputFormat.Channels.ToString(CultureInfo.InvariantCulture),
            "pipe:1"
        ]);
        return arguments;
    }

    /// <inheritdoc/>
    public int Read(byte[] destination, int offset, int count)
    {
        // Vorpuffern: Stille ausgeben, bis genug Ton da ist
        if (Volatile.Read(ref isPrerolling) == 1)
        {
            if (buffer.BufferedDuration < PrerollDuration)
            {
                Array.Clear(destination, offset, count);
                return count;
            }

            Volatile.Write(ref isPrerolling, 0);
        }

        // Aussetzer: Puffer leer → erneut vorpuffern statt zu stottern
        if (buffer.BufferedBytes < count)
        {
            Volatile.Write(ref isPrerolling, 1);
        }

        return buffer.Read(destination, offset, count);
    }

    /// <summary>
    /// Beendet ffmpeg und den Lesethread.
    /// </summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposeState, 1) != 0)
        {
            return;
        }

        stopping.Cancel();
        try
        {
            if (!decoder.HasExited)
            {
                decoder.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Bereits beendet
        }

        if (Thread.CurrentThread != readerThread)
        {
            readerThread.Join(TimeSpan.FromSeconds(2));
        }

        decoder.ErrorDataReceived -= onDecoderMessage;
        decoder.Dispose();
        job?.Dispose();
        stopping.Dispose();
    }

    /// <summary>
    /// Startet ffmpeg mit umgeleiteten Strömen und ohne Fenster.
    /// </summary>
    /// <param name="ffmpegPath">Pfad zu ffmpeg.</param>
    /// <param name="arguments">Argumente.</param>
    /// <returns>Der laufende Strom.</returns>
    private static RadioStream startDecoder(string ffmpegPath, List<string> arguments)
    {
        var startInfo = new ProcessStartInfo(ffmpegPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false
        };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process decoder = Process.Start(startInfo) ?? throw new InvalidOperationException("ffmpeg could not be started.");
        try
        {
            return new RadioStream(decoder);
        }
        catch
        {
            decoder.Kill(entireProcessTree: true);
            decoder.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Lesethread: überträgt die PCM-Daten von ffmpeg in den Puffer. Ist er
    /// voll, wird gewartet – so liest ffmpeg nur so schnell, wie abgespielt wird.
    /// </summary>
    private void readLoop()
    {
        CancellationToken token = stopping.Token;
        Stream output = decoder.StandardOutput.BaseStream;
        byte[] chunk = new byte[ReadChunkSize];
        try
        {
            while (!token.IsCancellationRequested)
            {
                int read = output.Read(chunk, 0, chunk.Length);
                if (read == 0)
                {
                    break;
                }

                HasReceivedAudio = true;
                while (buffer.BufferLength - buffer.BufferedBytes < read && !token.IsCancellationRequested)
                {
                    Thread.Sleep(20);
                }

                buffer.AddSamples(chunk, 0, read);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // Pipe geschlossen (beim Beenden) – unten wird unterschieden
        }

        if (token.IsCancellationRequested)
        {
            return;
        }

        // ffmpeg hat von sich aus aufgehört: Grund melden
        try
        {
            decoder.WaitForExit(2000);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Prozessdaten nicht mehr verfügbar
        }

        string message = lastDecoderMessage;
        Failed?.Invoke(this, message.Length > 0 ? message : HasReceivedAudio ? "The station stopped sending." : "The station could not be reached.");
    }

    /// <summary>
    /// Merkt sich die letzte Meldung von ffmpeg (für <see cref="Failed"/>).
    /// </summary>
    private void onDecoderMessage(object sender, DataReceivedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(e.Data))
        {
            lastDecoderMessage = e.Data.Trim();
        }
    }
}
