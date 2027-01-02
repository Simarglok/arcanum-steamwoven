using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Session.Launcher;
using Arcanum.Simulation.Magic;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>The spells the hero keeps up, for the row over his health and the layer in which they end: the places of the original's bar with what they cost and how long the fatigue pays for them.</summary>
internal sealed class ViewerPadActiveSpells(ViewerScene scene, IViewerPadChoicePort game, ViewerPad pad, ViewerPadPages pages, Func<FightMarksChoice> marks) : IPadActiveSpellsPort
{
    // Time and fatigue go on without a revision that says so.
    private const double AskAgain = .5;

    /// <summary>How often the spells were looked at anew.</summary>
    internal int AsksForSelfTest { get; private set; }

    private readonly PadEmptySlotsClock _hollows = new();
    private ((object Session, MaintainBar Bar, int Fatigue, GameRules Rules, long Asked) For, PadActiveSpells? Active)? _read;
    private ((object Session, SpellBook? Book, ObjectMark? Caster) For, bool Knows)? _knows;

    public PadActiveSpells? Active { get; private set; }

    /// <summary>Once a frame, before the HUD is drawn.</summary>
    /// <param name="open">The layer lies over the row.</param>
    public void Step(bool seen, bool open)
    {
        var active = Read();
        var now = pad.ControllerNow;
        // A spell that came or went counts as a slot that was filled or emptied.
        _hollows.Step(pad.Controllers.Settings.Preferences.EmptySlots, scene.Session is { } session ? ObjectMark.Of(session) : null, [.. Enumerable.Range(0, MaintainBarRules.Slots).Select(i => active?.Spells.ElementAtOrDefault(i) is { } spell ? new PadSlot(spell.Name) : PadSlot.Nothing)],
            pad.Layers.Screen, pad.Layers.Top.Layer.Id, seen, now);
        Active = active is null ? null : active with { Hollows = Math.Round(_hollows.Strength, 1), Open = open, Pulse = marks().Motion == FightMarksMotion.Full ? active.Low ? PadActiveSpells.PulseAt(now) : 1 : null };
    }

    private PadActiveSpells? Read()
    {
        if (scene.Session is not { } session || session.QueryHero() is null) { _read = null; return null; }
        var stamp = (ObjectMark.Of(session), session.QueryMaintainBar(), session.QueryHeroLife()?.Status.Fatigue ?? 0, session.Rules, (long)(pad.ControllerNow / AskAgain));
        // Not by the version of the session: the heartbeat of every NPC makes a new one.
        if (_read is { } read && read.For.Equals(stamp)) return read.Active;
        AsksForSelfTest++;
        var kept = pages.Spells.Kept;
        PadActiveSpells? active = null;
        if (kept.Count > 0 || Knows(session))
        {
            var upkeep = kept.Count > 0 && game.Caster is { } caster ? caster.ForecastUpkeep() : SpellUpkeepForecast.None;
            active = new(pages.Spells.Places, [.. kept.Select(spell => upkeep.Spells.FirstOrDefault(cost => cost.Run == spell.Run) is var cost ? new PadActiveSpell(spell.Run, spell.Spell, spell.Name, spell.Picture, cost.Cost, cost.Seconds) { Ending = spell.Ending } : null!)],
                upkeep.AMinute, upkeep.Lasts);
        }
        _read = (stamp, active);
        return active;
    }

    // A hero with a spell of his own that can be kept up.
    private bool Knows(GameSessionOwner session)
    {
        var (book, caster) = (session.QueryHeroSpellBook(), game.Caster);
        var stamp = (ObjectMark.Of(session), book, ObjectMark.Of(caster));
        if (_knows is { } known && known.For.Equals(stamp)) return known.Knows;
        var knows = book is not null && caster is not null && !book.Ranks.IsDefault
            && Enumerable.Range(0, book.Ranks.Length).Any(college => Enumerable.Range(0, Math.Min(book.Ranks[college], SpellCostRules.Ranks)).Any(rank => caster.Record(college * SpellCostRules.Ranks + rank).MaintainPeriod > 0));
        _knows = (stamp, knows);
        return knows;
    }

    public IReadOnlyList<(string Name, string Value)> Does(PadActiveSpell spell)
    {
        ArgumentNullException.ThrowIfNull(spell);
        // What is left after the cast: a spell that only works while it is kept up has no harm of the moment to tell.
        if (SpellAmountText.Lines(pages.Spells.Amounts(spell.Spell, held: false), pages.Spells.Creature) is { Count: > 0 } lines) return lines;
        return pages.Spells.Description(spell.Spell) is { Length: > 0 } text ? [(string.Empty, text)] : [];
    }

    public void End(int run) => pages.Spells.End(run);
    public void Tell(string text) => pad.Tell(text);
    public void ShowHollows() => _hollows.Ask();
    public double Measure(string text, double size, bool heavy) => pad.Measure(text, size, heavy);
    public PadLook Look => pad.Look;
}
