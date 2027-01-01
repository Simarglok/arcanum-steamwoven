using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-4323 (slice 4, epic #4147): what the AI host's scene needs from the side that shows the world, kept to the providers the viewer and the headless quest kit read the same way: the shown map's doors and
/// portals, the companion group, the conversation state, the hero's occupancy overlay (the objects removed or switched on), the AI parameter table and the NPC sheet. Each is read at each question, so
/// the host follows the live state. The game client supplies the rest of the scene (its own windows, casting, projectiles, light, beds) itself
/// (<see cref="AreaAiAssembly.Shared"/> gives the shared part).
/// </summary>
public interface IAiSceneLive
{
    /// <summary>The session of the moment (the portals' passages read it), null while none is running.</summary>
    GameSessionOwner? Session { get; }

    /// <summary>The door host the walkers' opener goals run over, null while the map has none.</summary>
    AreaDoorHost? Doors { get; }

    /// <summary>The shown map's portals, null while the map has none.</summary>
    AreaPortals? Portals { get; }

    /// <summary>The group of the hero's companions of the moment, null without one.</summary>
    AreaCompanionGroup? Group { get; }

    /// <summary>The conversation state the follow check of a hit companion reads (null while no dialog host exists).</summary>
    AreaConversationState? TalkState { get; }

    /// <summary>The hero's occupancy overlay: the objects removed or switched on (<see cref="AreaPcOverlay"/>).</summary>
    AreaPcOverlay Overlay { get; }

    /// <summary>The AI parameter table of the module (null: none read).</summary>
    AiParameterTable? Parameters { get; }

    /// <summary>Whether the NPCs keep the human gait timing (the hero's grid has timing).</summary>
    bool HumanTiming { get; }

    /// <summary>ARC-WORLD-5468: the timing of the body an NPC or a companion of this map data's row has now, drawn or not (<see cref="AreaCritterArtFiles.Timing"/>); null when it has none to read (the human's then).</summary>
    GaitTiming? BodyTiming(string entity, AreaObjectRecord row);

    /// <summary>An NPC's skills for its skill attempts (the NPC sheet), null for one whose sheet cannot be read.</summary>
    Func<string, (SessionNpcAdvancement Loaded, Arcanum.Simulation.Character.AdvancementModifiers Modifiers)?> NpcSheet { get; }

    /// <summary>Whether the ground at a world cell of the shown map is ice (<see cref="AreaHeroGround.Icy"/>).</summary>
    bool Icy(CellCoord cell);

    /// <summary>The script hooks of the shown map's NPCs (heartbeat, combat scripts).</summary>
    AreaScriptHooks Hooks { get; }
}

/// <summary>
/// ARC-SCRIPT-4323: the composition of the shown map's AI host that is not wiring, written once: the shared part of the scene (<see cref="Shared"/>) and the host's build (<see cref="Host"/>: the host over the scene, the caller's
/// ends, the death notice and the first ticks). The viewer builds its scene on top of the core and the host again at its own moments (a window move, a change of companions); the headless quest kit builds it at the
/// scenario's start and when its companions change. Nothing here decides a rule.
/// </summary>
public static class AreaAiAssembly
{
    /// <summary>The hero's followers that the companion group (<paramref name="group"/>, its rows' keys <paramref name="companions"/>) does not hold, in order: the scene's <see cref="AreaAiScene.LedOut"/> of the viewer and the quest kit.</summary>
    public static string[] LedOut(GameSessionOwner session, AreaInventoryMap map, IReadOnlySet<string> group, IReadOnlySet<AreaObjectKey> companions)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(map); ArgumentNullException.ThrowIfNull(group); ArgumentNullException.ThrowIfNull(companions);
        var party = session.QueryParty();
        return [.. party.FollowersWithDead.Concat(party.Others.Where(o => o.LedByPc)).Select(f => f.Entity)
            .Where(f => !group.Contains(f) && (!map.TryGetRow(f, out var r) || !companions.Contains(r.Key) || Beyond(f)) && WorldAssembly.Leads(session, f)).Order(StringComparer.Ordinal)];

        // One that stands on this map outside the loaded window: the group keeps its row out of the scene, as that of one on another map, but it is still a live critter of the map.
        bool Beyond(string f)
        {
            var here = new SessionMapId(map.RuntimeMap);
            return !AreaUseScriptHost.Destroyed(session, map.RuntimeMap, f) && !AreaCompanionPlacement.StandsElsewhere(session, here, f) && AreaCompanionPlacement.StandingCell(session, here, f) is not null;
        }
    }

    /// <summary>What the game and the quest kit answer the same way over <paramref name="live"/>; the caller puts it into the scene it builds.</summary>
    /// <param name="session">The session the host runs over (read for the follow check).</param>
    /// <param name="chart">The chart of the shown window.</param>
    public static AreaAiSharedPorts Shared(IAiSceneLive live, GameSessionOwner session, AreaChart chart)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(session);
        var group = live.Group;
        // ARC-AI-4660: a route plan asks the passages and the companions at every step it assesses, and a failed plan may assess
        // twenty thousand steps; these answer from what they built the step before while it still holds (see each).
        var passages = new PassageViews();
        var companions = new CompanionCells(chart);
        return new AreaAiSharedPorts
        {
            // ARC-DEV-209 (MIG14 S3, GT49): the walkers' opener goals run over the shown map's door host; the door a step crosses is read from its T0 assessment.
            DoorWorld = () => live.Doors,
            // ARC-SCRIPT-2860 (UL3): a walker's step test asks a portal's unlock script with that walker as the triggerer.
            PassagesOf = walker => live.Portals is { } portals && live.Session is { } shown ? passages.Of(portals, shown, walker) : null,
            ShutDoorOf = (walker, step) => live.Doors?.FirstShut(step, walker)?.Entity,
            OpenRestOf = (walker, step) => { if (live is { Portals: { } portals, Session: { } shown, Doors: { } doors }) AreaPortalSteps.OpenRest(portals, shown, doors, step, walker); },
            Companions = () => live.Group is { } now ? companions.Of(now) : [],
            // ARC-AI-1515 (0x4A9650): the follow check of a companion the hero hit reads the conversation state's PC side, as its loyalty step does.
            FollowFacts = entity => live.Group?.Companions.FirstOrDefault(c => c.Entity == entity) is { } companion && live.TalkState is { } state
                ? AreaCompanionLoyalty.Facts(session, companion, state) : null,
            // ARC-SCRIPT-4325: the hero's occupancy overlay names the removed and the switched-on objects.
            Removed = () => live.Overlay.Removed(),
            IsRemoved = key => live.Overlay.IsRemoved(key),
            SwitchedOn = () => live.Overlay.SwitchedOnNpcs(),
            Pieces = () => live.Overlay.Pieces(),
            KnownTraps = () => live.Overlay.KnownTraps(chart),
            Fires = walker => live.Overlay.Fires(chart, walker),
            WayLight = walker => live.Overlay.WayLight(chart, walker),
            Parameters = live.Parameters,
            // ARC-UI-039: never the hero body's timing; ARC-WORLD-5468: each NPC's own body's, the human's where that does not read.
            Timing = live.HumanTiming ? GaitTiming.HumanFixed : null,
            BodyTiming = live.BodyTiming,
            Slippery = live.Icy,
            // ARC-WORLD-114: the NPCs' first-heartbeat and heartbeat scripts; ARC-SCRIPT-2820: the combat scripts.
            Heartbeat = live.Hooks.Heartbeat,
            CombatScript = live.Hooks.CombatScript,
            // ARC-WORLD-115: the hero's companions here fight beside it, stepping and turning through their own walk (ARC-WORLD-119: the free ones act as any NPC through the same walk).
            Followers = group is null ? null : new AreaAiFollowers(group, () => live.Group, chart),
            NpcSheet = live.NpcSheet,
        };

    }

    private static CellCoord World(AreaStepCell cell) => new(checked((int)cell.X), checked((int)cell.Y));

    // ARC-AI-4660: the passage view of the last portals, session and walker asked. A view holds nothing but those three and reads the
    // session at each lookup, so the same view answers every lookup as a new one would; only another walker, session or map's portals
    // takes a new one.
    internal sealed class PassageViews
    {
        private (AreaPortals Portals, GameSessionOwner Session, string Walker, IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage> View)? _last;

        public IReadOnlyDictionary<AreaObjectKey, AreaPortalPassage> Of(AreaPortals portals, GameSessionOwner session, string walker)
        {
            if (_last is { } last && ReferenceEquals(last.Portals, portals) && ReferenceEquals(last.Session, session) && string.Equals(last.Walker, walker, StringComparison.Ordinal))
                return last.View;
            var view = portals.Passages(session, walker);
            _last = (portals, session, walker, view);
            return view;
        }
    }

    // ARC-AI-4660: the companions with their committed cells (world cells), read from the group at each question. While the group holds the
    // same companions in the same order, each on the cell it had, the list built the last time is answered again (the same instance, so the
    // host's overlay stamp compares it by reference); otherwise a new list. The check reads only the companion objects and their grids: a
    // companion's entity id is a new string at each read, and an entity and key follow from the companion's template, which never changes.
    internal sealed class CompanionCells(AreaChart chart)
    {
        private AreaCompanion[] _companions = [];
        private IReadOnlyList<(string Entity, AreaObjectKey Key, CellCoord Cell)> _view = [];

        public IReadOnlyList<(string Entity, AreaObjectKey Key, CellCoord Cell)> Of(AreaCompanionGroup group)
        {
            ArgumentNullException.ThrowIfNull(group);
            var now = group.Companions;
            if (now.Count == _companions.Length)
            {
                var same = true;
                for (var index = 0; index < now.Count && same; index++)
                    same = ReferenceEquals(now[index], _companions[index]) && Cell(now[index]) == _view[index].Cell;
                if (same) return _view;
            }
            var companions = new AreaCompanion[now.Count];
            var cells = new (string Entity, AreaObjectKey Key, CellCoord Cell)[now.Count];
            for (var index = 0; index < cells.Length; index++)
            {
                companions[index] = now[index];
                cells[index] = (now[index].Entity, now[index].Key, Cell(now[index]));
            }
            _companions = companions; _view = Array.AsReadOnly(cells);
            return _view;
        }

        private CellCoord Cell(AreaCompanion companion) => World(chart.ToWorld(companion.Grid.State.CommittedCell));
    }

    /// <summary>
    /// The AI host over <paramref name="scene"/> with the session's death notice bound; the caller sets its ends and options, opens its residency and then schedules the first ticks (<see cref="AreaAiHost.ScheduleTicks"/>).
    /// The old host is the caller's to retire before. (No callbacks: a lambda in the caller's scope would share its closure with whatever the host keeps and hold the map's area alive.)
    /// </summary>
    public static AreaAiHost Host(GameSessionOwner session, AreaAiScene scene, AreaEventWorld events, AreaCombatWorld combatWorld, int map)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(scene);
        var host = new AreaAiHost(session, scene, events, combatWorld);
        WorldAssembly.BindKillNotice(session, host, map);
        return host;
    }
}
