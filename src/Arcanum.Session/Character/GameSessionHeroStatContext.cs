using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;

namespace Arcanum.Session;

/// <summary>
/// ARC-MAGIC-031 (FR-CHAR-020, the wiring of the ARC-MAGIC-028 inputs): what the world says about the place the hero stands on, which the stat getter 0x4B0490 reads under the critter: the aptitude
/// adjustment of the sector it stands in, and whether its tile is outdoor and whether its name carries the nature flag. All three are neutral (0, false, false) where the sector cannot be locked.
/// <paramref name="Known"/> is false in the default value, which is the answer while the host cannot say where the hero stands (no area shown yet).
/// </summary>
public readonly record struct SessionHeroGround(int SectorAptitudeAdjustment = 0, bool OutdoorTile = false, bool NatureTile = false, bool WaterTile = false, bool Known = true);

/// <summary>The names by which the host and the rest of the session reach the hero's effective stats. Each only passes on to <see cref="HeroStatDomain"/>, which says what the call does.</summary>
public sealed partial class GameSessionOwner : IHeroStatPort
{
    /// <summary>ARC-SKILLS-4006: the light level below which background 68 counts as dark (0x4DCE10 compared as a byte below 0x80).</summary>
    public const int DarkLightBelow = 128;

    /// <summary>
    /// ARC-MAGIC-031: the viewer's answer for the hero's ground (<see cref="SessionHeroGround"/>) at the hero's cell now; null (the default) is the neutral ground. Not saved: the viewer attaches it
    /// wherever it takes a session, as <see cref="DyingScript"/>.
    /// </summary>
    public Func<SessionHeroGround>? HeroGround { get => _heroStats.Ground; set => _heroStats.AskGround(value); }

    /// <summary>
    /// ARC-SKILLS-4006 (background 68, 0x4DCE10): the light level 0..255 at the hero's cell now, from the viewer's lighting; null (the default) is full light. Read only while the hero has background 68,
    /// so no other hero pays for it. Not saved.
    /// </summary>
    public Func<int>? HeroLight { get => _heroStats.Light; set => _heroStats.AskLight(value); }

    /// <summary>The hero stands on this ground until the host attaches its own (<see cref="HeroGround"/>).</summary>
    public void PlaceHeroOn(SessionHeroGround ground) { ThrowIfDisposed(); _heroStats.AskGround(() => ground); }

    /// <inheritdoc cref="HeroStatDomain.On{T}"/>
    public T WithHeroOn<T>(SessionHeroGround ground, Func<T> work) { ThrowIfDisposed(); ArgumentNullException.ThrowIfNull(work); return _heroStats.On(ground, work); }

    /// <summary>The stat context of the hero's place now under this poison level and these legs (ledger AQ1–AQ8, BG6). The game asks <see cref="QueryHeroStats()"/>, which has it.</summary>
    public CharacterStatContext HeroStatContext(int poisonLevel = 0, bool crippledLegs = false) { ThrowIfDisposed(); return _heroStats.Context(poisonLevel, crippledLegs); }

    /// <summary>The hero's stats here and now, as the original's getter gives them to every reader: under its poison, crippled legs, background, ground, hour, light and effects. Null without a hero.</summary>
    public CharacterStatsSnapshot? QueryHeroStats() { ThrowIfDisposed(); return _heroStats.Now(); }

    /// <summary>The hero's stats under a <paramref name="context"/> of the caller's own (base and effective values, derived stats, applied effects), or null without a hero: a what-if question. A reader of
    /// the hero's stats as they are asks <see cref="QueryHeroStats()"/>. An out-of-range context is the character owner's typed failure.</summary>
    public CharacterStatsQueryResult? QueryHeroStats(CharacterStatContext context) { ThrowIfDisposed(); return _hero?.Stats.Query(context); }

    /// <summary>
    /// The hero's DLG reply-eligibility facts, or null without a hero: gender, effective intelligence and the source race
    /// index. <see cref="Arcanum.Scripting.Dialog.DialogPcFacts.IsDumb"/> is false: the source sets it only for backgrounds 55, 74 and 75 (the dumb test
    /// 0x45FC00), which the session does not apply yet; the hero's background id is held (ARC-WORLD-069), and a pre-made hero's is
    /// 39..50. A caller asks again at each use and keeps no answer: drinks, spells, worn items and the place change the intelligence.
    /// </summary>
    public Arcanum.Scripting.Dialog.DialogPcFacts? QueryHeroDialogFacts() { ThrowIfDisposed(); return _heroStats.Now() is { } stats ? _hero!.DialogFacts(stats) : null; }

    /// <summary>The hero's effective stat here and now; null without a hero.</summary>
    internal int? HeroEffectiveStat(CharacterStat stat) => QueryHeroStats()?.GetEffective(stat);
}
