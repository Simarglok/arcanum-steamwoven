using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;

namespace Arcanum.Session;

/// <summary>
/// ARC-MAGIC-031 (FR-CHAR-020, the wiring of the ARC-MAGIC-028 inputs): what the world says about the place the hero stands on, which the stat getter 0x4B0490 reads under the critter: the aptitude
/// adjustment of the sector it stands in, and whether its tile is outdoor and whether its name carries the nature flag. All three are neutral (0, false, false) where the sector cannot be locked.
/// </summary>
public readonly record struct SessionHeroGround(int SectorAptitudeAdjustment = 0, bool OutdoorTile = false, bool NatureTile = false, bool WaterTile = false);

public sealed partial class GameSessionOwner
{
    /// <summary>ARC-SKILLS-4006: the light level below which background 68 counts as dark (0x4DCE10 compared as a byte below 0x80).</summary>
    public const int DarkLightBelow = 128;

    /// <summary>
    /// ARC-MAGIC-031: the viewer's answer for the hero's ground (<see cref="SessionHeroGround"/>) at the hero's cell now; null (the default) is the neutral ground. Not saved: the viewer attaches it
    /// wherever it takes a session, as <see cref="DyingScript"/>.
    /// </summary>
    public Func<SessionHeroGround>? HeroGround { get; set; }

    /// <summary>
    /// ARC-SKILLS-4006 (background 68, 0x4DCE10): the light level 0..255 at the hero's cell now, from the viewer's lighting; null (the default) is full light. Read only while the hero has background 68
    /// (see <see cref="HeroStatContext"/>), so no other hero pays for it. Not saved.
    /// </summary>
    public Func<int>? HeroLight { get; set; }

    /// <summary>
    /// ARC-MAGIC-031: the stat context a query of the hero's stats reads, from what the session and the world hold: the life state's poison level and crippled legs (<paramref name="poisonLevel"/>,
    /// <paramref name="crippledLegs"/>, which the caller reads from the life record it holds), the sector aptitude adjustment and the two tile facts of <see cref="HeroGround"/> (the adjustment is
    /// kept within the owner's bound ±100), the hero's background block, the game hour from the session clock, and the speed change of Tempus Fugit (<see cref="HeroTempusFugitShift"/>, ARC-MAGIC-056). The caller's stat query then moves aptitude by the sector and magick points by the
    /// Day, Night, Sky and Nature Mage backgrounds, as the original's getter does (ledger AQ1–AQ8).
    /// </summary>
    public CharacterStatContext HeroStatContext(int poisonLevel = 0, bool crippledLegs = false)
    {
        ThrowIfDisposed();
        var ground = HeroGround?.Invoke() ?? default;
        var background = _hero?.State.Background ?? SessionBackgrounds.None;
        var dark = background == CharacterStatRules.DarkBackground && HeroLight is { } light && light() < DarkLightBelow;
        return new(Math.Clamp(ground.SectorAptitudeAdjustment, -100, 100), poisonLevel, crippledLegs, background, _clock.QueryClockSnapshot().Hour,
            ground.OutdoorTile, ground.NatureTile, HeroTempusFugitShift(), ground.WaterTile, dark);
    }

    /// <summary>The hero's effective stat with its life's poison and crippled legs (the cast host's and the maintain bar's reading);
    /// null without a hero.</summary>
    internal int? HeroEffectiveStat(CharacterStat stat)
    {
        if (QueryHeroLife() is not { } life) return null;
        var state = life.Record.State;
        return QueryHeroStats(HeroStatContext(Math.Clamp(state.PoisonLevel, 0, CharacterStatRules.MaxPoisonLevel), state.Conditions.HasFlag(LifeConditions.CrippledLegsBoth)))?.Snapshot?.GetEffective(stat);
    }
}
