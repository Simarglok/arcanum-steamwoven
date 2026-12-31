// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

// What an NPC sees and hears: sight, hearing, prowling, guard witnesses, line of fire and the search for an object.
public sealed partial class AreaAiHost
{
    // The witnesses of an attack's noise: the attacker's square when under 30 tiles apart, then the victim's (AW16 under the switch).
    private void Witnesses(string attacker, string victim, Loudness loudness)
    {
        var distance = Distance(attacker, victim);
        var radius = AwarenessRules.NoiseRadius(loudness);
        var witnesses = HostilityRules.NoiseWitnesses(distance, Square(attacker, radius), Square(victim, radius), _session.Rules.Combat);
        foreach (var witness in witnesses)
        {
            if (witness == Pc || witness == attacker || witness == victim || !Walks(witness)) continue;
            var outcome = HostilityRules.Witness(this, witness, attacker, victim, loudness);
            // ARC-WORLD-1162 (SWB18c, AW19): a sleeping witness is woken before any perception test.
            if (outcome.Wakes) WakeFromBed(witness);
            switch (outcome.Response)
            {
                case WitnessResponse.ReactToAttacker: React(witness, attacker); break;
                case WitnessResponse.ReactToVictim: React(witness, victim); break;
                // ARC-AI-1514 (0x4A9F10, VBG3): a neutral bystander that perceives the victim asks the setter for FLEE from the attacker
                // (the setter applies its own rules: no-flee, leader charisma, the NPC-fighting switch); a refusal leaves it as it was.
                case WitnessResponse.FleeFromAttacker: SetDanger(witness, DangerState.Flee, attacker); break;
            }
        }
    }

    // ---- the pipeline's stages (ISessionAiWorld, IAiHost) ----

    // ARC-AI-2818: the location field the AI tick reads (0x4AD420 and the far path's loaded test) exists for every live map NPC, held by the host or not: a forgotten NPC
    // (Rebind) or one a sector fold woke outside the window stands where the residency has it; without it the distance was -1, which counts as near. A row-less NPC that
    // is away on another map is far from the PC and in no loaded sector of this one.
    public long DistanceToPc(string npc)
    {
        var (at, away) = Location(npc);
        if (away) return long.MaxValue;
        return at is { } cell && Tile(Pc) is { } pc ? AiExecutorRules.Distance(cell, pc) : -1;
    }

    /// <summary>The line of fire (0x4ADE00) from the critter's tile to the target's: its cost and the first object that stops it (the
    /// target's own id for its own row), as the AI's cast check reads it (0x4AE720): the line of an attack (<see cref="AttackLine"/>), so what stands on a side tile does not
    /// stop a spell at a target beside the caster; no map: cost 0, nothing in the way.</summary>
    public AiLineOfFire LineOfFire(string critter, string target)
    {
        if (AttackLine(critter, target, out var targetRow) is not { } line) return new(0, null);
        var blocker = line.Blocker is not { } row ? null
            : ReferenceEquals(row, targetRow) ? target
            : EntityOf(row.Key) ?? row.Key.ToString();
        return new(line.Cost, blocker);
    }

    // ---- the hostility and morale world (IMoraleWorld) ----

    /// <summary>
    /// ARC-AI-1317, ARC-AI-1369: whether the handle still names an object (<see cref="IHostilityWorld.Exists"/>, the original's handle test, ledger VAG6): the hero always; an NPC or companion the host holds
    /// until it is destroyed (<see cref="Gone"/>), and a forgotten NPC of the shown map by its row's key; a created critter while the session holds it on this map; an object the scene describes. A mobile
    /// object (<c>oid:</c>) that the shown map's data, the host's NPCs, followers and led-out followers and the scene's object facts all do not name is an object of another map, which the original has freed (ledger NLD9): it does not exist. A static object of another
    /// map (<c>sector:</c>) is kept: its pool slot is not read.
    /// </summary>
    public bool Exists(string id)
    {
        if (id == Pc) return true;
        var created = id.StartsWith(SessionCreatedObject.CritterPrefix, StringComparison.Ordinal);
        var made = created ? _session.QueryCreatedObject(id) : null;
        if (created && made is null || Gone(id)) return false;
        if (TryNpc(id, out _) || _ledOut.Contains(id)) return true;
        if (created) return made!.Map.RuntimeMap == _scene.RuntimeMap;
        return !id.StartsWith("oid:", StringComparison.Ordinal) || _scene.ObjectFacts(id) is not null || _scene.Combat.RowKey(_scene.RuntimeMap, id) is not null
            // ARC-WORLD-5877: the body of a companion that died here away from its home map is an object of this map.
            || _scene.Combat.Known(_session, _scene.RuntimeMap).StandsHere(id);
    }

