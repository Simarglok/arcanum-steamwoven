using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using GamepadLab.Core;

namespace Arcanum.World;

/// <summary>The cells the timed random fidget lists its critters in: a location rectangle, both ends included.</summary>
public readonly record struct AreaFidgetCells(int MinX, int MinY, int MaxX, int MaxY)
{
    public bool Contains(CellCoord cell) => cell.X >= MinX && cell.X <= MaxX && cell.Y >= MinY && cell.Y <= MaxY;

    /// <summary><see cref="Of"/> around <paramref name="middle"/>, the view's middle in chart pixels; <paramref name="playViewCentreY"/> is where the original screen holds it.</summary>
    public static AreaFidgetCells? AroundViewMiddle(Vec2 middle, double playViewCentreY, long originX, long originY) =>
        // SZ8: the rectangle of the original screen whose play view's middle is the view's middle. The cut to the map's last tile never drops a critter, which all stand on the map,
        // so only the first tile cuts.
        Of(new Vec2(middle.X - TimedFidgetRules.ScreenWidth / 2.0, middle.Y - playViewCentreY), originX, originY, int.MaxValue, int.MaxValue);

    /// <summary>
    /// ARC-COMBAT-3979 (ledger SZ8, ATB30): the world cells of the constant 800 x 400 screen rectangle whose top left corner stands at <paramref name="topLeft"/> in the pixels of a chart whose
    /// cell 0, 0 is the world cell <paramref name="originX"/>, <paramref name="originY"/>: the one location rectangle that holds the tiles under its four corners, cut to the map (0 to
    /// <paramref name="mapWidth"/> − 1 and <paramref name="mapHeight"/> − 1). Null when a corner picks
    /// no tile or the cut rectangle is empty or one tile wide on either axis, as the original's conversion fails.
    /// </summary>
    public static AreaFidgetCells? Of(Vec2 topLeft, long originX, long originY, long mapWidth, long mapHeight)
    {
        var corners = new List<CellCoord>(4);
        foreach (var (x, y) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
        {
            if (AreaCellPicking.Pick(new Vec2(topLeft.X + x * TimedFidgetRules.ScreenWidth, topLeft.Y + y * TimedFidgetRules.ScreenHeight)) is not { } cell) return null;
            corners.Add(cell);
        }
        var minX = Math.Max(originX + corners.Min(c => c.X), 0);
        var minY = Math.Max(originY + corners.Min(c => c.Y), 0);
        var maxX = Math.Min(originX + corners.Max(c => c.X), Math.Min(mapWidth, int.MaxValue) - 1);
        var maxY = Math.Min(originY + corners.Max(c => c.Y), Math.Min(mapHeight, int.MaxValue) - 1);
        return maxX > minX && maxY > minY ? new((int)minX, (int)minY, (int)maxX, (int)maxY) : null;
    }
}

/// <summary>
/// ARC-COMBAT-3979 (TL30, ATB22): the life of the timed random fidget's chain, one for the program run. <see cref="Sync"/> arms it in the game being played; <see cref="Run"/> is the
/// event that fell due. In the Original setting (<see cref="Arcanum.Simulation.Combat.CombatAnomalyProfile.TimedFidgetChainNeverRestarts"/>) an event that falls due in a round or behind the
/// Esc menu ends the chain for the rest of the program run, and so does every game started or loaded after the first one played; Steamwoven skips the event and goes on, and arms every game.
/// The last pick is the original's one global, so it outlives a new or loaded game.
/// </summary>
public sealed class AreaTimedFidget
{
    private ObjectMark? _game;

    /// <summary>Whether the chain has ended for good (read only under the Original setting).</summary>
    public bool Ended { get; private set; }

    /// <summary>The critter the last event picked.</summary>
    public string? LastPick { get; set; }

    /// <summary>The events that fell due, and those of them that listed the candidates (the others met a round or a pause).</summary>
    public int Events { get; private set; }
    public int Listed { get; private set; }

    /// <summary>Called in every frame the game <paramref name="game"/> is played (never for the start-up menu): arms the chain, or arms it again, when its rules let it live.</summary>
    public void Sync(GameSessionOwner game)
    {
        ArgumentNullException.ThrowIfNull(game);
        var staysDead = game.Rules.Combat.TimedFidgetChainNeverRestarts;
        if (!ReferenceEquals(_game, ObjectMark.Of(game)))
        {
            // The original's module reset (new game, load) frees the pending event and nothing adds it again.
            if (_game is not null && staysDead) Ended = true;
            _game = ObjectMark.Of(game);
        }
        if (!staysDead) Ended = false;
        var pending = game.HasRealStep(SessionRealStep.Fidget);
        if (!Ended && !pending) game.ScheduleRealStep(SessionRealStep.Fidget, TimedFidgetRules.PeriodMs);
        // A game that took over while the chain was dead holds no event of it; one switched back to the Original setting while ended drops it.
        else if (Ended && pending) game.CancelRealStep(SessionRealStep.Fidget);
    }

    /// <summary>The event that fell due: with <paramref name="paused"/> (the game paused) or a round running nothing is listed; otherwise <paramref name="fidget"/> lists, picks and starts.
    /// Returns the milliseconds to the next event, or null when the chain ends.</summary>
    public long? Run(GameSessionOwner game, bool paused, Action fidget)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(fidget);
        Events++;
        if (paused || game.QueryCombatRound() is not null)
        {
            if (!game.Rules.Combat.TimedFidgetChainNeverRestarts) return TimedFidgetRules.PeriodMs;
            Ended = true;
            return null;
        }
        Listed++;
        fidget();
        return TimedFidgetRules.PeriodMs;
    }
}
