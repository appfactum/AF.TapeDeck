using AF.TapeDeck.Core.Radio;

namespace AF.TapeDeck.ViewModels;

/// <summary>
/// Vertrag für ViewModels, die das Kassettenfenster bedienen können: Es
/// benötigt die Playlist (Titelliste) und das Deck (Spulen im Sichtfenster).
/// Implementiert vom MainViewModel; das Kassettenfenster bleibt dadurch vom
/// konkreten Hauptfenster unabhängig.
/// </summary>
public interface ICassetteHost
{
    /// <summary>Kassettendeck (Spulenzustand für das Sichtfenster).</summary>
    DeckViewModel Deck { get; }

    /// <summary>Playlist (Titelliste auf dem Etikett).</summary>
    PlaylistViewModel Playlist { get; }

    /// <summary>Ausgang des Radio-Tuners (Quelle des Recorders "AF.TAPEDECK Tuner").</summary>
    RadioOutput TunerOutput { get; }
}
