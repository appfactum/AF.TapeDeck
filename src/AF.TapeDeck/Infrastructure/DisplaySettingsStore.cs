using System.Text.Json;
using AF.TapeDeck.Core;
using AF.TapeDeck.Core.Encoders;
using System.Text.Json.Serialization;

namespace AF.TapeDeck.Infrastructure;

/// <summary>
/// Gespeicherte Anzeige-Einstellungen der WPF-Oberflächen.
/// </summary>
public sealed class DisplaySettings
{
    /// <summary>Gewählte LED-Farbe.</summary>
    public LedColor LedColor { get; set; } = LedColor.Blue;

    /// <summary>Gewählte Pegelanzeige (Spektrum oder VU-Meter).</summary>
    public AnalyzerViewMode AnalyzerView { get; set; } = AnalyzerViewMode.Spectrum;

    /// <summary>
    /// Kontakt-E-Mail für CD-Abfragen bei GnuDB (von GnuDB verlangt; leer = GnuDB nicht verwenden).
    /// </summary>
    public string? CdLookupContactEmail { get; set; }

    /// <summary>Speicherort des Recorders (leer = Musikordner\AF.TapeDeck Recorder).</summary>
    public string? RecorderFolder { get; set; }

    /// <summary>Dateiformat des Recorders.</summary>
    public AudioExportFormat RecorderFormat { get; set; } = AudioExportFormat.Mp3;

    /// <summary>Recorder: Titel an Pausen trennen.</summary>
    public bool RecorderAutoSplit { get; set; } = true;

    /// <summary>Recorder: Titel trennen, wenn die Anwendung einen neuen Titel anzeigt.</summary>
    public bool RecorderSplitOnTitleChange { get; set; } = true;

    /// <summary>Recorder: Album, Jahr, Titelnummer und Cover online (MusicBrainz) ergänzen.</summary>
    public bool RecorderLookUpTags { get; set; } = true;

    /// <summary>Recorder: Prozessname der zuletzt gewählten Quelle (leer = Systemton).</summary>
    public string? RecorderSourceProcessName { get; set; }

    /// <summary>Walkman-Modus: immer im Vordergrund (ON TOP).</summary>
    public bool WalkmanOnTop { get; set; } = true;

    /// <summary>Walkman-Modus: als schmale Leiste statt als Gerät anzeigen.</summary>
    public bool WalkmanStrip { get; set; }

    /// <summary>Walkman-Modus: linke Fensterkante (leer = unten rechts über der Taskleiste).</summary>
    public double? WalkmanLeft { get; set; }

    /// <summary>Walkman-Modus: obere Fensterkante (leer = unten rechts über der Taskleiste).</summary>
    public double? WalkmanTop { get; set; }
}

/// <summary>
/// Liest und schreibt die Anzeige-Einstellungen in
/// %AppData%\AF.TapeDeck\display.json (siehe AppDataFolder). Fehler beim Lesen ergeben Standardwerte, Fehler beim
/// Schreiben werden ignoriert – die Anzeige funktioniert in jedem Fall.
/// </summary>
internal static class DisplaySettingsStore
{
    /// <summary>Speicherort der Anzeige-Einstellungen.</summary>
    private static readonly string SettingsPath = AppDataFolder.GetFilePath("display.json");

    /// <summary>
    /// Liest die Einstellungen (Standardwerte bei fehlender oder defekter Datei).
    /// </summary>
    /// <returns>Die Einstellungen.</returns>
    public static DisplaySettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                return JsonSerializer.Deserialize(File.ReadAllBytes(SettingsPath), DisplaySettingsJsonContext.Default.DisplaySettings)
                       ?? new DisplaySettings();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Unlesbar: mit Standardwerten weiterarbeiten
        }

        return new DisplaySettings();
    }

    /// <summary>
    /// Ändert einzelne Einstellungen: aktuellen Stand lesen, anpassen,
    /// speichern. So überschreibt eine Änderung (z. B. der Farbe) nicht die
    /// übrigen Werte.
    /// </summary>
    /// <param name="change">Anpassung der Einstellungen.</param>
    public static void Update(Action<DisplaySettings> change)
    {
        DisplaySettings settings = Load();
        change(settings);

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            string temporaryPath = SettingsPath + ".tmp";
            File.WriteAllBytes(temporaryPath, JsonSerializer.SerializeToUtf8Bytes(settings, DisplaySettingsJsonContext.Default.DisplaySettings));
            File.Move(temporaryPath, SettingsPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nicht kritisch – die Einstellung gilt dann nur bis zum Programmende
        }
    }
}

/// <summary>
/// Quellgenerierter JSON-Kontext der Anzeige-Einstellungen (Aufzählungen als Text, z. B. "Green").
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(DisplaySettings))]
internal sealed partial class DisplaySettingsJsonContext : JsonSerializerContext
{
}
