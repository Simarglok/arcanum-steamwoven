// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Items;

namespace Arcanum.World;

public sealed partial class AreaUseScriptHost
{
    /// <summary>
    /// The session entity of a row: a mobile's own id (<see cref="AreaConversationState.EntityId"/>, as the inventory and
    /// dialog hosts name it); a sector object's sector and window ordinal, because sector objects carry a null id and so
    /// share one id digest (the transition reader and the area owner key them the same way).
    /// </summary>
    public static string EntityId(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        // ARC-TECHNOLOGY-5459, ARC-MAGIC-5489: the key of a laid trap marker or a created scenery carries its whole session entity (it is no oid: entity).
        if (row.Key.SourceSha256 is Arcanum.Data.Objects.CreatedObjectRows.MarkerSource or Arcanum.Data.Objects.CreatedObjectRows.ScenerySource) return row.Key.ObjectIdSha256;
        // A static row without a sector is not a use site here (the transfers match statics by sector and ordinal).
        return row.Key.Kind == AreaSourceKind.Static && row.Key.Sector is { } sector ? $"sector:{sector}:{row.Key.SourceIndex}" : AreaConversationState.EntityId(row);
    }

    private SessionEffectDefinition? EffectDefinition(int number) => ItemScripts?.EffectDefinition(number);

    private SessionLifeTarget? NpcEffectTarget(ScrObjectRef obj) => StandsHere(obj) ? _world?.NpcEffectTarget?.Invoke(obj.Code) : null;

    // ARC-SCRIPT-3717 (ledger TZ24, WE1): why this host cannot apply a run's add effect and remove effect requests, or null: each names the PC or an NPC of the shown map whose life the host reaches, with an effect whose rule the tables hold and a cause the
    // session takes. An effect that changes the magick/tech aptitude (stats 16, 22, 23) is not applied: a power ratio the same run read after it would have to see it (the installed 220..225 change strength, dexterity and constitution).
    private string? EffectChangeRefusal(IReadOnlyList<ScrEffectRequest> changes)
    {
        foreach (var change in changes)
        {
            RefusedRequest = change;
            var obj = change.Object;
            if (IsPc(obj) ? _session.QueryHeroLife() is null : NpcEffectTarget(obj) is null) return $"effect {change.Effect} on {obj.Code}, which is not the PC or an NPC of the shown map with a life here, is not modelled";
            if (EffectDefinition(change.Effect) is not { } rule) return $"effect {change.Effect} has no rule here";
            if (rule.Changes.Any(c => c.Kind == Arcanum.Data.Characters.EffectAttributeKind.Stat && c.Attribute is 16 or 22 or 23)) return $"effect {change.Effect} changes the magick/tech aptitude: not modelled";
            if (change.Change == ScrEffectChange.Add && !Enum.IsDefined((Arcanum.Simulation.Character.EffectCause)change.Cause)) return $"effect {change.Effect} has the unknown cause {change.Cause}";
        }
        RefusedRequest = null;
        return null;
    }

    // The holder the session's named-item finder takes for an object of a run: the hero for the PC, the object's own code for any other (the session answers nothing for one no attached map lists as a critter or container, as the finder 0x462480 does).
    private string? HolderOf(ScrObjectRef holder) => IsPc(holder) ? null : holder.Code;

    // ARC-SCRIPT-3597: an object's type for the item field actions: its row's, else (an item of an item move that was carried here, made or of the starting kit) the carried row's or the session's prototype kind.
    private int? ItemTypeOf(ScrObjectRef obj) =>
        Row(obj)?.Type ?? CarriedItemRow(obj)?.Type ?? (obj.Map == _shownMap && _session.QueryPrototypeItemKind(obj.Code) is { } kind ? (int)kind.Type : null);

    // ARC-SCRIPT-1279 (WO6, WO8): the item of the object operand a field action writes: a row of the loaded maps whose type is an item (5..14), a written one (13) for set written start; null when the action does nothing (the PC, another type, an item
    // already deleted), as in the original.
    private string? ItemFieldTarget(ScrObjectRef obj, bool writtenOnly)
    {
        if (IsPc(obj) || ItemTypeOf(obj) is not { } type || type is < FirstItemType or > LastItemType || writtenOnly && type != WrittenItemType || _session.IsItemDestroyed(obj.Code)) return null;
        return obj.Code;
    }

    /// <summary>ARC-SCRIPT-1620: whether the world gives the script attack (<see cref="ApplyScriptAttack"/>) this host applies; the dialog host asks before it applies anything, so a run it cannot finish is refused whole.</summary>
    public bool CanApplyScriptAttack => _world?.ScriptAttack is not null;

    /// <summary>
    /// ARC-SCRIPT-1620 (TI6, VB2-2 gap d), ARC-SCRIPT-1679: why one attack (36) request of a run cannot be applied here, null when it can. The attacker (<see cref="ScrObjectStateRequest.Other"/>) is an object the AI host holds: the PC; an NPC standing on
    /// the shown map, a carried follower named by its home map included (the original keeps one object wherever it stands, FM1, so it is told apart by <see cref="AreaScriptWorld.CritterCell"/> and not by the map of its record); or an object of the shown map
    /// that is no critter and no item (a wall, portal, container, scenery or trap object: 0x447D2F gives 0x4A9650 no type test of either side, and an NPC victim of such an attacker is asked into COMBAT_FOCUS on it, 0x4AABE0, through the AI host's object facts,
    /// #1619; a victim of another kind does nothing more). Not modelled: an item as the attacker (the AI host describes no item; unreached by the installed scripts, ARC-SCRIPT-1691, ledger TI6), an object of no loaded row, and an object of another map that no companion stands for.
    /// </summary>
    public string? AttackRefusal(ScrObjectStateRequest request)
    {
        if (request.Other is not { } attacker) return "attack has no attacker";
        if (IsPc(attacker) || StandsHere(attacker)) return null;
        var row = attacker.Map == _shownMap ? Row(attacker) : null;
        if (row is { } && row.Type is not (PcType or NpcType) && row.Type is < FirstItemType or > LastItemType) return null;
        var what = attacker.Map != _shownMap ? "an object of another map that no companion stands for" : row is null ? "an object of no loaded row" : row.Type is >= FirstItemType and <= LastItemType ? "an item" : "an NPC row that is not standing here";
        return $"attack by {attacker.Code} is not modelled ({what} as the attacker; only the PC, an NPC standing on the shown map or an object of it that is no item)";
    }

