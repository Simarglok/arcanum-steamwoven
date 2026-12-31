using Arcanum.Data.Objects;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The decoy as the AI sees it, on the installed data (opt-in <c>DAT_ROOT</c>): a dull foe (intelligence below 5) goes for it past a nearer hero, a clever one leaves it alone, and it neither fights nor flees itself.</summary>
[TestClass]
public sealed class QuestScenarioDecoyTargetRealDataTests
{
    private const string Map = "crash site cave";
    // Two foes that attack on sight: intelligence 4 with perception 9, intelligence 11 with perception 8.
    private const int Clockwork = 27411, Dull = 27403, Clever = 27341;

    private static QuestWorld? World(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return null; }
        var world = QuestWorld.Open(root, Map, QuestWorld.MapStart(root, Map));
        world.UseRules(mode);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        return world;
    }

    private static string Make(QuestWorld world, int prototype, int dx, int dy = 0)
    {
        var made = world.Session.CreateObject(world.Session.Version, SessionCreatedKind.Critter, prototype, new SessionMapId(world.MapNumber), new(world.HeroCell.X + dx, world.HeroCell.Y + dy)).Object!.Entity;
        world.SyncCreatedCritters();
        return made;
    }

    // Whom the foe fights: every change of it over the frames; and every danger state the decoy was in meanwhile.
    private static (List<string> Targets, HashSet<DangerState> Decoy) Fights(QuestWorld world, string foe, int frames, string? decoy = null)
    {
        var (seen, states) = (new List<string>(), new HashSet<DangerState>());
        for (var frame = 0; frame < frames; frame++)
        {
            world.Frames(1);
            if (world.Ai.Danger(foe) is { State: DangerState.CombatFocus, Source: { } source } && (seen.Count == 0 || seen[^1] != source)) seen.Add(source);
            if (decoy is not null) states.Add(world.Ai.Danger(decoy).State);
        }
        return (seen, states);
    }

    private static void Calm(HashSet<DangerState> states) => Assert.AreEqual(nameof(DangerState.None), string.Join(",", states), "the decoy neither fights nor flees");

    /// <summary>Only the name number 6719 of the record makes a decoy: the Clockwork and the Explosive Decoy have it, the Illuminated Decoy (6400) has not.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven), DataRow(RuleMode.Original)]
    public void The_clockwork_and_the_explosive_decoy_are_decoys_and_the_illuminated_one_is_none(RuleMode mode)
    {
        if (World(mode) is not { } world) return;
        using var _ = world;
        foreach (var (prototype, decoy) in new[] { (Clockwork, true), (OwnPrototypes.ExplosiveDecoy, true), (OwnPrototypes.IlluminatedDecoy, false), (Dull, false) })
            Assert.AreEqual(decoy, world.Ai.Find(Make(world, prototype, 3))!.Decoy, $"{prototype}");
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, Clockwork), DataRow(RuleMode.Original, Clockwork), DataRow(RuleMode.Steamwoven, OwnPrototypes.ExplosiveDecoy), DataRow(RuleMode.Original, OwnPrototypes.ExplosiveDecoy)]
    public void A_dull_foe_goes_for_the_decoy_past_a_nearer_hero(RuleMode mode, int prototype)
    {
        if (World(mode) is not { } world) return;
        using var _ = world;
        var decoy = Make(world, prototype, 5);
        var foe = Make(world, Dull, 1);
        Assert.IsTrue(world.Ai.Distance(foe, AiSchedulerRules.Pc) < world.Ai.Distance(foe, decoy), "setup: the hero is nearer");
        var (targets, states) = Fights(world, foe, 60, decoy);
        Assert.AreEqual(decoy, string.Join(",", targets.Distinct()), $"{world.Ai.TraceOf(foe)?.Danger}");
        Calm(states);
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven), DataRow(RuleMode.Original)]
    public void A_clever_foe_leaves_the_decoy_alone_even_when_the_throw_set_it_on_it(RuleMode mode)
    {
        if (World(mode) is not { } world) return;
        using var _ = world;
        var decoy = Make(world, Clockwork, 5);
        var foe = Make(world, Clever, 4);
        Assert.IsTrue(world.Ai.Distance(foe, decoy) < world.Ai.Distance(foe, AiSchedulerRules.Pc), "setup: the decoy is nearer");
        Assert.AreEqual(AiSchedulerRules.Pc, string.Join(",", Fights(world, foe, 60, decoy).Targets), world.Ai.TraceOf(foe)?.Danger);
        // The thrown item's script: the decoy attacks everyone near it.
        world.Ai.ScriptAttack(decoy, foe);
        var states = Fights(world, foe, 30, decoy).Decoy;
        Assert.AreNotEqual(decoy, world.Ai.Danger(foe).Source, "it lets go of it at its next pass (the hero may lie dead by now)");
        var life = world.Session.QueryLife(world.Combat.Build(world.Session, decoy).Combat!.Target).View!.Status;
        Assert.AreEqual(life.MaxHitPoints, life.HitPoints, "and has not struck it");
        Calm(states);
    }

    /// <summary>A round is on and the foe beside the hero fights him; the decoy thrown then takes a dull one off him.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven), DataRow(RuleMode.Original)]
    public void Thrown_in_a_round_it_takes_a_dull_foe_off_the_hero_beside_it(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, QuestWorld.MapStart(root, Map));
        world.StartRound();
        world.StartKnockdown();
        world.UseSpells();
        world.StartAi();
        world.UseRules(mode);
        world.Frames(5);
        var foe = Make(world, Dull, 1);
        Assert.AreEqual(AiSchedulerRules.Pc, string.Join(",", Fights(world, foe, 60).Targets), "it fights the hero");
        world.RoundHost!.ToggleTurnBased();
        Assert.IsTrue(world.TurnBasedSetting, world.TurnBasedNotice);
        for (var frame = 0; frame < 200 && world.Session.QueryCombatRound() is null; frame++) world.Frames(1);
        Assert.IsNotNull(world.Session.QueryCombatRound(), "the round is on");
        var decoy = Make(world, Clockwork, 5);
        world.Ai.ScriptAttack(decoy, foe);
        Assert.AreEqual(decoy, world.Ai.Danger(foe).Source, "it turns to the decoy at once");
        var (targets, states) = Fights(world, foe, 60, decoy);
        Assert.AreEqual(decoy, string.Join(",", targets), "and stays with it");
        Calm(states);
    }
}
