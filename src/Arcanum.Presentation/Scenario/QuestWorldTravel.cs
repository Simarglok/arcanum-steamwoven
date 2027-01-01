using Arcanum.Session;
using Arcanum.Simulation.ChangeOfPlace;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-DEV-4418 (viewer rules S2): the hero's change of map in the kit, headless. A queued transfer (a jump point, a script's teleport) is taken as the
/// viewer's per-frame pass takes it (<c>ProcessAreaMapTransfer</c>): the session's change of place is requested and run through the shared
/// <see cref="AreaMapChange"/> (the same decisions as the viewer's), the destination is opened over the same session (the viewer's load of the scene)
/// and the arrival resumes the change, which writes the hero and the travellers there. The windows, the fade and the drawing are not here.
/// </summary>
public sealed partial class QuestWorld
{
    private sealed class MapLive(QuestWorld world, Func<ChangeOfPlaceRequest, SessionMapId, SessionMoveList, ChangeOfPlaceReadiness>? ready = null) : IMapChangeLive
    {
        public GameSessionOwner? Session => world.Session;
        public AreaCombatHost? Combat => world.Combat;
        public AreaInventoryHost? Inventory => world.Inventory;
        public AreaCompanionGroup? Group => world._bodies?.Group;
        public AreaAiHost? Ai => world._ai;
        public int CurrentMap => world.MapNumber;
        public void RecordCompanions(string reason)
        {
            if (world._bodies?.Group is not { } group) return;
            var failure = group.Record(world.Session);
            if (failure != GameSessionFailure.None) world.Note(new("companions-record-refused", reason, failure.ToString()));
        }
        public bool RunStep(ChangeOfPlaceStep step, Arcanum.Scripting.Scr.ScrTeleportFade? fade) => true;
        public void CarrySpellRuns(SessionMoveList moveList)
        {
            if (world._spellsAsked) world.SpellCaster.EndRunsLeavingMap(moveList.Travelling);
        }
        public ChangeOfPlaceReadiness ReadyDestination(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList) =>
            ready?.Invoke(request, destination, moveList) ?? ChangeOfPlaceReadiness.Ready;
        public void Log(string line) { }
    }

    /// <summary>The map's transfers (its exits, tile scripts and the queued transfer).</summary>
    public AreaMapTransfers? Transfers => _transfers;

    /// <summary>The map transfer queued and not applied yet (the transfers' <c>Pending</c>), or null.</summary>
    public AreaMapTransfer? PendingTransfer => _transfers?.Pending;

    /// <summary>
    /// Applies the pending transfer to another map, or to a place of this one outside its window: returns the world of the destination over the same session, the hero and the travelling followers
    /// there. This world is spent (its hosts belong to the map left). A transfer to a place of the shown window moves the hero and the travelling followers there and returns this world. Throws when the session refuses the change.
    /// </summary>
    public QuestWorld ApplyTransfer()
    {
        var transfer = _transfers?.Pending ?? throw new InvalidOperationException("QUEST_NO_PENDING_TRANSFER");
        _transfers.Clear();
        if (transfer.BeyondWindow) return LandBeyondWindow(transfer);
        if (transfer.SameMap) return MoveOnThisMap(transfer);
        // The viewer's ProcessAreaMapTransfer and BeginMapLoadTransfer: a change of map ends the hero's fight, and the followers that travel leave combat mode.
        _round?.LeaveForMapChange();
        var facing = Hero.StandingDirection;
        AreaMapChangeCarry? carry = null;
        var live = new MapLive(this, (request, destination, moveList) =>
        {
            // The viewer's BeginMapLoadTransfer: the companions that leave (their places recorded first) and the followers the group holds no body for.
            var leaving = AreaMapChange.LeavingCompanions(Live, moveList);
            _ai?.LeaveCombatModeForAnotherMap(moveList.Travelling);
            carry = new(MapNumber, facing, false, leaving, AreaMapChange.BodylessFollowers(Live, moveList));
            return ChangeOfPlaceReadiness.Pending;
        });
        var submitted = AreaMapChange.Submit(Session, transfer, facing, map => _transfers.Destinations.ContainsKey(map), live, _ => { },
            run => Note(new("change-of-place", transfer.To.Runtime.ToString(), run.Status.ToString())));
        if (submitted.Status != AreaMapChange.SubmitStatus.Awaiting || carry is null)
            throw new InvalidOperationException("QUEST_TRANSFER_REFUSED " + submitted.Refusal);
        var next = Open(_root, transfer.To.Name, new(checked((int)transfer.Arrival.X), checked((int)transfer.Arrival.Y)), loaded: Session, carry: AreaInventoryCarry.Of(Inventory, Session));
        foreach (var (frame, @event) in Log.Events) next.Log.Add(frame, @event);
        next.FrameCount = FrameCount;
        // The viewer's arrival: the cell the map admitted for it (its start when the authored one is not admitted), then the session's resume writes the travellers.
        var spawn = next.Chart.ToWorld(next.Chart.Spawn);
        var here = new SessionMapId(next.MapNumber); var cell = new CellCoord(checked((int)spawn.X), checked((int)spawn.Y));
        var resumed = AreaMapChange.ResumeMapChange(next.Live, Session, carry, here, cell, run => next.Note(new("change-of-place-arrived", here.RuntimeMap.ToString(), run.Status.ToString())));
        if (resumed is not { Disposition: not GameSessionDisposition.Rejected }) throw new InvalidOperationException("QUEST_ARRIVAL_REFUSED " + resumed?.Failure);
        // The viewer's open of the map (TakeTeleportedMarks, RL27): the marks of the carried followers come off and each is notified.
        next.TakeMarks(here);
        next.BindCompanions();
        return next;
    }

