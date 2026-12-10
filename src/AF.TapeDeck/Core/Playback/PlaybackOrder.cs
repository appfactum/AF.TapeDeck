using AF.TapeDeck.Core.Playlists;
using AF.TapeDeck.Core.Songs;

namespace AF.TapeDeck.Core.Playback;

/// <summary>
/// Bestimmt die Abspielreihenfolge der Kassette mit den Funktionen
/// RANDOM, REPEAT und AUTO REVERSE:
/// <list type="bullet">
/// <item><b>RANDOM</b> – der nächste Titel wird zufällig gewählt, und zwar
/// "ohne Zurücklegen": Jeder Titel kommt einmal dran, bevor sich einer
/// wiederholt. Der nächste Zufallstitel steht bereits fest (z. B. für den
/// Tooltip von ▶▶|); |◀◀ springt zum zuvor gehörten Titel zurück.</item>
/// <item><b>REPEAT</b> – der aktuelle Titel wird am Ende wiederholt.</item>
/// <item><b>AUTO REVERSE</b> – nach dem letzten Titel geht es von vorn los
/// (mit RANDOM: eine neue Zufallsrunde beginnt).</item>
/// </list>
/// Die Tasten ▶▶| und |◀◀ springen unabhängig von AUTO REVERSE immer weiter
/// (am Kassettenende zum Anfang und umgekehrt).
/// </summary>
/// <example>
/// <code>
/// player.Order.IsRandom = true;
/// int next = player.Order.GetNextIndex();   // steht schon fest
/// </code>
/// </example>
public sealed class PlaybackOrder
{
    /// <summary>Maximale Länge des Verlaufs für |◀◀ im Zufallsmodus.</summary>
    private const int MaxHistory = 200;

    /// <summary>Die gesteuerte Playlist.</summary>
    private readonly Playlist playlist;

    /// <summary>In der aktuellen Zufallsrunde bereits gespielte Titel (Vergleich per Referenz).</summary>
    private readonly HashSet<Song> playedInRound = new(ReferenceEqualityComparer.Instance);

    /// <summary>Zuvor gehörte Titel (ältester zuerst) für |◀◀ im Zufallsmodus.</summary>
    private readonly List<Song> history = [];

    /// <summary>Zuletzt aktueller Titel (zum Erkennen eines Titelwechsels).</summary>
    private Song? lastCurrent;

    /// <summary>True, während |◀◀ im Zufallsmodus zurückspringt (dann kein neuer Verlaufseintrag).</summary>
    private bool navigatingBack;

    /// <summary>Bereits ausgewürfelter nächster Titel im Zufallsmodus.</summary>
    private Song? plannedRandom;

    /// <summary>True, wenn <see cref="plannedRandom"/> eine neue Zufallsrunde beginnt.</summary>
    private bool plannedStartsNewRound;

    /// <summary>
    /// Erstellt die Steuerung und verfolgt die Änderungen der Playlist.
    /// </summary>
    /// <param name="playlist">Zu steuernde Playlist.</param>
    public PlaybackOrder(Playlist playlist)
    {
        this.playlist = playlist ?? throw new ArgumentNullException(nameof(playlist));
        playlist.CurrentIndexChanged += (_, _) => onCurrentChanged();
        playlist.Changed += onPlaylistChanged;
    }

    /// <summary>
    /// Modus oder geplanter nächster Titel hat sich geändert (z. B. für
    /// Tastenbeleuchtung und Tooltips).
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>RANDOM: nächster Titel per Zufall.</summary>
    public bool IsRandom
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;

            // Neue Runde: Der laufende Titel gilt als gespielt
            playedInRound.Clear();
            history.Clear();
            if (playlist.CurrentSong is { } current)
            {
                playedInRound.Add(current);
            }

