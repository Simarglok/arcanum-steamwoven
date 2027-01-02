using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using GamepadLab.Core;

namespace Arcanum.World;

/// <summary>Who leads the hero in a frame: the stick, nobody (he stands where the stick left him), another walk, or something that wants him in the middle of his tile now.</summary>
public enum HeroGlideLead { Led, Stands, Walks, Middle }

/// <summary>The cells round a cell that a body may lean towards, a bit for each direction.</summary>
public readonly record struct GlideSides(byte Open)
{
    public static GlideSides All => new(255);
    public bool this[NeighborDirection way] => (Open >> (int)way & 1) != 0;
    public static GlideSides Of(Func<NeighborDirection, bool> open) { var bits = 0; for (var way = 0; way < 8; way++) if (open((NeighborDirection)way)) bits |= 1 << way; return new((byte)bits); }
    public GlideSides And(GlideSides other) => new((byte)(Open & other.Open));
}

/// <summary>One frame of the hero for his drawn body.</summary>
/// <param name="At">Where the grid has him, in points of the screen (<see cref="DiagnosticActorMotion.Project"/>).</param>
/// <param name="Cell">The cell that counts.</param>
/// <param name="Other">The other cell of the step under way, else <paramref name="Cell"/>.</param>
/// <param name="Sides">What lies round <paramref name="Cell"/>.</param>
/// <param name="OtherSides">What lies round <paramref name="Other"/>.</param>
/// <param name="Line">The line the stick leads him along; null: he follows the grid's own way.</param>
/// <param name="Time">The grid's time in seconds.</param>
public readonly record struct HeroGlideFrame(HeroGlideLead Lead, Vec2 At, CellCoord Cell, CellCoord Other, GlideSides Sides, GlideSides OtherSides, StickCourse? Line, double Time);

/// <summary>
/// How far the hero's drawn body stands off the place the grid has him at, in points of the screen. While the gamepad's stick leads him the body follows the stick's line and turns without a corner; let go it comes to rest where it is.
/// Only the picture reads it: cells, sight, doors, traps, points and the save never do. Steamwoven's own, the same in both rule modes.
/// </summary>
public sealed class HeroGlide
{
    /// <summary>Seconds in which a body that was let go comes to rest, and in which one that is wanted in the middle gets there.</summary>
    public const double RestSeconds = .12, MiddleSeconds = .12;
    /// <summary>How far off the middle a body stands at most, in tiles along each side: inside its tile, and well inside it towards a cell that is shut.</summary>
    public const double Edge = .48, ShutEdge = .2, ShutCorner = .6;
    // How fast the body answers a turn of its way (per second), and the part of the walk's speed at which an offset is made up for: less than one, so he never goes backwards.
    // Along the stick's line it answers slower, because the grid goes a step to the side twice as fast over the screen as one up or down.
    private const double Answer = 9, AnswerAlong = 3, CatchUp = .5, Substep = 1d / 240;
    private const double Still = 8, Starts = 20, Least = .01, Shrinks = 60;

    private Vec2 _speed, _aside, _body;
    private CellCoord? _on;
    private int _starts;
    private (Vec2 At, double Time)? _last;
    private bool _led, _left;
    private (HeroGlideLead For, Vec2 From, Vec2 To, Vec2 Speed, double Length, double Gone)? _slide;

    /// <summary>The drawn body's way off the grid's place, in points of the screen.</summary>
    public Vec2 Offset { get; private set; }

    /// <summary>Nothing to do as long as no stick leads him: the body stands or walks where the grid has him.</summary>
    public bool Idle => Offset == default && !_led && _slide is null;

    /// <summary>The gamepad's stick led him, and nothing else has moved him or kept him busy since.</summary>
    public bool LeftByStick => _left;

    /// <summary>The body is led and has not moved since it stood.</summary>
    public bool AboutToStart { get; private set; }

    /// <summary>
    /// Who leads the body in this frame. Off the middle it goes and stands only for the gamepad's stick, with the option on (<paramref name="may"/>), outside combat mode and a round (<paramref name="fights"/>), and only until another
    /// walk moves him or he does something (<paramref name="acts"/>: a talk, a use, an attack, a fall).
    /// </summary>
    public HeroGlideLead LedBy(bool may, bool fights, bool acts, bool stick, bool walks)
    {
        var lead = !may || fights || acts ? HeroGlideLead.Middle : stick ? HeroGlideLead.Led : walks ? HeroGlideLead.Walks : _left ? HeroGlideLead.Stands : HeroGlideLead.Middle;
        _left = lead is HeroGlideLead.Led or HeroGlideLead.Stands;
        return lead;
    }

