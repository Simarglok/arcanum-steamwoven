using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The dark mode of the device as Godot tells it: on Windows, on macOS, and on Linux by the desktop portal.</summary>
internal sealed class SystemTheme : IDeviceTheme
{
    public bool Tells => DisplayServer.IsDarkModeSupported();
    public bool Dark => DisplayServer.IsDarkMode();
    public bool Focused => DisplayServer.WindowIsFocused();
    public void Watch(Action changed) => DisplayServer.SetSystemThemeChangeCallback(Callable.From(changed));
    public void StopWatching() => DisplayServer.SetSystemThemeChangeCallback(new Callable());
}