    /// <summary>
    /// ARC-SCRIPT-1842 (#1322, TI6): why one make follow (21) request of a run cannot be applied here, null when it can. The original's join (0x45DE90, force 1) tests only that the follower is an NPC, and the leader may be any object; here the follower is
    /// the PC (the join does nothing for it), or an NPC standing on the shown map (a carried follower by identity, <see cref="StandsHere"/>), and the leader the PC or such an NPC. Not modelled: an NPC of another map that no companion stands for, and a leader
    /// that is neither (an object of the shown map that is no critter: the session would keep it as a leader no host describes).
    /// </summary>
    public string? MakeFollowRefusal(ScrObjectStateRequest request)
    {
        if (request.Other is not { } leader) return "make follow has no leader";
        if (IsPc(request.Object)) return null;
        if (!StandsHere(request.Object)) return $"make follow of {request.Object.Code} is not modelled (only an NPC standing on the shown map follows)";
        if (!IsPc(leader) && !StandsHere(leader)) return $"make follow under {leader.Code} is not modelled (only the PC or an NPC standing on the shown map leads)";
        return null;
    }

    /// <summary>ARC-SCRIPT-1168: whether the world gives the script cast (<see cref="ApplyScriptCast"/>) this host applies; the dialog host asks before it applies anything, so a run it cannot finish is refused whole.</summary>
    public bool CanApplyScriptCast => _world?.ScriptCast is not null;

    // ARC-SCRIPT-1679, ARC-SCRIPT-4250 (FM1): the one resolver of a script's NPC: an NPC standing on the shown map, told by identity: a row of the shown map, or the row of a companion body carried here and named by its home map, whose live cell the world
    // gives here (the tile script's test of the same). Every action and query of an NPC asks it; the PC and any other object are not its.
    private bool StandsHere(ScrObjectRef obj) => !IsPc(obj) && Row(obj) is { Type: NpcType } && (obj.Map == _shownMap || _world?.CritterCell?.Invoke(obj) is not null);

    // ARC-SCRIPT-4250: an object the shown map holds: one it names, or a carried companion body under its home map's number.
    private bool OnShownMap(ScrObjectRef obj) => obj.Map == _shownMap || StandsHere(obj);

    // ARC-SCRIPT-4250: the name the world's hooks take a script's NPC by: a carried body named by its home map goes under the shown map's number, where the viewer holds it.
    // ARC-SCRIPT-4269: the talk host names its own objects by it too.
    internal ScrObjectRef Here(ScrObjectRef obj) => obj.Map != _shownMap && StandsHere(obj) ? new(_shownMap, obj.Code) : obj;

    /// <summary>ARC-SCRIPT-1563: whether the world gives the script damage (<see cref="ApplyScriptDamage"/>) this host applies; the dialog host asks before it applies anything, so a run it cannot finish is refused whole.</summary>
    public bool CanApplyScriptDamage => _world?.ScriptDamage is not null;

    /// <summary>ARC-SCRIPT-1563: whether the world gives the script heal (<see cref="ApplyScriptHeal"/>) this host applies.</summary>
    public bool CanApplyScriptHeal => _world?.ScriptHeal is not null;

    // ARC-SCRIPT-1735 (E5-a tail, ledger NS5, NS9), ARC-SCRIPT-1779, ARC-SCRIPT-1778 (door and container rows of the change art number ledger): change art number (59) writes an object's art id (field 1). The plan of one request: what the run must
    // refuse (an object the viewer cannot draw with another art), no change (the PC and the critter classes, a destroyed object, an id no ART file names, an id equal to the current one), or the art id to keep. Scenery of a loaded map, items with a
    // loaded row, and a door or window and a container of the shown map; the rest is refused so the run is left unapplied before anything applies. A door or window and a container hold their open state in the art id's frame (ledger LK10, LW2),
    // which the action resets to 0 with the new id: the object is closed after it, whatever its frame was and also when the id stays, and its lock fields stay.
    private const int ArtSlot = 0;

    private readonly record struct ArtChange(string? Refusal, uint? Art, uint Baseline, AreaScriptOpenable? Openable = null);

