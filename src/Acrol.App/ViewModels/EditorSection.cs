using Acrol.App.Design;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Acrol.App.ViewModels;

/// <summary>One part of a station in the editor: its identity, one of its lists of sounds, or its options.</summary>
public sealed partial class EditorSection : ObservableObject
{
    /// <param name="list">The sounds it shows, for a part that is a list.</param>
    public EditorSection(string key, string label, SoundList? list = null)
    {
        (Key, Label, List) = (key, label, list);
        if (list != null) list.Rows.CollectionChanged += (_, _) => OnPropertyChanged(nameof(Count));
    }

    public string Key { get; }
    public string Label { get; }
    public SoundList? List { get; }

    /// <summary>How many sounds it has. Nothing for a part that is no list.</summary>
    public string? Count => List?.Rows.Count.ToString();

    /// <summary>Whether it is fine, or has something left to do.</summary>
    [ObservableProperty] private SectionMark _mark;

    [ObservableProperty] private bool _isCurrent;
}

/// <summary>Something left to do before a station can be built, and the part of the editor where it is done.</summary>
public sealed record NextStep(string Text, EditorSection Section);
