using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using AF.TapeDeck.Core.Recording;
using NAudio.Wave;

namespace AF.TapeDeck.Core.Radio;

/// <summary>
/// Empfängt einen Internetradio-Strom und liefert ihn als PCM-Ton
/// (44,1 kHz, 16 Bit, Stereo) für die Signalkette des Players.
/// <para>
/// Normalfall: AF.TapeDeck lädt den Strom selbst (HTTP mit ICY-Metadaten),
/// trennt Ton und Titelangaben (<see cref="IcyDemultiplexer"/>) und gibt den
/// Ton über stdin an ffmpeg, das ihn dekodiert. So ist bekannt, an welcher
/// Stelle des Tons ein neuer Titel beginnt: <see cref="TitleChanged"/> kommt
/// genau dann, wenn diese Stelle zu hören ist. Bricht die Verbindung ab, wird
/// neu verbunden. HLS-Ströme und alte Shoutcast-Server (Antwort "ICY 200 OK")
/// lädt ffmpeg direkt – dann ohne Titelangaben.
/// </para>
/// <para>
/// Ein Lesethread füllt mit den PCM-Daten einen Puffer; die Wiedergabe beginnt,
/// sobald <see cref="PrerollDuration"/> gepuffert ist, und pausiert bei einem
/// Aussetzer, bis wieder genug Daten da sind. <see cref="Tap"/> erhält genau den
/// abgespielten Ton (vor Equalizer und Lautstärke) – für den Recorder.
/// ffmpeg wird an diese Anwendung gebunden (Windows-Jobobjekt).
/// </para>
/// </summary>
/// <example>
/// <code>
/// RadioStream stream = await RadioStream.StartAsync(RadioStream.DefaultFfmpegPath, new Uri(station.StreamUrl), cancellationToken);
/// stream.TitleChanged += (_, title) => Console.WriteLine(title);
/// player.PlayLive(stream, station.Name);
/// </code>
/// </example>
public sealed class RadioStream : IWaveProvider, IDisposable
{
    /// <summary>Ausgabeformat (wie Audio-CDs und der Recorder).</summary>
    public static readonly WaveFormat OutputFormat = new(44100, 16, 2);

    /// <summary>Gepufferte Zeit, bevor die Wiedergabe beginnt (bzw. nach einem Aussetzer fortsetzt).</summary>
    public static readonly TimeSpan PrerollDuration = TimeSpan.FromSeconds(1.5);

    /// <summary>Größe des Puffers; ist er voll, wartet der Lesethread (ffmpeg und Download werden gebremst).</summary>
    private static readonly TimeSpan BufferDuration = TimeSpan.FromSeconds(10);

    /// <summary>Wartezeit auf die Antwort des Senders.</summary>
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Wartezeiten vor erneuten Verbindungsversuchen; danach gilt der Sender als ausgefallen.</summary>
    private static readonly TimeSpan[] ReconnectDelays =
        [TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(10)];

    /// <summary>
    /// Geschätzte Menge Ton zwischen Download und Decoder (Pipe und Lesepuffer
    /// von ffmpeg). Wird bei der Zuordnung von Titelwechseln berücksichtigt.
    /// </summary>
    private const long InFlightCompressedBytes = 36 * 1024;

    /// <summary>Ab so vielen empfangenen Bytes gilt eine Verbindung als stabil (Zähler der Fehlversuche zurücksetzen).</summary>
    private const long StableConnectionBytes = 64 * 1024;

    /// <summary>Größe eines Lesevorgangs.</summary>
    private const int ReadChunkSize = 16 * 1024;

    /// <summary>Gemeinsamer HTTP-Client für Radioströme (ohne Gesamt-Zeitlimit, Ströme laufen endlos).</summary>
    private static readonly HttpClient StreamClient = createStreamClient();

    /// <summary>Puffer zwischen Lesethread und Wiedergabe (threadsicher).</summary>
    private readonly BufferedWaveProvider buffer;

    /// <summary>Laufender ffmpeg-Prozess.</summary>
    private readonly Process decoder;

    /// <summary>Lesethread für stdout von ffmpeg.</summary>
    private readonly Thread readerThread;

    /// <summary>Beendet Lesethread und Download.</summary>
    private readonly CancellationTokenSource stopping = new();

    /// <summary>Bindet ffmpeg an die Lebensdauer dieser Anwendung (nur Windows).</summary>
    private readonly ChildProcessJob? job;

