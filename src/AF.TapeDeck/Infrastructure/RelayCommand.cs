using System.Windows.Input;

namespace AF.TapeDeck.Infrastructure;

/// <summary>
/// Einfaches ICommand, das an Delegaten weiterreicht. Die Freigabe wird über
/// den CommandManager neu abgefragt; ViewModels stoßen das nach
/// Zustandsänderungen mit <see cref="CommandManager.InvalidateRequerySuggested"/> an.
/// </summary>
/// <param name="execute">Auszuführende Aktion.</param>
/// <param name="canExecute">Optionale Freigabebedingung.</param>
public sealed class RelayCommand(Action execute, Func<bool>? canExecute = null) : ICommand
{
    /// <inheritdoc/>
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    /// <inheritdoc/>
    public bool CanExecute(object? parameter) => canExecute?.Invoke() ?? true;

    /// <inheritdoc/>
    public void Execute(object? parameter) => execute();
}
