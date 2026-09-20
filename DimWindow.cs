using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using PowerDimmer.Interop;
using Windows.Win32.Foundation;

namespace PowerDimmer;

/// <summary>
/// A full-screen black overlay covering one monitor. It is layered,
/// click-through and never activates, so it dims without getting in the way.
/// </summary>
internal class DimWindow : Window
{
    private RECT bounds;

    public DimWindow(RECT monitorBounds)
    {
        bounds = monitorBounds;

        ShowInTaskbar = false;
        AllowsTransparency = true;
        Background = Brushes.Black;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = false;
        Topmost = false;
    }

    /// <summary>Native handle, valid once the window has been shown.</summary>
    public HWND Handle { get; private set; }

    /// <summary>
    /// Moves the overlay onto a new monitor rectangle, used when the display
    /// arrangement changes.
    /// </summary>
    public void SetBounds(RECT monitorBounds)
    {
        bounds = monitorBounds;
        if (!Handle.IsNull)
        {
            Native.Move(Handle, bounds);
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        Handle = (HWND)new WindowInteropHelper(this).EnsureHandle();

        Native.MakeOverlay(Handle);

        // Positioned in physical pixels rather than WPF units: the app is
        // per-monitor DPI aware, so device-independent coordinates would land in
        // the wrong place on a secondary monitor with a different scale factor.
        Native.Move(Handle, bounds);

        base.OnSourceInitialized(e);
    }
}
