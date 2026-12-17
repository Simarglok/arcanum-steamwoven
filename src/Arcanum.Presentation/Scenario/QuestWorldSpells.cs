using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>What one hero cast of the kit did: whether a run started (else why not).</summary>
public sealed record QuestCast(bool Started, int? Run, string? Why);

/// <summary>
/// ARC-DEV-4420: the shown map's cast host for a scenario, asked with <see cref="UseSpells"/> before <see cref="StartAi"/> (other scenarios have none). The host is wired by the viewer's own
/// <see cref="AreaSpellCasterHost"/> and the NPCs' casting goals, missiles and reactions run on the AI host and the goal table as in the viewer. The taking-damage, raise and use scripts are the shared AreaScriptHooks, as the viewer's (ARC-DEV-4751). Not wired here:
/// the violence filter, a follower's near-death line, the combat world's critter scan and facts (empty: turn-based rounds see no NPC), trap shots, effect rules and every drawing (an NPC's casting goal is timed by its cast eye candy's art, no overlay is added). The hero's cast (<see cref="HeroCast"/>)
/// takes the shared casting goal (<see cref="AreaHeroCastGoals"/>).
/// </summary>
public sealed partial class QuestWorld
{
    private bool _spellsAsked;
    private SessionSpellRecord[]? _spellRecords;
    private AreaSpellDataLoad? _spellData;
    private (GameSessionOwner Owner, SessionSpellCaster Caster, AreaSpellCastMap Map)? _spells;
    private AreaMissileHost? _missiles;
    private int _spellLogSeen;

    /// <summary>The items lent to the hero with the spells given (a scenario's set-up, as the viewer's cast smokes lend the wielded kit weapon).</summary>
    public Dictionary<string, SessionItemSpells> LentItemSpells { get; } = new(StringComparer.Ordinal);

    /// <summary>Every NPC and hero missile launched since the world opened (the run numbers).</summary>
    public List<int> MissileLaunches { get; } = [];

    /// <summary>ARC-DEV-4765: how each missile ended since the world opened (the run, the caster object and the outcome).</summary>
    public List<MissileFinished> MissileEnds { get; } = [];

    /// <summary>The missiles in flight.</summary>
    public int MissilesInFlight => _missiles?.Missiles.Count ?? 0;

    public void UseSpells()
    {
        LoadSpells();
        _spellsAsked = true;
    }

    private void LoadSpells()
    {
        if (_spellRecords is not null) return;
        _spellData = AreaSpellsPage.LoadData(Module);
        _spellRecords = AreaSpellCasting.Records(_spellData.Data ?? throw new InvalidOperationException("QUEST_NO_SPELL_DATA"));
    }

    /// <summary>The installed weapon eye-candy list (a weapon's own effects and its projectile speed); null until the spells are loaded or when it does not read.</summary>
    public SpellEyeCandyTable? WeaponEyeCandy => _spellData?.WeaponEyeCandy;

    public SessionSpellRecord[] SpellRecords => _spellRecords ?? throw new InvalidOperationException("QUEST_NO_SPELLS");

    /// <summary>The spell's missile art (0x458B70), null when it has none: the cast then releases.</summary>
    public uint? MissileArt(int spell) => _spellData?.EyeCandy?.Entry(spell, SpellEyeCandyTable.Projectile) is { Art: { } art } ? art : null;

    /// <summary>The cast host of the shown map and session.</summary>
    public SessionSpellCaster SpellCaster => _spellsAsked ? CasterNow() : throw new InvalidOperationException("QUEST_NO_SPELLS");

