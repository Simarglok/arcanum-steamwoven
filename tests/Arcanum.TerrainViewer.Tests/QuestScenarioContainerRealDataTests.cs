using Arcanum.Data.Maps;
using Arcanum.Data.Traversal;
using Arcanum.Simulation.Movement;
using Arcanum.Session;
using Arcanum.Simulation.Locks;
using Arcanum.World;
using Arcanum.TerrainViewer.Core.Scenario;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-DEV-4417 scenario (<c>DAT_ROOT</c>, the game folder): the game-state half of the retired windowed clicks of the smoke stage <c>container-click</c> (ARC-DEV-299, B23), headless, over every
/// standing container of the town window (not a sample): the loot open the click gives (<see cref="AreaContainerOpening"/>, the call the viewer makes) agrees with the session's open attempt:
/// an admitted container opens its loot window (but for a refusal by its own script), a locked one refuses it, and every admitted rubbish bin or can (prototype 3075, the report's "trash cans") opens. The pick (pixels, hover, a roof over the
/// container) stays in the windowed stage, now a sample of three containers. Ids and counts only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class QuestScenarioContainerRealDataTests
{
    private static readonly CellCoord TownArea = new(90226, 84176);
    private const int RubbishPrototype = 3075;
    private static readonly HashSet<AreaContainerOpenOutcome> ScriptRefusals = [AreaContainerOpenOutcome.UseScriptStopped, AreaContainerOpenOutcome.UnlockScriptRefused, AreaContainerOpenOutcome.TrapSpotted,
        AreaContainerOpenOutcome.TrapFired];

    [TestMethod, TestCategory("RealData")]
    public void Every_container_of_the_town_window_opens_or_refuses_as_the_session_admits()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, "Arcanum1-024-fixed", TownArea);
        var containers = world.Containers();
        Assert.IsTrue(containers.Count > 0, "the town window holds standing containers");
        int opened = 0, locked = 0, scripted = 0, rubbishSeen = 0, rubbishOpened = 0;
        var failures = new List<string>();
        foreach (var target in containers)
        {
            var admits = world.Admits(target);
            var open = world.OpenContainer(target);
            var rubbish = target.Row.PrototypeNumber == RubbishPrototype;
            if (rubbish) rubbishSeen++;
            var label = $"{target.Entity[^6..]}:proto={target.Row.PrototypeNumber} attempt={admits} open={open.Outcome} {open.Detail}";
            // An admitted container opens unless its own script refuses it (the use script's skip default, a trap, the unlock script's answer): that is the installed script's rule, not a gap. A refusal
            // that names a missing host or a refused generation is a gap of the live side and fails.
            if (admits == nameof(OpenAttempt.Opens) && open.Outcome != AreaContainerOpenOutcome.Opened) { if (!ScriptRefusals.Contains(open.Outcome)) failures.Add(label); else scripted++; }
            if (admits == nameof(OpenAttempt.Locked) && open.Outcome != AreaContainerOpenOutcome.Locked && !ScriptRefusals.Contains(open.Outcome)) failures.Add(label);
            if (open.Outcome == AreaContainerOpenOutcome.Opened) { opened++; if (rubbish) rubbishOpened++; AreaContainerLoot.Close(world.Session, world.Map, target.Entity); }
            else if (open.Outcome == AreaContainerOpenOutcome.Locked) locked++;
        }
        Assert.AreEqual(0, failures.Count, $"{failures.Count} of {containers.Count} containers: {string.Join("; ", failures)}");
        Assert.IsTrue(opened > 0, "a container opens");
        Assert.IsTrue(locked > 0, "a container is locked");
        Assert.IsTrue(rubbishSeen > 0 && rubbishOpened > 0, $"{rubbishOpened} of {rubbishSeen} rubbish bins and cans opened");
        Console.WriteLine($"ARC-DEV-4417 containers={containers.Count} opened={opened} locked={locked} script-refused={scripted} rubbish={rubbishOpened}/{rubbishSeen}");
    }
}
