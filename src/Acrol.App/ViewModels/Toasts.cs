using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Acrol.App.ViewModels;

/// <summary>What just happened, in a few words, and the way to take it back when there is one.</summary>
public sealed record Toast(string Text, string? ActionText, IRelayCommand? ActCommand)
{
    public bool HasAction => ActCommand != null;
}

/// <summary>Shows one message at the bottom of the window for a few seconds. A new one takes the place of the old one.</summary>
public sealed partial class Toasts : ObservableObject
{
    /// <summary>How long a message stays. Long enough to read it and reach its button.</summary>
    public static TimeSpan Stay { get; set; } = TimeSpan.FromSeconds(8);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOpen))]
    private Toast? _current;

    public bool IsOpen => Current != null;

    /// <param name="act">What its button does. The message goes away when it is pressed.</param>
    public async void Show(string text, string? actionText = null, Action? act = null)
    {
        Toast toast = null!;
        toast = new Toast(text, act == null ? null : actionText, act == null ? null : new RelayCommand(() =>
        {
            if (Current == toast) Current = null;
            act();
        }));
        Current = toast;
        await Task.Delay(Stay);
        if (Current == toast) Current = null;
    }

    [RelayCommand]
    private void Close() => Current = null;
}
