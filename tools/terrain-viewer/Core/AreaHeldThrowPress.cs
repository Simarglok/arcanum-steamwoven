namespace Arcanum.TerrainViewer.Core;

/// <summary>
/// ARC-SCRIPT-4483 (ledger IAT41; 0x54ED30): what a left press with an item on the cursor names. A press on an object of any kind but a wall (door, scenery,
/// container, item on the ground, critter) is an object press: the original checks the hero before the lift and goes on after it, so nothing puts
/// the item back; a press that names no object, and a wall (the pick leaves walls out, 0x552050 → 0x4F2830), is a location press. A critter's press also throws at its live cell (an NPC the AI walked
/// stands on its own cell); every other object throws at its own location.
/// </summary>
public static class AreaHeldThrowPress
{
    /// <summary>The object type codes of a critter: a player character (15) and an NPC (16).</summary>
    public static bool IsCritter(int type) => type is 15 or 16;

    /// <summary>True when the press at an object's row is an object press (<c>SessionHeroThrow.ObjectPress</c>): every pressed object but a wall (type 0) is one: the pick leaves walls out, so a wall's press is a location press.</summary>
    public static bool NamesObject(int type) => type > 0;

    /// <summary>True when the throw is aimed at the critter's live cell: a critter that is no companion and whose row carries a world position.</summary>
    public static bool AimsAtLiveCell(int type, bool companion, bool hasWorldPosition) => IsCritter(type) && !companion && hasWorldPosition;
}
