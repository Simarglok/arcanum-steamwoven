using System.Globalization;
using Arcanum.Input;
using Arcanum.Session;

namespace Arcanum.Presentation.Pad;

/// <summary>A spell the hero keeps up.</summary>
/// <param name="Run">What ends it (<see cref="IPadActiveSpellsPort.End"/>).</param>
/// <param name="Cost">The fatigue it takes every <paramref name="Seconds"/> seconds; 0: none of the hero's.</param>
public sealed record PadActiveSpell(int Run, int Spell, string Name, string Picture, int Cost = 0, double Seconds = 0)
{
    /// <summary>Its end was ordered.</summary>
    public bool Ending { get; init; }
}

/// <summary>The spells the hero keeps up, as the row over his health shows them.</summary>
/// <param name="Places">So many he may keep up at once.</param>
/// <param name="AMinute">What all of them take in a minute of play.</param>
/// <param name="Lasts">The seconds his fatigue pays for them; null: longer than is told.</param>
public sealed record PadActiveSpells(int Places, IReadOnlyList<PadActiveSpell> Spells, double AMinute = 0, double? Lasts = null)
{
    /// <summary>With less than so many seconds left the row warns.</summary>
    public const double LowSeconds = 30;
    private const double Beat = 1.8;

    /// <summary>The fatigue lasts less than <see cref="LowSeconds"/>.</summary>
    public bool Low => Lasts < LowSeconds;
    /// <summary>How strongly the places without a spell are seen, 0 to 1 (<see cref="PadEmptySlotsClock"/>).</summary>
    public double Hollows { get; init; } = 1;
    /// <summary>The layer in which they are ended lies over the row and shows it itself.</summary>
    public bool Open { get; init; }
    /// <summary>How strongly what warns is seen now; null: nothing moves, so the warning stands in words.</summary>
    public double? Pulse { get; init; }

    public bool Stands => Places > 0 && (Spells.Count > 0 || Open || Hollows > 0);

    public bool Equals(PadActiveSpells? other) => other is not null && (Places, AMinute, Lasts, Hollows, Open, Pulse) == (other.Places, other.AMinute, other.Lasts, other.Hollows, other.Open, other.Pulse) && Spells.SequenceEqual(other.Spells);
    public override int GetHashCode() => HashCode.Combine(Places, AMinute, Lasts, Hollows, Open, Pulse, Spells.Count);

    /// <summary>The strength of a slow pulse at a time, in steps, so that the HUD is not laid out in every frame.</summary>
    public static double PulseAt(double seconds) => Math.Round(.7 + .3 * Math.Cos(seconds / Beat * 2 * Math.PI), 1);

    /// <summary>The cost of all of them in words.</summary>
    /// <param name="brief">Where the room is small.</param>
    public static string CostOf(double aMinute, bool brief = false) => string.Create(CultureInfo.InvariantCulture, $"\u2212{Math.Round(aMinute, MidpointRounding.AwayFromZero)}{(brief ? "/min" : " a minute")}");

    /// <summary>A time in words: minutes from 90 seconds on, then steps of five seconds, and single ones at the end.</summary>
    public static string TimeOf(double seconds) => string.Create(CultureInfo.InvariantCulture, $"{(seconds >= 90 ? Math.Round(seconds / 60) : Math.Max(1, seconds < 10 ? Math.Round(seconds) : Math.Round(seconds / 5) * 5))} {(seconds >= 90 ? "min" : "s")}");
}

/// <summary>The row of the spells that are kept up: right over health and as wide, one place for each the hero's intelligence opens. The HUD and the layer over it lay it out by this one class.</summary>
public static class PadActiveRow
{
    private const double Usual = 280, UsualSide = 48, Widest = 56, Gap = 12, Near = 6, Text = 22;
    /// <summary>The free space between the row and health.</summary>
    internal const double Over = 8;
    /// <summary>A picture of a spell, which has the frame of a thing.</summary>
    internal const string Role = "spell";
    /// <summary>The words beside the row that name the hold of the D-pad.</summary>
    public const string Hold = "Hold: active spells";

    public static readonly PadColour Warns = PadHud.LampLine;
    /// <summary>The words of the warning: the same orange, lighter, for 4.5:1 on the glass plate over a bright world too.</summary>
    public static readonly PadColour WarnsInWords = new(0xff, 0x8a, 0x3c);

    public static string IdOf(int run) => PadActiveSpellsPage.Id + " " + run.ToString(CultureInfo.InvariantCulture);

    /// <summary>The side of a place.</summary>
    public static double Side(PadLook look) { ArgumentNullException.ThrowIfNull(look); return Math.Floor(Math.Min(PadHud.ValuesAt(look).Width / Usual * UsualSide, Widest * look.Text)); }

    /// <summary>How much higher the row makes what stands over health.</summary>
    public static double High(PadLook look) => Side(look) + Over;

