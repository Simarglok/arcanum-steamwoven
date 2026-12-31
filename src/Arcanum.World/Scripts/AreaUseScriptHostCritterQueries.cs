// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Magic;

namespace Arcanum.World;

public sealed partial class AreaUseScriptHost
{
    /// <summary>
    /// ARC-SCRIPT-050 (GA2, GA3): what get area stores for any object of a run on the shown map, the current map of the original: the shown
    /// map's map-list area when it is not 0, else 0 unless the shown map is the start map, where the original places the object by its
    /// location (the nearest area whose town map is the object's sector's, 0x4CB630; ARC-DEV-178, <see cref="AreaScriptWorld.StartMapAreaAt"/>).
    /// Null (the line fails) when the world gives no map-list row (outside map mode), and on the start map when the object has
    /// no place here or the world cannot answer for its sector.
    /// </summary>
    public int? AreaOf(ScrObjectRef obj) => _world?.MapArea() is not { } map ? null
        : map.Area != 0 ? map.Area
        : !map.StartMap ? 0
        : Place(obj) is { } cell ? _world.StartMapAreaAt(cell) : null;

    /// <summary>ARC-DEV-157 (GS1, GS3): the PC's stat by the original's number from the session hero (<see cref="GameSessionOwner.QueryHeroScriptStat"/>), an NPC's of the shown map as <see cref="NpcStat"/>;
    /// null (the line fails) for any other object and for a stat that is not held.</summary>
    public int? EffectiveStat(ScrObjectRef obj, int stat) =>
        stat == PoisonStat ? Vitals(obj)?.Poison is { } poison ? Math.Clamp(poison, 0, Arcanum.Simulation.Combat.LifeLimits.MaxPoisonLevel) : null
        : IsPc(obj) ? _session.QueryHeroScriptStat(stat) : NpcStat(obj, stat);

    // ARC-SCRIPT-3894 (GS5, GS6): the stat of an NPC of the shown map (a follower of the party among them) from the world's stored stats and the session's effect list
    // (GameSessionOwner.QueryNpcScriptStat). The aptitude adds the adjustment of the sector the NPC stands in, so an NPC without a place has none.
    private int? NpcStat(ScrObjectRef obj, int stat)
    {
        if (!OnShownMap(obj) || _world?.NpcStats(obj.Code) is not { } npc) return null;
        var sector = 0;
        if (stat == Arcanum.Session.GameSessionOwner.ScriptStatAptitude)
        {
            if (Place(obj) is not { } cell) return null;
            sector = _world.SectorAptitude(cell);
        }
        return _session.QueryNpcScriptStat(obj.Code, npc.Target, npc.Stats, stat, sector);
    }

    /// <summary>ARC-SCRIPT-4009: what an item event's run needs of an NPC of the shown map (<see cref="SessionItemCritter"/>); null for another map or without combat values.</summary>
    public SessionItemCritter? ScriptCritter(ScrObjectRef npc) =>
        OnShownMap(npc) && _world?.NpcStats(npc.Code) is { } known ? new(known.Target, known.Stats) : null;

    /// <summary>ARC-SCRIPT-1481 (VT5): the stat number of the poison level (24). The getter (0x4B0490) adds the object's effects to the base level and clamps to 0..1000 (the range tables 0x5B5194 and 0x5B5204); no installed effect changes it (ledger PZ6).</summary>
    public const int PoisonStat = 24;

    // ARC-SCRIPT-1481: the vitals of the PC (the session's life) or of an NPC of the shown map (the world's answer); null for any other object.
    private AreaScriptVitals? Vitals(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryHeroLife() is { } life ? new(life.Status.HitPoints, life.Status.MaxHitPoints, life.Status.Fatigue, life.Status.MaxFatigue, life.Record.State.PoisonLevel) : null;
        if (Gone(obj) is { } gone) return gone.Vitals;
        return StandsHere(obj) ? _world?.Vitals(obj.Code) : null;
    }

    /// <summary>ARC-SCRIPT-1481 (VT1): get hit points, the current and the maximum of the PC or of an NPC of the shown map; null for another object (not modelled).</summary>
    public (int Current, int Maximum)? HitPoints(ScrObjectRef obj) => Vitals(obj) is { } v ? (v.HitPoints, v.MaxHitPoints) : null;

    /// <summary>ARC-SCRIPT-1481 (VT2): get fatigue points, as <see cref="HitPoints"/>.</summary>
    public (int Current, int Maximum)? FatiguePoints(ScrObjectRef obj) => Vitals(obj) is { } v ? (v.Fatigue, v.MaxFatigue) : null;

