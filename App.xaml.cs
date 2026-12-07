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
    private DragDropWatcher? dragWatcher;
    private HWND currentForeground;

    // True while the overlays are hidden for a drag in progress.
    private bool suspendedForDrag;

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

        dragWatcher = new DragDropWatcher();
        dragWatcher.DragStarted += OnDragStarted;
        dragWatcher.DragEnded += OnDragEnded;

        // Monitors can be added, removed or rearranged while the app runs; the
        // dim layer is rebuilt to match instead of being fixed at startup.
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        // The work area changes when the taskbar is moved, resized or auto-hidden.
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        settings.DimmingEnabled = settings.ActiveOnLaunch;
    }

    // --- Hotkeys -----------------------------------------------------------

    private void RegisterHotkeys()
    {
        Register("QuickToggleHotkey", Key.Z, ModifierKeys.Windows | ModifierKeys.Control,
            () => settings.DimmingEnabled = !settings.DimmingEnabled);

        // The original, harder-to-reach toggle, kept for muscle memory.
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

        // When the taskbar should stay bright, cover only each monitor's work
        // area. The taskbar then can't end up beneath an overlay (which used to
        // happen after Alt-Tab), and an overlay no longer looks like a
        // full-screen app to Windows, which reacts by lowering the taskbar.
        foreach (var bounds in MonitorLayout.GetMonitorBounds(workArea: !settings.DimTaskbar))
        {
            var window = new DimWindow(bounds) { Opacity = settings.Opacity };
            window.Show();
            dimWindows.Add(window);

            // Rebuilt mid-drag (e.g. a monitor change): stay out of the way
            // until the drop like the overlays being replaced did.
            if (suspendedForDrag)
            {
                Native.Hide(window.Handle);
            }
        }

        UpdateDimming(foreground);
    }

    private void DimOff()
    {
        DisposeDimWindows();
        if (settings.DimTaskbar)
        {
            RestoreTaskbar();
        }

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
    /// Restacks everything: the focused window on top, then the focused app's
    /// other windows and pinned windows, then the dim overlays, then everything else.
    /// </summary>
    private void UpdateDimming(HWND foreground)
    {
        if (dimWindows.Count == 0)
        {
            return;
        }

        Native.BringToTop(foreground);

        var undimmed = new List<HWND>();
        if (settings.UndimSameAppWindows)
        {
            undimmed.AddRange(WindowInspector.GetSameProcessWindows(foreground));
        }

        foreach (var pinned in pinnedHandles)
        {
            if (pinned != foreground && !undimmed.Contains(pinned))
            {
                undimmed.Add(pinned);
            }
        }

        // Always-on-top windows already sit above the overlays. Stacking a
        // window under one would make that window always-on-top as well, and an
        // always-on-top overlay can cover the taskbar, so they are skipped.
        HWND? lowest = WindowInspector.IsTopmost(foreground) ? null : foreground;
        foreach (var hwnd in undimmed)
        {
            if (WindowInspector.IsTopmost(hwnd))
            {
                continue;
            }

            // SetWindowPos puts the window directly *below* the one given
            Native.PlaceAbove(hwnd, lowest ?? HWND.HWND_TOP);
            lowest = hwnd;
        }

        // Owned windows (e.g. 3ds Max's Render Setup) can't go below their
        // owner, so Windows may have moved the owner down instead of doing what
        // was asked. Put the overlays under whichever undimmed window really
        // ended up lowest, so none of them is left under the dim layer.
        undimmed.Add(foreground);
        lowest = WindowInspector.FindLowest(undimmed);

        foreach (var window in dimWindows)
        {
            // With no undimmed normal window, the overlays go on top of the
            // normal windows, just under the always-on-top ones.
            Native.PlaceAbove(window.Handle, lowest ?? HWND.HWND_NOTOPMOST);
        }

        ApplyTaskbarDimming();

        // Shades sit directly above the windows they cover, so they survive the
        // restack without ever being made topmost.
        foreach (var shade in shades)
        {
            shade.SyncToTarget();
        }
    }

    /// <summary>Pushes the taskbar under the dim layer when it should be dimmed.</summary>
    /// <remarks>
    /// When it shouldn't, nothing is done here: the overlays leave the taskbar
    /// area uncovered. Forcing the taskbar always-on-top on every focus change
    /// would put it over full-screen games and videos, which Windows lowers it for.
    /// </remarks>
    private void ApplyTaskbarDimming()
    {
        var taskbar = Native.FindTaskbar();
        // During a drag the taskbar stays reachable, so hovering a taskbar
        // button can bring up the window to drop on.
        if (!taskbar.IsNull && settings.DimTaskbar && settings.DimmingEnabled && !suspendedForDrag)
        {
            Native.SendToBottom(taskbar);
        }
    }

    /// <summary>
    /// Puts the taskbar back in the always-on-top band, after dimming it pushed
    /// it to the bottom (which also dropped its always-on-top state).
    /// </summary>
    private static void RestoreTaskbar()
    {
        var taskbar = Native.FindTaskbar();
        if (!taskbar.IsNull)
        {
            Native.PlaceAbove(taskbar, HWND.HWND_TOPMOST);
        }
    }

    // --- Events ------------------------------------------------------------

    private void OnForegroundChanged(uint eventType, HWND hwnd)
    {
        // A dialog or tool window counts as its owning app being focused
        if (settings.DimmingEnabled && WindowInspector.GetDimmingTarget(hwnd, settings.UndimSameAppWindows) is not null)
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

    /// <summary>
    /// Hides the overlays while something is dragged, so the window it will be
    /// dropped on is visible. Drops already pass through the click-through
    /// overlays; the problem was only being unable to see the target.
    /// </summary>
    private void OnDragStarted()
    {
        if (!settings.UndimWhileDragging || dimWindows.Count == 0)
        {
            return;
        }

        suspendedForDrag = true;

        // Hidden natively rather than through WPF, so nothing is activated
        // and the drag source keeps focus.
        foreach (var window in dimWindows)
        {
            Native.Hide(window.Handle);
        }

        if (settings.DimTaskbar)
        {
            RestoreTaskbar();
        }
    }

    private void OnDragEnded()
    {
        if (!suspendedForDrag)
        {
            return;
        }

        suspendedForDrag = false;

        // Dimming may have been switched off during the drag, which closed
        // the overlays; then there is nothing to bring back.
        if (!settings.DimmingEnabled || dimWindows.Count == 0)
        {
            return;
        }

        foreach (var window in dimWindows)
        {
            Native.ShowNoActivate(window.Handle);
        }

        UpdateDimming(currentForeground);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (settings.DimmingEnabled)
        {
            DimOn(currentForeground);
        }
    }

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.Desktop && settings.DimmingEnabled && !settings.DimTaskbar)
        {
            Dispatcher.BeginInvoke(() => DimOn(currentForeground));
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
                if (!settings.DimTaskbar)
                {
                    RestoreTaskbar();
                }

                // The overlays cover the whole monitor or just its work area
                // depending on this setting, so rebuild them.
                if (settings.DimmingEnabled)
                {
                    DimOn(currentForeground);
                }

                break;

            case nameof(Settings.UndimSameAppWindows) when settings.DimmingEnabled:
                UpdateDimming(currentForeground);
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
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;

        foreach (var shade in shades.ToList())
        {
            RemoveShade(shade);
        }

        DisposeDimWindows();

        // Restore the taskbar directly rather than through the setting, so
        // quitting never rewrites the user's saved preference.
        if (settings.DimTaskbar)
        {
            RestoreTaskbar();
        }

        foregroundHook?.Dispose();
        destroyHook?.Dispose();
        dragWatcher?.Dispose();
        tray?.Dispose();

        base.OnExit(e);
    }
}
