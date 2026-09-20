using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace PowerDimmer.Interop;

/// <summary>
/// Decides which top-level windows are "real" application windows worth dimming
/// around. The rules are ported from PowerToys FancyZones.
/// </summary>
internal static class WindowInspector
{
    private const string ApplicationFrameHost = "ApplicationFrameHost.exe";

    private static readonly string[] SystemClasses =
    [
        "SysListView32", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Progman",
    ];

    /// <summary>
    /// Resolves the executable behind a window, seeing through the UWP host
    /// process so packaged apps report their own executable.
    /// </summary>
    internal static string GetProcessPath(HWND window)
    {
        var pid = Native.GetProcessId(window);
        var path = Native.GetProcessPath(pid);

        if (!path.EndsWith(ApplicationFrameHost, StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }

        // A UWP app: the real process owns a child window with a different pid.
        var hostPid = pid;
        var realPid = pid;

        PInvoke.EnumChildWindows(window, (child, _) =>
        {
            var childPid = Native.GetProcessId(child);
            if (childPid == hostPid)
            {
                return true; // keep looking
            }

            realPid = childPid;
            return false; // found it, stop enumerating
        }, default);

        return realPid != pid ? Native.GetProcessPath(realPid) : path;
    }

    private static bool IsSystemWindow(HWND window, string className)
    {
        if (window == PInvoke.GetDesktopWindow() || window == PInvoke.GetShellWindow())
        {
            return true;
        }

        return Array.IndexOf(SystemClasses, className) >= 0;
    }

    /// <summary>
    /// True when the window has no owner that would keep it visually attached to
    /// another window. Dialogs and tool palettes are skipped this way.
    /// </summary>
    internal static bool HasNoVisibleOwner(HWND window)
    {
        var owner = PInvoke.GetWindow(window, GET_WINDOW_CMD.GW_OWNER);
        if (owner.IsNull)
        {
            return true; // no owner at all
        }

        if (!Native.IsVisible(owner))
        {
            return true; // owner is invisible
        }

        if (!PInvoke.GetWindowRect(owner, out var rect))
        {
            return false; // could not measure it, treat as owned and filter out
        }

        // A zero-sized owner in either dimension does not count as visible.
        return rect.top == rect.bottom || rect.left == rect.right;
    }

    /// <summary>True for ordinary, user-facing application windows.</summary>
    internal static bool IsStandardWindow(HWND window)
    {
        if (window.IsNull)
        {
            return false;
        }

        if (PInvoke.GetAncestor(window, GET_ANCESTOR_FLAGS.GA_ROOT) != window || !Native.IsVisible(window))
        {
            return false;
        }

        var style = Native.GetStyle(window);
        var exStyle = Native.GetExStyle(window);

        // A popup is only interesting if it has a frame or min/max buttons.
        if (style.HasFlag(WINDOW_STYLE.WS_POPUP) &&
            !style.HasFlag(WINDOW_STYLE.WS_THICKFRAME) &&
            !style.HasFlag(WINDOW_STYLE.WS_MINIMIZEBOX) &&
            !style.HasFlag(WINDOW_STYLE.WS_MAXIMIZEBOX))
        {
            return false;
        }

        if (style.HasFlag(WINDOW_STYLE.WS_CHILD) ||
            style.HasFlag(WINDOW_STYLE.WS_DISABLED) ||
            exStyle.HasFlag(WINDOW_EX_STYLE.WS_EX_TOOLWINDOW) ||
            exStyle.HasFlag(WINDOW_EX_STYLE.WS_EX_NOACTIVATE))
        {
            return false;
        }

        var className = Native.GetClassName(window);
        if (IsSystemWindow(window, className))
        {
            return false;
        }

        // Windows Search renders as a normal window but behaves like shell UI.
        if (className == "Windows.UI.Core.CoreWindow" &&
            GetProcessPath(window).EndsWith("SearchUI.exe", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return true;
    }
}