    /// <summary>ARC-SCRIPT-1481 (VT4, ledger WE2, EQ9): the item's power ratio for the PC or NPC that holds it, <see cref="Arcanum.Simulation.Equipment.EquipmentRules.EffectivePowerRatio"/> of its complexity and the owner's aptitude (stat 16, clamped to the
    /// aptitude range); 100 for an owner the host holds a row for that is neither (ARC-SCRIPT-1662); null for an owner it has no row for, an NPC whose aptitude is not known, or an item the host does not know. ARC-SCRIPT-1562: a hero's worn item is read as the session has it (<see cref="GameSessionOwner.QueryWornPowerRatio"/>, the helper of the deferred item calls; a made item has no row), the
    /// rest of the items by their row; an NPC of the shown map has its aptitude from the world (<see cref="AreaScriptWorld.Aptitude"/>).</summary>
    public int? PowerRatio(ScrObjectRef item, ScrObjectRef owner)
    {
        if (IsPc(owner) && _session.QueryWornPowerRatio(item.Code) is { } worn) return worn;
        if (ComplexityOf(item) is not { } complexity || CritterAptitude(owner) is not { } holder) return null;
        // ARC-SCRIPT-1662 (WE2, CP8; exe 0x4614A0, 0x461540): an owner that is neither the PC nor an NPC (a container, scenery, an item) has its complexity as the item's power, so the ratio is 100 whatever the complexity (0 reads 100 as well).
        var limits = Arcanum.Simulation.Equipment.EquipmentLimits.MaxMagnitude;
        if (complexity < -limits || complexity > limits) return null;
        if (!holder.Critter) return 100;
        if (holder.Aptitude is not { } aptitude) return null;
        return Arcanum.Simulation.Equipment.EquipmentRules.EffectivePowerRatio(complexity, Math.Clamp(aptitude, Arcanum.Simulation.Equipment.EquipmentLimits.MinAptitude, Arcanum.Simulation.Equipment.EquipmentLimits.MaxAptitude));
    }

    /// <summary>
    /// ARC-SCRIPT-1562 (CP7, exe read 2026-11-13: action 80 at 0x44933F, 0x461620; <see cref="Arcanum.Simulation.Combat.AttackRules.MagickCancelChance"/>): the chance in percent that the target's aptitude cancels the item for the attacker: 0 unless both
    /// are a PC or an NPC (the original's type test of 0xF and 0x10); the aptitudes are the PC's of the session and an NPC's of the world. Null for an item without a row here, an NPC whose aptitude the world does not give, or an object the host has no row for.
    /// </summary>
    public int? MagickCancelPercent(ScrObjectRef item, ScrObjectRef attacker, ScrObjectRef target)
    {
        // The original's order: the attacker's type, then the target's (neither a critter: no chance, whatever the item); only then the aptitudes. A critter's aptitude is the attack path's, clamped to the aptitude range.
        if (CritterAptitude(attacker) is not { } from) return null;
        if (!from.Critter) return 0;
        if (CritterAptitude(target) is not { } to) return null;
        if (!to.Critter) return 0;
        if (ComplexityOf(item) is not { } complexity || from.Aptitude is not { } a || to.Aptitude is not { } b) return null;
        var (min, max) = (Arcanum.Simulation.Equipment.EquipmentLimits.MinAptitude, Arcanum.Simulation.Equipment.EquipmentLimits.MaxAptitude);
        return Arcanum.Simulation.Combat.AttackRules.MagickCancelChance(complexity, Math.Clamp(a, min, max), Math.Clamp(b, min, max));
    }

    private const uint AnimalCritterFlag = 0x8;

    /// <summary>
    /// ARC-SCRIPT-1562 (CP9, exe read 2026-11-13: condition 37 at 0x4451B0 case 0x25): whether the object is an NPC with the animal critter flag (0xDA bit 0x8) as the session has it (<see cref="GameSessionOwner.QueryObjectFlags"/> over the row's stored flags); false for the PC and
    /// any other object type; null for an object this host has no row for or one whose fields do not read.
    /// </summary>
    public bool? IsAnimal(ScrObjectRef obj) => NpcCritterBit(obj, AnimalCritterFlag);

    // ARC-SCRIPT-1733: whether a critter-flag bit (field 0xDA) is set on an NPC as the session has the flags (the stored flags of the row under the written ones); false for the PC and any other object type (the original tests the object type 0x10 first); null for an object this
    // host has no row for or one whose fields do not read.
    private bool? NpcCritterBit(ScrObjectRef obj, uint bit)
    {
        if (IsPc(obj)) return false;
        if (Row(obj) is not { } row) return null;
        if (row.Type != NpcType) return false;
        return Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields?.Critter is { } critter
            ? (unchecked((uint)_session.QueryObjectFlags(obj.Code).Critter(unchecked((int)critter.Flags))) & bit) != 0 : null;
    }

    /// <summary>
    /// ARC-SCRIPT-1661 (CP11): whether the object is a PC or an NPC with the combat-mode bit (critter flags 0xDA bit 0x40000) as the session has it (<see cref="GameSessionOwner.QueryCombatMode"/>: the hero's, or the NPC's by entity); false for any other object type; null for an object
    /// this host has no row for.
    /// </summary>
    /// <remarks>Exe read 2026-11-13: condition 31 at 0x4451B0 case 0x1f, the test 0x4B3D50.</remarks>
    public bool? IsInCombat(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryHero() is not null && _session.QueryCombatMode(SessionCombatant.Hero);
        if (Row(obj) is not { } row) return null;
        return row.Type == NpcType && _session.QueryCombatMode(SessionCombatant.Critter(obj.Code));
    }

