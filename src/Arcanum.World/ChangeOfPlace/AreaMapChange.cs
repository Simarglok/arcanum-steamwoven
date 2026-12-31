using Arcanum.Data.Maps;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.ChangeOfPlace;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4418 (viewer rules S2): what the map change reads from the host that shows the map (the viewer, or the quest kit). The decisions of the
/// hero's change of place and of an NPC's homecoming (who travels, which edits the arrival writes, what a failed load leaves) live in the
/// hosts of this file; this is their narrow live side (the MIG15 recipe).
/// </summary>
public interface IMapChangeLive
{
    GameSessionOwner? Session { get; }
    AreaCombatHost? Combat { get; }
    AreaInventoryHost? Inventory { get; }
    /// <summary>The group of the shown map's companion bodies, or null while none is bound.</summary>
    AreaCompanionGroup? Group { get; }
    /// <summary>The AI host of the shown map (a script's teleport of a free NPC writes its departure edits), or null.</summary>
    AreaAiHost? Ai { get; }
    /// <summary>The runtime number of the map shown now.</summary>
    int CurrentMap { get; }
    /// <summary>The group writes where each companion stands before the hero leaves (the viewer's RecordAreaCompanions).</summary>
    void RecordCompanions(string reason);
    /// <summary>The host's part of a presentation step of the change (sound, movies, fade-in). False stops the change there.</summary>
    bool RunStep(ChangeOfPlaceStep step, ScrTeleportFade? fade);
    /// <summary>The spell runs that name an object that does not travel end (the cast host's).</summary>
    void CarrySpellRuns(SessionMoveList moveList);
    /// <summary>The destination is another map: the host starts its load (the viewer) or opens it at once (the kit); the arrival resumes the change.</summary>
    ChangeOfPlaceReadiness ReadyDestination(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList);
    /// <summary>A line for the log of the run (the viewer prints it; the kit keeps it).</summary>
    void Log(string line);
}

/// <summary>The carried part of a map change: what the arrival writes for the travellers (the viewer's handoff, the kit's).</summary>
public sealed record AreaMapChangeCarry(int FromMap, NeighborDirection ArrivalFacing, bool Fallback,
    IReadOnlyList<(AreaCompanionTemplate Template, NeighborDirection Facing)>? Companions, IReadOnlyList<AreaBodylessFollower>? Bodyless);

/// <summary>
/// ARC-DEV-4418: the map-change decisions moved from the viewer's ChangeOfPlace partial: the transfer facts of a move list, the followers the
/// group holds no body for, the three hosts of the session's change of place and the arrival placement. The viewer and the quest kit call the
/// same code through <see cref="IMapChangeLive"/>.
/// </summary>
public static class AreaMapChange
{
    private static bool GroupHolds(IMapChangeLive live, string entity) => live.Group?.Companions.Any(c => c.Entity == entity) == true;

    /// <summary>
    /// ARC-DEV-073 (MIG10): what the session's move list asks the host for. A follower that is unconscious (0x45D800: no fatigue left, not undead) is
    /// ordered to wait and stays behind, with its wait timer from the roster facts. ARC-WORLD-2118 (GR14): the followers of a follower travel too, those
    /// this host can move: a created critter and a critter the shown group holds. ARC-WORLD-2132: a map NPC a companion leads is a companion of the group too.
    /// </summary>
    public static SessionTransferFacts TransferFacts(IMapChangeLive live)
    {
        var session = live.Session; var host = live.Combat;
        return new SessionTransferFacts
        {
            // ARC-DEV-076 (MIG3): by identity, wherever the companion stands (no home-map fallback).
            NoFatigue = entity => session is not null && host is not null && GroupHolds(live, entity) && AreaLife.Unconscious(session, host, entity) == true,
            FollowersOf = leader => session is null ? [] : session.QueryFollowers(leader)
                .Where(follower => SessionCreatedObject.KindOf(follower) == SessionCreatedKind.Critter || GroupHolds(live, follower) || BodylessTravels(live, session, follower)).ToArray(),
            // ARC-SCRIPT-4278: a direct follower a script's teleport left on another map is not the hero's change's to carry.
            Elsewhere = entity => session is not null && !GroupHolds(live, entity) && AreaCompanionPlacement.StandsElsewhere(session, new(live.CurrentMap), entity),
            WaitFacts = entity => session is not null && live.Group?.Companions.FirstOrDefault(c => c.Entity == entity) is { } companion
                ? (live.Ai is { } ai ? ai.WithMindControl(AreaCompanionRoster.WaitFacts(companion.Facts, session.QueryHeroPartySide()), entity) : AreaCompanionRoster.WaitFacts(companion.Facts, session.QueryHeroPartySide())) : null,
        };
    }

