using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Acrol.App.Design;

// The components of the design system that are more than a style. Each has its look in a file of the same name.

/// <summary>A state in one word, with its icon: "In the game", "Draft".</summary>
public sealed class Badge : TemplatedControl
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<Badge, string?>(nameof(Text));
    public static readonly StyledProperty<Tone> ToneProperty = AvaloniaProperty.Register<Badge, Tone>(nameof(Tone));
    public static readonly StyledProperty<Geometry?> IconProperty = AvaloniaProperty.Register<Badge, Geometry?>(nameof(Icon));

    public Badge() => Ui.Show(this, PseudoClasses, Tone);

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public Tone Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }

    /// <summary>Its tone gives it one. Set this only for another.</summary>
    public Geometry? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ToneProperty) Ui.Show(this, PseudoClasses, Tone);
    }
}

/// <summary>Something to know on this page, in one line, with at most two things to do about it as its content.</summary>
public sealed class InfoBar : ContentControl
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<InfoBar, string?>(nameof(Text));
    public static readonly StyledProperty<Tone> ToneProperty = AvaloniaProperty.Register<InfoBar, Tone>(nameof(Tone), Tone.Info);
    public static readonly StyledProperty<Geometry?> IconProperty = AvaloniaProperty.Register<InfoBar, Geometry?>(nameof(Icon));
    public static readonly StyledProperty<bool> CanCloseProperty = AvaloniaProperty.Register<InfoBar, bool>(nameof(CanClose));

    public InfoBar() => Ui.Show(this, PseudoClasses, Tone);

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public Tone Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }
    public Geometry? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }

    /// <summary>Whether it has a cross that hides it.</summary>
    public bool CanClose { get => GetValue(CanCloseProperty); set => SetValue(CanCloseProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ToneProperty) Ui.Show(this, PseudoClasses, Tone);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (e.NameScope.Find<Button>("PART_Close") is { } close) close.Click += (_, _) => IsVisible = false;
    }
}

/// <summary>The top of every page: where you are, the way back, and what the page lets you do (its content).</summary>
public sealed class PageHeader : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<PageHeader, string?>(nameof(Title));
    public static readonly StyledProperty<string?> TrailProperty = AvaloniaProperty.Register<PageHeader, string?>(nameof(Trail));
    public static readonly StyledProperty<ICommand?> BackCommandProperty = AvaloniaProperty.Register<PageHeader, ICommand?>(nameof(BackCommand));
    public static readonly StyledProperty<string?> NoteProperty = AvaloniaProperty.Register<PageHeader, string?>(nameof(Note));

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>The name of the page this one was opened from. With it, the header shows the way back.</summary>
    public string? Trail { get => GetValue(TrailProperty); set => SetValue(TrailProperty, value); }
    public ICommand? BackCommand { get => GetValue(BackCommandProperty); set => SetValue(BackCommandProperty, value); }

    /// <summary>A quiet word next to the title, for what a mark cannot say: why something was not saved.</summary>
    public string? Note { get => GetValue(NoteProperty); set => SetValue(NoteProperty, value); }

    public static readonly StyledProperty<object?> AsideProperty = AvaloniaProperty.Register<PageHeader, object?>(nameof(Aside));

    /// <summary>A small mark right after the title, such as a <see cref="SaveMark"/>.</summary>
    public object? Aside { get => GetValue(AsideProperty); set => SetValue(AsideProperty, value); }
}

/// <summary>
/// Whether what is on the screen is saved, as a floppy disk: plain and green when saved, with a pen and amber when not, with arrows
/// while it is being saved, red when it could not be. Its <see cref="Hint"/> says it in words, on hover and to screen readers.
/// </summary>
public sealed class SaveMark : TemplatedControl
{
    public static readonly StyledProperty<SaveState> StateProperty = AvaloniaProperty.Register<SaveMark, SaveState>(nameof(State));
    public static readonly StyledProperty<string?> HintProperty = AvaloniaProperty.Register<SaveMark, string?>(nameof(Hint));

    public SaveMark() => Show();

