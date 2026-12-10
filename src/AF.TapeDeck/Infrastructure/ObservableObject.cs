using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AF.TapeDeck.Infrastructure;

/// <summary>
/// Basisklasse für ViewModels mit Änderungsbenachrichtigung. Zusammen mit dem
/// C#-14-Schlüsselwort 'field' entfallen Backing-Variablen vollständig:
/// <c>set => SetProperty(ref field, value);</c>
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Setzt den Wert und meldet die Änderung, sofern er sich tatsächlich ändert.
    /// </summary>
    /// <typeparam name="T">Typ der Eigenschaft.</typeparam>
    /// <param name="storage">Speicherort (typisch: <c>field</c>).</param>
    /// <param name="value">Neuer Wert.</param>
    /// <param name="propertyName">Name der Eigenschaft (automatisch ermittelt).</param>
    /// <returns>True, wenn sich der Wert geändert hat.</returns>
    protected bool SetProperty<T>(ref T storage, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(storage, value))
        {
            return false;
        }

        storage = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    /// <summary>
    /// Meldet die Änderung einer Eigenschaft.
    /// </summary>
    /// <param name="propertyName">Name der Eigenschaft.</param>
    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
