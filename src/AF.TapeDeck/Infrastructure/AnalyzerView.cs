namespace AF.TapeDeck.Infrastructure;

/// <summary>
/// Darstellung der Pegelanzeige.
/// </summary>
public enum AnalyzerViewMode
{
    /// <summary>Spektrum-Analyzer (20 Frequenzbänder).</summary>
    Spectrum,

    /// <summary>VU-Meter mit getrennten Kanälen links/rechts.</summary>
    VuMeter
}

/// <summary>
/// Verwaltet, ob die Pegelanzeigen das Spektrum oder das VU-Meter zeigen.
/// Die Wahl gilt für alle Anzeigen gleichzeitig, wird gespeichert und beim
/// Programmstart mit <see cref="Restore"/> wiederhergestellt.
/// </summary>
public static class AnalyzerView
{
    /// <summary>Aktuelle Darstellung.</summary>
    public static AnalyzerViewMode Current { get; private set; } = AnalyzerViewMode.Spectrum;

    /// <summary>Die Darstellung hat sich geändert.</summary>
    public static event EventHandler? CurrentChanged;

    /// <summary>
    /// Stellt die zuletzt gewählte Darstellung wieder her (beim Programmstart).
    /// </summary>
    public static void Restore() => apply(DisplaySettingsStore.Load().AnalyzerView);

    /// <summary>
    /// Schaltet die Darstellung um und speichert die Wahl.
    /// </summary>
    /// <param name="mode">Neue Darstellung.</param>
    public static void Select(AnalyzerViewMode mode)
    {
        if (mode == Current)
        {
            return;
        }

        apply(mode);
        DisplaySettingsStore.Update(settings => settings.AnalyzerView = mode);
    }

    /// <summary>
    /// Übernimmt die Darstellung und benachrichtigt die Anzeigen.
    /// </summary>
    /// <param name="mode">Darstellung.</param>
    private static void apply(AnalyzerViewMode mode)
    {
        Current = mode;
        CurrentChanged?.Invoke(null, EventArgs.Empty);
    }
}