    public SaveState State { get => GetValue(StateProperty); set => SetValue(StateProperty, value); }
    public string? Hint { get => GetValue(HintProperty); set => SetValue(HintProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == StateProperty || change.Property == HintProperty) Show();
    }

    private void Show()
    {
        foreach (SaveState state in Enum.GetValues<SaveState>()) PseudoClasses.Set(":" + state.ToString().ToLowerInvariant(), state == State);
        string? hint = string.IsNullOrEmpty(Hint) ? null : Hint;
        ToolTip.SetTip(this, hint);
        Avalonia.Automation.AutomationProperties.SetName(this, hint);
    }
}

/// <summary>Something to fill in (its content), with its name above and a hint or what is wrong below.</summary>
public sealed class Field : ContentControl
{
    public static readonly StyledProperty<string?> LabelProperty = AvaloniaProperty.Register<Field, string?>(nameof(Label));
    public static readonly StyledProperty<string?> HintProperty = AvaloniaProperty.Register<Field, string?>(nameof(Hint));
    public static readonly StyledProperty<string?> ErrorProperty = AvaloniaProperty.Register<Field, string?>(nameof(Error));
    public static readonly StyledProperty<bool> IsRequiredProperty = AvaloniaProperty.Register<Field, bool>(nameof(IsRequired));
    public static readonly StyledProperty<string?> HelpProperty = AvaloniaProperty.Register<Field, string?>(nameof(Help));

    public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    /// <summary>Whether it cannot be left empty. Says so next to the label. A field without it is optional.</summary>
    public bool IsRequired { get => GetValue(IsRequiredProperty); set => SetValue(IsRequiredProperty, value); }

    /// <summary>What it is used for and how to write it. Behind a question mark next to the label.</summary>
    public string? Help { get => GetValue(HelpProperty); set => SetValue(HelpProperty, value); }
    public string? Hint { get => GetValue(HintProperty); set => SetValue(HintProperty, value); }

    /// <summary>Shown in place of the hint.</summary>
    public string? Error { get => GetValue(ErrorProperty); set => SetValue(ErrorProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ErrorProperty) PseudoClasses.Set(":error", !string.IsNullOrEmpty(Error));
        if (change.Property == LabelProperty || change.Property == IsRequiredProperty || change.Property == HelpProperty) Describe();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Describe();
    }

    /// <summary>Gives the thing to fill in the label as its name, for screen readers, with whether it is required and what it is for.</summary>
    private void Describe()
    {
        if (Content is not Control control || Label == null) return;
        Avalonia.Automation.AutomationProperties.SetName(control, IsRequired ? Label + ", required" : Label);
        if (Help != null) Avalonia.Automation.AutomationProperties.SetHelpText(control, Help);
    }
}

/// <summary>
/// The heading of a column that a table can be put in order by. A click runs its command; the table says back in
/// <see cref="Direction"/> which way it is sorted, and the heading shows an arrow.
/// </summary>
public sealed class SortHeader : Button
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<SortHeader, string?>(nameof(Text));
    public static readonly StyledProperty<SortDirection> DirectionProperty = AvaloniaProperty.Register<SortHeader, SortDirection>(nameof(Direction));
    public static readonly StyledProperty<string> UpTextProperty = AvaloniaProperty.Register<SortHeader, string>(nameof(UpText), "A to Z");
    public static readonly StyledProperty<string> DownTextProperty = AvaloniaProperty.Register<SortHeader, string>(nameof(DownText), "Z to A");

    public SortHeader() => Show();

    protected override Type StyleKeyOverride => typeof(SortHeader);

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public SortDirection Direction { get => GetValue(DirectionProperty); set => SetValue(DirectionProperty, value); }

    /// <summary>What rising and falling mean for this column, in words: "A to Z", "shortest first".</summary>
    public string UpText { get => GetValue(UpTextProperty); set => SetValue(UpTextProperty, value); }
    public string DownText { get => GetValue(DownTextProperty); set => SetValue(DownTextProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty || change.Property == DirectionProperty || change.Property == UpTextProperty || change.Property == DownTextProperty) Show();
    }

    private void Show()
    {
        PseudoClasses.Set(":up", Direction == SortDirection.Up);
        PseudoClasses.Set(":down", Direction == SortDirection.Down);
        // The arrow alone would say nothing to a screen reader, nor what a click does next.
        Avalonia.Automation.AutomationProperties.SetName(this, Direction switch
        {
            SortDirection.Up => $"{Text}, sorted {UpText}",
            SortDirection.Down => $"{Text}, sorted {DownText}",
            _ => $"{Text}, not sorted"
        });
        ToolTip.SetTip(this, Direction switch
        {
            SortDirection.Up => $"Sorted {UpText}. Click for {DownText}.",
            SortDirection.Down => $"Sorted {DownText}. Click for the order they were added in.",
            _ => $"Sort {UpText}"
        });
    }
}

