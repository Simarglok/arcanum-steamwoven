using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Magic;
using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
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
    private readonly AreaSpellDataReader _spellReader = new();
    private SessionSpellRecord[]? _spellRecords => _spellReader.Records;
    private AreaSpellDataLoad? _spellData => _spellReader.Current;
    private (GameSessionOwner Owner, SessionSpellCaster Caster, AreaSpellCastMap Map)? _spells;
    private AreaSpellMissiles? _missiles;
    private readonly AreaSpellHolds _spellHolds = new();
    private readonly AreaTraitEquipment _traitEquipment = new();
    private int _spellLogSeen;

    /// <summary>The items lent to the hero with the spells given (a scenario's set-up, as the viewer's cast smokes lend the wielded kit weapon).</summary>
    public Dictionary<string, SessionItemSpells> LentItemSpells { get; } = new(StringComparer.Ordinal);

    /// <summary>Every NPC and hero missile launched since the world opened (the run numbers).</summary>
    public List<int> MissileLaunches { get; } = [];

    /// <summary>ARC-DEV-4765: how each missile ended since the world opened (the run, the caster object and the outcome).</summary>
    public List<MissileFinished> MissileEnds { get; } = [];

    /// <summary>The missiles in flight.</summary>
    public int MissilesInFlight => _missiles?.Missiles.Count ?? 0;

    /// <summary>ARC-DEV-4766: what the last best-items step of a restored hero body did (TR6).</summary>
    public string TraitEquipmentResult => _traitEquipment.Result;

    public void UseSpells()
    {
        LoadSpells();
        _spellsAsked = true;
    }

    private void LoadSpells()
    {
        if (_spellReader.Now(Module, Session.Rules.Data)?.Data is null) throw new InvalidOperationException("QUEST_NO_SPELL_DATA");
    }

    /// <summary>The installed spell eye-candy list; null until the spells are loaded or when it does not read.</summary>
    public SpellEyeCandyTable? SpellEyeCandy => _spellData?.EyeCandy;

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
        var grid = (AreaGridSession)Hero.Session!;
        var runtimeMap = Area.Snapshot.RuntimeMap;
        var map = new AreaSpellCastMap(owner, runtimeMap, grid.Snapshot, Area.Snapshot.Objects, Combat, () => HeroCell, LineOfFireNow, key => PcOverlay.IsRemoved(key),
            placed: () => AreaSpellCasterHost.Placed(_ai, runtimeMap, CreatedCrittersForCast(), _bodies.Group, Inventory.FallenHere(Session, runtimeMap)),
            visitors: () => [.. _bodies.Group?.CastVisitors() ?? [], .. Inventory.FallenHere(Session, runtimeMap), .. CreatedCrittersForCast().Select(made => (made.Made.Entity, made.Row))], held: id => Held().Contains(id),
            objects: row => ObjectTargetsNow()?.Target(owner, row.Key, trapped => Use.IsTrap(trapped) == true), heroKit: () => _premade?.KitDurability, dropMap: () => DropMap());
        // ARC-TECHNOLOGY-5471: a laid trap marker takes damage as in the viewer; the kit runs no break steps (a hit's trap and the marker's end are the caller's, AreaObjectBreakHost).
        // ARC-MAGIC-5489: and a created scenery.
        WireGroundItems(map);
        var sceneries = CreatedSceneryTargets();
        map.CreatedTarget = entity => TrapsOrNull()?.LaidTarget(entity) ?? sceneries.Target(entity);
        map.ParentOffset = id => _ai?.ShooterOffset(id) ?? (0, 0);
        var caster = new SessionSpellCaster(owner, _spellReader.Record, map, Events,
            id => LentItemSpells.GetValueOrDefault(id) ?? Inventory.ItemSpells(owner, id, null, true) ?? Combat.NpcItemSpells(owner, id) ?? Combat.ContainerItemSpells(owner, id));
        AreaSpellCasterHost.Wire(caster, new()
        {
            Combat = SpellCombatWorld(),
            Ai = () => _ai,
            TakingDamage = (victim, attacker) => ScriptHooks.TakingDamageGoesOn(victim, attacker), RaiseScript = (target, healer) => ScriptHooks.RaiseGoesOn(target, healer),
            UseObject = target => ScriptHooks.UseScriptOfCast(target), ViolenceFilter = null, DamageStepApplied = null, DamageStepEnded = WieldAfterSpell, LaunchTrapShot = null, TrapFires = firing => Note(new("trap-fires", firing.Triggerer ?? "none", $"{firing.Run.Script}")), TrapVictimHandled = null, EffectDefinitions = number => AreaSpellCasterHost.EffectDefinition(_effects, number),
            Teleport = new AreaSpellTeleport(() => _worldMap.Data, () => MapNumber, id => id == SessionSpellCaster.Hero ? HeroCell : _ai?.Tile(id), owner.Rules.Travel),
            ItemScripts = () => Inventory.ItemScripts(owner), Prototypes = ReadPrototypes,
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

    internal AreaCreatedSceneryTargets CreatedSceneryTargets() => new(Session, Area.Snapshot.RuntimeMap, () => (_createdPrototypes ??= ContentPrototypes.Open(_stack)).Read);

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

    // The viewer's CastEyeCandyOn: the cast entry's eye candy that times a casting goal (every slot is free here: nothing else is drawn on the caster).
    private CastEyeCandyAnimation? NpcCastEyeCandy(string npc, int spell)
    {
        var (timing, background, release, pace) = CastClips(spell);
        return timing is null && background is null ? null : new CastEyeCandyAnimation(timing, background, release, 0, pace) { Art = _spellData?.EyeCandy?.Entry(spell, SpellEyeCandyTable.Cast).Art };
    }

    /// <summary>The eye candies the casting goals of the shown map's critters and the hero show now, as the viewer's overlay host answers them for the draw (the kit plays no other eye candy).</summary>
    public IReadOnlyList<ShownOverlay> ShownCastEyeCandies() => [.. CastOverlay().Shown()];

    /// <summary>The lights those eye candies keep on their casters now.</summary>
    public IReadOnlyList<EyeCandyLight> ShownCastLights() => [.. CastOverlay().Lights()];

    private AreaEyeCandyHost CastOverlay() => new(Session, index => _spellData?.EyeCandy?.At(index), (art, parts) =>
        AreaCastEyeCandy.Clips(art, parts, CastClip) is { Timing: { Frames: > 0 } clip } clips && clips.Pace?.PaceMs is { } pace
            ? new(clip.Frames, clip.ActionFrame, pace, clips.Background?.Frames ?? 0, parts.TimesRelease, false) : null);

    /// <summary>ARC-DEV-4773: a fresh animation of the spell's cast eye candy from 0 ms, the one that times a casting goal; null when the entry has nothing to play.</summary>
    public CastEyeCandyAnimation? CastEyeCandyOf(int spell) => NpcCastEyeCandy(SessionSpellCaster.Hero, spell);

    /// <summary>
    /// ARC-DEV-4773: the spells of the first weapon prototype (in number order) with a positive complexity, charges and a slot <paramref name="castable"/> accepts, as the hero's and marked identified
    /// (the session does not model identification yet): what the viewer's cast smoke lent the wielded weapon.
    /// </summary>
    public (int Prototype, SessionItemSpells Spells) WeaponSpells(Func<int, bool> castable)
    {
        _createdPrototypes ??= ContentPrototypes.Open(_stack);
        foreach (var number in _createdPrototypes.Numbers.Order())
        {
            if (CombatFieldReader.ReadPrototype(_createdPrototypes.Read, number).Fields is not { Item: { } item, Weapon: not null } fields
                || item.MagickTechComplexity <= 0 || item.SpellManaStore == 0 || !item.Spells.Any(castable)) continue;
            var spells = SessionItemSpells.FromCombatFields("", SessionSpellCaster.Hero, fields)!;
            return (number, spells with { Flags = item.Flags | ItemSpellPaneRules.IdentifiedFlag });
        }
        throw new InvalidOperationException("QUEST_NO_WEAPON_SPELLS");
    }

    // The cast entry's clips (0x431340), none without art or a part.
    private (EyeCandyClip? Timing, EyeCandyClip? Background, bool TimesRelease, EyeCandyClip? Pace) CastClips(int spell)
    {
        var entry = _spellData!.EyeCandy?.Entry(spell, SpellEyeCandyTable.Cast) ?? SpellEyeCandyEntry.Empty;
        var parts = AreaCastEyeCandy.Parts(entry.Flags);
        if (entry.Art is not { } art || !parts.Any) return (null, null, parts.TimesRelease, null);
        var (timing, background, pace) = AreaCastEyeCandy.Clips(art, parts, CastClip);
        return (timing, background, parts.TimesRelease, pace);
    }

    private EyeCandyClip? CastClip(uint art, EyeCandyVariant variant) =>
        (_extraArt ??= new(_stack)).Load(EyeCandyArt.WithVariant(art, variant)).Frame is { } frame ? new(frame.FramesPerGroup, frame.ActionFrame, frame.FramesPerSecond) : null;

    // ARC-DEV-4766: the missiles' lifecycle is the viewer's too (AreaSpellMissiles); here is the kit's side of it.
    private AreaSpellMissiles SpellMissiles => _missiles ??= new(new KitSpellMissileLive(this));

    /// <summary>ARC-MAGIC-5457: the spells whose cast sound a play's start of the hero asked for, in order.</summary>
    public List<int> CastSounds { get; } = [];

    /// <summary>ARC-MAGIC-5457: the missile sounds asked for (the id and the cell), in order.</summary>
    public List<(int Sound, CellCoord At)> MissileSounds { get; } = [];

    private sealed class KitSpellMissileLive(QuestWorld world) : IAreaSpellMissileLive
    {
        public GameSessionOwner? Session => world.Session;
        public int Map => world.MapNumber;
        public Func<CellCoord, bool>? Lines(SpellMissile missile) => world.LineOfFireNow() is { } lines ? lines.Contains : null;
        public CellCoord? CellOf(GameSessionOwner session, string id) => id == SessionSpellCaster.Hero ? world.HeroCell : world.CellOf(id);
        public SessionSpellCaster? Caster() => world._spellsAsked ? world.CasterNow() : null;
        public bool CasterPending => false;
        public SpellEyeCandyEntry ProjectileEntry(int spell) => world._spellData!.EyeCandy!.Entry(spell, SpellEyeCandyTable.Projectile);
        public int? FramesPerSecond(uint art) => (world._extraArt ??= new(world._stack)).Load(art).Frame?.FramesPerSecond;
        public void PlayLaunchEyeCandy(string casterObject, int spell, int run) { } // nothing is drawn
        public void PlayMissileSound(int sound, CellCoord at) => world.MissileSounds.Add((sound, at));
        public void Log(string line) { }
        public void Changed() { }
        public void Finished(MissileFinished end) => world.MissileEnds.Add(end);
        public void FlushLog(SpellMissile missile, int mark, string? lead) { } // the kit reads the caster's log each frame
        public void NpcSpellTook() { }
        public void HeroSpellArrived() { }
    }

    private void LaunchNpcMissile(AreaAiNotice notice)
    {
        if (SpellMissiles.LaunchNpc(notice, MissileArt)) MissileLaunches.Add(notice.Run);
    }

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
        {
            if (entry.Kind == SpellCastEventKind.SummonDestroyed && entry.Object is { } entity) Session.KillGoals(entity);
            // ARC-DEV-4766: the holds and the hero's equipment around a monster body, as the viewer takes them from the log.
            _spellHolds.Take(entry, Session, () => Actions.Runs.InterruptForHold(), npc => _ai?.InterruptForHold(npc) ?? 0);
            _traitEquipment.Take(entry);
            // The viewer's TakeKnockbackEvent: a spell's push of a critter (Unseen Force).
            if (entry.Kind == SpellCastEventKind.Knockback && entry.Object is { } pushed) Knockbacks.Start(pushed, new(entry.Value, entry.Detail), entry.Actor);
        }
        // The kit has no starting-kit wear table (as its projectile host), so only items whose own facts are wearable are chosen again.
        _traitEquipment.Drain(Session, Inventory, null, _ => { }, _ => { }, (_extraArt ??= new(_stack)).CritterArtExists);
    }

    /// <summary>The "auto switch weapons" setting of the kit's player; off, as in a new installation.</summary>
    public bool AutoSwitchWeapons { get; set; }

    // The viewer's HeroWeaponLostToSpell.
    private void WieldAfterSpell(SessionSpellDamageStep step)
    {
        if (!AreaHeroAutoSwitch.LostToSpell(AutoSwitchWeapons, step)) return;
        (long, long)? caster = step.Attacker is { } attacker && _ai?.Tile(attacker) is { } at ? (at.X, at.Y) : null;
        AreaHeroAutoSwitch.Wield(Session, Inventory, _premade?.KitWear, (_extraArt ??= new(_stack)).CritterArtExists, caster, (HeroCell.X, HeroCell.Y), false);
    }

    // The viewer's HeroWeaponLostToOwnMiss.
    private void WieldAfterOwnMiss(AttackResolution? resolution, IReadOnlyList<SessionCriticalStep> criticals, SessionAttackWearResult? wear)
    {
        if (AreaHeroAutoSwitch.LostToOwnMiss(AutoSwitchWeapons, resolution, criticals, wear))
            AreaHeroAutoSwitch.Wield(Session, Inventory, _premade?.KitWear, (_extraArt ??= new(_stack)).CritterArtExists, AreaHeroAutoSwitch.OwnHint(Session));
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
        var attempt = byScript ? (target is null ? caster.CastByScriptAtTile(SessionSpellCaster.Hero, spell, tile, free, unresistable) : caster.CastByScript(SessionSpellCaster.Hero, spell, target, free, unresistable)) : caster.CastAt(SessionSpellCaster.Hero, spell, target, tile, item);
        if (attempt.Outcome != SpellCastAttemptOutcome.Started || attempt.RunId is not { } run)
            return new(false, null, $"{attempt.Outcome} {attempt.Message} {attempt.Run?.Creation?.Check} {attempt.Run?.Failure}");
        var taken = HeroCasts.Cast(caster, run, spell, target, tile, byPlayer: !byScript);
        return taken ? new(true, run, null) : new(false, run, "no casting goal took the run");
    }
}
