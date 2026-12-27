using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-UI-5405: when a Map press made during the world-map read waits, opens and is forgotten. Synthetic.</summary>
[TestClass]
public sealed class WorldMapPressTests
{
    private static readonly WorldMapPress Press = new(new object(), 1, false, false, InterfaceMode.Game);

    private static WorldMapPressStep Next(WorldMapPress press, WorldMapPress? now, bool blocked = false, bool reading = false, bool settled = true) =>
        press.Next(now, blocked, reading, settled);

    [TestMethod]
    public void Waits_for_the_read_and_a_settled_hero_then_opens()
    {
        Assert.AreEqual(WorldMapPressStep.Wait, Next(Press, Press, reading: true));
        Assert.AreEqual(WorldMapPressStep.Wait, Next(Press, Press, reading: true, settled: false));
        Assert.AreEqual(WorldMapPressStep.StopHero, Next(Press, Press, settled: false), "a walking hero does not lose the press: its walk ends first");
        Assert.AreEqual(WorldMapPressStep.Open, Next(Press, Press));
    }

    [TestMethod]
    public void A_change_since_the_press_drops_it_even_while_the_read_runs()
    {
        WorldMapPress?[] changed =
        [
            null, Press with { Session = new object() }, Press with { Map = 2 }, Press with { CombatMode = true }, Press with { FateOpen = true },
            Press with { Mode = InterfaceMode.SpellTarget }, Press with { Mode = InterfaceMode.Dialog },
        ];
        foreach (var now in changed)
            foreach (var reading in new[] { false, true })
                Assert.AreEqual(WorldMapPressStep.Drop, Next(Press, now, reading: reading), $"{now} reading={reading}");
        Assert.AreEqual(WorldMapPressStep.Drop, Next(Press, Press, blocked: true, reading: true));
    }

    [TestMethod]
    public void Combat_begun_while_the_hero_ends_its_step_leaves_the_answer_to_the_opener()
    {
        var press = Press with { ForStep = true };
        Assert.AreEqual(WorldMapPressStep.StopHero, Next(press, Press with { CombatMode = true }, settled: false));
        Assert.AreEqual(WorldMapPressStep.Open, Next(press, Press with { CombatMode = true }));
        Assert.AreEqual(WorldMapPressStep.Drop, Next(press, Press with { Mode = InterfaceMode.Dialog }));
    }

    [TestMethod]
    public void What_was_there_at_the_press_or_ended_since_does_not_drop_it()
    {
        var press = Press with { CombatMode = true, FateOpen = true, Mode = InterfaceMode.SkillTarget };
        Assert.AreEqual(WorldMapPressStep.Open, Next(press, press));
        Assert.AreEqual(WorldMapPressStep.Open, Next(press, Press with { Session = press.Session }));
    }
}
