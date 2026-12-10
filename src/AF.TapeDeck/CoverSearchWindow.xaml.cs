using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using AF.TapeDeck.Core.Tagging;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck;

/// <summary>
/// Dialog "Find covers": sucht für alle echten Musikdateien der Kassette das
/// Cover neu (MusicBrainz und Cover Art Archive) und schreibt es in die
/// Dateien. Zeigt den Fortschritt im LED-Display; CANCEL bricht nach dem
/// laufenden Titel ab. Am Ende fasst eine Meldung das Ergebnis zusammen.
/// </summary>
/// <example>
/// <code>
/// CoverSearchWindow.ShowFor(this, viewModel.Playlist);
/// </code>
/// </example>
public partial class CoverSearchWindow : Window
{
    /// <summary>Zu bearbeitende Dateien.</summary>
    private readonly IReadOnlyList<string> files;

    /// <summary>Playlist (für die gerade abgespielte Datei).</summary>
    private readonly PlaylistViewModel playlist;

    /// <summary>Abbruch der laufenden Suche.</summary>
    private CancellationTokenSource? cancellation;

    /// <summary>True, solange gesucht wird.</summary>
    private bool isRunning;

    /// <summary>
    /// Erstellt den Dialog.
    /// </summary>
    /// <param name="files">Musikdateien der Kassette.</param>
    /// <param name="playlist">Playlist.</param>
    private CoverSearchWindow(IReadOnlyList<string> files, PlaylistViewModel playlist)
    {
        this.files = files;
        this.playlist = playlist;
        InitializeComponent();
        introText.Text = string.Create(CultureInfo.CurrentCulture,
            $"Looks up the cover of all {files.Count} music files on this cassette again (MusicBrainz and Cover Art Archive) and writes it into the files. Artist, title and album are taken from the tags – the album has priority.");
        countText.Text = string.Create(CultureInfo.InvariantCulture, $"0 / {files.Count}");
    }

    /// <summary>
    /// Öffnet den Dialog für die Kassette (oder meldet, dass es keine passenden Dateien gibt).
    /// </summary>
    /// <param name="owner">Besitzerfenster.</param>
    /// <param name="playlist">Playlist.</param>
    public static void ShowFor(Window owner, PlaylistViewModel playlist)
    {
        IReadOnlyList<string> files = playlist.GetTaggableFiles();
        if (files.Count == 0)
        {
            DeckMessage.Show(owner, "No music files",
                "The cassette contains no music files whose tags can be changed (tracks from a tape or an audio CD are left out).");
            return;
        }

        new CoverSearchWindow(files, playlist) { Owner = owner }.ShowDialog();
    }

    /// <summary>
    /// Während der Suche: Schließen bricht zuerst ab.
    /// </summary>
    /// <param name="e">Ereignisdaten.</param>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (isRunning)
        {
            e.Cancel = true;
            cancellation?.Cancel();
            stateText.Text = "CANCELLING …";
            return;
        }

        base.OnClosing(e);
    }

    /// <summary>
    /// START: Suche beginnen.
    /// </summary>
    private async void onStartClicked(object sender, RoutedEventArgs e)
    {
        isRunning = true;
        startKey.IsEnabled = false;
        onlyMissingKey.IsEnabled = false;
        stateText.Text = "SEARCHING …";
        using var source = new CancellationTokenSource();
        cancellation = source;

        var progress = new Progress<CoverUpdateProgress>(showProgress);
        CoverUpdateResult result;
        try
        {
            result = await CoverArtUpdater.UpdateAsync(files, onlyMissingKey.IsChecked == true, playlist.PlayingFilePath, progress, source.Token);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or InvalidOperationException or IOException)
        {
            isRunning = false;
            DeckMessage.Show(this, "Cover search stopped", ex.Message, DeckMessageKind.Error);
            Close();
            return;
        }
        finally
        {
            isRunning = false;
            cancellation = null;
        }

        stateText.Text = result.WasCancelled ? "CANCELLED" : "DONE";
        currentText.Text = " ";
        DeckMessage.Show(this, result.WasCancelled ? "Cover search cancelled" : "Cover search finished", describe(result),
            result.Failed > 0 ? DeckMessageKind.Warning : DeckMessageKind.Info);
        Close();
    }

    /// <summary>
    /// CANCEL: vor dem Start schließen, während der Suche abbrechen.
    /// </summary>
    private void onCancelClicked(object sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// Zeigt den Fortschritt im LED-Display.
    /// </summary>
    /// <param name="state">Fortschritt.</param>
    private void showProgress(CoverUpdateProgress state)
    {
        countText.Text = string.Create(CultureInfo.InvariantCulture, $"{state.Done} / {state.Total}");
        currentText.Text = state.CurrentName.Length > 0 ? state.CurrentName : " ";
        double fraction = state.Total > 0 ? (double)state.Done / state.Total : 0;
        progressFill.Width = Math.Max(0, (progressTrack.ActualWidth - 2) * fraction);
    }

    /// <summary>
    /// Fasst das Ergebnis für die Meldung zusammen.
    /// </summary>
    /// <param name="result">Ergebnis.</param>
    /// <returns>Text der Meldung.</returns>
    private static string describe(CoverUpdateResult result)
    {
        var lines = new List<string> { $"New cover written: {result.Updated}" };
        if (result.NotFound > 0)
        {
            lines.Add($"No cover found: {result.NotFound}");
        }

        if (result.Skipped > 0)
        {
            lines.Add($"Skipped: {result.Skipped} (already had a cover, no tag format or currently playing)");
        }

        if (result.Failed > 0)
        {
            lines.Add($"Could not be written: {result.Failed} (read-only or in use by another program)");
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Rahmenloses Fenster: Ziehen an freien Flächen verschiebt den Dialog.
    /// </summary>
    private void onWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }
}
