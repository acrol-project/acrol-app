using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace Acrol.App.Design;

/// <summary>What something says by its colour and icon. Always shown with a word too.</summary>
public enum Tone { Neutral, Info, Good, Warn, Bad }

/// <summary>The order a table is in by one of its columns: none, rising (A to Z), or falling.</summary>
public enum SortDirection { None, Up, Down }

/// <summary>Where something stands between the screen and the disk.</summary>
public enum SaveState { None, Saved, Unsaved, Saving, Failed }

/// <summary>What buttons of the design system can have on top of an ordinary button.</summary>
public static class Ui
{
    /// <summary>The icon in front of the text, or alone on a button of class "icon".</summary>
    public static readonly AttachedProperty<Geometry?> IconProperty = AvaloniaProperty.RegisterAttached<Button, Geometry?>("Icon", typeof(Ui));

    /// <summary>What an icon-only button does, in a word or two: shown when the mouse rests on it, and read by screen readers.</summary>
    public static readonly AttachedProperty<string?> HintProperty = AvaloniaProperty.RegisterAttached<Control, string?>("Hint", typeof(Ui));

    /// <summary>When this turns true, the control is scrolled into view: for a part that opens below what was clicked.</summary>
    public static readonly AttachedProperty<bool> RevealProperty = AvaloniaProperty.RegisterAttached<Control, bool>("Reveal", typeof(Ui));

    /// <summary>
    /// The columns of a table, such as "32,*,*,72": given to the grid of its headings and to the grid of every row from one and the
    /// same resource, so that a heading cannot end up beside its column.
    /// </summary>
    public static readonly AttachedProperty<string?> ColumnsProperty = AvaloniaProperty.RegisterAttached<Grid, string?>("Columns", typeof(Ui));

    /// <summary>
    /// On a ScrollViewer: whenever this value changes, it goes back to its top. For a list that is searched or put in another
    /// order: what is found starts at its first row.
    /// </summary>
    public static readonly AttachedProperty<object?> StartOverProperty = AvaloniaProperty.RegisterAttached<ScrollViewer, object?>("StartOver", typeof(Ui));

    static Ui()
    {
        StartOverProperty.Changed.AddClassHandler<ScrollViewer>((viewer, _) => viewer.Offset = default);
        ColumnsProperty.Changed.AddClassHandler<Grid>((grid, e) => grid.ColumnDefinitions = ColumnDefinitions.Parse(e.NewValue as string ?? ""));
        RevealProperty.Changed.AddClassHandler<Control>((control, e) =>
        {
            // Only for what the person just opened, which holds the keyboard: a row of a long list that is drawn again as it
            // scrolls into view turns true as well, and must not pull the list towards itself.
            if (e.NewValue is true && control.IsKeyboardFocusWithin)
                Avalonia.Threading.Dispatcher.UIThread.Post(control.BringIntoView, Avalonia.Threading.DispatcherPriority.Loaded);
        });
        HintProperty.Changed.AddClassHandler<Control>((control, e) =>
        {
            ToolTip.SetTip(control, e.NewValue);
            AutomationProperties.SetName(control, e.NewValue as string);
        });
    }

    public static Geometry? GetIcon(Button button) => button.GetValue(IconProperty);
    public static void SetIcon(Button button, Geometry? value) => button.SetValue(IconProperty, value);
    public static object? GetStartOver(ScrollViewer viewer) => viewer.GetValue(StartOverProperty);
    public static void SetStartOver(ScrollViewer viewer, object? value) => viewer.SetValue(StartOverProperty, value);
    public static string? GetColumns(Grid grid) => grid.GetValue(ColumnsProperty);
    public static void SetColumns(Grid grid, string? value) => grid.SetValue(ColumnsProperty, value);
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
