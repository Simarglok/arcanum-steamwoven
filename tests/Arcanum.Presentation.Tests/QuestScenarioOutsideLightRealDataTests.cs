using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder): the creatures of the main map that give light, one with a saved light and the wisps with their glow (the third kind, 27333, is a generator's switched-off template), walked into a window that does not hold their first cells. The light and the glow
/// stand on the creature there, once, after the window moved, a load, and its death; before it comes they are not there. (The drawing is the smoke stage <c>outside-light</c>.)
/// </summary>
[TestClass]
public sealed class QuestScenarioOutsideLightRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";

    // The lights of the shown window's creatures as the viewer collects them: the plan's, then those of the creatures from outside it.
    private static (IReadOnlyList<ObjectLight> Lights, IReadOnlyList<AreaObjectRecord> Glows, bool Dark) Given(QuestWorld shown, string npc)
    {
        var named = new AreaOutsideBodies(shown.Area.Snapshot).Here(shown.Session).Select(one => one.Row).ToArray();
        var scene = shown.Ai.Scene.Npcs;
        var (lit, dark) = AreaOutsideLights.Part(scene, named, shown.Group(), shown.Ai.Gone);
        var key = scene.Single(n => n.Entity == npc).Row.Key;
        IReadOnlyList<ObjectLight> lights = [.. shown.Area.Lighting!.Local!.CritterLights, .. AreaCritterLights.Visitors(scene, AreaCompanionGroup.WithCarried(scene, shown.Group()), [], [], [], lit).Select(one => one.Light)];
        return ([.. lights.Where(light => light.Object == key)], [.. AreaWispGlows.Rows(shown.Area.Snapshot.Objects, AreaOutsideLights.Rows(named, shown.Group())).Select(one => one.Row).Where(row => row.Key == key)], dark.Contains(npc));
    }

    private static void Stands(QuestWorld shown, string npc, bool wisp, CellCoord at, bool outside, string when)
    {
        var row = shown.Ai.Scene.Npcs.Single(n => n.Entity == npc).Row;
        Assert.AreEqual(outside, row.Scope == AreaScope.Context, when + ": its first cell is outside the window");
        var (lights, glows, dark) = Given(shown, npc);
        Assert.IsFalse(dark, when);
        // At the end of the step it is on.
        AreaCritterPose? pose = shown.Ai.Movers.PoseOf(npc, shown.Ai.NowMs + 60_000);
        Assert.AreEqual((wisp ? 0 : 1, wisp ? 1 : 0), (lights.Count, glows.Count), when + ": one light");
        var cell = wisp ? AreaWispGlows.Place(glows[0], AreaWispGlows.Of(row.PrototypeNumber)!, pose) is var glow ? (glow.CellX, glow.CellY) : default
            : AreaCritterLights.Place(lights[0], pose) is var light ? (light.X, light.Y) : default;
        Assert.AreEqual(((long)at.X, (long)at.Y), cell, when + ": it stands on the creature");
        if (wisp) return;
        var local = shown.Area.Lighting!.Local!; var black = new AmbientPair(default, default);
        var frames = new Dictionary<int, StationaryLightFrame> { [CarriedLightRules.ArtNumber] = shown.Area.Lighting.CarriedFrame! };
        var stood = AreaCritterLights.Place(lights[0], pose);
        Assert.IsTrue(local.WithCarried(frames, [stood]).LightLevel(at.X, at.Y, black) > local.LightLevel(at.X, at.Y, black), when + ": the ground under it is lit");
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(27337, 75574, 93753)]
    [DataRow(28473, 99272, 48516)]
    [DataRow(28471, 32379, 62519)]
    public void The_light_of_a_creature_from_outside_the_window_stands_on_it(int prototype, int x, int y)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var wisp = AreaWispGlows.Of(prototype) is not null;
        // The window one sector to the west holds the first cell; the next one has it in the ring around its sectors.
        var (homeX, homeY) = (x >> 6, y >> 6);
        var world = QuestWorld.Open(root, Map, default, sector: new(homeX - 1, homeY));
        world.StartRound(); world.StartAi();
        var npc = world.Ai.Scene.Npcs.Single(n => n.Row.PrototypeNumber == prototype && n.Origin.X == x && n.Origin.Y == y).Entity;
        Stands(world, npc, wisp, new(x, y), outside: false, "in its own window");
        var saves = Directory.CreateTempSubdirectory("arc-6805-");
        try
        {
            var away = world.StreamWindow(Map, new(homeX - 2, homeY));
            var (lights, glows, dark) = Given(away, npc);
            Assert.AreEqual((0, 0, true), (lights.Count, glows.Count, dark), "it stays outside the window and lights nothing in it");
            while (away.Ai.Tile(npc) is { } at && at.X > homeX * 64 - 6) away.Ai.BeginCritterUntestedStep(npc, new(at.X - 1, at.Y), true);
            var stands = away.Ai.Tile(npc)!.Value;
            Stands(away, npc, wisp, stands, outside: true, "after it walked in");
            var loaded = away.LoadInto(Map, away.HeroCell, away.QuickSave(saves.FullName));
            loaded.StartRound(); loaded.StartAi();
            Assert.AreEqual(homeX - 2, loaded.WindowCentre!.Value.X);
            Stands(loaded, npc, wisp, stands, outside: true, "after a load");
            var near = loaded.StreamWindow(Map, new(homeX - 1, homeY));
            Stands(near, npc, wisp, stands, outside: false, "in the window that holds its first cell");
            var back = near.StreamWindow(Map, new(homeX - 2, homeY));
            Stands(back, npc, wisp, stands, outside: true, "after the window moved back");
            Assert.AreEqual(GameSessionDisposition.Changed, back.Session.Kill(back.Session.Version, SessionLifeTarget.Critter(npc, new LifeFacts(), LifeState.Unharmed)).Disposition);
            if (!wisp) Stands(back, npc, wisp, stands, outside: true, "a body keeps its light");
        }
        finally { saves.Delete(recursive: true); }
    }

    /// <summary>One the hero leads is the group's to draw: it is not named by <see cref="AreaOutsideBodies"/>, and its light is there all the same.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_light_of_a_companion_from_outside_the_window_is_there_once()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        const int X = 75574 >> 6, Y = 93753 >> 6;
        var world = QuestWorld.Open(root, Map, default, sector: new(X - 1, Y));
        world.StartRound(); world.StartAi();
        var npc = world.Ai.Scene.Npcs.Single(n => n.Row.PrototypeNumber == 27337).Entity;
        var away = world.StreamWindow(Map, new(X - 2, Y));
        while (away.Ai.Tile(npc) is { } at && at.X > X * 64 - 6) away.Ai.BeginCritterUntestedStep(npc, new(at.X - 1, at.Y), true);
        Assert.AreNotEqual(GameSessionDisposition.Rejected, away.Session.ForceJoinParty(away.Session.Version, npc).Disposition);
        away.BindFollowers();
        Assert.IsTrue(away.Group()!.Companions.Any(c => c.Entity == npc), "it is in the group");
        Assert.AreEqual(AreaScope.Context, away.Ai.Scene.Npcs.Single(n => n.Entity == npc).Row.Scope);
        Assert.AreEqual(0, new AreaOutsideBodies(away.Area.Snapshot).Here(away.Session).Count(one => one.Entity == npc), "the group draws it");
        var (lights, _, dark) = Given(away, npc);
        Assert.AreEqual((1, false), (lights.Count, dark));
    }
}
