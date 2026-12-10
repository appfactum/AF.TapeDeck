using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace AF.TapeDeck.Infrastructure;

/// <summary>
/// Sorgt dafür, dass AF.TAPEDECK je Benutzersitzung nur einmal läuft.
/// <list type="bullet">
/// <item>Die erste Instanz (Primärinstanz) hält einen benannten Mutex und
/// nimmt über eine Named Pipe Aufrufe weiterer Instanzen entgegen.</item>
/// <item>Jede weitere Instanz übergibt ihre Kommandozeile (in vollständige
/// Pfade umgewandelt) an die Primärinstanz und beendet sich sofort. So
/// landen z. B. im Explorer gemeinsam geöffnete Dateien alle im laufenden Player.</item>
/// </list>
/// Mutex und Pipe tragen die SID des Benutzers im Namen; die Pipe akzeptiert
/// nur Verbindungen desselben Benutzers (<see cref="PipeOptions.CurrentUserOnly"/>).
/// </summary>
/// <example>
/// <code>
/// SingleInstance? instance = SingleInstance.TryAcquire();
/// if (instance is null)
/// {
///     SingleInstance.TrySendToPrimary(args);   // die laufende Instanz übernimmt
///     return;
/// }
/// instance.ArgumentsReceived += (_, paths) => open(paths);
/// instance.StartListening();
/// </code>
/// </example>
public sealed class SingleInstance : IDisposable
{
    /// <summary>Höchstzahl übergebener Argumente je Aufruf (Schutz vor unsinnigen Nachrichten).</summary>
    private const int MaxArguments = 4096;

    /// <summary>Höchstgröße einer Nachricht in Bytes.</summary>
    private const int MaxMessageBytes = 4 * 1024 * 1024;

    /// <summary>Erlaubt jedem Prozess, das Vordergrundfenster zu setzen (ASFW_ANY).</summary>
    private const int AllowAnyProcess = -1;

    /// <summary>Wartezeit einer weiteren Instanz auf die Primärinstanz.</summary>
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(3);

    /// <summary>Höchstdauer zum Lesen einer Nachricht (ein hängender Client blockiert so nicht).</summary>
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Gemeinsamer Name von Mutex und Pipe, eindeutig je Benutzer.</summary>
    private static readonly string InstanceName = createInstanceName();

    /// <summary>Mutex der Primärinstanz.</summary>
    private readonly Mutex mutex;

    /// <summary>Beendet das Lauschen beim Freigeben.</summary>
    private readonly CancellationTokenSource cancellation = new();

    /// <summary>Kontext für die Zustellung der Ereignisse (UI-Thread).</summary>
    private SynchronizationContext? eventContext;

    /// <summary>
    /// Erstellt die Primärinstanz.
    /// </summary>
    /// <param name="mutex">Bereits gehaltener Mutex.</param>
    private SingleInstance(Mutex mutex) => this.mutex = mutex;

    /// <summary>
    /// Eine weitere Instanz wurde gestartet; enthält ihre Kommandozeile
    /// (leer, wenn nur das Programm aufgerufen wurde). Wird im Kontext
    /// zugestellt, in dem <see cref="StartListening"/> aufgerufen wurde.
    /// </summary>
    public event EventHandler<string[]>? ArgumentsReceived;

    /// <summary>
    /// Versucht, Primärinstanz zu werden.
    /// </summary>
    /// <returns>Die Primärinstanz oder <c>null</c>, wenn AF.TAPEDECK bereits läuft.</returns>
    public static SingleInstance? TryAcquire()
    {
        var mutex = new Mutex(initiallyOwned: false, $@"Local\{InstanceName}");
        try
        {
            if (!mutex.WaitOne(TimeSpan.Zero))
            {
                mutex.Dispose();
                return null;
            }
        }
        catch (AbandonedMutexException)
        {
            // Vorgänger ist abgestürzt: Der Mutex gehört jetzt dieser Instanz
        }

        return new SingleInstance(mutex);
    }

