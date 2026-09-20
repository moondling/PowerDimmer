using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;

namespace PowerDimmer.Interop;

/// <summary>
/// Enumerates physical monitor bounds. This replaces the WinForms
/// Screen.AllScreens call that was the last reason the app referenced Windows
/// Forms at all.
/// </summary>
internal static class MonitorLayout
{
    /// <summary>
    /// Full bounds, not work areas, of every attached monitor, in physical pixels.
    /// </summary>
    internal static unsafe IReadOnlyList<RECT> GetMonitorBounds()
    {
        var bounds = new List<RECT>();

        // The callback only runs for the duration of this call, so a local is safe.
        MONITORENUMPROC callback = (monitor, _, _, _) =>
        {
            var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
            if (PInvoke.GetMonitorInfo(monitor, ref info))
            {
                bounds.Add(info.rcMonitor);
            }

            return true; // continue enumeration
        };

        PInvoke.EnumDisplayMonitors(default, (RECT?)null, callback, default);
        GC.KeepAlive(callback);

        return bounds;
    }
}
