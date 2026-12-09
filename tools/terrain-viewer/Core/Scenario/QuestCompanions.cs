using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.TerrainViewer.Core.Scenario;

/// <summary>
/// ARC-SCRIPT-4298: the hero's followers' bodies of a headless scenario: the group of companions of the shown map (<see cref="AreaCompanionGroup"/>) bound and driven as the viewer binds and drives it
/// (<c>BindAreaCompanions</c>, <c>DriveAreaCompanions</c>, <c>TerrainViewerCompanions.cs</c>). The drive of the group to the hero's frontier and the loyalty pass are the shared <see cref="AreaCompanionFrame"/>, the
/// follower adapter of the AI host the shared <see cref="AreaAiFollowers"/>; what is left here is the binding (which templates are in the group) and the tile scripts of the steps, the thin twin
/// that docs/workflow/quest-scenarios.md lists. Nothing here decides a rule. Caller-serialized, like the world.
/// </summary>
internal sealed class QuestCompanions(QuestWorld world, AreaHomeDirectory homes, IReadOnlyList<AreaCompanionTemplate> own)
{
    private string _stamp = "";

    /// <summary>The group of the moment (null before the first bind).</summary>
    public AreaCompanionGroup? Group { get; private set; }

    /// <summary>The followers of the shown map as the script world names them (viewer: <c>ScriptCompanions</c>).</summary>
    public IReadOnlyList<AreaScriptCompanion> ScriptRows() =>
        Group?.Companions.Select(c => new AreaScriptCompanion(c.Entity, c.Template.Speaker.Row, c.Template.Home.RuntimeMap)).ToArray() ?? [];

    /// <summary>The companion entities a rebuild would hold now, in the order the group lists them (what decides whether the group and the AI host are built again).</summary>
    private IReadOnlyList<AreaCompanionTemplate> Templates()
    {
        var session = world.Session; var map = world.Area.Snapshot.RuntimeMap;
        var grid = (AreaGridSession)world.Hero.Session!;
        var included = own.Where(t => Included(session, t) && !world.Inventory.IsDeadNpc(session, map, t.Speaker.Row.Key)).ToList();
        var led = Array.Empty<AreaCompanionTemplate>();
        var visitors = AreaVisitors.Here(session, new(map), [.. own, .. led], cell => grid.Chart.Contains(grid.Chart.ToChart(new(cell.X, cell.Y))));
        homes.Lead(visitors.Select(v => v.Entity));
        foreach (var visitor in visitors.Where(v => SessionCreatedObject.KindOf(v.Entity) != SessionCreatedKind.Critter))
            if (homes.Body(visitor.Entity, visitor.HomeMap, visitor.HomeCell).Template is { } template) included.Add(template);
        return included;
    }

    // The viewer's CompanionIncluded: a follower or a waiting one is in the group, a free one only when it stands elsewhere than at its home.
    private static bool Included(GameSessionOwner session, AreaCompanionTemplate template)
    {
        if (session.QueryCompanion(template.Entity).Standing != CompanionStanding.Free) return true;
        var where = AreaCompanionPlacement.Where(session, template.Home, template.Entity);
        return where.Map != template.Home || where.Placement is not null || where.Error is not null;
    }

    /// <summary>Builds the group over the session as it is now (the viewer's <c>BindAreaCompanions</c>); true when the set of companions changed since the last bind.</summary>
    public bool Bind()
    {
        var session = world.Session; var map = world.Area.Snapshot.RuntimeMap;
        var grid = (AreaGridSession)world.Hero.Session!;
        var templates = Templates();
        var stamp = string.Join(",", templates.Select(t => t.Entity));
        if (Group is not null && stamp == _stamp) return false;
        _stamp = stamp;
        var group = AreaCompanionGroup.Create(templates, grid.Snapshot, grid.Chart, session, new(map), grid.State.Time, GaitTiming.HumanFixed);
        foreach (var companion in group.Companions) world.Inventory.AttachCompanionHome(session, companion.Entity, companion.Template.Home.RuntimeMap);
        group.HeldByAi = entity => world.AiOrNull?.Holds(entity) == true;
        group.Removed = () => new HashSet<AreaObjectKey>();
        // The viewer's BindAreaCompanions: a follower plans and steps over the live doors and opens the closed ones on its way (ARC-AI-4169).
        group.Passages = entity => world.Portals.Passages(session, entity);
        group.StepDoors = (entity, step) => AreaPortalSteps.OpenForFollower(world.Portals, session, world.Doors, entity, step).Allowed;
        Group = group;
        // The viewer's AdmitCompanionSpeakers (ARC-DEV-081): every companion standing here is a speaker of the one conversation host, so it can be talked to.
        foreach (var companion in group.Companions) world.Talk.AdmitVisitor(companion.Template, out _);
        return true;
    }

    /// <summary>One frame after the hero's advance to <paramref name="frontier"/> (the viewer's <c>DriveAreaCompanions</c>): the group is built again when the set changed, every following companion drives to the frontier, the
    /// loyalty pass runs and the tile scripts of the steps run.</summary>
    public void Drive(Action<AreaCompanion, AreaStepCell> tileScript)
    {
        Bind();
        if (Group is not { } group || world.Hero.Session is not AreaGridSession pc) return;
        var round = world.Session.QueryCombatRound() is not null;
        var frontier = pc.State.Time;
        var driven = AreaCompanionFrame.Drive(group, world.Session, pc.State, frontier, round, world.Area.Plan.Chart);
        if (!round) foreach (var (companion, result) in AreaCompanionFrame.Loyalty(group, world.Session, pc.State, frontier, world.Talk.State, world.AiOrNull))
            world.Note(new("loyalty", world.ScriptOf(companion.Entity), $"{result.Disposition} {result.Step?.Kind}"));
        foreach (var (companion, cell) in driven.Entered)
        {
            if (world.Dialog.Open is not null) break;
            tileScript(companion, cell);
        }
    }
}
