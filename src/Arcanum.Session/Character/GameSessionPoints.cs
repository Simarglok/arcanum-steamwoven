using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation;

namespace Arcanum.Session;

/// <summary>
/// One spend or refund of the hero's character points (ARC-WORLD-052): the disposition, the failure, the rules' answer (null when
/// the call was refused before the rules ran) and the version after the call.
/// </summary>
public sealed record SessionPointResult(GameSessionDisposition Disposition, GameSessionFailure Failure, PointChange? Change,
    GameSessionVersion Version);

public sealed partial class GameSessionOwner
{
    // The hero's sheet when the character editor opened (0x5597C0): the floor of every refund while it stays open. Not saved: a
    // restored session starts with the editor closed, so nothing bought before the save is refundable after it.
    private AdvancementSheet? _editorFloor;

    /// <summary>Whether the hero's character editor is open (ARC-WORLD-052).</summary>
    public bool HeroEditorOpen { get { ThrowIfDisposed(); return _editorFloor is not null; } }

    /// <summary>The editor's floor, the hero's sheet when the editor opened, or null while it is closed.</summary>
    public AdvancementSheet? QueryHeroEditorFloor() { ThrowIfDisposed(); return _editorFloor; }

    /// <summary>
    /// Opens the hero's character editor (0x5597C0): takes the floor, the hero's sheet now (stats, pools, skill points, colleges,
    /// degrees). Refused without a hero or for a dead hero (<see cref="GameSessionFailure.HeroEditorUnavailable"/>, CS2); an open
    /// editor is <see cref="GameSessionDisposition.NoChange"/> and keeps its floor. Editor state is not saved, so the revision does
    /// not move.
    /// </summary>
    [Simulation.OriginalFunction(0x5597C0, Simulation.OriginalFunctionScope.Partial)]
    public GameSessionMutationResult OpenHeroEditor()
    {
        ThrowIfDisposed();
        if (_hero is null || HeroDead()) return new(GameSessionDisposition.Rejected, GameSessionFailure.HeroEditorUnavailable, Version);
        if (_editorFloor is not null) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        _editorFloor = AdvancementDomain.HeroSheet(_hero.State);
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }

    /// <summary>Closes the editor and drops its floor: nothing spent so far can be refunded any more (owner rule 2026-10-20). A closed
    /// editor is <see cref="GameSessionDisposition.NoChange"/>.</summary>
    [OriginalFunction(0x55A150, OriginalFunctionScope.Partial)]
    public GameSessionMutationResult CloseHeroEditor()
    {
        ThrowIfDisposed();
        if (_editorFloor is null) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        _editorFloor = null;
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }

    /// <summary>
    /// Spends the hero's unspent points on one step of <paramref name="track"/> at <paramref name="index"/> while the editor is open
    /// (<see cref="CharacterPointRules.Spend"/> over the hero's sheet, its effects' changes and poison). Refused, in order: no hero
    /// or a dead one (<see cref="GameSessionFailure.HeroEditorUnavailable"/>; death does not close the editor); a closed editor (<see cref="GameSessionFailure.HeroEditorClosed"/>);
    /// an undefined track or click, or an index out of range (<see cref="GameSessionFailure.InvalidPointTarget"/>); the version; the rules'
    /// refusal (<see cref="GameSessionFailure.PointRefused"/>, the answer in <see cref="SessionPointResult.Change"/>; a pool stops at
    /// <see cref="SessionAdvancementLimits.MaxHeroPoolPoints"/>); the revision. Spell ranks learn through the spell book
    /// (<see cref="SpellRankLane"/>, ARC-MAGIC-004); tech degrees go through <see cref="TechDegreeRules.Lane"/> (ARC-TECHNOLOGY-002).
    /// ARC-SCRIPT-4036: a college, degree or tech skill step then rewields the hero over the sheet as its magick or tech point write left it; a rewield that cannot run is told to <see cref="HeroRewieldRefused"/> and the step stands.
    /// </summary>
    public SessionPointResult SpendHeroPoint(GameSessionVersion expected, AdvancementTrack track, int index)
    {
        ThrowIfDisposed();
        return PointPrecheck(expected, track, index) ?? CommitPoint(PointStep(track, index, spend: true, default), track);
    }

    /// <summary>
    /// Refunds one step of <paramref name="track"/> at <paramref name="index"/> down to the editor's floor
    /// (<see cref="CharacterPointRules.Refund"/>); <paramref name="click"/> sets how much one refund of a basic skill takes back
    /// (default: the original's click, until the level changes, stopping at the floor). Refused as <see cref="SpendHeroPoint"/>.
    /// </summary>
    public SessionPointResult RefundHeroPoint(GameSessionVersion expected, AdvancementTrack track, int index,
        SkillRefundClick click = SkillRefundClick.UntilLevelChanges)
    {
        ThrowIfDisposed();
        return PointPrecheck(expected, track, index, click) ?? CommitPoint(PointStep(track, index, spend: false, click), track);
    }