/// <summary>A small question mark that says what something is for: when pointed at, and on a click or Enter.</summary>
public sealed class HelpTip : Button
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<HelpTip, string?>(nameof(Text));
    public static readonly StyledProperty<string?> AboutProperty = AvaloniaProperty.Register<HelpTip, string?>(nameof(About));

    protected override Type StyleKeyOverride => typeof(HelpTip);

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    /// <summary>The name of what it explains. Screen readers call the button "About" with this name.</summary>
    public string? About { get => GetValue(AboutProperty); set => SetValue(AboutProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != TextProperty && change.Property != AboutProperty) return;
        Avalonia.Automation.AutomationProperties.SetName(this, About == null ? "Help" : "About " + About);
        Avalonia.Automation.AutomationProperties.SetHelpText(this, Text ?? "");
        ToolTip.SetTip(this, Text);
        Flyout = Text == null ? null : new Flyout { Content = new TextBlock { Text = Text, TextWrapping = TextWrapping.Wrap, MaxWidth = 280 } };
    }
}

/// <summary>What a list shows while it has nothing: what belongs here, and the button that starts it (its content).</summary>
public sealed class EmptyState : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<EmptyState, string?>(nameof(Title));
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<EmptyState, string?>(nameof(Text));
    public static readonly StyledProperty<Geometry?> IconProperty = AvaloniaProperty.Register<EmptyState, Geometry?>(nameof(Icon));

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public Geometry? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
}

public enum SectionMark { None, Done, Problem }

/// <summary>One part of what is being edited, in the list at its left: its name, how much is in it, and whether it is fine.</summary>
public sealed class SectionItem : Button
{
    public static readonly StyledProperty<string?> LabelProperty = AvaloniaProperty.Register<SectionItem, string?>(nameof(Label));
    public static readonly StyledProperty<string?> CountProperty = AvaloniaProperty.Register<SectionItem, string?>(nameof(Count));
    public static readonly StyledProperty<SectionMark> MarkProperty = AvaloniaProperty.Register<SectionItem, SectionMark>(nameof(Mark));
    public static readonly StyledProperty<bool> IsCurrentProperty = AvaloniaProperty.Register<SectionItem, bool>(nameof(IsCurrent));

    protected override Type StyleKeyOverride => typeof(SectionItem);

    public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
    public string? Count { get => GetValue(CountProperty); set => SetValue(CountProperty, value); }
    public SectionMark Mark { get => GetValue(MarkProperty); set => SetValue(MarkProperty, value); }
    public bool IsCurrent { get => GetValue(IsCurrentProperty); set => SetValue(IsCurrentProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsCurrentProperty) PseudoClasses.Set(":current", IsCurrent);
        if (change.Property == MarkProperty)
        {
            PseudoClasses.Set(":done", Mark == SectionMark.Done);
            PseudoClasses.Set(":problem", Mark == SectionMark.Problem);
        }
        if (change.Property == LabelProperty) Avalonia.Automation.AutomationProperties.SetName(this, Label);
    }
}

/// <summary>Where files can be dropped. Says so in a line; lights up while something is dragged over the window.</summary>
public sealed class DropZone : TemplatedControl
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<DropZone, string?>(nameof(Text));
    public static readonly StyledProperty<bool> IsActiveProperty = AvaloniaProperty.Register<DropZone, bool>(nameof(IsActive));

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public bool IsActive { get => GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsActiveProperty) PseudoClasses.Set(":active", IsActive);
    }
}
