using AF.TapeDeck.Core.Songs;

namespace AF.TapeDeck.Core.Playlists;

/// <summary>
/// Art einer Playlist-Änderung.
/// </summary>
public enum PlaylistChangeKind
{
    /// <summary>Titel wurden am Ende angefügt.</summary>
    Added,

    /// <summary>Die Playlist wurde geleert.</summary>
    Cleared,

    /// <summary>Ein Titel wurde an eine andere Position verschoben.</summary>
    Moved,

    /// <summary>Ein Titel wurde aus der Playlist entfernt.</summary>
    Removed
}

/// <summary>
/// Ereignisdaten einer Playlist-Änderung.
/// </summary>
/// <param name="kind">Art der Änderung.</param>
/// <param name="startIndex">Index des ersten betroffenen Titels (bei Moved: bisherige Position).</param>
/// <param name="count">Anzahl der betroffenen Titel.</param>
/// <param name="newIndex">Bei Moved: neue Position des Titels, sonst -1.</param>
public sealed class PlaylistChangedEventArgs(PlaylistChangeKind kind, int startIndex, int count, int newIndex = -1) : EventArgs
{
    /// <summary>Art der Änderung.</summary>
    public PlaylistChangeKind Kind { get; } = kind;

    /// <summary>Index des ersten betroffenen Titels.</summary>
    public int StartIndex { get; } = startIndex;

    /// <summary>Anzahl der betroffenen Titel.</summary>
    public int Count { get; } = count;

    /// <summary>Bei <see cref="PlaylistChangeKind.Moved"/>: neue Position des Titels, sonst -1.</summary>
    public int NewIndex { get; } = newIndex;
}

