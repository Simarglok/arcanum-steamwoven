using Arcanum.World;

namespace Arcanum.Presentation.Display;

/// <summary>
/// The look a start begins with and whether the game may switch it. HD Off in the launcher is final: the run shows the Original look and no HD pack is read. A developer's environment
/// (<c>ARC_VISUAL_PROFILE</c>, <c>ARC_HD_PACK</c>) names the look for its run and keeps the switch. (ARC-UI-6534)
/// </summary>
/// <param name="FromEnvironment">The environment named the look, not the launcher.</param>
public readonly record struct HdStart(VisualProfile Profile, bool SwitchOffered, bool FromEnvironment)
{
    /// <summary>The start for the launcher's HD value, the profile the environment names (<c>hd</c>, <c>legacy</c> or none) and its pack folder; null when that profile is another word.</summary>
    public static HdStart? Choose(bool launcherHd, string? environmentProfile, string? environmentPack) => (environmentProfile ?? "").Trim().ToLowerInvariant() switch
    {
        "legacy" => new(VisualProfile.Legacy, true, true),
        "hd" => new(VisualProfile.Hd, true, true),
        "" when !string.IsNullOrWhiteSpace(environmentPack) => new(VisualProfile.Hd, true, true),
        "" => new(launcherHd ? VisualProfile.Hd : VisualProfile.Legacy, launcherHd, false),
        _ => null,
    };
}
