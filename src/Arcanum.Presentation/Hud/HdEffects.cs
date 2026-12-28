using Arcanum.World;

namespace Arcanum.Presentation.Hud;

/// <summary>
/// The player's settings of the effects of HD, the launcher's tab "HD effects": the glow of the bottom strip and the light of the world. Read only with HD On. The defaults are the looks the owner
/// accepted: no glow, a glow switched on is Medium with every part, and the light of the world is A in each group. (ARC-UI-6538)
/// </summary>
public sealed record HdEffects
{
    public static readonly HdEffects Defaults = new();

    /// <summary>The lamps and columns of the bottom strip light the strip under them; the other settings of the glow count only with it. (ARC-UI-5807)</summary>
    public bool Glow { get; init; }

    public StripGlowStrength Strength { get; init; } = StripGlowStrength.Medium;

    /// <summary>The parts that give light: the burning experience lamps, the health column and the fatigue column.</summary>
    public bool Lamps { get; init; } = true;
    public bool HealthColumn { get; init; } = true;
    public bool FatigueColumn { get; init; } = true;

    /// <summary>A new level of a column or a lamp is reached in <see cref="LevelGlide.Seconds"/>, not at once.</summary>
    public bool SmoothLevels { get; init; } = true;

    /// <summary>The light of the world on the ground and floors; on walls, scenery, lying items and roofs; on critters, with the sources of the light. (ARC-RENDER-2208)</summary>
    public RelitLook GroundLight { get; init; }
    public RelitLook ObjectLight { get; init; }
    public RelitLook PeopleLight { get; init; }
}
