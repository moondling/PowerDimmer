using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;

namespace PowerDimmer;

/// <summary>
/// User settings, persisted as JSON under %APPDATA%\PowerDimmer.
/// </summary>
/// <remarks>
/// This replaces Config.Net, which built its settings object with a runtime
/// dynamic proxy. Plain properties plus a source-generated serializer mean no
/// reflection emit at startup, and settings now live in the user profile instead
/// of the working directory, so the app no longer needs a writable install
/// folder.
/// </remarks>
// Public so WPF data binding in the tray menu can reflect over it.
public sealed class Settings : INotifyPropertyChanged
{
    private static readonly string Directory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PowerDimmer");

    private static readonly string FilePath = Path.Combine(Directory, "settings.json");

    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };

    private bool activeOnLaunch = true;
    private bool dimTaskbar = true;
    private bool windowShadeEnabled = true;
    private bool undimSameAppWindows = true;
    private bool undimWhileDragging = true;
    private int brightness = 50;
    private bool dimmingEnabled;

    public Settings()
    {
        // Dragging the brightness slider fires a change per pixel, so writes are
        // coalesced instead of hitting the disk on every tick.
        saveTimer.Tick += (_, _) =>
        {
            saveTimer.Stop();
            Save();
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Whether dimming turns itself on when the app starts.</summary>
    [JsonPropertyName("activeOnLaunch")]
    public bool ActiveOnLaunch
    {
        get => activeOnLaunch;
        set => Set(ref activeOnLaunch, value);
    }

    /// <summary>Whether the taskbar is pushed behind the dim layer.</summary>
    [JsonPropertyName("dimTaskbar")]
    public bool DimTaskbar
    {
        get => dimTaskbar;
        set => Set(ref dimTaskbar, value);
    }

    /// <summary>
    /// Whether the focused app's other windows (dialogs, tool windows, a render
    /// frame buffer) stay undimmed along with it.
    /// </summary>
    [JsonPropertyName("undimSameAppWindows")]
    public bool UndimSameAppWindows
    {
        get => undimSameAppWindows;
        set => Set(ref undimSameAppWindows, value);
    }

    /// <summary>
    /// Whether the dim layer gets out of the way while something is being
    /// dragged, so the window it is dropped on can be seen.
    /// </summary>
    [JsonPropertyName("undimWhileDragging")]
    public bool UndimWhileDragging
    {
        get => undimWhileDragging;
        set => Set(ref undimWhileDragging, value);
    }

    /// <summary>Whether the window and area shade hotkeys do anything.</summary>
    [JsonPropertyName("windowShadeEnabled")]
    public bool WindowShadeEnabled
    {
        get => windowShadeEnabled;
        set => Set(ref windowShadeEnabled, value);
    }

    /// <summary>Dim strength from 0 (invisible) to 100 (opaque).</summary>
    [JsonPropertyName("brightness")]
    public int Brightness
    {
        get => brightness;
        set => Set(ref brightness, Math.Clamp(value, 0, 100));
    }

    /// <summary>
    /// Whether dimming is on right now. Runtime state, deliberately not saved:
    /// <see cref="ActiveOnLaunch"/> decides the value at startup.
    /// </summary>
    [JsonIgnore]
    public bool DimmingEnabled
    {
        get => dimmingEnabled;
        set => Set(ref dimmingEnabled, value);
    }

    /// <summary>Opacity for the dim and shade layers, derived from brightness.</summary>
    [JsonIgnore]
    public double Opacity => 1 - (Brightness / 100.0);

    /// <summary>Reads settings from disk, falling back to defaults on any problem.</summary>
    public static Settings Load()
    {
        var path = FilePath;

        // Older builds kept settings.json beside the executable.
        if (!File.Exists(path) && File.Exists("settings.json"))
        {
            path = "settings.json";
        }

        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                Settings? loaded;
                try
                {
                    loaded = JsonSerializer.Deserialize(json, SettingsJsonContext.Default.Settings);
                }
                catch (JsonException)
                {
                    // Config.Net, used by older builds, wrote every value as a
                    // string ("false", "40"), which the typed reader rejects.
                    loaded = LoadLegacy(json);
                }

                if (loaded is not null)
                {
                    return loaded;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Unreadable or corrupt settings should never stop the app starting.
        }

        return new Settings();
    }

    /// <summary>
    /// Reads a settings file where values may be strings, as Config.Net wrote
    /// them. Unknown or unreadable values keep their defaults.
    /// </summary>
    private static Settings LoadLegacy(string json)
    {
        var settings = new Settings();
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        static string? Raw(JsonElement root, string name) =>
            root.TryGetProperty(name, out var value)
                ? value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText()
                : null;

        if (bool.TryParse(Raw(root, "activeOnLaunch"), out var activeOnLaunch))
        {
            settings.activeOnLaunch = activeOnLaunch;
        }

        if (bool.TryParse(Raw(root, "dimTaskbar"), out var dimTaskbar))
        {
            settings.dimTaskbar = dimTaskbar;
        }

        if (bool.TryParse(Raw(root, "windowShadeEnabled"), out var windowShadeEnabled))
        {
            settings.windowShadeEnabled = windowShadeEnabled;
        }

        if (bool.TryParse(Raw(root, "undimSameAppWindows"), out var undimSameAppWindows))
        {
            settings.undimSameAppWindows = undimSameAppWindows;
        }

        if (bool.TryParse(Raw(root, "undimWhileDragging"), out var undimWhileDragging))
        {
            settings.undimWhileDragging = undimWhileDragging;
        }

        if (int.TryParse(Raw(root, "brightness"), out var brightness))
        {
            settings.brightness = Math.Clamp(brightness, 0, 100);
        }

        return settings;
    }

    /// <summary>Writes settings to disk immediately.</summary>
    public void Save()
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, SettingsJsonContext.Default.Settings));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A failed save is not worth interrupting the user over.
        }
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

        if (name == nameof(Brightness))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Opacity)));
        }

        if (name != nameof(DimmingEnabled))
        {
            saveTimer.Stop();
            saveTimer.Start();
        }
    }
}

[JsonSerializable(typeof(Settings))]
[JsonSourceGenerationOptions(WriteIndented = true)]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;