    /// <summary>The grid puts him elsewhere (<paramref name="by"/>, in points) and the body stays where it is seen.</summary>
    public void Shift(Vec2 by)
    {
        Offset -= by; _aside -= by; _slide = null;
        if (_last is { } last) _last = (last.At + by, last.Time);
    }

    /// <summary>The ground is another one (a window of the map, a push): the offset stays, the way since the last frame does not count.</summary>
    public void NewGround() => (_last, _on) = (null, null);

    public void Frame(in HeroGlideFrame frame)
    {
        if (_last is not { } last || frame.Time <= last.Time) { _last ??= (frame.At, frame.Time); return; }
        var seconds = frame.Time - last.Time;
        _body = last.At + Offset;
        var moved = (frame.At - last.At) * (1 / seconds);
        if (frame.Lead == HeroGlideLead.Led) Follow(frame, last.At, moved, seconds);
        else
        {
            if (_led) { _led = false; AboutToStart = false; }
            if (frame.Lead == HeroGlideLead.Walks)
            {
                _slide = null;
                Offset = Towards(Offset, default, CatchUp * moved.Length * seconds);
                _speed = moved;
            }
            else Settle(frame, moved, seconds);
            _aside = Offset;
        }
        KeepOnGround(frame, seconds);
        _last = (frame.At, frame.Time);
    }

    // The place the body is drawn towards goes with the grid's, off it by the way to the stick's line. The body follows it as a damped spring that knows the place's speed, so it lags only in a turn.
    private void Follow(in HeroGlideFrame frame, Vec2 from, Vec2 moved, double seconds)
    {
        if (!_led) (_led, _slide, _aside) = (true, null, Offset);
        var (before, most, sides) = (_aside, CatchUp * moved.Length * seconds, frame.Sides.And(frame.OtherSides));
        // What he is off the line (or off the grid's way) is made up for bit by bit; the line itself he follows at once.
        var line = frame.Line;
        var (lineNow, lineBefore) = (line?.ToLine(frame.At) ?? default, line?.ToLine(from) ?? default);
        _aside = lineNow + Towards(before - lineBefore, default, most);
        // Beside something shut he leans back even where he stands.
        if (Room(_aside, sides, 1) is var room && room != _aside) _aside = Towards(_aside, room, Math.Max(2 * most, Shrinks * seconds));
        var speed = moved + (_aside - before) * (1 / seconds);
        AboutToStart = moved == default && _speed.Length < Starts;
        // From a stand he goes at once; the first frame has only a part of the step's way.
        if (AboutToStart) _starts = 2; else if (_starts > 0) (_speed, _starts) = (moved + (lineNow - lineBefore) * (1 / seconds), _starts - 1);
        // Beside something shut he follows closely.
        var along = sides == GlideSides.All ? line?.Way : null;
        var (body, goal) = (from + Offset, from + before);
        var parts = Math.Max(1, (int)Math.Ceiling(seconds / Substep));
        var part = seconds / parts;
        for (var i = 0; i < parts; i++)
        {
            goal += speed * part;
            var (behind, slower) = (goal - body, speed - _speed);
            var pull = behind * (Answer * Answer) + slower * (2 * Answer);
            if (along is { } way)
                pull += way * ((AnswerAlong * AnswerAlong - Answer * Answer) * (behind.X * way.X + behind.Y * way.Y) + 2 * (AnswerAlong - Answer) * (slower.X * way.X + slower.Y * way.Y));
            _speed += pull * part;
            body += _speed * part;
        }
        Offset = body - frame.At;
        if (moved == default && _speed.Length < Still && (Offset - _aside).Length < Least) (_speed, Offset) = (default, _aside);
    }

