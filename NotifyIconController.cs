using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using H.NotifyIcon;
using H.NotifyIcon.Core;

namespace PowerDimmer;

/// <summary>
/// The tray icon and its context menu.
/// </summary>
/// <remarks>
/// Built on H.NotifyIcon, a maintained WPF tray library, replacing
/// ModernNotifyIcon (last released in 2021) and its hand-painted dark theme. The
/// menu is now made of ordinary WPF controls, so it picks up the Fluent theme and
/// follows the system light/dark setting on its own.
/// </remarks>
internal sealed class NotifyIconController : IDisposable
{
    private readonly TaskbarIcon icon;

    public NotifyIconController(Settings settings)
    {
        icon = new TaskbarIcon
        {
            IconSource = LoadTrayIcon(),
            ContextMenu = BuildMenu(settings),
            MenuActivation = PopupActivationMode.RightClick,
            DataContext = settings,
            NoLeftClickDelay = true,
        };

        // A left click is the quickest way to switch dimming off and back on,
        // e.g. to look at something behind the focused window.
        icon.TrayLeftMouseUp += (_, _) => settings.DimmingEnabled = !settings.DimmingEnabled;

        UpdateToolTip(settings);
        settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Settings.DimmingEnabled))
            {
                UpdateToolTip(settings);
            }
        };

        icon.ForceCreate();
    }

    private void UpdateToolTip(Settings settings) =>
        icon.ToolTipText = settings.DimmingEnabled
            ? "PowerDimmer: on (click to turn off)"
            : "PowerDimmer: off (click to turn on)";

    /// <summary>Raised when the user picks Exit.</summary>
    public event Action? ExitClicked;

    private ContextMenu BuildMenu(Settings settings)
    {
        var menu = new ContextMenu { DataContext = settings };

        menu.Items.Add(Toggle("_Dimming active", nameof(Settings.DimmingEnabled), "Ctrl+Win+Z"));
        menu.Items.Add(Toggle("Dim _taskbar", nameof(Settings.DimTaskbar)));
        menu.Items.Add(Toggle("Keep app's other _windows undimmed", nameof(Settings.UndimSameAppWindows)));
        menu.Items.Add(Toggle("Undim while d_ragging", nameof(Settings.UndimWhileDragging)));
        menu.Items.Add(Toggle("Window _shades enabled", nameof(Settings.WindowShadeEnabled), "Win+Alt+S"));
        menu.Items.Add(Toggle("Active on _launch", nameof(Settings.ActiveOnLaunch)));
        menu.Items.Add(new Separator());
        menu.Items.Add(BrightnessItem());
        menu.Items.Add(new Separator());

        var exit = new MenuItem { Header = "E_xit" };
        exit.Click += (_, _) => ExitClicked?.Invoke();
        menu.Items.Add(exit);

        return menu;
    }

    private static MenuItem Toggle(string header, string property, string? gesture = null)
    {
        var item = new MenuItem
        {
            Header = header,
            IsCheckable = true,
            InputGestureText = gesture ?? string.Empty,
        };

        // Two-way binding keeps the check mark honest when a hotkey changes the
        // setting while the menu is open.
        item.SetBinding(MenuItem.IsCheckedProperty, new Binding(property)
        {
            Mode = BindingMode.TwoWay,
        });

        return item;
    }

    private static MenuItem BrightnessItem()
    {
        var label = new TextBlock
        {
            Text = "Brightness",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0),
        };

        var slider = new Slider
        {
            Minimum = 0,
            Maximum = 100,
            SmallChange = 5,
            LargeChange = 20,
            Width = 140,
            VerticalAlignment = VerticalAlignment.Center,
            IsSnapToTickEnabled = true,
            TickFrequency = 1,
        };
        slider.SetBinding(Slider.ValueProperty, new Binding(nameof(Settings.Brightness))
        {
            Mode = BindingMode.TwoWay,
        });

        var value = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
            MinWidth = 24,
            TextAlignment = TextAlignment.Right,
        };
        value.SetBinding(TextBlock.TextProperty, new Binding(nameof(Settings.Brightness)));

        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(label);
        panel.Children.Add(slider);
        panel.Children.Add(value);

        return new MenuItem
        {
            Header = panel,
            // Without this the menu closes on the first click of the slider.
            StaysOpenOnClick = true,
        };
    }

    /// <summary>
    /// Loads the application icon as a WPF image source, picking the largest
    /// frame so the tray can scale it down cleanly on high-DPI displays.
    /// </summary>
    private static ImageSource LoadTrayIcon()
    {
        var uri = new Uri("pack://application:,,,/appicon.ico", UriKind.Absolute);
        var decoder = BitmapDecoder.Create(
            uri, BitmapCreateOptions.DelayCreation, BitmapCacheOption.OnLoad);

        var best = decoder.Frames[0];
        foreach (var frame in decoder.Frames)
        {
            if (frame.PixelWidth > best.PixelWidth && frame.PixelWidth <= 256)
            {
                best = frame;
            }
        }

        return best;
    }

    public void Dispose() => icon.Dispose();
}