    /// <summary>
    /// ARC-SCRIPT-1661 (CP12), ARC-SCRIPT-1705, ARC-SCRIPT-2574: this host adjusts the alignment (stat 19) of the hero, which the session stores as a base stat, and of an NPC row it reads: one of the shown map or of another map it was given, or a critter created at run time
    /// (the entry the stat setter writes into the NPC's stored base stats, kept as the written entry <c>npc.stat.19</c>; <see cref="NpcStoredAlignment"/>); every other stat and a scenery, portal or container stop the dispatch as not modelled.
    /// </summary>
    /// <remarks>Exe read 2026-11-13: action 137 at 0x447220 case 0x89, base stat 0x4B0740, stat setter 0x4B0980 with the range tables 0x5B5194 and 0x5B5204.</remarks>
    public bool CanAdjustStat(ScrObjectRef obj, int stat) =>
        stat == AreaScriptStory.AlignmentStat && (IsPc(obj) ? _session.QueryHero() is not null : NpcStoredAlignment(obj) is not null);

    // ARC-SCRIPT-1705, ARC-SCRIPT-2574: the stored base alignment (0x4B0740) of an NPC row (the shown map's, another given map's or a created critter's) with the entries the session wrote over the row's fields; null for an object that is no NPC, one with no row here, or fields that do not read.
    private int? NpcStoredAlignment(ScrObjectRef obj)
    {
        if (Row(obj) is not { } row || row.Type != NpcType) return null;
        var stats = AreaWrittenCritterFields.Read(_session, row)?.Critter?.BaseStats;
        return stats is { Count: Arcanum.Session.SessionCritterIndexedWrites.StatCount } ? stats[AreaScriptStory.AlignmentStat] : null;
    }

    /// <summary>ARC-SCRIPT-5099 (ledger SQ17 step 3, IV18; 0x4C4E60): the quest giver's reaction change of a set PC quest state in a run: the giver is the run's attachee, an NPC of the shown map; a quest now Accepted lifts
    /// its reaction toward the hero to 41 when it is lower, one now Completed adds 10 (the dialog's QU rule). Any other giver (an item, a tile, an NPC with no AI host here) is left as it is, as the original's type test does.</summary>
    internal bool QuestGiverReaction(ScrObjectRef giver, SessionQuestState now)
    {
        // A refused reaction write is not a refusal of the run (the quest is already stored; the dialog path reports it as indeterminate): the AI host's answer is the trace only.
        if (_world?.ScriptReaction is not { } react || !StandsHere(giver)) return true;
        if (now == SessionQuestState.Accepted)
        {
            if (_world.StandardReaction(giver.Code) is not { } current || current >= Arcanum.Simulation.Reaction.ReactionRules.AcceptedQuestReaction) return true;
            LastReaction = react(giver.Code, Arcanum.Simulation.Reaction.ReactionRules.AcceptedQuestReaction, true);
        }
        else LastReaction = react(giver.Code, Arcanum.Simulation.Reaction.ReactionRules.CompletedQuestBonus, false);
        return true;
    }

    // ARC-SCRIPT-1705, ARC-SCRIPT-2574 (0x4B0980 for an NPC, stat 19): the stored base alignment plus the number, clamped to -1000..1000, written as the object's base stat; the followers' re-check is the PC's only, so none is armed. A request the session refuses refuses the run.
    internal bool AdjustNpcStat(ScrObjectRef who, int stat, int delta)
    {
        if (stat != AreaScriptStory.AlignmentStat || NpcStoredAlignment(who) is not { } stored) return false;
        var next = (int)Math.Clamp((long)stored + delta, AreaCompanionData.MinAlignment, AreaCompanionData.MaxAlignment);
        if (next == stored) return true;
        // The record is kept on the NPC's own map (a created critter's is the shown one); the written entries are read by identity wherever the NPC stands.
        return _session.WriteCritterStat(_session.Version, new SessionMapId(StateMap(who)), AreaConversationState.EntityId(Row(who)!), AreaScriptStory.AlignmentStat, next).Disposition != GameSessionDisposition.Rejected;
    }

    private const uint ProwlingCritterFlag = 0x1, UndeadCritterFlag = 0x4, InvulnerableObjectFlag = 0x400000, InvisibleSpellFlag = 0x1,
        SummonedSpellFlag = 0x4000, NoStrayNpcFlag = 0x8000, AssociateBlockingObjectFlags = 0x102;

    // Object field 0x18 (obj_f_aid, slot 23): the art id the object was built with, which a polymorph does not change (the current art is field 1).
    private const int BaseArtSlot = 23;

    /// <summary>ARC-SCRIPT-1733 (CS1, exe read 2026-11-13: condition 10 at 0x4451B0, 0x4C0C40): met before, of an NPC toward the PC: the same object twice is true; a second object that is not the PC or a first that is not an NPC is false; else whether the NPC's reaction memory holds the PC
    /// in a remembered slot (<see cref="SessionReaction.MetBefore"/>), which the conversation slot is not, so it is false during the first talk. Null for an NPC this host has no row for.</summary>
    public bool? MetPcBefore(ScrObjectRef npc, ScrObjectRef pc)
    {
        if (npc == pc) return true;
        if (!IsPc(pc) || IsPc(npc)) return false;
        if (Row(npc) is not { } row) return null;
        return row.Type == NpcType && _session.QueryReactionRecord(npc.Code) is { MetBefore: true };
    }

