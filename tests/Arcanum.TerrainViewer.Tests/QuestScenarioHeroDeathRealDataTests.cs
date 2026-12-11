using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.TerrainViewer.Core.Scenario;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-DEV-4419 scenario (<c>DAT_ROOT</c>, the game folder): the game-state half of the windowed smoke stage <c>death</c> (ARC-UI-026, ARC-UI-028, ARC-WORLD-120), headless. The hero of a
/// world on the main map dies and <see cref="AreaHeroDeath"/> runs over a <see cref="QuestDeathHost"/> (the session's life and rules, the installed slide table and picture bytes, real saves in a temporary
/// library, the real quick load): the 5 s count, the fade, the default slide (an 800 × 600 picture with its voice), the box offering this hero's newest save although another hero's is newer, the Yes that loads
/// it and leaves a living hero, and under the Original setting the reset without a box on Escape. The hero's fall animation, the picture drawn, the box and its buttons, the sounds and the cover's
/// frozen frame stay in the windowed stub of the stage. Ids and counts only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class QuestScenarioHeroDeathRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private static readonly CellCoord Start = new(92958, 82592);

    private static string? Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : null;

    private static void Tick(AreaHeroDeath death, QuestDeathHost host, int milliseconds)
    {
        for (var spent = 0; spent < milliseconds; spent += 50) death.Tick(50, host);
    }

    private static void Until(AreaHeroDeath death, QuestDeathHost host, Func<bool> done, int limitMs, string what)
    {
        for (var spent = 0; !done(); spent += 50)
        {
            Assert.IsTrue(spent < limitMs, $"{what} within {limitMs} ms (stage {death.Stage})");
            death.Tick(50, host);
        }
    }

    [TestMethod, TestCategory("RealData")]
    public void Steamwoven_offers_this_heros_save_and_yes_loads_it_with_a_living_hero()
    {
        if (Root() is not { } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var directory = Directory.CreateTempSubdirectory("quest-death-").FullName;
        try
        {
            using var world = QuestWorld.Open(root, Map, Start);
            var library = new GameSaveLibrary(directory);
            var host = world.DeathHost(library);
            var death = new AreaHeroDeath();
            Assert.AreNotEqual(GameSessionDisposition.Rejected, world.Session.SelectRules(RuleMode.Steamwoven));
            var own = world.SaveInto(library);
            Assert.IsNotNull(own, "the hero's own save is written");
            var other = world.SaveInto(library, session => AreaSaveList.Summary(session, "another hero", "") with { HeroName = "Another Hero" });
            Assert.IsNotNull(other, "another hero's save is written");
            File.SetLastWriteTimeUtc(library.Slot(other!).Path, DateTime.UtcNow.AddMinutes(1));
            Assert.AreEqual(other, library.Latest()?.Name, "the newest save is another hero's");
            Assert.AreEqual(own, host.HeroSave, "the hero's own save is found");

            Tick(death, host, 100);
            Assert.AreEqual(AreaDeathStage.Watching, death.Stage, "a living hero starts nothing");
            Assert.AreEqual(GameSessionDisposition.Changed, world.Session.Kill(world.Session.Version, SessionLifeTarget.Hero).Disposition);
            death.Tick(50, host);
            Assert.AreEqual(AreaDeathStage.Waiting, death.Stage);
            Tick(death, host, AreaHeroDeath.DeathDelay - 150);
            Assert.AreEqual(AreaDeathStage.Waiting, death.Stage, "the count is 5 s");
            Until(death, host, () => death.Stage != AreaDeathStage.Waiting, 400, "the death came");
            Assert.AreEqual(AreaDeathStage.FadeOut, death.Stage, "after 5 s the screen fades to black");
            Assert.IsTrue(host.Calls.Contains("fade out 2000"), "the fade is 2 s: " + string.Join(",", host.Calls));

            Assert.IsTrue(host.Slides.Loaded, "the installed slide table is read: " + host.Slides.Detail);
            Until(death, host, () => death.Stage == AreaDeathStage.SlideIn, 4000, "the slide's picture");
            CollectionAssert.AreEqual(new[] { AreaHeroDeath.DefaultSlide }, death.Queue.ToArray(), "the table queues the default slide");
            Assert.AreEqual((800, 600), host.Picture, "the death picture is 800 × 600");
            Until(death, host, () => death.Stage == AreaDeathStage.Asking, 4000, "the box asks");
            Assert.IsTrue(host.VoicePlaying, "the slide's voice plays under the box");
            Assert.AreEqual(own, death.OfferedSave, "the box offers this hero's save, not the newest");
            Assert.AreEqual(0, host.Loads, "nothing loads before the answer");

            var game = world.Session;
            Assert.IsTrue(death.Answer(true, host), "Yes is taken");
            Assert.AreEqual(1, host.Loads);
            Assert.IsTrue(death.Loaded, "the load went through");
            Until(death, host, () => death.Stage == AreaDeathStage.Watching, 30_000, "the loaded game faded in");
            Assert.AreNotSame(game, world.Session, "the world moved to the loaded session");
            Assert.AreEqual(false, world.Session.QueryHeroLife()?.Status.IsDead, "the loaded hero lives");
            Assert.AreEqual(0, host.Resets, "a load resets nothing");

            // The loaded hero dies again on the same death (the viewer rebases it on the loaded session, TickHeroDeath): it arms again and counts its 5 s afresh.
            death.Rebase(host.HeroDead);
            Assert.AreEqual(GameSessionDisposition.Changed, world.Session.Kill(world.Session.Version, SessionLifeTarget.Hero).Disposition, "kill the loaded hero");
            death.Tick(50, host);
            Assert.AreEqual(AreaDeathStage.Waiting, death.Stage, "the second death waits too");
            Tick(death, host, AreaHeroDeath.DeathDelay - 150);
            Assert.AreEqual(AreaDeathStage.Waiting, death.Stage, "its count is 5 s again");
            Until(death, host, () => death.Stage != AreaDeathStage.Waiting, 400, "the second death came");
            Assert.AreEqual(AreaDeathStage.FadeOut, death.Stage);
        }
        finally { Directory.Delete(directory, true); }
    }

    [TestMethod, TestCategory("RealData")]
    public void Original_resets_without_a_box_when_escape_ends_the_slide_show()
    {
        if (Root() is not { } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var directory = Directory.CreateTempSubdirectory("quest-death-").FullName;
        try
        {
            using var world = QuestWorld.Open(root, Map, Start);
            var library = new GameSaveLibrary(directory);
            var host = world.DeathHost(library);
            var death = new AreaHeroDeath();
            Assert.AreEqual(GameSessionDisposition.Changed, world.Session.SelectRules(RuleMode.Original));
            Assert.IsNotNull(world.SaveInto(library), "the hero has a save, yet Original asks nothing");
            Tick(death, host, 100);
            Assert.AreEqual(GameSessionDisposition.Changed, world.Session.Kill(world.Session.Version, SessionLifeTarget.Hero).Disposition);
            Until(death, host, () => death.Stage == AreaDeathStage.Slide, AreaHeroDeath.DeathDelay + 12_000, "the slide shows");
            Assert.IsFalse(host.Calls.Any(call => call.StartsWith("ask", StringComparison.Ordinal)), "no box asks under Original");
            Assert.IsTrue(death.Input(true, host), "Escape ends the show");
            Until(death, host, () => death.Stage == AreaDeathStage.Reset, 8000, "the game resets");
            Assert.AreEqual(1, host.Resets);
            death.MenuReady(host);
            Until(death, host, () => death.Stage == AreaDeathStage.Watching, 8000, "the menu faded in");
            Assert.IsFalse(host.Calls.Any(call => call.StartsWith("load", StringComparison.Ordinal)), "nothing loaded");
        }
        finally { Directory.Delete(directory, true); }
    }
}
