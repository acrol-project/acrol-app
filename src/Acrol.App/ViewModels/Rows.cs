using Acrol.App.Backends;
using Acrol.App.Design;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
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
    public string Text => $"{Name} was not found.";
}

/// <summary>A station, or a pack that cannot be used.</summary>
public sealed class StationRow
{
    /// <param name="edit">Opens the station in the station maker.</param>
    /// <param name="restore">Puts the station back as it came, when the player changed it.</param>
    /// <param name="show">Shows a file or a folder in Explorer.</param>
    public StationRow(StationStatus station, PackInfo? pack, Func<StationRow, Task> remove, Func<StationRow, Task>? edit = null, Func<StationRow, Task>? restore = null, Action<string>? show = null)
    {
        if (show != null && station.File is { } file) ShowCommand = new RelayCommand(() => show(file));
        (Name, File, State, Pack) = (station.Name, station.File, station.State, pack);
        Details = pack == null ? station.File == null ? "No longer in your stations" : "" : pack.Details;
        if (edit != null && File != null && pack != null) EditCommand = new AsyncRelayCommand(() => edit(this));
        if (restore != null && File != null && pack is { CanRestore: true }) RestoreCommand = new AsyncRelayCommand(() => restore(this));
        StateText = station.State switch
        {
            "current" => "In the game",
            "new" => "To add",
            "removed" => "To remove",
            _ => "To update"
        };
        if (pack?.Logo is { } logo) Logo = StationEditor.Show(logo);
        RemoveCommand = new AsyncRelayCommand(() => remove(this));
        Key = string.Join('|', State, Name, Details, File, pack?.ContentHash, pack?.EditOf, pack?.CanRestore);
    }

    public StationRow(BrokenPack pack, Func<StationRow, Task> remove, Action<string>? show = null)
    {
        if (show != null) ShowCommand = new RelayCommand(() => show(pack.File));
        (Name, File, State, StateText, Details) = (Path.GetFileName(pack.File), pack.File, "broken", "Unusable", pack.Message);
        RemoveCommand = new AsyncRelayCommand(() => remove(this));
        Key = string.Join('|', State, File, Details);
    }

    /// <summary>A station that is being made and was never put in the stations folder.</summary>
    public StationRow(ProjectRow project, Func<StationRow, Task> remove, Action<string> show)
    {
        (Name, State, StateText, Details, Folder) = (project.Name, "draft", "Draft", "Not built yet", project.Folder);
        if (project.Logo is { } logo) Logo = StationEditor.Show(logo);
        EditCommand = project.OpenCommand;
        RemoveCommand = new AsyncRelayCommand(() => remove(this));
        ShowCommand = new RelayCommand(() => show(project.Folder));
        Key = string.Join('|', State, Name, Folder, project.Logo == null ? "" : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(project.Logo)));
    }

    /// <summary>Everything the row shows. Two rows with the same key look and act the same.</summary>
    public string Key { get; }

    /// <summary>Whether a list that was read again shows the same as the one on screen. That one is kept then: its rows keep the keyboard's place.</summary>
    public static bool Same(IReadOnlyList<StationRow> a, IReadOnlyList<StationRow> b) => a.Select(r => r.Key).SequenceEqual(b.Select(r => r.Key));

    public string Name { get; }
    public string Details { get; }
    public string? File { get; }

    /// <summary>The folder a draft is made in.</summary>
    public string? Folder { get; }

    /// <summary>What was read from the file. Null for a station that is only in the game, and for a pack that cannot be used.</summary>
    public PackInfo? Pack { get; }

    public string State { get; }
    public string StateText { get; }
    public Bitmap? Logo { get; }
    public bool CanRemove => File != null || Folder != null;
    public bool IsCurrent => State == "current";
    public bool IsBroken => State == "broken";
    public bool IsDraft => State == "draft";
    public bool IsLeaving => State == "removed";
    public bool IsWaiting => Tone == Tone.Info;

    /// <summary>What its state means: fine, for you to do, or wrong.</summary>
    public Tone Tone => State switch { "current" => Tone.Good, "broken" => Tone.Bad, "removed" => Tone.Warn, "draft" => Tone.Neutral, _ => Tone.Info };

    /// <summary>Whether the player changed a station that someone else made. The original is kept then.</summary>
    public bool IsEdited => Pack?.EditOf != null;

    public IRelayCommand? ShowCommand { get; }
    public bool CanShow => ShowCommand != null;
    public IAsyncRelayCommand RemoveCommand { get; }

    public IAsyncRelayCommand? EditCommand { get; }
    public bool CanEdit => EditCommand != null;
    public IAsyncRelayCommand? RestoreCommand { get; }
    public bool CanRestore => RestoreCommand != null;
}

/// <summary>Something the game needs.</summary>
public sealed partial class CheckRow(SetupCheck check, bool ticked, Action<bool> tick, Func<Task> choose, Action<string> open) : ObservableObject
{
    private bool _ticked = ticked;

    /// <summary>Whether how to do it is shown. What is left to do starts unfolded.</summary>
    [ObservableProperty] private bool _isExpanded = !(check.Ok ?? ticked);

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

    public bool HasMore => HasDetail || Links.Count > 0 || HasChoice || CanTick;

    public string Title => check.Title;
    public string Message => check.Message;

    /// <summary>How to do it, for when the message is not enough.</summary>
    public string? Detail => check.Detail;
    public bool HasDetail => !string.IsNullOrEmpty(check.Detail);
    public bool HasChoice => check.Choose != null;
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
