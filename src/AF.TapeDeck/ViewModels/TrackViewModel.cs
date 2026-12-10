using AF.TapeDeck.Core.Songs;
using AF.TapeDeck.Infrastructure;

namespace AF.TapeDeck.ViewModels;

/// <summary>
/// Eine Zeile auf dem Kassettenetikett.
/// </summary>
/// <param name="song">Zugehöriger Titel.</param>
/// <param name="index">Position in der Playlist.</param>
public sealed class TrackViewModel(Song song, int index) : ObservableObject
{
    /// <summary>Zugehöriger Titel.</summary>
    public Song Song { get; } = song;

    /// <summary>Position in der Playlist (ändert sich beim Umsortieren).</summary>
    public int Index
    {
        get;
        internal set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(NumberText));
            }
        }
    } = index;

    /// <summary>Laufende Nummer, z. B. "03.".</summary>
    public string NumberText => $"{Index + 1:00}.";

    /// <summary>"Interpret – Titel" (bis zum Laden der Metadaten der Dateiname).</summary>
    public string DisplayName => Song.DisplayName;

    /// <summary>True, wenn dieser Titel gerade läuft.</summary>
    public bool IsCurrent { get; internal set => SetProperty(ref field, value); }

    /// <summary>
    /// Meldet die nachgeladenen Metadaten an die Oberfläche.
    /// </summary>
    internal void RefreshMetadata() => OnPropertyChanged(nameof(DisplayName));
}
