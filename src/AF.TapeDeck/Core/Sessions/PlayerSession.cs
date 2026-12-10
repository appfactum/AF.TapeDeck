using System.Text.Json;
using System.Text.Json.Serialization;

namespace AF.TapeDeck.Core.Sessions;

/// <summary>
/// Zustand des Players beim Beenden ("Fortsetzen"): eingelegte Kassette mit
/// Titelreihenfolge, aktueller Titel, Bandposition sowie Lautstärke,
/// AUTO LEVEL, Equalizer-Profil und die Tasten RANDOM, REPEAT und AUTO REVERSE.
/// <para>
/// Titel werden über ihren Pfad gespeichert. Titel aus einem Tape tragen
/// einen virtuellen Pfad ("Tape-Datei\Dateiname"); sie werden beim
/// Wiederherstellen aus dem Tape <see cref="MixtapePath"/> zugeordnet. So
/// bleiben auch Änderungen an der Kassette (Reihenfolge, entfernte oder
/// hinzugefügte Titel) erhalten.
/// </para>
/// </summary>
public sealed class PlayerSession
{
    /// <summary>Mixtape- oder Tape-Datei, aus der die Kassette stammt (oder <c>null</c>).</summary>
    public string? MixtapePath { get; set; }

    /// <summary>Name der Kassette (Etikett).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Pfade aller Titel in Kassetten-Reihenfolge.</summary>
    public List<string> Tracks { get; set; } = [];

    /// <summary>Index des aktuellen Titels (-1 = keiner).</summary>
    public int TrackIndex { get; set; } = -1;

    /// <summary>Pfad des aktuellen Titels (eindeutiger als der Index, falls Titel fehlen).</summary>
    public string? TrackPath { get; set; }

    /// <summary>Bandposition im aktuellen Titel in Sekunden.</summary>
    public double PositionSeconds { get; set; }

    /// <summary>Lautstärke 0..1.</summary>
    public float Volume { get; set; } = 0.8f;

    /// <summary>AUTO LEVEL eingeschaltet.</summary>
    public bool AutoLevel { get; set; }

    /// <summary>Name des Equalizer-Profils.</summary>
    public string? EqualizerPreset { get; set; }

    /// <summary>RANDOM eingeschaltet.</summary>
    public bool Random { get; set; }

    /// <summary>REPEAT eingeschaltet.</summary>
    public bool Repeat { get; set; }

    /// <summary>AUTO REVERSE eingeschaltet.</summary>
    public bool AutoReverse { get; set; }
}

/// <summary>
/// Liest und schreibt den <see cref="PlayerSession"/>-Zustand in
/// %AppData%\AF.TapeDeck\session.json. Fehler beim Lesen ergeben
/// <c>null</c> (Start mit leerem Deck), Fehler beim Schreiben werden
/// ignoriert – der Player funktioniert in jedem Fall.
/// </summary>
public static class PlayerSessionStore
{
    /// <summary>Standard-Speicherort.</summary>
    public static string DefaultPath { get; } = AppDataFolder.GetFilePath("session.json");

    /// <summary>
    /// Liest den gespeicherten Zustand.
    /// </summary>
    /// <param name="filePath">Datei; <c>null</c> = <see cref="DefaultPath"/>.</param>
    /// <returns>Der Zustand oder <c>null</c>, wenn keiner (lesbar) vorliegt.</returns>
    public static PlayerSession? Load(string? filePath = null)
    {
        string path = filePath ?? DefaultPath;
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize(File.ReadAllBytes(path), PlayerSessionJsonContext.Default.PlayerSession)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Speichert den Zustand (über eine temporäre Datei, damit nie eine halb
    /// geschriebene Datei zurückbleibt).
    /// </summary>
    /// <param name="session">Zu speichernder Zustand.</param>
    /// <param name="filePath">Datei; <c>null</c> = <see cref="DefaultPath"/>.</param>
    public static void Save(PlayerSession session, string? filePath = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        string path = filePath ?? DefaultPath;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporaryPath = path + ".tmp";
            File.WriteAllBytes(temporaryPath, JsonSerializer.SerializeToUtf8Bytes(session, PlayerSessionJsonContext.Default.PlayerSession));
            File.Move(temporaryPath, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nicht kritisch – beim nächsten Start ist das Deck dann leer
        }
    }
}

/// <summary>
/// Quellgenerierter JSON-Kontext des Sitzungszustands (lesbar, camelCase).
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PlayerSession))]
internal sealed partial class PlayerSessionJsonContext : JsonSerializerContext
{
}