    // Nobody leads him: he runs out within his tile, or goes to its middle. The grid may still take him to the end of a step meanwhile.
    private void Settle(in HeroGlideFrame frame, Vec2 moved, double seconds)
    {
        if (_slide?.For != frame.Lead) _slide = null;
        var own = _speed - moved;
        if (_slide is null)
        {
            if (frame.Lead == HeroGlideLead.Middle) { if (Offset != default) _slide = (frame.Lead, Offset, default, own, MiddleSeconds, 0); }
            else if (own.Length > Still || Room(Offset, frame.Sides) != Offset)
            {
                var to = Room(Offset + own * (RestSeconds / 3), frame.Sides);
                // Where his tile ends before that he does not run out and come back.
                var onward = (to.X - Offset.X) * own.X + (to.Y - Offset.Y) * own.Y > 0;
                _slide = (frame.Lead, Offset, to, onward ? own : default, RestSeconds, 0);
            }
        }
        if (_slide is not { } slide) { _speed = moved; return; }
        slide.Gone += seconds;
        var s = Math.Min(1, slide.Gone / slide.Length);
        var (before, end) = (Offset, slide.To);
        Offset = s >= 1 ? end : slide.From * (1 + s * s * (2 * s - 3)) + slide.Speed * (slide.Length * s * (1 - s) * (1 - s)) + end * (s * s * (3 - 2 * s));
        _slide = s >= 1 ? null : slide;
        _speed = s >= 1 ? moved : moved + (Offset - before) * (1 / seconds);
    }

    /// <summary>The nearest offset to <paramref name="offset"/> that a body in the middle of a tile with these sides may have.</summary>
    /// <param name="edge">How far it may lean towards an open cell: under way it may stand over that one too.</param>
    public static Vec2 Room(Vec2 offset, GlideSides sides, double edge = Edge)
    {
        var cell = DiagnosticActorMotion.Unproject(offset);
        double Side(NeighborDirection way) => sides[way] ? edge : ShutEdge;
        var (x, y) = (Math.Clamp(cell.X, -Side(NeighborDirection.XMinus), Side(NeighborDirection.XPlus)), Math.Clamp(cell.Y, -Side(NeighborDirection.YMinus), Side(NeighborDirection.YPlus)));
        if (x != 0 && y != 0 && !sides[(x > 0, y > 0) switch { (true, true) => NeighborDirection.XPlusYPlus, (true, false) => NeighborDirection.XPlusYMinus, (false, true) => NeighborDirection.XMinusYPlus, _ => NeighborDirection.XMinusYMinus }]
            && Math.Abs(x) + Math.Abs(y) is > ShutCorner and var sum) (x, y) = (x * ShutCorner / sum, y * ShutCorner / sum);
        return (x, y) == (cell.X, cell.Y) ? offset : DiagnosticActorMotion.Project(new(x, y));
    }

    // However the body swings, its foot stands on a cell of the step or on one that is open beside the two; where it would leave them it slides along the edge.
    private void KeepOnGround(in HeroGlideFrame frame, double seconds)
    {
        if (Offset == default) { _on = frame.Cell; return; }
        var (from, to) = (DiagnosticActorMotion.Unproject(_body), DiagnosticActorMotion.Unproject(frame.At + Offset));
        if (!Open(frame, to))
        {
            var at = from;
            if (!Open(frame, at)) at = DiagnosticActorMotion.Unproject(frame.At);
            else
            {
                // The way in small parts, each along the one side or the other where it is shut.
                const int parts = 32;
                var (x, y) = ((to.X - from.X) / parts, (to.Y - from.Y) / parts);
                for (var i = 0; i < parts; i++)
                {
                    var next = new DiagnosticSectorPosition(at.X + x, at.Y + y);
                    if (!Open(frame, next)) next = new(at.X + x, at.Y);
                    if (!Open(frame, next)) next = new(at.X, at.Y + y);
                    if (Open(frame, next)) at = next;
                }
            }
            Offset = DiagnosticActorMotion.Project(at) - frame.At;
            _speed = (frame.At + Offset - _body) * (1 / seconds);
        }
        _on = On(DiagnosticActorMotion.Unproject(frame.At + Offset));
    }

    private static CellCoord On(DiagnosticSectorPosition at) => new((int)Math.Round(at.X), (int)Math.Round(at.Y));

    // The cell the body stands on already is open too.
    private bool Open(in HeroGlideFrame frame, DiagnosticSectorPosition at)
    {
        var on = On(at);
        return on == frame.Cell || on == frame.Other || on == _on || Beside(frame.Cell, frame.Sides, on) || Beside(frame.Other, frame.OtherSides, on);
    }

    private static bool Beside(CellCoord cell, GlideSides sides, CellCoord on) => Math.Abs(on.X - cell.X) <= 1 && Math.Abs(on.Y - cell.Y) <= 1 && sides[RoutePlanner.Toward(cell, on)];

    private static Vec2 Towards(Vec2 from, Vec2 to, double most) => (to - from).Length is var way && way <= most ? to : from + (to - from) * (most / way);
}
