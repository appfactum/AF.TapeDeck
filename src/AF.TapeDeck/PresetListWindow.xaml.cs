using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using AF.TapeDeck.Controls;
using AF.TapeDeck.ViewModels;

namespace AF.TapeDeck;

/// <summary>
/// Preset-Liste des Tuners: zeigt die 16 Senderspeicher untereinander und
/// ändert ihre Reihenfolge per Drag-and-drop (Einfügelinie wie im
/// Kassettenfenster). Doppelklick, Enter oder TUNE IN schalten den Sender ein.
/// Nicht modal, je Tuner höchstens einmal geöffnet.
/// </summary>
/// <example>
/// <code>
/// PresetListWindow.ShowFor(mainWindow, tunerViewModel);
/// </code>
/// </example>
public partial class PresetListWindow : Window
{
    /// <summary>Datenformat eines gezogenen Speicherplatzes.</summary>
    private const string PresetDragFormat = "AF.TapeDeck.TunerPresetViewModel";

    /// <summary>Randbereich, in dem die Liste beim Ziehen automatisch scrollt.</summary>
    private const double AutoScrollEdge = 24.0;

    /// <summary>Offene Preset-Liste je Tuner.</summary>
    private static readonly Dictionary<TunerViewModel, PresetListWindow> OpenWindows = [];

    /// <summary>Tuner, dessen Speicher angezeigt werden.</summary>
    private readonly TunerViewModel tuner;

    /// <summary>Mausposition beim Drücken (Beginn eines möglichen Ziehens).</summary>
    private Point dragStartPoint;

    /// <summary>Speicherplatz unter der Maus beim Drücken (Ziehkandidat) oder <c>null</c>.</summary>
    private TunerPresetViewModel? dragCandidate;

    /// <summary>Einfügelinie während des Ziehens oder <c>null</c>.</summary>
    private DropInsertionAdorner? insertionAdorner;

    /// <summary>ScrollViewer der Liste (für das automatische Scrollen; beim ersten Bedarf gesucht).</summary>
    private ScrollViewer? listScrollViewer;

    /// <summary>
    /// Erstellt das Fenster.
    /// </summary>
    /// <param name="tuner">Tuner.</param>
    private PresetListWindow(TunerViewModel tuner)
    {
        this.tuner = tuner;
        InitializeComponent();
        DataContext = tuner;
    }

    /// <summary>
    /// Öffnet die Preset-Liste eines Tuners (oder holt die offene nach vorn).
    /// </summary>
    /// <param name="owner">Besitzerfenster (der Player).</param>
    /// <param name="tuner">Tuner.</param>
    public static void ShowFor(Window owner, TunerViewModel tuner)
    {
        if (OpenWindows.TryGetValue(tuner, out PresetListWindow? existing))
        {
            existing.Activate();
            return;
        }

        var window = new PresetListWindow(tuner) { Owner = owner };
        OpenWindows[tuner] = window;
        window.Closed += (_, _) => OpenWindows.Remove(tuner);
        window.Show();
    }

    /// <summary>
    /// Schließt die Preset-Liste eines Tuners (z. B. beim Ausschalten).
    /// </summary>
    /// <param name="tuner">Tuner.</param>
    public static void CloseFor(TunerViewModel tuner)
    {
        if (OpenWindows.TryGetValue(tuner, out PresetListWindow? window))
        {
            window.Close();
        }
    }