    // ARC-TECHNOLOGY-1619 (0x4A9650, 0x4AB990): an object that is no critter (a wall, a door, a container, a scenery, a trap object) as the hostility rules read it: its object flags and busted state; null for an id the scene names none for.
    private HostilityCritter? ObjectFound(string id) =>
        _scene.ObjectFacts(id) is { } facts
            ? new HostilityCritter
            {
                Id = id, Kind = facts.Type == 0 ? HostilityKind.Wall : HostilityKind.Object, Destroyed = facts.Destroyed, Off = facts.Off, DontDraw = facts.DontDraw,
                Invulnerable = facts.Invulnerable, Busted = facts.Busted,
            }
            : null;

    public HostilityCritter? Find(string id)
    {
        if (id == Pc)
        {
            if (_session.QueryHeroLife() is not { } hero) return null;
            var concealed = _session.IsConcealed(SessionCombatant.Hero);
            return new HostilityCritter
            {
                Id = Pc, Kind = HostilityKind.Pc, Invulnerable = (ObjectFlagsOf(Pc, 0) & Invulnerable) != 0, Dead = hero.Status.IsDead, Unconscious = hero.Status.IsUnconscious,
                Stunned = !hero.Status.IsActive && !hero.Status.IsDead && !hero.Status.IsUnconscious,
                InCombatMode = _session.QueryCombatMode(SessionCombatant.Hero),
                // ARC-AI-2155, ARC-AI-2750 (the stat getter for stats 17 and 19, the PC included): the stored level and alignment with the hero's effect list laid over them.
                Level = _session.QueryHeroScriptStat(GameSessionOwner.ScriptStatLevel) ?? 0, Alignment = _session.QueryHeroScriptStat(GameSessionOwner.ScriptStatAlignment) ?? 0,
                HealthPercent = Percent(hero.Status),
                Perception = _session.QueryHeroPerception() ?? 0,
                // ARC-DEV-358: the spell flags the hero's spells wrote (Invisibility, Sense Hidden, Sanctuary).
                InvisibleSpell = (SpellFlagsOf(Pc, 0) & InvisibleSpell) != 0, DetectsInvisible = (SpellFlagsOf(Pc, 0) & DetectsInvisibleSpell) != 0,
                Enshrouded = (SpellFlagsOf(Pc, 0) & EnshroudedSpell) != 0,
                // ARC-AI-1518 (critter flag 0x1, 0x45EDE0; prowling trained to master): the scan hears a concealed hero at the silent level,
                // remembers it, and refuses a master prowler it cannot see.
                Concealed = concealed, MasterProwler = concealed && _session.QueryHeroSkills()?[Skill.Prowling].Training >= SkillTraining.Master,
            };
        }
        return !_npcs.ContainsKey(id) && CompanionCell(id) is null ? ObjectFound(id) : CritterFound(id);
    }

    // The facts an observer sees and hears with: a hero's follower outside the companion group (the scene's LedOut) has its own, as any critter of the map, while Find keeps answering the hostility rules nothing of it.
    private HostilityCritter? ObserverFound(string id) => _ledOut.Contains(id) && !_npcs.ContainsKey(id) && CompanionCell(id) is null ? CritterFound(id) : Find(id);

