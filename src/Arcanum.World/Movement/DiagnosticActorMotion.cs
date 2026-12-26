using GamepadLab.Core;

namespace Arcanum.World;

public readonly record struct DiagnosticSectorPosition(double X, double Y);
public sealed record DiagnosticActorState(DiagnosticSectorPosition Position, int Facing, ActorDiagnosticAction Action);

/// <summary>Pure geometry of the diagnostic actor: screen projection, facing octants and normal placement.</summary>
public static class DiagnosticActorMotion
{
    public static Vec2 Project(DiagnosticSectorPosition position) => new(40 * (position.Y - position.X), 20 * (position.Y + position.X));
    public static DiagnosticSectorPosition Unproject(Vec2 delta) => new(delta.Y / 40 - delta.X / 80, delta.Y / 40 + delta.X / 80);

    private static bool Finite(Vec2 value) => double.IsFinite(value.X) && double.IsFinite(value.Y);

    public static int MapFacing(Vec2 projectedVelocity)
    {
        if (!Finite(projectedVelocity) || projectedVelocity.Length == 0) throw new ArgumentOutOfRangeException(nameof(projectedVelocity));
        var octant = Math.Atan2(projectedVelocity.X, -projectedVelocity.Y) * (4 / Math.PI);
        if (octant < 0) octant += 8;
        // Absorb only floating-point noise at mathematically exact half-octants.
        return (int)Math.Floor(octant + .5 + 1e-12) % 8;
    }

    /// <summary>The pixel offsets of a position from its tile, as the drawn placement has them.</summary>
    public static (int X, int Y) PixelOffsets(DiagnosticSectorPosition position, long x, long y)
    {
        var residual = Project(new(position.X - x, position.Y - y));
        return (checked((int)Math.Round(residual.X, MidpointRounding.ToEven)), checked((int)Math.Round(residual.Y, MidpointRounding.ToEven)));
    }

    /// <summary>Pure placement inside a closed cell-center range: one sector (0..63) by default; the
    /// whole-core area profile passes its base-sector-relative range.</summary>
    public static ActorDiagnosticPlacementInput ToPlacement(DiagnosticActorState state, int frame, int minimumCell = 0, int maximumCell = 63,
        (long X, long Y)? committedCell = null)
    {
        if (minimumCell > maximumCell || !double.IsFinite(state.Position.X) || !double.IsFinite(state.Position.Y) ||
            state.Position.X < minimumCell || state.Position.X > maximumCell || state.Position.Y < minimumCell || state.Position.Y > maximumCell ||
            state.Facing is < 0 or > 7 || !Enum.IsDefined(state.Action) || frame < 0)
            throw new ArgumentOutOfRangeException(nameof(state));
        // ARC-DEV-203 (B45): the tile an actor stands on is the one its anchor point lies in (location_normalize 0x4B9420 moves the
        // location when the tile centre plus the offset enters another tile's diamond, half way along a step), which is the grid
        // session's committed cell; the cell's centre is an integer here, so a plain floor of the position would keep the old tile
        // until the next centre (the whole step towards +X/+Y) and take the new one at the step's start towards -X/-Y.
        // The offsets stay the position's distance from that tile, so the drawn anchor does not move.
        var x = committedCell?.X ?? checked((long)Math.Floor(state.Position.X)); var y = committedCell?.Y ?? checked((long)Math.Floor(state.Position.Y));
        if (Math.Abs(state.Position.X - x) > 1 || Math.Abs(state.Position.Y - y) > 1) throw new ArgumentOutOfRangeException(nameof(committedCell));
        var (offsetX, offsetY) = PixelOffsets(state.Position, x, y);
        return new(x, y, 0, 0, offsetX, offsetY, ActorDiagnosticRenderBranch.NormalUncached, 100, false,
            state.Action, state.Facing, frame, 0, 0, 0, 0, 0, 0);
    }
}
