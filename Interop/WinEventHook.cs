using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace PowerDimmer.Interop;

/// <summary>
/// An out-of-context WinEvent hook that owns its callback for exactly as long as
/// the hook is installed.
/// </summary>
/// <remarks>
/// The delegate lives in an instance field, so every hook keeps its own callback
/// alive and disposing one hook never disturbs another. The previous
/// implementation parked delegates in static GC handles, so opening a second
/// window shade overwrote the first handle and left Windows calling into a
/// callback that could be collected.
/// </remarks>
internal sealed class WinEventHook : IDisposable
{
    private readonly WINEVENTPROC callback; // must outlive the hook itself
    private readonly UnhookWinEventSafeHandle handle;

    internal delegate void EventHandler(uint eventType, HWND hwnd);

    private WinEventHook(uint eventMin, uint eventMax, uint processId, uint threadId, EventHandler handler)
    {
        callback = (_, eventType, hwnd, idObject, idChild, _, _) =>
        {
            // Only window-level events matter. Ignore child objects such as
            // carets, list items and scrollbars, which fire constantly.
            if (idObject != (int)OBJECT_IDENTIFIER.OBJID_WINDOW || idChild != (int)PInvoke.CHILDID_SELF)
            {
                return;
            }

            handler(eventType, hwnd);
        };

        handle = PInvoke.SetWinEventHook(
            eventMin, eventMax, null, callback, processId, threadId, PInvoke.WINEVENT_OUTOFCONTEXT);
    }

    /// <summary>Hooks a single event type across every process on the desktop.</summary>
    internal static WinEventHook ForAllWindows(uint eventType, EventHandler handler) =>
        new(eventType, eventType, 0, 0, handler);

    /// <summary>Hooks a range of event types across every process on the desktop.</summary>
    internal static WinEventHook ForAllWindows(uint eventMin, uint eventMax, EventHandler handler) =>
        new(eventMin, eventMax, 0, 0, handler);

    /// <summary>Hooks events raised by the thread that owns <paramref name="window"/>.</summary>
    internal static WinEventHook ForWindowThread(HWND window, uint eventMin, uint eventMax, EventHandler handler) =>
        new(eventMin, eventMax, Native.GetProcessId(window), Native.GetThreadId(window), handler);

    public void Dispose() => handle.Dispose();
}
