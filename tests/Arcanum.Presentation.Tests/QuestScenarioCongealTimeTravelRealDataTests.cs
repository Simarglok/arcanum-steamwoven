using Arcanum.Data.Characters;
using Arcanum.Data.Magic;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in scenario (<c>DAT_ROOT</c>, the game folder): the hero casts Congeal Time (76) on himself in Shrouded Hills and leaves his victims, for another map or only out of the loaded window; the end of the spell reaches them.</summary>
[TestClass]
public sealed class QuestScenarioCongealTimeTravelRealDataTests
{
    private const int Spell = 76, Slowed = 57;
    private const int WillpowerEffectNumber = 399; // the last effect number the session admits; no spell here uses it
    private const string Map = "Arcanum1-024-fixed";
    private static readonly CellCoord TownArea = new(90226, 84176);

    private static string? Root()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    private static int SlowedBy(GameSessionOwner session, string npc) => session.QueryHeldNpcEffects(npc)?.Entries.Count(e => e.Number == Slowed) ?? 0;

    private static (QuestWorld World, int Run, string[] Victims) Cast(string root)
    {
        var world = QuestWorld.Open(root, Map, TownArea);
        world.UseSpells(); world.StartAi(); world.Frames(5);
        var session = world.Session;
        Assert.AreEqual(GameSessionFailure.None, session.AddHeroEffect(session.Version, new(WillpowerEffectNumber, [new EffectChange(EffectAttributeKind.Stat, (int)CharacterStat.Willpower, EffectChangeOperator.Add, 12)]), EffectCause.Item).Failure);
        var cast = world.HeroCast(Spell, SessionSpellCaster.Hero, default, byScript: true, unresistable: true);
        Assert.IsTrue(cast.Started, $"the cast plays: {cast.Why}");
        var run = cast.Run!.Value;
        for (var i = 0; i < 400 && (world.HeroCasting || session.QuerySpellRuns()[run] is { ObjectList.Count: 0 }); i++) world.Frames(1);
        var victims = session.QuerySpellRuns()[run]!.ObjectList.Items.Select(o => o.Id).Where(id => SlowedBy(session, id) > 0).ToArray();
        Assert.IsTrue(victims.Length > 0, "the spell slowed somebody");
        Console.WriteLine($"congeal run={run} listed={session.QuerySpellRuns()[run]!.ObjectList.Count} slowed={victims.Length}");
        return (world, run, victims);
    }

    [TestMethod, TestCategory("RealData")]
    public void The_heros_change_of_map_ends_the_spell_and_gives_the_victims_their_speed_back()
    {
        if (Root() is not { } root) return;
        var (world, run, victims) = Cast(root);
        var home = world.MapNumber;
        var there = QuestScenarioMapChangeRealDataTests.UseExit(world, site => site.DestinationRuntime != home) ?? throw new AssertFailedException("the town window has an exit to another map");
        Assert.AreNotEqual(home, there.MapNumber);
        Assert.IsNull(there.Session.QuerySpellRuns()[run], "the run ended with the change of map");
        foreach (var npc in victims) Assert.AreEqual(0, SlowedBy(there.Session, npc), npc);
    }

    [TestMethod, TestCategory("RealData")]
    public void The_end_reaches_the_victims_the_window_does_not_hold_any_more()
    {
        if (Root() is not { } root) return;
        var (world, run, victims) = Cast(root);
        var far = world.StreamWindow(Map, new((TownArea.X >> 6) + 6, TownArea.Y >> 6));
        far.UseSpells();
        foreach (var npc in victims) Assert.IsNull(far.SpellCaster.Facts(npc), npc + " is outside of the window");
        CollectionAssert.AreEqual(new[] { run }, far.SpellCaster.EndRunsLeavingMap([]).ToArray());
        foreach (var npc in victims) Assert.AreEqual(0, SlowedBy(far.Session, npc), npc);
    }

    [TestMethod, TestCategory("RealData")]
    public void Every_installed_end_by_the_object_list_only_takes_effects_off_that_need_no_facts_of_the_critter()
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, Map, TownArea);
        world.UseSpells();
        var listed = world.SpellRecords.Where(r => r is not null && r.Data.Enabled && r.Areas.Length > (int)SpellRunAction.End && (r.Areas[(int)SpellRunAction.End].Targets & 1UL << 63) != 0).ToArray();
        Console.WriteLine("congeal end-by-list " + string.Join(" ", listed.Select(r => $"{r.Data.Number}:{string.Join("+", r.Of(SpellRunAction.End).Select(c => $"{c.Type}/{c.Effect?.Effect}"))}")));
        CollectionAssert.Contains(listed.Select(r => r.Data.Number).ToArray(), Spell);
        foreach (var record in listed)
            foreach (var part in record.Of(SpellRunAction.End).Where(c => c.Type == SpellComponentType.Effect))
            {
                var rule = world.SpellCaster.EffectDefinitions!(part.Effect!.Effect)!;
                Assert.IsTrue(rule.Changes.All(c => c.Kind == EffectAttributeKind.Stat && c.Attribute == 11), $"spell {record.Data.Number}: effect {rule.Number} changes the speed alone");
            }
    }
}