    /// <summary>ARC-SCRIPT-2505 (ledger GR1): get reaction of the first object toward the second. A first object that is no NPC (the PC, or a row of the shown map that is not an NPC) gives 50 whatever the second object is: the
    /// enemy-list test reads only an NPC's list and the type tests that follow end at 50 (Kerghan's script 1105 line 57 loops over the vicinity, which holds the PC). An NPC of the shown map toward the PC is the standard effective reaction
    /// the world reads for it (the AI host's, the same session query the dialog's reaction conditions read), whether or not it is a dialog speaker. Null (not modelled) for a first object this host has no row for, an NPC toward a second
    /// object that is not the PC (its enemy list is not read here), or a world without the answer.</summary>
    public int? ReactionOf(ScrObjectRef npc, ScrObjectRef pc)
    {
        if (IsPc(npc)) return NonNpcReaction;
        if (Row(npc) is not { } row) return null;
        if (row.Type != NpcType) return NonNpcReaction;
        return IsPc(pc) ? _world?.StandardReaction(npc.Code) : null;
    }

    private const int NonNpcReaction = 50;

    /// <summary>ARC-SCRIPT-1733 (CS2, case 15): bit 0x1 of the spell flags (<see cref="SpellFlags"/>, field 0x14) of any object, the flags the session's spells wrote included.</summary>
    public bool? IsInvisible(ScrObjectRef obj) => SpellFlags(obj) is { } flags ? (unchecked((uint)flags) & InvisibleSpellFlag) != 0 : null;

    /// <summary>ARC-SCRIPT-1733 (CS3, case 25 → 0x4AF210 → 0x4AAB00): an NPC whose danger state is surrender (the fleeing bit 0x10 is read first and wins, then critter flag 0x4000), the session's danger record; false for the PC and any other object type.</summary>
    public bool? IsSurrendered(ScrObjectRef obj)
    {
        if (IsPc(obj)) return false;
        if (Row(obj) is not { } row) return null;
        return row.Type == NpcType && _session.QueryDanger(obj.Code).State == Arcanum.Simulation.Ai.DangerState.Surrender;
    }

    /// <summary>
    /// ARC-SCRIPT-1733 / ARC-SCRIPT-1773 (CS4, case 26 → 0x4C1110, 0x460460): an NPC is in dialog while its conversation slot (entry 0 of the reaction-PC array, field 0x129) holds the PC: the session's reaction record. Every other object type, and the PC, goes to the dialog layer's callback
    /// (0x460460 → 0x567400 → 0x567420: in single player always the dialog slot 0 of the PC, whichever object was named), which returns the slot's word +0x1850: 1 from the dialog start (0x567460, after the NPC's conversation slot opened) until its close (0x5678D0,
    /// 0x567A20), else 0. The session's conversation slots tell the same span (<see cref="GameSessionOwner.QueryDialogOpen"/>: the conversation host opens an NPC's slot at the start and closes it at every exit), so a scenery or item answers as the PC does. Null for an object this host
    /// has no row for.
    /// </summary>
    public bool? IsInDialog(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryDialogOpen();
        if (Row(obj) is not { } row) return null;
        return row.Type == NpcType ? _session.QueryReactionRecord(obj.Code) is { InConversation: true } : _session.QueryDialogOpen();
    }

    /// <summary>ARC-SCRIPT-1733 / ARC-SCRIPT-1773 (CS5): sight (0x4AF260) of an NPC of the shown map or the PC toward an NPC of it or the PC, through the AI host (<see cref="AreaScriptWorld.CanSee"/>); null for any other pair.</summary>
    public bool? CanSee(ScrObjectRef observer, ScrObjectRef target) => Perceives(observer, target, _world?.CanSee);

    /// <summary>ARC-SCRIPT-1733 / ARC-SCRIPT-1773 (CS6): hearing (0x4AF470 at the normal loudness 1) of an NPC of the shown map or the PC toward an NPC of it or the PC, through the AI host (<see cref="AreaScriptWorld.CanHear"/>); null for any other pair.</summary>
    public bool? CanHear(ScrObjectRef listener, ScrObjectRef source) => Perceives(listener, source, _world?.CanHear);

    private bool? Perceives(ScrObjectRef from, ScrObjectRef to, Func<string, string, bool?>? check)
    {
        if (check is null || (!IsPc(from) && !StandsHere(from))) return null;
        if (!IsPc(to) && !StandsHere(to)) return null;
        return check(IsPc(from) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : from.Code, IsPc(to) ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : to.Code);
    }

    /// <summary>ARC-SCRIPT-1733 (CS7, case 30): object flag 0x400000 (field 0x13) of any object: the PC's and an NPC's as the session has them (the stored flags under the written ones), another row's as stored; null for an object this host has no row for.</summary>
    public bool? IsInvulnerable(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryHero() is null ? null : (unchecked((uint)_session.QueryObjectFlags(AreaScriptHost.PcCode).Object(0)) & InvulnerableObjectFlag) != 0;
        if (Row(obj) is not { } row) return null;
        var stored = unchecked((int)(Number(row, ObjectFlagsSlot) ?? 0));
        return (unchecked((uint)(row.Type == NpcType ? _session.QueryObjectFlags(obj.Code).Object(stored) : stored)) & InvulnerableObjectFlag) != 0;
    }

    /// <summary>ARC-SCRIPT-1733 (CS8, case 38): an NPC with the undead critter flag (0xDA bit 0x4); false for the PC and any other object type.</summary>
    public bool? IsUndead(ScrObjectRef obj) => NpcCritterBit(obj, UndeadCritterFlag);

