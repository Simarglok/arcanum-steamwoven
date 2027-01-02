using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Arcanum.Simulation.Character;

namespace Arcanum.Presentation.Pad;

/// <summary>What the page of the fate points asks of the game and orders it.</summary>
public interface IPadFatePort
{
    /// <summary>The hero's points and what waits; null while the window is closed.</summary>
    FateState? Fate { get; }
    /// <summary>The line the game's window has for a kind.</summary>
    string FateName(FateKind kind);
    /// <summary>A press on the button of a kind: it calls one that does not wait and takes back one that does.</summary>
    void PressFate(FateKind kind);
    /// <summary>Lays the question before the healing over the page, or takes it away.</summary>
    void AskHealing(bool open);
    double Measure(string text, double size, bool heavy);
}

/// <summary>
/// The fate points: the twelve kinds of the game's window, what each does, a lamp for each point, dark when it is given to what waits, and what that is. A calls a kind and takes it back. The healing
/// acts at once and has no way back, so the pad asks first; that is no rule of the game.
/// </summary>
public sealed class PadFatePage(IPadFatePort port, PadPageFrame frame, Func<string?> held) : IPadPage
{
    public const string Choose = "choose";
    private const string Kind = "fate ";
    private const double Top = 134, ListWidth = 700, PanelLeft = 96 + ListWidth + 40, Side = 30, TitleSize = 34, TextSize = 28, QuietSize = 24, Lamp = 34, LampStep = 42;
    // Twelve rows end level with the panel.
    private const double RowHigh = 59.5;
    private const int MostLamps = 12;
    private static readonly PadBox Panel = new(PanelLeft, Top, 1824 - PanelLeft, PadPageFrame.Bottom - Top);

    // What the rules do with an armed kind (docs/world/fate-points-runtime.md). The save against magick only gives the margin 10 (MG13): it is no sure save.
    private static readonly string[] Tells =
    [
        "Your wounds, your fatigue and the poison in you are gone at once. This cannot be taken back.",
        "The next one you talk to who does not like you well becomes friendly as the talk begins.",
        "Your next attack hits, and it is a critical hit.",
        "The next attack against you is a critical miss.",
        "The next spell cast on you that can be resisted is a little weaker. Where the spell has a saving throw, it is still rolled.",
        "Your next spell works as if your magickal aptitude were 100.",
        "Your next throw in gambling is a critical success.",
        "Your next use of the healing skill is a critical success.",
        "Your next attempt at a pocket is a critical success.",
        "Your next repair is a critical success.",
        "Your next attempt at a lock is a critical success.",
        "Your next attempt to disarm a trap is a critical success.",
    ];

    private readonly PadList _list = new("fates", new(96, Top, ListWidth, PadPageFrame.Bottom - Top), "No fates", held, RowHigh);

    public PadLayer Layer { get; } = PadPageFrame.Layer(PadTab.Fate, parts: false, PadLayer.Row(Choose, "Call", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B));

    /// <summary>The question before the healing. The harmless answer has the focus.</summary>
    public PadQuestionPage Question { get; } = new("fate healing", firstLoses: true,
        () => port.Fate is null ? null : new("Heal now?", "It costs one fate point, acts at once and cannot be taken back.", "Heal", "Not now"), yes =>
    {
        port.AskHealing(false);
        if (yes) port.PressFate(FateKind.FullHeal);
    });

    public IReadOnlyList<PadElement> Elements()
    {
        if (port.Fate is not { } fate) return [];
        var kinds = Enum.GetValues<FateKind>();
        var rows = _list.Elements([.. kinds.Select(kind => new PadListRow(Id(kind), port.FateName(kind))
        {
            Detail = FateRules.IsArmed(fate, kind) ? "waits" : kind == FateKind.FullHeal ? "at once" : string.Empty, Ink = FateRules.IsArmed(fate, kind) ? PadPicture.Blue : null, Grey = !Acts(fate, kind),
        })]);
        var open = Of(_list.Chosen) ?? kinds[0];
        var waiting = kinds.Where(kind => FateRules.IsArmed(fate, kind)).Select(port.FateName).ToArray();
        var (x, width, y) = (Panel.X + Side, Panel.Width - 2 * Side, Panel.Y + 24);
        var elements = new List<PadElement>([.. frame.Elements(PadTab.Fate, [], 0), .. rows, new("panel", PadElementKind.Panel, Panel)]);
        Words("open title", port.FateName(open), TitleSize, heavy: true);
        y += 10;
        Words("open text", Tells[(int)open], TextSize);
        y += 20;
        Words("points", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Fate points left: {fate.Points}"), TextSize, heavy: true);
        y += 6;
        // A lamp for each point the hero has or gave away.
        var lamps = Enumerable.Range(0, Math.Min(MostLamps, fate.Points + waiting.Length)).Select(i => i < fate.Points ? ActionPointLamp.Left : ActionPointLamp.Off).ToArray();
        elements.AddRange(PadTurnLamps.Lit(lamps, i => new(x + i * LampStep, y, Lamp, Lamp), "lamp.large", 1, default, .5));
        if (lamps.Length > 0) y += Lamp + 8;
        Words("given", waiting.Length == 0 ? "None is given away" : $"{waiting.Length} given to what waits", QuietSize, ink: PadPicture.Dim);
        y += 14;
        elements.AddRange(PadFacts.Row("state", "This one", FateRules.IsArmed(fate, open) ? "waits for its moment" : fate.Points == 0 ? "needs a fate point" : open == FateKind.FullHeal ? "acts at once" : "not called",
            x, y, width, TextSize, FateRules.IsArmed(fate, open) ? PadPicture.Blue : fate.Points == 0 ? PadPicture.Red : null));
        y += TextSize * PadPicture.LinePitch + 2 + 3 + 14;
        Words("waiting", "Waiting: " + (waiting.Length == 0 ? "nothing" : string.Join(", ", waiting)), TextSize);
        return elements;

        // A text, as high as it is, and what follows under it.
        void Words(string id, string text, double size, bool heavy = false, PadColour? ink = null)
        {
            var (high, pitch) = (PadPicture.TextHeight(text, width, size, heavy, port.Measure), size * PadPicture.LinePitch);
            elements.Add(new(id, PadElementKind.Reading, new(x, y + (pitch - size) / 2, width, high > size ? high + 2 * PadPicture.Margin + .5 : high), text, size) { Strong = heavy, Ink = ink });
            y += high + pitch - size;
        }
    }

    public bool Can(string action, string? focus) => port.Fate is { } fate && (action != Choose || Of(focus) is { } kind && Acts(fate, kind));

    public string Word(PromptEntry row, string? focus)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Id != Choose || port.Fate is not { } fate || Of(focus) is not { } kind ? row.Text : FateRules.IsArmed(fate, kind) ? "Take back" : kind == FateKind.FullHeal ? "Heal" : row.Text;
    }

    public void Do(string action, string? focus)
    {
        if (frame.Do(action) || Of(focus) is not { } kind) return;
        if (kind == FateKind.FullHeal) port.AskHealing(true); else port.PressFate(kind);
    }

    public bool GoBack() { frame.Leave(); return true; }

    // The game refuses a call without a point; taking back needs none.
    private static bool Acts(FateState fate, FateKind kind) => FateRules.IsArmed(fate, kind) || fate.Points > 0;

    private static string Id(FateKind kind) => Kind + (int)kind;

    private static FateKind? Of(string? id) => id is not null && id.StartsWith(Kind, StringComparison.Ordinal) && int.TryParse(id.AsSpan(Kind.Length), out var kind) ? (FateKind)kind : null;
}
