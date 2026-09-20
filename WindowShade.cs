using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using PowerDimmer.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace PowerDimmer;

/// <summary>
/// A black overlay pinned to one target window. It covers either the whole
/// window or a fixed rectangle within it, and follows the window as it moves,
/// resizes, hides or closes.
/// </summary>
internal class WindowShade : Window
{
    private readonly RECT? localArea;
    private WinEventHook? targetHook;

    /// <param name="targetHandle">The window to cover.</param>
    /// <param name="area">
    /// Region to cover, relative to the target's top-left in physical pixels.
    /// Null covers the whole window.
    /// </param>
    public WindowShade(HWND targetHandle, RECT? area = null)
    {
        TargetHandle = targetHandle;
        localArea = area;

        ShowInTaskbar = false;
        AllowsTransparency = true;
        Background = Brushes.Black;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Focusable = false;
        Topmost = false;
    }

    /// <summary>The window this shade is attached to.</summary>
    public HWND TargetHandle { get; }

    /// <summary>Native handle of the shade itself, valid once shown.</summary>
    public HWND Handle { get; private set; }

    /// <summary>Raised when the target window goes away and the shade should be dropped.</summary>
    public event Action<WindowShade>? TargetClosed;

    /// <summary>
    /// Re-reads the target's position and moves the shade to match, then parks
    /// the shade directly above the target in the z-order.
    /// </summary>
    public void SyncToTarget()
    {
        if (Handle.IsNull || TargetHandle.IsNull)
        {
            return;
        }

        if (!Native.IsVisible(TargetHandle) || Native.IsMinimized(TargetHandle))
        {
            Native.Hide(Handle);
            return;
        }

        var target = Native.GetFrameBounds(TargetHandle);
        var rect = localArea is { } local
            ? new RECT(
                target.left + local.left,
                target.top + local.top,
                target.left + local.left + local.Width,
                target.top + local.top + local.Height)
            : target;

        Native.Move(Handle, rect);
        Native.ShowNoActivate(Handle);

        // Sitting immediately above the target is what keeps the shade visible
        // without making it topmost. The old code flipped the shade to topmost
        // and back after a 500 ms sleep on a background thread, which raced with
        // every other z-order change and could leave it stuck above everything.
        Native.PlaceAbove(Handle, TargetHandle);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        Handle = (HWND)new WindowInteropHelper(this).EnsureHandle();

        Native.MakeOverlay(Handle);

        if (!TargetHandle.IsNull)
        {
            // Each shade owns its hook, so several shades can coexist.
            targetHook = WinEventHook.ForWindowThread(
                TargetHandle,
                PInvoke.EVENT_OBJECT_DESTROY,
                PInvoke.EVENT_OBJECT_LOCATIONCHANGE,
                OnTargetEvent);
        }

        SyncToTarget();

        base.OnSourceInitialized(e);
    }

    private void OnTargetEvent(uint eventType, HWND hwnd)
    {
        if (hwnd != TargetHandle)
        {
            return;
        }

        if (Dispatcher.CheckAccess())
        {
            Handle();
        }
        else
        {
            Dispatcher.BeginInvoke(Handle);
        }

        void Handle()
        {
            if (eventType == PInvoke.EVENT_OBJECT_DESTROY)
            {
                TargetClosed?.Invoke(this);
                return;
            }

            SyncToTarget();
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);

        if (!e.Cancel)
        {
            targetHook?.Dispose();
            targetHook = null;
        }
    }
}