    /// <summary>
    /// Übergibt die Kommandozeile an die laufende Primärinstanz. Relative
    /// Pfade werden vorher aufgelöst (die Primärinstanz hat ein anderes
    /// Arbeitsverzeichnis).
    /// </summary>
    /// <param name="arguments">Kommandozeilenargumente dieser Instanz.</param>
    /// <returns>True, wenn die Primärinstanz die Argumente erhalten hat.</returns>
    public static bool TrySendToPrimary(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        // Die Primärinstanz darf ihr Fenster danach in den Vordergrund holen
        allowSetForegroundWindow(AllowAnyProcess);

        try
        {
            using var client = new NamedPipeClientStream(".", InstanceName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(ConnectTimeout);

            using var writer = new BinaryWriter(client, Encoding.UTF8);
            writer.Write(arguments.Count);
            foreach (string argument in arguments)
            {
                writer.Write(toFullPath(argument));
            }

            writer.Flush();
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Beginnt, Aufrufe weiterer Instanzen entgegenzunehmen (im Hintergrund).
    /// Im UI-Thread aufrufen, damit <see cref="ArgumentsReceived"/> dort ankommt.
    /// </summary>
    public void StartListening()
    {
        eventContext = SynchronizationContext.Current;
        _ = Task.Run(() => listenAsync(cancellation.Token));
    }

    /// <summary>
    /// Beendet das Lauschen und gibt den Mutex frei (im Thread aufrufen, der
    /// <see cref="TryAcquire"/> aufgerufen hat – Mutexe gehören einem Thread).
    /// </summary>
    public void Dispose()
    {
        cancellation.Cancel();
        try
        {
            mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
            // Nicht (mehr) im Besitz dieses Threads – nichts freizugeben
        }

        mutex.Dispose();
        cancellation.Dispose();
    }

    /// <summary>
    /// Nimmt nacheinander Verbindungen an, liest jeweils eine Nachricht und
    /// meldet sie. Fehlerhafte Nachrichten werden verworfen.
    /// </summary>
    /// <param name="cancellationToken">Beendet die Schleife.</param>
    /// <returns>Task der Empfangsschleife.</returns>
    private async Task listenAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(InstanceName, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);

                string[] arguments = await readMessageAsync(server, cancellationToken).ConfigureAwait(false);
                raiseArgumentsReceived(arguments);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException or UnauthorizedAccessException)
            {
                // Abgebrochene oder ungültige Nachricht: verwerfen und weiter lauschen
            }
        }
    }

    /// <summary>
    /// Liest eine vollständige Nachricht (der Client schließt die Pipe nach
    /// dem Schreiben) mit Zeit- und Größenbegrenzung und zerlegt sie.
    /// </summary>
    /// <param name="stream">Verbundene Pipe.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    /// <returns>Die übergebenen Argumente.</returns>
    /// <exception cref="InvalidDataException">Die Nachricht ist ungültig oder zu groß.</exception>
    private static async Task<string[]> readMessageAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ReadTimeout);

        using var buffer = new MemoryStream();
        byte[] chunk = new byte[4096];
        int read;
        while ((read = await stream.ReadAsync(chunk, timeout.Token).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxMessageBytes)
            {
                throw new InvalidDataException("Message too large.");
            }

            buffer.Write(chunk, 0, read);
        }

        buffer.Position = 0;
        using var reader = new BinaryReader(buffer, Encoding.UTF8);
        try
        {
            int count = reader.ReadInt32();
            if (count is < 0 or > MaxArguments)
            {
                throw new InvalidDataException("Invalid argument count.");
            }

            var arguments = new string[count];
            for (int index = 0; index < count; index++)
            {
                arguments[index] = reader.ReadString();
            }

            return arguments;
        }
        catch (EndOfStreamException ex)
        {
            throw new InvalidDataException("Incomplete message.", ex);
        }
    }

    /// <summary>
    /// Meldet empfangene Argumente im gemerkten Kontext (UI-Thread).
    /// </summary>
    /// <param name="arguments">Argumente der weiteren Instanz.</param>
    private void raiseArgumentsReceived(string[] arguments)
    {
        if (eventContext is null)
        {
            ArgumentsReceived?.Invoke(this, arguments);
        }
        else
        {
            eventContext.Post(_ => ArgumentsReceived?.Invoke(this, arguments), null);
        }
    }

    /// <summary>
    /// Wandelt ein Argument in einen vollständigen Pfad um (unverändert, wenn das nicht möglich ist).
    /// </summary>
    /// <param name="argument">Kommandozeilenargument.</param>
    /// <returns>Vollständiger Pfad oder das Argument selbst.</returns>
    private static string toFullPath(string argument)
    {
        try
        {
            return Path.GetFullPath(argument);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return argument;
        }
    }

    /// <summary>
    /// Bildet den Namen von Mutex und Pipe aus der Benutzer-SID.
    /// </summary>
    /// <returns>Z. B. "AF.TapeDeck-S-1-5-21-…".</returns>
    private static string createInstanceName()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        return $"AF.TapeDeck-{identity.User?.Value ?? Environment.UserName}";
    }

    /// <summary>
    /// Erlaubt einem Prozess, das Vordergrundfenster zu setzen (user32).
    /// </summary>
    /// <param name="processId">Prozess-ID oder -1 für alle.</param>
    /// <returns>True bei Erfolg.</returns>
    [DllImport("user32.dll", EntryPoint = "AllowSetForegroundWindow")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool allowSetForegroundWindow(int processId);
}