    // ARC-DEV-4751: a script's damage goes through the cast host's damage step, which the viewer always has: built here without asking for the spells of a scenario (which would change its AI scene). Once built it is the session's cast host like any (it takes CritterRunEnd; TakeSpellLog reads its empty runs).
    private SessionSpellCaster CasterNow()
    {
        LoadSpells();
        if (_spells is { } known && ReferenceEquals(known.Owner, Session)) return known.Caster;
        var owner = Session;
        var records = SpellRecords;
        var grid = (AreaGridSession)Hero.Session!;
        var runtimeMap = Area.Snapshot.RuntimeMap;
        var map = new AreaSpellCastMap(owner, runtimeMap, grid.Snapshot, Area.Snapshot.Objects, Combat, () => HeroCell, LineOfFireNow, key => PcOverlay.IsRemoved(key),
            placed: () => AreaSpellCasterHost.Placed(_ai, runtimeMap, CreatedCrittersForCast(), _bodies.Group),
            visitors: () => [.. _bodies.Group?.CastVisitors() ?? [], .. CreatedCrittersForCast().Select(made => (made.Made.Entity, made.Row))], held: id => Held().Contains(id),
            objects: row => ObjectTargetsNow()?.Target(owner, row.Key, trapped => Use.IsTrap(trapped) == true), dropMap: () => DropMap());
        map.ParentOffset = id => _ai?.ShooterOffset(id) ?? (0, 0);
        var caster = new SessionSpellCaster(owner, n => n >= 0 && n < records.Length ? records[n] : null, map, Events,
            id => LentItemSpells.GetValueOrDefault(id) ?? Inventory.ItemSpells(owner, id, null, true) ?? Combat.NpcItemSpells(owner, id) ?? Combat.ContainerItemSpells(owner, id));
        AreaSpellCasterHost.Wire(caster, new()
        {
            Combat = SpellCombatWorld(),
            Ai = () => _ai,
            TakingDamage = (victim, attacker) => ScriptHooks.TakingDamageGoesOn(victim, attacker), RaiseScript = (target, healer) => ScriptHooks.RaiseGoesOn(target, healer),
            UseObject = target => ScriptHooks.UseScriptOfCast(target), ViolenceFilter = null, DamageStepApplied = null, LaunchTrapShot = null, EffectDefinitions = null,
            Teleport = new AreaSpellTeleport(() => _worldMap.Data, () => MapNumber, id => id == SessionSpellCaster.Hero ? HeroCell : _ai?.Tile(id), owner.Rules.Travel),
            ItemScripts = () => Inventory.ItemScripts(owner),
            Summon = made =>
            {
                made.SummonPrototypes = SummonPrototype;
                made.SummonMap = new SessionMapId(runtimeMap);
                made.EyeCandyPlays = _ => false; // nothing plays: a waiting run calls back at once (EC11)
                made.CritterSummoned = _ => SyncCreatedCritters();
            },
        });
        _spells = (owner, caster, map);
        _spellLogSeen = 0;
        return caster;
    }

    private AreaCombatWorld SpellCombatWorld() => new(Area.Snapshot.RuntimeMap, () => [], _ => null);

    private IEnumerable<(SessionCreatedObject Made, AreaObjectRecord Row)> CreatedCrittersForCast()
    {
        var map = new SessionMapId(MapNumber);
        foreach (var made in Session.QueryCreatedObjects(map))
            if (made.Kind == SessionCreatedKind.Critter && _created?.Row(map, made.Entity) is { } row) yield return (made, row);
    }

    private SessionSummonPrototype? SummonPrototype(int file)
    {
        _createdPrototypes ??= ContentPrototypes.Open(_stack);
        var fields = ObjectSoundReader.ReadPrototype(_createdPrototypes.Read, file).Fields;
        return fields is null ? null : new(fields.Type, unchecked((int)fields.Flags), unchecked((int)fields.SceneryFlags));
    }

    private AreaAiScene WithSpells(AreaAiScene scene) => !_spellsAsked ? scene : scene with
    {
        Spells = () => SpellCaster, MissileArt = spell => MissileArt(spell) is not null, CastEyeCandy = NpcCastEyeCandy,
        // ARC-DEV-4733: the objects an NPC can fight come from the cast map, as in the viewer.
        ObjectFacts = AiObjects.Facts, ObjectAttackTarget = AiObjects.AttackTarget,
    };

    private AreaAiObjects? _aiObjects;
    private AreaAiObjects AiObjects => _aiObjects ??= new(() => Session, () => _spellsAsked ? SpellCastMap : null, ObjectTargetsNow, row => Use.IsTrap(row) == true, IsCompanionRow);

    /// <summary>The cast map of the shown map (the cast host's, built with it).</summary>
    public AreaSpellCastMap SpellCastMap => SpellCaster is not null ? _spells!.Value.Map : throw new InvalidOperationException("QUEST_NO_SPELLS");

    private AreaExtraArt? _extraArt;

    // The viewer's NpcCastEyeCandy: the cast entry's eye candy that times an NPC's casting goal (every slot is free here: nothing else is drawn on the NPC).
    private CastEyeCandyAnimation? NpcCastEyeCandy(string npc, int spell)
    {
        var (timing, background, release, pace) = CastClips(spell);
        return timing is null && background is null ? null : new CastEyeCandyAnimation(timing, background, release, 0, pace);
    }