    /// <summary>ARC-SCRIPT-1733 (CS9, case 51 → 0x45EDE0): the prowling bit (0xDA bit 0x1) of a PC or an NPC, which the session keeps as concealment of the hero and of its followers (<see cref="GameSessionOwner.IsConcealed"/>); an NPC also reads prowling when its stored critter flags hold the bit; false for any other object type.</summary>
    public bool? IsProwling(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryHero() is not null && _session.IsConcealed(SessionCombatant.Hero);
        if (Row(obj) is not { } row) return null;
        return row.Type == NpcType && (_session.IsConcealed(SessionCombatant.Critter(obj.Code)) || NpcCritterBit(obj, ProwlingCritterFlag) == true);
    }

    /// <summary>ARC-SCRIPT-1772 (CQ1, exe read 2026-11-13: action 38 at 0x447220 case 0x26, 0x45D010): an NPC's social class (field 0x128, the map data's; no script or action writes it), 0 for the PC and any other object type; null for an object this host has no row for.</summary>
    public int? SocialClassOf(ScrObjectRef obj) => NpcField(obj, row => row.EffectiveFields.FirstOrDefault(field => field.Slot == SocialClassSlot) is { Presence: AreaPresence.Value, Number: { } n } && n is >= int.MinValue and <= int.MaxValue ? (int)n : 0);

    /// <summary>ARC-SCRIPT-1772 (CQ2, case 0x27, 0x45D290): an NPC's origin (field 0x123) as it is now, a dialog action's set origin over the map data's (<see cref="AreaConversationHost.Scope(AreaObjectRecord, GameSessionOwner)"/>), 0 for the PC and any other object type; null for an object this host has no row for.</summary>
    public int? OriginOf(ScrObjectRef obj) => NpcField(obj, row => AreaConversationHost.Scope(row, _session).Origin);

    /// <summary>ARC-SCRIPT-1772 (CQ3, case 0x59, 0x45D080): an NPC's faction (field 0x124) as it is now, a script's set faction over the map data's (<see cref="Faction"/>), 0 for the PC and any other object type; null for an object this host has no row for.</summary>
    public int? FactionOf(ScrObjectRef obj) => NpcField(obj, row => AreaConversationHost.Scope(row, _session).Faction);

    /// <summary>
    /// ARC-SCRIPT-2326 (ledger AR1–AR3, exe read 2026-11-16) and ARC-SCRIPT-2342 (AR2, AR7): get armor (32), the armour part of the object's current art id. A critter's current art is rewritten by the wield hooks when body armour (slot 1006)
    /// goes on or off and by a Trait polymorph, so the answer follows what the session did to the critter, not the stored art alone. The PC: a polymorphed hero (monster art, armour bits 0, nothing can be worn) 0; else the armour part of the use art of the body armour
    /// it wears (<see cref="AreaScriptWorld.BodyArmorUseArt"/>, null when not read: not modelled), 0 bare. An NPC: polymorphed (<see cref="GameSessionOwner.QueryTraitArt"/>) 0; one the session dressed (<see cref="GameSessionOwner.QueryNpcWorn"/>, a regeneration's best items,
    /// the barter and loot windows) the part its body armour gives (<see cref="Arcanum.Simulation.Equipment.BodyArmorArtRules.WornArt"/> over its stored art: 0 bare, an item whose part the art type cannot hold is refused and the part stays 0), null when the world does not read it;
    /// any other row from its stored current art (field 1, slot 0), 0 for an art that is no critter's or monster's (items, scenery, unique NPCs); null for an object this host has no row for or one whose row holds no current art.
    /// </summary>
    public int? ArmorOf(ScrObjectRef obj)
    {
        if (IsPc(obj))
        {
            if (_session.QueryHero() is null) return null;
            // A polymorphed hero wears a monster body with its armour part 0 (the apply takes every worn item off; the wear check refuses a polymorphed critter): AR7.
            if (_session.QueryTraitArt(SessionSpellCaster.Hero) is not null) return 0;
            // Bare: underwear (part 0). Worn: the use art's armour part, which the world's hero body reads; not read there: not modelled.
            var part = 0;
            if (_session.QueryEquipment().Worn.Any(item => item.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Armor))
            {
                if (_world?.BodyArmorUseArt() is not { } use) return null;
                part = Arcanum.Simulation.Equipment.BodyArmorArtRules.ItemArmor(use);
            }
            return Arcanum.Simulation.Sound.SoundCueRules.CritterArtArmor(Arcanum.Simulation.Equipment.BodyArmorArtRules.WithArmor(Arcanum.Simulation.Equipment.BodyArmorArtRules.CritterArt << 28, part));
        }
        if (Row(obj) is not { } row || Number(row, CurrentArtSlot) is not { } art) return null;
        var stored = unchecked((uint)art);
        if (row.Type == NpcType)
        {
            // The apply of a Trait polymorph takes the worn items off and writes a monster art (field 1); the stored base art (0x18) stays. The monster art's armour bits start at 0 (inferred, TR-reads of AR7).
            if (_session.QueryTraitArt(obj.Code) is not null) return 0;
            if (_session.QueryNpcWorn(obj.Code) is { } dressed)
            {
                // The insert and removal of a wear slot run the hooks for an NPC as for the PC: the art took the armour part of the body armour the NPC wears now (0 when none).
                var wearsArmor = dressed.Worn.Any(item => item.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Armor);
                if (!wearsArmor) return Arcanum.Simulation.Sound.SoundCueRules.CritterArtArmor(Arcanum.Simulation.Equipment.BodyArmorArtRules.WornArt(stored, stored, null)!.Value);
                // The record says armour is worn: a world that finds none (an item whose fields are not read yet, a broken one) is not modelled rather than bare.
                if (_world?.NpcBodyArmor(obj.Code) is not { UseArt: { } } worn) return null;
                var wornArt = Arcanum.Simulation.Equipment.BodyArmorArtRules.WornArt(stored, stored, worn.UseArt);
                // A refused wield (an art type that cannot hold the part) leaves the part the clear before it wrote: 0.
                return Arcanum.Simulation.Sound.SoundCueRules.CritterArtArmor(wornArt ?? Arcanum.Simulation.Equipment.BodyArmorArtRules.WithArmor(stored, 0));
            }
        }
        // ARC-SCRIPT-2351 (AR8): an NPC the session never dressed whose map-data body armour was taken off since (a script take or steal, loot, a break): the removal's wield-off hook set the part to 0 (AR2), which the stored art does not show.
        if (row.Type == NpcType && _session.QueryNpcBodyArmorTakenOff(obj.Code))
            return 0;
        return Arcanum.Simulation.Sound.SoundCueRules.CritterArtArmor(stored);
    }