    /// <summary>
    /// Merkt sich den belegten Speicherplatz unter der Maus als möglichen
    /// Ziehkandidaten. Das Ereignis bleibt unbehandelt, damit Auswahl und
    /// Doppelklick unverändert funktionieren.
    /// </summary>
    private void onPresetListPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        dragStartPoint = e.GetPosition(presetList);
        dragCandidate = findContainer(e.OriginalSource as DependencyObject)?.DataContext is TunerPresetViewModel { Station: not null } preset
            ? preset
            : null;
    }

    /// <summary>
    /// Startet das Ziehen, sobald die Maus über die System-Schwelle hinaus bewegt
    /// wurde; der gezogene Eintrag wird währenddessen abgeblendet.
    /// </summary>
    private void onPresetListPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (dragCandidate is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        Vector delta = e.GetPosition(presetList) - dragStartPoint;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        TunerPresetViewModel preset = dragCandidate;
        dragCandidate = null;
        var container = presetList.ItemContainerGenerator.ContainerFromItem(preset) as ListBoxItem;
        if (container is not null)
        {
            container.Opacity = 0.45;
        }

        try
        {
            // Blockiert bis zum Loslassen; DragOver/Drop werden währenddessen ausgelöst
            DragDrop.DoDragDrop(presetList, new DataObject(PresetDragFormat, preset), DragDropEffects.Move);
        }
        finally
        {
            if (container is not null)
            {
                container.Opacity = 1.0;
            }

            removeInsertionLine();
        }
    }

    /// <summary>
    /// Während des Ziehens: Einfügelinie anzeigen und am Rand automatisch scrollen.
    /// </summary>
    private void onPresetListDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(PresetDragFormat))
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
            return;
        }

        e.Effects = DragDropEffects.Move;
        e.Handled = true;
        Point position = e.GetPosition(presetList);
        autoScroll(position);
        getInsertionIndex(position, out double lineY);
        showInsertionLine(lineY);
    }

    /// <summary>
    /// Entfernt die Einfügelinie, wenn die Maus die Liste verlässt (Wechsel
    /// zwischen Einträgen innerhalb der Liste werden ignoriert).
    /// </summary>
    private void onPresetListDragLeave(object sender, DragEventArgs e)
    {
        if (!new Rect(presetList.RenderSize).Contains(e.GetPosition(presetList)))
        {
            removeInsertionLine();
        }
    }

    /// <summary>
    /// Legt den gezogenen Sender an der angezeigten Einfügeposition ab.
    /// </summary>
    private void onPresetListDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(PresetDragFormat) is not TunerPresetViewModel preset)
        {
            return;
        }

        e.Handled = true;
        int insertionIndex = getInsertionIndex(e.GetPosition(presetList), out _);
        removeInsertionLine();
        tuner.MovePreset(preset.Index, insertionIndex);

        // Der verschobene Sender bleibt markiert (er steht jetzt auf einem anderen Platz)
        int newIndex = insertionIndex > preset.Index ? insertionIndex - 1 : insertionIndex;
        presetList.SelectedIndex = Math.Clamp(newIndex, 0, presetList.Items.Count - 1);
    }

    /// <summary>
    /// Doppelklick auf einen Speicher: Sender einschalten.
    /// </summary>
    private void onPresetDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (findContainer(e.OriginalSource as DependencyObject) is not null)
        {
            tuneInSelected();
        }
    }

    /// <summary>
    /// Enter auf einem Speicher: Sender einschalten.
    /// </summary>
    private void onPresetKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            tuneInSelected();
        }
    }

    private void onTuneInClicked(object sender, RoutedEventArgs e) => tuneInSelected();

    private void onCloseClicked(object sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// Schaltet den markierten Sender am Tuner ein (leere Plätze werden ignoriert).
    /// </summary>
    private void tuneInSelected()
    {
        if (presetList.SelectedItem is TunerPresetViewModel { Station: { } station } preset)
        {
            tuner.TuneTo(station, preset.Index);
        }
    }

    /// <summary>
    /// Ermittelt die Einfügeposition unter der Maus: obere Hälfte eines
    /// Eintrags = davor, untere Hälfte = dahinter, freie Fläche = ans Ende.
    /// </summary>
    /// <param name="position">Mausposition in Listenkoordinaten.</param>
    /// <param name="lineY">Senkrechte Position der Einfügelinie.</param>
    /// <returns>Einfügeposition (0 … Anzahl).</returns>
    private int getInsertionIndex(Point position, out double lineY)
    {
        if (findContainer(presetList.InputHitTest(position) as DependencyObject) is ListBoxItem item)
        {
            int index = presetList.ItemContainerGenerator.IndexFromContainer(item);
            double top = item.TranslatePoint(new Point(), presetList).Y;
            bool insertAfter = position.Y > top + item.ActualHeight / 2;
            lineY = insertAfter ? top + item.ActualHeight : top;
            return insertAfter ? index + 1 : index;
        }

        int count = presetList.Items.Count;
        lineY = count > 0 && presetList.ItemContainerGenerator.ContainerFromIndex(count - 1) is ListBoxItem last
            ? last.TranslatePoint(new Point(0, last.ActualHeight), presetList).Y
            : double.NaN;
        return count;
    }

    /// <summary>
    /// Zeigt die Einfügelinie an der angegebenen Position (legt den Adorner bei Bedarf an).
    /// </summary>
    /// <param name="lineY">Senkrechte Position in Listenkoordinaten.</param>
    private void showInsertionLine(double lineY)
    {
        if (insertionAdorner is null)
        {
            if (AdornerLayer.GetAdornerLayer(presetList) is not { } layer)
            {
                return;
            }

            insertionAdorner = new DropInsertionAdorner(presetList);
            layer.Add(insertionAdorner);
        }

        insertionAdorner.LineY = lineY;
    }

    /// <summary>
    /// Entfernt die Einfügelinie.
    /// </summary>
    private void removeInsertionLine()
    {
        if (insertionAdorner is null)
        {
            return;
        }

        AdornerLayer.GetAdornerLayer(presetList)?.Remove(insertionAdorner);
        insertionAdorner = null;
    }

    /// <summary>
    /// Scrollt die Liste, wenn beim Ziehen der obere oder untere Rand erreicht wird.
    /// </summary>
    /// <param name="position">Mausposition in Listenkoordinaten.</param>
    private void autoScroll(Point position)
    {
        listScrollViewer ??= findDescendant<ScrollViewer>(presetList);
        if (listScrollViewer is null)
        {
            return;
        }

        if (position.Y < AutoScrollEdge)
        {
            listScrollViewer.LineUp();
        }
        else if (position.Y > presetList.ActualHeight - AutoScrollEdge)
        {
            listScrollViewer.LineDown();
        }
    }

    /// <summary>
    /// Sucht vom angeklickten Element aufwärts den zugehörigen Listeneintrag.
    /// </summary>
    /// <param name="element">Ausgangselement.</param>
    /// <returns>Der Listeneintrag oder <c>null</c>.</returns>
    private static ListBoxItem? findContainer(DependencyObject? element)
    {
        while (element is not null and not ListBoxItem)
        {
            element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        }

        return element as ListBoxItem;
    }

    /// <summary>
    /// Sucht das erste Nachfahrenelement eines Typs im visuellen Baum.
    /// </summary>
    /// <typeparam name="T">Gesuchter Typ.</typeparam>
    /// <param name="root">Ausgangselement.</param>
    /// <returns>Das Element oder <c>null</c>.</returns>
    private static T? findDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (int childIndex = 0; childIndex < VisualTreeHelper.GetChildrenCount(root); childIndex++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, childIndex);
            if (child is T match)
            {
                return match;
            }

            if (findDescendant<T>(child) is T nested)
            {
                return nested;
            }
        }

        return null;
    }

    /// <summary>
    /// Rahmenloses Fenster: Ziehen an freien Flächen verschiebt es.
    /// </summary>
    private void onWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }
}
