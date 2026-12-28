namespace Arcanum.Simulation.Skills;

/// <summary>The mode differences of sneaking (docs/world/rule-modes.md), read by the session at each concealment. Each switch is named after the original's behaviour.</summary>
public sealed record StealthRuleProfile
{
    private StealthRuleProfile() { }

    /// <summary>Stable profile name, the name of its rule mode.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// Ledger ST1, R6478-3 (doubtful behaviour, the owner's rule of 2026-12-27): the concealment 0x45EE90 returns before it writes the flags when the critter's body has no crouch ART (animation 5), so a dog,
    /// an automaton or a hero in the shape of an animal never sneaks, and nothing says so. Steamwoven conceals it all the same: sneaking is a matter of skill, not of a picture.
    /// </summary>
    public bool MissingCrouchArtPreventsConcealment { get; init; }

    /// <summary>The original with every recorded fix; the default setting.</summary>
    public static readonly StealthRuleProfile Steamwoven = new() { Name = "steamwoven" };

    /// <summary>The retail 1.0.7.4 behaviour.</summary>
    public static readonly StealthRuleProfile Original = new() { Name = "original", MissingCrouchArtPreventsConcealment = true };

    /// <summary>Both settings, default first.</summary>
    public static IReadOnlyList<StealthRuleProfile> All { get; } = [Steamwoven, Original];

    /// <summary>The setting with this name, or null when there is none.</summary>
    public static StealthRuleProfile? FromName(string? name) => All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
}
