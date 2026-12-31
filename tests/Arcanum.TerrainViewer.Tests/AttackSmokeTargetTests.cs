using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>The attack smoke fights the weakest NPC the hero can see and walk to, wherever the map's window lies (ARC-DEV-6871).</summary>
[TestClass]
public sealed class AttackSmokeTargetTests
{
    private sealed record Npc(string Name, CellCoord? Stand, bool Way);

    private readonly List<string> _placed = [];

    private Task<(Npc Target, CellCoord Start)?> First(params Npc[] weakestFirst) => AttackSmokeTarget.FirstAsync(weakestFirst,
        npc => { _placed.Add(npc.Name); return Task.FromResult(npc.Stand); },
        npc => { Assert.AreEqual(npc.Name, _placed[^1], "the way is asked for with the hero on its cell"); return npc.Way; });

    [TestMethod]
    public async Task An_npc_seen_over_a_fence_is_passed_over_for_the_next_one_the_hero_can_walk_to()
    {
        var chosen = await First(new("unseen", null, true), new("fenced", new(1, 1), false), new("open", new(5, 5), true), new("stronger", new(9, 9), true));
        Assert.AreEqual(("open", new CellCoord(5, 5)), (chosen!.Value.Target.Name, chosen.Value.Start));
        CollectionAssert.AreEqual(new[] { "unseen", "fenced", "open" }, _placed, "the hero is left at the chosen one");
    }

    [TestMethod]
    public async Task No_npc_is_chosen_when_none_has_a_way_and_only_the_first_ones_are_tried()
    {
        var fenced = Enumerable.Range(0, AttackSmokeTarget.Tried).Select(i => new Npc("fenced" + i, new(i, 0), false));
        Assert.IsNull(await First([.. fenced, new("too far down", new(0, 1), true)]));
        Assert.AreEqual(AttackSmokeTarget.Tried, _placed.Count);
    }
}