/// <summary>
/// Wiedergabeliste: verwaltet Titel und den aktuellen Index, löst Ordner
/// rekursiv in Audiodateien auf und berechnet Vor-/Zurück-Positionen.
/// Nicht threadsicher – Zugriffe aus genau einem Thread (z. B. dem UI-Thread).
/// </summary>
public sealed class Playlist
{
    /// <summary>Rekursive Ordnersuche; nicht lesbare Verzeichnisse werden übersprungen.</summary>
    private static readonly EnumerationOptions RecursiveEnumeration = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true
    };

    private readonly List<Song> songs = [];

    /// <summary>Alle Titel in Wiedergabe-Reihenfolge.</summary>
    public IReadOnlyList<Song> Songs => songs;

    /// <summary>Anzahl der Titel.</summary>
    public int Count => songs.Count;

    /// <summary>Index des aktuellen Titels (-1 = keiner).</summary>
    public int CurrentIndex
    {
        get;
        private set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            CurrentIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    } = -1;

    /// <summary>Aktueller Titel oder <c>null</c>.</summary>
    public Song? CurrentSong => CurrentIndex >= 0 ? songs[CurrentIndex] : null;

    /// <summary>
    /// Name der Playlist (z. B. des geladenen oder gespeicherten Mixtapes);
    /// leer bei einer neuen, unbenannten Playlist.
    /// </summary>
    public string Name
    {
        get;
        set
        {
            value ??= string.Empty;
            if (field == value)
            {
                return;
            }

            field = value;
            NameChanged?.Invoke(this, EventArgs.Empty);
        }
    } = string.Empty;

    /// <summary>Der Name der Playlist hat sich geändert.</summary>
    public event EventHandler? NameChanged;

    /// <summary>Titel wurden hinzugefügt oder die Liste wurde geleert.</summary>
    public event EventHandler<PlaylistChangedEventArgs>? Changed;

    /// <summary>Der aktuelle Index hat sich geändert.</summary>
    public event EventHandler? CurrentIndexChanged;

    /// <summary>
    /// Fügt Dateien und/oder Ordner hinzu. Ordner werden rekursiv durchsucht
    /// (Treffer alphabetisch), nicht unterstützte Dateien ignoriert.
    /// </summary>
    /// <param name="paths">Datei- und Ordnerpfade.</param>
    /// <returns>Index des ersten neuen Titels oder -1, wenn nichts hinzukam.</returns>
    public int Add(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return AddSongs(createSongs(paths));
    }

    /// <summary>
    /// Fügt bereits erzeugte Titel an (z. B. die Titel eines Tape-Pakets).
    /// </summary>
    /// <param name="newSongs">Anzufügende Titel.</param>
    /// <returns>Index des ersten neuen Titels oder -1, wenn nichts hinzukam.</returns>
    public int AddSongs(IEnumerable<Song> newSongs)
    {
        ArgumentNullException.ThrowIfNull(newSongs);

        int startIndex = songs.Count;
        songs.AddRange(newSongs);

        int added = songs.Count - startIndex;
        if (added == 0)
        {
            return -1;
        }

        Changed?.Invoke(this, new PlaylistChangedEventArgs(PlaylistChangeKind.Added, startIndex, added));
        return startIndex;
    }

    /// <summary>
    /// Entfernt alle Titel; die Playlist wird wieder unbenannt.
    /// </summary>
    public void Clear()
    {
        Name = string.Empty;
        if (songs.Count == 0)
        {
            return;
        }

        songs.Clear();
        Changed?.Invoke(this, new PlaylistChangedEventArgs(PlaylistChangeKind.Cleared, 0, 0));
        CurrentIndex = -1;
    }

    /// <summary>
    /// Verschiebt einen Titel an eine neue Position. Der aktuelle Index wird so
    /// mitgeführt, dass er weiterhin auf denselben (laufenden) Titel zeigt –
    /// die Wiedergabe wird nicht unterbrochen.
    /// </summary>
    /// <param name="oldIndex">Bisherige Position.</param>
    /// <param name="newIndex">Neue Position (bezogen auf die Liste nach dem Verschieben).</param>
    /// <returns>True, wenn sich die Reihenfolge geändert hat.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Ein Index liegt außerhalb der Playlist.</exception>
    public bool Move(int oldIndex, int newIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(oldIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(oldIndex, songs.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(newIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(newIndex, songs.Count);

        if (oldIndex == newIndex)
        {
            return false;
        }

        Song song = songs[oldIndex];
        songs.RemoveAt(oldIndex);
        songs.Insert(newIndex, song);

        // Aktuellen Index nachführen: Er soll auf denselben Titel zeigen wie vorher
        int current = CurrentIndex;
        int newCurrent = current;
        if (current == oldIndex)
        {
            newCurrent = newIndex;
        }
        else if (oldIndex < current && newIndex >= current)
        {
            newCurrent = current - 1;
        }
        else if (oldIndex > current && newIndex <= current)
        {
            newCurrent = current + 1;
        }

        Changed?.Invoke(this, new PlaylistChangedEventArgs(PlaylistChangeKind.Moved, oldIndex, 1, newIndex));
        CurrentIndex = newCurrent;
        return true;
    }

    /// <summary>
    /// Entfernt einen Titel aus der Playlist (die Datei bleibt unberührt). Der
    /// aktuelle Index wird nachgeführt: Liegt der entfernte Titel davor, rückt
    /// er um eins nach vorn; war es der aktuelle Titel selbst, ist danach kein
    /// Titel mehr aktuell (-1). Wie es mit der Wiedergabe weitergeht,
    /// entscheidet der Aufrufer (siehe AudioPlayer.RemoveTrack).
    /// </summary>
    /// <param name="index">Position des Titels.</param>
    /// <exception cref="ArgumentOutOfRangeException">Der Index liegt außerhalb der Playlist.</exception>
    public void RemoveAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, songs.Count);

        songs.RemoveAt(index);

        int current = CurrentIndex;
        int newCurrent = index < current ? current - 1
            : index == current ? -1
            : current;

        Changed?.Invoke(this, new PlaylistChangedEventArgs(PlaylistChangeKind.Removed, index, 1));
        CurrentIndex = newCurrent;
    }

    /// <summary>
    /// Macht den Titel am Index zum aktuellen.
    /// </summary>
    /// <param name="index">Index innerhalb der Playlist.</param>
    /// <returns>Der Titel oder <c>null</c> bei ungültigem Index.</returns>
    public Song? Select(int index)
    {
        if ((uint)index >= (uint)songs.Count)
        {
            return null;
        }

        CurrentIndex = index;
        return songs[index];
    }

    /// <summary>
    /// Ermittelt den Index des nächsten Titels.
    /// </summary>
    /// <param name="wrapAround">True: nach dem letzten wieder zum ersten.</param>
    /// <returns>Index oder -1, wenn es keinen nächsten gibt.</returns>
    public int GetNextIndex(bool wrapAround)
    {
        if (songs.Count == 0)
        {
            return -1;
        }

        if (CurrentIndex < 0)
        {
            return 0;
        }

        int next = CurrentIndex + 1;
        return next < songs.Count ? next : wrapAround ? 0 : -1;
    }

    /// <summary>
    /// Ermittelt den Index des vorherigen Titels.
    /// </summary>
    /// <param name="wrapAround">True: vor dem ersten zum letzten.</param>
    /// <returns>Index oder -1, wenn es keinen vorherigen gibt.</returns>
    public int GetPreviousIndex(bool wrapAround)
    {
        if (songs.Count == 0)
        {
            return -1;
        }

        if (CurrentIndex < 0)
        {
            return 0;
        }

        int previous = CurrentIndex - 1;
        return previous >= 0 ? previous : wrapAround ? songs.Count - 1 : -1;
    }

    /// <summary>
    /// Erzeugt lazy Titel für alle unterstützten Dateien der Pfade.
    /// </summary>
    /// <param name="paths">Datei- und/oder Ordnerpfade.</param>
    /// <returns>Erzeugte Titel.</returns>
    private static IEnumerable<Song> createSongs(IEnumerable<string> paths)
    {
        foreach (string filePath in expandToAudioFiles(paths))
        {
            if (Song.TryCreate(filePath, out Song? song))
            {
                yield return song;
            }
        }
    }

    /// <summary>
    /// Löst Datei- und Ordnerpfade lazy in unterstützte Audiodateien auf
    /// (keine Zwischenliste je Ordner im Speicher).
    /// </summary>
    /// <param name="paths">Datei- und/oder Ordnerpfade.</param>
    /// <returns>Alle unterstützten Audiodateien.</returns>
    private static IEnumerable<string> expandToAudioFiles(IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            if (Directory.Exists(path))
            {
                IEnumerable<string> foundFiles = Directory
                    .EnumerateFiles(path, "*", RecursiveEnumeration)
                    .Where(Song.IsSupported)
                    .Order(StringComparer.OrdinalIgnoreCase);

                foreach (string foundFile in foundFiles)
                {
                    yield return foundFile;
                }
            }
            else if (Song.IsSupported(path))
            {
                yield return path;
            }
        }
    }
}
