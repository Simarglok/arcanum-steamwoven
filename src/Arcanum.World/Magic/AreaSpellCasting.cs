using Arcanum.Data.Area;
using Arcanum.Data.Magic;
using Arcanum.Session;
using Arcanum.Simulation.Magic;

namespace Arcanum.World;

/// <summary>One spell the hero can cast from the spell pane: its number, name, college and the cost the windows tell
/// (<see cref="SpellCostRules.ToldCost"/>).</summary>
public sealed record AreaSpellChoice(int Spell, string Name, string College, int? Cost);

/// <summary>ARC-UI-016: one button of the weapon's spell pane: the item's slot, its spell and name, and whether a press activates it
/// (a spell with item triggers shows but does nothing, 0x57C040).</summary>
public sealed record AreaItemSpellChoice(int Slot, int Spell, string Name, bool Activates);

/// <summary>ARC-UI-016: the bar's weapon button and the weapon's spell pane (bar mode 8): the wielded weapon, whether its button shows,
/// whether the pane is open, its buttons and the gauge's text.</summary>
public sealed record AreaWeaponSpellPane(string Item, bool ButtonShown, bool Open, IReadOnlyList<AreaItemSpellChoice> Buttons, string Gauge)
{
    public bool Equals(AreaWeaponSpellPane? other) => other is not null && Item == other.Item && ButtonShown == other.ButtonShown && Open == other.Open
        && Buttons.SequenceEqual(other.Buttons) && Gauge == other.Gauge;

    public override int GetHashCode() => HashCode.Combine(Item, ButtonShown, Open, Buttons.Count, Gauge);
}