    /// <summary>ARC-WORLD-2161 (tail of #2132): the followers of the hero's change of place that the shown group holds no body for, stood on the destination by the session's placement edits alone.</summary>
    public static IReadOnlyList<AreaBodylessFollower> BodylessFollowers(IMapChangeLive live, GameSessionOwner session, IEnumerable<string> travelling, ICollection<string>? unresolved)
    {
        var map = live.Inventory?.Maps.FirstOrDefault(m => m.RuntimeMap == live.CurrentMap);
        return AreaLedMapNpcs.Bodyless(session, new(live.CurrentMap), travelling, entity => GroupHolds(live, entity),
            entity => map is not null && map.TryGetRow(entity, out var row) && row.Type == 16 && row.WorldX is { } x && row.WorldY is { } y ? new CellCoord(checked((int)x), checked((int)y)) : null,
            // ARC-RENDER-5735: the AI host's one answer; without the host its recorded place, else its map data.
            entity => live.Ai?.FacingOf(entity) ?? (session.QueryNpcPlace(entity) is { } place && place.Map.RuntimeMap == live.CurrentMap ? place.Facing
                : map is not null && map.TryGetRow(entity, out var row) ? new AreaAiNpc(entity, row, default).MapFacing : null), unresolved);
    }

    private static bool BodylessTravels(IMapChangeLive live, GameSessionOwner session, string follower)
    {
        var unresolved = new List<string>();
        if (BodylessFollowers(live, session, [follower], unresolved).Count == 1) return true;
        foreach (var entity in unresolved) live.Log($"ARC-WORLD-2161 bodyless follower entity={entity} has no readable home on this map: it stays behind");
        return false;
    }

    /// <summary>ARC-WORLD-2161: <see cref="BodylessFollowers(IMapChangeLive, GameSessionOwner, IEnumerable{string}, ICollection{string}?)"/> for a move list, named on the log (the departure's).</summary>
    public static IReadOnlyList<AreaBodylessFollower> BodylessFollowers(IMapChangeLive live, SessionMoveList? moveList)
    {
        if (moveList is null || live.Session is not { } session) return [];
        var unresolved = new List<string>();
        var found = BodylessFollowers(live, session, moveList.Travelling, unresolved);
        foreach (var follower in found) live.Log($"ARC-WORLD-2161 bodyless follower entity={follower.Entity} home={follower.Home.RuntimeMap} stored={follower.HomeWorld.X},{follower.HomeWorld.Y} travels by placement edits");
        foreach (var entity in unresolved) live.Log($"ARC-WORLD-2161 bodyless follower entity={entity} has no readable home: it stays behind");
        return found;
    }

    /// <summary>The companions that leave this map in the session's move list, with their facing, their placement recorded first.</summary>
    public static IReadOnlyList<(AreaCompanionTemplate Template, NeighborDirection Facing)> LeavingCompanions(IMapChangeLive live, SessionMoveList moveList)
    {
        if (live.Group is not { } group || live.Session is null) return [];
        live.RecordCompanions("leaving the map");
        return group.Leaving(moveList);
    }

