using System.Windows.Input;
using System.Windows.Media;
using AF.TapeDeck.Core.AudioCd;
using AF.TapeDeck.Core.Playlists;
using AF.TapeDeck.Infrastructure;

namespace AF.TapeDeck.ViewModels;

/// <summary>
/// Eine Kassettenhülle im Regal: Rücken mit Mixtape-Namen, Klick lädt,
/// Ziehen auf den Papierkorb entfernt die Kassette aus dem Regal (die Datei bleibt).
/// Eine eingelegte Audio-CD erscheint ebenfalls als Kassette (mit CD-Kennung);
/// sie steht nur im Regal, solange sie im Laufwerk liegt.
/// </summary>
public sealed class MixtapeShelfItemViewModel
{
    /// <summary>
    /// Erstellt den Regaleintrag für eine Mixtape- bzw. Tape-Datei.
    /// </summary>
    /// <param name="entry">Eintrag aus dem Mixtape-Verzeichnis.</param>
    /// <param name="load">Aktion zum Laden.</param>
    public MixtapeShelfItemViewModel(MixtapeEntry entry, Action<MixtapeShelfItemViewModel> load)
        : this(entry.Name, entry.FilePath, load)
    {
        Entry = entry;
        Details = entry.FilePath;
    }

    /// <summary>
    /// Erstellt den Regaleintrag für eine eingelegte Audio-CD.
    /// </summary>
    /// <param name="audioCd">Eingelegte CD.</param>
    /// <param name="load">Aktion zum Laden.</param>
    public MixtapeShelfItemViewModel(AudioCdInfo audioCd, Action<MixtapeShelfItemViewModel> load)
        : this(audioCd.Name, audioCd.DriveRoot, load)
    {
        AudioCd = audioCd;
        Details = audioCd.Metadata switch
        {
            null => $"Audio CD in drive {audioCd.DriveRoot} – no track names found yet.",
            { IsManual: true } => $"Audio CD in drive {audioCd.DriveRoot} – names entered by hand.",
            { Source: { } source } => $"Audio CD in drive {audioCd.DriveRoot} – names from {source}.",
            _ => $"Audio CD in drive {audioCd.DriveRoot}."
        };
    }

    /// <summary>
    /// Gemeinsame Initialisierung.
    /// </summary>
    /// <param name="name">Beschriftung des Rückens.</param>
    /// <param name="filePath">Pfad (Datei bzw. Laufwerk).</param>
    /// <param name="load">Aktion zum Laden.</param>
    private MixtapeShelfItemViewModel(string name, string filePath, Action<MixtapeShelfItemViewModel> load)
    {
        Name = name;
        FilePath = filePath;
        LoadCommand = new RelayCommand(() => load(this));
        SpineBrush = CassetteColors.BrushForName(name);
    }

    /// <summary>Zugehöriger Verzeichniseintrag (<c>null</c> bei einer Audio-CD).</summary>
    public MixtapeEntry? Entry { get; }

    /// <summary>Eingelegte Audio-CD (<c>null</c> bei einer Mixtape-Datei).</summary>
    public AudioCdInfo? AudioCd { get; }

    /// <summary>True, wenn der Eintrag eine eingelegte Audio-CD ist (CD-Kennung auf dem Rücken).</summary>
    public bool IsAudioCd => AudioCd is not null;

    /// <summary>Name des Mixtapes bzw. der CD (Beschriftung des Rückens).</summary>
    public string Name { get; }

    /// <summary>Pfad der Mixtape-Datei bzw. des CD-Laufwerks.</summary>
    public string FilePath { get; }

    /// <summary>Text im Tooltip: Dateipfad bzw. Laufwerk und Herkunft der CD-Informationen.</summary>
    public string Details { get; } = string.Empty;

    /// <summary>
    /// Farbe der Rückenstreifen – dieselbe Farbe zeigt die Kassette im Deck
    /// (gemeinsamer, eingefrorener Pinsel aus <see cref="CassetteColors"/>).
    /// </summary>
    public SolidColorBrush SpineBrush { get; }

    /// <summary>Klick auf den Rücken: Mixtape laden.</summary>
    public ICommand LoadCommand { get; }
}
