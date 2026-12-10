using System.Text;

namespace AF.TapeDeck.Infrastructure;

/// <summary>
/// Protokolliert unerwartete Fehler in <c>%LocalAppData%\AF.TapeDeck\error.log</c>,
/// damit sie sich nachvollziehen lassen, ohne dass das Programm abstürzt.
/// Die Datei wird ab 1 MB nach <c>error.old.log</c> verschoben (es bleiben also
/// höchstens etwa 2 MB). Schreibfehler werden ignoriert – das Protokoll darf nie
/// selbst einen Fehler auslösen.
/// </summary>
/// <example>
/// <code>
/// catch (Exception ex)
/// {
///     ErrorLog.Write("Recorder switch-off", ex);
/// }
/// </code>
/// </example>
public static class ErrorLog
{
    /// <summary>Größe, ab der die Datei umbenannt und neu begonnen wird.</summary>
    private const long MaximumFileSize = 1024 * 1024;

    /// <summary>Sperre für gleichzeitige Einträge aus mehreren Threads.</summary>
    private static readonly Lock writeLock = new();

    /// <summary>Vollständiger Pfad der Protokolldatei.</summary>
    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AF.TapeDeck", "error.log");

    /// <summary>
    /// Hängt einen Fehler mit Zeitpunkt, Herkunft und vollständigem Stack-Trace an das Protokoll an.
    /// </summary>
    /// <param name="context">Wo der Fehler auftrat (z. B. "UI", "Recorder switch-off").</param>
    /// <param name="error">Der Fehler; <c>null</c> wird als unbekannter Fehler vermerkt.</param>
    public static void Write(string context, Exception? error)
    {
        string entry = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {context}{Environment.NewLine}"
                     + $"{error?.ToString() ?? "(unknown error)"}{Environment.NewLine}{Environment.NewLine}";
        try
        {
            lock (writeLock)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                rotateIfTooLarge();
                File.AppendAllText(FilePath, entry, Encoding.UTF8);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Protokoll nicht schreibbar: Fehler nur im Debugger ausgeben
            System.Diagnostics.Debug.WriteLine(entry);
        }
    }

    /// <summary>
    /// Verschiebt eine zu große Protokolldatei nach <c>error.old.log</c>.
    /// </summary>
    private static void rotateIfTooLarge()
    {
        var file = new FileInfo(FilePath);
        if (file.Exists && file.Length > MaximumFileSize)
        {
            File.Move(FilePath, Path.ChangeExtension(FilePath, ".old.log"), overwrite: true);
        }
    }
}