    private HostilityCritter? CritterFound(string id)
    {
        if (Fields(id) is not { Critter: { } critter, Npc: { } npc } fields) return null;
        if (Build(id) is not { } build) { NoteWithoutValues(id); return null; }
        var status = Status(id);
        var state = LifeState(id) ?? build.Loaded;
        var danger = _session.QueryDanger(id);
        var leader = Leader(id);
        var pcLeader = PcLeader(id);
        var npcConcealed = _session.IsConcealed(SessionCombatant.Critter(id));
        var effects = EffectsOf(id);
        var mind = build.EffectiveStats(CharacterStat.Perception, CharacterStat.Intelligence, state);
        return new HostilityCritter
        {
            Id = id, Kind = HostilityKind.Npc,
            Destroyed = Gone(id), Off = (ObjectFlagsOf(id, fields.Object.Flags) & OffObject) != 0, DontDraw = (ObjectFlagsOf(id, fields.Object.Flags) & DontDraw) != 0, ObjectInvisible = (ObjectFlagsOf(id, fields.Object.Flags) & ObjectInvisible) != 0,
            Invulnerable = (ObjectFlagsOf(id, fields.Object.Flags) & Invulnerable) != 0, NighInvulnerable = (critter.Flags2 & NighInvulnerable2) != 0,
            Dead = status?.IsDead ?? true, Unconscious = status?.IsUnconscious ?? false, Asleep = Sleeping(id),
            NonLethal = (critter.Flags & NonLethal) != 0, Undead = (CritterFlagsOf(id, critter.Flags) & Undead) != 0, Animal = (critter.Flags & Animal) != 0,
            AnimalEnshrouded = (critter.Flags & AnimalEnshrouded) != 0, Monstrous = build.Monstrous,
            // The NO_FLEE the AI set (session bit, ARC-WORLD-086) is ORed into the critter's stored flag.
            NoFlee = (critter.Flags & NoFleeFlag) != 0 || danger.Flags.HasFlag(DangerFlags.NoFlee),
            InvisibleSpell = (SpellFlagsOf(id, fields.Object.SpellFlags) & InvisibleSpell) != 0, DetectsInvisible = (SpellFlagsOf(id, fields.Object.SpellFlags) & DetectsInvisibleSpell) != 0,
            Stoned = Stoned(id), Stunned = state.Conditions.HasFlag(LifeConditions.Stunned) || Paralysed(id),
            MindControlled = (SpellFlagsOf(id, fields.Object.SpellFlags) & MindControlledSpell) != 0, Enshrouded = (SpellFlagsOf(id, fields.Object.SpellFlags) & EnshroudedSpell) != 0,
            AttemptingAttack = RunOf(id)?.Top.Goal is GoalType.AttemptAttack or GoalType.AttemptSpell or GoalType.AttemptSpellWithAnimation,
            InCombatMode = _session.QueryCombatMode(SessionCombatant.Critter(id)),
            // The name number of the record itself (field 22): held with its fields, so the heartbeat looks nothing up for it.
            Decoy = fields.Object.Name == HostilityRules.DecoyName,
            Guard = npc.SocialClass == GuardClass, WaitingHere = (npc.Flags & WaitingHereNpc) != 0 || Waiting(id),
            KillOnSight = (npc.Flags & KillOnSightNpc) != 0, KosOverride = (NpcFlagsOf(id, npc.Flags) & KosOverrideNpc) != 0,
            Perception = mind.First, Intelligence = mind.Second,
            // ARC-AI-2155: every hostility, flee and party reader takes the level (stat 17) and alignment (stat 19) through the stat getter 0x4B0490, the effect list's changes included.
            Level = LevelOf(id, effects) ?? build.Level, Alignment = AlignmentOf(id, effects) ?? 0,
            HealthPercent = status is null ? 0 : Percent(status), Leader = leader, PcLeader = pcLeader, Origin = Origin(id, npc),
            // ARC-AI-1560 (critter flag 0x1, 0x45EDE0, for any critter): a follower the hero's sneak hides is heard at the silent level and refused unseen when it prowls as a master.
            Concealed = npcConcealed, MasterProwler = npcConcealed && NpcSkill(id, Skill.Prowling)?.Training >= SkillTraining.Master,
        };
    }

    private readonly HashSet<string> _withoutValues = new(StringComparer.Ordinal);

    // An NPC whose combat values do not build is out of the hostility rules, and nothing else: it is drawn, clicked, scripted and saved as any other. Its first question names it in the log.
    private void NoteWithoutValues(string id)
    {
        if (_withoutValues.Add(id)) Log($"ARC-AI-6929 npc={id} has no combat values ({_scene.Combat.Build(_session, id).Failure}): the AI's scans leave it out");
    }

