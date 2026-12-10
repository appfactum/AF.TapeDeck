using AF.TapeDeck.Core.Effects;
using AF.TapeDeck.Infrastructure;

namespace AF.TapeDeck.ViewModels;

/// <summary>
/// ViewModel des Equalizer-Wahlschalters im Hauptfenster. Der Drehknopf hat
/// die Positionen 0 = AUS (Equalizer ausgeschaltet) und 1 … n = die
/// vordefinierten Profile in der Reihenfolge der Core-API. Der Zustand wird
/// ausschließlich aus dem <see cref="EqualizerEffect"/> abgeleitet; dadurch
/// bleibt die Anzeige auch bei Änderungen von anderer Stelle stimmig.
/// </summary>
public sealed class EqualizerSelectorViewModel : ObservableObject
{
    /// <summary>LED-Text der Position "aus".</summary>
    private const string OffText = "OFF";

    private readonly EqualizerEffect equalizer;

    /// <summary>
    /// Erstellt das ViewModel und abonniert die Änderungen des Equalizers.
    /// </summary>
    /// <param name="equalizer">Equalizer aus der Core-API.</param>
    public EqualizerSelectorViewModel(EqualizerEffect equalizer)
    {
        this.equalizer = equalizer;
        equalizer.PresetChanged += (_, _) => raiseChanged();
        equalizer.EnabledChanged += (_, _) => raiseChanged();
    }

    /// <summary>Kleinste Schalterposition (AUS).</summary>
    public double Minimum => 0;

    /// <summary>Größte Schalterposition (letztes Profil).</summary>
    public double Maximum => EqualizerEffect.PresetNames.Count;

    /// <summary>Rasterabstand: eine Stufe je Profil.</summary>
    public double Step => 1;

    /// <summary>
    /// Schalterposition (TwoWay an den Drehknopf gebunden). Lesen: 0 bei
    /// ausgeschaltetem Equalizer, sonst Profilindex + 1. Schreiben: schaltet
    /// den Equalizer aus bzw. wendet das Profil an und schaltet ihn ein.
    /// </summary>
    public double Position
    {
        get
        {
            if (!equalizer.Enabled)
            {
                return 0;
            }

            // Manuelle Einstellung (nur über andere Oberflächen möglich) → auf "Neutral" zeigen
            int index = indexOf(equalizer.PresetName);
            return (index < 0 ? indexOf(EqualizerEffect.NeutralPresetName) : index) + 1;
        }
        set
        {
            int position = Math.Clamp((int)Math.Round(value), 0, EqualizerEffect.PresetNames.Count);
            if (position == 0)
            {
                equalizer.Enabled = false;
                return;
            }

            equalizer.ApplyPreset(EqualizerEffect.PresetNames[position - 1]);
            equalizer.Enabled = true;
        }
    }

    /// <summary>LED-Anzeige unter dem Knopf: "AUS" oder der Profilname.</summary>
    public string DisplayText
    {
        get
        {
            if (!equalizer.Enabled)
            {
                return OffText;
            }

            return equalizer.PresetName == EqualizerEffect.CustomPresetName
                ? "USER"
                : equalizer.PresetName.ToUpperInvariant();
        }
    }

    /// <summary>
    /// Meldet Position und Anzeige als geändert.
    /// </summary>
    private void raiseChanged()
    {
        OnPropertyChanged(nameof(Position));
        OnPropertyChanged(nameof(DisplayText));
    }

    /// <summary>
    /// Liefert den Index eines Profils in der Profil-Liste.
    /// </summary>
    /// <param name="presetName">Profilname.</param>
    /// <returns>Index oder -1.</returns>
    private static int indexOf(string presetName)
    {
        IReadOnlyList<string> names = EqualizerEffect.PresetNames;
        for (int i = 0; i < names.Count; i++)
        {
            if (names[i] == presetName)
            {
                return i;
            }
        }

        return -1;
    }
}
