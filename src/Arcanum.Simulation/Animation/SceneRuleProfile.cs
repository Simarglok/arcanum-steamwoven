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
    /// Ledger R6237-3 (an idea of the original nobody can reach, the owner's rule of 2026-12-30): lamps, fires and carried lights cast shadows of the critters near them only with <c>shadows=1</c> in <c>arcanum.cfg</c>, which is 0 and which no
    /// window of the game offers. So each critter has the one round shadow. Steamwoven has the shadows of the lights as well.
    /// </summary>
    public bool LightsCastNoShadows { get; init; }

    /// <summary>
    /// Ledger R6237-6 (doubtful behaviour, the owner's rule of 2026-12-27): the shadow builder 0x4D9B20 makes none for a concealed critter but leaves the one it had, so a critter that hides after it was drawn keeps its last shadow. Steamwoven takes it
    /// away.
    /// </summary>
    public bool ConcealedCritterKeepsShadow { get; init; }

    /// <summary>
    /// Ledger R7036-1 (ARC-RENDER-7036; doubtful behaviour, the owner's rule of 2026-12-27): the blitter 0x505EB0 takes a shadow off the ground as a fixed amount, down to black, so on dark ground it is a black spot. In Steamwoven a shadow
    /// takes a part of what the ground shows, the same at every hour.
    /// </summary>
    public bool ShadowTakesFixedAmount { get; init; }

    /// <summary>The original with every recorded fix; the default setting.</summary>
    public static readonly SceneRuleProfile Steamwoven = new() { Name = "steamwoven" };

    /// <summary>The retail 1.0.7.4 behaviour.</summary>
    public static readonly SceneRuleProfile Original = new() { Name = "original", FlatWadingShowsLowestRowsOnly = true, LightsCastNoShadows = true, ConcealedCritterKeepsShadow = true, ShadowTakesFixedAmount = true };

    /// <summary>Both settings, default first.</summary>
    public static IReadOnlyList<SceneRuleProfile> All { get; } = [Steamwoven, Original];

    /// <summary>The setting with this name, or null when there is none.</summary>
    public static SceneRuleProfile? FromName(string? name) => All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
}