    /// <summary>
    /// Titelwechsel aus dem Download: Position im komprimierten Strom, Spielzeit
    /// dieser Stelle (aus den Frames gezählt; <c>null</c>, wenn das Format nicht
    /// erkannt wurde) und Titel.
    /// </summary>
    private readonly ConcurrentQueue<(long CompressedOffset, TimeSpan? PlayTime, string? Title)> receivedTitles = new();

    /// <summary>Zählt die Spielzeit im komprimierten Strom (nur Download-Task).</summary>
    private readonly CompressedAudioClock compressedClock = new();

    /// <summary>Titelwechsel, zugeordnet zur Position im dekodierten Ton.</summary>
    private readonly ConcurrentQueue<(long PcmOffset, string? Title)> decodedTitles = new();

    /// <summary>Download-Task (nur bei eigenem Download).</summary>
    private readonly Task? feedTask;

    /// <summary>Letzte Fehlermeldung von ffmpeg oder vom Download.</summary>
    private volatile string lastFailureMessage = string.Empty;

    /// <summary>An ffmpeg übergebene Audiobytes (Download-Task schreibt, Lesethread liest).</summary>
    private long compressedWritten;

    /// <summary>Von ffmpeg dekodierte PCM-Bytes (nur Lesethread).</summary>
    private long pcmDecoded;

    /// <summary>Abgespielte PCM-Bytes (nur Wiedergabe-Thread).</summary>
    private long pcmPlayed;

    /// <summary>1 = Vorpuffern (Ausgabe ist Stille), 0 = Wiedergabe.</summary>
    private int isPrerolling = 1;

    /// <summary>1, sobald <see cref="Dispose"/> aufgerufen wurde.</summary>
    private int disposeState;

    /// <summary>
    /// Startet Lesethread und – bei eigenem Download – den Download.
    /// </summary>
    /// <param name="decoder">Gestarteter ffmpeg-Prozess.</param>
    /// <param name="firstResponse">Erste Antwort des Senders (eigener Download) oder <c>null</c> (ffmpeg lädt selbst).</param>
    /// <param name="streamUrl">Adresse des Stroms (für Neuverbindungen).</param>
    private RadioStream(Process decoder, HttpResponseMessage? firstResponse, Uri? streamUrl)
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

