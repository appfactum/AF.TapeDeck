using System.Windows;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck.Infrastructure;

/// <summary>
/// Aufnahme aus dem Kassettenfenster (Notiz „Save mixtape …“ bei einer Audio-CD
/// bzw. „■ Stop recording“): Läuft keine Aufnahme, fragt der Aufnahmedialog im Kassetten-Layout nach
/// Name und Ordner – bei Titeln einer Audio-CD auch nach Ziel (Tape oder
/// Dateien plus Mixtape-Liste) und Format – und startet die Aufnahme; läuft
/// eine, wird sie beendet (abgebrochen).
/// </summary>
public static class TapeRecordingDialog
{
    /// <summary>
    /// Startet bzw. beendet die Aufnahme.
    /// </summary>
    /// <param name="owner">Besitzerfenster des Dialogs.</param>
    /// <param name="playlist">Playlist-ViewModel mit dem Aufnahmezustand.</param>
    /// <returns>Task der Aufnahme (Aufnahmefehler meldet das ViewModel selbst).</returns>
    public static async Task ToggleAsync(Window owner, PlaylistViewModel playlist)
    {
        if (playlist.IsRecording)
        {
            playlist.CancelRecording();
            return;
        }

        // Eine laufende CD kann nicht gleichzeitig gelesen und abgespielt werden
        if (!CheckAudioCdStopped(owner, playlist))
        {
            return;
        }

        var dialogViewModel = new TapeNameViewModel(playlist.SuggestedFileName, playlist.CassetteLengthText,
            playlist.HasAudioCdTracks, PlaylistViewModel.DefaultCdExportFormat);
        var dialog = new TapeNameWindow(dialogViewModel) { Owner = owner };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        // Zielordner bei Bedarf anlegen (z. B. %AppData%\Music bei der ersten Aufnahme)
        try
        {
            Directory.CreateDirectory(dialogViewModel.FolderPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DeckMessage.Show(owner, "Folder not available", $"The folder could not be created:\n{ex.Message}", DeckMessageKind.Error);
            return;
        }

        if (dialogViewModel.SaveAsFiles)
        {
            await playlist.ExportCassetteAsync(dialogViewModel.ExportFolder, dialogViewModel.TapeName.Trim(), dialogViewModel.Format);
        }
        else
        {
            await playlist.RecordTapeAsync(dialogViewModel.FilePath, dialogViewModel.Format);
        }
    }

    /// <summary>
    /// Prüft vor einer Aufnahme, ob gerade ein Titel der aufzunehmenden CD
    /// läuft, und bittet dann darum, die Wiedergabe zuerst zu stoppen.
    /// </summary>
    /// <param name="owner">Besitzerfenster der Meldung.</param>
    /// <param name="playlist">Playlist-ViewModel.</param>
    /// <returns>True, wenn aufgenommen werden darf.</returns>
    public static bool CheckAudioCdStopped(Window owner, PlaylistViewModel playlist)
    {
        if (!playlist.HasAudioCdTracks || !playlist.IsAudioCdPlaying)
        {
            return true;
        }

        DeckMessage.Show(owner, "Stop the CD first", Core.AudioPlayer.StopAudioCdFirstMessage, DeckMessageKind.Warning);
        return false;
    }
}
