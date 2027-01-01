using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>Where the kit of the pad's interface lies, and which theme is in use. The one place that chooses the theme, for the game and for the launcher.</summary>
internal static class PadKitFiles
{
    /// <summary>The folder beside the resources of a package. Its files end in <see cref="Packed"/>, so that Godot packs them as they are and imports none (tools/local_dev/pad_kit.py).</summary>
    internal const string PackageFolder = "pad-kit", Packed = ".bin";

    private static readonly string? Named = System.Environment.GetEnvironmentVariable("ARC_PAD_THEME") is { Length: > 0 } named && PadThemes.All.Contains(named) ? named : null;

    /// <summary>Which theme the player's choice and the device ask for.</summary>
    internal static PadThemeMode Mode { get; set; } = new(new SystemTheme());

    /// <summary>The theme the pad's interface has now.</summary>
    /// <remarks><c>ARC_PAD_THEME</c> chooses another one for a picture or a test.</remarks>
    internal static string Theme => Named ?? Mode.Theme;

    /// <summary>The theme is another one: what draws in its accent without the kit draws again.</summary>
    internal static event Action? Changed;
    private static string _last = Theme;

    /// <summary>Once a frame: the theme follows the player's choice and the device.</summary>
    /// <returns>It is another one than before.</returns>
    internal static bool Follow(PadTheme chosen)
    {
        Mode.Follow(chosen);
        if (Theme == _last) return false;
        _last = Theme;
        Changed?.Invoke();
        return true;
    }

    // Another kit than the project's, for work on its parts and its style.
    private static readonly string? Own = System.Environment.GetEnvironmentVariable("ARC_PAD_KIT") is { Length: > 0 } folder ? folder : null;
    private static readonly string? Checkout = ViewerCheckout.Above(ProjectSettings.GlobalizePath("res://"));

    /// <summary>A file of the kit: the packaged copy first, then the one of the repository the client runs from; null when there is none. Any thread may ask.</summary>
    internal static byte[]? Read(string name)
    {
        try
        {
            if (Own is null)
            {
                using var access = Godot.FileAccess.Open($"res://{PackageFolder}/{name}{Packed}", Godot.FileAccess.ModeFlags.Read);
                if (access is not null) return access.GetLength() <= PadKit.MostBytes ? access.GetBuffer((long)access.GetLength()) : null;
            }
            if ((Own ?? (Checkout is null ? null : Path.Combine(Checkout, "assets", "pad-kit"))) is not { } folder) return null;
            var file = new FileInfo(Path.Combine(folder, name));
            return file is { Exists: true, Length: <= PadKit.MostBytes } ? File.ReadAllBytes(file.FullName) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
    }
}