    // A map a load or a window move brings (not a change of place): the carried session records the actor on the arrival map in one step.
    public static GameSessionMutationResult PlaceArrival(GameSessionOwner session, AreaMapChangeCarry carry, SessionMoveList? moveList, SessionMapId here, CellCoord cell)
    {
        // ARC-WORLD-037: the companions that follow the PC arrive on the same cell in the same session step.
        var companions = carry.Fallback || carry.Companions is not { } leaving ? []
            : leaving.SelectMany(c => AreaCompanionGroup.Arrive(c.Template, new(carry.FromMap), here, cell, c.Facing)).Concat(BodylessArrivals(carry, here, cell)).ToArray();
        // ARC-DEV-073: the move list taken at the request (wait orders, FM6, the travellers' events) goes with the placement.
        return session.ApplyChanges(session.Version, new ActorPlacement(here, cell, carry.ArrivalFacing), companions, carry.Fallback || carry.Companions is null ? null : moveList);
    }

    // ARC-WORLD-2161: the followers the shown group held no body for stand on the arrival by placement edits (the move list carries them whole).
    private static IEnumerable<MapChangeEdit> BodylessArrivals(AreaMapChangeCarry carry, SessionMapId here, CellCoord cell) =>
        carry.Fallback || carry.Bodyless is not { } bodyless ? [] : bodyless.SelectMany(f => AreaCompanionGroup.Arrive(f, new(carry.FromMap), here, cell));

    /// <summary>
    /// The map published for a change of place resumes it: the travellers are written here when this is its destination (a published map that is not
    /// the request's destination stops the change, and the origin is loaded again). On the origin loaded again (a failed load) the change stops with
    /// none of its payload written and null is returned: the actor is stood on its origin cell as before (<see cref="PlaceArrival"/>). A destination whose
    /// change no longer waits is refused, never placed without the move list.
    /// </summary>
    public static GameSessionMutationResult? ResumeMapChange(IMapChangeLive live, GameSessionOwner session, AreaMapChangeCarry carry, SessionMapId here, CellCoord cell, Action<ChangeOfPlaceRun> log)
    {
        var request = session.ChangeOfPlaceInProgress ? session.QueryChangeOfPlace() : null;
        if (carry.Fallback)
        {
            if (request is not null) log(session.ResumeChangeOfPlace(new ArrivalHost(live, carry, here, cell), ready: false));
            return null;
        }
        if (request is null)
        {
            live.Log("ARC-DEV-113 change of place refused: no change waits for the arrival");
            return new(GameSessionDisposition.Rejected, GameSessionFailure.ChangeOfPlaceStopped, session.Version);
        }
        var revision = session.Version.Revision;
        var run = session.ResumeChangeOfPlace(new ArrivalHost(live, carry, here, cell), ready: request.DestinationMap == here.RuntimeMap);
        log(run);
        return run.Status == ChangeOfPlaceRunStatus.Completed
            ? new(session.Version.Revision == revision ? GameSessionDisposition.NoChange : GameSessionDisposition.Changed, GameSessionFailure.None, session.Version)
            : new(GameSessionDisposition.Rejected, run.Failure == GameSessionFailure.None ? GameSessionFailure.ChangeOfPlaceStopped : run.Failure, session.Version);
    }

    /// <summary>ARC-WORLD-2038 (TT20): the hero's teleport a dialog script, a deferred call or an item script asks for is refused (the text) or queued as the map transfer the host takes at its next safe point, as a door's script's is.</summary>
    public static string? HeroTeleportRefusal(AreaMapTransfers? transfers, ScrTeleport teleport) =>
        transfers is null ? "no map transfers for this map" : transfers.ScriptTeleportRefusal(teleport);

    /// <summary>The queue half of <see cref="HeroTeleportRefusal"/>: the transfer's use result, or null when this map has no transfers.</summary>
    public static AreaMapUseResult? RequestHeroTeleport(AreaMapTransfers? transfers, ScrTeleport teleport) => transfers?.QueueScriptTeleport(teleport);