    /// <summary>What <see cref="SpendHeroPoint"/> or <see cref="RefundHeroPoint"/> would answer now; nothing changes.</summary>
    public PointChange? QueryHeroPoint(AdvancementTrack track, int index, bool spend) { ThrowIfDisposed(); return PointPrecheck(Version, track, index) is null ? PointStep(track, index, spend, SkillRefundClick.UntilLevelChanges) : null; }

    private PointChange PointStep(AdvancementTrack track, int index, bool spend, SkillRefundClick click) => spend
        ? CharacterPointRules.Spend(AdvancementDomain.HeroSheet(_hero!.State), PointModifiers(), track, index, SpellWillpower(), PointLane(track), SessionAdvancementLimits.MaxHeroPoolPoints)
        : CharacterPointRules.Refund(AdvancementDomain.HeroSheet(_hero!.State), _editorFloor!, PointModifiers(), track, index, click, SpellWillpower(), PointLane(track));

    /// <summary>
    /// The lane of a track the pool does not buy itself: spell ranks (<see cref="AdvancementTrack.College"/>) are the spell book's
    /// (<see cref="SpellRankLane"/>, ARC-MAGIC-004), tech degrees (<see cref="AdvancementTrack.TechDiscipline"/>) the technology
    /// lane's (<see cref="TechDegreeRules.Lane"/>, ARC-TECHNOLOGY-002).
    /// </summary>
    private IPointLane? PointLane(AdvancementTrack track) => track switch
    {
        AdvancementTrack.College => new SpellRankLane(SpellWillpower()),
        AdvancementTrack.TechDiscipline => TechDegreeRules.Lane,
        _ => null,
    };

    private SessionPointResult? PointPrecheck(GameSessionVersion expected, AdvancementTrack track, int index,
        SkillRefundClick click = SkillRefundClick.UntilLevelChanges)
    {
        if (_hero is null || HeroDead()) return RejectPoint(GameSessionFailure.HeroEditorUnavailable);
        if (_editorFloor is null) return RejectPoint(GameSessionFailure.HeroEditorClosed);
        if (!Enum.IsDefined(track) || index < 0 || index >= CharacterPointRules.Indices(track) || !Enum.IsDefined(click))
            return RejectPoint(GameSessionFailure.InvalidPointTarget);
        return IsCurrent(expected) ? null : RejectPoint(GameSessionFailure.StaleVersion);
    }

    private SessionPointResult CommitPoint(PointChange change, AdvancementTrack track)
    {
        if (!change.Changed) return new(GameSessionDisposition.Rejected, GameSessionFailure.PointRefused, change, Version);
        var hero = _hero!;
        if (_revision == long.MaxValue) return RejectPoint(GameSessionFailure.RevisionExhausted);
        var before = AdvancementDomain.HeroSheet(hero.State);
        hero.Apply(AdvancementDomain.WithSheet(hero.State, change.Sheet, hero.State.Experience));
        if (PointWrite(before, change.Sheet, track) is { } write) RewieldHeroPointWrites([write]);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, change, Version);
    }

    // ARC-SCRIPT-4036 (ledger IV108; 0x57C540, 0x57C670, 0x589A20, 0x589AF0, 0x57ACD0, 0x57AEB0): the sheet as a click's one magick or tech point write leaves it, or null for a track that writes neither. A college click writes
    // the magick points before the rank, a degree click the tech points before the degree, a tech skill click the skill before the tech points; the unspent points move last.
    private static AdvancementSheet? PointWrite(AdvancementSheet before, AdvancementSheet after, AdvancementTrack track) => track switch
    {
        AdvancementTrack.College => before with { MagickPoints = after.MagickPoints },
        AdvancementTrack.TechDiscipline => before with { TechPoints = after.TechPoints },
        AdvancementTrack.TechSkill => before with { TechPoints = after.TechPoints, TechSkills = after.TechSkills },
        _ => null,
    };

    private SessionPointResult RejectPoint(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, null, Version);

    private AdvancementModifiers PointModifiers() =>
        AdvancementDomain.HeroModifiers(_hero!, _effects, _heroStats.Context(_life.Hero?.State ?? LifeState.Unharmed), HeroInnateRules());

    private System.Collections.Immutable.ImmutableArray<int> SpellWillpower() => _advancement.Rules?.SpellWillpower ?? AutoLevelRules.DefaultSpellWillpower;

    private bool HeroDead() => _life.Hero is { } life && LifeRules.Evaluate(life.State, HeroLifeFacts(life.State)).IsDead;
}
