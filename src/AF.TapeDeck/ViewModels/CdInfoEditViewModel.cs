using System.Collections.ObjectModel;
using System.Net.Http;
using System.Windows.Media;
using AF.TapeDeck.Core.AudioCd;
using AF.TapeDeck.Infrastructure;

namespace AF.TapeDeck.ViewModels;

/// <summary>
/// Eine Titelzeile im Dialog "CD info".
/// </summary>
/// <param name="number">Titelnummer auf der CD.</param>
/// <param name="title">Bisheriger Titelname.</param>
/// <param name="artist">Interpret des Titels (bei Samplern), wird unverändert übernommen.</param>
public sealed class CdTrackEditViewModel(int number, string title, string? artist) : ObservableObject
{
    /// <summary>Titelnummer auf der CD.</summary>
    public int Number { get; } = number;

    /// <summary>Nummer zur Anzeige, z. B. "03.".</summary>
    public string NumberText => $"{Number:00}.";

    /// <summary>Interpret des Titels (nur bei abweichendem Interpreten).</summary>
    public string? Artist { get; private set; } = artist;

    /// <summary>Titelname (editierbar).</summary>
    public string Title { get; set => SetProperty(ref field, value ?? string.Empty); } = title;

    /// <summary>
    /// Übernimmt neue Angaben (z. B. nach "Erneut suchen").
    /// </summary>
    /// <param name="title">Titelname.</param>
    /// <param name="artist">Interpret des Titels.</param>
    internal void Load(string title, string? artist)
    {
        Title = title;
        Artist = artist;
    }
}

/// <summary>
/// ViewModel des Dialogs "CD info": Interpret, Album, Jahr und Titelnamen
/// einer eingelegten Audio-CD ansehen und korrigieren, die Suche in allen
/// Quellen wiederholen und die Kontakt-E-Mail für GnuDB hinterlegen.
/// Gespeichert werden Namen nur, wenn sie geändert wurden – sie haben dann
/// künftig Vorrang vor allen Quellen.
/// </summary>
public sealed class CdInfoEditViewModel : ObservableObject
{
    /// <summary>Bearbeitete CD.</summary>
    private readonly AudioCdInfo cd;

    /// <summary>Kassetten-ViewModel (Suche, Speichern).</summary>
    private readonly PlaylistViewModel playlist;

    /// <summary>Stand beim Öffnen bzw. nach der letzten Suche (zum Erkennen von Änderungen).</summary>
    private string originalState = string.Empty;

    /// <summary>
    /// Erstellt das ViewModel mit den aktuellen Angaben der CD.
    /// </summary>
    /// <param name="cd">Eingelegte CD.</param>
    /// <param name="playlist">Kassetten-ViewModel.</param>
    public CdInfoEditViewModel(AudioCdInfo cd, PlaylistViewModel playlist)
    {
        this.cd = cd;
        this.playlist = playlist;
        ContactEmail = playlist.CdInfo.GnuDb.ContactEmail ?? string.Empty;
        LengthText = playlist.CassetteLengthText;

        // Eine Zeile je Titel der CD (aus dem Inhaltsverzeichnis)
        int first = cd.Toc?.FirstTrack ?? 1;
        int count = cd.Toc?.Offsets.Count ?? cd.TrackPaths.Count;
        for (int number = first; number < first + count; number++)
        {
            Tracks.Add(new CdTrackEditViewModel(number, string.Empty, null));
        }

        load(cd.Metadata);
    }

    /// <summary>Interpret des Albums.</summary>
    public string Artist
    {
        get;
        set
        {
            if (SetProperty(ref field, value ?? string.Empty))
            {
                raiseLabelChanged();
            }
        }
    } = string.Empty;

    /// <summary>Albumtitel.</summary>
    public string Album
    {
        get;
        set
        {
            if (SetProperty(ref field, value ?? string.Empty))
            {
                raiseLabelChanged();
            }
        }
    } = string.Empty;

    /// <summary>Erscheinungsjahr.</summary>
    public string Year { get; set => SetProperty(ref field, value ?? string.Empty); } = string.Empty;

    /// <summary>Titel der CD.</summary>
    public ObservableCollection<CdTrackEditViewModel> Tracks { get; } = [];

    /// <summary>Etikett der Kassette (live), z. B. "Interpret – Album".</summary>
    public string Label => string.IsNullOrWhiteSpace(Album) ? cd.Name : buildMetadata().DisplayName;

    /// <summary>Farbe der Kassette passend zum Etikett.</summary>
    public Color CassetteColor => CassetteColors.ForName(Label);

    /// <summary>Bandlängen-Aufdruck der Kassette.</summary>
    public string LengthText { get; }

    /// <summary>Herkunft der aktuellen Angaben bzw. Ergebnis der Suche.</summary>
    public string StatusText { get; private set => SetProperty(ref field, value); } = string.Empty;