        if (firstResponse is not null && streamUrl is not null)
        {
            feedTask = Task.Run(() => feedAsync(firstResponse, streamUrl, stopping.Token));
        }
    }

    /// <summary>
    /// Der Strom ist ausgefallen (Sender nicht erreichbar, Verbindung dauerhaft
    /// verloren). Argument: Grund in Klartext. Wird im Lesethread ausgelöst.
    /// </summary>
    public event EventHandler<string>? Failed;

    /// <summary>
    /// Ein neuer Titel ist zu hören (oder <c>null</c>: der Sender meldet keinen).
    /// Wird im Wiedergabe-Thread ausgelöst, genau wenn die Stelle abgespielt wird.
    /// </summary>
    public event EventHandler<string?>? TitleChanged;

    /// <summary>Pfad von ffmpeg neben der Anwendung (im Setup enthalten).</summary>
    public static string DefaultFfmpegPath { get; } =
        Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");

    /// <inheritdoc/>
    public WaveFormat WaveFormat => OutputFormat;

    /// <summary>
    /// Empfängt den abgespielten Ton (unverändert, vor Equalizer und Lautstärke),
    /// z. B. für den Recorder. Wird im Wiedergabe-Thread aufgerufen und muss schnell sein.
    /// </summary>
    public CaptureDataHandler? Tap { get; set; }

    /// <summary>Aktuell zu hörender Titel oder <c>null</c>.</summary>
    public string? CurrentTitle { get; private set; }

    /// <summary>True, wenn der Sender Titelangaben liefern kann (eigener Download mit ICY-Metadaten).</summary>
    public bool HasTitleInformation { get; private set; }

    /// <summary>Gepufferte Zeit.</summary>
    public TimeSpan BufferedDuration => buffer.BufferedDuration;

    /// <summary>Füllstand des Puffers relativ zur Vorpufferzeit (0 = leer, 1 = genug für die Wiedergabe).</summary>
    public double BufferLevel => Math.Clamp(buffer.BufferedDuration / PrerollDuration, 0, 1);

    /// <summary>True, solange vorgepuffert wird (am Anfang und nach einem Aussetzer).</summary>
    public bool IsBuffering => Volatile.Read(ref isPrerolling) == 1;

    /// <summary>True, sobald nach dem Start einmal Ton angekommen ist.</summary>
    public bool HasReceivedAudio { get; private set; }

    /// <summary>
    /// Verbindet sich mit dem Sender und startet den Empfang.
    /// </summary>
    /// <param name="ffmpegPath">Pfad zu ffmpeg.</param>
    /// <param name="streamUrl">Adresse des Audiostroms (http/https).</param>
    /// <param name="cancellationToken">Abbruch des Verbindungsaufbaus.</param>
    /// <returns>Der laufende Strom (anfangs im Vorpuffern).</returns>
    /// <exception cref="FileNotFoundException">ffmpeg wurde nicht gefunden.</exception>
    /// <exception cref="ArgumentException">Die Adresse ist kein http(s)-Strom.</exception>
    /// <exception cref="HttpRequestException">Der Sender hat den Strom abgelehnt (z. B. 404).</exception>
    public static async Task<RadioStream> StartAsync(string ffmpegPath, Uri streamUrl, CancellationToken cancellationToken)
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

        HttpResponseMessage? response = null;
        if (!isPlaylistAddress(streamUrl))
        {
            try
            {
                response = await connectAsync(streamUrl, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException ex) when (ex.StatusCode is null)
            {
                // Kein HTTP-konformer Sender (z. B. "ICY 200 OK") oder Netzfehler: ffmpeg versucht es selbst
                response = null;
            }
        }

        if (response is not null && isPlaylistResponse(response))
        {
            // HLS: ffmpeg lädt die Segmente selbst
            response.Dispose();
            response = null;
        }

        if (response is null)
        {
            return startDecoder(ffmpegPath, CreateArguments(streamUrl.AbsoluteUri, isNetworkSource: true, formatHint: null), null, null);
        }

        string? formatHint = formatFromContentType(response.Content.Headers.ContentType?.MediaType);
        try
        {
            return startDecoder(ffmpegPath, CreateArguments("pipe:0", isNetworkSource: false, formatHint), response, streamUrl);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Startet die Dekodierung einer lokalen Datei (für Tests ohne Netz).
    /// </summary>
    /// <param name="ffmpegPath">Pfad zu ffmpeg.</param>
    /// <param name="filePath">Audiodatei.</param>
    /// <returns>Der laufende Strom.</returns>
    internal static RadioStream StartFile(string ffmpegPath, string filePath) =>
        startDecoder(ffmpegPath, CreateArguments(Path.GetFullPath(filePath), isNetworkSource: false, formatHint: null), null, null);

    /// <summary>
    /// Baut die Argumente für ffmpeg: Eingabe lesen, nur Ton, als 16-Bit-PCM mit
    /// 44,1 kHz Stereo nach stdout. Lädt ffmpeg selbst aus dem Netz, verbindet es
    /// sich bei Abbrüchen neu.
    /// </summary>
    /// <param name="input">Adresse, Dateipfad oder "pipe:0" (Ton über stdin).</param>
    /// <param name="isNetworkSource">True, wenn ffmpeg selbst aus dem Netz lädt.</param>
    /// <param name="formatHint">Containerformat für ffmpeg ("mp3", "aac", "ogg") oder <c>null</c> (erkennen).</param>
    /// <returns>Argumentliste.</returns>
    internal static List<string> CreateArguments(string input, bool isNetworkSource, string? formatHint)
    {
        var arguments = new List<string> { "-hide_banner", "-loglevel", "error" };
        if (isNetworkSource)
        {
            arguments.AddRange([
                "-nostdin",
                "-user_agent", RadioUserAgent.Value,
                "-reconnect", "1", "-reconnect_streamed", "1", "-reconnect_on_network_error", "1",
                "-reconnect_delay_max", "10", "-rw_timeout", "15000000"
            ]);
        }

        if (input == "pipe:0")
        {
            // Schneller Start: wenig vorab lesen
            arguments.AddRange(["-probesize", "65536", "-analyzeduration", "1000000"]);
            if (formatHint is not null)
            {
                arguments.AddRange(["-f", formatHint]);
            }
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
        int result;

        // Vorpuffern: Stille ausgeben, bis genug Ton da ist
        if (Volatile.Read(ref isPrerolling) == 1 && buffer.BufferedDuration < PrerollDuration)
        {
            Array.Clear(destination, offset, count);
            result = count;
        }
        else
        {
            Volatile.Write(ref isPrerolling, 0);
            int available = buffer.BufferedBytes;

            // Aussetzer: Puffer leer → erneut vorpuffern statt zu stottern
            if (available < count)
            {
                Volatile.Write(ref isPrerolling, 1);
            }

            result = buffer.Read(destination, offset, count);
            pcmPlayed += Math.Min(available, count);
            announceTitles();
        }

        Tap?.Invoke(destination.AsSpan(offset, result));
        return result;
    }

    /// <summary>
    /// Beendet Download, ffmpeg und Lesethread.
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

        try
        {
            feedTask?.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // Download-Fehler sind beim Beenden ohne Bedeutung
        }

        decoder.ErrorDataReceived -= onDecoderMessage;
        decoder.Dispose();
        job?.Dispose();
        stopping.Dispose();
    }

    /// <summary>
    /// Fragt den Sender an (Antwortkopf, Daten folgen als Strom).
    /// </summary>
    /// <param name="streamUrl">Adresse.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Erfolgreiche Antwort.</returns>
    /// <exception cref="HttpRequestException">Keine Verbindung oder Fehlerstatus (mit <see cref="HttpRequestException.StatusCode"/>).</exception>
    private static async Task<HttpResponseMessage> connectAsync(Uri streamUrl, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ConnectTimeout);
        var request = new HttpRequestMessage(HttpMethod.Get, streamUrl);
        request.Headers.TryAddWithoutValidation("Icy-MetaData", "1");
        HttpResponseMessage response;
        try
        {
            response = await StreamClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new HttpRequestException("The station did not answer in time.");
        }

        if (!response.IsSuccessStatusCode)
        {
            // Fehlerstatus, z. B. "404 Not Found"
            System.Net.HttpStatusCode status = response.StatusCode;
            string description = $"{(int)status} {response.ReasonPhrase}".Trim();
            response.Dispose();
            throw new HttpRequestException($"The station answered: {description}.", null, status);
        }

        return response;
    }

    /// <summary>
    /// Download-Task: liest den Strom, trennt Ton und Titel, schreibt den Ton
    /// nach stdin von ffmpeg und verbindet sich bei Abbrüchen neu. Gibt er auf,
    /// schließt er stdin; ffmpeg endet dann, und der Lesethread meldet den Ausfall.
    /// </summary>
    /// <param name="firstResponse">Antwort der ersten Verbindung.</param>
    /// <param name="streamUrl">Adresse für Neuverbindungen.</param>
    /// <param name="token">Abbruch.</param>
    /// <returns>Task des Downloads.</returns>
    private async Task feedAsync(HttpResponseMessage firstResponse, Uri streamUrl, CancellationToken token)
    {
        Stream decoderInput = decoder.StandardInput.BaseStream;
        var audio = new ArrayBufferWriter<byte>(ReadChunkSize);
        var titleChanges = new List<(long AudioOffset, string? Title)>();
        byte[] chunk = ArrayPool<byte>.Shared.Rent(ReadChunkSize);
        HttpResponseMessage? response = firstResponse;
        int failedAttempts = 0;
        try
        {
            while (!token.IsCancellationRequested && !decoder.HasExited)
            {
                if (response is null)
                {
                    // Neu verbinden (mit wachsender Wartezeit)
                    if (failedAttempts >= ReconnectDelays.Length)
                    {
                        break;
                    }

                    await Task.Delay(ReconnectDelays[failedAttempts++], token).ConfigureAwait(false);
                    try
                    {
                        response = await connectAsync(streamUrl, token).ConfigureAwait(false);
                    }
                    catch (HttpRequestException ex)
                    {
                        lastFailureMessage = ex.Message;
                        continue;
                    }
                }

                long receivedOnConnection = 0;
                try
                {
                    int metaInterval = readMetaInterval(response);
                    HasTitleInformation |= metaInterval > 0;
                    var demultiplexer = new IcyDemultiplexer(metaInterval);
                    long audioBase = Interlocked.Read(ref compressedWritten);
                    await using Stream body = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                    while (true)
                    {
                        int read = await body.ReadAsync(chunk.AsMemory(0, ReadChunkSize), token).ConfigureAwait(false);
                        if (read == 0)
                        {
                            break;
                        }

                        receivedOnConnection += read;
                        if (receivedOnConnection >= StableConnectionBytes)
                        {
                            failedAttempts = 0;
                        }

                        audio.ResetWrittenCount();
                        titleChanges.Clear();
                        demultiplexer.Process(chunk.AsSpan(0, read), audio, titleChanges);

                        // Spielzeit mitzählen; Titelwechsel bekommen die Spielzeit ihrer Stelle
                        ReadOnlySpan<byte> written = audio.WrittenSpan;
                        long chunkStart = demultiplexer.AudioBytes - written.Length;
                        int counted = 0;
                        foreach ((long audioOffset, string? title) in titleChanges)
                        {
                            int upTo = (int)Math.Clamp(audioOffset - chunkStart, counted, written.Length);
                            compressedClock.Process(written[counted..upTo]);
                            counted = upTo;
                            TimeSpan? playTime = compressedClock.IsReliable ? compressedClock.Duration : null;
                            receivedTitles.Enqueue((audioBase + audioOffset, playTime, title));
                        }

                        compressedClock.Process(written[counted..]);

                        await decoderInput.WriteAsync(audio.WrittenMemory, token).ConfigureAwait(false);
                        await decoderInput.FlushAsync(token).ConfigureAwait(false);
                        Interlocked.Add(ref compressedWritten, audio.WrittenCount);
                    }

                    lastFailureMessage = "The station closed the connection.";
                }
                catch (Exception ex) when (ex is IOException or HttpRequestException && !token.IsCancellationRequested)
                {
                    lastFailureMessage = ex.Message;
                }
                finally
                {
                    response.Dispose();
                    response = null;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Beendet
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // ffmpeg beendet (Pipe geschlossen)
        }
        finally
        {
            response?.Dispose();
            ArrayPool<byte>.Shared.Return(chunk);

            // stdin schließen: ffmpeg dekodiert den Rest und endet
            try
            {
                decoder.StandardInput.Close();
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException)
            {
                // Bereits geschlossen
            }
        }
    }

    /// <summary>
    /// Lesethread: überträgt die PCM-Daten von ffmpeg in den Puffer und ordnet
    /// Titelwechsel den dekodierten Daten zu. Ist der Puffer voll, wird gewartet –
    /// so laufen ffmpeg und Download nur so schnell wie die Wiedergabe.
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
                pcmDecoded += read;
                assignDecodedTitles();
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

        // ffmpeg hat aufgehört (Strom zu Ende oder Sender ausgefallen): Grund melden
        try
        {
            decoder.WaitForExit(2000);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // Prozessdaten nicht mehr verfügbar
        }

        string message = lastFailureMessage;
        Failed?.Invoke(this, message.Length > 0 ? message : HasReceivedAudio ? "The station stopped sending." : "The station could not be reached.");
    }

    /// <summary>
    /// Ordnet empfangene Titelwechsel der Position im dekodierten Ton zu. Bei
    /// MP3 und AAC aus der gezählten Spielzeit (auf Millisekunden genau), sonst
    /// geschätzt: Position im komprimierten Strom × (dekodierte Bytes ÷ beim
    /// Decoder angekommene Bytes).
    /// </summary>
    private void assignDecodedTitles()
    {
        long consumed = Interlocked.Read(ref compressedWritten) - InFlightCompressedBytes;
        while (receivedTitles.TryPeek(out (long CompressedOffset, TimeSpan? PlayTime, string? Title) change))
        {
            long pcmOffset = change.PlayTime is { } playTime
                ? (long)Math.Round(playTime.TotalSeconds * OutputFormat.SampleRate) * OutputFormat.BlockAlign
                : consumed <= 0 ? 0 : (long)(change.CompressedOffset * (double)pcmDecoded / consumed);
            pcmOffset -= pcmOffset % OutputFormat.BlockAlign;
            if (pcmOffset > pcmDecoded)
            {
                break;
            }

            receivedTitles.TryDequeue(out _);
            decodedTitles.Enqueue((pcmOffset, change.Title));
        }
    }

    /// <summary>
    /// Wiedergabe-Thread: meldet Titelwechsel, deren Stelle gerade abgespielt wurde.
    /// </summary>
    private void announceTitles()
    {
        while (decodedTitles.TryPeek(out (long PcmOffset, string? Title) change) && change.PcmOffset <= pcmPlayed)
        {
            decodedTitles.TryDequeue(out _);
            if (!string.Equals(CurrentTitle, change.Title, StringComparison.Ordinal))
            {
                CurrentTitle = change.Title;
                TitleChanged?.Invoke(this, change.Title);
            }
        }
    }

    /// <summary>
    /// Startet ffmpeg mit umgeleiteten Strömen und ohne Fenster.
    /// </summary>
    /// <param name="ffmpegPath">Pfad zu ffmpeg.</param>
    /// <param name="arguments">Argumente.</param>
    /// <param name="firstResponse">Erste Antwort bei eigenem Download, sonst <c>null</c>.</param>
    /// <param name="streamUrl">Adresse bei eigenem Download, sonst <c>null</c>.</param>
    /// <returns>Der laufende Strom.</returns>
    private static RadioStream startDecoder(string ffmpegPath, List<string> arguments, HttpResponseMessage? firstResponse, Uri? streamUrl)
    {
        var startInfo = new ProcessStartInfo(ffmpegPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = firstResponse is not null
        };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process decoder = Process.Start(startInfo) ?? throw new InvalidOperationException("ffmpeg could not be started.");
        try
        {
            return new RadioStream(decoder, firstResponse, streamUrl);
        }
        catch
        {
            decoder.Kill(entireProcessTree: true);
            decoder.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Liest den Abstand der ICY-Metadaten (0 = keine).
    /// </summary>
    /// <param name="response">Antwort des Senders.</param>
    /// <returns>Abstand in Bytes.</returns>
    private static int readMetaInterval(HttpResponseMessage response)
    {
        string? value = response.Headers.TryGetValues("icy-metaint", out IEnumerable<string>? values) ? values.FirstOrDefault() : null;
        return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int interval) && interval is > 0 and <= 512 * 1024 ? interval : 0;
    }

    /// <summary>
    /// True für Adressen von Playlists (HLS), die ffmpeg selbst laden muss.
    /// </summary>
    /// <param name="streamUrl">Adresse.</param>
    /// <returns>True bei ".m3u8".</returns>
    private static bool isPlaylistAddress(Uri streamUrl) =>
        streamUrl.AbsolutePath.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True, wenn der Sender eine HLS-Playlist statt eines Tonstroms liefert.
    /// </summary>
    /// <param name="response">Antwort.</param>
    /// <returns>True bei einer Playlist.</returns>
    private static bool isPlaylistResponse(HttpResponseMessage response) =>
        response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() is "application/vnd.apple.mpegurl" or "application/x-mpegurl"
            or "audio/mpegurl" or "audio/x-mpegurl";

    /// <summary>
    /// Leitet das Containerformat für ffmpeg aus dem Inhaltstyp ab.
    /// </summary>
    /// <param name="mediaType">Inhaltstyp, z. B. "audio/mpeg".</param>
    /// <returns>"mp3", "aac", "ogg" oder <c>null</c> (ffmpeg erkennt selbst).</returns>
    private static string? formatFromContentType(string? mediaType) => mediaType?.ToLowerInvariant() switch
    {
        "audio/mpeg" or "audio/mp3" or "audio/mpeg3" => "mp3",
        "audio/aac" or "audio/aacp" or "audio/x-aac" => "aac",
        "audio/ogg" or "application/ogg" or "audio/opus" => "ogg",
        _ => null
    };

    /// <summary>
    /// Erstellt den HTTP-Client für Radioströme.
    /// </summary>
    /// <returns>Client mit User-Agent, ohne Gesamt-Zeitlimit.</returns>
    private static HttpClient createStreamClient()
    {
        var handler = new SocketsHttpHandler
        {
            ConnectTimeout = ConnectTimeout,
            AutomaticDecompression = System.Net.DecompressionMethods.None,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        };
        var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        client.DefaultRequestHeaders.UserAgent.ParseAdd(RadioUserAgent.Value);
        return client;
    }

    /// <summary>
    /// Merkt sich die letzte Meldung von ffmpeg (für <see cref="Failed"/>).
    /// </summary>
    private void onDecoderMessage(object sender, DataReceivedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(e.Data))
        {
            lastFailureMessage = e.Data.Trim();
        }
    }
}