    /// <summary>What an NPC's change of place did (<see cref="ProcessNpc"/>).</summary>
    public enum NpcChangeKind { Idle, NotDone, DepartedByScript, PlacedByScript, Homecoming }

    /// <summary>The NPC's change of place the ping carried out: its kind, the request, whether the mover was a body of the shown group, and the AI host's placement answer of a script's teleport on this map.</summary>
    public sealed record NpcChange(NpcChangeKind Kind, ChangeOfPlaceRequest? Request, bool GroupBody, string? Placed, ChangeOfPlaceRun? Run, IReadOnlyList<string>? Departed = null)
    {
        /// <summary>Whether a script's teleport on this map took a body of the shown group out of the loaded window (<see cref="AreaCompanion.Beyond"/>): the group is to be built again.</summary>
        public bool LeftWindow { get; init; }
    }

    /// <summary>
    /// ARC-DEV-116 (MIG11 slice S5, RL21, FM10, ledger WS6): the ping of an NPC's change of place, the frame step's first thing (TM12). The host first makes the next request it holds
    /// (<see cref="AreaAiHost.FlushHomecomings"/>); a pending request that is not the hero's runs through <see cref="HomecomingHost"/>: a former follower on a map that is not its teleport map is moved
    /// there (its placement edits, the away change, its events and links through the session's mover payload). The host that shows the map binds the group again and refreshes its status after it.
    /// </summary>
    public static NpcChange ProcessNpc(IMapChangeLive live, AreaAiHost host, Func<int, bool> listed, Action<ChangeOfPlaceRun> log)
    {
        if (live.Session is not { } owner) return new(NpcChangeKind.Idle, null, false, null, null);
        host.FlushHomecomings();
        if (owner.ChangeOfPlaceInProgress || owner.QueryChangeOfPlace() is not { IsPlayerCharacter: false } request) return new(NpcChangeKind.Idle, null, false, null, null);
        // ARC-SCRIPT-4225: whether the mover is a companion body of the shown group (a disbanded one that a script teleports): its departure is the group's, and the group is bound again after it.
        // ARC-SCRIPT-4281: the followers a script's teleport takes along are read before the run (the move list's own).
        var followers = request.Caller == ChangeOfPlaceCaller.Script ? host.ScriptFollowerTree(request.Entity) : [];
        var body = live.Group?.Companions.Any(c => c.Entity == request.Entity || followers.Contains(c.Entity)) == true;
        var run = owner.ProcessChangeOfPlace(new HomecomingHost(live, listed));
        log(run);
        if (run.Status != ChangeOfPlaceRunStatus.Completed) return new(NpcChangeKind.NotDone, request, body, null, run);
        // ARC-WORLD-1837 (TT20): a script's teleport of an NPC alone to a cell of the shown map: the session's payload wrote nothing for the body, so the AI host stands it on the cell now.
        // ARC-WORLD-2039 (FM1): an NPC that left the shown scene: the session's payload recorded its place on the other map and its away change.
        // ARC-SCRIPT-3631 (IV62): the mover and the followers it took along left the shown map; the host closes the windows they are a party of.
        if (request.Caller == ChangeOfPlaceCaller.Script && request.DestinationMap != live.CurrentMap) return new(NpcChangeKind.DepartedByScript, request, body, null, run, [request.Entity, .. followers]);
        if (request.Caller == ChangeOfPlaceCaller.Script)
            return new(NpcChangeKind.PlacedByScript, request, body, string.Join("; ", new[] { request.Entity }.Concat(followers).Select(npc => host.PlaceTeleported(npc, request.Destination))), run) { LeftWindow = live.Group?.Companions.Any(c => c.Beyond) == true };
        return new(NpcChangeKind.Homecoming, request, body, null, run);
    }

    /// <summary>One object the open of a map notified through its teleported mark: its entity, its home map (the map itself when the session names none) and the cell the mark was written on.</summary>
    public sealed record TeleportedNotice(string Entity, int Home, CellCoord Cell);

