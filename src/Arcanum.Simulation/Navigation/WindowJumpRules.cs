using Arcanum.Simulation.Equipment;

namespace Arcanum.Simulation.Navigation;

/// <summary>Who may jump a window, and when the jump moves its body to the far tile (ledger R5777-1 to R5777-4).</summary>
public static class WindowJumpRules
{
    /// <summary>The one monster species whose body jumps (art id bits 23 to 27).</summary>
    public const int JumpingSpecies = 2;

    /// <summary>Whether a body drawn with the art id <paramref name="art"/> may jump a window: a critter art (class 2) and one monster species; a unique NPC's art and every other may not. This function asks the current art
    /// alone, so a critter in another body has that body's answer; the path set-up of the original asks the polymorph spell flag before it (ledger R5777-1).</summary>
    [OriginalFunction(0x45F570, OriginalFunctionScope.Full)]
    public static bool MayJump(uint art) => (art >> 28) == BodyArmorArtRules.CritterArt
        || (art >> 28) == BodyArmorArtRules.MonsterArt && ((art >> 23) & 31) == JumpingSpecies;

    /// <summary>How many frames of the vault are over when its body moves to the far tile: the first frame step of the clip comes at once, so the action frame is reached one frame's time early.
    /// At least one frame before and one after it.</summary>
    [OriginalFunction(0x42D910, OriginalFunctionScope.Partial)]
    public static int FramesBeforeShift(int frames, int actionFrame) => Math.Clamp(actionFrame - 1, 1, Math.Max(frames - 1, 1));
}
