using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// Where a new character stands while it is made, so what a background of the ground makes of its stats there. The original makes the PC on the opening shop's map (0x4B9BE0, 0x40D8A0, 0x40DB70) at the
/// map's start tile and reads its stats through the ordinary getter (0x4B0490) in the new-character window, the editor and the shop. The tile is outdoor, its name has the nature flag, it is not water, and its sector
/// moves no aptitude (the installed map, <c>AreaCreationGroundTests</c>).
/// </summary>
public static class AreaCreationGround
{
    /// <summary>The map and the start tile the constants below are read from.</summary>
    public const string Map = "ShopMap";
    public static CellCoord Cell => new(31, 29);

    public static SessionHeroGround Ground => new(0, OutdoorTile: true, NatureTile: true);

    /// <summary>The stat context of a new character with <paramref name="background"/>, for the window that shows its primary stats before a session has it.</summary>
    public static CharacterStatContext Context(int background) => new(Ground.SectorAptitudeAdjustment, Background: background, OutdoorTile: Ground.OutdoorTile, NatureTile: Ground.NatureTile, WaterTile: Ground.WaterTile);
}
