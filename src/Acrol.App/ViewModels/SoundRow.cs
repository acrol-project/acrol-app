using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Newtonsoft.Json.Linq;

namespace Acrol.App.ViewModels;

/// <summary>One of the lists of a station, such as its songs.</summary>
/// <param name="key">Its name in station.json.</param>
/// <param name="prefix">How its files are named.</param>
public sealed partial class SoundList(string key, string prefix, string title, string addText, string help) : ObservableObject
{
    public string Key => key;
    public string Prefix => prefix;
    public string Title => title;
    public string AddText => addText;
    public string Help => help;
    public string Header => $"{title} ({Rows.Count})";
    public ObservableCollection<SoundRow> Rows { get; } = [];

    [ObservableProperty] private bool _isShown;

    public bool HasRows => Rows.Count > 0;
    public bool IsEmpty => Rows.Count == 0;
    public string EmptyTitle => $"No {title.ToLowerInvariant()} yet";

    /// <summary>What the two wide columns of its table hold.</summary>
    public string ColumnOne => key == "tracks" ? "Title" : "File";
    public string ColumnTwo => key switch { "tracks" => "Artist", "segments" => "Host", _ => "" };

    public void CountChanged()
    {
        OnPropertyChanged(nameof(Header));
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(IsEmpty));
    }
}

/// <summary>A song, a host clip, a jingle or an advert. Writes straight into its entry in station.json.</summary>
public sealed partial class SoundRow : ObservableObject
{
    private readonly StationEditor _owner;

    public SoundRow(StationEditor owner, SoundList list, JObject json)
    {
        (_owner, List, Json) = (owner, list, json);
        RemoveCommand = new RelayCommand(() => owner.Remove(this));
        PlayCommand = new AsyncRelayCommand(() => owner.Play(this), AsyncRelayCommandOptions.AllowConcurrentExecutions);     // a second click stops
    }

    public SoundList List { get; }
    public JObject Json { get; }
    public IRelayCommand RemoveCommand { get; }
    public IAsyncRelayCommand PlayCommand { get; }

    public bool IsSong => List.Key == "tracks";
    public bool IsClip => List.Key == "segments";

    /// <summary>The file inside the station's folder.</summary>
    public string File => (string?)Json["file"] ?? "";
    public string Name => Path.GetFileNameWithoutExtension(File);

    /// <summary>What to call it in a message: a song by its title, anything else by its file.</summary>
    public string Label => IsSong && Title.Length > 0 ? Title : Name;

    // These are not announced as changed while someone types: the text box knows what it holds.
    public string Title { get => Text("title"); set => SetText("title", value); }
    public string Artist { get => Text("artist"); set => SetText("artist", value); }
    public string HostName { get => _owner.HostOf(Json); set => _owner.SetHost(Json, value); }

    /// <summary>In decibels, compared with the rest of the station.</summary>
    public decimal? Volume
    {
        get => (decimal?)Json["gainDb"] ?? 0;
        set
        {
            decimal number = value ?? 0;
            if (number == Volume) return;
            if (number == 0) Json.Remove("gainDb");
            else Json["gainDb"] = number == decimal.Truncate(number) ? new JValue((int)number) : new JValue(number);
            _owner.Changed();
            _owner.VolumeChanged(this);
            OnPropertyChanged();
            OnPropertyChanged(nameof(VolumeSteps));
            OnPropertyChanged(nameof(VolumeText));
            OnPropertyChanged(nameof(HasVolume));
        }
    }

    /// <summary>The volume as a slider has it.</summary>
    public double VolumeSteps { get => (double)(Volume ?? 0); set => Volume = (decimal)Math.Round(value); }

    public string VolumeText => (Volume ?? 0) switch { 0 => "0 dB", > 0 and var v => string.Create(CultureInfo.InvariantCulture, $"+{v:0.#} dB"), var v => string.Create(CultureInfo.InvariantCulture, $"{v:0.#} dB") };
    public bool HasVolume => (Volume ?? 0) != 0;

    [RelayCommand]
    private void ResetVolume() => Volume = 0;

    /// <summary>One decibel up or down: a step that can just be heard.</summary>
    [RelayCommand]
    private void Louder() => Volume = Math.Min(MostVolume, (Volume ?? 0) + 1);

    [RelayCommand]
    private void Quieter() => Volume = Math.Max(-MostVolume, (Volume ?? 0) - 1);

    public const int MostVolume = 24;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LengthText), nameof(Hint))]
    private TimeSpan _length;

    public string LengthText => Length == default ? "" : Minutes(Length);

    [ObservableProperty] private string? _problem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayText))]
    private bool _isPlaying;

    public string PlayText => IsPlaying ? "Stop" : "Listen";

    /// <summary>Something to know that is not wrong.</summary>
    public string? Hint => List.Key == "idents" && Length != default && Length < TimeSpan.FromSeconds(3) ? "Shorter than 3 seconds. The songs around it may overlap." : null;

    internal static string Minutes(TimeSpan t)
    {
        int seconds = (int)Math.Round(t.TotalSeconds);
        return string.Create(CultureInfo.InvariantCulture, $"{seconds / 60}:{seconds % 60:00}");
    }

    private string Text(string field) => (string?)Json[field] ?? "";

    private void SetText(string field, string? value)
    {
        value = (value ?? "").Trim();
        if (value == Text(field)) return;
        Json[field] = value;
        _owner.Changed();
    }
}