    /// <summary>
    /// ARC-SCRIPT-3528 (ledger MSC3, MSC4): get weapon type (70). The item on the weapon location of the PC (the session's worn weapon, its use art as <see cref="AreaScriptWorld.HeroWeaponUseArt"/> reads it) or of an NPC of the
    /// shown map (<see cref="AreaScriptWorld.NpcWeapon"/>): 1 with none, else bits 6..9 of the use art fragment. Null (not modelled) for any other object, an NPC the world does not know and a weapon whose use art is not read.
    /// </summary>
    public int? WeaponType(ScrObjectRef obj)
    {
        uint? use;
        if (IsPc(obj))
        {
            if (_session.QueryHero() is null) return null;
            if (!_session.QueryEquipment().Worn.Any(item => item.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon)) return NoItemWeaponType;
            use = _world?.HeroWeaponUseArt();
        }
        else
        {
            if (Row(obj) is not { } row || row.Type != NpcType || _world?.NpcWeapon(obj.Code) is not { } held) return null;
            if (!held.Wields) return NoItemWeaponType;
            use = held.UseArt;
        }
        return use is { } art ? Arcanum.Data.Combat.CombatItemArt.Subtype(art) : null;
    }

    private const int ArmorType = (int)SessionItemType.Armor;

    /// <summary>ARC-SCRIPT-4067 (ledger MSC9, MSC13): the PC's gold, the session's hero pile; null (not modelled) without a hero and for any other object.</summary>
    public int? GoldHeld(ScrObjectRef obj) => IsPc(obj) && _session.QueryHero() is not null ? _session.QueryGold() : null;

    /// <summary>ARC-SCRIPT-4067 (MSC9, MSC13): adjust gold applies to the PC losing gold, the one case an installed run reaches.</summary>
    public bool CanAdjustGold(ScrObjectRef obj, int amount) => amount < 0 && IsPc(obj) && _session.QueryHero() is not null;

    /// <summary>ARC-SCRIPT-4067 (ledger MSC10): true for an object that is no PC; for the PC, whether its followers that are not forced are at least its max followers stat (15).</summary>
    public bool? HasMaxFollowers(ScrObjectRef obj)
    {
        if (!IsPc(obj)) return true;
        // The stat as the session's follow check computes it (its range is 1..7, so the original's 0 does not occur).
        if (_session.QueryHeroPartySide() is not { } side) return null;
        return _session.QueryCountedFollowers() >= side.MaxFollowers;
    }

    /// <summary>
    /// ARC-SCRIPT-4067 (ledger MSC11): whether an NPC has the wait flag (0x8): the session's wait bit of a companion record, else the NPC flags of the map data as the session left them
    /// (the AI host reads the same two). False for the PC and any other type; null for an object this host has no row of and the session does not record as waiting.
    /// </summary>
    public bool? IsWaitingForLeader(ScrObjectRef obj)
    {
        if (IsPc(obj)) return false;
        var companion = _session.QueryCompanion(obj.Code);
        if (companion.WaitBit) return true;
        // A companion carried here with no row at hand: the session's record of a follower is what is known of its flag.
        if (Row(obj) is not { } row) return companion.LedByPc ? false : null;
        if (row.Type != NpcType) return false;
        if (Number(row, NpcFlagsSlot) is not { } stored) return null;
        return (unchecked((uint)_session.QueryObjectFlags(obj.Code).Npc(unchecked((int)stored))) & WaitNpcFlag) != 0;
    }

    private const uint WaitNpcFlag = 0x8;

    /// <summary>The weapon type of a critter that holds nothing on the weapon location (the original's unarmed, ledger MSC3).</summary>
    private const int NoItemWeaponType = 1;

