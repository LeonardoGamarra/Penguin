using System.Windows.Input;

namespace GameLauncher.App.Infrastructure;

/// <summary>
/// Implementação padrão de ICommand para MVVM sem depender de nenhum
/// framework externo (nada de MVVM Toolkit ainda — mantém o projeto
/// enxuto enquanto o MVP está sendo validado).
/// </summary>
public class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;

    public void Execute(object? parameter) => _execute();

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
}
