using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AF.TapeDeck.Infrastructure;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck.Controls;

/// <summary>
/// Mixtape-Regal als wiederverwendbares Steuerelement (DataContext:
/// PlaylistViewModel). Laden, Löschen, Aufnehmen und Entfernen übernimmt das
/// ViewModel; das Steuerelement kümmert sich um Darstellung, Mausrad-Scrollen
/// und Drag-and-drop:
/// <list type="bullet">
/// <item>*.tape/*.mixtape/*.m3u(8)-Dateien auf das Regal ziehen: ins Regal aufnehmen und die erste sofort abspielen.</item>
/// <item>Kassette aus dem Regal auf den Papierkorb ziehen: nur den Regaleintrag entfernen.
/// Während des Ziehens folgt ein Abbild des Kassettenrückens der Maus.</item>
/// </list>
/// Die Tooltips der Kassettenrücken steuert das Regal selbst (ein gemeinsamer
/// <see cref="SuperToolTip"/> mittig über dem Rücken): Der WPF-ToolTipService
/// hält einen offenen Tooltip offen, solange sich die Maus in der konvexen
/// Hülle aus Element und Tooltip bewegt ("Safe Area", WCAG 1.4.13). Da diese
/// Fläche die Nachbarkassetten überdeckt, würde der Tooltip beim Wechsel zur
/// Nachbarkassette nicht aktualisiert.
/// </summary>
public partial class MixtapeShelfView : UserControl
{
    /// <summary>Datenformat für Kassetten, die innerhalb des Regals gezogen werden.</summary>
    private const string ShelfItemFormat = "AF.TapeDeck.ShelfItem";

    /// <summary>Ursprüngliche Rahmenfarbe des Regals (zum Zurücksetzen der Hervorhebung).</summary>
    private readonly Brush shelfFrameBrush;

    /// <summary>Mausposition beim Drücken (Startpunkt eines möglichen Ziehvorgangs).</summary>
    private Point dragStartPoint;

    /// <summary>Kassette unter der Maus beim Drücken; wird zum Ziehvorgang, sobald die Maus weit genug bewegt wird.</summary>
    private MixtapeShelfItemViewModel? dragCandidate;

    /// <summary>Container (Darstellung) der Kassette unter der Maus – Vorlage für das Abbild beim Ziehen.</summary>
    private FrameworkElement? dragCandidateContainer;

    /// <summary>Greifpunkt innerhalb der Kassette beim Drücken.</summary>
    private Point dragHotspot;

    /// <summary>Abbild der Kassette, das während des Ziehens der Maus folgt (oder <c>null</c>).</summary>
    private DragGhostAdorner? dragGhost;

    /// <summary>Fensterinhalt, über dem das Abbild gezeichnet wird (während des Ziehens).</summary>
    private UIElement? dragGhostHost;

    /// <summary>Abstand zwischen Tooltip und Oberkante des Kassettenrückens.</summary>
    private const double SpineToolTipGap = 4.0;

    /// <summary>Verzögerung beim Verlassen eines Rückens (Millisekunden); erlaubt den nahtlosen Wechsel zur Nachbarkassette.</summary>
    private const int SpineToolTipCloseDelay = 120;

    /// <summary>Tipp im Tooltip eines Mixtapes bzw. Tapes.</summary>
    private const string MixtapeHint = "Click to insert and play. Drag onto REMOVE to take it off the shelf.";

    /// <summary>Tipp im Tooltip einer Audio-CD.</summary>
    private const string AudioCdHint = "Click to play. Names can be corrected with CD info … in the cassette window.";

    /// <summary>Gemeinsamer Tooltip aller Kassettenrücken.</summary>
    private readonly SuperToolTip spineToolTip;

    /// <summary>Verzögerung bis zum ersten Anzeigen (System-Hover-Zeit).</summary>
    private readonly DispatcherTimer spineOpenTimer;

    /// <summary>Verzögertes Schließen nach dem Verlassen eines Rückens.</summary>
    private readonly DispatcherTimer spineCloseTimer;

    /// <summary>Kassettenrücken, zu dem der Tooltip gehört bzw. gleich angezeigt wird.</summary>
    private FrameworkElement? spineToolTipTarget;

    /// <summary>
    /// Erstellt das Regal.
    /// </summary>
    public MixtapeShelfView()
    {
        InitializeComponent();
        shelfFrameBrush = shelfFrame.BorderBrush;

        // Ein Tooltip für alle Rücken; Titel und Pfad kommen per Bindung vom jeweiligen Mixtape
        spineToolTip = new SuperToolTip
        {
            Placement = PlacementMode.Custom,
            CustomPopupPlacementCallback = placeAboveSpine,
            Hint = MixtapeHint
        };
        spineToolTip.SetBinding(SuperToolTip.TitleProperty, new Binding(nameof(MixtapeShelfItemViewModel.Name)));
        spineToolTip.SetBinding(SuperToolTip.TextProperty, new Binding(nameof(MixtapeShelfItemViewModel.Details)));

        spineOpenTimer = new DispatcherTimer { Interval = SystemParameters.MouseHoverTime };
        spineOpenTimer.Tick += (_, _) =>
        {
            spineOpenTimer.Stop();
            showSpineToolTip();
        };

        spineCloseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(SpineToolTipCloseDelay) };
        spineCloseTimer.Tick += (_, _) => hideSpineToolTip();

