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

    /// <summary>In percent.</summary>
    [ObservableProperty] private double _progress;

    /// <summary>Shows something and waits for an answer.</summary>
    /// <param name="no">Null when there is nothing to choose.</param>
    public async Task<bool> Ask(string title, string text, string yes, string? no = "Cancel", IReadOnlyList<PlannedChange>? changes = null, IReadOnlyList<string>? warnings = null)
    {
        (Title, Text, Yes, No, Changes, Warnings, IsWaiting) = (title, text, yes, no, changes ?? [], warnings ?? [], false);
        _answer = new TaskCompletionSource<bool>();
        IsOpen = true;
        bool result = await _answer.Task;
        _answer = null;
        IsOpen = false;
        return result;
    }

    public Task Tell(string title, string text) => Ask(title, text, "OK", null);

    public void Wait(string title, string text, double progress)
    {
        (Title, Text, Yes, No, Changes, Warnings, IsWaiting, Progress) = (title, text, null, null, [], [], true, progress);
        IsOpen = true;
    }

    /// <summary>Closes the panel. An open question gets a no.</summary>
    public void Close()
    {
        _answer?.TrySetResult(false);
        IsOpen = false;
    }

    [RelayCommand] private void Accept() => _answer?.TrySetResult(true);
    [RelayCommand] private void Refuse() => _answer?.TrySetResult(false);
}