    private ArtChange ArtPlan(ScrObjectRef obj, int number)
    {
        // NS5, AN13/AN15: the PC's art is a critter class, whose number setter answers the id 0, which names an indoor floor tile whose file exists (AN13); the original would turn the object into that tile, an exe bug fixed in both modes (AN15, rule modes Scripts row): a critter, a monster and the PC change nothing on purpose.
        if (IsPc(obj)) return default;
        // 0x43EB30: an object destroyed (object flag 0x1, or by a script) is left as it is, whatever its type.
        if (AlreadyDestroyed(obj)) return default;
        // ARC-SCRIPT-1826 (AN18): an item the session deleted (its lists no longer name it, so no row or prototype is found for it) is a destroyed object too: left as it is, the run goes on.
        if (_session.IsItemDestroyed(obj.Code)) return default;
        // ARC-SCRIPT-1826 (AN18): the object's row on a map the host holds; else, for an item, the row of its origin map (a map-data item carried here) or its prototype's art (a made or script-created item).
        int type; long? stored;
        if (Row(obj) is { } row) (type, stored) = (row.Type, Number(row, ArtSlot));
        else if (CarriedItemRow(obj) is { } carried)
        {
            // A carried item destroyed in its map data (object flag 0x1) is left as it is, like any destroyed object (AN5).
            if (((Number(carried, ObjectFlagsSlot) ?? 0) & DestroyedObjectFlag) != 0) return default;
            (type, stored) = (carried.Type, Number(carried, ArtSlot));
        }
        else if (MadeItemArt(obj) is { } made) (type, stored) = made;
        else return new($"change art number of {obj.Code} is not modelled (no loaded row)", null, 0);
        if (stored is not { } storedArt) return new($"change art number of {obj.Code} is not modelled (the row names no art)", null, 0);
        var baseline = unchecked((uint)storedArt);
        if (type == NpcType)
            // A critter class (2 critter, 12 monster) answers the id 0: nothing changes. A unique NPC's art (13) takes a number, but the viewer draws an NPC from its body, not from one art id: not modelled.
            return ObjectArtNumber.IsCritterClass(baseline) ? default : new($"change art number of {obj.Code} is not modelled (an NPC of art class {ObjectArtNumber.Class(baseline)})", null, baseline);
        var portal = type == Arcanum.Data.Combat.CombatFieldReader.PortalType; var container = type == Arcanum.Data.Combat.CombatFieldReader.ContainerType;
        // ARC-SCRIPT-1779 (AN10): an item (types 5..14) takes the number in its own range (0x502830) and keeps the ground art as object field 1; its inventory art (field 0x5D) and its paper-doll art are other fields the action does not write.
        var isItem = type is >= FirstItemType and <= LastItemType;
        if (type != SceneryType && !isItem && !portal && !container)
            return new($"change art number of {obj.Code} is not modelled (only scenery, items, a door, a window and a container take a new art, not an object of type {type})", null, baseline);
        if (isItem && _session.IsItemDestroyed(obj.Code)) return default;
        var expected = portal ? 3 : container ? 7 : isItem ? 6 : 4;
        var current = _session.QueryObjectArt(new SessionMapId(StateMap(obj)), obj.Code) ?? baseline;
        // ARC-SCRIPT-4027 (AN1, AN2, AN5: the number setter goes by the art's class, the writer asks no object type): an installed container drawn with a scenery art takes a scenery's number, and its open state is that art's frame as a container art's is (AD1).
        if (ObjectArtNumber.Class(current) != expected && !(container && ObjectArtNumber.Class(current) == 4))
            return new($"change art number of {obj.Code} is not modelled (art class {ObjectArtNumber.Class(current)})", null, baseline);
        var next = ObjectArtNumber.Changed(current, number, out _);
        if (_world?.ArtExists is not { } exists) return new($"change art number of {obj.Code} needs the module's art index", null, baseline);
        // 0x502220: the new id is written only when its ART file exists.
        if (!exists(next)) return new(null, null, baseline);
        if (!portal && !container)
        {
            // An id equal to the current one (a number out of range keeps it) writes nothing: no record moves and no revision.
            return next == current ? new(null, null, baseline) : new(null, next, baseline);
        }
        // The openable's lock identity and T0 baseline (the shown map's door or container); the frame reset needs them, and it runs also when the id stays.
        return OpenableOf(obj) is { } openable ? new(null, next, baseline, openable) : new($"change art number of {obj.Code} is not modelled (the object is not a door or container of the shown map)", null, baseline);
    }

    private ArtChange ArtPlan(ScrObjectStateRequest request) => ArtPlan(request.Object, request.Value);

    /// <summary>
    /// ARC-SCRIPT-2335 (IV5): the plan of a change art number as <see cref="ArtPlan(ScrObjectRef, int)"/> makes it, for the session's item set, which applies it in its own revision; null for an object the plan refuses (a run the host cannot apply),
    /// an empty plan (no change) for the objects the action leaves as they are.
    /// </summary>
    public SessionObjectArtPlan? PlanObjectArt(ScrObjectRef obj, int number)
    {
        var plan = ArtPlan(obj, number);
        return plan.Refusal is not null ? null : new(new SessionMapId(StateMap(obj)), obj.Code, plan.Art, plan.Baseline, plan.Openable?.Openable, plan.Openable?.Baseline);
    }

    // ARC-SCRIPT-1826 (AN18): the map the session names as the origin of an item it moved (the hero's taken item, an item of the hero lying on the ground, an item the hero gave away), or null.
    private SessionMapId? ItemOrigin(string entity)
    {
        foreach (var taken in _session.QueryPcInventory()) if (taken.Entity == entity) return taken.Origin;
        foreach (var placed in _session.QueryPlacedItems()) if (placed.Entity == entity) return placed.Origin;
        foreach (var given in _session.QueryGivenItems()) if (given.Entity == entity) return given.Origin;
        return null;
    }

    // ARC-SCRIPT-1826 (AN18): the row of a map-data item that is not a row of a map the host holds under the map the script names (the shown map): carried here from another map, so its row is read by identity from the origin map the session names
    // (the same lookup an item's use script makes, <see cref="OtherMapRow"/>). Null for an object that is no item the session moved, and for an item whose row no map reads.
    private AreaObjectRecord? CarriedItemRow(ScrObjectRef obj)
    {
        if (OtherMapRow is not { } read || ItemOrigin(obj.Code) is not { } origin) return null;
        return read(new(origin.RuntimeMap, obj.Code)) is { Type: >= FirstItemType and <= LastItemType } row ? row : null;
    }

