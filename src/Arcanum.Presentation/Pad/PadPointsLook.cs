using System.Globalization;
using Arcanum.Presentation.Hud;

namespace Arcanum.Presentation.Pad;

/// <summary>A row of lamps on their rod, in units of the world at its usual zoom.</summary>
/// <param name="Lamp">How large a lamp is.</param>
/// <param name="Step">From one to the next.</param>
/// <param name="GroupGap">What the cross between two groups adds.</param>
/// <param name="End">The piece at each end of the rod.</param>
public sealed record PadLampRowLook(double Width, double Lamp, double Step, double GroupGap, double End);

/// <summary>Points 39: an adding machine, what there is, what the plan takes and in a window what is left.</summary>
/// <param name="Window">Its place in the panel: x, y, width, height.</param>
public sealed record PadMachineLook(PadFightMotion Motion, double Width, double Inner, double[] Window, string WindowDark, double WindowOpacity, double Number, double Rest, double Short, double Underline, double GleamOpacity, double LightFrom, PadTickLook Tick);
public sealed record PadTickLook(double At, double Width, double Height, string Off, double Margin, double Step, int Group, double GroupGap);

/// <summary>The points of the turn as elements of the HUD, in the panel beside health and fatigue: the lamps of 38, all twenty places (a) or the hero's own and larger (b), and the adding machine 39. What the plan takes is seen before it is confirmed.</summary>
internal static class PadPointsLook
{
    private const double Unit = PadOrderLook.Unit;
    private static readonly PadFightTable Table = PadFightTable.Standard;
    private static readonly PadLampRowLook Own = Table.Part<PadLampRowLook>("points", "38", "b");
    private static readonly PadMachineLook Machine = Table.Part<PadMachineLook>("points", "39");
    private static readonly PadFightMotion Lamps = Table.Part<PadFightMotion>("points", "38", "motion");
    private static readonly double LampFrom = Table.Part<double>("points", "38", "glowFrom"), Margin = Table.Part<double>("points", "38", "margin");
    private static readonly PadColour Left = Colour("left"), Planned = Colour("planned"), Missing = Colour("missing"), Short = Table.Colour(PadThemes.Usual, Table.Part<string>("words", "short"));

    private static PadColour Colour(string name) => Table.Colour(PadThemes.Usual, Table.Part<string>("points", "colours", name));

    public static PadFightMotion MotionOf(string style) => style == "39" ? Machine.Motion : Lamps;

    /// <summary>How wide the panel is.</summary>
    public static double Wide(PadHudRound round, PadLook look) => round.PointsStyle == "39" ? Machine.Width * Unit : round.OwnPlaces && look.Text == 1 ? Own.Width * Unit : PadTurnLamps.Wide(look);

    /// <summary>What the panel says over its lamps: at the left what the plan takes, or whose turn it is where the order does not say it, at the right what is left.</summary>
    public static (string Left, string Right) Words(PadHudFacts facts, Func<string, double> wide, double room)
    {
        // A name without room here is whole in the order.
        if (facts.Points is not { } points) return (facts.Acting is { Length: > 0 } who && (facts.Order.Count == 0 || wide(who + " acts") <= room) ? who + " acts" : "Not your turn", string.Empty);
        var (takes, plan) = (facts.Takes, facts.Lamps.Items);
        var left = plan.Count > 0 ? string.Join("   ", plan.Select(item => $"{item.Word} {item.Cost}")) : facts.Order.Count > 0 ? "Action points" : "Your turn";
        var (number, word) = takes <= points ? (points - takes, "left") : (takes - points, "short");
        var right = $"{number} {(number == 1 ? "point" : "points")} {word}";
        // Where both have no room, the word goes that the lamps under it tell.
        return (left, plan.Count == 0 || wide(left) + wide(right) + PadPicture.DetailGap > room ? $"{number} {word}" : right);
    }

    public static IEnumerable<PadElement> Elements(PadHudFacts facts, PadHudRound round, PadBox panel, PadMeasure measure, PadLook look)
    {
        yield return new("turn", PadElementKind.Panel, panel) { Strength = round.Points.Opacity };
        if (round.PointsStyle == "39")
        {
            foreach (var element in facts.Points is { } have ? Adding(facts.Lamps, have, round, panel, measure) : Ticking(facts, round, panel, measure, look)) yield return element;
            yield break;
        }
        var line = PadHud.Head * look.Text + 6;
        var box = new PadBox(panel.X + 15, PadTurnLamps.WordsAt(panel) - line / 2, panel.Width - 30, line);
        var (left, right) = Words(facts, text => measure(text, PadHud.Head, true), box.Width);
        yield return new("turn words", PadElementKind.Label, box, left, PadHud.Head) { Role = "value", Detail = right };
        foreach (var element in round.OwnPlaces ? Large(facts.Lamps, round, panel) : facts.Lamps.Elements(panel, Lit(round, LampFrom), Gone(round))) yield return element;
    }

