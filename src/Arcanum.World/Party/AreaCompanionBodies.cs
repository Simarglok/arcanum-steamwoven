using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-4328 (slice 3c of #4292): what the companion bodies need from the side that shows the world, kept narrow: the callbacks of the group that read live state (the destroyed and switched-off
/// objects, a critter's death, the AI host's hold, movers and trap spotting, the live doors) and the one attach of a carried companion's list. The viewer implements it over its AI host, object targets and
/// inventory (<c>ViewerCompanionLive</c>); the headless quest kit implements it over its world, where a follower never meets a destroyed object, a trap or an AI mover (the neutral answers below). Nothing here
/// decides a rule: the placement, the walk and the loyalty are the group's, the order is <see cref="AreaCompanionBodies"/>'s.
/// </summary>
public interface ICompanionBodiesLive
{
    /// <summary>ARC-WORLD-065: the shown map's objects the session destroyed or switched off (the companions step over them as the PC does).</summary>
    IReadOnlySet<AreaObjectKey> Removed();
    /// <summary>ARC-WORLD-5470: the cells of the chart whose trap the PC's side knows (<see cref="AreaPcOverlay.KnownTraps(AreaChart)"/>).</summary>
    IReadOnlySet<CellCoord>? KnownTraps(AreaChart chart);
    /// <summary>The burning cells of the chart the companion keeps out of (<see cref="AreaPcOverlay.Fires"/>).</summary>
    IReadOnlySet<CellCoord>? Fires(AreaChart chart, string entity);
    /// <summary>The light of the chart's cells when the companion keeps to the dark (<see cref="AreaPcOverlay.WayLight"/>).</summary>
    Func<CellCoord, int>? WayLight(AreaChart chart, string entity);
    /// <summary>ARC-WORLD-075: whether a T0 critter record is dead now (outside combat mode they walk through living critters; the dead are not checked on a goal or a segment end).</summary>
    bool CritterDead(AreaObjectKey key);
    /// <summary>ARC-WORLD-115: the AI host holds this companion while it fights: it walks only the host's steps.</summary>
    bool HeldByAi(string entity);
    /// <summary>Whether a spell or a state keeps the companion from walking (<see cref="AreaAiHost.FollowHoldOf"/>); none without an AI host.</summary>
    FollowHold HoldOf(string entity);
    /// <summary>ARC-RENDER-5384: whether the walk the AI host gives the companion has steps left (<see cref="AreaAiHost.WalkGoesOn"/>).</summary>
    bool WalkGoesOn(string entity);
    /// <summary>ARC-WORLD-5458: the pace the companion walks at now, by its Speed (<see cref="WalkPaces"/>).</summary>
    GaitPace PaceOf(string entity);
    /// <summary>ARC-WORLD-5468: the timing of the body the companion has now (<see cref="AreaCritterArtFiles.Timing"/>); null when it has none to read.</summary>
    GaitTiming? TimingOf(string entity, AreaObjectRecord row);
    /// <summary>ARC-RENDER-2564 (0x42EDC0): a concealed follower the host does not hold steps the stealth walk below prowling expert; its training is its own sheet's, none reads as untrained.</summary>
    SkillTraining ProwlingTraining(string entity);
    /// <summary>The AI host's movers laid over a companion's overlay (identity without a host).</summary>
    AreaOccupancy WithAiMovers(AreaOccupancy occupancy);
    /// <summary>ARC-AI-4169: the live doors a follower plans over (null when none are bound).</summary>
    IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage>? Passages(string entity);
    /// <summary>ARC-AI-4169: a follower's own walk starts a step: the closed doors it crosses are used and opened; false when a use refuses, so the step does not go.</summary>
    bool StepDoors(string entity, AreaStepAssessment step);
    /// <summary>ARC-MAGIC-1189: a companion on its own follow walk spots a trap on its next tile (its own spot attempt, as the AI host's walkers do).</summary>
    bool TrapSpottedOn(string entity, CellCoord cell);
    /// <summary>A follower stands at the centre of a world cell: whether it slips there (<see cref="AreaAiHost.SlipsOn"/>).</summary>
    bool SlipsOn(string entity, CellCoord cell);
    /// <summary>The follower that slipped falls (<see cref="AreaAiHost.KnockDown"/>).</summary>
    void KnockDown(string entity);
    /// <summary>ARC-SCRIPT-3530: a companion carried from another map (or another window of the shown map number) has its list read and attached, so a script's item questions find it.</summary>
    void AttachHome(GameSessionOwner session, string entity, int homeMap);
}

/// <summary>
/// ARC-SCRIPT-4328: the companion bodies of the shown map, shared by the viewer and the headless quest kit (they were <c>BindAreaCompanions</c> and <c>DriveAreaCompanions</c> in the viewer and the thin twin
/// <c>QuestCompanions</c>). It owns the group of the moment: the templates a rebuild holds (<see cref="VisitorsHere"/>, <see cref="Included"/>), the group built over the session with the callbacks of
/// <see cref="ICompanionBodiesLive"/> (<see cref="Bind"/>) and the drive of the group after the hero's advance with the loyalty pass (<see cref="Drive"/>). What stays with the caller: the led map NPCs and
/// created critters (their templates), the frame adoption, the portraits, the logs, the tile scripts and traps of the steps. Caller-serialized, like the world.
/// </summary>
public sealed class AreaCompanionBodies(ICompanionBodiesLive live)
{
    private (ObjectMark? Group, AreaScriptCompanion[] List) _scriptRows = (null, []);

    /// <summary>The group of the moment (null before the first bind and after <see cref="Unbind"/>).</summary>
    public AreaCompanionGroup? Group { get; private set; }

    /// <summary>The companions as the use-script host reads them, built once per group: a script asks for them for every object it places.</summary>
    public IReadOnlyList<AreaScriptCompanion> ScriptRows()
    {
        if (!ReferenceEquals(_scriptRows.Group, ObjectMark.Of(Group)))
            _scriptRows = (ObjectMark.Of(Group), Group?.Companions.Select(c => new AreaScriptCompanion(c.Entity, c.Speaker.Row, c.Template.Home.RuntimeMap)).ToArray() ?? []);
        return _scriptRows.List;
    }

    /// <summary>The templates the shown map's rules see: those a companion stands for here (<see cref="AreaCompanionPlacement.Included"/>) whose speaker is not a corpse (ARC-WORLD-037, ARC-WORLD-049: a dead NPC is a corpse where it lies, never a moving companion).</summary>
    public static IReadOnlyList<AreaCompanionTemplate> Included(GameSessionOwner session, IEnumerable<AreaCompanionTemplate> templates, Func<AreaSpeaker, bool> speakerDead) =>
        templates.Where(t => AreaCompanionPlacement.Included(session, t) && !speakerDead(t.Speaker)).ToArray();

    // The templates the last Living left out as dead: only one of these can come back to the group by a raise.
    private AreaCompanionTemplate[] _leftOutDead = [];

    /// <summary><see cref="Included"/>, and the dead ones it leaves out are remembered for <see cref="Raised"/>.</summary>
    public IReadOnlyList<AreaCompanionTemplate> Living(GameSessionOwner session, IReadOnlyList<AreaCompanionTemplate> templates, Func<AreaSpeaker, bool> speakerDead)
    {
        ArgumentNullException.ThrowIfNull(templates); ArgumentNullException.ThrowIfNull(speakerDead);
        var living = Included(session, templates, speakerDead);
        var held = living.Select(t => t.Entity).ToHashSet(StringComparer.Ordinal);
        _leftOutDead = [.. templates.Where(t => !held.Contains(t.Entity) && speakerDead(t.Speaker))];
        return living;
    }

    /// <summary>
    /// The companions the group was built without because they were dead, that live again and stand on <paramref name="map"/> (their home map or another): the group is to be built again with them (ARC-COMBAT-6497).
    /// One the raise does not give back to the party stays with the AI host (<see cref="AreaCompanionPlacement.Included"/>).
    /// </summary>
    public IReadOnlyList<string> Raised(GameSessionOwner session, SessionMapId map, Func<AreaSpeaker, bool> speakerDead) => _leftOutDead.Length == 0 ? [] :
        [.. Included(session, _leftOutDead, speakerDead).Where(t => AreaCompanionPlacement.Where(session, t.Home, t.Entity).Map == map).Select(t => t.Entity)];

    /// <summary>Whether a companion of the group is dead, by its life in the session: the map's holders name a dead visitor of another map only after its list is attached, which the build does.</summary>
    public static bool Fallen(GameSessionOwner session, AreaCombatHost? combat, AreaCompanion companion)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(companion);
        return combat?.Build(session, companion.Entity).Combat is { } build && session.QueryLife(build.Target).View is { } life && life.Status.IsDead;
    }

    private (ObjectMark Session, long Revision)? _deathsLooked;
    private readonly HashSet<string> _builtForDeath = new(StringComparer.Ordinal);

    /// <summary>
    /// Whether the group has to be built again because a companion of it died (<paramref name="fallen"/>; the kill takes it out of the leader's followers, ledger CW12, and nothing else builds the group then) or one it left out
    /// as dead is raised here (<see cref="Raised"/>, with <paramref name="speakerDead"/>; null when the caller's group leaves no dead out). Looked at once per session revision. A dead companion the new group
    /// still holds is answered once, not at every revision. The caller builds the group and says so with <see cref="BuiltForDeaths"/>.
    /// </summary>
    public bool DeathsChanged(GameSessionOwner session, SessionMapId map, Func<AreaCompanion, bool> fallen, Func<AreaSpeaker, bool>? speakerDead)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(fallen);
        if (Group is not { } group) return false;
        var stamp = (ObjectMark.Of(session), session.Version.Revision);
        if (_deathsLooked == stamp) return false;
        _deathsLooked = stamp;
        var changed = group.Companions.Where(fallen).Select(c => c.Entity).ToHashSet(StringComparer.Ordinal);
        if (speakerDead is not null) changed.UnionWith(Raised(session, map, speakerDead));
        _builtForDeath.IntersectWith(changed);
        if (changed.All(_builtForDeath.Contains)) return false;
        _builtForDeath.UnionWith(changed);
        return true;
    }

    /// <summary>The group was built again after <see cref="DeathsChanged"/>: one the new group left out dead may be raised at once, and the revision the build itself made is looked at.</summary>
    public void BuiltForDeaths(GameSessionOwner session, Func<AreaCompanion, bool> fallen)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(fallen);
        _builtForDeath.IntersectWith(Group?.Companions.Where(fallen).Select(c => c.Entity) ?? []);
        _deathsLooked = (ObjectMark.Of(session), session.Version.Revision);
    }

    /// <summary>The stand body of <paramref name="template"/> on its home cell with the visual it draws; null for a template without a drawn body.</summary>
    public static (AreaDrawCommand Command, AreaVisualRecord Visual)? BodyOf(AreaCompanionTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.Commands.FirstOrDefault(c => c.Identity == template.Key) is { } command && template.Visuals.TryGetValue(command.Visual, out var visual) ? (command, visual) : null;
    }

    /// <summary>
    /// ARC-SCRIPT-4864: the stand body of <paramref name="template"/> moved from its home cell to <paramref name="world"/> on <paramref name="chart"/>, by the shift the companion group gives a moving body
    /// (<see cref="AreaCompanionGroup.Commands"/>: charts share one projection), with the visual it draws; null for a template without a drawn body.
    /// ARC-RENDER-5551: <paramref name="rest"/> is the pixel offset recorded for it (a push cut by its death leaves one); null draws it at its map data's.
    /// </summary>
    public static (AreaDrawCommand Command, AreaVisualRecord Visual)? PlacedBody(AreaCompanionTemplate template, AreaChart chart, CellCoord world, (int X, int Y)? rest = null)
    {
        ArgumentNullException.ThrowIfNull(template); ArgumentNullException.ThrowIfNull(chart);
        if (BodyOf(template) is not var (command, visual)) return null;
        var at = chart.ToChart(new AreaStepCell(world.X, world.Y));
        double du = at.X - template.HomeOrigin.X, dv = at.Y - template.HomeOrigin.Y;
        int px = (int)Math.Round(40 * (dv - du), MidpointRounding.AwayFromZero), py = (int)Math.Round(20 * (du + dv), MidpointRounding.AwayFromZero);
        var mapOffset = new AreaAiNpc(template.Entity, template.Speaker.Row, default).MapOffset;
        var (dropX, dropY) = rest is { } kept ? (kept.X - mapOffset.X, kept.Y - mapOffset.Y) : (0, 0);
        if (rest is { } off && (dropX, dropY) != (0, 0))
        {
            var (first, second) = AreaScenePlan.SameCellRanks(off.X, off.Y);
            command = command with { FirstRank = first, SecondRank = second, StepOffsetX = dropX, StepOffsetY = dropY };
        }
        return (command with
        {
            Destination = new TerrainRect(checked(command.Destination.X + px + dropX), checked(command.Destination.Y + py + dropY), command.Destination.Width, command.Destination.Height),
            MapX = world.X, MapY = world.Y,
        }, visual);
    }

    /// <summary>One visiting companion's body, or why it could not be read (the lines are the caller's log).</summary>
    public sealed record VisitorBodies(IReadOnlyList<AreaCompanionTemplate> Bodies, IReadOnlyDictionary<string, IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame>> Frames,
        IReadOnlyList<string> Unread, IReadOnlyList<string> Log);

    /// <summary>
    /// ARC-DEV-079 (MIG4): the companions standing on the shown map whose body its own scene does not draw (<see cref="AreaVisitors.Here"/>, over the map's own templates and the <paramref name="led"/> ones) get
    /// their body, and the frames it draws, from their home map's data through <see cref="AreaHomeDirectory.Body"/>. A body that cannot be read is named in <see cref="VisitorBodies.Unread"/> and left out,
    /// never guessed; a created critter has no home map to read (ARC-MAGIC-050: its body is its own, the caller's).
    /// </summary>
    public static VisitorBodies VisitorsHere(GameSessionOwner session, SessionMapId map, IReadOnlyList<AreaCompanionTemplate> own, IReadOnlyList<AreaCompanionTemplate> led,
        Func<CellCoord, bool> shown, AreaHomeDirectory? homes)
    {
        var visitors = AreaVisitors.Here(session, map, [.. own, .. led], shown);
        var bodies = new List<AreaCompanionTemplate>(); var unread = new List<string>(); var log = new List<string>();
        var frames = new Dictionary<string, IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame>>(StringComparer.Ordinal);
        // ARC-AI-1646: one home read builds the bodies of every NPC the party holds that no dialog template covers.
        homes?.Lead(visitors.Select(v => v.Entity));
        foreach (var visitor in visitors.Where(v => SessionCreatedObject.KindOf(v.Entity) != SessionCreatedKind.Critter))
        {
            var (template, read, detail) = homes?.Body(visitor.Entity, visitor.HomeMap, visitor.HomeCell)
                ?? (null, new Dictionary<AreaFrameKey, DecodedAreaFrame>(), "no home map reader");
            if (template is null)
            {
                unread.Add($"{visitor.Entity} ({detail})");
                log.Add($"ARC-DEV-079 visitor body unread entity={visitor.Entity} home={visitor.HomeMap} stored={visitor.HomeCell} reason={detail}");
                continue;
            }
            bodies.Add(template); frames[visitor.Entity] = read;
            log.Add($"ARC-DEV-079 visitor body entity={visitor.Entity} home={visitor.HomeMap} script={template.Speaker.ScriptId} frames={read.Count}");
        }
        return new(bodies, frames, unread, log);
    }

    /// <summary>
    /// Builds the group over the session as it is now (the viewer's <c>BindAreaCompanions</c>): the templates become the moving actors of <paramref name="grid"/>'s map at the PC's time, each carried companion's list is
    /// attached (the caller attached the lists of the fallen before, <see cref="AreaInventoryHost.AttachFallenHolders"/>, so the companions' windows are read last) and the group's callbacks read <see cref="ICompanionBodiesLive"/>; a follower plans and steps over the live doors and opens the closed ones on its way (ARC-AI-4169). The caller adopts the
    /// frames, binds its portraits and says what was skipped (<see cref="AreaCompanionGroup.Skipped"/>).
    /// </summary>
    public AreaCompanionGroup Bind(IReadOnlyList<AreaCompanionTemplate> templates, GameSessionOwner session, AreaGridSession grid, SessionMapId map, GaitTiming? timing)
    {
        // ARC-UI-039: never the hero body's timing (the caller passes none when the hero's grid has none); ARC-WORLD-5468: each companion's own body's, the human's where that does not read.
        var group = AreaCompanionGroup.Create(templates, grid.Snapshot, grid.Chart, session, map, grid.State.Time, timing);
        foreach (var companion in group.Companions) live.AttachHome(session, companion.Entity, companion.Template.Home.RuntimeMap);
        group.Removed = live.Removed;
        var chart = grid.Chart;
        group.KnownTraps = () => live.KnownTraps(chart);
        group.Fires = entity => live.Fires(chart, entity);
        group.WayLight = entity => live.WayLight(chart, entity);
        group.Dead = live.CritterDead;
        group.HeldByAi = live.HeldByAi;
        group.HoldOf = live.HoldOf;
        group.WalkGoesOn = live.WalkGoesOn;
        group.PaceOf = live.PaceOf;
        group.TimingOf = live.TimingOf;
        group.ProwlingTraining = live.ProwlingTraining;
        group.Extra = live.WithAiMovers;
        group.Passages = live.Passages;
        group.PlannedStepPassesNewPieces = () => session.Rules.Navigation.PlannedStepPassesNewPieces;
        group.StepDoors = live.StepDoors;
        group.StepTrap = live.TrapSpottedOn;
        group.StepSlips = live.SlipsOn; group.Falls = live.KnockDown;
        group.SentBeyond = _beyond.Sent;
        Group = group;
        return group;
    }

    private readonly AreaCompanionsBeyond _beyond = new();

    /// <summary>
    /// Whether the group has to be built again before this frame's <see cref="Drive"/>: a script destroyed a companion of it (<see cref="AreaCompanionGroup.HoldsDestroyed"/>), or a follower that stood outside the loaded window is back
    /// (<see cref="AreaCompanionsBeyond.CameBack"/>). The caller records where the others stand and builds it.
    /// </summary>
    public bool RosterChanged(GameSessionOwner owner, MovementState pc, SimulationTime frontier) =>
        Group is { } group && (group.HoldsDestroyed(owner) | _beyond.CameBack(owner, group, pc, frontier, live.HoldOf));

    /// <summary>The group is gone (a map change, a quick load, a rebuild).</summary>
    public void Unbind() { Group = null; _leftOutDead = []; }

    /// <summary>What one frame of the group did: the drive and the loyalty steps that changed the session or were refused.</summary>
    public sealed record Frame(AreaCompanionFrame.Driven Driven, IReadOnlyList<(AreaCompanion Companion, SessionLoyaltyResult Result)> Loyalty);

    /// <summary>
    /// One frame after the PC's advance to <paramref name="frontier"/> (the viewer's <c>DriveAreaCompanions</c>): every following companion drives to it (ARC-COMBAT-020: in a turn-based round a companion moves only
    /// on its own subturn, by its AI, the others stand), then the loyalty pass runs with <paramref name="talk"/> as the PC side (none without a conversation state, and none in a round). Null without a group.
    /// The caller logs, runs the tile scripts and traps of the steps and refreshes its portraits.
    /// </summary>
    public Frame? Drive(GameSessionOwner owner, MovementState pc, SimulationTime frontier, AreaChart? tiles, AreaConversationState? talk, AreaAiHost? ai)
    {
        if (Group is not { } group) return null;
        var round = owner.QueryCombatRound() is not null;
        var tile = pc.CommittedCell;
        var driven = AreaCompanionFrame.Drive(group, owner, pc, frontier, round, tiles);
        if (_beyond.TakeCameBack() is { Count: > 0 } back && tiles is not null)
            driven = driven with { Entered = [.. group.Companions.Where(c => back.Contains(c.Entity)).Select(c => (c, tiles.ToWorld(tile))), .. driven.Entered] };
        IReadOnlyList<(AreaCompanion Companion, SessionLoyaltyResult Result)> loyalty = !round && talk is not null ? AreaCompanionFrame.Loyalty(group, owner, pc, frontier, talk, ai) : [];
        return new(driven, loyalty);
    }
}
