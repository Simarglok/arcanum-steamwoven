using Arcanum.Data.Magic;
using Arcanum.Data.Maps;
using Arcanum.Data.Content;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4423 (<c>DAT_ROOT</c>): the headless twin of the windowed stage <c>save-resume</c> (ARC-DEV-325, B10): at the Crash Site an animal told of the hero's attack runs at them,
/// the real quick save is taken in the middle of one of its steps with a maintained spell of the hero held, and after the real quick load both go on. Ids only; no game text is read.
/// </summary>
[TestClass]
public sealed class QuestScenarioSaveResumeRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";

    [TestMethod, TestCategory("RealData")]
    public void A_running_animal_and_a_maintained_spell_go_on_after_a_save_in_mid_step()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        CellCoord start;
        using (var stack = ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan!).Stack!)
        {
            var at = MapList.Read(stack).OfType(MapListType.Start)!.Start!.Value;
            start = new(checked((int)at.X), checked((int)at.Y));
        }
        var world = QuestWorld.Open(root, Map, start);
        var directory = Directory.CreateTempSubdirectory("quest-save-resume-").FullName;
        try
        {
            world.StartAi();
            var session = world.Session;
            var spell = QuestSaveSpell.Start(world);
            var spellSlot = session.QueryMaintainBar().SlotOf(spell);
            Assert.IsNotNull(spellSlot, "the maintained spell holds a slot");

            var animals = session.QueryMapInventory(new(world.MapNumber))!.Holders
                .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
                .Select(h => (h.Entity, Build: world.Combat.Build(session, world.MapNumber, h.Entity)))
                .Where(c => c.Build.Combat is { Monstrous: true } && world.CellOf(c.Entity) is not null)
                .OrderBy(c => LifeRules.MaxHitPoints(c.Build.Combat!.Facts, 0)).ThenBy(c => c.Entity, StringComparer.Ordinal).ToArray();
            Assert.IsTrue(animals.Length > 0, "the map has animals");

            string? entity = null;
            SessionLifeTarget? npc = null;
            var startCell = default(CellCoord);
            foreach (var animal in animals.Take(24))
            {
                if (!PlaceNear(world, world.CellOf(animal.Entity)!.Value)) continue;
                world.Ai.HeroAttacked(animal.Entity);
                if (session.QueryDanger(animal.Entity).State != DangerState.CombatFocus) continue;
                for (var f = 0; f < 200 && world.Ai.Movers.Of(animal.Entity)?.Stepping(world.Ai.NowMs) != true; f++) world.Wait(1);
                if (world.Ai.Movers.Of(animal.Entity)?.Stepping(world.Ai.NowMs) != true) continue;
                entity = animal.Entity; npc = animal.Build.Combat!.Target;
                startCell = world.Ai.Movers.Of(entity)!.Cell;
                break;
            }
            Assert.IsNotNull(entity, "an animal runs at the hero");

            // Two steps of the run, then a frame in the middle of the third: the save is taken mid-action.
            var cells = new HashSet<CellCoord> { startCell };
            for (var f = 0; f < 400 && (cells.Count < 3 || world.Ai.Movers.Of(entity)?.Stepping(world.Ai.NowMs) != true); f++)
            {
                world.Wait(1);
                if (world.Ai.Movers.Of(entity) is { } at) cells.Add(at.Cell);
                if (session.QueryLife(npc!).View?.Status.IsDead == true) break;
            }
            var savedMover = world.Ai.Movers.Of(entity);
            Assert.IsTrue(savedMover is not null && savedMover.Stepping(world.Ai.NowMs) && cells.Count >= 3, $"the animal is mid-step after at least two steps ({cells.Count} cells)");
            var savedCell = savedMover!.Cell;
            Assert.AreEqual(savedCell, session.QueryNpcPlace(entity)?.World, "the session's place is the mover's cell at the save");
            var hero = world.HeroCell;
            int Distance(CellCoord cell) => Math.Max(Math.Abs(cell.X - hero.X), Math.Abs(cell.Y - hero.Y));
            var savedDistance = Distance(savedCell);
            Assert.IsTrue(savedDistance < Distance(startCell), $"the animal came nearer since its start ({Distance(startCell)} -> {savedDistance})");
            Assert.IsTrue(savedDistance >= 2, "the animal is still short of the hero at the save");
            Assert.IsTrue(session.QueryGoals().RunsOf(entity).Any(r => !r.Done), "the running animal holds a goal run at the save");

            var slot = world.QuickSave(directory);
            var savedKeys = Keys(session.Capture().Goals.Runs.Where(r => r.Owner == entity && !r.Done));
            Assert.IsTrue(savedKeys.Count > 0, "the animal's goal run is in the snapshot");
            Assert.IsTrue(session.Capture().Spells.Runs.Any(r => r.Id == spell), "the maintained spell is in the snapshot");
            world.Wait(12);
            var liveDistance = world.Ai.Movers.Of(entity) is { } live ? Distance(live.Cell) : savedDistance;
            Assert.IsTrue(liveDistance < savedDistance || session.QueryLife(npc!).View?.Status.IsDead == true, $"the live animal came nearer in twelve frames ({savedDistance} -> {liveDistance})");

            world.Load(slot);
            var loaded = world.Session;
            Assert.IsNotNull(loaded.QuerySpellRuns()[spell], "after the load the maintained spell's run is there");
            Assert.AreEqual(spellSlot, loaded.QueryMaintainBar().SlotOf(spell), "after the load the spell holds the same slot of the maintain bar");
            Assert.IsTrue(loaded.QueryEvents().Any(e => e.Kind == SessionEventKinds.SpellRun && e.Payload.Values[1] == spell && e.Payload.Values[2] == (long)SpellRunEventCode.Tick), "the spell's next tick is queued");
            Assert.AreEqual(savedCell, loaded.QueryNpcPlace(entity)?.World, "after the load the animal stands on its saved cell");
            Assert.AreEqual(hero, world.HeroCell, "after the load the hero stands on their saved cell");
            var loadedKeys = Keys(loaded.QueryGoals().Runs.Where(r => r.Owner == entity && !r.Done));
            Assert.AreEqual(0, savedKeys.Except(loadedKeys).Count(), "after the load the animal's saved run is in the table under its handle: " + string.Join(" | ", loadedKeys));
            Assert.AreEqual(DangerState.CombatFocus, loaded.QueryDanger(entity).State, "after the load the animal still fights the hero");

            _ = world.Caster;
            world.StartAi();
            Assert.AreEqual(savedCell, world.Ai.Movers.Of(entity)?.Cell, "the loaded host's mover stands on the saved cell");
            var trail = new List<CellCoord> { savedCell };
            for (var f = 0; f < 600 && Distance(trail[^1]) > 1; f++)
            {
                world.Wait(1);
                if (loaded.QueryNpcPlace(entity)?.World is { } now && now != trail[^1]) trail.Add(now);
                if (loaded.QueryLife(npc!).View?.Status.IsDead == true) break;
            }
            Assert.IsTrue(trail.Count >= 2, "after the load the animal ran on from its saved cell");
            Assert.IsTrue(Distance(trail[^1]) < savedDistance, $"after the load the animal came nearer than it was saved ({savedDistance} -> {Distance(trail[^1])})");
        }
        finally { world.Dispose(); Directory.Delete(directory, true); }
    }

    // Stands the hero 6 to 9 cells from the target on the first cell that takes them.
    private static bool PlaceNear(QuestWorld world, CellCoord target)
    {
        foreach (var range in new[] { 9, 8, 7, 6 })
            foreach (var (dx, dy) in new[] { (1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
                if (world.Actions.Place(new(target.X + dx * range, target.Y + dy * range))) return true;
        return false;
    }

    private static HashSet<string> Keys(IEnumerable<GoalRun> runs) =>
        runs.Select(r => $"{r.Handle.Slot}:{r.Handle.RunId} {r.Bottom.Goal} {r.Depth}").ToHashSet(StringComparer.Ordinal);
}