    // How strong what is lit begins when the points open.
    private static double Lit(PadHudRound round, double from) => (from + (1 - from) * round.Points.Open) * round.Points.Opacity;

    // The lamps that were left before the plan changed, and how much of their light is still seen.
    private static (int Left, double Strength) Gone(PadHudRound round) => round.Before is { } before ? (Math.Max(0, before.Points - before.Takes), 1 - round.Points.Change) : default;

    // The hero's own places. The prices of a plan that is too dear have their places too, and with more places than fit all is smaller.
    private static IEnumerable<PadElement> Large(PadTurnLamps lamps, PadHudRound round, PadBox panel)
    {
        var (states, group) = (lamps.OwnStates, ActionPointRules.GroupSize);
        var gaps = (states.Count - 1) / group;
        var length = ((states.Count - 1) * Own.Step + Own.Lamp + gaps * Own.GroupGap) * Unit;
        var scale = Math.Min(1, (panel.Width - 2 * Margin * Unit) / (length + 2 * Own.End * Unit));
        var (unit, size, middle) = (Unit * scale, Own.Lamp * Unit * scale, Math.Round(panel.Y + panel.Height * .70));
        var (from, end) = (panel.X + (panel.Width - length * scale) / 2, Own.End * unit);
        double At(int lamp) => from + (lamp * Own.Step + lamp / group * Own.GroupGap) * unit;
        PadElement Rod(string id, string part, double x, double width) => new(id, PadElementKind.Panel, new(x, middle - size / 2, width, size)) { Role = "lamp.large." + part };
        yield return Rod("points rod", "rod", from, length * scale);
        yield return Rod("points rod left", "start", from - end, end);
        yield return Rod("points rod right", "end", from + length * scale, end);
        for (var i = 1; i < states.Count; i++)
        {
            var (crosses, apart) = (i % group == 0, (At(i - 1) + size + At(i)) / 2);
            var width = size * (crosses ? .5 : .25);
            yield return Rod($"points joint {i}", crosses ? "cross" : "joint", apart - width / 2, width);
        }
        foreach (var element in PadTurnLamps.Lit(states, i => new(At(i), middle - size / 2, size, size), "lamp.large", Lit(round, LampFrom), Gone(round), around: .5)) yield return element;
    }

    private static PadElement Block(string id, double x, double y, double width, double height, PadColour colour, double strength = 1) =>
        new(id, PadElementKind.Block, new(x, y, width, height)) { Colour = colour with { A = (byte)Math.Round(255 * Math.Clamp(strength, 0, 1)) } };

    private static PadElement Text(string id, string text, double x, double middle, double width, double size) =>
        new(id, PadElementKind.Label, new(x, middle - size * .9, width, size * 1.8), text, size) { Role = "value", OnPlate = true };

    // In another's turn twenty small marks, three of them lit, run under his name.
    private static IEnumerable<PadElement> Ticking(PadHudFacts facts, PadHudRound round, PadBox panel, PadMeasure measure, PadLook look)
    {
        var (tick, top, states) = (Machine.Tick, panel.CentreY - Machine.Inner * Unit / 2, facts.Lamps.States);
        yield return Text("turn words", Words(facts, text => measure(text, PadHud.Head, true), panel.Width - 30).Left, panel.X + 15, top + (22 - 4 * (look.Text - 1)) * Unit, panel.Width - 30, PadHud.Head) with { Centred = true };
        for (var i = 0; i < states.Count; i++)
            yield return Block($"tick {i + 1}", panel.X + (tick.Margin + i * tick.Step + i / tick.Group * tick.GroupGap) * Unit, top + tick.At * Unit, tick.Width * Unit, tick.Height * Unit,
                states[i] == ActionPointLamp.Left ? Left : Table.Colour(round.Theme, tick.Off));
    }