    /// <summary>True, solange gesucht wird.</summary>
    public bool IsSearching
    {
        get;
        private set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(IsIdle));
            }
        }
    }

    /// <summary>True, wenn gerade nicht gesucht wird (Tasten freigeben).</summary>
    public bool IsIdle => !IsSearching;

    /// <summary>Kontakt-E-Mail für GnuDB (leer = GnuDB nicht verwenden).</summary>
    public string ContactEmail
    {
        get;
        set
        {
            if (SetProperty(ref field, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(HasInvalidEmail));
            }
        }
    } = string.Empty;

    /// <summary>True, wenn eine E-Mail eingegeben, aber ungültig ist.</summary>
    public bool HasInvalidEmail => ContactEmail.Trim().Length > 0 && !GnuDbProvider.IsValidEmail(ContactEmail.Trim());

    /// <summary>
    /// Sucht in allen Quellen erneut (ohne Zwischenspeicher) und zeigt das Ergebnis an.
    /// Ein Treffer gilt sofort für Regal, Deck und Titelliste.
    /// </summary>
    /// <returns>Task der Suche.</returns>
    public async Task SearchAgainAsync()
    {
        applyContactEmail();
        IsSearching = true;
        StatusText = "Searching CD-Text, MusicBrainz" + (playlist.CdInfo.GnuDb.IsAvailable ? " and GnuDB …" : " …");
        try
        {
            AudioCdMetadata? metadata = await playlist.LookUpAudioCdAgainAsync(cd);
            if (metadata is null)
            {
                StatusText = "Not found in any source. Enter the names by hand and press SAVE.";
            }
            else
            {
                load(metadata);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
        {
            StatusText = "No connection to the online sources. Please try again later.";
        }
        finally
        {
            IsSearching = false;
        }
    }

    /// <summary>
    /// Speichert die Kontakt-E-Mail und – falls geändert – die Namen.
    /// </summary>
    /// <returns>True, wenn gespeichert werden konnte (E-Mail gültig oder leer).</returns>
    public bool Save()
    {
        if (HasInvalidEmail)
        {
            StatusText = "Please enter a valid e-mail address or leave the field empty.";
            return false;
        }

        bool changed = currentState() != originalState;
        if (changed && string.IsNullOrWhiteSpace(Album))
        {
            StatusText = "Please enter the album title.";
            return false;
        }

        applyContactEmail();
        if (changed)
        {
            playlist.SaveManualCdInfo(cd, buildMetadata());
        }

        return true;
    }

    /// <summary>
    /// Übernimmt Angaben in die Eingabefelder; fehlende Titel heißen "Track NN".
    /// </summary>
    /// <param name="metadata">Angaben oder <c>null</c>.</param>
    private void load(AudioCdMetadata? metadata)
    {
        Artist = metadata?.Artist ?? string.Empty;
        Album = metadata?.Album ?? string.Empty;
        Year = metadata?.Year ?? string.Empty;
        foreach (CdTrackEditViewModel track in Tracks)
        {
            CdTrackMetadata? found = metadata?.FindTrack(track.Number);
            track.Load(found?.Title ?? $"Track {track.Number:00}", found?.Artist);
        }

        StatusText = metadata switch
        {
            null => "No names found yet. Enter them by hand or search again.",
            { IsManual: true } => "Names entered by hand.",
            _ => $"Names from {metadata.Source}."
        };

        originalState = currentState();
    }

    /// <summary>
    /// Baut die Angaben aus den Eingabefeldern.
    /// </summary>
    /// <returns>Die Angaben.</returns>
    private AudioCdMetadata buildMetadata()
    {
        var tracks = new List<CdTrackMetadata>(Tracks.Count);
        foreach (CdTrackEditViewModel track in Tracks)
        {
            string title = string.IsNullOrWhiteSpace(track.Title) ? $"Track {track.Number:00}" : track.Title.Trim();
            tracks.Add(new CdTrackMetadata(track.Number, title, track.Artist));
        }

        return new AudioCdMetadata(
            string.IsNullOrWhiteSpace(Artist) ? null : Artist.Trim(),
            Album.Trim(),
            string.IsNullOrWhiteSpace(Year) ? null : Year.Trim(),
            tracks);
    }

    /// <summary>
    /// Fasst alle Eingaben zu einem Vergleichswert zusammen.
    /// </summary>
    /// <returns>Zustand als Text.</returns>
    private string currentState() =>
        string.Join('\u001F', new[] { Artist, Album, Year }.Concat(Tracks.Select(static track => track.Title)));

    /// <summary>
    /// Übernimmt und speichert die Kontakt-E-Mail (nur gültige oder leere).
    /// </summary>
    private void applyContactEmail()
    {
        if (HasInvalidEmail)
        {
            return;
        }

        string? email = ContactEmail.Trim().Length == 0 ? null : ContactEmail.Trim();
        if (playlist.CdInfo.GnuDb.ContactEmail != email)
        {
            playlist.CdInfo.GnuDb.ContactEmail = email;
            DisplaySettingsStore.Update(settings => settings.CdLookupContactEmail = email);
        }
    }

    /// <summary>
    /// Meldet Etikett und Farbe neu (Interpret oder Album geändert).
    /// </summary>
    private void raiseLabelChanged()
    {
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(CassetteColor));
    }
}
