using System.Text.Json;
using System.Text.Json.Serialization;
using AF.TapeDeck.Core;
using AF.TapeDeck.Core.Radio;

namespace AF.TapeDeck.Infrastructure;

/// <summary>
/// Gespeicherte Einstellungen des Radio-Tuners: die 16 Senderspeicher und
/// der zuletzt gehörte Sender.
/// </summary>
public sealed class RadioSettings
{
    /// <summary>Anzahl der Senderspeicher (Tasten 1–16 in zwei Reihen).</summary>
    public const int PresetCount = 16;

    /// <summary>Senderspeicher 1–16 (<c>null</c> = leer).</summary>
    public RadioStation?[] Presets { get; set; } = new RadioStation?[PresetCount];

    /// <summary>Zuletzt gehörter Sender oder <c>null</c>.</summary>
    public RadioStation? LastStation { get; set; }

    /// <summary>Speicherplatz des zuletzt gehörten Senders (0–15) oder -1.</summary>
    public int LastPresetIndex { get; set; } = -1;
}

/// <summary>
/// Liest und schreibt die Tuner-Einstellungen in %AppData%\AF.TapeDeck\radio.json.
/// Fehler beim Lesen ergeben leere Speicher, Fehler beim Schreiben werden
/// ignoriert – der Tuner funktioniert in jedem Fall.
/// </summary>
internal static class RadioSettingsStore
{
    /// <summary>Speicherort.</summary>
    private static readonly string SettingsPath = AppDataFolder.GetFilePath("radio.json");

    /// <summary>
    /// Liest die Einstellungen; die Liste der Speicher hat immer genau <see cref="RadioSettings.PresetCount"/> Plätze.
    /// </summary>
    /// <returns>Die Einstellungen.</returns>
    public static RadioSettings Load()
    {
        RadioSettings settings = new();
        try
        {
            if (File.Exists(SettingsPath))
            {
                settings = JsonSerializer.Deserialize(File.ReadAllBytes(SettingsPath), RadioSettingsJsonContext.Default.RadioSettings) ?? new RadioSettings();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Unlesbar: mit leeren Speichern weiterarbeiten
        }

        // Immer genau 16 Plätze (ältere Dateien mit acht Plätzen bzw. beschädigte angleichen; belegte Plätze bleiben)
        RadioStation?[] presets = settings.Presets ?? [];
        if (presets.Length != RadioSettings.PresetCount)
        {
            Array.Resize(ref presets, RadioSettings.PresetCount);
            settings.Presets = presets;
        }

        return settings;
    }

    /// <summary>
    /// Speichert die Einstellungen (atomar über eine temporäre Datei).
    /// </summary>
    /// <param name="settings">Einstellungen.</param>
    public static void Save(RadioSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            string temporaryPath = SettingsPath + ".tmp";
            File.WriteAllBytes(temporaryPath, JsonSerializer.SerializeToUtf8Bytes(settings, RadioSettingsJsonContext.Default.RadioSettings));
            File.Move(temporaryPath, SettingsPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Nicht kritisch – die Speicher gelten dann nur bis zum Programmende
        }
    }
}

/// <summary>
/// Quellgenerierter JSON-Kontext der Tuner-Einstellungen.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(RadioSettings))]
internal sealed partial class RadioSettingsJsonContext : JsonSerializerContext
{
}