    // The viewer's MoveOnThisMap: the session writes the hero and the followers that travel, the hero stands on the arrival, and the arrival's tile script runs with its requests refused (RL21, RL24), then the followers' (TQ8).
    private QuestWorld MoveOnThisMap(AreaMapTransfer transfer)
    {
        var submitted = AreaMapChange.Submit(Session, transfer, Hero.StandingDirection, map => map == MapNumber, Live, _ => { }, run => Note(new("change-of-place", MapNumber.ToString(), run.Status.ToString())));
        if (submitted.Status != AreaMapChange.SubmitStatus.Completed) throw new InvalidOperationException("QUEST_TRANSFER_REFUSED " + submitted.Refusal);
        if (!Actions.Place(new(checked((int)transfer.Arrival.X), checked((int)transfer.Arrival.Y)))) throw new InvalidOperationException($"QUEST_ARRIVAL_REFUSED {transfer.Arrival}");
        _heroEntries.Clear();
        _heroEntries.Enqueue(new(transfer.Arrival, transfer.Arrival, RequestsRefused: true));
        foreach (var follower in submitted.Travelled) _npcTiles.Queue(follower, CompanionHomeMap(follower), transfer.Arrival);
        if (submitted.Travelled.Count > 0 && BindCompanions()) _aiStale = true;
        return this;
    }

    /// <summary>
    /// The hero steps on the jump point at <paramref name="cell"/> (its walk there is the caller's): the point's transfer is applied (<see cref="ApplyTransfer"/>). The kit's own steps run the tile scripts only, so a scenario takes a jump where it means to.
    /// </summary>
    public QuestWorld TakeJump(CellCoord cell)
    {
        if (HeroCell != cell) throw new InvalidOperationException($"QUEST_NOT_ON_THE_JUMP {HeroCell} {cell}");
        _transfers?.Enter(new(cell.X, cell.Y));
        return ApplyTransfer();
    }

    /// <summary>
    /// The frame's ping of an NPC's change of place (the viewer's <c>ProcessNpcChangeOfPlace</c>, the same <see cref="AreaMapChange.ProcessNpc"/>): the AI host's waiting request is made and carried out (a former follower sent home, a script's
    /// teleport of an NPC); the group is bound again and the AI host follows with the next frame when the mover left or joined it. Returns what the ping did.
    /// </summary>
    public AreaMapChange.NpcChange PingNpcChange()
    {
        var change = AreaMapChange.ProcessNpc(Live, Ai, map => map == MapNumber || _transfers?.Destinations.ContainsKey(map) == true,
            run => Note(new("change-of-place", run.Request?.Entity ?? "hero", run.Status.ToString())));
        if (change.LeftWindow) _bodies.Group?.Record(Session);
        if ((change.LeftWindow || change.Kind == AreaMapChange.NpcChangeKind.Homecoming || change is { Kind: AreaMapChange.NpcChangeKind.DepartedByScript, GroupBody: true }) && BindCompanions()) _aiStale = true;
        return change;
    }

    /// <summary>The objects the open of this map notified through their teleported marks (the viewer's notices of the follower-home smoke).</summary>
    public List<AreaMapChange.TeleportedNotice> TeleportedNotices { get; } = [];

    private IMapChangeLive Live => new MapLive(this);
}
