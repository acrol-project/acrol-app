using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace Acrol.App.Design;

/// <summary>
/// A sound drawn along its length. The part that plays lies between two handles to drag, and is drawn as it will sound: lower where
/// it fades. Each fade has a handle of its own, a corner at the top. A click in the part that plays asks to listen from there.
/// Times are in seconds. Its look is in Controls/Timeline.axaml.
/// </summary>
/// <remarks>Only for the mouse: give the same four values a <see cref="StepBox"/> each, for the keyboard.</remarks>
public sealed class Timeline : TemplatedControl
{
    /// <summary>The part that plays is never dragged shorter than this.</summary>
    public const double Shortest = 0.5;

    private const double Reach = 9, GripWidth = 8, GripHeight = 32, Inset = 4, Corner = 12, Slack = 5;
    private static readonly Cursor Sideways = new(StandardCursorType.SizeWestEast), Pointing = new(StandardCursorType.Hand);

    public static readonly StyledProperty<IReadOnlyList<float>?> PeaksProperty = AvaloniaProperty.Register<Timeline, IReadOnlyList<float>?>(nameof(Peaks));
    public static readonly StyledProperty<double> LengthProperty = AvaloniaProperty.Register<Timeline, double>(nameof(Length));
    public static readonly StyledProperty<double> StartProperty = AvaloniaProperty.Register<Timeline, double>(nameof(Start), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<double> EndProperty = AvaloniaProperty.Register<Timeline, double>(nameof(End), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<double> FadeInProperty = AvaloniaProperty.Register<Timeline, double>(nameof(FadeIn), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<double> FadeOutProperty = AvaloniaProperty.Register<Timeline, double>(nameof(FadeOut), defaultBindingMode: BindingMode.TwoWay);
    public static readonly StyledProperty<double> PositionProperty = AvaloniaProperty.Register<Timeline, double>(nameof(Position), double.NaN);
    public static readonly StyledProperty<double> ViewStartProperty = AvaloniaProperty.Register<Timeline, double>(nameof(ViewStart));
    public static readonly StyledProperty<double> ViewEndProperty = AvaloniaProperty.Register<Timeline, double>(nameof(ViewEnd));
    public static readonly StyledProperty<ICommand?> SeekCommandProperty = AvaloniaProperty.Register<Timeline, ICommand?>(nameof(SeekCommand));
    public static readonly StyledProperty<IBrush?> RestBrushProperty = AvaloniaProperty.Register<Timeline, IBrush?>(nameof(RestBrush));

    private enum Grip { None, Start, End, FadeIn, FadeOut }
    private Grip _held;
    private double _offset;
    private float _loudest;

    static Timeline()
    {
        AffectsRender<Timeline>(PeaksProperty, LengthProperty, StartProperty, EndProperty, FadeInProperty, FadeOutProperty, PositionProperty, ViewStartProperty, ViewEndProperty,
            RestBrushProperty, BackgroundProperty, ForegroundProperty, BorderBrushProperty, CornerRadiusProperty);
    }

    /// <summary>The highest level of each moment of the sound, from 0 to 1, evenly spread over its length.</summary>
    public IReadOnlyList<float>? Peaks { get => GetValue(PeaksProperty); set => SetValue(PeaksProperty, value); }

    /// <summary>How long the whole sound is.</summary>
    public double Length { get => GetValue(LengthProperty); set => SetValue(LengthProperty, value); }

    public double Start { get => GetValue(StartProperty); set => SetValue(StartProperty, value); }
    public double End { get => GetValue(EndProperty); set => SetValue(EndProperty, value); }
    public double FadeIn { get => GetValue(FadeInProperty); set => SetValue(FadeInProperty, value); }
    public double FadeOut { get => GetValue(FadeOutProperty); set => SetValue(FadeOutProperty, value); }

    /// <summary>Where the sound is playing. Not a number when it is not.</summary>
    public double Position { get => GetValue(PositionProperty); set => SetValue(PositionProperty, value); }

    /// <summary>The stretch of the sound that is shown. With both at 0, all of it.</summary>
    public double ViewStart { get => GetValue(ViewStartProperty); set => SetValue(ViewStartProperty, value); }
    public double ViewEnd { get => GetValue(ViewEndProperty); set => SetValue(ViewEndProperty, value); }

    /// <summary>Asked with a time when the part that plays is clicked.</summary>
    public ICommand? SeekCommand { get => GetValue(SeekCommandProperty); set => SetValue(SeekCommandProperty, value); }

    /// <summary>The colour of the sound that is left out.</summary>
    public IBrush? RestBrush { get => GetValue(RestBrushProperty); set => SetValue(RestBrushProperty, value); }

    /// <summary>A sound to show where there is none: two notes with a pause before, between and after them.</summary>
    public static IReadOnlyList<float> Sample { get; } =
        [.. Enumerable.Range(0, 1200).Select(i => i is < 90 or > 1080 or (> 520 and < 600) ? 0.004f : (float)(0.45 + 0.4 * Math.Sin(i / 7.0) * Math.Sin(i / 61.0)) * Math.Min(1, (1080 - i) / 260f))];

    private (double From, double Span) View => ViewEnd > ViewStart ? (ViewStart, ViewEnd - ViewStart) : (0, Length);
    private double X(double time) => (time - View.From) / View.Span * Bounds.Width;
    private double TimeAt(double x) => View.From + View.Span * Math.Clamp(x / Math.Max(1, Bounds.Width), 0, 1);
    private Slopes Fades => new(Start, End, FadeIn, FadeOut);

    private readonly record struct Slopes(double Start, double End, double FadeIn, double FadeOut)
    {
        public double Level(double at)
        {
            double level = 1;
            if (FadeIn > 0) level = Math.Min(level, (at - Start) / FadeIn);
            if (FadeOut > 0) level = Math.Min(level, (End - at) / FadeOut);
            return Math.Clamp(level, 0, 1);
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PeaksProperty) _loudest = Peaks is { Count: > 0 } peaks ? peaks.Max() : 0;
    }

    public override void Render(DrawingContext context)
    {
        Size size = Bounds.Size;
        var all = new RoundedRect(new Rect(size), CornerRadius);
        context.DrawRectangle(Background, null, all);
        (double from, double span) = View;
        if (Peaks is not { Count: > 0 } peaks || Length <= 0 || span <= 0 || size.Width < 1 || _loudest <= 0) return;
        using DrawingContext.PushedState clip = context.PushClip(all);

        // The sound: one thin bar per pixel, as high as its loudest moment there.
        double perSecond = peaks.Count / Length, middle = size.Height / 2, most = middle - Inset;
        Slopes fades = Fades;
        for (int x = 0; x < size.Width; x++)
        {
            double left = from + span * x / size.Width, right = from + span * (x + 1) / size.Width, at = (left + right) / 2;
            int first = Math.Clamp((int)(left * perSecond), 0, peaks.Count - 1), after = Math.Clamp((int)Math.Ceiling(right * perSecond), first + 1, peaks.Count);
            float peak = 0;
            for (int i = first; i < after; i++) peak = Math.Max(peak, peaks[i]);
            bool plays = at >= Start && at < End;
            double half = Math.Max(0.5, peak / _loudest * most * (plays ? fades.Level(at) : 1));
            context.FillRectangle((plays ? Foreground : RestBrush) ?? Brushes.Gray, new Rect(x, middle - half, 1, 2 * half));
        }

        if (BorderBrush is not { } line) return;
        // The fades, as the slopes they are.
        var thin = new Pen(line, 1);
        if (FadeIn > 0)
        {
            context.DrawLine(thin, new Point(X(Start), middle), new Point(X(Start + FadeIn), middle - most));
            context.DrawLine(thin, new Point(X(Start), middle), new Point(X(Start + FadeIn), middle + most));
        }
        if (FadeOut > 0)
        {
            context.DrawLine(thin, new Point(X(End - FadeOut), middle - most), new Point(X(End), middle));
            context.DrawLine(thin, new Point(X(End - FadeOut), middle + most), new Point(X(End), middle));
        }

        // The two handles, each with its grip on the side of what plays.
        var thick = new Pen(line, 2);
        foreach ((double time, double side) in ((double, double)[])[(Start, 0), (End, -GripWidth)])
        {
            double x = Math.Clamp(X(time), 1, size.Width - 1);
            if (X(time) < -1 || X(time) > size.Width + 1) continue;
            context.DrawLine(thick, new Point(x, 0), new Point(x, size.Height));
            context.DrawRectangle(line, null, new RoundedRect(new Rect(x + side, middle - GripHeight / 2, GripWidth, GripHeight), 2));
        }

        // The handles of the fades: a corner at the top, where each fade meets the full sound. With no fade it sits in the corner
        // of the part that plays, to be pulled out of it.
        var edge = new Pen(Background, 1);
        foreach ((double x, double to) in ((double, double)[])[(X(Start + FadeIn), Corner), (X(End - FadeOut), -Corner)])
        {
            if (x < -Corner || x > size.Width + Corner) continue;
            var corner = new StreamGeometry();
            using (StreamGeometryContext shape = corner.Open())
            {
                shape.BeginFigure(new Point(x, 0), isFilled: true);
                shape.LineTo(new Point(x + to, 0));
                shape.LineTo(new Point(x, Corner));
                shape.EndFigure(isClosed: true);
            }
            context.DrawGeometry(line, edge, corner);
        }

        if (double.IsFinite(Position) && X(Position) is >= 0 and var head && head <= size.Width)
            context.DrawLine(new Pen(line, 1), new Point(head, 0), new Point(head, size.Height));
    }

    /// <summary>What is under the mouse: a fade's corner at the top first, then the line of the start or the end.</summary>
    private Grip Near(Point at)
    {
        double fadeIn = X(Start + FadeIn), fadeOut = X(End - FadeOut);
        bool top = at.Y <= Corner + Slack, onIn = top && at.X >= fadeIn - Slack && at.X <= fadeIn + Corner + Slack, onOut = top && at.X >= fadeOut - Corner - Slack && at.X <= fadeOut + Slack;
        // Where the two corners touch, the nearer one; each lies on its own side of where they meet.
        if (onIn && onOut) return Math.Abs(at.X - (fadeIn + Corner / 2)) <= Math.Abs(at.X - (fadeOut - Corner / 2)) ? Grip.FadeIn : Grip.FadeOut;
        if (onIn) return Grip.FadeIn;
        if (onOut) return Grip.FadeOut;
        double start = Math.Abs(at.X - X(Start)), end = Math.Abs(at.X - X(End));
        // Where the two are on top of each other, the side the mouse is on decides.
        return Math.Min(start, end) > Reach ? Grip.None : start < end || (start == end && at.X < X(Start)) ? Grip.Start : Grip.End;
    }

    /// <summary>Where the thing that is held lies, for the mouse to keep the place it took it by.</summary>
    private double Held(Grip grip) => grip switch { Grip.Start => X(Start), Grip.End => X(End), Grip.FadeIn => X(Start + FadeIn), Grip.FadeOut => X(End - FadeOut), _ => 0 };

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Length <= 0) return;
        Point at = e.GetPosition(this);
        _held = Near(at);
        if (_held != Grip.None)
        {
            _offset = at.X - Held(_held);
            e.Pointer.Capture(this);
        }
        else if (TimeAt(at.X) is var time && time >= Start && time < End && SeekCommand?.CanExecute(time) == true) SeekCommand.Execute(time);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Point at = e.GetPosition(this);
        if (_held == Grip.None)
        {
            Grip near = Near(at);
            double under = TimeAt(at.X);
            Cursor = near != Grip.None ? Sideways : under >= Start && under < End && SeekCommand != null ? Pointing : null;
            string? name = near switch { Grip.Start => "Start", Grip.End => "End", Grip.FadeIn => "Fade in", Grip.FadeOut => "Fade out", _ => null };
            if (!Equals(ToolTip.GetTip(this), name)) ToolTip.SetTip(this, name);
            return;
        }
        double time = Math.Round(TimeAt(at.X - _offset), 2), room = Math.Max(0, End - Start);
        if (_held == Grip.Start) SetCurrentValue(StartProperty, Math.Clamp(time, 0, Math.Max(0, End - Shortest)));
        else if (_held == Grip.End) SetCurrentValue(EndProperty, Math.Clamp(time, Math.Min(Length, Start + Shortest), Length));
        else if (_held == Grip.FadeIn) SetCurrentValue(FadeInProperty, Math.Round(Math.Clamp(time - Start, 0, Math.Max(0, room - FadeOut)), 2));
        else SetCurrentValue(FadeOutProperty, Math.Round(Math.Clamp(End - time, 0, Math.Max(0, room - FadeIn)), 2));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_held == Grip.None) return;
        _held = Grip.None;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _held = Grip.None;
    }
}

