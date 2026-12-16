using Acrol.App.Backends;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.Input;

namespace Acrol.App.ViewModels;

/// <summary>A station, or a pack that cannot be used.</summary>
public sealed class StationRow
{
    public StationRow(StationStatus station, PackInfo? pack, Func<StationRow, Task> remove)
    {
        (Name, File, State) = (station.Name, station.File, station.State);
        Details = pack?.Details ?? (station.File == null ? "No longer in your stations" : "");
        StateText = station.State switch
        {
            "current" => "In the game",
            "changed" => "Changed",
            "new" => "New",
            "removed" => "Will be removed",
            _ => "Needs an update"
        };
        if (pack?.Logo is { } logo)
            try { Logo = new Bitmap(new MemoryStream(logo)); }
            catch (Exception) { }       // a picture that cannot be shown is no reason to fail
        RemoveCommand = new AsyncRelayCommand(() => remove(this));
    }

    public StationRow(BrokenPack pack, Func<StationRow, Task> remove)
    {
        (Name, File, State, StateText, Details) = (Path.GetFileName(pack.File), pack.File, "broken", "Cannot be used", pack.Message);
        RemoveCommand = new AsyncRelayCommand(() => remove(this));
    }

    public string Name { get; }
    public string Details { get; }
    public string? File { get; }
    public string State { get; }
    public string StateText { get; }
    public Bitmap? Logo { get; }
    public bool CanRemove => File != null;
    public bool IsCurrent => State == "current";
    public bool IsBroken => State == "broken";
    public bool IsWaiting => !IsCurrent && !IsBroken;
    public IAsyncRelayCommand RemoveCommand { get; }
}

/// <summary>Something the game needs.</summary>
public sealed class CheckRow(SetupCheck check, bool ticked, Action<bool> tick, Func<Task> choose, Action<string> open)
{
    private bool _ticked = ticked;

    public string Title => check.Title;
    public string Message => check.Message;
    public bool IsOk => check.Ok ?? _ticked;
    public bool IsMissing => check.Ok == false;
    public bool IsOpen => !IsOk && !IsMissing;
    public bool CanTick => check.Ok == null;
    public string? ChooseText => check.Choose?.Label;
    public IAsyncRelayCommand ChooseCommand { get; } = new AsyncRelayCommand(choose);
    public IReadOnlyList<LinkRow> Links { get; } = check.Links.Select(l => new LinkRow(l.Text, new RelayCommand(() => open(l.Url)))).ToList();

    public bool Ticked
    {
        get => _ticked;
        set
        {
            if (_ticked == value) return;
            _ticked = value;
            tick(value);
        }
    }
}

public sealed record LinkRow(string Text, IRelayCommand Command);
