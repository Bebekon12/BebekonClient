using System.Windows.Input;

namespace Bebekon.App;
public sealed class Command(Action<object?> action, Func<bool>? can = null) : ICommand
{
    public event EventHandler? CanExecuteChanged { add => CommandManager.RequerySuggested += value; remove => CommandManager.RequerySuggested -= value; }
    public bool CanExecute(object? p) => can?.Invoke() ?? true;
    public void Execute(object? p) => action(p);
}
public sealed class AsyncCommand(Func<object?, Task> action, Action<Exception> onError, Func<bool>? can = null) : ICommand
{
    private bool running;
    public event EventHandler? CanExecuteChanged { add => CommandManager.RequerySuggested += value; remove => CommandManager.RequerySuggested -= value; }
    public bool CanExecute(object? p) => !running && (can?.Invoke() ?? true);
    public async void Execute(object? p)
    {
        if (!CanExecute(p)) return; running = true; CommandManager.InvalidateRequerySuggested();
        try { await action(p); } catch (Exception e) { onError(e); }
        finally { running = false; CommandManager.InvalidateRequerySuggested(); }
    }
}
public abstract record PageModel(MainViewModel Main);
public sealed record HomePage(MainViewModel Main) : PageModel(Main);
public sealed record ServersPage(MainViewModel Main) : PageModel(Main);
public sealed record RulesPage(MainViewModel Main) : PageModel(Main);
public sealed record SubscriptionsPage(MainViewModel Main) : PageModel(Main);
public sealed record SettingsPage(MainViewModel Main) : PageModel(Main);
public sealed record ConnectionsPage(MainViewModel Main) : PageModel(Main);
public sealed record ProtectionPage(MainViewModel Main) : PageModel(Main);
// Rows are stable viewport slots. Sorting rebinds their contents without moving
// ListBoxItems, losing keyboard focus or resetting the composite Home scroll view.
public sealed class ServerRow(Server left, Server? right) : Observable
{
    public Server Left { get; private set; } = left;
    public Server? Right { get; private set; } = right;

    internal void Update(Server first, Server? second)
    {
        if (!ReferenceEquals(Left, first)) { Left = first; Notify(nameof(Left)); }
        if (!ReferenceEquals(Right, second)) { Right = second; Notify(nameof(Right)); }
    }
}