/// <summary>
/// A value to type, with a step down at its left and a step up at its right. What is typed is handed over on Enter or on leaving the
/// box; the box then shows the value again as its owner has it. Its look is in Controls/StepBox.axaml.
/// </summary>
public sealed class StepBox : TemplatedControl
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<StepBox, string?>(nameof(Text));
    public static readonly StyledProperty<ICommand?> CommitCommandProperty = AvaloniaProperty.Register<StepBox, ICommand?>(nameof(CommitCommand));
    public static readonly StyledProperty<ICommand?> LessCommandProperty = AvaloniaProperty.Register<StepBox, ICommand?>(nameof(LessCommand));
    public static readonly StyledProperty<ICommand?> MoreCommandProperty = AvaloniaProperty.Register<StepBox, ICommand?>(nameof(MoreCommand));
    public static readonly StyledProperty<string?> LessHintProperty = AvaloniaProperty.Register<StepBox, string?>(nameof(LessHint));
    public static readonly StyledProperty<string?> MoreHintProperty = AvaloniaProperty.Register<StepBox, string?>(nameof(MoreHint));
    public static readonly StyledProperty<string?> LabelProperty = AvaloniaProperty.Register<StepBox, string?>(nameof(Label));

    private TextBox? _box;

    /// <summary>The value as its owner has it.</summary>
    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    /// <summary>Given what was typed. It may take it, correct it or leave things as they are.</summary>
    public ICommand? CommitCommand { get => GetValue(CommitCommandProperty); set => SetValue(CommitCommandProperty, value); }

    public ICommand? LessCommand { get => GetValue(LessCommandProperty); set => SetValue(LessCommandProperty, value); }
    public ICommand? MoreCommand { get => GetValue(MoreCommandProperty); set => SetValue(MoreCommandProperty, value); }

    /// <summary>What the two buttons do, in a word or two.</summary>
    public string? LessHint { get => GetValue(LessHintProperty); set => SetValue(LessHintProperty, value); }
    public string? MoreHint { get => GetValue(MoreHintProperty); set => SetValue(MoreHintProperty, value); }

    /// <summary>What the value is, for screen readers.</summary>
    public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        _box = e.NameScope.Find<TextBox>("PART_Box");
        if (_box == null) return;
        _box.Text = Text;
        _box.LostFocus += (_, _) => Commit();
        _box.KeyDown += (_, key) =>
        {
            if (key.Key == Key.Enter) { Commit(); key.Handled = true; }
            else if (key.Key == Key.Escape) _box.Text = Text;
        };
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty && _box != null) _box.Text = Text;
    }

    /// <summary>Hands over what was typed, if it is not what is already there.</summary>
    public void Commit()
    {
        if (_box == null) return;
        if (_box.Text != Text && CommitCommand?.CanExecute(_box.Text) == true) CommitCommand.Execute(_box.Text);
        _box.Text = Text;
    }
}
