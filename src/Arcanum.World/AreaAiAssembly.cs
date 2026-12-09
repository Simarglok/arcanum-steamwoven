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
/// portals, the hero's cell, the companion group, the conversation state, the hero's occupancy overlay (the objects removed or switched on), the AI parameter table and the NPC sheet. Each is read at each question, so
/// the host follows the live state. The rest of the viewer's scene (about forty providers of the viewer's own windows, casting, projectiles, light, beds) the viewer adds to the shared core
/// (<see cref="AreaAiAssembly.Scene"/>) itself.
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

    /// <summary>The hero's cell in world cells, null while the hero has no grid.</summary>
    CellCoord? HeroCell();

    /// <summary>The hero's occupancy overlay: the objects removed or switched on (<see cref="AreaPcOverlay"/>).</summary>
    AreaPcOverlay Overlay { get; }

    /// <summary>The AI parameter table of the module (null: none read).</summary>
    AiParameterTable? Parameters { get; }

    /// <summary>Whether the NPCs keep the human gait timing (the hero's grid has timing).</summary>
    bool HumanTiming { get; }

    /// <summary>An NPC's skills for its skill attempts (the NPC sheet), null while none.</summary>
    Func<string, (SessionNpcAdvancement Loaded, Arcanum.Simulation.Character.AdvancementModifiers Modifiers)?>? NpcSheet { get; }

    /// <summary>The script hooks of the shown map's NPCs (heartbeat, combat scripts).</summary>
    AreaScriptHooks Hooks { get; }
}

/// <summary>
/// ARC-SCRIPT-4323: the composition of the shown map's AI host that is not wiring, written once: the scene's common providers (<see cref="Scene"/>) and the host's build (<see cref="Host"/>: the host over the scene, the caller's
/// ends, the death notice and the first ticks). The viewer builds its scene on top of the core and the host again at its own moments (a window move, a change of companions); the headless quest kit builds it at the
/// scenario's start and when its companions change. Nothing here decides a rule.
/// </summary>
public static class AreaAiAssembly
{
    /// <summary>The scene's common providers over <paramref name="live"/>; a caller adds its own with <c>with</c>.</summary>
    /// <param name="session">The session the host runs over (read for the follow check).</param>
    /// <param name="steps">The step evidence of the shown window.</param>
    /// <param name="npcs">The NPCs the host runs (<see cref="WorldAssembly.AiRoster"/>).</param>
    /// <param name="ledOut">The hero's followers outside the group.</param>
    public static AreaAiScene Scene(IAiSceneLive live, GameSessionOwner session, int map, AreaChart chart, AreaStepSnapshot steps, IReadOnlyList<AreaAiNpc> npcs, IReadOnlyCollection<string> ledOut, AreaCombatHost combat)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(session);
        var group = live.Group;
        return new AreaAiScene
        {
            RuntimeMap = map, Chart = chart, Steps = steps, Npcs = npcs, LedOut = ledOut, Combat = combat,
            // ARC-DEV-209 (MIG14 S3, GT49): the walkers' opener goals run over the shown map's door host; the closed portals a step crosses are read from its T0 assessment.
            DoorWorld = () => live.Doors,
            Passages = () => live.Portals is { } portals && live.Session is { } shown ? portals.Passages(shown) : null,
            // ARC-SCRIPT-2860 (UL3): a walker's step test asks a portal's unlock script with that walker as the triggerer.
            PassagesOf = walker => live.Portals is { } portals && live.Session is { } shown ? portals.Passages(shown, walker) : null,
            ClosedPortalsOf = step => live.Portals is { } portals && live.Session is { } shown ? [.. portals.CrossedClosed(shown, step, open: true).Select(p => p.Entity)] : [],
            HeroCell = live.HeroCell,
            Companions = () => live.Group is { } now ? now.Companions.Select(c => (c.Entity, c.Key, World(chart.ToWorld(c.Grid.State.CommittedCell)))).ToArray() : [],
            // ARC-AI-1515 (0x4A9650): the follow check of a companion the hero hit reads the conversation state's PC side, as its loyalty step does.
            FollowFacts = entity => live.Group?.Companions.FirstOrDefault(c => c.Entity == entity) is { } companion && live.TalkState is { } state
                ? AreaCompanionLoyalty.Facts(session, companion, state) : null,
            // ARC-SCRIPT-4325: the hero's occupancy overlay names the removed and the switched-on objects.
            Removed = () => live.Overlay.Removed(),
            IsRemoved = key => live.Overlay.IsRemoved(key),
            SwitchedOn = () => live.Overlay.SwitchedOnNpcs(),
            Parameters = live.Parameters,
            // ARC-UI-039: NPCs keep the human timing, not the hero body's.
            Timing = live.HumanTiming ? GaitTiming.HumanFixed : null,
            // ARC-WORLD-114: the NPCs' first-heartbeat and heartbeat scripts; ARC-SCRIPT-2820: the combat scripts.
            Heartbeat = live.Hooks.Heartbeat,
            CombatScript = live.Hooks.CombatScript,
            // ARC-WORLD-115: the hero's companions here fight beside it, stepping and turning through their own walk (ARC-WORLD-119: the free ones act as any NPC through the same walk).
            Followers = group is null ? null : new AreaAiFollowers(group, () => live.Group, chart),
            NpcSheet = live.NpcSheet,
        };

        static CellCoord World(AreaStepCell cell) => new(checked((int)cell.X), checked((int)cell.Y));
    }

    /// <summary>
    /// The AI host over <paramref name="scene"/>: the host, then <paramref name="configure"/> (the caller's ends and options), the session's death notice, and <paramref name="beforeTicks"/> (the caller's residency and chart);
    /// the first ticks are scheduled last. The old host is the caller's to retire before.
    /// </summary>
    /// <returns>The host and the number of ticks the schedule refused.</returns>
    public static (AreaAiHost Host, int TicksRefused) Host(GameSessionOwner session, AreaAiScene scene, AreaEventWorld events, AreaCombatWorld combatWorld, int map,
        Action<AreaAiHost>? configure = null, Action<AreaAiHost>? beforeTicks = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(scene);
        var host = new AreaAiHost(session, scene, events, combatWorld);
        configure?.Invoke(host);
        WorldAssembly.BindKillNotice(session, host, map);
        beforeTicks?.Invoke(host);
        return (host, host.ScheduleTicks());
    }
}