    public AwarenessResult See(string observer, string target) => SeeFacing(observer, target, null);

    /// <summary>ARC-SKILLS-010: sight (0x4AF260) with the observer turned toward the target (the hero's facing is not tracked: the viewer
    /// turns it toward the critter it picks the pocket of).</summary>
    public AwarenessResult SeeToward(string observer, string target) =>
        Tile(observer) is { } from && Tile(target) is { } to ? SeeFacing(observer, target, AreaCombatHost.Facing(from, to)) : See(observer, target);

    /// <summary>Whether the hero, turned toward the creature, sees it (<see cref="SeeToward"/>). Null for one that prowls, as its margin against the hero is not built (<see cref="HeroSeesProwler"/>), and for an id the host holds no facts of.</summary>
    public bool? HeroSees(string npc) => Find(npc) is { } target && !HeroSeesProwler(npc, target) ? SeeToward(Pc, npc).Perceived : null;

    /// <summary>
    /// ARC-SCRIPT-1733 / ARC-SCRIPT-1773 (CS5, exe 0x4451B0 case 28 → 0x4AF260): whether a script's obj can see obj holds: the sight check of an NPC or the hero this host holds sight facts of toward an NPC or the hero, which needs nothing more than the observer's own
    /// facing (excess 0). An NPC's facing is <see cref="FacingOf(string)"/>; the hero's is the scene's <see cref="AreaAiScene.HeroRotation"/> (the hero's conditions come from its life state, the sleeping bit from the session's flags: <see cref="SightFacts"/>). Null (the script stops as not
    /// modelled) for an observer or target it holds no facts of, a hero observer when the scene gives no hero facing, a hero observer and a target that is concealed (the hero's check reads the margin of a prowling target, which is not built for it, <see cref="HeroSeesProwler"/>), the
    /// hero toward itself, and while the scene has no line-of-fire map.
    /// </summary>
    public bool? ScriptCanSee(string observer, string target) =>
        ScriptAware(observer, target) && (observer != Pc || _scene.HeroRotation() is not null) ? See(observer, target).Excess == 0 : null;

    /// <summary>ARC-SCRIPT-1733 / ARC-SCRIPT-1773 (CS6, case 29 → 0x4AF470 with loudness 1): the hearing check of an NPC or the hero toward an NPC or the hero at the normal loudness; null as <see cref="ScriptCanSee"/> (hearing needs no facing).</summary>
    public bool? ScriptCanHear(string listener, string source) =>
        ScriptAware(listener, source) ? Hear(listener, source, Loudness.Normal).Excess == 0 : null;

    // What both script checks need: facts of both ends, a line-of-fire map, and for the hero as the observer no prowling target (its margin is not built, ARC-SCRIPT-1773) and not itself.
    private bool ScriptAware(string from, string to) =>
        Find(from) is not null && Find(to) is { } target && _scene.LineOfFire() is not null && (from != Pc || (to != Pc && !HeroSeesProwler(to, target)));

    // The hero's own check reads the prowling margin of its target (0x4C62E0 with the target as the prowler: ledger AW4); this host builds it for a concealed hero toward an NPC, and for a concealed follower toward an NPC observer, not toward the hero:
    // a concealed target and an NPC with the prowling bit of its own flags (0xDA bit 0x1) refuse.
    private bool HeroSeesProwler(string to, HostilityCritter target) =>
        target.Concealed || (CritterFlagsOf(to, Fields(to)?.Critter?.Flags ?? 0) & ProwlingCritter) != 0;

    // The observer's rotation for a sight check: the turned one when the caller gives it, else the hero's own facing (<see cref="AreaAiScene.HeroRotation"/>, ARC-SCRIPT-1773) or the NPC's or companion's (ARC-RENDER-5654, <see cref="FacingOf(string)"/>).
    private int ObserverRotation(string observer, NeighborDirection? facing) =>
        facing is { } turned ? GridActorMath.Octant(turned)
        : GridActorMath.Octant(FacingOf(observer) ?? NeighborDirection.XPlus);

    // ARC-SCRIPT-1773 (AW2, 0x45D800): the observer refused for being down: unconscious, and the dead hero (0x4AF260 starts with that test; the hero's dead state is a fact the rules have no field for).
    private static bool Down(string observer, HostilityCritter? facts) => facts?.Unconscious == true || (observer == Pc && facts?.Dead == true);