    /// <summary>
    /// ARC-DEV-351 (RL27, TG9): the open of <paramref name="here"/> takes the change-of-place mark off every object that carries it there; the notification (the script of the tile it was written on) of each
    /// readable one is the host's to queue for the AI frame, named by its home map when it is not this map's (a notified object is the session's, so its death is the session's to tell). Null with the refusal when the session refuses.
    /// </summary>
    public static (IReadOnlyList<TeleportedNotice> Notices, GameSessionFailure? Refused) TakeTeleportedMarks(GameSessionOwner session, SessionMapId here)
    {
        var (result, objects) = session.TakeTeleportedMarks(session.Version, here);
        if (result.Disposition == GameSessionDisposition.Rejected) return ([], result.Failure);
        return ([.. objects.Select(marked => new TeleportedNotice(marked.Entity, EntityHomes.HomeOf(session, marked.Entity) ?? here.RuntimeMap, new(marked.Cell.X, marked.Cell.Y)))], null);
    }

    /// <summary>How <see cref="Submit"/> left the hero's change of place.</summary>
    public enum SubmitStatus { Refused, Awaiting, Completed }

    /// <summary>What the host takes from a submitted change: its status, the request's effects (the blank screen), the run, and the session's refusal (the host's status line says it).</summary>
    public sealed record Submitted(SubmitStatus Status, ChangeOfPlaceRequestEffects Effects, ChangeOfPlaceRun? Run, string? Refusal)
    {
        /// <summary>ARC-SCRIPT-2959 (ledger TQ8): the followers the change's move list took to the destination (the hero's non-waiting followers, recursively); empty unless the change ran to its end.</summary>
        public IReadOnlyList<string> Travelled { get; init; } = [];
    }

    /// <summary>
    /// The request of a settled map-mode transfer and this frame's ping (after the fade-out, when it has one): the session's request, then its process with
    /// the change host. <see cref="SubmitStatus.Awaiting"/> is another map being loaded (the arrival resumes the change); <see cref="SubmitStatus.Completed"/>
    /// the same-map change that ran to its end. The viewer's SubmitMapChange and the quest kit call this one.
    /// </summary>
    public static Submitted Submit(GameSessionOwner owner, AreaMapTransfer transfer, NeighborDirection facing, Func<int, bool> listed, IMapChangeLive live,
        Action<ChangeOfPlaceRequestEffects> blank, Action<ChangeOfPlaceRun> log)
    {
        var (flags, seconds) = AreaChangeOfPlace.Flags(transfer.Fade);
        var submitted = owner.RequestHeroChangeOfPlace(AreaChangeOfPlace.Caller(transfer.Site.Trigger), transfer.To.Runtime,
            new(checked((int)transfer.Arrival.X), checked((int)transfer.Arrival.Y)), flags, seconds, listed);
        if (!submitted.Accepted) return new(SubmitStatus.Refused, default, null, $"{submitted.Status} {submitted.Failure}");
        blank(submitted.Effects);
        var host = new ChangeHost(live, listed, facing, transfer.Fade);
        var run = owner.ProcessChangeOfPlace(host);
        log(run);
        if (run.Status == ChangeOfPlaceRunStatus.AwaitingDestination) return new(SubmitStatus.Awaiting, submitted.Effects, run, null);
        if (run.Status != ChangeOfPlaceRunStatus.Completed || !transfer.SameMap) return new(SubmitStatus.Refused, submitted.Effects, run, $"{run.Status} {run.Failure} at {run.StoppedAt}");
        return new(SubmitStatus.Completed, submitted.Effects, run, null) { Travelled = host.Travelled };
    }