    private static IEnumerable<PadElement> Adding(PadTurnLamps lamps, int have, PadHudRound round, PadBox panel, PadMeasure measure)
    {
        var (left, top, items) = (panel.X, panel.CentreY - Machine.Inner * Unit / 2, lamps.Items);
        var (x, y, wide, high) = (left + Machine.Window[0] * Unit, top + Machine.Window[1] * Unit, Machine.Window[2] * Unit, Machine.Window[3] * Unit);
        var (rest, lit, brass) = (have - lamps.Takes, Lit(round, Machine.LightFrom), round.Ink("brass"));
        var light = rest < 0 ? Missing : Left;
        yield return Text("points have", $"{have}", left + 9, top + 30 * Unit, 66, PadOrderLook.Letters(Machine.Number)) with { Centred = true };
        yield return Block("points rule", left + 52 * Unit, top + 10 * Unit, Unit, 40 * Unit, brass);
        var (from, room) = (left + 62 * Unit, x - 6 - left - 62 * Unit);
        if (items.Count == 0) yield return Text("points word", "points", from, top + 30 * Unit, room, 24) with { Role = null, Ink = PadPicture.Dim };
        for (var i = 0; i < items.Count; i++)
        {
            var (two, say) = (items.Count > 1, $"−{items[i].Cost} {items[i].Word.ToLowerInvariant()}");
            var (size, middle) = (PadOrderLook.Letters(two ? 16.5 : 19), top + (two ? 18 + 23 * i : 28) * Unit);
            yield return Text($"points item {i + 1}", say, from, middle, room, size);
            yield return Block($"points item {i + 1} line", from, middle + size * .62, Math.Min(room, measure(say, size, true)), Machine.Underline * .75 * Unit, Planned);
        }
        yield return Block("points window", x, y, wide, high, Table.Colour(round.Theme, Machine.WindowDark), Machine.WindowOpacity);
        // The gleam rolls through the window from below.
        if (round.Before is not null)
            for (int i = 0, parts = 8; i < parts; i++)
            {
                var at = y + high * round.Points.Change - 24 + 48d * i / parts;
                var (upper, lower) = (Math.Max(y, at), Math.Min(y + high, at + 48d / parts));
                if (lower > upper) yield return Block($"points gleam {i + 1}", x, upper, wide, lower - upper, light, Machine.GleamOpacity * (1 - Math.Abs(i + .5 - parts / 2d) / (parts / 2d)));
            }
        yield return Block("points window top", x + 3, y - Unit, wide - 6, 2 * Unit, new(5, 5, 4));
        foreach (var side in new[] { 7 * Unit, wide - 10 * Unit })
            for (var i = 0; i < 5; i++) yield return Block(string.Create(CultureInfo.InvariantCulture, $"points vent {side} {i}"), x + side, y + (14.4 + 4 * i) * Unit, 3 * Unit, 1.2 * Unit, brass);
        yield return Block("points window side", x - 2 * Unit, top + 8 * Unit, Unit, 44 * Unit, brass);
        var (foot, thick) = (y + high - Unit - Machine.Underline * Unit / 2, Machine.Underline * Unit);
        if (rest == 0) yield return Block("points light", x + 6, foot, wide - 12, thick, Table.Colour(round.Theme, Machine.Tick.Off), lit);
        else
        {
            // A low light over the foot of the window.
            for (var i = 0; i < 6; i++)
            {
                var (far, half) = ((i + .5) / 6, wide / 2);
                var reach = half * Math.Sqrt(1 - far * far);
                yield return Block($"points glow {i + 1}", x + half - reach, y + high - (i + 1) * 2.25, 2 * reach, 2.25, light, .45 * (1 - far) * lit);
            }
            if (rest > 0) yield return Block("points light", x + 6, foot, wide - 12, thick, light, lit);
            // What is missing is told by a broken line as well as by its colour.
            else for (var (at, i) = (x + 6, 1); at < x + wide - 6; at += 11 * Unit, i++) yield return Block($"points light {i}", at, foot, Math.Min(5 * Unit, x + wide - 6 - at), thick, light, lit);
        }
        yield return Text("points left", rest < 0 ? $"{-rest} short" : $"{rest} AP", x + 12 * Unit, top + 29 * Unit, wide - 24 * Unit, PadOrderLook.Letters(rest < 0 ? Machine.Short : Machine.Rest)) with { Centred = true, Ink = rest < 0 ? Short : null, Role = rest < 0 ? null : "value", Strength = lit };
    }
}
