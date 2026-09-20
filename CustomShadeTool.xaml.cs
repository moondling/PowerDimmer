using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using PowerDimmer.Interop;
using Windows.Win32.Foundation;

namespace PowerDimmer;

/// <summary>
/// A transparent overlay laid over one window, on which the user drags out the
/// region to shade.
/// </summary>
internal partial class CustomShadeTool : Window
{
    private readonly CustomShadeToolVM vm = new();
    private readonly HWND targetHandle;

    public CustomShadeTool(HWND targetHandle)
    {
        this.targetHandle = targetHandle;

        InitializeComponent();
        DataContext = vm;

        ShowInTaskbar = false;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Topmost = true;
    }

    /// <summary>Native handle, valid once the window has been shown.</summary>
    public HWND Handle { get; private set; }

    /// <summary>
    /// Raised with the chosen region, relative to the target window's top-left in
    /// physical pixels. Not raised if the user cancels.
    /// </summary>
    public event Action<HWND, RECT>? AreaSelected;

    protected override void OnSourceInitialized(EventArgs e)
    {
        Handle = (HWND)new WindowInteropHelper(this).EnsureHandle();

        Native.MakeLayered(Handle);

        if (!targetHandle.IsNull)
        {
            Native.Move(Handle, Native.GetFrameBounds(targetHandle));
        }

        base.OnSourceInitialized(e);
        Activate();
        Focus();
    }

    private void Canvas_MouseDown(object sender, MouseButtonEventArgs e)
    {
        vm.IsDragging = true;
        vm.DragStart = e.GetPosition(this);
        vm.UpdateRect(vm.DragStart);
        CaptureMouse();
        e.Handled = true;
    }

    private void Canvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (!vm.IsDragging)
        {
            return;
        }

        vm.UpdateRect(e.GetPosition(this));
        e.Handled = true;
    }

    private void Canvas_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!vm.IsDragging)
        {
            return;
        }

        vm.IsDragging = false;
        ReleaseMouseCapture();
        e.Handled = true;

        // A stray click is a cancel, not a zero-sized shade.
        if (vm.ShadeWidth < 2 || vm.ShadeHeight < 2)
        {
            Close();
            return;
        }

        // Mouse positions arrive in device-independent units. Everything that
        // places a shade works in physical pixels, so convert here rather than
        // letting the two coordinate systems drift apart on a scaled display.
        var dpi = VisualTreeHelper.GetDpi(this);
        var left = (int)Math.Round(vm.LeftPos * dpi.DpiScaleX);
        var top = (int)Math.Round(vm.TopPos * dpi.DpiScaleY);
        var width = (int)Math.Round(vm.ShadeWidth * dpi.DpiScaleX);
        var height = (int)Math.Round(vm.ShadeHeight * dpi.DpiScaleY);

        AreaSelected?.Invoke(targetHandle, new RECT(left, top, left + width, top + height));
        Close();
    }

    private void Cancel_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Close();
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);

        // Clicking away abandons the selection instead of leaving an invisible
        // overlay on top of the target window.
        if (!vm.IsDragging)
        {
            Close();
        }
    }
}
