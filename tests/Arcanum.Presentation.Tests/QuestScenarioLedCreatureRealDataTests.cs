using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder; ledger R6844-2 to R6844-4): two creatures of the sector to the east of the start's are led into it, and the hero goes into the cave and comes back. The window of the way out holds the
/// cells they were led to, and the sector of their own places is not loaded. One at peace is on its own place again and a dead one where it fell; one that hunts the hero or lies unconscious is where it was left in Steamwoven, and on its own place in Original.
/// </summary>
[TestClass]
public sealed class QuestScenarioLedCreatureRealDataTests
{
    private const int East = 1453, Inner = East * 64 - 6;

    public enum Led { AtPeace, Hunting, Unconscious, Dead }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, Led.AtPeace, true, Led.Hunting, false)]
    [DataRow(RuleMode.Original, Led.AtPeace, true, Led.Hunting, true)]
    [DataRow(RuleMode.Steamwoven, Led.Unconscious, false, Led.Dead, false)]
    [DataRow(RuleMode.Original, Led.Unconscious, true, Led.Dead, false)]
    public void A_led_creature_goes_home_when_the_hero_returns_unless_it_hunts_or_lies(RuleMode mode, Led first, bool firstGoesHome, Led second, bool secondGoesHome)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, "Arcanum1-024-fixed", new(92958, 82592));
        world.UseRules(mode);
        world.UseResidency();
        world.StartRound(); world.StartAi();
        var main = world.MapNumber;
        var led = world.Ai.Scene.Npcs.Where(n => n.Origin.X >> 6 == East && !world.Session.QueryNpcDeadByLife(n.Entity)).OrderBy(n => n.Origin.X).Take(2).ToArray();
        Assert.AreEqual(2, led.Length);
        foreach (var npc in led)
            while (world.Ai.Tile(npc.Entity) is { } at && at.X > Inner) world.Ai.BeginCritterUntestedStep(npc.Entity, new(at.X - 1, at.Y), true);
        Become(led[0].Entity, first); Become(led[1].Entity, second);
        var left = led.Select(n => world.Ai.Tile(n.Entity)!.Value).ToArray();

        var there = QuestScenarioMapChangeRealDataTests.UseExit(world, site => site.DestinationRuntime != main) ?? throw new AssertFailedException("the Crash Site has the way into the cave");
        there.StartRound(); there.StartAi(); there.Frames(5);
        var back = QuestScenarioMapChangeRealDataTests.UseExit(there, site => site.DestinationRuntime == main) ?? throw new AssertFailedException("the cave has the way out");
        back.UseResidency();
        back.StartRound(); back.StartAi();
        foreach (var (at, own) in left.Zip(led, (at, npc) => (at, npc.Origin)))
            Assert.AreEqual((true, false), (back.SectorLoaded(at), back.SectorLoaded(own)), "the sector it was led to is loaded, the one of its own place is not");
        back.Frames(5);
        Placed("after the cave");
        back.SaveAndLoad(); back.UseResidency(); back.StartAi(); back.Frames(5);
        Placed("after a load");

        void Become(string npc, Led what)
        {
            var session = world.Session;
            var life = new AreaCombatHost(world.Inventory, session: () => session).Critter(npc)!.Target;
            if (what == Led.Hunting)
                Assert.AreEqual(GameSessionDisposition.Changed, session.SetDangerState(session.Version, new()
                {
                    Entity = npc, State = DangerState.CombatFocus, Target = SessionCombatant.Hero,
                    Reaction = new SessionDangerReaction(new(50, CharacterRace.Human, false, false), new(CharacterRace.Human, 0, 0, [], [], [], false), 0),
                }).Disposition);
            if (what == Led.Unconscious) Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, life, new LifeDamage { Fatigue = 200 }).Disposition);
            if (what == Led.Dead) Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, life).Disposition);
            Assert.AreEqual((what == Led.Unconscious, what == Led.Dead), session.QueryLife(life).View is { } view ? (view.Status.IsUnconscious, view.Status.IsDead) : default, $"{npc} {what}");
        }
        void Placed(string when)
        {
            Assert.AreEqual(firstGoesHome ? led[0].Origin : left[0], back.Session.QueryNpcPlace(led[0].Entity)?.World, $"{when}, {first}: {back.Ai.TraceOf(led[0].Entity)?.Route}");
            Assert.AreEqual(secondGoesHome ? led[1].Origin : left[1], back.Session.QueryNpcPlace(led[1].Entity)?.World, $"{when}, {second}: {back.Ai.TraceOf(led[1].Entity)?.Route}");
        }
    }
}