    private AwarenessResult SeeFacing(string observer, string target, NeighborDirection? facing)
    {
        if (Tile(observer) is not { } at || Tile(target) is not { } there || _scene.LineOfFire() is not { } map) return new(AwarenessRules.NotPerceived, AwarenessReason.State);
        var facts = ObserverFound(observer);
        var stunned = Stunned(observer);
        var blinded = observer == Pc ? (HeroLifeState()?.Conditions.HasFlag(LifeConditions.Blinded) ?? false) || (_session.QueryObjectFlags(Pc).Critter(0) & unchecked((int)BlindedCritter)) != 0 : Blinded(observer);
        var rotation = ObserverRotation(observer, facing);
        var sleeping = observer == Pc ? (_session.QueryObjectFlags(Pc).Critter(0) & unchecked((int)SleepingFlag)) != 0 : facts?.Asleep ?? false;
        var sight = new SightFacts
        {
            Perception = Math.Clamp(facts?.Perception ?? 0, 0, AwarenessRules.MaxPerception),
            Rotation = rotation,
            // ARC-AI-1519 (VBG8): the refusal flags 0x10A0 are stunned 0x20, blinded 0x80 and sleeping 0x1000, not paralysis 0x40; Perception 20 or more (0x4B0EE0) sees the invisible.
            Stunned = stunned, Blinded = blinded, Sleeping = sleeping, Unconscious = Down(observer, facts),
            ExtraordinaryPerception = (facts?.Perception ?? 0) >= AwarenessRules.ExtraordinaryPerceptionMin,
            TargetInvisible = Find(target) is { } seen && (seen.ObjectInvisible || seen.InvisibleSpell), DetectsInvisible = facts?.DetectsInvisible ?? false,
            // The margin is read only where the sight check gets as far as Perception (not for a stunned, blinded, sleeping or unconscious observer, nor one facing away).
            ProwlingMargin = !Down(observer, facts) && !sleeping && !stunned && !blinded && AwarenessRules.Faces(at, rotation, there)
                ? ProwlingMargin(observer, target, at, there, facts, map, true) : 0,
        };
        var (offsetX, offsetY) = ObserverOffset(observer);
        return AwarenessRules.See(sight, at, offsetX, offsetY, there, map, _session.Rules.Combat);
    }

    /// <summary>
    /// ARC-AI-1518 (ledger AW4, AW5): the margin 0..100 by which a concealed hero lowers the observer's
    /// Perception in one sight or hearing check, from the session's stealth facts (<see cref="GameSessionOwner.HeroProwlingMargin"/>) and
    /// the observer's own: its conditions, dark sight, the light at the hero, and for sight the line from the observer to the hero (a
    /// blocker hides the prowler, else the line's cover). ARC-AI-1560: the same for a concealed follower as the target, from its own
    /// prowling level and training, light and worn armour (<see cref="GameSessionOwner.NpcProwlingMargin"/>); a follower with no sheet or
    /// build here gives 0. 0 for a target that is not concealed.
    /// </summary>
    private int ProwlingMargin(string observer, string target, CellCoord at, CellCoord there, HostilityCritter? facts, ILineOfFireMap<AreaObjectRecord> map, bool seeing)
    {
        if (observer == Pc || observer == target) return 0;
        SessionNpcProwler? prowler = null;
        if (target == Pc)
        {
            if (!_session.IsConcealed(SessionCombatant.Hero)) return 0;
        }
        else
        {
            if (!_session.IsConcealed(SessionCombatant.Critter(target)) || Build(target) is not { } build || _scene.Shared.NpcSheet(target) is not { } sheet) return 0;
            prowler = new(build, sheet.Loaded, sheet.Modifiers);
        }
        var perception = Math.Clamp(facts?.Perception ?? 0, 0, AwarenessRules.MaxPerception);
        var (offsetX, offsetY) = ObserverOffset(observer);
        var trace = seeing ? LineOfFireRules.Trace(at, offsetX, offsetY, there, map, _session.Rules.Combat) : null;
        var state = LifeState(observer);
        var conditions = (facts is { Stunned: true } && Paralysed(observer) ? SkillTargetConditions.Paralyzed : 0)
            | (facts?.Unconscious == true ? SkillTargetConditions.Unconscious : 0)
            | (state?.Conditions.HasFlag(LifeConditions.Stunned) == true ? SkillTargetConditions.Stunned : 0)
            | (facts?.Asleep == true ? SkillTargetConditions.Sleeping : 0);
        var observerFacts = new SkillDifficultyFacts
        {
            TargetConditions = conditions,
            Light = Math.Clamp(CellLight(there), 0, AttackRules.MaxLightLevel),
            ObserverDarkSight = ((Fields(observer)?.Critter?.Flags2 ?? 0) & DarkSight2) != 0,
        };
        if (trace is not null) observerFacts = AwarenessRules.WithProwlerLine(observerFacts, trace);
        return (prowler is null ? _session.HeroProwlingMargin(perception, observerFacts, seeing) : _session.NpcProwlingMargin(prowler, perception, observerFacts, seeing)).Margin;
    }

