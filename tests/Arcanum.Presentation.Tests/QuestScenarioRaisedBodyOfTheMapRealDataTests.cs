using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder): the bodies that lie on a map from the start are raised. Each is alive for the session, the AI, the click, the hover and the loot, also after a load, and dead again
/// after a new death. A body whose flags refuse the raise stays dead.
/// </summary>
[TestClass]
public sealed class QuestScenarioRaisedBodyOfTheMapRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    [DataRow("bmc", 8, 0)]
    [DataRow("wolf-cave", 1, 1)]
    public void A_raised_body_of_the_map_is_alive_for_everybody(string map, int raisable, int refusing)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, map, QuestWorld.MapStart(root, map));
        world.StartRound(); world.StartAi();
        var bodies = world.Ai.Scene.Npcs.Select(npc => npc.Entity).Where(world.Session.QueryNpcDead).ToArray();
        Assert.AreEqual(raisable + refusing, bodies.Length);
        List<string> raised = [], refused = [];
        foreach (var body in bodies)
        {
            Dead(true, body, "as the map has it");
            var result = world.Session.Heal(world.Session.Version, Life(body), new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            var stands = result.Outcome!.Events.HasFlag(LifeEvents.Resurrected);
            Dead(!stands, body, "after the spell");
            (stands ? raised : refused).Add(body);
        }
        Assert.AreEqual((raisable, refusing), (raised.Count, refused.Count));
        world.SaveAndLoad(); world.StartAi();
        foreach (var body in refused) Dead(true, body, "refused and loaded");
        foreach (var body in raised)
        {
            Dead(false, body, "raised and loaded");
            Assert.AreEqual(GameSessionDisposition.Changed, world.Session.Kill(world.Session.Version, Life(body)).Disposition);
            Dead(true, body, "killed again");
        }

        AreaCombatHost Combat() { var session = world.Session; return new(world.Inventory, session: () => session); }
        SessionLifeTarget Life(string body) => Combat().Critter(body)!.Target;
        void Dead(bool dead, string body, string when)
        {
            Assert.AreEqual(dead, world.Session.QueryNpcDead(body), $"{when}: the session");
            Assert.AreEqual(dead, world.Session.QueryNpcDeadByLife(body), $"{when}: by life");
            Assert.AreEqual(dead, world.Ai.MoverDead(body), $"{when}: the AI's steps");
            Assert.AreEqual(dead, world.Ai.DeadCritter(body), $"{when}: the AI's targets");
            Assert.AreEqual(dead, Combat().Target(world.Session, body)!.Dead, $"{when}: the click, the hover and the loot");
            // The art it stands with from the raise on (0x4B58C0), and its cell while it lives and has not moved.
            var npc = world.Ai.Scene.Npcs.Single(n => n.Entity == body);
            var stands = !dead || raised.Contains(body);
            int Animation(uint art) => Arcanum.Simulation.Equipment.WeaponArtRules.AnimationOf(art);
            var stored = Animation(unchecked((uint)npc.Row.EffectiveFields.Single(f => f.Slot == 0).Number!.Value));
            Assert.AreEqual(stands ? 0 : stored, Animation(AreaNpcWornArt.Now(npc.Row, body, world.Session, _ => null)!.Value), $"{when}: its art");
            if (world.Ai.Movers.Of(body) is null) Assert.AreEqual(!dead, world.Ai.StandingWithoutBlocker().Any(n => n.Entity == body), $"{when}: its cell");
        }
    }
}