/// <summary>
/// ARC-MAGIC-015 (magic plan MT20a-2): the AREA viewer's casting, Godot-free. The spell pane lists the hero's known spells (college
/// by college, rank by rank: the spell book's ranks); the records are the data reader's in the rules' types
/// (<see cref="SessionSpellRecords"/>); of the cast host's log the message window shows the spell.mes messages by their number
/// and nothing else (ARC-MAGIC-5502).
/// </summary>
public static class AreaSpellCasting
{
    /// <summary>The hero's known spells in college and rank order, or none without a hero or a spell book.</summary>
    public static IReadOnlyList<AreaSpellChoice> Known(GameSessionOwner session, SpellData? data)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.QueryHero() is not { } hero || session.QueryHeroSpellBook() is not { } book) return [];
        var caster = new SpellCaster(true, (int)hero.Race, book.MasteredCollege);
        var known = new List<AreaSpellChoice>();
        for (var college = 0; college < SpellBookRules.Colleges; college++)
            for (var rank = 0; rank < book.Ranks[college]; rank++)
            {
                var spell = college * SpellBookRules.Ranks + rank;
                known.Add(new(spell, AreaSpellsPage.SpellName(data, spell), AreaSpellsPage.CollegeName(data, college),
                    data is null ? null : SpellCostRules.ToldCost(data.Records[spell].Cost, spell, caster, session.Rules.Interface.MasteredSpellCostToldShort)));
            }
        return known;
    }

    /// <summary>ARC-UI-016: the weapon's spell pane from the cast host's answer (<see cref="SessionSpellCaster.ItemPane"/>), open or
    /// not; null without an answer.</summary>
    public static AreaWeaponSpellPane? WeaponPane(SessionItemSpellPane? pane, bool open, SpellData? data)
    {
        if (pane is null) return null;
        var buttons = pane.Buttons.Select(b => new AreaItemSpellChoice(b.Slot, b.Spell, AreaSpellsPage.SpellName(data, b.Spell), b.Activates)).ToArray();
        var gauge = pane.Gauge.Kind switch
        {
            ItemSpellGaugeKind.Unknown => "charges unknown (not identified)",
            ItemSpellGaugeKind.Unlimited => "unlimited charges",
            _ => $"{pane.Gauge.Charges} charges",
        };
        return new(pane.Item, pane.WeaponButton, open, buttons, gauge);
    }

    /// <summary>All records in the rules' types, by number (0..222).</summary>
    public static SessionSpellRecord[] Records(SpellData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Enumerable.Range(0, SpellRecord.Count).Select(n => SessionSpellRecords.Translate(data.Records[n])).ToArray();
    }

    // ARC-MAGIC-5502 (ledger SPM1, SPM2): every spell message the original posts to the message window, by its spell.mes number, with the entry type it is posted as: type 4 through 0x460610 → 0x57CBE0 (icon, sound
    // 3004, stored), type 6 through 0x460630 (drawn only in the message mode and after the quiet time, no sound, never stored). A new number needs its reading in that ledger table first.
    private static AreaMessageKind? PostedAs(int number) => number switch
    {
        600 or 601 or 602 or 603 or 605 or SpellTexts.TeleportRefusedMessage => AreaMessageKind.Message,
        604 or 606 => AreaMessageKind.Hover,
        _ => null,
    };

    /// <summary>
    /// ARC-MAGIC-5502: what the message window shows the player for one logged cast event: a <see cref="SpellCastEventKind.Message"/> event's text, null for every other kind. The original's spell code posts no other
    /// text (ledger SPM1..SPM4; the one line of ours is <see cref="ActionPointRefusal"/>): a payment, damage (combat floaters), healing, a resisting target (an effect), flags, effects, summons, locks, recharges and identified marks tell nothing; Identify opens its window. The host logs them.
    /// </summary>
    public static AreaMessageEntry? PlayerMessage(SpellCastEvent entry, SpellTexts? texts)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Kind == SpellCastEventKind.Message ? Message(texts, entry.Value) : null;
    }

    /// <summary>
    /// ARC-MAGIC-5564 (owner decision 2026-12-24, ledger SPM6): Steamwoven's own line for a cast of the player refused for too few action points in a turn-based round, null under the Original rules, which say nothing.
    /// It is the one line here the original does not post. No installed message file mentions action points, so the text is the project's; it is posted as the other refused casts are (type 4: icon, sound, stored).
    /// </summary>
    /// <param name="rules">The interface rules of the session now.</param>
    /// <param name="spell">The refused spell's record; a technological effect of an item is no cast and gives no line.</param>
    public static AreaMessageEntry? ActionPointRefusal(InterfaceRuleProfile rules, SessionSpellRecord? spell)
    {
        ArgumentNullException.ThrowIfNull(rules);
        return rules.CastActionPointRefusalSilent || spell is not { Data.IsTechnology: false } ? null : AreaMessageEntry.Text(AreaMessageKind.Message, ActionPointRefusalText);
    }

    /// <summary>Whether a casting goal's start was refused for too few action points. <see cref="SpellCastGoalOutcome.NoActionPoints"/> alone also stands for a rejected charge (a stale session, say).</summary>
    public static bool ShortOfActionPoints(SpellCastGoalStart? start) =>
        start is { Outcome: SpellCastGoalOutcome.NoActionPoints, ActionPoints.Charge: SessionActionPointUse.Refused };

    /// <summary>The spell of an item's use that was refused for too few action points: the slot-0 cast's (<paramref name="slotZero"/>), else the first of the item used executor's; null when none was. One use gives one spell, so one line.</summary>
    public static int? ShortSpellOfUse(SessionItemUseResult used, int? slotZero)
    {
        ArgumentNullException.ThrowIfNull(used);
        if (ShortOfActionPoints(used.Goal)) return slotZero;
        if (used.ItemUsed is not { } fired) return null;
        for (var i = 0; i < fired.Goals.Count; i++)
            if (ShortOfActionPoints(fired.Goals[i])) return fired.Spells[i].Firing.Spell;
        return null;
    }

    /// <summary>The text of <see cref="ActionPointRefusal"/>.</summary>
    public const string ActionPointRefusalText = "Not enough action points.";

    /// <summary>The message window entry of a spell message: the installed text of spell.mes with no title of ours; null for a number the original does not post or a missing text.</summary>
    public static AreaMessageEntry? Message(SpellTexts? texts, int number) =>
        PostedAs(number) is { } kind && texts?.Message(number) is { Length: > 0 } text ? AreaMessageEntry.Text(kind, text) : null;
}