    /// <summary>
    /// ARC-AI-1520 (ledger AW18, VBG9): the observer's pixel offset (object fields 3 and 4) that the original adds to the start of the sight line
    /// and the sound line (ledger RA7, VB3-16, VB3-18): the offset of its map data plus, for an NPC the host walked, the screen shift its
    /// step has left (the pose's shift less the projection of its cell from the T0 cell, <see cref="AreaCritterLights.Stand"/>). The hero and an
    /// NPC this host does not walk stand at their cell centre (0, 0) unless the scene tracks them (ARC-AI-1605: <see cref="AreaAiScene.ObserverStep"/>, the hero's step offset and a companion's).
    /// </summary>
    private (int X, int Y) ObserverOffset(string observer)
    {
        // ARC-AI-1605: the hero and a companion have no map-data offset here (the hero has no row; a companion's template does not carry its own): their offset is the rest of the step they are walking.
        if (!_npcs.TryGetValue(observer, out var npc)) return _scene.ObserverStep(observer) ?? (0, 0);
        var (offsetX, offsetY) = npc.MapOffset;
        if (Movers.PoseOf(observer, _nowMs) is not { } pose) return (offsetX, offsetY);
        // ARC-RENDER-5143: the lines start at the goal machine's cell (Tile), so the offset is taken from that cell, not from the cell under the anchor the pose names.
        var held = Movers.CellOf(observer, npc.Origin);
        var stood = AreaCritterLights.Stand(npc.Origin.X, npc.Origin.Y, offsetX, offsetY, pose with { CellX = held.X, CellY = held.Y });
        return (stood.OffsetX, stood.OffsetY);
    }

    /// <summary>ARC-COMBAT-1934: the pixel offset a shooter's or caster's line of fire starts at (<see cref="ObserverOffset"/>); (0, 0) for an NPC this host does not walk and for a hero or companion the scene does not track.</summary>
    public (int X, int Y) ShooterOffset(string id) => ObserverOffset(id);

    public AwarenessResult Hear(string observer, string target, Loudness loudness)
    {
        if (Tile(observer) is not { } at || Tile(target) is not { } there || _scene.LineOfFire() is not { } map) return new(AwarenessRules.NotPerceived, AwarenessReason.State);
        var facts = ObserverFound(observer);
        var stunned = Stunned(observer);
        var sleeping = observer == Pc ? (_session.QueryObjectFlags(Pc).Critter(0) & unchecked((int)SleepingFlag)) != 0 : facts?.Asleep ?? false;
        var hearing = new HearingFacts
        {
            Perception = Math.Clamp(facts?.Perception ?? 0, 0, AwarenessRules.MaxPerception),
            // ARC-AI-1519 (VBG8): hearing refuses critter flag 0x20 only; a paralysed observer still hears.
            Stunned = stunned, Sleeping = sleeping, Unconscious = Down(observer, facts),
            ProwlingMargin = facts is { Unconscious: false } && !Down(observer, facts) && !stunned ? ProwlingMargin(observer, target, at, there, facts, map, false) : 0,
        };
        var (offsetX, offsetY) = ObserverOffset(observer);
        return AwarenessRules.Hear(hearing, at, offsetX, offsetY, there, loudness, new SoundMap(map), _session.Rules.Combat);
    }
}
