using Arcanum.Data.Area;
using Arcanum.Data.Magic;
using Arcanum.Data.Terrain;
using Arcanum.Simulation.Combat;

namespace Arcanum.World;

/// <summary>
/// The draw command of a spell missile in flight. Its art is the object's body art (0x4248A0), so the original draws it at the object's scale alone (the body rectangle 0x43DFD0, ledger R6290-2 and R6373-1 to R6373-3):
/// the percent of an eye-candy art's index (<see cref="EyeCandyArt.DrawScales"/>) belongs to overlays only. The missile's prototype has no scale of its own, so the frame keeps its full size, in both rule modes.
/// </summary>
public static class AreaSpellMissileBody
{
    /// <summary>
    /// The frame <paramref name="visual"/> of the faced art <paramref name="art"/> on the tile <paramref name="flight"/> is on, moved by its pixel offset from that tile's centre (as the combat projectile is drawn);
    /// additive when the art is translucent, unlit (the object carries the do-not-light flag, 0x100000).
    /// </summary>
    public static AreaDrawCommand Place(AreaChart chart, AreaObjectKey key, AreaVisualRecord visual, uint art, ProjectileFlight flight)
    {
        ArgumentNullException.ThrowIfNull(flight);
        var tile = flight.Tile;
        var command = AreaScenePlan.Place(chart, key, visual, tile.X, tile.Y, flat: false);
        var start = LineOfFireRules.Screen(flight.Start);
        var here = LineOfFireRules.Screen(tile);
        var at = command.Destination;
        return command with
        {
            Destination = new TerrainRect(checked(at.X + (int)(start.X + flight.X - here.X)), checked(at.Y + (int)(start.Y + flight.Y - here.Y)), at.Width, at.Height),
            Additive = EyeCandyArt.Translucent(art), Unlit = true,
        };
    }
}
