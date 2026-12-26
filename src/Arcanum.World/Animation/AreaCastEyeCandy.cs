using Arcanum.Data.Magic;
using Arcanum.Simulation.Magic;

namespace Arcanum.World;

/// <summary>ARC-DEV-4420: the timing of a casting goal's eye candy (goal 27, 0x429F00), for the viewer and the headless quest kit: its parts and the clips that time the release and the end.</summary>
public static class AreaCastEyeCandy
{
    public static EyeCandyParts Parts(SpellEyeCandyFlags flags) =>
        new((flags & SpellEyeCandyFlags.Foreground) != 0, (flags & SpellEyeCandyFlags.Background) != 0, (flags & SpellEyeCandyFlags.Underlay) != 0);

    // The timing part (0x431340): the underlay, else the foreground, else the background; the background animates beside a foreground. The pace is the rate of the part the play built last
    // (0x4315B0): the underlay, else the background, else the foreground.
    /// <summary>The timing, background and pace clips of a cast entry's parts; <paramref name="clip"/> reads one part's ART (null when it does not read).</summary>
    public static (EyeCandyClip? Timing, EyeCandyClip? Background, EyeCandyClip? Pace) Clips(uint art, EyeCandyParts parts, Func<uint, EyeCandyVariant, EyeCandyClip?> clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        var timing = parts.Underlay ? clip(art, EyeCandyVariant.Underlay)
            : parts.Foreground ? clip(art, EyeCandyVariant.Foreground)
            : parts.Background ? clip(art, EyeCandyVariant.Background) : null;
        var back = parts.Background ? clip(art, EyeCandyVariant.Background) : null;
        var background = parts.AnimatesBackground && parts.AnimatesForeground ? back : null;
        return (timing, background, parts.Underlay ? timing : back ?? timing);
    }
}
