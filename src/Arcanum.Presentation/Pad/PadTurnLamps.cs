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

    /// <summary>What of <see cref="Takes"/> the way takes.</summary>
    public int Way { get; init; }
    /// <summary>What the rest is for, such as Strike.</summary>
    public string? Act { get; init; }
    /// <summary>The points the hero began his turn with; 0: not known.</summary>
    public int Most { get; init; }

    /// <summary>The prices of the plan, each with its word.</summary>
    public IReadOnlyList<(string Word, int Cost)> Items => (Math.Min(Way, Takes), Takes - Math.Min(Way, Takes)) switch
    {
        (> 0 and var way, > 0 and var act) => [("Move", way), (Act ?? "Act", act)], (> 0 and var way, _) => [("Move", way)], (_, > 0 and var act) => [(Act ?? "Act", act)], _ => [],
    };

    /// <summary>How wide the panel with the row is, as in the accepted prototype: a little narrower with larger text.</summary>
    internal static double Wide(PadLook look) => look.Text > 1 ? 432 : 450;

    /// <summary>The colours of the original's lamps, for a pad without the kit; the parts have their own.</summary>
    public static readonly PadColour Green = new(0x00, 0xf6, 0x00), Orange = new(0xe0, 0x66, 0x1a), Red = new(0xfa, 0x00, 0x00);

    /// <summary>The middle of the words in the panel, over the lamps.</summary>
    internal static double WordsAt(PadBox panel) => Math.Round(panel.Y + panel.Height * .30);

    /// <summary>What each lamp of the row shows, from the left.</summary>
    public IReadOnlyList<ActionPointLamp> States => Cue is { } step ? ActionPointRules.CueLampStates(step) : ActionPointRules.Lamps(Points, Takes);

    /// <summary>The same with a place for each point of the hero's own and for each the plan lacks, never more than the twenty.</summary>
    public IReadOnlyList<ActionPointLamp> OwnStates
    {
        get
        {
            var all = Math.Clamp(Cue is null ? Math.Max(Math.Max(Most, Points), Points > 0 ? Takes : 0) : Most > 0 ? Most : ActionPointRules.LampCount, 1, ActionPointRules.LampCount);
            if (Cue is not { } step) return [.. States.Take(all)];
            // As evenly apart over fewer.
            var (apart, lamps) = (Math.Max(1, (int)Math.Round((double)ActionPointRules.CueSpacing * all / ActionPointRules.LampCount)), new ActionPointLamp[all]);
            foreach (var lamp in new[] { step, step + apart, step - apart }) lamps[(lamp % all + all) % all] = ActionPointLamp.Left;
            return lamps;
        }
    }

    /// <summary>The row, in the panel of the turn.</summary>
    /// <param name="lit">How strong the lamps that are lit burn.</param>
    /// <param name="gone">How many were left before the plan changed, and how strong those of them that no longer are still burn.</param>
    internal IEnumerable<PadElement> Elements(PadBox panel, double lit = 1, (int Left, double Strength) gone = default)
    {
        // On whole units, so that the lamps are sharp.
        var (rod, y) = (panel.X + Math.Floor((panel.Width - Rod) / 2), Math.Round(panel.Y + panel.Height * .70) - Lamp / 2);
        PadBox At(int lamp) => new(rod + End + lamp * Lamp + lamp / ActionPointRules.GroupSize * GroupGap, y, Lamp, Lamp);
        return [new("points rod", PadElementKind.Panel, new(rod, y, Rod, Lamp)) { Role = "lamp.rod" }, .. Lit(States, At, "lamp", lit, gone)];
    }

    /// <summary>Lamps in a row, whatever their size.</summary>
    /// <param name="around">How far the light of one reaches over its box, as a part of it; 0: its part does by itself.</param>
    internal static IEnumerable<PadElement> Lit(IReadOnlyList<ActionPointLamp> states, Func<int, PadBox> at, string role, double lit, (int Left, double Strength) gone, double around = 0)
    {
        bool Was(int lamp) => gone.Strength > 0 && lamp < gone.Left && states[lamp] != ActionPointLamp.Left;
        // The light of each lies under all of them.
        for (var i = 0; i < states.Count; i++)
            if (states[i] is ActionPointLamp.Left or ActionPointLamp.Shortfall || Was(i))
                yield return new("light " + (i + 1), PadElementKind.Panel, at(i) is var box ? new(box.X - around * box.Width, box.Y - around * box.Height, (1 + 2 * around) * box.Width, (1 + 2 * around) * box.Height) : default) { Role = role + (states[i] == ActionPointLamp.Shortfall ? ".short.light" : ".light"), Strength = Was(i) ? gone.Strength : lit };
        for (var i = 0; i < states.Count; i++)
        {
            // Drawn plainly the form is how full the lamp is.
            var (kind, part, colour) = states[i] switch
            {
                ActionPointLamp.Left => (role, 1d, Green), ActionPointLamp.Cost => (role + ".cost", .5, Orange), ActionPointLamp.Shortfall => (role + ".short", .25, Red), _ => (role, 0, Green),
            };
            var burns = lit < 1 && (states[i] is ActionPointLamp.Left or ActionPointLamp.Shortfall);
            if (burns) yield return new($"lamp {i + 1} dark", PadElementKind.Gauge, at(i)) { Role = role, Colour = colour };
            yield return new("lamp " + (i + 1), PadElementKind.Gauge, at(i)) { Role = kind, Part = part, Colour = colour, Strength = burns ? lit : 1 };
            if (Was(i)) yield return new($"lamp {i + 1} before", PadElementKind.Gauge, at(i)) { Role = role, Part = 1, Colour = Green, Strength = gone.Strength };
        }
    }
}
