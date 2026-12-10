using System.Windows.Media;
using AF.TapeDeck.Core.Encoders;
using AF.TapeDeck.Core.Playlists;
using AF.TapeDeck.Infrastructure;

namespace AF.TapeDeck.ViewModels;

/// <summary>
/// ViewModel des Aufnahmedialogs im Kassetten-Layout: Name des Tapes und
/// Zielordner. Enthält die Kassette Titel einer Audio-CD, kommen zwei
/// Auswahlen hinzu: Ziel (ein Tape oder einzelne Dateien plus Mixtape-Liste
/// in einem Unterordner) und Format der CD-Titel (AAC, MP3, FLAC, Ogg Vorbis).
/// Prüft die Eingaben laufend und meldet Hinweise (fehlender Name,
/// ungültige Zeichen, vorhandenes Ziel wird ersetzt).
/// </summary>
public sealed class TapeNameViewModel : ObservableObject
{
    /// <summary>Innerhalb einer Programmsitzung zuletzt gewählter Ordner.</summary>
    private static string? lastFolderPath;

    /// <summary>
    /// Erstellt das ViewModel mit Namensvorschlag; als Ordner dient der zuletzt
    /// gewählte, sonst der Standardordner.
    /// </summary>
    /// <param name="suggestedName">Vorgeschlagener Name (z. B. Name des Mixtapes).</param>
    /// <param name="lengthText">Bandlängen-Aufdruck der aufzunehmenden Kassette, z. B. "C-60".</param>
    /// <param name="hasCdTracks">True, wenn die Kassette Titel einer Audio-CD enthält (Ziel- und Formatwahl).</param>
    /// <param name="cdFormat">Vorgewähltes Format der CD-Titel.</param>
    public TapeNameViewModel(string suggestedName, string lengthText = "C-90", bool hasCdTracks = false,
        AudioExportFormat cdFormat = AudioExportFormat.Aac)
    {
        HasCdTracks = hasCdTracks;
        Format = cdFormat;
        TapeName = suggestedName;
        LengthText = lengthText;
        FolderPath = lastFolderPath ?? DefaultFolderPath;
    }

    /// <summary>Standardordner für Tapes: %AppData%\Music (wird bei Bedarf angelegt).</summary>
    public static string DefaultFolderPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Music");

    /// <summary>Name des Tapes (ohne Erweiterung); erscheint live auf dem Kassettenetikett.</summary>
    public string TapeName
    {
        get;
        set
        {
            if (SetProperty(ref field, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(CassetteColor));
                validate();
            }
        }
    } = string.Empty;

    /// <summary>
    /// Farbe der Kassette, wie sie später im Regal und im Deck erscheint
    /// (ändert sich live mit dem Namen).
    /// </summary>
    public Color CassetteColor => CassetteColors.ForName(TapeName.Trim());

    /// <summary>True, wenn die Kassette Titel einer Audio-CD enthält (Ziel- und Formatwahl sichtbar).</summary>
    public bool HasCdTracks { get; }

    /// <summary>
    /// True, wenn die erweiterten Optionen (Ziel und Format) aufgeklappt sind.
    /// Standard: zugeklappt – aufgenommen wird dann ein Tape mit AAC.
    /// </summary>
    public bool ShowAdvancedOptions { get; set => SetProperty(ref field, value); }