    // The cast entry's clips (0x431340), none without art or a part.
    private (EyeCandyClip? Timing, EyeCandyClip? Background, bool TimesRelease, EyeCandyClip? Pace) CastClips(int spell)
    {
        var entry = _spellData!.EyeCandy?.Entry(spell, SpellEyeCandyTable.Cast) ?? SpellEyeCandyEntry.Empty;
        var parts = AreaCastEyeCandy.Parts(entry.Flags);
        if (entry.Art is not { } art || !parts.Any) return (null, null, parts.TimesRelease, null);
        var (timing, background, pace) = AreaCastEyeCandy.Clips(art, parts, (shown, variant) =>
            (_extraArt ??= new(_stack)).Load(EyeCandyArt.WithVariant(shown, variant)).Frame is { } frame ? new(frame.FramesPerGroup, frame.ActionFrame, frame.FramesPerSecond) : null);
        return (timing, background, parts.TimesRelease, pace);
    }

    private AreaMissileHost Missiles()
    {
        if (_missiles is { } host && ReferenceEquals(host.Session, Session)) return host;
        return _missiles = new(Session, _ => LineOfFireNow() is { } lines ? lines.Contains : null, id => id == SessionSpellCaster.Hero ? HeroCell : CellOf(id), MissileEnds.Add);
    }

    private void Fly(SessionSpellCaster caster, string casterObject, CellCoord start, int run, int spell, string? target, SpellLocation tile, uint art)
    {
        var entry = _spellData!.EyeCandy!.Entry(spell, SpellEyeCandyTable.Projectile);
        var flight = AreaSpellLaunch.Plan(start, target, tile, id => id == SessionSpellCaster.Hero ? HeroCell : CellOf(id), art, entry, faced => (_extraArt ??= new(_stack)).Load(faced).Frame?.FramesPerSecond);
        if (Missiles().Launch(caster, casterObject, MapNumber, start, flight.Destination, run, spell, target, flight.Art, flight.StepsPerTick, flight.PaceMs)) MissileLaunches.Add(run);
    }

    private void LaunchNpcMissile(AreaAiNotice notice) =>
        AreaSpellLaunch.Npc(Session, notice, id => _ai?.Tile(id), MissileArt, (caster, start, run, art) => Fly(caster, notice.Npc, start, notice.Run, notice.Spell, run.Target?.Id, run.TargetTile, art), out _);

    private readonly Dictionary<int, int> _orphanCallbacks = [];

    // The viewer's TakeSummonEvent over the cast host's new log entries: a destroyed summon's goals end.
    private void TakeSpellLog()
    {
        TickHeroCast();
        if (_spells is not { } built || !ReferenceEquals(built.Owner, Session)) return;
        AreaSpellCasterHost.CallOrphans(built.Caster, Session, _ => false, _orphanCallbacks);
        var from = _spellLogSeen;
        _spellLogSeen = built.Caster.Log.Count;
        foreach (var entry in built.Caster.Log.Skip(from).ToArray())
            if (entry.Kind == SpellCastEventKind.SummonDestroyed && entry.Object is { } entity) Session.KillGoals(entity);
    }

    /// <summary>
    /// The hero's cast at a target through the cast host (the viewer's <c>CastSpell</c>): a script's cast (<paramref name="byScript"/>, free and resistable) or the hero's own with the cost tests. A started run takes the
    /// shared casting goal (<see cref="AreaHeroCastGoals"/>), which plays on the goal table as the frames are spent (<see cref="HeroCasting"/>).
    /// </summary>
    public QuestCast HeroCast(int spell, string? target, SpellLocation tile, string? item = null, bool byScript = false, bool free = true, bool unresistable = false)
    {
        var caster = SpellCaster;
        Actions.Casts = HeroCasts;
        HeroCasts.SeeSession();
        var attempt = byScript ? caster.CastByScript(SessionSpellCaster.Hero, spell, target!, free, unresistable) : caster.CastAt(SessionSpellCaster.Hero, spell, target, tile, item);
        if (attempt.Outcome != SpellCastAttemptOutcome.Started || attempt.RunId is not { } run)
            return new(false, null, $"{attempt.Outcome} {attempt.Message} {attempt.Run?.Creation?.Check} {attempt.Run?.Failure}");
        HeroCasts.Cast(caster, run, spell, target, tile);
        var taken = HeroCasts.Playing?.Run == run || HeroCasts.Queue.Any(q => q.Run == run);
        return taken ? new(true, run, null) : new(false, run, "no casting goal took the run");
    }
}
