using System.Windows.Input;
using Serilog;

namespace Winlight.Infrastructure;

public sealed class AsyncRelayCommand(Func<Task> executeAsync, Func<bool>? canExecute = null) : ICommand
{
    private bool _isExecuting;

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !_isExecuting && (canExecute?.Invoke() ?? true);

    public void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        _isExecuting = true;
        NotifyCanExecuteChanged();
        _ = ExecuteCoreAsync();
    }

    private async Task ExecuteCoreAsync()
    {
        try
        {
            // Stay on the calling thread: menu items may only be updated from the UI thread.
            await executeAsync();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Async command failed");
        }
        finally
        {
            _isExecuting = false;
            NotifyCanExecuteChanged();
        }
    }

    public void NotifyCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
