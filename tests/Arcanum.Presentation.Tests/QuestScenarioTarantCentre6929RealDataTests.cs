using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder; ARC-AI-6929): the AI runs in the centre of Tarant beside the NPC of prototype 17240, whom the map stores switched off and with -9 hit point points. A scan that met it threw in nearly every frame.
/// Its own heartbeat switches it on once global flag 2597 is set.
/// </summary>
[TestClass]
public sealed class QuestScenarioTarantCentre6929RealDataTests
{
    private const int Prototype = 17240, SwitchFlag = 2597, Frames = 200;
    private static readonly CellCoord Centre = new(62120, 65600);

    [TestMethod, TestCategory("RealData")]
    public void Two_hundred_frames_pass_with_the_npc_off_and_two_hundred_with_it_on()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, Centre);
        var log = new List<string>();
        world.StartAi();
        var host = world.Ai;
        host.Log = log.Add;
        var npc = host.Scene.Npcs.Single(n => n.Row.PrototypeNumber == Prototype && Math.Max(Math.Abs(n.Origin.X - Centre.X), Math.Abs(n.Origin.Y - Centre.Y)) <= 20).Entity;
        var life = world.Session.QueryLife(world.Combat.Build(world.Session, npc).Combat!.Target).View!.Status;
        Console.WriteLine($"npc {npc} hit points {life.HitPoints} of {life.MaxHitPoints} dead {life.IsDead}");

        bool Listed() => host.SquareAt(host.Tile(npc)!.Value, 1).Contains(npc);
        Assert.IsTrue(host.Find(npc) is { Off: true }, "the map stores it switched off");
        Assert.IsFalse(Listed(), "so no scan lists it");
        world.Frames(Frames);
        Assert.IsTrue(host.Find(npc) is { Off: true }, "the flag is not set, so it stays off");

        world.Session.Flags.Write(new(new(Guid.NewGuid()), world.Session.Flags.Version, new(SwitchFlag), true));
        Assert.IsTrue(world.Flag(SwitchFlag));
        var waited = 0;
        while (host.Find(npc) is { Off: true } && waited < 6000) { world.Frames(1); waited++; }
        Console.WriteLine($"on after {waited} frames");
        Assert.IsTrue(host.Find(npc) is { Off: false }, "its heartbeat switched it on");
        world.Frames(Frames);
        Assert.IsTrue(host.Gone(npc) || Listed(), "a scan lists it now");
        Assert.AreEqual(0, log.Count(line => line.Contains("ARC-AI-6929", StringComparison.Ordinal)), string.Join('\n', log));
    }
}