        // Regal ausgeblendet: Tooltip darf nicht stehen bleiben
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible)
            {
                hideSpineToolTip();
            }
        };
    }

    /// <summary>
    /// Maus betritt einen Kassettenrücken: Ist bereits ein Tooltip offen,
    /// wechselt er sofort zu dieser Kassette, sonst erscheint er nach der
    /// System-Hover-Zeit. Bei gedrückter Maustaste (Ziehen) erscheint keiner.
    /// </summary>
    private void onSpineMouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is not FrameworkElement spine || e.LeftButton == MouseButtonState.Pressed)
        {
            return;
        }

        spineCloseTimer.Stop();
        spineToolTipTarget = spine;

        if (spineToolTip.IsOpen)
        {
            showSpineToolTip();
        }
        else
        {
            // Neustart: Hover-Zeit beginnt bei jeder Kassette von vorn
            spineOpenTimer.Stop();
            spineOpenTimer.Start();
        }
    }

    /// <summary>
    /// Maus verlässt einen Kassettenrücken: Anzeigen abbrechen bzw. den
    /// offenen Tooltip kurz verzögert schließen (betritt die Maus in dieser
    /// Zeit die Nachbarkassette, wechselt er stattdessen).
    /// </summary>
    private void onSpineMouseLeave(object sender, MouseEventArgs e)
    {
        spineOpenTimer.Stop();

        if (spineToolTip.IsOpen)
        {
            spineCloseTimer.Stop();
            spineCloseTimer.Start();
        }
        else if (ReferenceEquals(sender, spineToolTipTarget))
        {
            spineToolTipTarget = null;
        }
    }

    /// <summary>
    /// Zeigt den Tooltip für <see cref="spineToolTipTarget"/> an. Ein bereits
    /// offener Tooltip wird geschlossen und neu geöffnet, damit er sich an der
    /// neuen Kassette ausrichtet.
    /// </summary>
    private void showSpineToolTip()
    {
        if (spineToolTipTarget is null)
        {
            return;
        }

        spineToolTip.IsOpen = false;
        spineToolTip.DataContext = spineToolTipTarget.DataContext;
        spineToolTip.Hint = spineToolTipTarget.DataContext is MixtapeShelfItemViewModel { IsAudioCd: true }
            ? AudioCdHint
            : MixtapeHint;
        spineToolTip.PlacementTarget = spineToolTipTarget;
        spineToolTip.IsOpen = true;
    }

    /// <summary>
    /// Schließt den Tooltip und bricht ausstehende Anzeigen ab.
    /// </summary>
    private void hideSpineToolTip()
    {
        spineOpenTimer.Stop();
        spineCloseTimer.Stop();
        spineToolTip.IsOpen = false;
        spineToolTipTarget = null;
    }

    /// <summary>
    /// Platziert den Tooltip mittig über dem Kassettenrücken, ersatzweise
    /// (am oberen Bildschirmrand) mittig darunter. So überdeckt er keine
    /// Nachbarkassetten.
    /// </summary>
    /// <param name="popupSize">Größe des Tooltips.</param>
    /// <param name="targetSize">Größe des Kassettenrückens.</param>
    /// <param name="offset">Versatz (nicht verwendet).</param>
    /// <returns>Bevorzugte Positionen in absteigender Priorität.</returns>
    private static CustomPopupPlacement[] placeAboveSpine(Size popupSize, Size targetSize, Point offset)
    {
        double x = (targetSize.Width - popupSize.Width) / 2.0;
        return
        [
            new CustomPopupPlacement(new Point(x, -popupSize.Height - SpineToolTipGap), PopupPrimaryAxis.Horizontal),
            new CustomPopupPlacement(new Point(x, targetSize.Height + SpineToolTipGap), PopupPrimaryAxis.Horizontal)
        ];
    }

    /// <summary>Gebundenes ViewModel (oder <c>null</c>).</summary>
    private PlaylistViewModel? viewModel => DataContext as PlaylistViewModel;

    /// <summary>
    /// Mausrad im Regal scrollt horizontal (das Regal hat keine vertikale
    /// Scrollrichtung) und wird nicht an das Fenster weitergereicht.
    /// </summary>
    private void onShelfPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer shelf)
        {
            shelf.ScrollToHorizontalOffset(shelf.HorizontalOffset - e.Delta / 2.0);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Merkt sich die Kassette unter der Maus als möglichen Ziehkandidaten.
    /// Das Ereignis wird nicht behandelt – ein normaler Klick lädt weiterhin.
    /// </summary>
    private void onItemsPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // Klick oder beginnendes Ziehen: Tooltip ausblenden
        hideSpineToolTip();

        dragStartPoint = e.GetPosition(this);
        dragCandidate = (e.OriginalSource as FrameworkElement)?.DataContext as MixtapeShelfItemViewModel;

        // Darstellung der Kassette und Greifpunkt für das Abbild beim Ziehen merken
        dragCandidateContainer = dragCandidate is not null && sender is ItemsControl items && e.OriginalSource is DependencyObject source
            ? ItemsControl.ContainerFromElement(items, source) as FrameworkElement
            : null;
        dragHotspot = dragCandidateContainer is not null ? e.GetPosition(dragCandidateContainer) : default;
    }

    /// <summary>
    /// Startet das Ziehen einer Kassette, sobald die Maus über die
    /// System-Schwelle hinaus bewegt wurde.
    /// </summary>
    private void onItemsPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (dragCandidate is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        Vector delta = e.GetPosition(this) - dragStartPoint;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        MixtapeShelfItemViewModel item = dragCandidate;
        FrameworkElement? container = dragCandidateContainer;
        dragCandidate = null;
        dragCandidateContainer = null;

        // Mausfang des Kassetten-Knopfs lösen: so löst das Loslassen keinen Klick (Laden) aus
        Mouse.Capture(null);

        showDragGhost(container, e);
        try
        {
            DragDrop.DoDragDrop(this, new DataObject(ShelfItemFormat, item), DragDropEffects.Move);
        }
        finally
        {
            hideDragGhost(container);
            setTrashHot(false);
        }
    }

    /// <summary>
    /// Zeigt das Abbild der gezogenen Kassette unter dem Mauszeiger und blendet
    /// das Original im Regal ab. Das Abbild liegt über dem gesamten
    /// Fensterinhalt, damit es auch außerhalb des Regals (z. B. über dem
    /// Papierkorb) sichtbar bleibt.
    /// </summary>
    /// <param name="container">Darstellung der gezogenen Kassette.</param>
    /// <param name="e">Mausereignis beim Start des Ziehens.</param>
    private void showDragGhost(FrameworkElement? container, MouseEventArgs e)
    {
        if (container is null || Window.GetWindow(this)?.Content is not UIElement host
            || AdornerLayer.GetAdornerLayer(host) is not { } layer)
        {
            return;
        }

        dragGhostHost = host;
        dragGhost = new DragGhostAdorner(host, container, dragHotspot);
        dragGhost.MoveTo(e.GetPosition(host));
        layer.Add(dragGhost);
        container.Opacity = 0.35;

        // Während des Ziehens liefern nur die Drag-Ereignisse die Mausposition;
        // auch bereits behandelte Ereignisse auswerten (handledEventsToo)
        host.AddHandler(PreviewDragOverEvent, new DragEventHandler(onHostPreviewDragOver), handledEventsToo: true);
        host.AddHandler(PreviewDragLeaveEvent, new DragEventHandler(onHostPreviewDragLeave), handledEventsToo: true);
    }

    /// <summary>
    /// Entfernt das Abbild und stellt das Original im Regal wieder her.
    /// </summary>
    /// <param name="container">Darstellung der gezogenen Kassette.</param>
    private void hideDragGhost(FrameworkElement? container)
    {
        if (dragGhostHost is { } host)
        {
            host.RemoveHandler(PreviewDragOverEvent, new DragEventHandler(onHostPreviewDragOver));
            host.RemoveHandler(PreviewDragLeaveEvent, new DragEventHandler(onHostPreviewDragLeave));

            if (dragGhost is not null)
            {
                AdornerLayer.GetAdornerLayer(host)?.Remove(dragGhost);
            }
        }

        dragGhost = null;
        dragGhostHost = null;

        if (container is not null)
        {
            container.Opacity = 1.0;
        }
    }

    /// <summary>
    /// Das Abbild folgt der Maus, solange sie über dem Fenster ist.
    /// </summary>
    private void onHostPreviewDragOver(object sender, DragEventArgs e)
    {
        if (dragGhost is not null && dragGhostHost is not null)
        {
            dragGhost.Visibility = Visibility.Visible;
            dragGhost.MoveTo(e.GetPosition(dragGhostHost));
        }
    }

    /// <summary>
    /// Verlässt die Maus das Fenster, wird das Abbild ausgeblendet (Wechsel
    /// zwischen Elementen innerhalb des Fensters werden ignoriert).
    /// </summary>
    private void onHostPreviewDragLeave(object sender, DragEventArgs e)
    {
        if (dragGhost is not null && dragGhostHost is not null
            && !new Rect(dragGhostHost.RenderSize).Contains(e.GetPosition(dragGhostHost)))
        {
            dragGhost.Visibility = Visibility.Hidden;
        }
    }

    /// <summary>
    /// Über dem Regal: Mixtape-Dateien werden angenommen (Regal leuchtet);
    /// Kassetten aus dem Regal lassen sich nur auf dem Papierkorb ablegen.
    /// Musikdateien werden nicht behandelt und erreichen so das Fenster
    /// (Hinzufügen zur Kassette wie bisher).
    /// </summary>
    private void onShelfDragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(ShelfItemFormat))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        if (DropHelper.ContainsMixtapes(e.Data))
        {
            e.Effects = DragDropEffects.Copy;
            setShelfHighlight(true);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Hebt die Hervorhebung auf, wenn die Maus das Regal verlässt (Wechsel
    /// zwischen Kassetten innerhalb des Regals werden ignoriert).
    /// </summary>
    private void onShelfDragLeave(object sender, DragEventArgs e)
    {
        if (!new Rect(shelfFrame.RenderSize).Contains(e.GetPosition(shelfFrame)))
        {
            setShelfHighlight(false);
        }
    }

    /// <summary>
    /// Klick auf die leere Hülle am Regalende: Tapes bzw. Mixtapes auswählen
    /// und ins Regal stellen (wie beim Hineinziehen wird das erste sofort
    /// eingelegt). Der Dialog startet im Standardordner der Tapes.
    /// </summary>
    private async void onEmptyCaseClicked(object sender, RoutedEventArgs e)
    {
        if (viewModel is not { } playlist)
        {
            return;
        }

        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Add tapes, mixtapes or playlists to the shelf",
            Filter = playlist.MixtapeOpenFilter,
            Multiselect = true,
            InitialDirectory = Directory.Exists(TapeNameViewModel.DefaultFolderPath) ? TapeNameViewModel.DefaultFolderPath : string.Empty
        };

        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            await playlist.AddToShelfAsync(dialog.FileNames);
        }
    }

    /// <summary>
    /// Nimmt fallengelassene Mixtape-Dateien ins Regal auf und startet die
    /// erste sofort.
    /// </summary>
    private async void onShelfDrop(object sender, DragEventArgs e)
    {
        setShelfHighlight(false);

        if (e.Data.GetDataPresent(ShelfItemFormat))
        {
            e.Handled = true;
            return;
        }

        if (viewModel is { } playlist
            && DropHelper.ContainsMixtapes(e.Data) && DropHelper.TryGetPaths(e.Data, out string[]? paths))
        {
            // Vor dem ersten await als behandelt markieren, sonst lädt das Fenster die Dateien zusätzlich
            e.Handled = true;
            await playlist.AddToShelfAsync(paths);
        }
    }

    /// <summary>
    /// Über dem Papierkorb: nur Kassetten aus dem Regal werden angenommen; der
    /// Deckel öffnet sich.
    /// </summary>
    private void onTrashDragOver(object sender, DragEventArgs e)
    {
        bool isShelfItem = e.Data.GetDataPresent(ShelfItemFormat);
        e.Effects = isShelfItem ? DragDropEffects.Move : DragDropEffects.None;
        setTrashHot(isShelfItem);
        e.Handled = true;
    }

    private void onTrashDragLeave(object sender, DragEventArgs e) => setTrashHot(false);

    /// <summary>
    /// Kassette auf den Papierkorb gelegt: nur den Regaleintrag entfernen –
    /// die Mixtape- bzw. Tape-Datei bleibt erhalten.
    /// </summary>
    private void onTrashDrop(object sender, DragEventArgs e)
    {
        setTrashHot(false);
        if (e.Data.GetData(ShelfItemFormat) is MixtapeShelfItemViewModel item)
        {
            viewModel?.RemoveFromShelf(item);
        }

        e.Handled = true;
    }

    /// <summary>
    /// Öffnet bzw. schließt den Deckel des Papierkorbs (Hervorhebung).
    /// </summary>
    /// <param name="isHot">True, solange eine Kassette darüber schwebt.</param>
    private void setTrashHot(bool isHot) => trashBin.Tag = isHot ? "Hot" : null;

    /// <summary>
    /// Hebt das Regal als Ablageziel hervor (Rahmen in der LED-Farbe).
    /// </summary>
    /// <param name="isActive">True, solange Mixtape-Dateien darüber schweben.</param>
    private void setShelfHighlight(bool isActive)
    {
        if (isActive)
        {
            shelfFrame.SetResourceReference(Border.BorderBrushProperty, "LedOnBrush");
        }
        else
        {
            shelfFrame.BorderBrush = shelfFrameBrush;
        }
    }
}
