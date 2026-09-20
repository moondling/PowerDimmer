using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using NHotkey;
using NHotkey.Wpf;
using PowerDimmer.Interop;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace PowerDimmer;

public partial class App : Application
{
    private readonly List<DimWindow> dimWindows = [];
    private readonly List<WindowShade> shades = [];
    private readonly List<HWND> pinnedHandles = [];

    private Settings settings = null!;
    private NotifyIconController? tray;
    private WinEventHook? foregroundHook;
    private WinEventHook? destroyHook;
    private HWND currentForeground;

    private void App_Startup(object sender, StartupEventArgs e)
    {
        settings = Settings.Load();
        settings.PropertyChanged += OnSettingChanged;

        currentForeground = Native.ForegroundWindow;

        tray = new NotifyIconController(settings);
        tray.ExitClicked += Shutdown;

        RegisterHotkeys();

        foregroundHook = WinEventHook.ForAllWindows(PInvoke.EVENT_SYSTEM_FOREGROUND, OnForegroundChanged);
        destroyHook = WinEventHook.ForAllWindows(PInvoke.EVENT_OBJECT_DESTROY, OnWindowDestroyed);

        // Monitors can be added, removed or rearranged while the app runs; the
        // dim layer is rebuilt to match instead of being fixed at startup.
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        settings.DimmingEnabled = settings.ActiveOnLaunch;
    }

    // --- Hotkeys -----------------------------------------------------------

    private void RegisterHotkeys()
    {
        Register("PowerDimmerHotkey", Key.D, ModifierKeys.Windows | ModifierKeys.Control | ModifierKeys.Alt,
            () => settings.DimmingEnabled = !settings.DimmingEnabled);

        Register("DimToggleHotkey", Key.D, ModifierKeys.Windows | ModifierKeys.Shift, TogglePinned);
        Register("ShadeToggleHotkey", Key.S, ModifierKeys.Windows | ModifierKeys.Alt, ToggleWindowShade);
        Register("CustomShadeHotkey", Key.A, ModifierKeys.Windows | ModifierKeys.Alt, StartAreaShade);
    }

    private static void Register(string name, Key key, ModifierKeys modifiers, Action action)
    {
        try
        {
            HotkeyManager.Current.AddOrReplace(name, key, modifiers, true, (_, e) =>
            {
                e.Handled = true;
                action();
            });
        }
        catch (HotkeyAlreadyRegisteredException)
        {
            // Another application owns this combination. Losing one shortcut is
            // not a reason to refuse to start.
        }
    }

    /// <summary>Pins or unpins the focused window so it stays undimmed.</summary>
    private void TogglePinned()
    {
        if (!settings.DimmingEnabled)
        {
            return;
        }

        var hwnd = Native.ForegroundWindow;
        if (!pinnedHandles.Remove(hwnd))
        {
            pinnedHandles.Add(hwnd);
        }

        UpdateDimming(currentForeground);
    }

    /// <summary>Shades or unshades the whole of the focused window.</summary>
    private void ToggleWindowShade()
    {
        if (!settings.WindowShadeEnabled)
        {
            return;
        }

        var hwnd = Native.ForegroundWindow;
        if (RemoveShadeFor(hwnd))
        {
            return;
        }

        AddShade(hwnd, null);
    }

    /// <summary>Opens the area picker over the focused window.</summary>
    private void StartAreaShade()
    {
        if (!settings.WindowShadeEnabled)
        {
            return;
        }

        var hwnd = Native.ForegroundWindow;
        if (RemoveShadeFor(hwnd))
        {
            return;
        }

        var tool = new CustomShadeTool(hwnd);
        tool.AreaSelected += (target, area) => AddShade(target, area);
        tool.Show();
    }

    // --- Shades ------------------------------------------------------------

    private void AddShade(HWND target, RECT? area)
    {
        if (target.IsNull)
        {
            return;
        }

        var shade = new WindowShade(target, area) { Opacity = settings.Opacity };
        shade.TargetClosed += RemoveShade;
        shades.Add(shade);
        shade.Show();
        shade.SyncToTarget();
    }

    private bool RemoveShadeFor(HWND target)
    {
        var existing = shades.FirstOrDefault(s => s.TargetHandle == target);
        if (existing is null)
        {
            return false;
        }

        RemoveShade(existing);
        return true;
    }

    private void RemoveShade(WindowShade shade)
    {
        shades.Remove(shade);
        shade.TargetClosed -= RemoveShade;
        shade.Close();
    }

