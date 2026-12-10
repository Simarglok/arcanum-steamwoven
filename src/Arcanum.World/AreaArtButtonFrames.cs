namespace Arcanum.World;

/// <summary>
/// ARC-UI-3370 (ledger IW48): which frame of its art a button of the inventory, loot, steal and barter windows shows. The original's button draws frame 0 up, frame 1 down and
/// frame 2 under the pointer, and a frame the art does not have wraps to frame 0 (so a two-frame art has no hover look). A push button is down while it is held with the pointer
/// over it, up while held with the pointer away, and no other button takes the hover while one is held. A button of a radio pair shows frame 1 while it is the chosen one and
/// frame 0 otherwise, in every pointer state. No pixel offset, overlay or disabled look. Godot-free.
/// </summary>
public static class AreaArtButtonFrames
{
    public const int Up = 0, Down = 1, Hover = 2;

    /// <summary>The arts of the windows' buttons whose frames change: the arrange button, the doll and bag buttons, the follower cycle buttons, Take all and the two stat buttons.</summary>
    public static IReadOnlyList<int> ButtonArts { get; } =
    [
        AreaInventoryArtLayout.ArrangeArt, AreaLootArtLayout.DollButtonArt, AreaLootArtLayout.BagButtonArt, CycleLeftArt, CycleRightArt,
        AreaLootArtLayout.TakeAllArt, AreaStatHotSpots.WeaponArt, AreaStatHotSpots.ArmourArt,
    ];

    // The follower cycle buttons' arts (interface.mes 757 and 758; the barter layout names them in the viewer's core).
    private const int CycleLeftArt = 757, CycleRightArt = 758;

    /// <summary>A push button's frame: <paramref name="held"/> is this button's own press, <paramref name="over"/> the pointer on it, <paramref name="anyHeld"/> a press on any button.</summary>
    public static int Push(int frames, bool held, bool over, bool anyHeld) => Wrap(frames, held ? over ? Down : Up : over && !anyHeld ? Hover : Up);

    /// <summary>A radio button's frame: down while chosen, up otherwise.</summary>
    public static int Radio(int frames, bool chosen) => Wrap(frames, chosen ? Down : Up);

    private static int Wrap(int frames, int frame) => frame < frames ? frame : Up;
}