    /// <summary>What the request of a landing did: <see cref="SubmitStatus.Awaiting"/> another map is being loaded (<c>elsewhere</c> was asked for it), <see cref="SubmitStatus.Completed"/> the start map is shown and
    /// the session wrote the hero's landing; the followers that travel (<c>Leaving</c>, <c>Bodyless</c>) are stood by the load of the window around it.</summary>
    public sealed record Landed(SubmitStatus Status, ChangeOfPlaceRequestEffects Effects, IReadOnlyList<(AreaCompanionTemplate Template, NeighborDirection Facing)>? Leaving,
        IReadOnlyList<AreaBodylessFollower>? Bodyless, ChangeOfPlaceRun? Run, string? Refusal)
    {
        /// <summary>The followers the move list took along on the map shown (entity keys); each is notified on the arrival cell (<see cref="LandedNotices"/>).</summary>
        public IReadOnlyList<string> Travelled { get; init; } = [];
    }

    /// <summary>The followers a landing on the map shown took along stand on the arrival cell and each runs its tile script (ledger TQ8). The move within a map writes no teleported mark, so the load of the window around it finds none to take.</summary>
    public static IReadOnlyList<TeleportedNotice> LandedNotices(GameSessionOwner session, IReadOnlyList<string> travelled, SessionMapId here, CellCoord cell) =>
        [.. travelled.Select(follower => new TeleportedNotice(follower, EntityHomes.HomeOf(session, follower) ?? here.RuntimeMap, cell))];

    /// <summary>
    /// ARC-DEV-115 (MIG11 S4, WT12, RL24, RL29), ARC-DEV-4527: the request of a landing on the start map (the world map's journey, the teleport mode's pick, an area portal, the debug teleport) and this frame's
    /// ping. From another map <paramref name="elsewhere"/> readies the destination with the followers that leave (their places recorded). On the start map the session writes the hero and the followers stay in
    /// their rows until the window around the landing stands them (a failed load must not have moved them). The viewer's RequestWorldMapLanding and the quest kit call this one.
    /// </summary>
    public static Landed Land(GameSessionOwner owner, AreaMapTransfer transfer, NeighborDirection facing, IMapChangeLive live, Action<ChangeOfPlaceRequestEffects> blank, Action<ChangeOfPlaceRun> log) =>
        Land(owner, AreaChangeOfPlace.Caller(transfer.Site.Trigger), AreaChangeOfPlace.Flags(transfer.Fade).Flags, transfer.FromMap, new(checked((int)transfer.Arrival.X), checked((int)transfer.Arrival.Y)), facing, live,
            _ => { }, blank, log, (_, _) => ChangeOfPlaceReadiness.Failed, transfer.Fade);

    public static Landed Land(GameSessionOwner owner, ChangeOfPlaceCaller caller, ChangeOfPlaceFlags flags, int startRuntime, CellCoord landing, NeighborDirection facing, IMapChangeLive live,
        Action<SessionMoveList> leaveCombatMode, Action<ChangeOfPlaceRequestEffects> blank, Action<ChangeOfPlaceRun> log,
        Func<IReadOnlyList<(AreaCompanionTemplate Template, NeighborDirection Facing)>, IReadOnlyList<AreaBodylessFollower>, ChangeOfPlaceReadiness> elsewhere, ScrTeleportFade? fade = null)
    {
        var submitted = owner.RequestHeroChangeOfPlace(caller, startRuntime, landing, flags, AreaChangeOfPlace.Flags(fade).Seconds, map => map == startRuntime);
        if (!submitted.Accepted) return new(SubmitStatus.Refused, default, null, null, null, $"{submitted.Status} {submitted.Failure}");
        blank(submitted.Effects);
        var host = new LandingHost(live, startRuntime, facing, leaveCombatMode, elsewhere, fade);
        var run = owner.ProcessChangeOfPlace(host);
        log(run);
        if (run.Status == ChangeOfPlaceRunStatus.AwaitingDestination) return new(SubmitStatus.Awaiting, submitted.Effects, host.Leaving, host.Bodyless, run, null);
        if (run.Status != ChangeOfPlaceRunStatus.Completed) return new(SubmitStatus.Refused, submitted.Effects, null, null, run, $"{run.Status} {run.Failure} at {run.StoppedAt}");
        return new(SubmitStatus.Completed, submitted.Effects, host.Leaving, host.Bodyless, run, null) { Travelled = host.Travelled };
    }

