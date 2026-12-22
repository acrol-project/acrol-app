using Acrol.App.Design;
using System.Text;
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Acrol.App.Making;
using Newtonsoft.Json.Linq;

namespace Acrol.App.ViewModels;

/// <summary>What the app found out about a sound by reading all of it.</summary>
/// <param name="Peaks">The highest level of each hundredth of a second, from 0 to 1.</param>
/// <param name="Length">In seconds.</param>
/// <param name="AutoStart">Where the build lets it start when nobody chose: after the silence.</param>
/// <param name="AutoEnd">Where the build lets it end when nobody chose.</param>
public sealed record SoundShape(IReadOnlyList<float> Peaks, double Length, double AutoStart, double AutoEnd);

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

    /// <summary>Every sound, in the order of the station's file. What the table shows of them is <see cref="View"/>.</summary>
    public ObservableCollection<SoundRow> Rows { get; } = [];

    [ObservableProperty] private bool _isShown;

    public bool HasRows => Rows.Count > 0;
    public bool IsEmpty => Rows.Count == 0;
    public string EmptyTitle => $"No {title.ToLowerInvariant()} yet";

    /// <summary>What the two wide columns of its table hold.</summary>
    public string ColumnOne => key == "tracks" ? "Title" : "File";
    public string ColumnTwo => key switch { "tracks" => "Artist", "segments" => "Host", _ => "" };
    public bool HasColumnTwo => ColumnTwo.Length > 0;

    // The table: searched and sorted for the eye only. The station's file keeps its order, and the game plays in its own.

    private IEnumerable<SoundRow>? _view;
    private int _found;

    /// <summary>The rows to show: those that match the search, in the order asked for.</summary>
    public IEnumerable<SoundRow> View => _view ?? Rows;

    /// <summary>What is typed into the search box. Every word of it must be in the title, the artist, the host or the file's name.</summary>
    [ObservableProperty] private string _search = "";

    partial void OnSearchChanged(string value)
    {
        Arranged();
        Refresh();
    }

    /// <summary>Another one each time the search or the order changes: the table then starts at its top again.</summary>
    public object Arrangement { get; private set; } = new();

    private void Arranged()
    {
        Arrangement = new object();
        OnPropertyChanged(nameof(Arrangement));
    }

    public string SearchHint => key switch { "tracks" => "Search titles and artists", "segments" => "Search files and hosts", _ => "Search files" };
    public bool IsSearching => Search.Trim().Length > 0;
    public bool NothingFound => IsSearching && Rows.Count > 0 && _found == 0;
    public string NothingFoundText => $"No {Noun(2)} match \u201c{Search.Trim()}\u201d.";

    /// <summary>"240 songs", or "3 of 240" while searching.</summary>
    public string CountText => IsSearching ? $"{_found} of {Rows.Count}" : $"{Rows.Count} {Noun(Rows.Count)}";

    /// <summary>What its sounds are called in a sentence: "song" for one, "songs" for more.</summary>
    public string Noun(int count) => count == 1 ? title.ToLowerInvariant().TrimEnd('s') : title.ToLowerInvariant();

    public SoundColumn SortBy { get; private set; }
    public bool Descending { get; private set; }
    public SortDirection SortOne => Direction(SoundColumn.One);
    public SortDirection SortTwo => Direction(SoundColumn.Two);
    public SortDirection SortLength => Direction(SoundColumn.Length);

    private SortDirection Direction(SoundColumn column) => SortBy != column ? SortDirection.None : Descending ? SortDirection.Down : SortDirection.Up;

    /// <summary>A click on a heading: A to Z, then Z to A, then the order the sounds were added in.</summary>
    [RelayCommand]
    private void Sort(SoundColumn column)
    {
        (SortBy, Descending) = SortBy != column ? (column, false) : !Descending ? (column, true) : (SoundColumn.None, false);
        OnPropertyChanged(nameof(SortOne));
        OnPropertyChanged(nameof(SortTwo));
        OnPropertyChanged(nameof(SortLength));
        Arranged();
        Refresh();
    }

    [RelayCommand]
    private void ClearSearch() => Search = "";

    private static readonly StringComparer Alphabet = StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);

    /// <summary>
    /// Makes <see cref="View"/> again. Called when the search, the order or the number of sounds changes, and not while a title is
    /// being typed: a row does not jump away under the cursor.
    /// </summary>
    public void Refresh()
    {
        string[] words = Fold(Search).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 && SortBy == SoundColumn.None) (_view, _found) = (null, Rows.Count);
        else
        {
            IEnumerable<SoundRow> rows = words.Length == 0 ? Rows : Rows.Where(r => r.Matches(words));
            List<SoundRow> shown = (SortBy switch
            {
                SoundColumn.One => Sorted(rows, r => r.IsSong ? r.Title : r.Name),
                SoundColumn.Two => Sorted(rows, r => r.IsSong ? r.Artist : r.HostName),
                SoundColumn.Length => Sorted(rows, r => r.Played),
                _ => rows
            }).ToList();
            (_view, _found) = (shown, shown.Count);
        }
        OnPropertyChanged(nameof(View));
        OnPropertyChanged(nameof(IsSearching));
        OnPropertyChanged(nameof(NothingFound));
        OnPropertyChanged(nameof(NothingFoundText));
        OnPropertyChanged(nameof(CountText));
    }

    /// <summary>In order by a text, without regard to capitals or accents. Rows that have none come last either way.</summary>
    private IEnumerable<SoundRow> Sorted(IEnumerable<SoundRow> rows, Func<SoundRow, string> text)
    {
        ILookup<bool, SoundRow> has = rows.ToLookup(r => text(r).Trim().Length > 0);
        return (Descending ? has[true].OrderByDescending(r => text(r).Trim(), Alphabet) : has[true].OrderBy(r => text(r).Trim(), Alphabet)).Concat(has[false]);
    }

    /// <summary>In order by length. Sounds whose length is not known come last either way.</summary>
    private IEnumerable<SoundRow> Sorted(IEnumerable<SoundRow> rows, Func<SoundRow, TimeSpan> length)
    {
        ILookup<bool, SoundRow> has = rows.ToLookup(r => length(r) != default);
        return (Descending ? has[true].OrderByDescending(length) : has[true].OrderBy(length)).Concat(has[false]);
    }

    /// <summary>A text as it is compared when searching: small letters without their accents.</summary>
    internal static string Fold(string text)
    {
        var folded = new StringBuilder(text.Length);
        foreach (char c in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) folded.Append(char.ToLowerInvariant(c));
        return folded.ToString();
    }

    public void CountChanged()
    {
        OnPropertyChanged(nameof(Header));
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(IsEmpty));
        Refresh();
    }
}

