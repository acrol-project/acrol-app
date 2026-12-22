using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace Acrol.App.Design;

/// <summary>What something says by its colour and icon. Always shown with a word too.</summary>
public enum Tone { Neutral, Info, Good, Warn, Bad }

/// <summary>What buttons of the design system can have on top of an ordinary button.</summary>
public static class Ui
{
    /// <summary>The icon in front of the text, or alone on a button of class "icon".</summary>
    public static readonly AttachedProperty<Geometry?> IconProperty = AvaloniaProperty.RegisterAttached<Button, Geometry?>("Icon", typeof(Ui));

    /// <summary>What an icon-only button does, in a word or two: shown when the mouse rests on it, and read by screen readers.</summary>
    public static readonly AttachedProperty<string?> HintProperty = AvaloniaProperty.RegisterAttached<Control, string?>("Hint", typeof(Ui));

    /// <summary>When this turns true, the control is scrolled into view: for a part that opens below what was clicked.</summary>
    public static readonly AttachedProperty<bool> RevealProperty = AvaloniaProperty.RegisterAttached<Control, bool>("Reveal", typeof(Ui));

    static Ui()
    {
        RevealProperty.Changed.AddClassHandler<Control>((control, e) =>
        {
            if (e.NewValue is true) Avalonia.Threading.Dispatcher.UIThread.Post(control.BringIntoView, Avalonia.Threading.DispatcherPriority.Loaded);
        });
        HintProperty.Changed.AddClassHandler<Control>((control, e) =>
        {
            ToolTip.SetTip(control, e.NewValue);
            AutomationProperties.SetName(control, e.NewValue as string);
        });
    }

    public static Geometry? GetIcon(Button button) => button.GetValue(IconProperty);
    public static void SetIcon(Button button, Geometry? value) => button.SetValue(IconProperty, value);
    public static bool GetReveal(Control control) => control.GetValue(RevealProperty);
    public static void SetReveal(Control control, bool value) => control.SetValue(RevealProperty, value);
    public static string? GetHint(Control control) => control.GetValue(HintProperty);
    public static void SetHint(Control control, string? value) => control.SetValue(HintProperty, value);

    /// <summary>Marks a control with the pseudo-class of its tone, such as ":warn", for its theme to colour it.</summary>
    internal static void Show(Control control, IPseudoClasses classes, Tone tone)
    {
        foreach (Tone t in Enum.GetValues<Tone>()) classes.Set(":" + t.ToString().ToLowerInvariant(), t == tone);
    }
}