    /// <summary>
    /// ARC-SCRIPT-3528 (ledger MSC5, MSC6): get armor coverage (111): -1 for the PC, an object that is no item and an item that is no armour, else bits 14..16 of its inventory art. An item with a row (a held map's, or its home map's when carried here) reads it; one that stands on a
    /// prototype of the session (made or kit) reads the prototype's. Null (not modelled) for an object this host has no row or kind of, or armour whose inventory art is not read.
    /// </summary>
    public int? ArmorCoverage(ScrObjectRef item)
    {
        if (IsPc(item)) return -1;
        // An item carried here from another map reads the row of its home map, as the item field actions do (CarriedItemRow).
        if ((Row(item) ?? CarriedItemRow(item)) is { } row)
        {
            if (row.Type != ArmorType) return -1;
            return Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields?.Item is { } stored ? Arcanum.Data.Combat.CombatItemArt.Coverage(stored.InventoryArt) : null;
        }
        if (!IsPrototypeItem(item) || _session.QueryPrototypeItemKind(item.Code) is not { } kind) return null;
        if ((int)kind.Type != ArmorType) return -1;
        return _world?.Item(kind.Prototype - AreaPrototypeItems.PrototypeOffset)?.InventoryArt is { } art ? Arcanum.Data.Combat.CombatItemArt.Coverage(art) : null;
    }

    // The three getters read a field only of an object whose type is NPC (0x10) and answer 0 for any other type, the PC included.
    private int? NpcField(ScrObjectRef obj, Func<AreaObjectRecord, int> read)
    {
        if (IsPc(obj) || IsMadePile(obj)) return 0;
        if (Row(obj) is not { } row) return null;
        return row.Type == NpcType ? read(row) : 0;
    }

    /// <summary>
    /// ARC-SCRIPT-1771 (CS12, exe read 2026-11-13: condition 11 at 0x4451B0 → 0x45F460): for the PC the PC itself, else the object's leader (0x45DE00: the hero, or since ARC-SCRIPT-1842 an NPC leader; none: false). True when one of the leader's followers (the hero's party, or the NPC leader's follower array)
    /// is summoned (spell flag 0x4000), has no NPC flag 0x8000 and no animal critter flag and has neither object flag 0x102; a follower with 0x102 only logs a warning and the walk goes on. A follower this host cannot read (it has no row on the shown map) is unknown and the answer is null unless
    /// another follower decides it. The followers of a follower (0x441260 recurses) are not held by the session and are not walked.
    /// </summary>
    [OriginalFunction(0x45F460, OriginalFunctionScope.Partial)]
    public bool? HasBadAssociates(ScrObjectRef obj)
    {
        if (IsPc(obj)) { if (_session.QueryHero() is null) return null; }
        else
        {
            if (Row(obj) is not { } row) return null;
            if (row.Type != NpcType || _session.QueryLeader(obj.Code) is null) return false;
        }
        var leader = IsPc(obj) ? AreaScriptHost.PcCode : _session.QueryLeader(obj.Code)!;
        var unknown = false;
        var followers = leader == AreaScriptHost.PcCode ? _session.QueryParty().Followers.Select(f => f.Entity).ToList() : _session.QueryFollowers(leader);
        foreach (var follower in followers)
        {
            var who = new ScrObjectRef(_shownMap, follower);
            if (SpellFlags(who) is not { } spell || Row(who) is not { } followerRow) { unknown = true; continue; }
            if ((unchecked((uint)spell) & SummonedSpellFlag) == 0) continue;
            if (Arcanum.Data.Combat.CombatFieldReader.Read(followerRow).Fields?.Npc is not { } npc) { unknown = true; continue; }
            if ((unchecked((uint)_session.QueryObjectFlags(who.Code).Npc(unchecked((int)npc.Flags))) & NoStrayNpcFlag) != 0) continue;
            if (NpcCritterBit(who, AnimalCritterFlag) is not { } animal) { unknown = true; continue; }
            if (animal) continue;
            var stored = unchecked((int)(Number(followerRow, ObjectFlagsSlot) ?? 0));
            if ((unchecked((uint)_session.QueryObjectFlags(who.Code).Object(stored)) & AssociateBlockingObjectFlags) == 0) return true;
        }
        return unknown ? null : false;
    }

    /// <summary>
    /// ARC-SCRIPT-1771 (CS13, exe read 2026-11-13: condition 19 at 0x4451B0, 0x406CA0 field 0x18, 0x502700 = art type = bits 28..31, 0x503F20 = monster number = bits 23..27 of a type 0xC art): whether the base art of the object (its own art field 0x18, which a polymorph does not touch) is a monster art
    /// of that number. The PC's base art is a human critter art (class 2: its body and gender come from the character's race), so false. Null for an object this host has no row for, and for an NPC whose art field does not read.
    /// </summary>
    public bool? IsMonsterOfType(ScrObjectRef obj, int type)
    {
        if (IsPc(obj)) return _session.QueryHero() is null ? null : false;
        if (Row(obj) is not { } row) return null;
        if (Number(row, BaseArtSlot) is not { } art) return row.Type == NpcType ? null : false;
        var id = unchecked((uint)art);
        return id >> 28 == Arcanum.Simulation.Equipment.BodyArmorArtRules.MonsterArt && (int)((id >> 23) & 31) == type;
    }

    // ARC-SCRIPT-1562: what a critter-or-not object gives a magick-tech adjustment: Critter false for a row of the shown map that is neither the PC nor an NPC (no aptitude is read), else the aptitude (the PC's of the session, an NPC's of the world; null when not known).
    // Null for an object this host has no row for.
    private (bool Critter, int? Aptitude)? CritterAptitude(ScrObjectRef obj)
    {
        if (IsPc(obj)) return (true, _session.QueryHeroScriptStat(Arcanum.Session.GameSessionOwner.ScriptStatAptitude));
        if (Row(obj) is not { } row) return null;
        if (row.Type != NpcType) return (false, null);
        return (true, OnShownMap(obj) ? _world?.Aptitude(obj.Code) : null);
    }

