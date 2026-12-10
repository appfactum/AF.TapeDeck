using System.Text.Json;

namespace AF.TapeDeck.Core.Playlists;

/// <summary>
/// Ein Eintrag im Mixtape-Verzeichnis.
/// </summary>
/// <param name="FilePath">Vollständiger Pfad der Mixtape-Datei.</param>
public sealed record MixtapeEntry(string FilePath)
{
    /// <summary>Name des Mixtapes (Dateiname ohne Erweiterung – so wird es auch gespeichert).</summary>
    public string Name => Path.GetFileNameWithoutExtension(FilePath);
}

/// <summary>
/// Verzeichnis der bekannten Mixtape-Dateien ("Regal"). Merkt sich die Pfade
/// gespeicherter und geladener Mixtapes über Programmstarts hinweg, zuletzt
/// verwendete zuerst. Das Verzeichnis selbst ist eine kleine JSON-Datei
/// (Standard: %AppData%\AF.TapeDeck\mixtapes.json); es enthält nur
/// Pfade, die Mixtapes selbst bleiben, wo der Benutzer sie gespeichert hat.
/// Das Schreiben des Verzeichnisses erfolgt "best effort": Ein Fehler dabei
/// (z. B. schreibgeschütztes Profil) beeinträchtigt die Wiedergabe nie.
/// Nicht threadsicher – Zugriffe aus genau einem Thread (z. B. dem UI-Thread).
/// </summary>
public sealed class MixtapeLibrary
{
    /// <summary>Pfade werden unter Windows ohne Groß-/Kleinschreibung verglichen.</summary>
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    /// <summary>Speicherort des Verzeichnisses.</summary>
    private readonly string storePath;

    /// <summary>Einträge, zuletzt verwendete zuerst.</summary>
    private readonly List<MixtapeEntry> entries = [];

    /// <summary>
    /// Erstellt das Verzeichnis und lädt die gespeicherten Einträge.
    /// </summary>
    /// <param name="storePath">Speicherort; <c>null</c> = Standardpfad im Benutzerprofil.</param>
    public MixtapeLibrary(string? storePath = null)
    {
        this.storePath = storePath ?? DefaultStorePath;
        readStore();
    }

    /// <summary>Standard-Speicherort des Verzeichnisses im Benutzerprofil.</summary>
    public static string DefaultStorePath { get; } = AppDataFolder.GetFilePath("mixtapes.json");

    /// <summary>Alle bekannten Mixtapes, zuletzt verwendete zuerst.</summary>
    public IReadOnlyList<MixtapeEntry> Entries => entries;

    /// <summary>Das Verzeichnis hat sich geändert (hinzugefügt, entfernt, neu eingelesen).</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Liest das Verzeichnis neu ein (z. B. weil eine zweite Programminstanz es
    /// geändert hat) und entfernt Einträge, deren Datei nicht mehr existiert.
    /// </summary>
    /// <returns>Anzahl der entfernten, nicht mehr vorhandenen Mixtapes.</returns>
    public int Refresh()
    {
        readStore();
        int removedCount = entries.RemoveAll(static entry => !File.Exists(entry.FilePath));
        if (removedCount > 0)
        {
            writeStore();
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return removedCount;
    }

    /// <summary>
    /// Nimmt ein Mixtape auf bzw. stellt es an die erste Stelle (zuletzt verwendet).
    /// </summary>
    /// <param name="filePath">Pfad der Mixtape-Datei.</param>
    public void Register(string filePath)
    {
        string fullPath = Path.GetFullPath(filePath);
        entries.RemoveAll(entry => PathComparer.Equals(entry.FilePath, fullPath));
        entries.Insert(0, new MixtapeEntry(fullPath));
        writeStore();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Entfernt ein Mixtape aus dem Verzeichnis (die Datei bleibt erhalten).
    /// </summary>
    /// <param name="filePath">Pfad der Mixtape-Datei.</param>
    /// <returns>True, wenn ein Eintrag entfernt wurde.</returns>
    public bool Remove(string filePath)
    {
        string fullPath = Path.GetFullPath(filePath);
        if (entries.RemoveAll(entry => PathComparer.Equals(entry.FilePath, fullPath)) == 0)
        {
            return false;
        }

        writeStore();
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// Liest die Einträge aus der Verzeichnisdatei (fehlende oder defekte
    /// Datei = leeres Verzeichnis).
    /// </summary>
    private void readStore()
    {
        entries.Clear();

        try
        {
            if (!File.Exists(storePath))
            {
                return;
            }

            MixtapeLibraryDocument? document = JsonSerializer.Deserialize(
                File.ReadAllBytes(storePath), MixtapeJsonContext.Default.MixtapeLibraryDocument);

            var knownPaths = new HashSet<string>(PathComparer);
            foreach (string path in document?.Mixtapes ?? Array.Empty<string>())
            {
                // Doppelte oder leere Einträge stillschweigend auslassen
                if (!string.IsNullOrWhiteSpace(path) && knownPaths.Add(path))
                {
                    entries.Add(new MixtapeEntry(path));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            entries.Clear();
        }
    }

    /// <summary>
    /// Schreibt das Verzeichnis (zuerst in eine temporäre Datei, dann ersetzen).
    /// Fehler werden bewusst ignoriert – siehe Klassenbeschreibung.
    /// </summary>
    private void writeStore()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(storePath)!);

            var document = new MixtapeLibraryDocument([.. entries.Select(static entry => entry.FilePath)]);
            string temporaryPath = storePath + ".tmp";
            File.WriteAllBytes(temporaryPath, JsonSerializer.SerializeToUtf8Bytes(document, MixtapeJsonContext.Default.MixtapeLibraryDocument));
            File.Move(temporaryPath, storePath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: Das Verzeichnis ist eine Komfortfunktion
        }
    }
}

/// <summary>
/// Dateistruktur des Mixtape-Verzeichnisses.
/// </summary>
/// <param name="Mixtapes">Pfade der bekannten Mixtapes, zuletzt verwendete zuerst.</param>
internal sealed record MixtapeLibraryDocument(IReadOnlyList<string>? Mixtapes);