    private sealed class LandingHost(IMapChangeLive live, int startRuntime, NeighborDirection facing, Action<SessionMoveList> leaveCombatMode,
        Func<IReadOnlyList<(AreaCompanionTemplate Template, NeighborDirection Facing)>, IReadOnlyList<AreaBodylessFollower>, ChangeOfPlaceReadiness> elsewhere, ScrTeleportFade? fade) : IChangeOfPlaceHost
    {
        public IReadOnlyList<(AreaCompanionTemplate Template, NeighborDirection Facing)>? Leaving { get; private set; }
        public IReadOnlyList<AreaBodylessFollower>? Bodyless { get; private set; }
        public IReadOnlyList<string> Travelled { get; private set; } = [];

        public bool DestinationListed(int map) => map == startRuntime;

        public SessionTransferFacts TransferFacts(ChangeOfPlaceRequest request) => AreaMapChange.TransferFacts(live);

        public ChangeOfPlaceReadiness ReadyDestination(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList)
        {
            leaveCombatMode(moveList);
            Leaving = LeavingCompanions(live, moveList);
            Bodyless = BodylessFollowers(live, moveList);
            return elsewhere(Leaving, Bodyless);
        }

        public ChangeOfPlaceArrival Arrive(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList)
        {
            Leaving = LeavingCompanions(live, moveList);
            Bodyless = BodylessFollowers(live, moveList);
            Travelled = moveList.Travelling;
            return new(request.Destination, facing, []);
        }

        public bool Run(ChangeOfPlaceStep step, ChangeOfPlaceRequest request) => live.RunStep(step, fade);

        public void CarrySpellRuns(SessionMoveList moveList) => live.CarrySpellRuns(moveList);
    }

    /// <summary>The map-mode change from the map shown: a same-map payload stands the companions that travel on the arrival with the hero; another map is readied by the live side (<see cref="IMapChangeLive.ReadyDestination"/>).</summary>
    public sealed class ChangeHost(IMapChangeLive live, Func<int, bool> listed, NeighborDirection facing, ScrTeleportFade? fade) : IChangeOfPlaceHost
    {
        public bool DestinationListed(int map) => listed(map);

        public SessionTransferFacts TransferFacts(ChangeOfPlaceRequest request) => AreaMapChange.TransferFacts(live);

        public ChangeOfPlaceReadiness ReadyDestination(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList) =>
            live.ReadyDestination(request, destination, moveList);

        /// <summary>ARC-SCRIPT-2959: the followers the last arrival's move list took along (entity keys).</summary>
        public IReadOnlyList<string> Travelled { get; private set; } = [];

        public ChangeOfPlaceArrival Arrive(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList)
        {
            Travelled = moveList.Travelling;
            // ARC-WORLD-037: the companions that follow the PC are moved to the arrival with it.
            var companions = LeavingCompanions(live, moveList).SelectMany(c => AreaCompanionGroup.Arrive(c.Template, destination, destination, request.Destination, c.Facing))
                .Concat(BodylessFollowers(live, moveList).SelectMany(f => AreaCompanionGroup.Arrive(f, destination, destination, request.Destination)));
            return new(request.Destination, facing, companions.ToArray());
        }

        public bool Run(ChangeOfPlaceStep step, ChangeOfPlaceRequest request) => live.RunStep(step, fade);

        public void CarrySpellRuns(SessionMoveList moveList) => live.CarrySpellRuns(moveList);
    }