    /// <summary>ARC-DEV-157 (GS2): the PC's dumb background (55, 74, 75); false for any other object.</summary>
    public bool IsDumbByBackground(ScrObjectRef obj) => IsPc(obj) && _session.QueryHeroDumbBackground();

    /// <summary>ARC-SCRIPT-049 (HW1): the PC's and an NPC's death as the session holds it (an NPC: its map data or a kill); null for any
    /// other object (an object's hit points are not read here) and for an object of no loaded row. ARC-WORLD-4665: the condition (0x4451B0, case 22)
    /// asks the dead test 0x45D8D0, so an NPC whose maximum fell under its damage with no death is dead (<see cref="GameSessionOwner.QueryNpcDeadByLife"/>).</summary>
    public bool? IsDead(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryHeroLife()?.Status.IsDead ?? false;
        return Row(obj) is { Type: NpcType } ? _session.QueryNpcDeadByLife(obj.Code) : null;
    }

    // ARC-MAGIC-030 (MT21b, SC1): the object's spell flags (field 20) as the original's field getter reads them for any object type: a row's effective value, and for a
    // critter the flags the session's spell components wrote over it (QueryObjectFlags); the PC has no row, its flags are the written ones. The PC of a session without a hero and
    // an object of no loaded row are unknown (null: the run stops). The body-of-element bits are written by no spell component yet (the ObjFlag component takes only the hold
    // bits), so a running body spell does not show here until it does.
    public int? SpellFlags(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryHero() is null ? null : _session.QueryObjectFlags(AreaScriptHost.PcCode).Spell(0);
        if (Row(obj) is not { } row) return null;
        var stored = unchecked((int)(Number(row, SpellFlagsSlot) ?? 0));
        return row.Type == NpcType ? _session.QueryObjectFlags(obj.Code).Spell(stored) : stored;
    }

    // SC2: the influence test 0x459380 over the session's spell runs (the run's target only: its two object lists are not modelled). The PC without a hero is asked nothing
    // (no runs); an object of no loaded row is unknown.
    public bool? IsInfluencedBy(ScrObjectRef obj, int spell)
    {
        if (!IsPc(obj) && Row(obj) is null) return null;
        return SpellRunRules.UnderInfluence(_session.QuerySpellRuns(), IsPc(obj) ? AreaScriptHost.PcCode : obj.Code, spell);
    }

    // SC3: known (0x4B1950) over the object's spell book (0x4B1AB0: a PC's or NPC's stored ranks, rank 0 for any other object).
    public bool? KnowsSpell(ScrObjectRef obj, int spell) => BookOf(obj) is { } of ? of.Book is { } book && SpellBookRules.IsKnown(book, spell) : null;

    // SC4: the mastered college (0x4B1CB0): the book's, -1 for none and for any object that is neither a PC nor an NPC.
    public int? MasteredCollege(ScrObjectRef obj) => BookOf(obj) is { } of ? of.Book?.MasteredCollege ?? SpellBookRules.NoMastery : null;

    // The spell book the original reads for the object: the hero's (null without a hero: unknown), an NPC's as the session records it, else as its map data stores it (the book
    // outside its ranges or missing fields: unknown), none for another object type (a PC or NPC type is the only one with ranks); an object of no loaded row is unknown.
    private ObjectBook? BookOf(ScrObjectRef obj)
    {
        if (IsPc(obj)) return _session.QueryHeroSpellBook() is { } hero ? new ObjectBook(hero) : null;
        if (Row(obj) is not { } row) return null;
        if (row.Type is not (NpcType or PcType)) return new ObjectBook(null);
        var book = _session.QueryNpcSpellBook(obj.Code) ?? SpellBookRules.FromFields(Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields?.Critter?.SpellTech);
        return book is null ? null : new ObjectBook(book);
    }

    // The spell book of an object that has a place in the model; Book is null for an object type with no ranks.
    private readonly record struct ObjectBook(SpellBook? Book);

    // The loaded advancement of an NPC row as its map data gives it (the effects change no sheet value), null when its fields give no admissible sheet.
    // ARC-MAGIC-1475: the base stats a spell wrote into the NPC lie over its stored ones (the sheet a script reads and the one a recruit is seeded from).
    private SessionNpcAdvancement? AdvancementOf(ScrObjectRef npc) =>
        Row(npc) is { } row && Arcanum.Data.Combat.CombatFieldReader.Read(row).Fields is { } fields
            ? AreaAdvancement.Npc(_session, npc.Code, fields, _ => null)?.Loaded : null;
    /// <summary>ARC-SCRIPT-2957 (ledger TQ32, addresses there): the interpreter's entry gate, which every object point of this host runs through (the other hosts answer false, #2988): an NPC (type 16) whose NPC flags (slot 69) carry the monster-generator bit 0x80000 runs no script and answers run default.</summary>
    public bool IsMonsterGenerator(ScrObjectRef attachee) => Row(attachee) is { Type: 16 } row && Number(row, NpcFlagsSlot) is { } flags && (flags & MonsterGeneratorNpcFlag) != 0;
    private const int NpcFlagsSlot = 69;
    private const long MonsterGeneratorNpcFlag = 0x80000;
}