    // --- Dimming -----------------------------------------------------------

    /// <summary>Creates one dim overlay per monitor and brings it into position.</summary>
    private void DimOn(HWND foreground)
    {
        DisposeDimWindows();

        foreach (var bounds in MonitorLayout.GetMonitorBounds())
        {
            var window = new DimWindow(bounds) { Opacity = settings.Opacity };
            window.Show();
            dimWindows.Add(window);
        }

        UpdateDimming(foreground);
    }

    private void DimOff()
    {
        DisposeDimWindows();
        ApplyTaskbarDimming();

        // Keeps the right window focused as the overlays disappear.
        Native.Focus(currentForeground);
    }

    private void DisposeDimWindows()
    {
        foreach (var window in dimWindows)
        {
            window.Close();
        }

        dimWindows.Clear();
    }

    /// <summary>
    /// Restacks everything: the focused window on top, pinned windows just below
    /// it, then the dim overlays, then everything else.
    /// </summary>
    private void UpdateDimming(HWND foreground)
    {
        if (dimWindows.Count == 0)
        {
            return;
        }

        Native.BringToTop(foreground);

        HWND? firstPinned = null;
        foreach (var pinned in pinnedHandles)
        {
            if (pinned == foreground)
            {
                continue; // pinned and focused, already on top
            }

            Native.PlaceAbove(pinned, foreground);
            firstPinned ??= pinned;
        }

        foreach (var window in dimWindows)
        {
            Native.PlaceAbove(window.Handle, firstPinned ?? foreground);
        }

        ApplyTaskbarDimming();

        // Shades sit directly above the windows they cover, so they survive the
        // restack without ever being made topmost.
        foreach (var shade in shades)
        {
            shade.SyncToTarget();
        }
    }

    /// <summary>
    /// Pushes the taskbar under the dim layer, or restores it. The old code only
    /// ever pushed it down, so turning the option off left the taskbar buried.
    /// </summary>
    private void ApplyTaskbarDimming()
    {
        var taskbar = Native.FindTaskbar();
        if (taskbar.IsNull)
        {
            return;
        }

        if (settings.DimTaskbar && settings.DimmingEnabled)
        {
            Native.SendToBottom(taskbar);
        }
        else
        {
            Native.PlaceAbove(taskbar, HWND.HWND_TOPMOST);
        }
    }

    // --- Events ------------------------------------------------------------

    private void OnForegroundChanged(uint eventType, HWND hwnd)
    {
        if (settings.DimmingEnabled && WindowInspector.IsStandardWindow(hwnd) && WindowInspector.HasNoVisibleOwner(hwnd))
        {
            currentForeground = hwnd;
            UpdateDimming(hwnd);
        }

        foreach (var shade in shades)
        {
            shade.SyncToTarget();
        }
    }

    private void OnWindowDestroyed(uint eventType, HWND hwnd)
    {
        pinnedHandles.Remove(hwnd);

        // Shades clean themselves up through their own per-target hook; this
        // catches any whose hook was installed before the target went away.
        if (shades.FirstOrDefault(s => s.TargetHandle == hwnd) is { } orphaned)
        {
            RemoveShade(orphaned);
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (settings.DimmingEnabled)
        {
            DimOn(currentForeground);
        }
    }

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Settings.Brightness):
                foreach (var window in dimWindows)
                {
                    window.Opacity = settings.Opacity;
                }

                foreach (var shade in shades)
                {
                    shade.Opacity = settings.Opacity;
                }

                break;

            case nameof(Settings.DimmingEnabled):
                if (settings.DimmingEnabled)
                {
                    DimOn(currentForeground);
                }
                else
                {
                    DimOff();
                }

                break;

            case nameof(Settings.DimTaskbar):
                ApplyTaskbarDimming();
                break;

            case nameof(Settings.WindowShadeEnabled) when !settings.WindowShadeEnabled:
                foreach (var shade in shades.ToList())
                {
                    RemoveShade(shade);
                }

                break;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

        foreach (var shade in shades.ToList())
        {
            RemoveShade(shade);
        }

        DisposeDimWindows();

        // Restore the taskbar directly rather than through the setting, so
        // quitting never rewrites the user's saved preference.
        var taskbar = Native.FindTaskbar();
        if (!taskbar.IsNull)
        {
            Native.PlaceAbove(taskbar, HWND.HWND_TOPMOST);
        }

        foregroundHook?.Dispose();
        destroyHook?.Dispose();
        tray?.Dispose();

        base.OnExit(e);
    }
}