    private static PadBox At(int place, PadLook look)
    {
        var (values, side) = (PadHud.ValuesAt(look), Side(look));
        return new(values.X + place * (values.Width - side) / (Simulation.Magic.MaintainBarRules.Slots - 1), values.Y - Over - side, side, side);
    }

    /// <param name="chosen">The places take the focus, in the layer over the world.</param>
    internal static IEnumerable<PadElement> Places(PadActiveSpells active, PadLook look, bool chosen)
    {
        for (var i = 0; i < Math.Max(active.Places, active.Spells.Count); i++)
        {
            var box = At(i, look);
            if (i >= active.Spells.Count)
            {
                if (chosen || active.Hollows > 0) yield return new("active hollow " + (i + 1), PadElementKind.Panel, box) { Grey = true, Strength = chosen ? 1 : active.Hollows };
                continue;
            }
            var spell = active.Spells[i];
            yield return new(IdOf(spell.Run), PadElementKind.Face, box, List: chosen ? PadActiveSpellsPage.Id : null)
            {
                Picture = spell.Picture, Role = Role, TakesFocus = chosen, Colour = active.Low ? Warns : PadPicture.Border, Marked = active.Low, Strength = spell.Ending ? .5 : !chosen && active.Low ? active.Pulse ?? 1 : 1,
                Tap = chosen ? null : new(Action: PadWorldPage.Active),
            };
        }
    }

    /// <summary>The row in the HUD with what stands beside it.</summary>
    /// <param name="leads">The D-pad held leads to the layer now.</param>
    internal static IEnumerable<PadElement> Elements(PadActiveSpells active, PadLook look, PadMeasure measure, GlyphFamily family, bool leads)
    {
        if (active.Open || !active.Stands) yield break;
        foreach (var place in Places(active, look, chosen: false)) yield return place;
        if (active.Spells.Count == 0) yield break;
        var last = At(Math.Max(active.Places, active.Spells.Count) - 1, look);
        var (x, high) = (last.Right + Gap, Math.Min(last.Height, 48));
        if (leads)
        {
            var wide = PadPicture.PlateWidth(Hold, Text, ControllerButtons.DpadDown, family, measure);
            yield return new("active spells", PadElementKind.Label, new(x, last.CentreY - high / 2, wide, high), Hold, Text) { Button = ControllerButtons.DpadDown, Tap = new(Action: PadWorldPage.Active) };
            x += wide + Near;
        }
        if (active is { Low: true, Pulse: null, Lasts: { } lasts })
        {
            var words = "fatigue for " + PadActiveSpells.TimeOf(lasts);
            yield return new("active lasts", PadElementKind.Label, new(x, last.CentreY - high / 2, PadPicture.PlateWidth(words, Text, ControllerButtons.None, family, measure), high), words, Text) { Ink = WarnsInWords };
        }
    }
}

/// <summary>What <see cref="PadActiveSpellsPage"/> asks of the running game and orders there.</summary>
public interface IPadActiveSpellsPort : IPadLookPort
{
    /// <summary>Null for a hero who knows no spell that can be kept up, and has none.</summary>
    PadActiveSpells? Active { get; }
    /// <summary>What the spell does, each line with its value; where the rules tell no numbers its own text stands alone.</summary>
    IReadOnlyList<(string Name, string Value)> Does(PadActiveSpell spell);
    /// <summary>Orders its end, as a click on its place in the original's bar does.</summary>
    void End(int run);
    void Tell(string text);
    /// <summary>The places without a spell come into view.</summary>
    void ShowHollows();
    double Measure(string text, double size, bool heavy);
}

/// <summary>
/// The layer over the world in which the spells that are kept up are read and ended: left and right go from one to the next, A held ends it, X held all of them, each after <see cref="PadLayer.LongHold"/>, B leads back. The plate beside the row says
/// what the spell in focus does and costs, what all take together and how long the fatigue pays for them. With the last one the layer closes. It costs no points of a turn.
/// </summary>
public sealed class PadActiveSpellsPage(IPadActiveSpellsPort port, Func<IPadLayers> layers) : IPadPage
{
    public const string Id = "active", EndRow = "end row", End = "end", AllRow = "end all row", All = "end all";
    private const double Wide = 440, Widest = 660, Beside = 22, Side = 20, Above = 16, Below = 14, Picture = 46, Pitch = 34, Text = 22, Name = 26, Read = 24;
    private const int MostLines = 7;

    public PadLayer Layer { get; } = new(Id, [PadLayer.Row(EndRow, "End the spell", ControllerButtons.A, End, "End the spell") with { HeldAfter = PadLayer.LongHold, HeldToggles = true, FingerHolds = true },
        PadLayer.Row(AllRow, "End all", ControllerButtons.X, All, "End all") with { HeldAfter = PadLayer.LongHold, HeldToggles = true, FingerHolds = true }]) { StopsWorld = true };

    public bool FitsText => true;

    /// <summary>The hero has places for such spells.</summary>
    public bool Has => port.Active is { Places: > 0 };

