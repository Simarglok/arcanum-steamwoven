using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-AI-6772 scenario (<c>DAT_ROOT</c>, the game folder): the bank robbery of Shrouded Hills with Virgil, with Sogg Mead Mug and with both, and whom the town's guards take as their target during the fight and
/// for a while after it (ledger R6772-3, R6772-4).
/// </summary>
[TestClass]
public sealed class QuestScenarioRobberyGuardsRealDataTests
{
    private const int Virgil = 1324, Sogg = 1644;
    private const int Afterwards = 900;
    private static readonly CellCoord TownArea = new(90226, 84176);

    // What the guards did: the party member each took as its target first, with the trace of its danger update.
    private static IReadOnlyList<string> Rob(string root, RuleMode mode, ulong seed, int[] party)
    {
        using var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        var members = party.Select(world.AddCompanion).Append(AiSchedulerRules.Pc).ToArray();
        world.UseResidency();
        world.Session.RestoreRandom(new(seed, 0));
        world.StartAi();
        world.Arrive();
        world.WaitUntil(() => world.Log.Of("said").Any(e => party[0] != Virgil || e.Subject == "1324"), 600);
        foreach (var step in QuestScenarioShroudedHillsRealDataTests.Prefix()[1..^1]) step.Act(world);
        world.UseRules(mode);
        var taken = new List<string>();
        var seen = new HashSet<(string, string)>();
        bool Look()
        {
            foreach (var npc in world.Ai.Scene.Npcs)
                if (world.Ai.Danger(npc.Entity) is { State: DangerState.CombatFocus, Focus: { } focus } && members.Contains(focus) && world.Ai.Find(npc.Entity) is { Guard: true, Dead: false }
                    && seen.Add((npc.Entity, focus)))
                    taken.Add($"{Array.IndexOf(members, focus)} {world.Ai.TraceOf(npc.Entity)?.Danger}");
            return false;
        }
        var fight = world.Log.Events.Count;
        QuestScenarioShroudedHillsRealDataTests.Fight(world, () => { Look(); return world.Flag(2108); });
        Assert.IsTrue(world.Flag(2108), $"{mode} seed {seed}: the robbers are dead");
        world.WaitUntil(Look, Afterwards);
        var blows = world.Log.Events.Skip(fight).Where(e => e.Event is { Kind: "first-hit", Detail: "robber" }).Select(e => e.Event.Subject);
        Console.WriteLine($"{mode} seed {seed} party {string.Join('+', party)}: blows [{string.Join(' ', blows)}] guards [{string.Join("; ", taken)}]");
        return taken;
    }

    /// <summary>
    /// Under Steamwoven rules no guard turns on the party, whoever is in it. Whether a townsman runs from one of them is the luck of the rolls; the scene with one who does is
    /// <c>With_a_frightened_townsman_the_guards_of_the_original_turn_on_Virgil</c>. The test asks for nothing the rolls decide:
    /// the Original rules keep the guards' attack, which comes with few seeds (counted in the ledger), so it is not asked here.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(303UL, new[] { Virgil })]
    [DataRow(0UL, new[] { Sogg })]
    [DataRow(9UL, new[] { Sogg })]
    [DataRow(4UL, new[] { Virgil, Sogg })]
    public void No_guard_turns_on_the_party_after_the_robbery(ulong seed, int[] party)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var taken = Rob(root, RuleMode.Steamwoven, seed, party);
        Assert.AreEqual(0, taken.Count, string.Join("; ", taken));
    }
}
