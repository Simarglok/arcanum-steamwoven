using System.Globalization;
using Arcanum.Data.Magic;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadSpells"/> asks of the client.</summary>
internal interface IViewerPadSpellsHost
{
    /// <summary>The records and texts of the spells; null until they are read.</summary>
    SpellData? SpellData { get; }
    /// <summary>The host of the casts; null until there is a map with a hero.</summary>
    SessionSpellCaster? SpellCaster { get; }
    /// <summary>The college the pane of spells remembers; it is kept in the save.</summary>
    int SpellCollege { get; set; }
    /// <summary>The spells of the weapon in the hero's hand, whether its pane is open or not; null without a weapon.</summary>
    AreaWeaponSpellPane? HeldSpells { get; }
    string ItemName(string item);
    /// <summary>The name of a creature by the number of its prototype file, as somebody who knows it reads it; null without one.</summary>
    string? CreatureName(int prototype);
    /// <summary>A press on a spell of the pane; false when it was refused.</summary>
    bool PressSpell(int spell);
    bool PressHeldSpell(string item, int slot);
    /// <summary>A click on a place of the bar of kept-up spells.</summary>
    void EndKeptUp(int slot);
    /// <summary>What the last press on a spell was refused for.</summary>
    string? SpellNotice { get; }
    AreaMessageLog MessageLog { get; }
    bool AnotherHasTheTurn { get; }
    /// <summary>A picture of the interface by its number, in HD or as the original drew it.</summary>
    Texture2D? InterfacePicture(int art);
}

/// <summary>The spells of the hero for the pad's page. Every order goes the way of a press in the pane of spells, the weapon's pane or the bar of kept-up spells.</summary>
internal sealed class ViewerPadSpells(ViewerScene scene, IViewerPadSpellsHost client, PadMeasure measure) : IPadSpellsPort
{
    private const string Icon = "spell icon ";
    /// <summary>The name of a picture of the interface by its number, as <see cref="IconOf"/> reads it.</summary>
    public static string IconName(int art) => Icon + art.ToString(CultureInfo.InvariantCulture);
    // The pane shows no spell that is technological, and only a spell of magic takes a place among the kept-up ones.
    public static string PictureOf(int spell) => IconName(MagickWeaponPaneRules.SpellIcon(spell, technological: false));

    private ((ObjectMark, GameSessionVersion, GameRules, int SpellCollege, SpellData? SpellData) For, AreaSpellsPageView? Book)? _book;

    /// <summary>The number of the interface picture a name of this class stands for; null for the name of a thing.</summary>
    public static int? IconOf(string picture) => picture.StartsWith(Icon, StringComparison.Ordinal) ? int.Parse(picture.AsSpan(Icon.Length), CultureInfo.InvariantCulture) : null;

    // Asked several times a frame, and it changes only with the session and the rules, whose change moves no version.
    public AreaSpellsPageView? Book
    {
        get
        {
            if (scene.Session is not { } session) return null;
            var stamp = (ObjectMark.Of(session), session.Version, session.Rules, client.SpellCollege, client.SpellData);
            if (_book is not { } known || !known.For.Equals(stamp)) _book = known = (stamp, AreaSpellsPage.Build(session, stamp.SpellData, stamp.SpellCollege));
            return known.Book;
        }
    }

    public void Choose(int college) => client.SpellCollege = college;

    public IReadOnlyList<PadKeptSpell> Kept
    {
        get
        {
            if (scene.Session is not { } session) return [];
            var runs = session.QuerySpellRuns();
            return [.. session.QueryMaintainBar().Slots.Where(slot => slot.State != MaintainSlotState.Empty && runs[slot.Run] is not null)
                .Select(slot => (slot, runs[slot.Run]!.Spell)).Select(kept => new PadKeptSpell(kept.slot.Run, kept.Spell, Name(kept.Spell), kept.slot.State == MaintainSlotState.Stopping, Picture(kept.Spell)))];
        }
    }

    public int Places => scene.Session?.QueryMaintainBarOpenSlots() ?? 0;

    public PadHeldSpells? Held => client.HeldSpells is { ButtonShown: true } pane
        ? new(client.ItemName(pane.Item), pane.Gauge, [.. pane.Buttons.Select(button => new PadHeldSpell(button.Slot, button.Spell, button.Name, button.Activates, Picture(button.Spell)))]) : null;

    public string? Description(int spell) => spell is >= 0 and < SpellRecord.CollegeSpells ? client.SpellData?.Texts.Description(spell) : null;
    public SpellAmountForecast? Amounts(int spell, bool held) => !held ? client.SpellCaster?.ForecastAmounts(spell) : client.HeldSpells is { } pane ? client.SpellCaster?.ForecastAmounts(spell, pane.Item) : null;
    public string? Creature(int prototype) => client.CreatureName(prototype);
    public string Picture(int spell) => PictureOf(spell);
    private string Name(int spell) => AreaSpellsPage.SpellName(client.SpellData, spell);

    public int CastPoints => TurnBasedRules.CastSpellCost;
    public bool Locked => client.AnotherHasTheTurn;

    public string? Cast(int spell) => Refusal(() => client.PressSpell(spell));
    public string? CastHeld(int slot) => client.HeldSpells is { } pane ? Refusal(() => client.PressHeldSpell(pane.Item, slot)) : null;

    // What the game told by itself is not told twice.
    private string? Refusal(Func<bool> press)
    {
        var before = client.MessageLog.LastPosted;
        return press() || !ReferenceEquals(before, client.MessageLog.LastPosted) ? null : client.SpellNotice;
    }

    public void End(int run)
    {
        if (scene.Session is { } session && !Locked && session.QueryMaintainBar().SlotOf(run) is { } slot) client.EndKeptUp(slot);
    }

    public HotkeyEntry? HeldEntry(int slot) => client.HeldSpells is { } pane && pane.Buttons.FirstOrDefault(button => button.Slot == slot) is { } button ? HotkeyEntry.ForItemSpell(pane.Item, button.Spell) : null;

    public double Measure(string text, double size, bool heavy) => measure(text, size, heavy);
}
