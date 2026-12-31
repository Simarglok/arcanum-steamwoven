using System.Diagnostics;
using Arcanum.Data.Scripts;
using Arcanum.Presentation.Scenario;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in (<c>DAT_ROOT</c>, the game folder): the script files a town's heartbeats read in minutes of game time, headless over the kit's world on the town sector of <see cref="QuestScenarioNpcThrowRealDataTests"/>.</summary>
[TestClass]
public sealed class ScriptContentTownCostRealDataTests
{
    private const int FramesPerMinute = 1200; // the kit's frame is 50 ms

    [TestMethod, TestCategory("RealData")]
    public void A_town_parses_each_script_once_and_its_later_minutes_read_no_file_again()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: QuestScenarioNpcThrowRealDataTests.Town);
        world.StartAi();
        for (var minute = 0; minute < 3; minute++)
        {
            var before = world.Content.Cost;
            world.Frames(FramesPerMinute);
            var after = world.Content.Cost;
            Console.WriteLine($"script-cost minute={minute} reads={after.Reads - before.Reads} bytes={after.Bytes - before.Bytes} parsed={after.ScriptsParsed - before.ScriptsParsed}");
        }
        var cost = world.Content.Cost;
        Assert.IsTrue(cost.ScriptsParsed > 0, "the town's heartbeats run scripts");
        Assert.AreEqual(cost.ScriptsParsed, cost.Reads, "no script file was read twice (the scene opens no dialog)");

        // The price of a call for a script that is held, beside the first one's.
        var numbers = world.Content.Names.Names.Take(300).Select(name => name.Number).ToArray();
        double Pass() { var clock = Stopwatch.StartNew(); foreach (var number in numbers) world.Content.Script(number); return clock.Elapsed.TotalMilliseconds; }
        var first = Pass(); Pass(); var held = Pass();
        var verify = Stopwatch.StartNew();
        Assert.IsTrue(world.Content.VerifySeen());
        Console.WriteLine($"script-cost calls={numbers.Length} first_ms={first:F2} held_ms={held:F2} verify_ms={verify.Elapsed.TotalMilliseconds:F2}");
    }
}
