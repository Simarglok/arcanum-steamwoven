using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-4292 (slice 1, epic #4147): the shared composition of the world hosts. The Godot viewer and the headless quest kit (src/Arcanum.Presentation/Scenario) build the same hosts over a
/// shown map and wire the same cross-links between them; before this the kit copied the viewer's wiring and could drift from it. Each step here is one piece of that wiring, written once; both
/// callers call it at their own moment (the viewer builds its hosts lazily, in several partials and on cache keys, the kit once), and the Godot-bound or scenario-bound parts stay with the caller
/// as the delegates and options it passes in. Nothing here decides a rule (every decision stays in the hosts); a step changes no behaviour, it only moves where the wiring lives.
/// </summary>
public static class WorldAssembly
{
    /// <summary>The combat host over the inventory host (the viewer rebuilds it at every map change; <paramref name="prototypes"/> reads a made item's prototype fields).</summary>
    public static AreaCombatHost Combat(AreaInventoryHost inventory, Func<GameSessionOwner?> session, Func<int, Arcanum.Data.Combat.CombatFields?>? prototypes = null)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        return new AreaCombatHost(inventory, prototypes, session);
    }

    /// <summary>ARC-WORLD-4665: the session's dead test of an NPC (<see cref="GameSessionOwner.QueryNpcDeadByLife"/>, 0x45D8D0) reads the NPC's life target from the combat host
    /// as of each evaluation (null while none is built: the mark alone answers).</summary>
    public static void LinkNpcLives(GameSessionOwner session, Func<AreaCombatHost?> combat)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(combat);
        session.NpcLifeTarget = npc => combat()?.Build(session, npc).Combat?.Target;
        // ARC-COMBAT-5707: and what an item entering or leaving an NPC's list recalculates its encumbrance from.
        session.NpcLoadFacts = npc => combat() is { } host && host.StoredStats(npc) is { Count: SessionCritterIndexedWrites.StatCount } stored && host.Critter(npc)?.Target is { } target ? new(target, stored) : null;
    }

    /// <summary>The blood under a raised critter: the tile it lies on and the pools the shown map's data has there come from the shown map's use host (null while none is shown).</summary>
    public static void LinkRaisedPools(GameSessionOwner session, Func<AreaUseScriptHost?> use)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(use);
        session.RaisedPools.Bind(critter => use()?.RaisedTile(critter), tile => use()?.DestroyFirstMapPool(tile) == true);
    }

    /// <summary>The talk's guard conditions, random draws, float lines and get area are answered by the shown map's use host (null while none is shown: the viewer's cave swap).</summary>
    public static void LinkTalkScripts(AreaConversationHost talk, Func<AreaUseScriptHost?> use)
    {
        ArgumentNullException.ThrowIfNull(talk);
        talk.Scripts.QueryHost = use ?? throw new ArgumentNullException(nameof(use));
    }

    /// <summary>The item scripts' container vicinity, name test and change art number read the shown map's use host.</summary>
    public static void LinkInventoryScripts(AreaInventoryHost inventory, Func<AreaUseScriptHost?> use)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        inventory.ShownScripts = use ?? throw new ArgumentNullException(nameof(use));
    }

    /// <summary>The shown map's door and window hosts: the portals of the map's snapshot and plan, each walker's door handling as the AI parameter row says (without an AI host every walker may), the hero's passages on its grid session, and the door host the opener goals run on.</summary>
    /// <param name="ai">The shown map's AI host as of now (null while none is built).</param>
    /// <param name="critterCells">The tiles of the living player characters and NPCs of the map.</param>
    /// <param name="sound">Plays a door's sound at its place.</param>
    /// <param name="configure">The caller's side of the doors: the hero's use and script, the notice, the opener's script and the unlock scripts (null: none).</param>
    /// <param name="prepared">ARC-RENDER-3458: the portals of this snapshot and plan made ahead on the load worker and given to no other caller; null reads them here.</param>
    /// <param name="hero">The hero's grid now: asked at each attempt, never kept, so no replaced map stays held.</param>
    public static (AreaPortals Portals, AreaDoorHost Doors) Doors(GameSessionOwner session, AreaSnapshot snapshot, AreaScenePlan plan, Func<AreaAiHost?> ai, Func<IEnumerable<AreaStepCell>> critterCells,
        Action<AreaPortal, DoorSound> sound, Action<AreaPortals, AreaDoorHost>? configure = null, AreaPortals? prepared = null, Func<AreaGridSession?>? hero = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        var portals = prepared ?? AreaPortals.From(snapshot, plan);
        // ARC-AI-4169: an NPC handles doors as its AI parameter row says; without the AI host every walker may.
        portals.WalkerHandlesPortals = walker => ai()?.MayHandlePortals(walker) != false;
        var doors = new AreaDoorHost(session, portals, critterCells, sound)
        {
            // The hero stands on his own grid, also while no AI host is built: his attempt and his way answer alike.
            Leaving = (opener, portal) => opener == AreaHeroRunsHost.Hero && hero?.Invoke() is { } grid
                ? grid.Snapshot.LeavesThroughPortal(portal.Key, grid.Chart.ToWorld(grid.State.CommittedCell)) : ai()?.LeavingThrough(opener, portal.Key) == true,
        };
        configure?.Invoke(portals, doors);
        return (portals, doors);
    }

    /// <summary>The hero's passages: its grid session reads the shown map's portals.</summary>
    public static void BindHeroPassages(AreaGridSession grid, AreaPortals portals, GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(portals);
        grid.Portals = () => portals.Passages(session);
    }

    /// <summary>The NPCs of the shown map the AI host runs: the NPC holders of the map's seed with a row and a world cell that no companion of the group is and the hero does not lead (<see cref="Leads"/>).</summary>
    /// <param name="companions">The group's companions (their rows are the group's, not the map's).</param>
    public static List<AreaAiNpc> AiRoster(GameSessionOwner session, AreaInventoryMap map, IReadOnlySet<AreaObjectKey> companions)
    {
        var npcs = new List<AreaAiNpc>();
        foreach (var holder in map.Seed.Holders)
        {
            if (holder.Kind != SessionHolderKind.Npc || !map.TryGetRow(holder.Entity, out var row) || companions.Contains(row.Key)
                || Leads(session, holder.Entity) || row.WorldX is not { } x || row.WorldY is not { } y) continue;
            npcs.Add(new(holder.Entity, row, new(checked((int)x), checked((int)y))));
        }
        return npcs;
    }

    /// <summary>Whether the hero leads the NPC now, following or waiting. A dead one is led no more: the kill takes it off the leader's followers (ledger CW12), while the session's party order keeps it.</summary>
    public static bool Leads(GameSessionOwner session, string npc) => session.QueryCompanion(npc).LedByPc && !session.QueryNpcDeadByLife(npc);

    /// <summary>The AI host's death and raise notices: the host reads the facts of a raised NPC's return to its leader and says its refusal; the session tells the host of an NPC's death on <paramref name="map"/> (the focus the host writes, ARC-AI-1134).</summary>
    public static void BindKillNotice(GameSessionOwner session, AreaAiHost host, int map)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        session.KillNotice = request => { if (request.Map == map) host.NoticeKill(request.Victim, request.Killer); };
        session.RaisedFollowers.Bind(host.RaisedFacts, host.RaisedRefused);
    }

    /// <summary>
    /// A script's kill (58) of an NPC of the shown map: a death with no killer through the session's life domain (no experience, no killer's notification). <paramref name="build"/> finds the NPC's combat
    /// values (a companion's by identity, any other NPC's as the shown map's); null result: the script's kill does not apply (another map, or no combat values).
    /// </summary>
    public static SessionLifeResult? KillByScript(GameSessionOwner session, int shownMap, ScrObjectRef obj, Func<string, SessionCritterCombat?> build)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (obj.Map != shownMap || build(obj.Code) is not { } combat) return null;
        return session.Kill(session.Version, combat.Target);
    }

    /// <summary>A script's combat read of an NPC: a companion's by identity through the record resolver (its home map's rows), any other NPC's, placed or created, as the shown map's.</summary>
    public static SessionCritterCombatBuild ScriptNpcBuild(AreaCombatHost combat, GameSessionOwner session, int shownMap, string npc, bool companion) =>
        companion || CarriedBody(combat, session, shownMap, npc) ? combat.Build(session, npc) : combat.Build(session, shownMap, npc);

    /// <summary>The worn items with their durability values that a script's damage wears on an NPC: a companion's by identity, any other NPC's as the shown map's (as <see cref="ScriptNpcBuild"/>).</summary>
    public static IReadOnlyDictionary<Arcanum.Simulation.Equipment.EquipmentSlot, SessionWearItem>? ScriptNpcWorn(AreaCombatHost combat, GameSessionOwner session, int shownMap, string npc, bool companion) =>
        companion || CarriedBody(combat, session, shownMap, npc) ? combat.WornItems(session, npc) : combat.WornItems(session, shownMap, npc);

    // ARC-WORLD-5877: a dead companion is no member of the group, but its body carried here is the same object.
    private static bool CarriedBody(AreaCombatHost combat, GameSessionOwner session, int shownMap, string npc) =>
        combat.RowKey(shownMap, npc) is null && combat.Known(session, shownMap).Place(npc) is not null;

    /// <summary>Whether a script's kill of <paramref name="obj"/> applies (the check before the run applies anything).</summary>
    public static bool CanKillByScript(int shownMap, ScrObjectRef obj, Func<string, SessionCritterCombat?> build) => obj.Map == shownMap && build(obj.Code) is not null;

    /// <summary>Whether a script's kill left the session without a refusal (what the run reads).</summary>
    public static bool Killed(SessionLifeResult? result) => result is { } killed && killed.Disposition != GameSessionDisposition.Rejected;

    /// <summary>The AI-forwarding hooks of a script world: the actions that start a goal in the shown map's AI host (a script's walk, animation, reaction and the sight and hearing questions). Each answers "no AI host" or null while none is built.</summary>
    public sealed record ScriptAiHooks(Func<string, CellCoord, bool, string> Walk, Func<string, int, string> Animate, Func<string, int, bool, string> Reaction,
        Func<string, string, bool?> CanSee, Func<string, string, bool?> CanHear, Func<string, int?> StandardReaction);

    /// <summary>The script world's AI-forwarding hooks over <paramref name="ai"/> (the viewer's AreaAiHostNow, the kit's host).</summary>
    public static ScriptAiHooks ScriptAi(Func<AreaAiHost?> ai) => new(
        (npc, cell, run) => ai()?.ScriptWalk(npc, cell, run) ?? "no AI host",
        (npc, animation) => ai()?.ScriptAnimate(npc, animation) ?? "no AI host",
        (npc, value, set) => ai()?.ScriptReaction(npc, value, set) ?? "no AI host",
        (observer, target) => ai()?.ScriptCanSee(observer, target),
        (listener, source) => ai()?.ScriptCanHear(listener, source),
        npc => ai()?.StandardReaction(npc));

    /// <summary>ARC-DEV-241 (MIG13 S14f): who runs a script's cast: the PC's goes to <paramref name="hero"/> (the hero's casting goal is the caller's), an NPC's or companion's to the AI host.</summary>
    public static Func<string?, string, int, bool, bool, string> ScriptCast(Func<AreaAiHost?> ai, Func<string, int, bool, bool, string> hero) =>
        (caster, target, spell, free, unresistable) => caster == Arcanum.Simulation.Ai.AiSchedulerRules.Pc
            ? hero(target, spell, free, unresistable) : ai()?.ScriptCast(caster, target, spell, free, unresistable) ?? "no AI host";

    /// <summary>What a load that moves the shown map's hosts to a restored session found: nothing wrong (<see cref="Refusal"/> None), the inventory seeds disagreeing with the save's taken items, or dialog state the host cannot read.</summary>
    public sealed record LoadedHosts(LoadRefusal Refusal, GameSessionFailure Inventory, AreaConversationHost? Talk);

    public enum LoadRefusal { None, InventoryMismatch, DialogUnreadable }

    /// <summary>
    /// ARC-SCRIPT-4323: the load's rebinding of the hosts that borrow the session, with both refusals checked before anything changes: the inventory host attaches the restored session (a save whose taken items disagree with the
    /// loaded maps' seeds is refused, the item would be lost or duplicated, ARC-UI-004), and the dialog host reads its state from it (ARC-SCRIPT-006: a session whose dialog values it cannot read is refused). The caller disposes
    /// the restored session on a refusal and swaps in <see cref="LoadedHosts.Talk"/>; the hosts that are built over the session again (the use-script host, the AI host) it resets itself.
    /// </summary>
    public static LoadedHosts AdoptLoaded(AreaInventoryHost? inventory, AreaConversationHost? talk, GameSessionOwner loaded)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        if (inventory?.Attach(loaded) is { } attached && attached != GameSessionFailure.None) return new(LoadRefusal.InventoryMismatch, attached, null);
        try { return new(LoadRefusal.None, GameSessionFailure.None, talk?.Rebind(loaded)); }
        catch (ArgumentException) { return new(LoadRefusal.DialogUnreadable, GameSessionFailure.None, null); }
    }

    /// <summary>
    /// ARC-SCRIPT-4351: the end of a load's rebinding, once every host has been moved to the loaded session: the hooks the world set on the replaced session are dropped (they close over the world's hosts, which must not stay
    /// reachable from a session nobody uses) and the replaced session is disposed. The AI host of the replaced session is not retired (the viewer does not at a load either: its runs belong to the session that goes). The
    /// viewer's <c>ReplaceAreaSession</c> and the quest kit's load both end with it.
    /// </summary>
    public static void ReleaseReplaced(GameSessionOwner? previous)
    {
        if (previous is null) return;
        previous.KillNotice = null; previous.RaisedFollowers.Bind(null, null); previous.RaisedPools.Bind(null, null); previous.DyingScript = null; previous.KillStarted = null; previous.DangerHookScript = null; previous.NpcLifeTarget = null;
        previous.Dispose();
    }

    /// <summary>
    /// ARC-SCRIPT-4351: a load that keeps the world's hosts and moves them to a restored session, as one piece: <see cref="AdoptLoaded"/> with its refusals first (nothing changes on a refusal, the caller disposes
    /// <paramref name="loaded"/>), then <paramref name="rebind"/> (the caller's own hosts: it swaps in <see cref="LoadedHosts.Talk"/> and builds the hosts that take the session in their constructors over
    /// <paramref name="loaded"/>), then <see cref="ReleaseReplaced"/> for <paramref name="previous"/> (an AI host of the replaced session is simply dropped by the caller, as the viewer drops it).
    /// </summary>
    public static LoadedHosts ReplaceSession(GameSessionOwner? previous, GameSessionOwner loaded, AreaInventoryHost? inventory, AreaConversationHost? talk, Action<LoadedHosts> rebind)
    {
        ArgumentNullException.ThrowIfNull(rebind);
        var adopted = AdoptLoaded(inventory, talk, loaded);
        if (adopted.Refusal != LoadRefusal.None) return adopted;
        rebind(adopted);
        ReleaseReplaced(previous);
        return adopted;
    }
}