    /// <summary>The arrival of another map: the hero stands on the cell the map admitted for the arrival with the companions carried.</summary>
    public sealed class ArrivalHost(IMapChangeLive live, AreaMapChangeCarry carry, SessionMapId here, CellCoord cell) : IChangeOfPlaceHost
    {
        public bool DestinationListed(int map) => map == here.RuntimeMap;

        public SessionTransferFacts TransferFacts(ChangeOfPlaceRequest request) => new();

        public ChangeOfPlaceReadiness ReadyDestination(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList) =>
            destination == here ? ChangeOfPlaceReadiness.Ready : ChangeOfPlaceReadiness.Failed;

        public ChangeOfPlaceArrival Arrive(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList)
        {
            var companions = carry.Companions is not { } leaving ? []
                : leaving.SelectMany(c => AreaCompanionGroup.Arrive(c.Template, new(carry.FromMap), here, cell, c.Facing)).Concat(BodylessArrivals(carry, here, cell)).ToArray();
            return new(cell, carry.ArrivalFacing, companions);
        }

        public bool Run(ChangeOfPlaceStep step, ChangeOfPlaceRequest request) => live.RunStep(step, null);
    }

    /// <summary>An NPC's change of place without the hero: the companion of the shown group is carried to its destination in the session (its placement there, its away change); the destination is not opened (CP11) and the hero stays where it is.</summary>
    public sealed class HomecomingHost(IMapChangeLive live, Func<int, bool> listed) : IChangeOfPlaceHost
    {
        public bool DestinationListed(int map) => listed(map);

        public SessionTransferFacts TransferFacts(ChangeOfPlaceRequest request) => new();

        public ChangeOfPlaceReadiness ReadyDestination(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList) => ChangeOfPlaceReadiness.Ready;

        public ChangeOfPlaceArrival Arrive(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList)
        {
            // ARC-WORLD-1837: a script's teleport of a free NPC to a cell of the shown map has no body edits for the session (the AI host places it once the change ran).
            if (request.Caller == ChangeOfPlaceCaller.Script && request.DestinationMap == live.CurrentMap) return new(request.Destination, NeighborDirection.XPlus, []);
            // ARC-WORLD-2039 (FM1, FM3): a script's teleport of a free NPC to another map moves its record: the placement, away change and teleported mark the follower's trip writes.
            // ARC-SCRIPT-4225: a companion body (disbanded) is no map row of the host: it moves as the group's body does, below.
            // ARC-SCRIPT-4281 (STF1, FM1): the followers the move list holds go to the same cell, each by its own kind of edits.
            var companion = live.Group?.Companions.FirstOrDefault(c => c.Entity == request.Entity);
            if (request.Caller == ChangeOfPlaceCaller.Script && (companion is null || moveList.Travelling.Count > 1))
            {
                var edits = new List<MapChangeEdit>();
                foreach (var traveller in moveList.Travelling.Count > 0 ? moveList.Travelling : [request.Entity])
                {
                    var body = live.Group?.Companions.FirstOrDefault(c => c.Entity == traveller);
                    var own = body is not null
                        ? AreaCompanionGroup.Arrive(body.Template, new(live.CurrentMap), destination, request.Destination, body.Grid.State.Facing).ToArray()
                        : live.Ai?.ScriptDepartureEdits(traveller, destination, request.Destination)?.ToArray();
                    if (own is null) return new(request.Destination, NeighborDirection.XPlus, null!);
                    edits.AddRange(own);
                }
                return new(request.Destination, companion?.Grid.State.Facing ?? NeighborDirection.XPlus, edits);
            }
            // A mover the shown group does not hold has no body edits to write: the change stops (no placement is guessed).
            if (companion is null) return new(request.Destination, NeighborDirection.XPlus, null!);
            return new(request.Destination, companion.Grid.State.Facing,
                AreaCompanionGroup.Arrive(companion.Template, new(live.CurrentMap), destination, request.Destination, companion.Grid.State.Facing).ToArray());
        }

        public bool Run(ChangeOfPlaceStep step, ChangeOfPlaceRequest request) => true;
    }
}
