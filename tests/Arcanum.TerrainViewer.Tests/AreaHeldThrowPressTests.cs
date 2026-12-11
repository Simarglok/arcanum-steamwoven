using Arcanum.TerrainViewer.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4483 (ledger IAT42): a press on any object kind with an item on the cursor is an object press (0x54ED30), not only a press on a critter.</summary>
[TestClass]
public sealed class AreaHeldThrowPressTests
{
    // Object type codes: 0 wall, 1 portal (door), 2 container, 3 scenery, 4 item, 5-12 other item kinds, 13 trap, 14 bullseye, 15 player character, 16 NPC.
    [TestMethod]
    public void Every_pressed_object_kind_is_an_object_press()
    {
        for (var type = 1; type <= 16; type++) Assert.IsTrue(AreaHeldThrowPress.NamesObject(type), $"type {type}");
        Assert.IsFalse(AreaHeldThrowPress.NamesObject(0), "a wall is a location press");
    }

    [TestMethod]
    public void Only_a_critter_that_is_no_companion_is_aimed_at_by_its_live_cell()
    {
        foreach (var type in new[] { 0, 1, 2, 3, 4, 5, 13, 14 }) Assert.IsFalse(AreaHeldThrowPress.AimsAtLiveCell(type, false, true), $"type {type} throws at its own location");
        Assert.IsTrue(AreaHeldThrowPress.AimsAtLiveCell(15, false, true));
        Assert.IsTrue(AreaHeldThrowPress.AimsAtLiveCell(16, false, true));
        Assert.IsFalse(AreaHeldThrowPress.AimsAtLiveCell(16, true, true));
        Assert.IsFalse(AreaHeldThrowPress.AimsAtLiveCell(16, false, false));
    }
}
