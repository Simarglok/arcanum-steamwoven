using Arcanum.Presentation.Hud;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// The lamps of the action points, by the rules of the mouse's combat bar (<see cref="ActionPointRules"/>, ledger CH2 to CH5): twenty round lamps on a rod, in groups of five. Green is what is left after the plan, orange what the plan takes, red what it
/// takes and the hero does not have; a dark one is spent or was never there. In another's turn three lights run along them.
/// </summary>
/// <param name="Points">What the hero has left.</param>
/// <param name="Takes">What the chosen step or blow takes, also where it is more than he has.</param>
/// <param name="Cue">Another one has the turn: the step of the running lights; null: the turn is the hero's.</param>
public readonly record struct PadTurnLamps(int Points, int Takes, int? Cue = null)
{
    // The lamps touch, as in the original; the cross between two groups has the width of the gap, and the middle of the part of the rod is one group with its cross.
    private const double Lamp = 18, GroupGap = 9, End = 15;

    // The rod with its two ends and the lamps on it.
    private const double Rod = ActionPointRules.LampCount * Lamp + (ActionPointRules.LampCount / ActionPointRules.GroupSize - 1) * GroupGap + 2 * End;

    /// <summary>How wide the panel with the row is, as in the accepted prototype: a little narrower with larger text.</summary>
    internal static double Wide(PadLook look) => look.Text > 1 ? 432 : 450;

    /// <summary>The colours of the original's lamps, for a pad without the kit; the parts have their own.</summary>
    public static readonly PadColour Green = new(0x00, 0xf6, 0x00), Orange = new(0xe0, 0x66, 0x1a), Red = new(0xfa, 0x00, 0x00);

    /// <summary>The middle of the words in the panel, over the lamps.</summary>
    internal static double WordsAt(PadBox panel) => Math.Round(panel.Y + panel.Height * .30);

    /// <summary>What each lamp of the row shows, from the left.</summary>
    public IReadOnlyList<ActionPointLamp> States => Cue is { } step ? ActionPointRules.CueLampStates(step) : ActionPointRules.Lamps(Points, Takes);

    /// <summary>The row, in the panel of the turn.</summary>
    internal IEnumerable<PadElement> Elements(PadBox panel)
    {
        var states = States;
        // On whole units, so that the lamps are sharp.
        var (rod, y) = (panel.X + Math.Floor((panel.Width - Rod) / 2), Math.Round(panel.Y + panel.Height * .70) - Lamp / 2);
        PadBox At(int lamp) => new(rod + End + lamp * Lamp + lamp / ActionPointRules.GroupSize * GroupGap, y, Lamp, Lamp);
        yield return new("points rod", PadElementKind.Panel, new(rod, y, Rod, Lamp)) { Role = "lamp.rod" };
        // The light of each lies under all of them.
        for (var i = 0; i < states.Count; i++)
            if (states[i] is ActionPointLamp.Left or ActionPointLamp.Shortfall)
                yield return new("light " + (i + 1), PadElementKind.Panel, At(i)) { Role = states[i] == ActionPointLamp.Left ? "lamp.light" : "lamp.short.light" };
        for (var i = 0; i < states.Count; i++)
        {
            // Drawn plainly the form is how full the lamp is.
            var (role, part, colour) = states[i] switch
            {
                ActionPointLamp.Left => ("lamp", 1d, Green), ActionPointLamp.Cost => ("lamp.cost", .5, Orange), ActionPointLamp.Shortfall => ("lamp.short", .25, Red), _ => ("lamp", 0, Green),
            };
            yield return new("lamp " + (i + 1), PadElementKind.Gauge, At(i)) { Role = role, Part = part, Colour = colour };
        }
    }
}
