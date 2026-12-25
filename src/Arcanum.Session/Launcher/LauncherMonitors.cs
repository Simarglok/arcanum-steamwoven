namespace Arcanum.Session.Launcher;

/// <summary>ARC-UI-5789: the monitor the player chose, stored so that it can be found again: a monitor has no stable number, so its
/// <see cref="Name"/> (empty where the system gives none) and its place (<see cref="X"/>, <see cref="Y"/>: its top left corner from the primary monitor's, in
/// units free of the scale factor) are kept with the <see cref="Number"/> it had. <see cref="System"/> is the system's choice.</summary>
public sealed record LauncherMonitor(int Number, string Name = "", int? X = null, int? Y = null)
{
    public const int SystemNumber = -1;
    public const int MaxNumber = 15;
    public const int MaxName = 128;
    /// <summary>The largest coordinate stored, far beyond any desktop.</summary>
    public const int MaxPlace = 1_000_000;
    public static readonly LauncherMonitor System = new(SystemNumber);

    public bool IsSystem => Number == SystemNumber;
    public bool Valid => IsSystem ? this == System
        : Number is >= 0 and <= MaxNumber && ValidName(Name) && (X is null) == (Y is null) && ValidPlace(X) && ValidPlace(Y);

    /// <summary>A name that can be stored; a longer one, or one with control characters, is cut (<see cref="LauncherScreenInfo.Create"/>).</summary>
    public static bool ValidName(string? name) => name is not null && name.Length <= MaxName && !name.Any(c => char.IsControl(c) || char.IsSurrogate(c));
    private static bool ValidPlace(int? value) => value is null or >= -MaxPlace and <= MaxPlace;
}

/// <summary>A rectangle of the desktop in the engine's window units (pixels).</summary>
public readonly record struct ScreenArea(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool Contains(ScreenArea other) => other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;
}

/// <summary>One attached monitor as the engine lists it: its number, its name (empty when unknown), its place from the primary monitor, free of the scale factor, and its
/// <paramref name="Usable"/> area (without the menu bar, the Dock or a task bar) in window units.</summary>
public sealed record LauncherScreenInfo(int Number, string Name, int X, int Y, ScreenArea Usable)
{
    /// <summary>A monitor whose top left corner is <paramref name="x"/>, <paramref name="y"/> window units from the primary monitor's: the engine
    /// counts places from the corner of all attached monitors together, so one more on the left would shift every other. macOS multiplies every place by the largest scale factor
    /// attached (<paramref name="desktopScale"/>), so a Retina screen coming or going would move all others; the division takes that out.</summary>
    public static LauncherScreenInfo Create(int number, string? name, int x, int y, double desktopScale, ScreenArea usable)
    {
        var scale = double.IsFinite(desktopScale) && desktopScale > 0 ? desktopScale : 1;
        var clean = new string((name ?? "").Where(c => !char.IsControl(c) && !char.IsSurrogate(c)).Take(LauncherMonitor.MaxName).ToArray()).Trim();
        return new(number, clean, Place(x / scale), Place(y / scale), usable);
    }

    private static int Place(double value) => (int)Math.Clamp(Math.Round(value), -LauncherMonitor.MaxPlace, LauncherMonitor.MaxPlace);

    /// <summary>What is stored when the player chooses this monitor.</summary>
    public LauncherMonitor Choice => new(Number, Name, X, Y);
}

/// <summary>A line of the launcher's monitor list.</summary>
public sealed record LauncherMonitorLine(string Text, LauncherMonitor Choice);

/// <summary>The launcher's monitor list: its lines (empty with fewer than two monitors attached: there is nothing to choose, so the row is
/// hidden and the stored choice stays) and the chosen line's index.</summary>
public sealed record LauncherMonitorList(IReadOnlyList<LauncherMonitorLine> Lines, int Chosen)
{
    public static readonly LauncherMonitorList Empty = new([], -1);
    public bool Shown => Lines.Count > 0;
}

/// <summary>ARC-UI-5789: which attached monitor is the stored one, the lines of the launcher's list and the place of the window on it. No engine
/// types, so the rule is tested on made-up screens.</summary>
public static class LauncherMonitors
{
    public const string SystemText = "The system's choice";

    /// <summary>The attached monitor that <paramref name="choice"/> means, or null: the system's choice, or a monitor that is not attached.
    /// <para>By name first, wherever the monitor stands now. Of several with the same name, the one at the stored place, else the one with the stored
    /// number, else the first. A choice without a name (the system gave none) is found by its place alone, since the numbers move
    /// up when a monitor is taken away; one without a place either (a file written by hand) by its number.</para></summary>
    public static LauncherScreenInfo? Find(LauncherMonitor choice, IReadOnlyList<LauncherScreenInfo> screens)
    {
        ArgumentNullException.ThrowIfNull(choice);
        ArgumentNullException.ThrowIfNull(screens);
        if (choice.IsSystem) return null;
        bool SamePlace(LauncherScreenInfo screen) => choice.X == screen.X && choice.Y == screen.Y;
        if (choice.Name.Length == 0)
            return choice.X is null ? screens.FirstOrDefault(screen => screen.Number == choice.Number) : screens.FirstOrDefault(SamePlace);
        var named = screens.Where(screen => string.Equals(screen.Name, choice.Name, StringComparison.Ordinal)).ToArray();
        return named.FirstOrDefault(SamePlace) ?? named.FirstOrDefault(screen => screen.Number == choice.Number) ?? named.FirstOrDefault();
    }

    /// <summary>The list: the system's choice, the attached monitors by name (with their number when two share it, "Monitor N" without a name)
    /// and, last, a stored monitor that is not attached, so that the list says what is stored.</summary>
    public static LauncherMonitorList List(LauncherMonitor choice, IReadOnlyList<LauncherScreenInfo> screens)
    {
        ArgumentNullException.ThrowIfNull(choice);
        ArgumentNullException.ThrowIfNull(screens);
        if (screens.Count < 2) return LauncherMonitorList.Empty;
        var lines = new List<LauncherMonitorLine> { new(SystemText, LauncherMonitor.System) };
        var found = Find(choice, screens);
        var chosen = 0;
        foreach (var screen in screens.Where(screen => screen.Choice.Valid))
        {
            if (screen == found) chosen = lines.Count;
            var shared = screens.Count(other => string.Equals(other.Name, screen.Name, StringComparison.Ordinal)) > 1;
            lines.Add(new(Text(screen.Name, screen.Number, shared), screen.Choice));
        }
        if (found is null && !choice.IsSystem)
        {
            chosen = lines.Count;
            lines.Add(new(Text(choice.Name, choice.Number, false) + " (not attached)", choice));
        }
        return new(lines.AsReadOnly(), chosen);
    }

    private static string Text(string name, int number, bool shared) => name.Length == 0 ? $"Monitor {number + 1}" : shared ? $"{name} ({number + 1})" : name;

    /// <summary>The place and size of the window's content on <paramref name="usable"/>: in the middle, made smaller where it does not fit with its
    /// frame (<paramref name="left"/>, <paramref name="top"/>, <paramref name="right"/> and <paramref name="bottom"/> units around the content).</summary>
    public static ScreenArea Place(ScreenArea usable, int width, int height, int left = 0, int top = 0, int right = 0, int bottom = 0)
    {
        var w = Math.Max(1, Math.Min(width, usable.Width - left - right));
        var h = Math.Max(1, Math.Min(height, usable.Height - top - bottom));
        return new(usable.X + left + Math.Max(0, (usable.Width - left - right - w) / 2), usable.Y + top + Math.Max(0, (usable.Height - top - bottom - h) / 2), w, h);
    }
}
