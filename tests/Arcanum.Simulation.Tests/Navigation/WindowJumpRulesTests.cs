using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Navigation;

/// <summary>Who may jump a window and when the jump changes its tile (ledger R5777).</summary>
[TestClass]
public sealed class WindowJumpRulesTests
{
    [TestMethod]
    [DataRow(0x20000000u, true, "a critter art")]
    [DataRow(0x2F0003FFu, true, "a critter art, whatever the body")]
    [DataRow(0xC1000000u, true, "monster species 2")]
    [DataRow(0xC1000010u, true, "monster species 2 in another palette")]
    [DataRow(0xC0000000u, false, "monster species 0")]
    [DataRow(0xC1800000u, false, "monster species 3")]
    [DataRow(0xC9000000u, false, "monster species 18")]
    [DataRow(0xD0000000u, false, "a unique NPC art")]
    [DataRow(0xD1000000u, false, "a unique NPC art with the bits of species 2")]
    [DataRow(0x40000000u, false, "no critter")]
    public void The_drawn_art_alone_decides(uint art, bool jumps, string what) => Assert.AreEqual(jumps, WindowJumpRules.MayJump(art), what);

    [TestMethod]
    [DataRow(9, 2, 1)]
    [DataRow(9, 8, 7)]
    [DataRow(9, 0, 1)]
    [DataRow(9, 20, 8)]
    [DataRow(2, 1, 1)]
    public void The_tile_changes_a_frame_before_the_action_frames_time(int frames, int action, int before) => Assert.AreEqual(before, WindowJumpRules.FramesBeforeShift(frames, action));
}
