using Arcanum.Presentation.Hud;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// The lamps of the action points, by the rules of the mouse's combat bar (<see cref="ActionPointRules"/>, ledger CH2 to CH5): green for what is left after the plan, orange for what the plan takes, red for what it takes and
/// the hero does not have. In his turn the row is as long as the turn began with points, and longer only by red ones, so a dark lamp is a spent point. In another's turn three lights run along the twenty lamps of the original.
/// </summary>
/// <param name="Points">What the hero has left.</param>
/// <param name="Takes">What the chosen step or blow takes, also where it is more than he has.</param>
/// <param name="Began">What his turn began with.</param>
/// <param name="Cue">Another one has the turn: the step of the running lights; null: the turn is the hero's.</param>
public readonly record struct PadTurnLamps(int Points, int Takes, int Began, int? Cue = null)
{
    private const double Side = 12, Wide = 18, High = 30, GroupGap = 6;
    // From so many lamps on they stand in groups of five, as in the original.
    private const int GroupsFrom = 11;
    // From one lamp to the next: whole pixels at 1280 x 800 too, so that the gaps are alike.
    private const double MostPitch = 24, PitchStep = 3;

    /// <summary>The colours of the original's lamps, for a pad without the kit; the parts have their own.</summary>
    public static readonly PadColour Green = new(0x00, 0xf6, 0x00), Orange = new(0xe0, 0x66, 0x1a), Red = new(0xfa, 0x00, 0x00);

    /// <summary>What each lamp of the row shows, from the left.</summary>
    public IReadOnlyList<ActionPointLamp> States
    {
        get
        {
            if (Cue is { } step) return ActionPointRules.CueLampStates(step);
            var lit = ActionPointRules.LampShares(Points, Takes).Lit;
            return ActionPointRules.Lamps(Points, Takes)[..Math.Min(ActionPointRules.LampCount, Math.Max(lit, Began))];
        }
    }

    /// <summary>The plate with its lamps; nothing where the row has none.</summary>
    /// <param name="most">How wide the plate may be.</param>
    internal IEnumerable<PadElement> Elements(double x, double y, double height, double most)
    {
        var states = States;
        if (states.Count == 0) yield break;
        var last = states.Count - 1;
        double Gaps(int lamp) => states.Count < GroupsFrom ? 0 : lamp / ActionPointRules.GroupSize * GroupGap;
        var pitch = Math.Clamp(Math.Floor((most - 2 * Side - Wide - Gaps(last)) / Math.Max(1, last) / PitchStep) * PitchStep, Wide, MostPitch);
        double At(int lamp) => x + Side + lamp * pitch + Gaps(lamp);
        yield return new("lamps", PadElementKind.Panel, new(x, y, At(last) + Wide + Side - x, height));
        for (var i = 0; i < states.Count; i++)
        {
            // The form tells the same as the colour: a whole light, a thread, an outline, none. Drawn plainly it is how full the lamp is.
            var (role, part, colour) = states[i] switch
            {
                ActionPointLamp.Left => ("lamp", 1d, Green), ActionPointLamp.Cost => ("lamp.cost", .5, Orange), ActionPointLamp.Shortfall => ("lamp.short", .25, Red), _ => ("lamp", 0, Green),
            };
            yield return new("lamp " + (i + 1), PadElementKind.Gauge, new(At(i), y + (height - High) / 2, Wide, High)) { Role = role, Part = part, Colour = colour };
        }
    }
}