    // ARC-SCRIPT-1826 (AN18): a made or script-created item (made:n) owns no row: the original makes it as a copy of its prototype, so its art is the prototype's current art (the world's prototype reader, as the viewer draws a created item). The hero's
    // starting kit items (kit:n) are not read this way (the viewer draws their art from the kit load): null, and the run is refused.
    private (int Type, long? Art)? MadeItemArt(ScrObjectRef obj)
    {
        if (GameSessionOwner.ObjectOriginOf(obj.Code) != SessionObjectOrigin.Made || _session.QueryPrototypeItemKind(obj.Code) is not { } kind) return null;
        return _world?.Item(kind.Prototype - AreaPrototypeItems.PrototypeOffset) is { } prototype ? ((int)kind.Type, prototype.Art) : null;
    }

    // ARC-DEV-255 (GT195): a portal, container, scenery or trap of the shown map, the objects a script's damage reaches besides the PC and an NPC.
    private bool ShownDamageable(ScrObjectRef obj) => obj.Map == _shownMap && !IsPc(obj) && Row(obj) is { Type: Arcanum.Data.Combat.CombatFieldReader.PortalType or Arcanum.Data.Combat.CombatFieldReader.ContainerType
        or Arcanum.Data.Combat.CombatFieldReader.SceneryType or Arcanum.Data.Combat.CombatFieldReader.TrapType };

    // ARC-SCRIPT-052 (TD2): destroyed in its map data (object flag 0x1) or by a script (DestroyedProperty).
    private bool AlreadyDestroyed(ScrObjectRef obj) =>
        Row(obj) is { } row && (((Number(row, ObjectFlagsSlot) ?? 0) & DestroyedObjectFlag) != 0
            || row.Type == Arcanum.Data.Combat.CombatFieldReader.SceneryType && !IsPc(obj) && _session.QueryObjectCondition(new SessionMapId(obj.Map), obj.Code, Arcanum.Simulation.Combat.DamageableObjectKind.Scenery) == SessionObjectCondition.Destroyed
            || row.Type == Arcanum.Data.Combat.CombatFieldReader.TrapType && !IsPc(obj) && _session.QueryObjectCondition(new SessionMapId(obj.Map), obj.Code, Arcanum.Simulation.Combat.DamageableObjectKind.Trap) == SessionObjectCondition.Destroyed
            || row.Type == Arcanum.Data.Combat.CombatFieldReader.ContainerType && !IsPc(obj) && _session.QueryObjectCondition(new SessionMapId(obj.Map), obj.Code, Arcanum.Simulation.Combat.DamageableObjectKind.Container) == SessionObjectCondition.Destroyed
            || row.Type == PortalObjectType && !IsPc(obj) && _session.QueryObjectCondition(new SessionMapId(obj.Map), obj.Code, Arcanum.Simulation.Combat.DamageableObjectKind.Portal) == SessionObjectCondition.Destroyed)
        || Destroyed(_session, StateMap(obj), obj.Code);

    // ARC-SCRIPT-052 (TD3): the NPCs a stop attacking of the object reaches (the PC's whole follower tree for the PC (0x4AA4A0, ARC-WORLD-2119)) with the world's facts for each.
    private Dictionary<string, SessionPeaceFacts> StopFacts(ScrObjectRef obj)
    {
        var npcs = IsPc(obj) ? _session.QueryFollowerTree(AreaScriptHost.PcCode).ToArray() : [obj.Code];
        return npcs.ToDictionary(npc => npc, npc => _world?.PeaceFacts?.Invoke(npc) ?? new SessionPeaceFacts(), StringComparer.Ordinal);
    }

    // The session refuses a stop (InvalidDangerFacts) for an NPC with a focus on the hero's side and no reaction facts, or with a focus while in
    // combat mode and no combat-mode facts: such a run is left unapplied before anything applies.
    private string? StopRefusal(ScrObjectRef obj)
    {
        foreach (var (npc, facts) in StopFacts(obj))
        {
            if (_session.QueryDanger(npc).Focus is not { } focus) continue;
            if ((focus.IsHero || _session.QueryPcLeader(focus.Entity!) is not null) && facts.Reaction is null)
                return $"stop attacking of {npc}, which fights the hero's side, needs its reaction facts";
            if (_session.QueryCombatMode(SessionCombatant.Critter(npc)) && facts.CombatMode?.Facts is null)
                return $"stop attacking of {npc}, in combat mode, needs its combat-mode facts";
        }
        return null;
    }

    // ARC-SCRIPT-3565: why the trap object a run destroys in place of its writeback cannot be destroyed (null: none, or it can).
    private string? TrapDestroyRefusal(ScrEffects effects) => effects.DestroyTrapObject is not { } trap ? null
        : !ShownTrapObject(trap) ? $"destroy of {trap.Code}, which is no trap object of the shown map, is not modelled"
        : AlreadyDestroyed(trap) ? null : DestroyPointRefusal(trap);

    /// <summary>
    /// ARC-SCRIPT-2752 (ledger SX3, SX4; the lockpicks' and the skeleton key's use scripts carry it): a use item with skill (79) is applied for an NPC of the shown map as the source, with the pick-locks skill (14: the
    /// check takes the modifier) on a portal of the shown map; the AI host starts the goal 40. The refusal text of any other request, which leaves the run unapplied whole: no AI host, the hero as the source (its goal runs
    /// are the hero host's), a source that is no NPC of the shown map, another skill, a target that is no portal of the shown map (a container's lock is not wired).
    /// </summary>
    private string? SkillUseRefusal(IReadOnlyList<ScrSkillUse> uses)
    {
        foreach (var use in uses)
        {
            RefusedRequest = use;
            if (_world?.ScriptUseItemWithSkill is null) return "use item with skill needs the AI host";
            if (IsPc(use.Source)) return "use item with skill by the hero is not modelled (the hero's goal 40 is the hero host's)";
            if (!StandsHere(use.Source)) return $"use item with skill by {use.Source.Code}, which is no NPC of the shown map, is not modelled";
            if (use.Skill != Arcanum.Simulation.Ai.AiExecutorRules.PickLocksSkill) return $"use item with skill {use.Skill} is not modelled (only pick locks takes the modifier)";
            if (use.Target.Map != _shownMap || _world.Openable?.Invoke(use.Target) is not { Art: not null }) return $"use item with skill on {use.Target.Code}, which is no portal of the shown map, is not modelled";
        }
        RefusedRequest = null;
        return null;
    }

