using Acrol.App.Backends;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Acrol.App.ViewModels;

/// <summary>The panel over the window: something to read, to decide or to wait for.</summary>
public sealed partial class Dialog : ObservableObject
{
    private TaskCompletionSource<bool>? _answer;

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _title = "";
    [ObservableProperty] private string _text = "";
    [ObservableProperty] private string? _yes;
    [ObservableProperty] private string? _no;
    [ObservableProperty] private IReadOnlyList<PlannedChange> _changes = [];
    [ObservableProperty] private IReadOnlyList<string> _warnings = [];
    [ObservableProperty] private bool _isWaiting;

    /// <summary>Whether Windows asks for an administrator after a yes. The button then has the usual shield.</summary>
    [ObservableProperty] private bool _needsPermission;

    /// <summary>Stops what is being waited for, when that is possible.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStop))]
    private Action? _stop;

    public bool CanStop => Stop != null;

    /// <summary>In percent.</summary>
    [ObservableProperty] private double _progress;

    /// <summary>Shows something and waits for an answer.</summary>
    /// <param name="no">Null when there is nothing to choose.</param>
    public async Task<bool> Ask(string title, string text, string yes, string? no = "Cancel", IReadOnlyList<PlannedChange>? changes = null, IReadOnlyList<string>? warnings = null, bool needsPermission = false)
    {
        NeedsPermission = needsPermission;
        (Title, Text, Yes, No, Changes, Warnings, IsWaiting, Stop) = (title, text, yes, no, changes ?? [], warnings ?? [], false, null);
        _answer = new TaskCompletionSource<bool>();
        IsOpen = true;
        bool result = await _answer.Task;
        _answer = null;
        IsOpen = false;
        return result;
    }

    public Task Tell(string title, string text) => Ask(title, text, "OK", null);

    public void Wait(string title, string text, double progress, Action? stop = null)
    {
        (Title, Text, Yes, No, Changes, Warnings, IsWaiting, Progress, Stop) = (title, text, null, null, [], [], true, progress, stop);
        IsOpen = true;
    }

    /// <summary>Closes the panel. An open question gets a no.</summary>
    public void Close()
    {
        _answer?.TrySetResult(false);
        IsOpen = false;
        Stop = null;
    }

    [RelayCommand] private void Accept() => _answer?.TrySetResult(true);
    [RelayCommand] private void StopWaiting() => Stop?.Invoke();
    [RelayCommand] private void Refuse() => _answer?.TrySetResult(false);
}
