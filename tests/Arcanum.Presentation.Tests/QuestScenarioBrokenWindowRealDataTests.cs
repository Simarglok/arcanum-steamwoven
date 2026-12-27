using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Presentation.Scenario;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-RENDER-5758 scenario (<c>DAT_ROOT</c>, the game folder; ledger LK12, OD8), headless in the quest kit's world on the town sector: the hero's Alt+click breaks a window of a house, and the window has its busted ART at once,
/// after a save and a load, and after leaving the map by an exit and coming back. A second window is broken by a script's damage, the way a spell's reaches it. The drawing itself is the smoke stage <c>object-art</c>'s.
/// </summary>
[TestClass]
public sealed class QuestScenarioBrokenWindowRealDataTests
{
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);

    [TestMethod, TestCategory("RealData")]
    public void A_window_the_hero_breaks_has_its_busted_art_at_once_after_a_load_and_after_a_map_change()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: Town);
        world.UseSpells();
        world.StartAi();
        world.Frames(3);
        var session = world.Session; var home = world.MapNumber;
        var targets = world.ObjectTargetsNow()!;
        var windows = world.Portals.All.Where(p => !p.Art.Door && targets.Target(session, p.Key) is { Refusal: null, Object.Baseline: { Window: true, Invulnerable: false } })
            .Select(p => (Portal: p, Target: targets.Target(session, p.Key)!)).OrderBy(w => session.QueryObject(w.Target.Object!).HitPoints).ThenBy(w => w.Portal.Entity, StringComparer.Ordinal).ToArray();
        Assert.IsTrue(windows.Length > 1, "the town has windows");
        Assert.AreEqual(0, world.Portals.ChangedArts(session).Count, "all are whole");

        var (window, target) = windows.FirstOrDefault(w => StandBy(world, w.Target.Row));
        Assert.IsNotNull(window, "a window with a cell to swing from");
        world.Frames(3);
        for (var tries = 0; tries < 40 && !Broken(world, window); tries++)
        {
            Assert.AreEqual(AreaHeroObjectClickKind.Attack, world.AttackClick(window.Key).Kind);
            for (var frames = 0; frames < 2000 && world.HeroAttack is not null && !Broken(world, window); frames++) world.Frames(1);
        }
        Assert.IsTrue(Broken(world, window), "the hero broke it");
        Assert.IsTrue(world.LineOfFireNow() is not null);
        world.CancelAttack();

        var other = windows.First(w => w.Portal.Key != window.Key);
        world.SpellCaster.ApplyScriptDamage(world.SpellCastMap.IdOf(other.Portal.Key)!, session.QueryObject(other.Target.Object!).HitPoints + 100, 0, true);
        Assert.IsTrue(Broken(world, other.Portal), "a script's damage broke the other");
        Console.WriteLine($"ARC-RENDER-5758 windows={windows.Length} hero={window.Cell.X},{window.Cell.Y} art=0x{window.DataArt:X8} script={other.Portal.Cell.X},{other.Portal.Cell.Y}");

        world.SaveAndLoad();
        Assert.AreNotSame(session, world.Session);
        Assert.IsTrue(Broken(world, window) && Broken(world, other.Portal), "after the load");

        var there = QuestScenarioMapChangeRealDataTests.UseExit(world, site => site.DestinationRuntime != home) ?? throw new AssertFailedException("the town window has an exit to another map");
        Assert.AreEqual(0, there.Portals.ChangedArts(there.Session).Count, "the other map's windows are whole");
        var back = QuestScenarioMapChangeRealDataTests.UseExit(there, site => site.DestinationRuntime == home) ?? throw new AssertFailedException("the other map has an exit back");
        // The arrival may open another window of the main map; the town's window is opened over the same session.
        if (back.Portals.ByEntity(window.Entity) is null) back = back.MoveWindowToSector(QuestScenarioWindowWalkRealDataTests.Map, Town);
        Assert.IsTrue(Broken(back, window) && Broken(back, other.Portal), "after the way out and back");
        Assert.AreEqual(2, back.Portals.ChangedArts(back.Session).Count);
    }

    private static bool Broken(QuestWorld world, AreaPortal window) =>
        world.Portals.ByEntity(window.Entity) is { } now && world.Portals.ChangedArts(world.Session).TryGetValue(now.Key, out var art) && art == ObjectArtNumber.BustedPortal(window.DataArt!.Value);

    // A cell beside the window from which the hero's swing reaches it; the hero is left standing on it.
    private static bool StandBy(QuestWorld world, AreaObjectRecord row)
    {
        foreach (var (dx, dy) in new[] { (0, 0), (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
            if (world.Actions.Place(new CellCoord(checked((int)row.WorldX!.Value) + dx, checked((int)row.WorldY!.Value) + dy)) && world.HeroReaches(row, world.HeroCell)) return true;
        return false;
    }
}
