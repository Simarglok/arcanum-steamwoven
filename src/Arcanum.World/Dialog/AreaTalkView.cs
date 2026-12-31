using Arcanum.Data.Traversal;
using Arcanum.Scripting.Dialog;
using Arcanum.Simulation.Movement;
using GamepadLab.Core;

namespace Arcanum.World;

/// <summary>
/// Where the view goes when a talk starts (0x412FD0, the middle of the dialog start; ledger CF5): once, on the tile of the one of the two who stands lower on the screen. The NPC is it only when it is really lower
/// (0x4B8680: the screen y of a tile grows with x + y); on one line it is the hero. The start refused before that and the one a hostile NPC answers leave the view alone. A talk that ends at its start on the NPC's last
/// line has moved the view too: the original reads the first node after it.
/// </summary>
public static class AreaTalkView
{
    /// <summary>Whether this start moves the view: the talk started and the NPC did not answer it as an enemy. Asked at the start only, before any reply.</summary>
    public static bool Moves(AreaConversationStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        return start is { Status: AreaConversationStartStatus.Started, Conversation: { } talk } && talk.End?.Kind != DialogEndKind.HostileRefusal;
    }

    /// <summary>Whether the view goes to the speaker and not to the hero.</summary>
    public static bool OnSpeaker((long X, long Y) hero, (long X, long Y) speaker) => speaker.X + speaker.Y > hero.X + hero.Y;

    /// <summary>The middle of the chosen tile on the chart. <paramref name="hero"/> is a chart cell, <paramref name="speaker"/> a world cell; null for a speaker that does not stand on the shown map: the hero's then.</summary>
    public static Vec2 Centre(AreaChart chart, CellCoord hero, (long X, long Y)? speaker)
    {
        ArgumentNullException.ThrowIfNull(chart);
        var at = chart.ToWorld(hero);
        return AreaCellPicking.Center(speaker is { } npc && OnSpeaker((at.X, at.Y), npc) ? chart.ToChart(new(npc.X, npc.Y)) : hero);
    }
}