    // ARC-WORLD-114: the first toggle state or kill of the run the viewer cannot apply, named; null when every one can be. Both act on an NPC
    // of the shown map only; a kill needs the world's kill (ARC-SCRIPT-1360: an NPC its map data has off is switched on by a toggle, see NpcOff). ARC-SCRIPT-052: destroy takes an NPC of the shown map out of the world unless it follows the PC (the party removal is not
    // read) or has a destroy-point script (the destroy event is audit slice 4); stop attacking acts on the PC or an NPC of the shown map.
    private string? ObjectStateRefusal(ScrEffects effects) => ObjectStateRefusal(effects.WorldChanges, effects.ObjectStates);

    private string? ObjectStateRefusal(IReadOnlyList<ScrWorldRequest> worldChanges, IReadOnlyList<ScrObjectStateRequest> objectStates)
    {
        // ARC-SCRIPT-1164 (WO5): a sector with a negative number, or an x beyond the 26 packed bits, is not kept in the session's keys.
        foreach (var change in worldChanges)
            if ((RefusedRequest = change) is ScrWorldRequest && change.Change == ScrWorldChange.SectorBlocked && SessionSectorBlock.Pack(change.A, change.B) is null)
                return $"toggle sector blocked of ({change.A},{change.B}) is not modelled (a negative sector or an x beyond 26 bits)";
        // ARC-SCRIPT-1279: the (holder, name) pairs earlier item actions of the run touched: each plan below is read against the state before the run, so an action that meets a pair an earlier one changed would be planned on a stale list.
        var touched = new HashSet<(string? Holder, int Name)>();
        foreach (var request in objectStates)
        {
            RefusedRequest = request;
            // ARC-SCRIPT-3587: the thrown-item host planned this one itself.
            if (_thrown?.Owns(request) == true) continue;
            // ARC-SCRIPT-3915: the transform is planned by TransformRefusal, a request on the made critter after it exists.
            if (_transforming?.Owns(request) == true) continue;
            if (request.Change == ScrObjectStateChange.StopAttacking)
            {
                if (!IsPc(request.Object) && !StandsHere(request.Object))
                    return $"stop attacking of {request.Object.Code} is not modelled (only the PC or an NPC of the shown map)";
                if (StopRefusal(request.Object) is { } refused) return refused;
                continue;
            }
            // ARC-SCRIPT-3646 (TZ4): the thrown item destroys itself; its destroy point is not run for a lying item.
            if (request.Change == ScrObjectStateChange.Destroy && _thrown is { } flying && flying.Item == request.Object)
            {
                if (flying.HasDestroyScript) return $"destroy of {request.Object.Code}, the thrown item, runs its destroy script, which is not modelled";
                // ARC-SCRIPT-4077: a full durability budget refuses the run before any collected effect applies (the destroy itself would fail after an earlier collected effect, such as a cast, had applied; one applied at its line stays, IAD4).
                if (_session.LyingItemDestructionRefusal(request.Object.Code) is { } full) return $"destroy of {request.Object.Code}, the thrown item, is refused by the session ({full})";
                continue;
            }
            if (request.Change == ScrObjectStateChange.Destroy)
            {
                // ARC-SCRIPT-1481 (VT6): the item whose use script runs destroys itself (the food use script 30282 ends by it): the PC's food or scroll leaves its list through the session.
                if (_itemUse is { } used && used.Equals(request.Object))
                {
                    if (_session.IsItemDestroyed(used.Code)) continue;
                    if ((_itemUser is { } eater ? _session.NpcItemRemovalRefusal(eater.Code, used.Code, ItemScripts) : _session.UsedItemDestructionRefusal(used.Code, ItemScripts)) is { } why) return $"destroy of the item in use {used.Code} is refused by the session ({why})";
                    continue;
                }
                // ARC-SCRIPT-2323 (KV6): an item lying on the shown map; its destroy script is not run for a lying item, so one that carries it refuses the run.
                if (LyingScriptItem(request.Object))
                {
                    if (Slot(request.Object, ScrPoint.Destroy) is { Script: > 0 }) return $"destroy of {request.Object.Code}, an item on the ground, runs its destroy script, which is not modelled";
                    // ARC-SCRIPT-4077: likewise a full durability budget.
                    if (_session.LyingItemDestructionRefusal(request.Object.Code) is { } full) return $"destroy of {request.Object.Code}, an item on the ground, is refused by the session ({full})";
                    continue;
                }
                // ARC-SCRIPT-2501 (BS3): a scenery of the shown map is destroyed by DestroyScenery, its destroy point run first; ARC-WORLD-2502: so is a container, whose invulnerable items the session's budgets may refuse to lay down.
                if (ShownScenery(request.Object) || ShownContainer(request.Object) || ShownTrapObject(request.Object))
                {
                    if (AlreadyDestroyed(request.Object)) continue;
                    if (DestroyPointRefusal(request.Object) is { } pointWhy) return pointWhy;
                    if (ShownContainer(request.Object) && Place(request.Object) is { } containerCell
                        && _session.DestroyMapContainerRefusal(new SessionMapId(request.Object.Map), request.Object.Code, containerCell, IsJunkPile(request.Object), ItemScripts) is { } containerWhy)
                        return $"destroy of {request.Object.Code} is refused by the session ({containerWhy})";
                    continue;
                }
                var carriedHere = CarriedFromAway(request.Object);
                if (request.Object.Map != _shownMap && !carriedHere || IsPc(request.Object) || Row(request.Object) is not { Type: NpcType } npc)
                    return $"destroy of {request.Object.Code} is not modelled (only an NPC, a scenery, a container, a trap object or a lying item of the shown map)";
                // TD2: one destroyed in its map data, or by an earlier run, is left as it is.
                if (AlreadyDestroyed(request.Object)) continue;
                // ARC-WORLD-2493: the destroy drops the NPC's invulnerable items (0x4639E0), which the session's budgets may refuse; checked before any effect applies.
                if (CreatedCritter(request.Object) && carriedHere) return $"destroy of {request.Object.Code}, a created critter carried from another map, is not modelled";
                if (!CreatedCritter(request.Object))
                {
                    // ARC-SCRIPT-4119 (0x45E180): a follower leaves the party with its destroy; with no tile its items could not be laid down.
                    if (Place(request.Object) is { } dropCell)
                    {
                        if (_session.DestroyMapNpcRefusal(new SessionMapId(StateMap(request.Object)), request.Object.Code, dropCell, ItemScripts, DropMapOfCarried(request.Object)) is { } dropWhy)
                            return $"destroy of {request.Object.Code} is refused by the session ({dropWhy})";
                    }
                    else if (carriedHere || _session.QueryCompanion(request.Object.Code).Standing != CompanionStanding.Free)
                        return $"destroy of {request.Object.Code}, a companion with no tile, is not modelled";
                }
                // ARC-SCRIPT-3941: the session's removal of a created critter drops and unlinks it itself, so below only its destroy script is asked.
                if (CreatedCritter(request.Object))
                {
                    if (Place(request.Object) is { } createdCell && _session.DestroyCreatedObjectRefusal(request.Object.Code, createdCell, ItemScripts) is { } createdWhy)
                        return $"destroy of {request.Object.Code} is refused by the session ({createdWhy})";
                    if (LoadedSlot(npc, ScrPoint.Destroy) is { Script: not 0 } ownDestroy) return $"destroy of {request.Object.Code} runs its destroy script {ownDestroy.Script}, which is not modelled";
                    continue;
                }
                // ARC-SCRIPT-1842: the map change does not reach the session's destroy (which unlinks, 0x45E180), so a leader or follower of an NPC is left as it is.
                if (_session.QueryLeader(request.Object.Code) is { } leader && leader != SessionEventKinds.PlayerEntity || _session.QueryFollowers(request.Object.Code).Count > 0)
                    return $"destroy of {request.Object.Code}, which leads or follows an NPC, is not modelled";
                // ARC-SCRIPT-2963 (TD2, CC1): the destroy point (2) of a placed NPC of the shown map runs first (the apply below); one carried from another map has no row here to run it on.
                if (carriedHere && LoadedSlot(npc, ScrPoint.Destroy) is { Script: not 0 } own) return $"destroy of {request.Object.Code} runs its destroy script {own.Script}, which is not modelled";
                if (!carriedHere && DestroyPointRefusal(request.Object) is { } npcPointWhy) return npcPointWhy;
                continue;
            }
            if (request.Change == ScrObjectStateChange.PerformAnimation)
            {
                if (_world?.ScriptAnimate is null) return "perform animation needs the AI host";
                continue;
            }
            if (request.Change is ScrObjectStateChange.Damage or ScrObjectStateChange.DamageUnresistable)
            {
                if (_world?.ScriptDamage is null) return "damage needs the viewer's session";
                continue;
            }
            if (request.Change == ScrObjectStateChange.HealHitPoints)
            {
                if (_world?.ScriptHeal is null) return "heal hit points needs the viewer's session";
                continue;
            }
            // ARC-SCRIPT-1620 (TI6, VB2-2 gap d), ARC-SCRIPT-1679: the attacker (the first object of operand 1) is the PC, an NPC standing here (a carried follower by identity) or an object of the shown map that is no item (the AI host's object facts, #1619);
            // an item or an object it does not hold is refused whole. The victim needs no test: the event's own early exits leave an object the host does not hold as it is.
            if (request.Change == ScrObjectStateChange.Attack)
            {
                if (_world?.ScriptAttack is null) return "attack needs the AI host";
                if (AttackRefusal(request) is { } why) return why;
                continue;
            }
            if (request.Change == ScrObjectStateChange.MakeFollow)
            {
                if (MakeFollowRefusal(request) is { } why) return why;
                continue;
            }
            // ARC-MAGIC-030 (SC5): give spell mastery acts on the PC and on an NPC of the shown map whose sheet its map data gives; a PC or NPC row of another map, or an object of no loaded
            // row, is not modelled (the original would write it), and any other object type does nothing, as in the original.
            if (request.Change == ScrObjectStateChange.GiveSpellMastery)
            {
                if (IsPc(request.Object)) continue;
                if (Row(request.Object) is not { } masteryRow) return $"give spell mastery of {request.Object.Code} is not modelled (no loaded row)";
                if (masteryRow.Type is not (NpcType or PcType)) continue;
                if (masteryRow.Type == PcType || !StandsHere(request.Object)) return $"give spell mastery of {request.Object.Code} is not modelled (only the PC or an NPC of the shown map)";
                if (AdvancementOf(request.Object) is null) return $"give spell mastery of {request.Object.Code} needs its sheet, which its map data does not give";
                continue;
            }
            if (request.Change == ScrObjectStateChange.CastSpell)
            {
                if (_world?.ScriptCast is null) return "cast spell needs the AI host";
                continue;
            }
            if (request.Change == ScrObjectStateChange.StopSpell)
            {
                if (_world?.ScriptStopSpell is null) return "stop spell needs the AI host";
                continue;
            }
            if (request.Change == ScrObjectStateChange.BecomeProne)
            {
                if (_world?.ScriptProne is null) return "become prone needs the AI host";
                continue;
            }
            if (request.Change == ScrObjectStateChange.StealCoins)
            {
                if (_world?.ScriptSteal is null) return "steal needs the AI host";
                continue;
            }
            if (request.Change == ScrObjectStateChange.HealFatigue)
            {
                if (IsPc(request.Object) ? _world?.ScriptHealLife is null : _world?.HealFatigue is null) return "heal fatigue needs the session's life step";
                continue;
            }
            if (request.Change == ScrObjectStateChange.HealPoison)
            {
                // VT3: a negative amount raises the level (the level minus the amount, ARC-SCRIPT-1593): the life step is asked with the negative amount.
                if (_world?.ScriptHealLife is null) return "heal poison needs the session's life step";
                continue;
            }
            if (request.Change is ScrObjectStateChange.WalkTo or ScrObjectStateChange.RunTo)
            {
                // ARC-DEV-231: the walk and the run of an NPC of the shown map that the AI host drives; any other target is left as it is (StandsHere), the run's other effects apply.
                var walkName = request.Change == ScrObjectStateChange.WalkTo ? "walk to" : "run to";
                if (_world?.ScriptWalk is null) return $"{walkName} needs the AI host";
                continue;
            }
            // ARC-SCRIPT-1163 (E5-a, NS1–NS3): disband acts through the session's party and needs nothing of the viewer; the reactions need the AI host's facts of an NPC of the shown map; the standpoints are written for an NPC of the shown
            // map (any other object does nothing, as in the original); change art number has no host yet.
            if (request.Change == ScrObjectStateChange.Disband) continue;
            if (request.Change is ScrObjectStateChange.SetReaction or ScrObjectStateChange.AdjustReaction)
            {
                if (_world?.ScriptReaction is null) return "a reaction change needs the AI host";
                continue;
            }
            if (request.Change is ScrObjectStateChange.SetDayStandpoint or ScrObjectStateChange.SetNightStandpoint)
            {
                // The extended actions' teleport map is the catalogue map less 4,999; the session holds maps from 1 (the original stores any value), so a lower one is left unapplied before anything applies.
                if (StandsHere(request.Object) && request.Map is { } catalogueMap && unchecked(catalogueMap - 4999) < 1)
                    return $"set standpoint of {request.Object.Code} names the map {catalogueMap}, which the session cannot keep as a teleport map";
                continue;
            }
            if (request.Change == ScrObjectStateChange.ChangeArtNumber)
            {
                if (ArtPlan(request) is { Refusal: { } artRefusal }) return artRefusal;
                continue;
            }
            // ARC-SCRIPT-049 (HW4): set faction changes an NPC and leaves any other object as it is; an NPC of another map is not kept.
            if (request.Change == ScrObjectStateChange.SetFaction)
            {
                // An object of no loaded row may be an NPC as well: not modelled either.
                if (!IsPc(request.Object) && Row(request.Object) is null or { Type: NpcType } && !OnShownMap(request.Object))
                    return $"set faction of {request.Object.Code} is not modelled (only an NPC of the shown map)";
                if (!IsPc(request.Object) && Row(request.Object) is null)
                    return $"set faction of {request.Object.Code} is not modelled (no loaded row)";
                continue;
            }
            // ARC-SCRIPT-1772 (CQ4): toggle invulnerability writes the object flags (field 0x13), which the session keeps for the hero and a mobile NPC; any other object type is not modelled (its flags are the map data's).
            if (request.Change == ScrObjectStateChange.ToggleInvulnerability)
            {
                if (IsPc(request.Object)) { if (_session.QueryHero() is null) return "toggle invulnerability of the PC needs a hero"; continue; }
                if (Row(request.Object) is not { Type: NpcType }) return $"toggle invulnerability of {request.Object.Code} is not modelled (only the PC or an NPC)";
                continue;
            }
            // ARC-SCRIPT-1772 (CQ5): rename writes the name number (field 0x16), which the session keeps for an NPC (SessionNpcName) and the name readers consult; the PC's name number is not modelled and any other object type's is the map data's.
            if (request.Change == ScrObjectStateChange.Rename)
            {
                if (IsPc(request.Object)) return "rename of the PC is not modelled (the hero's name number is not kept)";
                if (Row(request.Object) is not { Type: NpcType }) return $"rename of {request.Object.Code} is not modelled (only an NPC)";
                continue;
            }
            // ARC-SCRIPT-1164 (E5-b, WO1, WO3, WO4): lock state and the open toggle act on a portal or container of the shown map (any other object type does nothing, as in the original), create item on the PC or an NPC with an
            // inventory list; the item actions (transfer, destroy named, written start, display) are checked below.
            if (request.Change is ScrObjectStateChange.SetLockState or ScrObjectStateChange.ToggleOpenClosed)
            {
                var action = request.Change == ScrObjectStateChange.SetLockState ? "set lock state" : "toggle open or closed";
                if (IsPc(request.Object)) continue;
                if (Row(request.Object) is not { } lockRow) return $"{action} of {request.Object.Code} is not modelled (no loaded row)";
                if (lockRow.Type is not (PortalObjectType or ContainerObjectType)) continue;
                if (request.Object.Map != _shownMap || OpenableOf(request.Object) is null) return $"{action} of {request.Object.Code} needs its lock and art facts, which only a portal or container of the shown map has";
                continue;
            }
            if (request.Change == ScrObjectStateChange.CreateItem)
            {
                if (_world?.Item(request.Value) is not { } made) return $"create item {request.Value}: no item prototype";
                if (made.Kind.Type is SessionItemType.Gold or SessionItemType.Key or SessionItemType.KeyRing or SessionItemType.Ammo) return $"create item {request.Value}: a {made.Kind.Type} is not modelled";
                touched.Add((HolderOf(request.Object), made.Kind.Name));
                // ARC-SCRIPT-2912, ARC-SCRIPT-2910 (TQ19): the new item's get and insert-item scripts run for the hero or the NPC that receives it, which needs the item script host.
                if ((IsPc(request.Object) || Row(request.Object) is { Type: NpcType }) && ItemScripts is null && made.Scripts.Any(script => script.Point is SessionScriptPoint.Get or SessionScriptPoint.InsertItem))
                    return $"create item {request.Value} in {request.Object.Code}: its get or insert-item script needs the item script host";
                if (IsPc(request.Object)) continue;
                if (Row(request.Object) is not { Type: NpcType }) return $"create item in {request.Object.Code} is not modelled (only the PC or an NPC)";
                if (_session.QueryMapInventory(new SessionMapId(StateMap(request.Object)))?.Holders.Any(h => h.Entity == request.Object.Code) != true)
                    return $"create item in {request.Object.Code}: the NPC has no inventory list";
                continue;
            }
            // ARC-SCRIPT-1279 (WO2, WO7): the session's named-item move and destroy say, before anything applies, whether they can (a holder that is no critter or container, or has no such item, does nothing, as in the original).
            if (request.Change is ScrObjectStateChange.TransferItem or ScrObjectStateChange.DestroyItemNamed)
            {
                var holders = request.Change == ScrObjectStateChange.TransferItem ? new[] { HolderOf(request.Object), HolderOf(request.Other!.Value) } : new[] { HolderOf(request.Object) };
                // A second action on an item name in a holder an earlier action of the run moved, destroyed or created in is not planned: the earlier step may have changed which item is first.
                if (holders.Any(holder => touched.Contains((holder, request.Value)))) return $"{request.Change} of the item named {request.Value} meets an earlier item action of the run on the same holder and name, which is not modelled";
                foreach (var holder in holders) touched.Add((holder, request.Value));
                var plan = request.Change == ScrObjectStateChange.TransferItem
                    ? _session.QueryNamedItemTransfer(HolderOf(request.Object), HolderOf(request.Other!.Value), request.Value, ItemScripts, InsertCheck ?? AreaInventoryHost.DiagnosticInsertCheck) : _session.QueryNamedItemDestroy(HolderOf(request.Object), request.Value, ItemScripts);
                if (plan.Refusal is { } why) return why;
                continue;
            }
            // ARC-SCRIPT-1279 (WO6, WO8): the item's row decides: an item row of the loaded maps takes the write, the PC and any other type do nothing, an object with no loaded row cannot be told from an item.
            if (request.Change is ScrObjectStateChange.SetWrittenStart or ScrObjectStateChange.ToggleItemInventoryDisplay)
            {
                if (!IsPc(request.Object) && ItemTypeOf(request.Object) is null) return $"{request.Change} of {request.Object.Code} is not modelled (no loaded row)";
                continue;
            }
            // ARC-SCRIPT-3929: the PC's kill (the altar tile script 2151) goes through the session's life step, which needs no combat values and no AI host.
            if (request.Change == ScrObjectStateChange.Kill && IsPc(request.Object))
            {
                if (_session.QueryHero() is null) return "kill of pc needs a hero";
                continue;
            }
            var name = request.Change == ScrObjectStateChange.Kill ? "kill" : "toggle state";
            // ARC-SCRIPT-2324 (OT8): a toggle state of a scenery of the shown map flips its off flag (the view reads it as gone); a destroyed or respawning-off scenery is out of the vicinity lists, so only an object named directly can reach here.
            if (request.Change == ScrObjectStateChange.ToggleOff && ShownScenery(request.Object)) continue;
            if (!StandsHere(request.Object))
                return $"{name} of {request.Object.Code} is not modelled (only an NPC of the shown map)";
            if (request.Change == ScrObjectStateChange.Kill && (_world?.Kill is null || _world.CanKill?.Invoke(Here(request.Object)) == false))
                return $"kill of {request.Object.Code} needs its combat values";
        }
        RefusedRequest = null;
        return null;
    }