            planRandom();
            raiseChanged();
        }
    }

    /// <summary>REPEAT: aktuellen Titel am Ende wiederholen.</summary>
    public bool IsRepeat
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                raiseChanged();
            }
        }
    }

    /// <summary>AUTO REVERSE: nach dem letzten Titel von vorn beginnen.</summary>
    public bool IsAutoReverse
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                raiseChanged();
            }
        }
    }

    /// <summary>
    /// Index für die Taste ▶▶| (springt immer weiter).
    /// </summary>
    /// <returns>Index oder -1 bei leerer Kassette.</returns>
    public int GetNextIndex() =>
        IsRandom ? indexOf(plannedRandom) : playlist.GetNextIndex(wrapAround: true);

    /// <summary>
    /// Index des Titels, der am Ende des aktuellen automatisch folgt.
    /// </summary>
    /// <returns>Index oder -1, wenn die Wiedergabe endet.</returns>
    public int GetFollowingIndex()
    {
        if (IsRepeat && playlist.CurrentIndex >= 0)
        {
            return playlist.CurrentIndex;
        }

        if (IsRandom)
        {
            return plannedStartsNewRound && !IsAutoReverse ? -1 : indexOf(plannedRandom);
        }

        return playlist.GetNextIndex(wrapAround: IsAutoReverse);
    }

    /// <summary>
    /// Index für die Taste |◀◀, ohne etwas zu verändern (z. B. für den Tooltip).
    /// Im Zufallsmodus der zuvor gehörte Titel, sonst der vorherige.
    /// </summary>
    /// <returns>Index oder -1 bei leerer Kassette.</returns>
    public int PeekPreviousIndex()
    {
        int index = IsRandom ? findInHistory(remove: false) : -1;
        return index >= 0 ? index : playlist.GetPreviousIndex(wrapAround: true);
    }

    /// <summary>
    /// Index für die Taste |◀◀ beim tatsächlichen Zurückspringen: Im
    /// Zufallsmodus wird der Verlauf bis zum Ziel abgebaut.
    /// </summary>
    /// <returns>Index oder -1 bei leerer Kassette.</returns>
    public int TakePreviousIndex()
    {
        int index = IsRandom ? findInHistory(remove: true) : -1;
        navigatingBack = index >= 0 && index != playlist.CurrentIndex;
        return index >= 0 ? index : playlist.GetPreviousIndex(wrapAround: true);
    }

    /// <summary>
    /// Titelwechsel: Verlauf fortschreiben, Titel als gespielt markieren und
    /// den nächsten Zufallstitel auswürfeln.
    /// </summary>
    private void onCurrentChanged()
    {
        Song? current = playlist.CurrentSong;
        if (!ReferenceEquals(current, lastCurrent))
        {
            if (lastCurrent is not null && !navigatingBack)
            {
                history.Add(lastCurrent);
                if (history.Count > MaxHistory)
                {
                    history.RemoveAt(0);
                }
            }

            lastCurrent = current;
        }

        navigatingBack = false;

        if (current is not null)
        {
            // Der erste Titel einer neuen Zufallsrunde startet eine neue Zählung
            if (plannedStartsNewRound && ReferenceEquals(current, plannedRandom))
            {
                playedInRound.Clear();
            }

            playedInRound.Add(current);
        }

        planRandom();
        raiseChanged();
    }

    /// <summary>
    /// Kassette geändert: Beim Leeren beginnt alles neu; sonst wird nur der
    /// nächste Zufallstitel neu gewählt (er könnte entfernt worden sein).
    /// </summary>
    private void onPlaylistChanged(object? sender, PlaylistChangedEventArgs e)
    {
        if (e.Kind == PlaylistChangeKind.Cleared)
        {
            playedInRound.Clear();
            history.Clear();
            lastCurrent = null;
        }
        else if (e.Kind == PlaylistChangeKind.Moved)
        {
            // Reihenfolge ist im Zufallsmodus ohne Bedeutung
            raiseChanged();
            return;
        }

        planRandom();
        raiseChanged();
    }

    /// <summary>
    /// Würfelt den nächsten Zufallstitel aus: bevorzugt einen in dieser
    /// Runde noch nicht gespielten; sind alle gespielt, beginnt eine neue
    /// Runde (ohne den laufenden Titel direkt zu wiederholen).
    /// </summary>
    private void planRandom()
    {
        plannedRandom = null;
        plannedStartsNewRound = false;

        IReadOnlyList<Song> songs = playlist.Songs;
        if (!IsRandom || songs.Count == 0)
        {
            return;
        }

        Song? current = playlist.CurrentSong;
        int candidates = countCandidates(songs, current, skipPlayed: true);
        if (candidates == 0)
        {
            plannedStartsNewRound = true;
            candidates = countCandidates(songs, current, skipPlayed: false);
            if (candidates == 0)
            {
                // Nur ein Titel auf der Kassette
                plannedRandom = current;
                return;
            }
        }

        plannedRandom = pickCandidate(songs, current, !plannedStartsNewRound, Random.Shared.Next(candidates));
    }

    /// <summary>
    /// Zählt die möglichen Zufallstitel.
    /// </summary>
    /// <param name="songs">Titel der Kassette.</param>
    /// <param name="current">Laufender Titel (nie Kandidat).</param>
    /// <param name="skipPlayed">True: in dieser Runde gespielte Titel auslassen.</param>
    /// <returns>Anzahl der Kandidaten.</returns>
    private int countCandidates(IReadOnlyList<Song> songs, Song? current, bool skipPlayed)
    {
        int count = 0;
        foreach (Song song in songs)
        {
            if (isCandidate(song, current, skipPlayed))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Liefert den n-ten Kandidaten (ohne Zwischenliste).
    /// </summary>
    /// <param name="songs">Titel der Kassette.</param>
    /// <param name="current">Laufender Titel.</param>
    /// <param name="skipPlayed">True: gespielte Titel auslassen.</param>
    /// <param name="position">Position unter den Kandidaten.</param>
    /// <returns>Der gewählte Titel.</returns>
    private Song? pickCandidate(IReadOnlyList<Song> songs, Song? current, bool skipPlayed, int position)
    {
        foreach (Song song in songs)
        {
            if (isCandidate(song, current, skipPlayed) && position-- == 0)
            {
                return song;
            }
        }

        return null;
    }

    /// <summary>
    /// Prüft, ob ein Titel als nächster Zufallstitel infrage kommt.
    /// </summary>
    /// <param name="song">Zu prüfender Titel.</param>
    /// <param name="current">Laufender Titel (nie Kandidat).</param>
    /// <param name="skipPlayed">True: in dieser Runde gespielte Titel ausschließen.</param>
    /// <returns>True, wenn der Titel gewählt werden darf.</returns>
    private bool isCandidate(Song song, Song? current, bool skipPlayed) =>
        !ReferenceEquals(song, current) && (!skipPlayed || !playedInRound.Contains(song));

    /// <summary>
    /// Sucht im Verlauf den zuletzt gehörten Titel, der noch auf der Kassette ist.
    /// </summary>
    /// <param name="remove">True: Verlauf bis einschließlich des Treffers abbauen.</param>
    /// <returns>Index in der Playlist oder -1.</returns>
    private int findInHistory(bool remove)
    {
        for (int position = history.Count - 1; position >= 0; position--)
        {
            int index = indexOf(history[position]);
            if (remove)
            {
                history.RemoveAt(position);
            }

            if (index >= 0)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    /// Index eines Titels in der Playlist (Vergleich per Referenz).
    /// </summary>
    /// <param name="song">Gesuchter Titel oder <c>null</c>.</param>
    /// <returns>Index oder -1.</returns>
    private int indexOf(Song? song)
    {
        if (song is null)
        {
            return -1;
        }

        IReadOnlyList<Song> songs = playlist.Songs;
        for (int index = 0; index < songs.Count; index++)
        {
            if (ReferenceEquals(songs[index], song))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    /// Meldet eine Änderung.
    /// </summary>
    private void raiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
