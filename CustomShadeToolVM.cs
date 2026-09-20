using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;

namespace PowerDimmer;

/// <summary>
/// Tracks the rubber-band rectangle drawn by <see cref="CustomShadeTool"/>.
/// </summary>
// Public so WPF data binding can reflect over it: binding to a non-public
// source type can fail silently.
public class CustomShadeToolVM : INotifyPropertyChanged
{
    private double leftPos;
    private double topPos;
    private double shadeWidth;
    private double shadeHeight;

    public event PropertyChangedEventHandler? PropertyChanged;

    public double LeftPos
    {
        get => leftPos;
        private set => Set(ref leftPos, value);
    }

    public double TopPos
    {
        get => topPos;
        private set => Set(ref topPos, value);
    }

    public double ShadeWidth
    {
        get => shadeWidth;
        private set => Set(ref shadeWidth, value);
    }

    public double ShadeHeight
    {
        get => shadeHeight;
        private set => Set(ref shadeHeight, value);
    }

    /// <summary>True while the user is dragging out a selection.</summary>
    public bool IsDragging { get; set; }

    /// <summary>Where the current drag started, in device-independent units.</summary>
    public Point DragStart { get; set; }

    /// <summary>
    /// Updates the rectangle for a drag that has reached <paramref name="current"/>.
    /// Normalising the corners is what lets the user drag in any direction; the
    /// previous version produced a negative size when dragging up or left, and
    /// the rectangle simply vanished.
    /// </summary>
    public void UpdateRect(Point current)
    {
        LeftPos = Math.Min(DragStart.X, current.X);
        TopPos = Math.Min(DragStart.Y, current.Y);
        ShadeWidth = Math.Abs(current.X - DragStart.X);
        ShadeHeight = Math.Abs(current.Y - DragStart.Y);
    }

    /// <summary>Clears the rectangle.</summary>
    public void Reset()
    {
        LeftPos = 0;
        TopPos = 0;
        ShadeWidth = 0;
        ShadeHeight = 0;
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
