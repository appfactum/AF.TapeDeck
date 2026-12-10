namespace AF.TapeDeck.Core;

/// <summary>
/// Datenordner der Anwendung im Benutzerprofil (%AppData%\AF.TapeDeck).
/// Hier liegen das Mixtape-Regal (mixtapes.json), die
/// Anzeige-Einstellungen (display.json) und der Zustand für "Fortsetzen"
/// (session.json). Daten aus dem Ordner des Vorgängers
/// "Simple Audio Player" werden beim ersten Start einmalig übernommen.
/// </summary>
public static class AppDataFolder
{
    /// <summary>Name des Datenordners des Vorgängerprogramms.</summary>
    private const string LegacyFolderName = "SimpleAudioPlayer";

    /// <summary>Dateien, die aus dem Vorgängerordner übernommen werden.</summary>
    private static readonly string[] MigratedFiles = ["mixtapes.json", "display.json"];

    /// <summary>Vollständiger Pfad des Datenordners.</summary>
    public static string Path { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AF.TapeDeck");

    /// <summary>
    /// Liefert den vollständigen Pfad einer Datei im Datenordner.
    /// </summary>
    /// <param name="fileName">Dateiname, z. B. "mixtapes.json".</param>
    /// <returns>Vollständiger Pfad.</returns>
    public static string GetFilePath(string fileName) => System.IO.Path.Combine(Path, fileName);

    /// <summary>
    /// Übernimmt Regal und Anzeige-Einstellungen aus dem Ordner des
    /// Vorgängerprogramms, sofern sie im neuen Ordner noch fehlen. Muss vor dem
    /// ersten Lesen der Einstellungen aufgerufen werden (Programmstart). Der
    /// alte Ordner bleibt unverändert; Fehler werden ignoriert, da die
    /// Übernahme eine Komfortfunktion ist.
    /// </summary>
    public static void MigrateLegacyData()
    {
        string legacyPath = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), LegacyFolderName);
        if (!Directory.Exists(legacyPath))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path);
            foreach (string fileName in MigratedFiles)
            {
                string source = System.IO.Path.Combine(legacyPath, fileName);
                string target = GetFilePath(fileName);
                if (File.Exists(source) && !File.Exists(target))
                {
                    File.Copy(source, target);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nicht kritisch: Ohne Übernahme startet das Programm mit leerem Regal und Standardanzeige
        }
    }
}
