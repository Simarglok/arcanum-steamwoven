// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

// The windows on an NPC's way: whether its body jumps them, when its plan goes round them, and the jump itself.
public sealed partial class AreaAiHost
{
    /// <summary>Whether the NPC's body jumps a window (<see cref="WindowJumpRules.MayJump"/> on the art it is drawn with now); one whose row stores no art is not refused, and the hero's own overlay decides for the hero.</summary>
    public bool JumpsWindows(string id) => id == Pc || !TryNpc(id, out var npc)
        || AreaNpcWornArt.Now(npc.Row, id, _session, static _ => null) is not { } art || WindowJumpRules.MayJump(art);

    /// <summary>
    /// Whether the plan of this walk goes round every window while there is a way (<see cref="NavigationRuleProfile.CalmNpcJumpsWindows"/> off): the everyday walk of a calm NPC nobody leads. A fight, a flight, a follower
    /// and a script's walk take a window when it is the shorter way.
    /// </summary>
    private bool KeepsFromWindows(string id, AiPathRequest request) => !_session.Rules.Navigation.CalmNpcJumpsWindows && id != Pc && !request.Scripted
        && request.Kind is AiPathKind.ToTile or AiPathKind.Near && !_followers.ContainsKey(id) && Leader(id) is null && !_session.QueryCombatMode(SessionCombatant.Critter(id));

    /// <inheritdoc />
    public bool WindowOn(string id, CellCoord next) => Tile(id) is { } from && WindowBetween(from, next, id);
}
