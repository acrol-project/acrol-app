using System.Runtime.CompilerServices;
using Acrol.App.Making;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Acrol.App.ViewModels;

/// <summary>
/// Where a picture sits in its square: its size, its place, mirrored, turned, and what is behind it. The logo has one, and the icon
/// of the radio wheel another.
/// </summary>
/// <param name="canPlace">Whether there is a picture to place.</param>
/// <param name="changed">Makes the picture again.</param>
public sealed partial class PicturePlacement(Func<bool> canPlace, Action changed) : ObservableObject
{
    public Placement Value { get; private set; } = Placement.Centred;

    /// <summary>Whether the controls are open. They are closed until the pen is pressed.</summary>
    [ObservableProperty] private bool _isEditing;

    private void Place(Placement place, [CallerMemberName] string? property = null)
    {
        if (place == Value || !canPlace()) return;
        Value = place;
        OnPropertyChanged(property);
        OnPropertyChanged(nameof(IsPlaced));
        changed();
    }

    /// <summary>How large the picture is: 1 fills the square. With <see cref="SameScale"/> off, this is its width only.</summary>
    public double ScaleX
    {
        get => Value.ScaleX;
        set
        {
            Place(SameScale ? Value with { ScaleX = value, ScaleY = value } : Value with { ScaleX = value });
            OnPropertyChanged(nameof(ScaleY));
        }
    }

    public double ScaleY { get => Value.ScaleY; set => Place(Value with { ScaleY = value }); }

    /// <summary>Width and height change together, so that the picture keeps its shape.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScaleText))]
    private bool _sameScale = true;

    partial void OnSameScaleChanged(bool value)
    {
        if (value) Place(Value with { ScaleY = Value.ScaleX }, nameof(ScaleY));
    }

    public string ScaleText => SameScale ? "Size" : "Width";

    public double OffsetX { get => Value.OffsetX; set => Place(Value with { OffsetX = value }); }
    public double OffsetY { get => Value.OffsetY; set => Place(Value with { OffsetY = value }); }
    public bool FlipX { get => Value.FlipX; set => Place(Value with { FlipX = value }); }
    public bool FlipY { get => Value.FlipY; set => Place(Value with { FlipY = value }); }

    public static IReadOnlyList<string> Backdrops { get; } = ["Automatic", "Black", "White"];
    public int Backdrop { get => (int)Value.Backdrop; set => Place(Value with { Backdrop = (Backdrop)Math.Clamp(value, 0, 2) }); }

    /// <summary>Turned to the right by this many whole degrees, from -180 to 180.</summary>
    public double Angle { get => Value.Angle; set => Place(Value with { Angle = Math.Clamp(Math.Round(value), -180, 180) }); }

    [RelayCommand]
    private void TurnLeft() => Angle = Quarter(-90);

    [RelayCommand]
    private void TurnRight() => Angle = Quarter(90);

    /// <summary>A quarter turn further, coming round at half a turn.</summary>
    private double Quarter(double by) => (Value.Angle + by) switch { > 180 and var a => a - 360, <= -180 and var a => a + 360, var a => a };

    /// <summary>Whether the picture is anywhere else than in the middle, as it is, filling the square.</summary>
    public bool IsPlaced => Value != Placement.Centred;

    [RelayCommand]
    private void Reset()
    {
        SameScale = true;
        Place(Placement.Centred, "");
        OnPropertyChanged("");      // every slider and switch goes back
    }

    /// <summary>Back to the middle without making anything: for a new picture, which its owner makes itself.</summary>
    internal void Start()
    {
        Value = Placement.Centred;
        SameScale = true;
        OnPropertyChanged("");
    }
}
