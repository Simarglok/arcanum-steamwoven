using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

// ARC-SCRIPT-4328: the hero's followers' bodies of a headless scenario are the shared AreaCompanionBodies (the viewer binds and drives the same class): this file is the kit's side of it, which templates are in
// the group (the shown map's own speakers, the visitors from their home maps, the critters the session created and the led map NPCs) and the live reads. Nothing here decides a rule.
public sealed partial class QuestWorld
{
    private string _bodiesStamp = "";
    private string _createdPartyLooked = "";

    private string CreatedPartyNow() => AreaCompanionTemplate.CreatedPartyEntities(Session, new(MapNumber), entity => Combat.Target(Session, entity) is { Dead: true });

    // The viewer's SyncCreatedCompanions, SyncLedMapNpcCompanions, SyncDestroyedCompanions and RebuildGroupOnCompanionDeath: a created critter that joined, left, died or showed itself outside a dialog, a map NPC, with a dialog or without, that joined or left the party outside a dialog, a companion that a script destroyed, one that died and one raised on this map change the group in that frame, and the AI host with it: a destroyed one would else be asked for before the next frame.
    private void SyncCompanions(AreaGridSession pc)
    {
        if (_companions is null || _bodies.Group is null) return;
        if (CreatedPartyNow() == _createdPartyLooked && !LedPartyChanged() && !_bodies.RosterChanged(Session, pc.State, pc.State.Time)
            && !_bodies.DeathsChanged(Session, new(MapNumber), CompanionFallen, SpeakerDead)) return;
        CompanionsChanged();
        _bodies.BuiltForDeaths(Session, CompanionFallen);
        TakeChangedGroup();
    }

    private bool SpeakerDead(AreaSpeaker speaker) => Inventory.IsDeadNpc(Session, MapNumber, speaker.Row.Key);

    private bool CompanionFallen(AreaCompanion companion) => AreaCompanionBodies.Fallen(Session, Combat, companion);

    /// <summary>Builds the group over the session as it is now (the viewer's <c>BindAreaCompanions</c>); true when the set of companions changed since the last bind.</summary>
    private bool BindCompanions()
    {
        var map = Area.Snapshot.RuntimeMap; var grid = (AreaGridSession)Hero.Session!;
        var led = LedTemplates();
        var visitors = AreaCompanionBodies.VisitorsHere(Session, new(map), _ownTemplates, led, cell => grid.Chart.Contains(grid.Chart.ToChart(new(cell.X, cell.Y))), _homes);
        // ARC-WORLD-5729: as the viewer's bind, before the templates are asked who is dead.
        Inventory.AttachFallenHolders(Session, map);
        _createdPartyLooked = CreatedPartyNow();
        var templates = _bodies.Living(Session, [.. _ownTemplates, .. visitors.Bodies, .. CreatedPartyTemplates(grid), .. led], SpeakerDead);
        // A destroyed companion keeps its template (the group keeps its map row out of the scene) but has no body, nor has one that stands outside the window: the set of bodies changed.
        bool Beyond(string entity) => AreaCompanionPlacement.StandingCell(Session, new(map), entity) is { } at && !grid.Chart.Contains(grid.Chart.ToChart(new(at.X, at.Y)));
        var stamp = string.Join(",", templates.Select(t => AreaUseScriptHost.Destroyed(Session, t.Home.RuntimeMap, t.Entity) ? "gone " + t.Entity : Beyond(t.Entity) ? (Session.QueryCompanion(t.Entity).LedByPc ? "beyond " : "free beyond ") + t.Entity : t.Entity));
        if (_bodies.Group is not null && stamp == _bodiesStamp) return false;
        _bodiesStamp = stamp;
        // The viewer's NoteFallenCompanions: a companion that died is recorded where it fell before the group goes on without it.
        _bodies.Group?.RecordFallen(Session, CompanionFallen);
        var group = _bodies.Bind(templates, Session, grid, new(map), GaitTiming.HumanFixed);
        // The viewer's AdmitCompanionSpeakers (ARC-DEV-081): every companion standing here is a speaker of the one conversation host, so it can be talked to.
        foreach (var companion in group.Companions) Talk.AdmitVisitor(companion.Template, out _);
        return true;
    }

    /// <summary>One frame after the hero's advance (the viewer's <c>DriveAreaCompanions</c>): the group drives to the hero's frontier, the loyalty pass runs and the tile scripts of the steps run (the kit meets no trap).</summary>
    private void DriveCompanions()
    {
        if (Hero.Session is not AreaGridSession pc) return;
        SyncCompanions(pc);
        if (_bodies.Drive(Session, pc.State, pc.State.Time, Area.Plan.Chart, Talk.State, _ai) is not { } frame) return;
        foreach (var (companion, result) in frame.Loyalty) Note(new("loyalty", ScriptOf(companion.Entity), $"{result.Disposition} {result.Step?.Kind}"));
        foreach (var (companion, cell) in frame.Driven.Entered)
        {
            if (Dialog.Open is not null) break;
            CompanionTileScripts.Run(_transfers, [(companion, cell)], TileScripts);
        }
    }

    // The kit's live side: a follower meets the destroyed objects, the dead critters and the AI movers on its way as in the viewer (the shared overlay, ARC-SCRIPT-4325); a trap it never spots (the neutral answer); it plans over the doors of the map and opens the closed ones.
    private sealed class CompanionLive(QuestWorld world) : ICompanionBodiesLive
    {
        public IReadOnlySet<AreaObjectKey> Removed() => world.PcOverlay.Removed();
        public IReadOnlySet<CellCoord>? KnownTraps(AreaChart chart) => world.PcOverlay.KnownTraps(chart).PcSide;
        public IReadOnlySet<CellCoord>? Fires(AreaChart chart, string entity) => world.PcOverlay.Fires(chart, entity);
        public Func<CellCoord, int>? WayLight(AreaChart chart, string entity) => world.PcOverlay.WayLight(chart, entity);
        public bool CritterDead(AreaObjectKey key) => world.PcOverlay.CritterDead(key);
        public bool HeldByAi(string entity) => world._ai?.Holds(entity) == true;
        public FollowHold HoldOf(string entity) => world._ai?.FollowHoldOf(entity) ?? FollowHold.None;
        public bool WalkGoesOn(string entity) => world._ai?.WalkGoesOn(entity) == true;
        public GaitPace PaceOf(string entity) => WalkPaces.Npc(world.Session, world.Combat, entity);
        public GaitTiming? TimingOf(string entity, AreaObjectRecord row) => world.BodyTiming(entity, row);
        public SkillTraining ProwlingTraining(string entity) => SkillTraining.None;
        public AreaOccupancy WithAiMovers(AreaOccupancy occupancy) => world.PcOverlay.ForCompanion(occupancy);
        public IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage>? Passages(string entity) => world._portals.Passages(world.Session, entity);
        public bool StepDoors(string entity, AreaStepAssessment step) => AreaPortalSteps.OpenForFollower(world._portals, world.Session, world._doors, entity, step).Allowed;
        public bool TrapSpottedOn(string entity, CellCoord cell) => false;
        public bool SlipsOn(string entity, CellCoord cell) => world._ai?.SlipsOn(entity, cell) == true;
        public void KnockDown(string entity) => world._ai?.KnockDown(entity);
        public void AttachHome(GameSessionOwner session, string entity, int homeMap) => world.Inventory.AttachCompanionHome(session, entity, homeMap);
    }
}