    // The first create object of the run the viewer or the session cannot apply, named; null when every one can be, so a run is never left
    // half applied by a creation.
    private string? Creatable(ScrEffects effects) => Creatable(effects.Creations);

    private string? Creatable(IReadOnlyList<ScrCreateRequest> creations)
    {
        if (creations.Count == 0) return null;
        if (_world is null || _world.DropMap() is null) return "needs the shown map";
        var critters = creations.Count(request => _world.Item(request.Prototype) is null && _world.Critter?.Invoke(request.Prototype) == true);
        foreach (var request in creations)
        {
            RefusedRequest = request;
            var item = _world.Item(request.Prototype);
            // ARC-DEV-371: a critter prototype (a file that reads as an NPC's) is created as a critter; any other type stays refused.
            if (item is null && _world.Critter?.Invoke(request.Prototype) != true) return $"{request.Prototype}: no item prototype and no critter prototype";
            if (!OnShownMap(request.Near) || Place(request.Near) is not { } near) return $"{request.Prototype}: {request.Near.Code} has no place on the shown map";
            var refusal = item is null
                ? _session.QueryCreateCritterRefusal(request.Prototype + AreaPrototypeItems.PrototypeOffset, new SessionMapId(_shownMap), near, critters)
                : _session.QueryCreateGroundItemRefusal(item.Kind, new SessionMapId(_shownMap), near, creations.Count - critters);
            if (refusal is { } refused) return $"{request.Prototype}: the session would refuse it ({refused})";
        }
        RefusedRequest = null;
        return null;
    }

    // The walk's owner beside the object a creation names (PG2): the PC and its companions are the PC's side, another NPC an NPC, any other
    // object an object.
    private DropOwner OwnerOf(ScrObjectRef near)
    {
        if (IsPc(near) || FollowsPc(near)) return DropOwner.PcSide;
        return Row(near) is { Type: 15 or 16 } ? DropOwner.Npc : DropOwner.Object;
    }
}
