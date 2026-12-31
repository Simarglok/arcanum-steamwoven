namespace Arcanum.Simulation.Animation;

/// <summary>
/// The world drawing's mode differences (docs/world/rule-modes.md), read by the canvas at each submission. Each switch is named after the original's behaviour.
/// </summary>
public sealed record SceneRuleProfile
{
    private SceneRuleProfile() { }

    /// <summary>Stable profile name, the name of its rule mode.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// Ledger R6282-5 (ARC-RENDER-6355; doubtful behaviour, the owner's rule of 2026-12-27): the object draw 0x43B390 starts the source of a flat wading body 15 rows above its lower edge, as it must for an upright one, so of a body
    /// or a thing lying in water only the lowest 15 rows are drawn, at the top of its rectangle, and nothing of the rest. Steamwoven draws the whole body see-through.
    /// </summary>
    public bool FlatWadingShowsLowestRowsOnly { get; init; }

    /// <summary>
    /// Ledger R6816-1 (doubtful behaviour, the owner's rule of 2026-12-27): the sector load 0x4F7940 builds the light of a creature whose map data stores it switched off as of any other, and only the light's own off bit darkens it,
    /// so the ground is lit with nobody there. In Steamwoven a creature that is not there lights nothing.
    /// </summary>
    public bool SavedOffCreatureShines { get; init; }

    /// <summary>The original with every recorded fix; the default setting.</summary>
    public static readonly SceneRuleProfile Steamwoven = new() { Name = "steamwoven" };

    /// <summary>The retail 1.0.7.4 behaviour.</summary>
    public static readonly SceneRuleProfile Original = new() { Name = "original", FlatWadingShowsLowestRowsOnly = true, SavedOffCreatureShines = true };

    /// <summary>Both settings, default first.</summary>
    public static IReadOnlyList<SceneRuleProfile> All { get; } = [Steamwoven, Original];

    /// <summary>The setting with this name, or null when there is none.</summary>
    public static SceneRuleProfile? FromName(string? name) => All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
}
