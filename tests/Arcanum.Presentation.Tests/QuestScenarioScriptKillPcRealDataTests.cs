using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4734 scenario (<c>DAT_ROOT</c>; viewer rules slice S4): the retired windowed smoke stage <c>script-kill-pc</c> (ARC-SCRIPT-3929), headless. The installed altar tile script 2151 runs for the hero
/// through the map's placed-script runner with its global variable set. The kill (58) of the PC applies: the hero is dead right after the run; the call the script scheduled raises it again before the death event
/// comes, adds the blessing, and no death cover starts.
/// </summary>
[TestClass]
public sealed class QuestScenarioScriptKillPcRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";

    // The installed altar tile script of `vendigroth underground` and the global variable and blessing it asks for (docs/research/ledger/scripts.md, ARC-SCRIPT-3929).
    private const int AltarKillScript = 2151, AltarKillVariable = 1065, AltarKillVariableValue = 15, AltarKillBlessing = 66;
    private const double FrameMilliseconds = 50;

    [TestMethod, TestCategory("RealData")]
    public void The_altar_script_kills_the_hero_and_its_scheduled_call_raises_and_blesses_before_the_death_event()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        CellCoord start;
        using (var stack = ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan!).Stack!)
        {
            var at = MapList.Read(stack).OfType(MapListType.Start)!.Start!.Value;
            start = new(checked((int)at.X), checked((int)at.Y));
        }
        var folder = Directory.CreateTempSubdirectory("arc-4734-death-");
        try
        {
            using var world = QuestWorld.Open(root, Map, start);
            world.UseSpells();
            world.StartAi();
            world.Frames(5);
            var session = world.Session;
            var death = new AreaHeroDeath();
            var host = world.DeathHost(new GameSaveLibrary(folder.FullName));
            bool HeroDead() => session.QueryLife(SessionLifeTarget.Hero).View?.Status.IsDead == true;
            bool Blessed() => session.QueryHeroBlessings(SessionBlessingKind.Blessing)?.Any(b => b.Number == AltarKillBlessing) == true;
            void Frames(int count)
            {
                for (var i = 0; i < count; i++) { world.Frames(1); death.Tick(FrameMilliseconds, host); }
            }
            death.Rebase(HeroDead());
            Frames(1);
            Assert.IsTrue(!HeroDead() && !Blessed() && death.Stage == AreaDeathStage.Watching, "the hero lives, without the blessing, and no death waits");
            Assert.AreNotEqual(GameSessionDisposition.Rejected, session.SetGlobalVariable(session.Version, AltarKillVariable, AltarKillVariableValue).Disposition, "the script's global variable is set");

            var cell = world.HeroCell;
            var placed = new MapPlacedScript(MapTransitionTrigger.TileEntry, new(0, 0), -1, new(cell.X, cell.Y), 0, 0, AltarKillScript);
            var left = session.QueryLife(SessionLifeTarget.Hero).View!.Status.HitPoints;
            world.SpellCaster!.TakeDamageSteps();
            var ran = world.Transfers!.PlacedRunner!(placed, _ => null);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, $"the altar script {AltarKillScript} applies: {ran.Detail}");
            Assert.IsTrue(HeroDead(), "the script's kill left the hero dead");
            var number = world.SpellCaster.TakeDamageSteps().Single();
            Assert.AreEqual((SessionSpellCaster.Hero, left), (number.Victim, number.Damage.HitPointDamage), "ARC-UI-5915: the kill floats the hit points it took");
            death.Tick(FrameMilliseconds, host);
            Assert.AreEqual(AreaDeathStage.Waiting, death.Stage, "the death watcher sees the death");
            Assert.IsTrue(session.QueryScriptCalls().Count >= 1, "the script scheduled its call");

            var frames = 0;
            // frames: each iteration steps the world clock by a twentieth of a second.
            for (; frames < 400 && HeroDead(); frames++)
            {
                Frames(1);
                Assert.IsFalse(death.Covering, $"the raise comes before the death cover (stage {death.Stage} after {frames} frames)");
            }
            Assert.IsFalse(HeroDead(), $"the scheduled call raised the hero (calls waiting {session.QueryScriptCalls().Count}, {world.Events.LastCallRefusal})");
            Frames(60);
            Assert.IsTrue(Blessed(), "the called script added its blessing");
            // A death event already waiting asks for the hero again and finds it alive (PD3).
            death.Tick(AreaHeroDeath.DeathDelay + 1000, host);
            Assert.IsTrue(death.Stage == AreaDeathStage.Watching && !death.Covering, $"no death cover came ({death.Stage})");
            Console.WriteLine($"script-kill-pc raised after {frames / 20.0:0.0} s of the world clock, life {session.QueryLife(SessionLifeTarget.Hero).View?.Status}");
        }
        finally { folder.Delete(true); }
    }
}
