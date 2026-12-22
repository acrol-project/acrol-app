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

    /// <summary>A second thing to do, between the yes and the no: "Don't save".</summary>
    [ObservableProperty] private string? _other;
    private bool _tookOther;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChanges))]
    private IReadOnlyList<PlannedChange> _changes = [];

    public bool HasChanges => Changes.Count > 0;

    /// <summary>What the changes amount to, such as "3 files will be written". The list itself is folded under it.</summary>
    [ObservableProperty] private string _changesTitle = "";

    /// <summary>Whether the list of changes is unfolded.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChangesToggleText))]
    private bool _showsChanges;

    public string ChangesToggleText => ShowsChanges ? "Hide" : "Show";

    [RelayCommand]
    private void ToggleChanges() => ShowsChanges = !ShowsChanges;

    /// <summary>Things to know that are no warning.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    private IReadOnlyList<string> _notes = [];

    public bool HasNotes => Notes.Count > 0;
    public bool HasWarnings => Warnings.Count > 0;

    /// <summary>Whether a yes removes something. The button then looks the part.</summary>
    [ObservableProperty] private bool _isDanger;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWarnings))]
    private IReadOnlyList<string> _warnings = [];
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
    public async Task<bool> Ask(string title, string text, string yes, string? no = "Cancel", IReadOnlyList<PlannedChange>? changes = null, IReadOnlyList<string>? warnings = null, bool needsPermission = false,
        bool danger = false, string? changesTitle = null, IReadOnlyList<string>? notes = null)
    {
        (NeedsPermission, IsDanger, ChangesTitle, Notes, ShowsChanges) = (needsPermission, danger, changesTitle ?? "", notes ?? [], false);
        (Title, Text, Yes, No, Changes, Warnings, IsWaiting, Stop) = (title, text, yes, no, changes ?? [], warnings ?? [], false, null);
        (Other, _tookOther) = (null, false);
        _answer = new TaskCompletionSource<bool>();
        IsOpen = true;
        bool result = await _answer.Task;
        _answer = null;
        IsOpen = false;
        return result;
    }

    public Task Tell(string title, string text) => Ask(title, text, "OK", null);

    /// <summary>Shows a question with two things to do and a way out.</summary>
    /// <returns>True for the first, false for the other, null for neither.</returns>
    public async Task<bool?> Choose(string title, string text, string yes, string other, string no = "Cancel")
    {
        Task<bool> answer = Ask(title, text, yes, no);
        Other = other;
        bool took = await answer;
        Other = null;
        return took ? true : _tookOther ? false : null;
    }

    public void Wait(string title, string text, double progress, Action? stop = null)
    {
        (Title, Text, Yes, No, Changes, Warnings, IsWaiting, Progress, Stop) = (title, text, null, null, [], [], true, progress, stop);
        (IsDanger, Notes, Other) = (false, [], null);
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

    [RelayCommand]
    private void TakeOther()
    {
        _tookOther = true;
        _answer?.TrySetResult(false);
    }
}