    /// <summary>Ziel: einzelne Dateien plus Mixtape-Liste (statt eines Tapes).</summary>
    public bool SaveAsFiles
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(SaveAsTape));
                validate();
            }
        }
    }

    /// <summary>Ziel: ein Tape (Gegenstück zu <see cref="SaveAsFiles"/> für die Auswahlknöpfe).</summary>
    public bool SaveAsTape
    {
        get => !SaveAsFiles;
        set => SaveAsFiles = !value;
    }

    /// <summary>Format der CD-Titel.</summary>
    public AudioExportFormat Format
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(IsAac));
                OnPropertyChanged(nameof(IsMp3));
                OnPropertyChanged(nameof(IsFlac));
                OnPropertyChanged(nameof(IsOggVorbis));
                OnPropertyChanged(nameof(FormatDescription));
            }
        }
    }

    /// <summary>Auswahlknopf AAC.</summary>
    public bool IsAac { get => Format == AudioExportFormat.Aac; set => selectFormat(value, AudioExportFormat.Aac); }

    /// <summary>Auswahlknopf MP3.</summary>
    public bool IsMp3 { get => Format == AudioExportFormat.Mp3; set => selectFormat(value, AudioExportFormat.Mp3); }

    /// <summary>Auswahlknopf FLAC.</summary>
    public bool IsFlac { get => Format == AudioExportFormat.Flac; set => selectFormat(value, AudioExportFormat.Flac); }

    /// <summary>Auswahlknopf Ogg Vorbis.</summary>
    public bool IsOggVorbis { get => Format == AudioExportFormat.OggVorbis; set => selectFormat(value, AudioExportFormat.OggVorbis); }

    /// <summary>Beschreibung des gewählten Formats (Qualität, Größe).</summary>
    public string FormatDescription => Format.GetDescription();

    /// <summary>Unterordner für die Dateien: Ordner\Name.</summary>
    public string ExportFolder => Path.Combine(FolderPath, TrackFileNames.Sanitize(TapeName.Trim()));

    /// <summary>Ziel als Text unter dem Ordner, z. B. "Tape file: …" bzw. "Files … go to: …".</summary>
    public string TargetText => SaveAsFiles ? $"Files and mixtape list go to:  {ExportFolder}" : $"Tape file:  {FilePath}";

    /// <summary>Bandlängen-Aufdruck der Kassette im Dialog (Laufzeit der aufzunehmenden Titel).</summary>
    public string LengthText { get; }

    /// <summary>Zielordner des Tapes.</summary>
    public string FolderPath
    {
        get;
        set
        {
            if (SetProperty(ref field, value ?? string.Empty))
            {
                validate();
            }
        }
    } = string.Empty;

    /// <summary>Vollständiger Pfad der Tape-Datei.</summary>
    public string FilePath => Path.Combine(FolderPath, TapeName.Trim() + MixtapePackage.Extension);

    /// <summary>True, wenn mit den Eingaben aufgenommen werden kann.</summary>
    public bool CanRecord { get; private set => SetProperty(ref field, value); }

    /// <summary>Hinweis oder Fehlermeldung zur Eingabe (oder <c>null</c>).</summary>
    public string? Message
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(HasMessage));
            }
        }
    }

    /// <summary>True, wenn ein Hinweis angezeigt wird.</summary>
    public bool HasMessage => Message is not null;

    /// <summary>
    /// Merkt sich den Ordner für die nächste Aufnahme in dieser Programmsitzung.
    /// </summary>
    public void Confirm() => lastFolderPath = FolderPath;

    /// <summary>
    /// Prüft Name und Ordner und setzt Hinweis sowie Freigabe.
    /// </summary>
    private void validate()
    {
        string name = TapeName.Trim();

        if (name.Length == 0)
        {
            setState(false, "Please enter a name for the tape.");
        }
        else if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            setState(false, "The name must not contain any of these characters:  \\ / : * ? \" < > |");
        }
        else if (!Path.IsPathFullyQualified(FolderPath))
        {
            setState(false, "Please choose a folder for the tape.");
        }
        else if (SaveAsFiles)
        {
            setState(true, folderHasEntries(ExportFolder)
                ? "This folder already exists – files with the same names will be replaced."
                : null);
        }
        else if (File.Exists(FilePath))
        {
            // Erlaubt, aber deutlich darauf hinweisen
            setState(true, "A tape with this name already exists and will be replaced.");
        }
        else
        {
            setState(true, null);
        }

        OnPropertyChanged(nameof(FilePath));
        OnPropertyChanged(nameof(ExportFolder));
        OnPropertyChanged(nameof(TargetText));
    }

    /// <summary>
    /// Prüft, ob ein Ordner existiert und nicht leer ist (Zugriffsfehler gelten als "nein").
    /// </summary>
    /// <param name="folder">Ordner.</param>
    /// <returns>True, wenn er Einträge enthält.</returns>
    private static bool folderHasEntries(string folder)
    {
        try
        {
            return Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Wählt ein Format über einen Auswahlknopf (nur beim Einschalten).
    /// </summary>
    /// <param name="selected">Neuer Zustand des Knopfes.</param>
    /// <param name="format">Format des Knopfes.</param>
    private void selectFormat(bool selected, AudioExportFormat format)
    {
        if (selected)
        {
            Format = format;
        }
    }

    /// <summary>
    /// Setzt Freigabe und Hinweis gemeinsam.
    /// </summary>
    /// <param name="canRecord">True, wenn aufgenommen werden kann.</param>
    /// <param name="message">Hinweis oder <c>null</c>.</param>
    private void setState(bool canRecord, string? message)
    {
        CanRecord = canRecord;
        Message = message;
    }
}