    /// <summary>The layer comes, with this element in focus; without a spell it only shows the places.</summary>
    public void Open(string? element = null)
    {
        if (port.Active is not { } active) return;
        if (Living(active).FirstOrDefault() is not { } first) { port.ShowHollows(); port.Tell("No spell is active."); return; }
        layers().Open(this);
        layers().SetFocus(Id, active.Spells.Any(spell => PadActiveRow.IdOf(spell.Run) == element) ? element! : PadActiveRow.IdOf(first.Run));
    }

    private static IEnumerable<PadActiveSpell> Living(PadActiveSpells? active) => active?.Spells.Where(spell => !spell.Ending) ?? [];

    private PadActiveSpell? At(string? focus) => port.Active?.Spells.FirstOrDefault(spell => PadActiveRow.IdOf(spell.Run) == focus);

    public IReadOnlyList<PadElement> Elements()
    {
        if (port.Active is not { } active || active.Spells.Count == 0) return [];
        var elements = PadActiveRow.Places(active, port.Look, chosen: true).ToList();
        if ((At(layers().Held(Id)) ?? Living(active).FirstOrDefault()) is { } spell) elements.AddRange(Plate(active, spell));
        return elements;
    }

    private IEnumerable<PadElement> Plate(PadActiveSpells active, PadActiveSpell spell)
    {
        var (values, larger) = (PadHud.ValuesAt(port.Look), port.Look.Text);
        var (x, wide, pitch) = (values.Right + Beside, Math.Min(Wide * larger, Widest), Pitch * larger);
        var facts = port.Does(spell);
        // A text without a name of its own is what the game writes of the spell.
        var text = facts is [("", var whole)] ? whole : null;
        var lines = new List<(string Name, string Value, bool Warns)>();
        if (text is null) lines.AddRange(facts.Take(MostLines).Select(fact => (fact.Name, fact.Value, false)));
        if (spell.Cost > 0) lines.Add(("Costs", string.Create(CultureInfo.InvariantCulture, $"{spell.Cost} fatigue each {spell.Seconds:0.#} s"), false));
        if (active.Spells.Count > 1 && active.AMinute > 0) lines.Add((active.Spells.Count == 2 ? "Both together" : $"All {active.Spells.Count} together", PadActiveSpells.CostOf(active.AMinute)[1..], false));
        if (active.AMinute > 0) lines.Add(("Your fatigue lasts", active.Lasts is { } lasts ? PadActiveSpells.TimeOf(lasts) : $"more than {SessionSpellCaster.UpkeepLooksAhead.TotalMinutes:0} min", active.Low));
        if (spell.Ending) lines.Add(("It is ending", string.Empty, false));
        var title = Math.Max(Picture, PadPicture.TextHeight(spell.Name, wide - 2 * Side - Picture - 16, Name, true, port.Measure) * larger + 2 * PadPicture.Margin);
        var words = text is null ? 0 : (PadPicture.TextHeight(text, wide - 2 * Side, Read, false, port.Measure) + 2 * PadPicture.Margin + 2) * larger;
        var high = Above + title + 8 + words + lines.Count * pitch + Below;
        var y = values.Y - PadActiveRow.Over - high;
        yield return new("active plate", PadElementKind.Panel, new(x, y, wide, high)) { Role = "plate" };
        y += Above;
        yield return new("active picture", PadElementKind.Face, new(x + Side, y, Picture, Picture)) { Picture = spell.Picture, Role = PadActiveRow.Role, Colour = PadPicture.Border };
        yield return new("active name", PadElementKind.Label, new(x + Side + Picture + 16, y, wide - 2 * Side - Picture - 16, title), spell.Name, Name) { Role = "heading" };
        y += title + 8;
        if (text is not null) yield return new("active text", PadElementKind.Reading, new(x + Side, y, wide - 2 * Side, words), text, Read);
        y += words;
        for (var i = 0; i < lines.Count; i++, y += pitch)
            yield return new("active line " + (i + 1), PadElementKind.Label, new(x + Side, y, wide - 2 * Side, pitch), lines[i].Name, Text) { Detail = lines[i].Value, Ink = lines[i].Warns ? PadActiveRow.WarnsInWords : null };
    }

    public bool Can(string action, string? focus) => action switch { PadLayer.Back => true, End => At(focus) is { Ending: false }, All => Living(port.Active).Any(), _ => false };

    public void Do(string action, string? focus)
    {
        PadActiveSpell[] ends = action == All ? [.. Living(port.Active)] : action == End && At(focus) is { Ending: false } one ? [one] : [];
        if (ends.Length == 0) return;
        foreach (var spell in ends) port.End(spell.Run);
        port.Tell(ends.Length > 1 ? "All spells end." : $"{ends[0].Name} ends.");
        CloseWithLast();
    }

    // A spell may also end by itself, as when the fatigue does not reach.
    public void Watch(PadFrame frame, double seconds) => CloseWithLast();

    private void CloseWithLast() { if (!Living(port.Active).Any()) layers().Close(Id); }
}