/// <summary>The columns a table of sounds can be sorted by: its first wide one, its second, and the length.</summary>
public enum SoundColumn { None, One, Two, Length }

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

    /// <summary>Whether every one of these words, as <see cref="SoundList.Fold"/> makes them, is in what the row says.</summary>
    internal bool Matches(IReadOnlyList<string> words)
    {
        string all = SoundList.Fold(IsSong ? $"{Title} {Artist} {Name}" : $"{Name} {HostName}");
        return words.All(all.Contains);
    }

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

    /// <summary>How long its file is.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LengthText), nameof(Hint), nameof(Played))]
    private TimeSpan _length;

    /// <summary>How long it plays: its file without what is cut off, as far as that is known.</summary>
    public TimeSpan Played => FileSeconds > 0 ? TimeSpan.FromSeconds(Math.Max(0, End - Start)) : default;

    public string LengthText => Played == default ? "" : Minutes(Played);

    [ObservableProperty] private string? _problem;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlayText))]
    private bool _isPlaying;

    public string PlayText => IsPlaying ? "Stop" : "Listen";

    /// <summary>Something to know that is not wrong.</summary>
    public string? Hint => List.Key == "idents" && Played != default && Played < TimeSpan.FromSeconds(3) ? "Shorter than 3 seconds. The songs around it may overlap." : null;

    // Where it starts and ends, and how it fades. Times are in seconds from the start of its file; the file keeps them in milliseconds.

    /// <summary>A nudge of the start or the end, and of a fade.</summary>
    public const double Step = 0.1, FadeStep = 0.5;

    /// <summary>No fade is longer.</summary>
    public const double LongestFade = 60;

    /// <summary>A zoomed view shows this many seconds.</summary>
    private const double Zoomed = 12, Before = 3;

    private static readonly string[] Shaping = ["trimStartMs", "trimEndMs", "fadeInMs", "fadeOutMs"];

    private static readonly string[] ShapeNames =
    [
        nameof(Start), nameof(End), nameof(FadeIn), nameof(FadeOut), nameof(StartText), nameof(EndText), nameof(FadeInText), nameof(FadeOutText), nameof(StartHint), nameof(EndHint),
        nameof(HasTrim), nameof(PlaysText), nameof(Played), nameof(LengthText), nameof(Hint)
    ];

    /// <summary>What reading the whole sound found. Null until it was read: then it cannot be drawn, and where its silence ends is not known.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanTrim), nameof(Peaks), nameof(FileSeconds))]
    private SoundShape? _shape;

    partial void OnShapeChanged(SoundShape? value)
    {
        Look(_view);
        Reshaped();
        OnPropertyChanged(nameof(IsTrimShown));
    }

    /// <summary>The sound is being read, to draw it.</summary>
    [ObservableProperty] private bool _isReading;

    /// <summary>Where it is playing. Not a number when it is not.</summary>
    [ObservableProperty] private double _position = double.NaN;

    public bool CanTrim => Shape != null;
    public IReadOnlyList<float>? Peaks => Shape?.Peaks;
    public double FileSeconds => Shape?.Length ?? Length.TotalSeconds;

    /// <summary>Whether the part where it starts, ends and fades is open.</summary>
    public bool IsTrimming { get => _isTrimming; set => _ = _owner.ShowTrim(this, value); }

    private bool _isTrimming;

    /// <summary>The part is open and has the sound to show.</summary>
    public bool IsTrimShown => _isTrimming && Shape != null;

    /// <summary>This row while its start, end and fades are open, for the panel that is made only then.</summary>
    public SoundRow? Trimmed => _isTrimming ? this : null;

    internal void SetTrimming(bool value)
    {
        _isTrimming = value;
        OnPropertyChanged(nameof(IsTrimming));
        OnPropertyChanged(nameof(Trimmed));
        OnPropertyChanged(nameof(IsTrimShown));
    }

    private double? Chosen(string field) => (int?)Json[field] is int ms ? ms / 1000.0 : null;

    /// <summary>Where it starts: where it was put, or else where its silence ends.</summary>
    public double Start
    {
        get => Math.Clamp(Chosen("trimStartMs") ?? Shape?.AutoStart ?? 0, 0, Math.Max(0, FileSeconds - Design.Timeline.Shortest));
        set { if (CanShape) Choose("trimStartMs", Math.Clamp(value, 0, End - Design.Timeline.Shortest)); }
    }

    /// <summary>Where it ends: where it was put, or else where its last sound is.</summary>
    public double End
    {
        get => Math.Min(Chosen("trimEndMs") ?? Shape?.AutoEnd ?? FileSeconds, FileSeconds);
        set { if (CanShape) Choose("trimEndMs", Math.Clamp(value, Start + Design.Timeline.Shortest, FileSeconds)); }
    }

    /// <summary>A sound that was not read, or is hardly longer than nothing, is left as it is.</summary>
    private bool CanShape => Shape != null && FileSeconds > 2 * Design.Timeline.Shortest;

    private void Choose(string field, double seconds)
    {
        int ms = (int)Math.Round(seconds * 100) * 10;
        if ((int?)Json[field] != ms)
        {
            Json[field] = ms;
            FitFades();
            _owner.Shaped(this, ending: field == "trimEndMs");
        }
        Reshaped();     // also when nothing changed: what was typed is then put right
    }

    public double FadeIn { get => Math.Min(Fade("fadeInMs"), Math.Max(0, End - Start)); set => SetFade("fadeInMs", value, End - Start - FadeOut); }
    public double FadeOut { get => Math.Min(Fade("fadeOutMs"), Math.Max(0, End - Start - FadeIn)); set => SetFade("fadeOutMs", value, End - Start - FadeIn); }

    private double Fade(string field) => ((int?)Json[field] ?? 0) / 1000.0;

    /// <param name="room">What the other fade leaves of the sound.</param>
    private void SetFade(string field, double seconds, double room)
    {
        if (CanShape)
        {
            double fade = Math.Round(Math.Clamp(seconds, 0, LongestFade), 2);
            if (fade > room) fade = Math.Max(0, Math.Floor(room * 100 + 1e-6) / 100);
            int ms = (int)Math.Round(fade * 100) * 10;
            if (((int?)Json[field] ?? 0) != ms)
            {
                if (ms == 0) Json.Remove(field);
                else Json[field] = ms;
                _owner.Shaped(this, ending: field == "fadeOutMs");
            }
        }
        Reshaped();
    }

    /// <summary>After the sound got shorter: its fades may no longer fit. The fade-out gives way first, as in the build.</summary>
    private void FitFades()
    {
        double length = Math.Floor((End - Start) * 100 + 1e-6) / 100, fadeIn = Math.Min(Fade("fadeInMs"), length), fadeOut = Math.Min(Fade("fadeOutMs"), length - fadeIn);
        foreach ((string field, double fade) in ((string, double)[])[("fadeInMs", fadeIn), ("fadeOutMs", fadeOut)])
        {
            if (Fade(field) <= fade) continue;
            if (fade <= 0) Json.Remove(field);
            else Json[field] = (int)Math.Round(fade * 100) * 10;
        }
    }

    private void Reshaped()
    {
        foreach (string name in ShapeNames) OnPropertyChanged(name);
    }

    /// <summary>Whether anything about its start, end or fades was chosen.</summary>
    public bool HasTrim => Shaping.Any(f => Json[f] != null);

    public string StartText => Clock(Start);
    public string EndText => Clock(End);
    public string FadeInText => FadeIn.ToString("0.0#", CultureInfo.InvariantCulture);
    public string FadeOutText => FadeOut.ToString("0.0#", CultureInfo.InvariantCulture);
    public string StartHint => Json["trimStartMs"] == null ? "Automatic" : "Set by you";
    public string EndHint => Json["trimEndMs"] == null ? "Automatic" : "Set by you";
    public string PlaysText => $"Plays {Clock(End - Start)} of {Clock(FileSeconds)}";

    [RelayCommand] private void SetStart(string? text) { if (Seconds(text) is { } time) Start = time; }
    [RelayCommand] private void SetEnd(string? text) { if (Seconds(text) is { } time) End = time; }
    [RelayCommand] private void SetFadeIn(string? text) { if (Seconds(text) is { } time) FadeIn = time; }
    [RelayCommand] private void SetFadeOut(string? text) { if (Seconds(text) is { } time) FadeOut = time; }
    [RelayCommand] private void StartEarlier() => Start -= Step;
    [RelayCommand] private void StartLater() => Start += Step;
    [RelayCommand] private void EndEarlier() => End -= Step;
    [RelayCommand] private void EndLater() => End += Step;
    [RelayCommand] private void FadeInShorter() => FadeIn -= FadeStep;
    [RelayCommand] private void FadeInLonger() => FadeIn += FadeStep;
    [RelayCommand] private void FadeOutShorter() => FadeOut -= FadeStep;
    [RelayCommand] private void FadeOutLonger() => FadeOut += FadeStep;

    /// <summary>Back to what the build does by itself: silence cut at both ends, no fades.</summary>
    [RelayCommand]
    private void ResetTrim()
    {
        if (!HasTrim) return;
        foreach (string field in Shaping) Json.Remove(field);
        Look(_view);
        Reshaped();
        _owner.Shaped(this, ending: false);
    }

    /// <summary>Plays from a moment of the sound.</summary>
    /// <remarks>Not a task of its own: one that lasts as long as the sound plays would refuse the next click until then.</remarks>
    [RelayCommand] private void Seek(double time) => _ = _owner.Play(this, time);

    /// <summary>Plays the last seconds, to hear how it ends.</summary>
    [RelayCommand] private void PlayEnd() => _ = _owner.Play(this, EndingStart);

    /// <summary>The part that plays, as the player needs it.</summary>
    internal Listening.Cut Cut => new(Start, End, FadeIn, FadeOut);

    /// <summary>From where the ending is heard: a few seconds before it, and all of the fade-out.</summary>
    internal double EndingStart => Math.Max(Start, End - Math.Max(4, FadeOut + 2));

    // What the timeline shows: the whole sound, or a few seconds around its start or its end, where a pixel is a small step.

    private int _view;

    public double ViewStart { get; private set; }
    public double ViewEnd { get; private set; }
    public string ViewStartText => Clock(ViewStart);
    public string ViewEndText => Clock(ViewEnd);
    public bool ViewWhole { get => _view == 0; set { if (value) Look(0); } }
    public bool ViewAtStart { get => _view == 1; set { if (value) Look(1); } }
    public bool ViewAtEnd { get => _view == 2; set { if (value) Look(2); } }

    private void Look(int view)
    {
        double file = FileSeconds;
        (double from, double to) = view switch { 1 => Window(Start - Before), 2 => Window(End + Before - Zoomed), _ => (0, file) };
        (_view, ViewStart, ViewEnd) = (view, from, to);
        foreach (string name in (string[])[nameof(ViewWhole), nameof(ViewAtStart), nameof(ViewAtEnd), nameof(ViewStart), nameof(ViewEnd), nameof(ViewStartText), nameof(ViewEndText)]) OnPropertyChanged(name);

        (double, double) Window(double start)
        {
            start = Math.Clamp(start, 0, Math.Max(0, file - Zoomed));
            return (start, Math.Min(file, start + Zoomed));
        }
    }

    /// <summary>A time as minutes, seconds and hundredths: 1:23.45.</summary>
    internal static string Clock(double seconds)
    {
        long hundredths = (long)Math.Round(Math.Max(0, seconds) * 100);
        return string.Create(CultureInfo.InvariantCulture, $"{hundredths / 6000}:{hundredths / 100 % 60:00}.{hundredths % 100:00}");
    }

    /// <summary>Reads a time that was typed: seconds, or minutes and seconds, with a point or a comma. Null for anything else.</summary>
    internal static double? Seconds(string? text)
    {
        string[] parts = (text ?? "").Trim().Replace(',', '.').Split(':');
        if (parts.Length is < 1 or > 2 || !double.TryParse(parts[^1], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double seconds)) return null;
        int minutes = 0;
        if (parts.Length == 2 && (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out minutes) || seconds >= 60)) return null;
        return minutes * 60 + seconds;
    }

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
