using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Magic;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadSlots"/> asks of the client.</summary>
internal interface IViewerPadSlotsPort
{
    /// <summary>The hotkey bar works here: a hero on a map.</summary>
    bool SlotsWork { get; }
    /// <summary>What the key of the entry does (0 to 9), the key A (10) or a click on the action before it (11). What came of it in words; null when nothing was activated.</summary>
    string? PressSlot(int place);
    HotkeyItemPlan? PlanOf(string item);
    string SkillName(int skill);
    int? SpellCost(int spell);
    (bool Dead, bool Unconscious) HeroDown { get; }
    /// <summary>A slot took a thing or gave it back: the thing sounds as when the mouse lets it go there, and an open bag is drawn again.</summary>
    void SlotChanged(string? sounds);
}

/// <summary>The ten slots and the two last actions in the client: the entries of the original's hotkey bar with their names, and the press, which goes the way of their keys.</summary>
internal sealed class ViewerPadSlots(ViewerScene scene, IViewerPadSlotsPort client, IViewerPadChoicePort game, ViewerPadChoiceAsks choice, ViewerPad pad, ViewerPadWorld world) : IPadSlotsPort, IPadSlotGame
{
    // Points, fatigue and turn change without a revision that says so.
    private const double AskAgain = .25;

    private (object Session, long Revision, long Asked)? _stamp;
    private IReadOnlyList<PadSlot> _slots = [];
    private (int Place, object Token)? _own;

    public IReadOnlyList<PadSlot> Slots
    {
        get
        {
            if (scene.Session is not { } session || !client.SlotsWork) { _stamp = null; return _slots = []; }
            var stamp = (ObjectMark.Of(session), session.Version.Revision, (long)(pad.ControllerNow / AskAgain));
            if (_stamp == stamp) return _slots;
            _stamp = stamp;
            var bar = session.QueryHotkeys();
            return _slots = [.. bar.Entries.Select((entry, place) => PadSlots.Of(entry, session.QueryHotkeyCount(place), true, this)), .. bar.Recent.Select(entry => PadSlots.Of(entry, null, false, this))];
        }
    }

    /// <summary>A slot was laid anew in this moment.</summary>
    internal void ReadAgain() => _stamp = null;

    public bool NearShown => pad.Controllers.Settings.Preferences.NearSlots == PadNearSlots.Always
        || scene.Session is { } session && (session.QueryCombatRound() is not null || session.QueryCombatMode(SessionCombatant.Hero));

    public int? Own => _own is { } own && choice.Open() is { } open && own.Token.Equals(open.Token) ? own.Place : null;
    public bool HasNames => world.HasNear;
    public GlyphFamily Family => world.Family;
    public double Measure(string text, double size, bool heavy) => world.Measure(text, size, heavy);
    public void Tell(string text) => pad.Tell(text);
    public void OpenNames() => world.OpenNames();

    /// <summary>No choice of a target is open any more.</summary>
    public void ChoiceClosed() => _own = null;

    public void Use(int place)
    {
        if (scene.Session is not { } session || place >= Slots.Count) return;
        _stamp = null; // the reason must be that of this moment
        var (slot, before, bar, was) = (Slots[place], pad.LastPosted, session.QueryHotkeys(), choice.Open());
        var entry = place < PadSlots.All ? bar.Entries[place] : bar.Recent[place - PadSlots.All];
        var uses = PadSlots.Uses(entry, this); // asked first: the last one of its kind is gone afterwards
        var came = client.PressSlot(place);
        _stamp = null;
        if (came is not null && choice.Open() is { } open && Opened(entry, was, open)) { _own = (place, open.Token); return; }
        // What the game told by itself is not told twice, and a window that opened tells enough.
        if (game.AnyWindowOpen || !ReferenceEquals(before, pad.LastPosted)) return;
        var told = slot.Why?.Told ?? (entry.Kind switch
        {
            HotkeyKind.Item when uses => came,
            HotkeyKind.Skill when (SkillBarButton)entry.Index != SkillBarButton.Prowling => "Not possible now.",
            _ => null,
        });
        if (told is { Length: > 0 }) Tell(told);
    }

    // Prowling, a thing that is put on and a refused press leave the choice that was open: it stays with the slot that opened it.
    private bool Opened(HotkeyEntry entry, ViewerPadChoiceOpen? was, ViewerPadChoiceOpen open) => was is null || was.For != open.For || !was.Token.Equals(open.Token) || entry.Kind switch
    {
        HotkeyKind.Spell => open is { For: PadChoiceFor.Spell, Item: null } && open.Spell == entry.Index,
        HotkeyKind.Skill => open.For == (SkillBarButton)entry.Index switch { SkillBarButton.PickPocket => PadChoiceFor.Pocket, SkillBarButton.DisarmTraps => PadChoiceFor.Trap, _ => null as PadChoiceFor? },
        // The game takes another one of its kind first. A staff that is worn already opens nothing: the choice for its spell stays with the slot of the spell.
        HotkeyKind.Item => open.For != PadChoiceFor.Spell && open.Item is { } item && (item == entry.Item || item == scene.Session?.QueryHotkeySameKind(entry.Item!)),
        _ => false,
    };

    public (bool Dead, bool Unconscious) HeroDown => client.HeroDown;
    public bool AnotherHasTheTurn => game.AnotherHasTheTurn;
    public bool HasPoints(int cost) => scene.Session?.QueryActionPointCheck(SessionCombatant.Hero, cost) != false;
    public string SpellName(int spell) => game.SpellName(spell);
    public int? SpellCost(int spell) => client.SpellCost(spell);
    public bool TooDear(int spell) => game.Caster?.ForecastCast(spell, null, SpellLocation.None) is { Outcome: SpellCastAttemptOutcome.CannotAfford };
    public string ItemName(string item) => game.ItemAim.NameOf(item);
    public HotkeyItemAction? ItemAction(string item) => client.PlanOf(item)?.Action;
    public string SkillName(SkillBarButton skill) => client.SkillName((int)skill);
    public bool Prowls => scene.Session?.IsConcealed(SessionCombatant.Hero) == true;
}
