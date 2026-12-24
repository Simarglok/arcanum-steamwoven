using Arcanum.TerrainViewer.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-UI-4560: the judgement of the smoke stage "sheet-tabs": a tab of the sheet is the kit's in its state, or what is wrong with it.</summary>
[TestClass]
public sealed class SheetTabLookTests
{
    private static readonly int[] Tabs = [34, 35, 36];
    private static readonly string[] AtRest = ["plate.char_common_skills", "glyph.char_common_skills", "plate.char_tech_skills", "glyph.char_tech_skills", "plate.char_spells_skills", "glyph.char_spells_skills", "hardware.sheet_tab_ring"];

    private static string[] Parts(SheetTabState state) => state switch
    {
        SheetTabState.Hover => [.. AtRest, "plate.char_tech_skills_hover"],
        SheetTabState.Pressed => [.. AtRest, "plate.char_tech_skills_pressed"],
        _ => AtRest,
    };

    [TestMethod]
    public void A_tab_with_its_face_symbol_overlay_and_ring_is_the_kit_s_in_every_state()
    {
        foreach (var state in Enum.GetValues<SheetTabState>())
            Assert.IsNull(SheetTabLook.Fault(35, state, Tabs, Parts(state), 3), state.ToString());
    }

    [TestMethod]
    public void A_state_that_falls_back_to_the_pack_s_frame_is_a_fault()
    {
        foreach (var state in Enum.GetValues<SheetTabState>())
            StringAssert.Contains(SheetTabLook.Fault(35, state, [34, 36], Parts(state), 2), "pack's frame", state.ToString());
    }

    [TestMethod]
    public void A_missing_layer_or_the_overlay_of_another_state_is_a_fault()
    {
        foreach (var part in new[] { "plate.char_tech_skills", "glyph.char_tech_skills" })
            StringAssert.Contains(SheetTabLook.Fault(35, SheetTabState.Idle, Tabs, [.. AtRest.Where(id => id != part)], 3), part);
        StringAssert.Contains(SheetTabLook.Fault(35, SheetTabState.Hover, Tabs, AtRest, 3), "_hover is not drawn");
        StringAssert.Contains(SheetTabLook.Fault(35, SheetTabState.Pressed, Tabs, Parts(SheetTabState.Hover), 3), "_hover is drawn");
        StringAssert.Contains(SheetTabLook.Fault(35, SheetTabState.Idle, Tabs, Parts(SheetTabState.Pressed), 3), "_pressed is drawn");
        StringAssert.Contains(SheetTabLook.Fault(35, SheetTabState.Idle, Tabs, AtRest, 2), "2 rings");
        StringAssert.Contains(SheetTabLook.Fault(568, SheetTabState.Idle, Tabs, AtRest, 3), "no tab");
    }
}
