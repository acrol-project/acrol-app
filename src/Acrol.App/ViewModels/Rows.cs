using Acrol.App.Backends;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.Input;

namespace Acrol.App.ViewModels;

/// <summary>A game to choose.</summary>
/// <param name="Id">What its backend calls it.</param>
public sealed record GameRow(IBackend Backend, string Id, string Name, bool Found)
{
    /// <summary>What its settings are kept under.</summary>
    public string Key => $"{Backend.Name}/{Id}";
}

/// <summary>A game that ACROL could not find by itself.</summary>
public sealed record MissingGameRow(string Name, IAsyncRelayCommand ChooseCommand)
{
    public string Text => $"{Name} was not found on this computer. If you have it, choose its folder.";
}

/// <summary>A station, or a pack that cannot be used.</summary>
public sealed class StationRow
{
    /// <param name="edit">Opens the station in the station maker.</param>
    /// <param name="restore">Puts the station back as it came, when the player changed it.</param>
    public StationRow(StationStatus station, PackInfo? pack, Func<StationRow, Task> remove, Func<StationRow, Task>? edit = null, Func<StationRow, Task>? restore = null)
    {
        (Name, File, State, Pack) = (station.Name, station.File, station.State, pack);
        Details = pack == null ? station.File == null ? "No longer in your stations" : "" : pack.EditOf == null ? pack.Details : pack.Details + ", changed from the original";
        if (edit != null && File != null && pack != null) EditCommand = new AsyncRelayCommand(() => edit(this));
        if (restore != null && File != null && pack is { CanRestore: true }) RestoreCommand = new AsyncRelayCommand(() => restore(this));
        StateText = station.State switch
        {
            "current" => "In the game",
            "changed" => "Changed",
            "new" => "New",
            "removed" => "Will be removed",
            _ => "Needs an update"
        };
        if (pack?.Logo is { } logo) Logo = StationEditor.Show(logo);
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

    /// <summary>What was read from the file. Null for a station that is only in the game, and for a pack that cannot be used.</summary>
    public PackInfo? Pack { get; }

    public string State { get; }
    public string StateText { get; }
    public Bitmap? Logo { get; }
    public bool CanRemove => File != null;
    public bool IsCurrent => State == "current";
    public bool IsBroken => State == "broken";
    public bool IsWaiting => !IsCurrent && !IsBroken;
    public IAsyncRelayCommand RemoveCommand { get; }

    public IAsyncRelayCommand? EditCommand { get; }
    public bool CanEdit => EditCommand != null;
    public IAsyncRelayCommand? RestoreCommand { get; }
    public bool CanRestore => RestoreCommand != null;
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
