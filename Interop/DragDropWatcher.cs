using System.Windows.Threading;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace PowerDimmer.Interop;

/// <summary>
/// Notices when a drag-and-drop operation (files, text, links, images) is under
/// way anywhere on the desktop, and when it finishes.
/// </summary>
/// <remarks>
/// Explorer, browsers and nearly every other app drag through OLE's DoDragDrop,
/// which captures the mouse with the source thread's hidden OLE window for as
/// long as the drag lasts. A capture by that window class is what tells a drag
/// apart from an ordinary click, text selection or window move, all of which
/// also capture the mouse. The end of the drag is detected by polling for that
/// capture to go away, rather than trusting a capture-end event that a busy or
/// crashing source app might never deliver.
/// </remarks>
internal sealed class DragDropWatcher : IDisposable
{
    private const string OleDragWindowClass = "CLIPBRDWNDCLASS";

    private readonly WinEventHook captureHook;
    private readonly DispatcherTimer endPoll = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private HWND dragWindow;

    public DragDropWatcher()
    {
        endPoll.Tick += OnEndPoll;
        captureHook = WinEventHook.ForAllWindows(PInvoke.EVENT_SYSTEM_CAPTURESTART, OnCaptureStart);
    }

    /// <summary>Raised when a drag starts.</summary>
    public event Action? DragStarted;

    /// <summary>Raised when the drag is dropped or cancelled.</summary>
    public event Action? DragEnded;

    public bool IsDragging => !dragWindow.IsNull;

    private void OnCaptureStart(uint eventType, HWND hwnd)
    {
        if (IsDragging || Native.GetClassName(hwnd) != OleDragWindowClass)
        {
            return;
        }

        dragWindow = hwnd;
        endPoll.Start();
        DragStarted?.Invoke();
    }

    private void OnEndPoll(object? sender, EventArgs e)
    {
        if (Native.HasMouseCapture(dragWindow))
        {
            return;
        }

        endPoll.Stop();
        dragWindow = default;
        DragEnded?.Invoke();
    }

    public void Dispose()
    {
        endPoll.Stop();
        captureHook.Dispose();
    }
}
