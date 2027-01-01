using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the counters of the interface bar ask the client. An answer is asked anew each time and never kept.</summary>
internal interface IBarCountersPort
{
    AreaGameBarPanel? GameBarPanel { get; }
    /// <summary>The font of the bar's numbers; null without the game's own text art.</summary>
    AreaArtFontFace? BarFont();
    /// <summary>The item whose spells the weapon pane shows while bar mode 8 is open.</summary>
    string? Mode8Item { get; }
    /// <summary>The loaded art of the bar, as a mark of what is drawn with it.</summary>
    object? BarArtMark { get; }
    /// <summary>The prototypes' data, taken over when its read has ended; a mark of what the mana store is read from.</summary>
    object? BarterDataMark();
    Texture2D[]? Art(int number);
    /// <summary>The mana store the prototype of the hero's wielded weapon holds (field 92), 0 without one.</summary>
    int WieldedPrototypeManaStore(GameSessionOwner session);
    SessionSpellCaster? SpellCasterNow();
}

/// <summary>The counters of the interface bar: 3 and 4 of the bottom strip, and the fate points of the top one.</summary>
internal sealed class ViewerBarCounters(ViewerScene scene, IBarCountersPort client)
{
    private readonly ViewerScene _scene = scene;
    private readonly IBarCountersPort _client = client;

    // ARC-UI-2311: the bottom strip's counters 3 and 4 (ledger BC1–BC8). The original refreshes them (0x54B3C0) on every inventory change of the hero,
    // a wield on or off, a gold change, a spell payment, the mode-8 open and a load; here they follow the session's revision and the weapon pane's
    // state, which move on each of those. Counter 3: the wielded weapon's ammunition (the hero's first stack of its type) with its type's icon, else
    // the weapon's mana store (object field 92, the prototype's value: the session keeps no changing copy) with icon 469, else the hero's gold with icon
    // 474. Counter 4: only in bar mode 8, the item's spell charges (−1 unlimited, −2 unidentified).
    internal AreaBarCounterView? StripView { get; private set; }
    /// <summary>Hides the strip's counters, for the "before" capture only.</summary>
    internal bool StripOffForSelfTest { get; set; }
    private ((ObjectMark, long, string?, object?, object?, object?) Stamp, AreaBarCounterLook Look)? _shown;

    // ARC-UI-4193: the top bar's fate point counter (BarCounterRules.FateCounterText). The original rewrites it on the bar refresh and the load; here it follows the
    // session's revision, which moves on every fate point change, so a frame with the same stamp does nothing.
    internal AreaFateCounterView? FateView { get; private set; }
    internal bool FateOffForSelfTest { get; set; }
    private (ObjectMark, long, object?)? _fateStamp;

    /// <summary>Per frame while the bars show (after the weapon parts, whose mode it reads): the two counters of the strip.</summary>
    internal void SyncStrip()
    {
        if (_client.GameBarPanel is not { } panel) return;
        if (StripView is null)
        {
            StripView = new AreaBarCounterView { Visible = false };
            // Over the strip's other parts (the original draws the numbers into the bar window last).
            panel.AddPart(AreaBarStrip.Bottom, StripView);
        }
        if (_scene.Session is not { } session || StripOffForSelfTest)
        {
            _shown = null;
            if (StripView.Visible) StripView.Visible = false;
            return;
        }
        var barter = _client.BarterDataMark();
        var font = _client.BarFont();
        var mode8Item = _client.Mode8Item;
        var stamp = (ObjectMark.Of(session), session.Version.Revision, mode8Item, _client.BarArtMark, barter, (object?)font);
        if (_shown is { } known && known.Stamp.Equals(stamp))
        {
            if (!StripView.Visible) StripView.Visible = true;
            return;
        }
        var look = StripLook(session, mode8Item) with { Font = font };
        _shown = (stamp, look);
        StripView.Bind(look);
        StripView.Visible = true;
    }

    /// <summary>ARC-MAGIC-2371 (BC7, BC10): the wielded weapon's mana store, field 92: the session's copy once a payment drained it or a recharge restored it, else the weapon prototype's value.</summary>
    internal int WieldedManaStore(GameSessionOwner session, SessionWornItem weapon) =>
        session.QueryItemManaStore(weapon.Entity) ?? _client.WieldedPrototypeManaStore(session);

    /// <summary>What the original's counter refresh would write now (ledger BC1–BC5): counter 3 from the hero's wielded weapon, gold and ammunition, counter 4 from
    /// the mode-8 item's charges.</summary>
    private AreaBarCounterLook StripLook(GameSessionOwner session, string? modeItem)
    {
        var counter3 = HeroCounter3(session);
        string? counter4 = null;
        if (modeItem is not null && _client.SpellCasterNow()?.ItemPane(modeItem) is { } pane)
            counter4 = BarCounterRules.Text(BarCounterRules.Counter4(pane.Gauge.Kind != ItemSpellGaugeKind.Unknown,
                pane.Gauge.Kind == ItemSpellGaugeKind.Unlimited ? -1 : pane.Gauge.Charges), BarCounterRules.Counter4Digits);
        return new(counter3.Icon is { } icon ? _client.Art(icon) : null, BarCounterRules.Text(counter3.Value, BarCounterRules.Counter3Digits), counter4, IconArt: counter3.Icon);
    }

    internal BarCounter3 HeroCounter3(GameSessionOwner session)
    {
        var weapon = session.QueryEquipment().Worn.FirstOrDefault(worn => worn.Slot == EquipmentSlot.Weapon);
        var ammoType = weapon?.Item.Weapon?.AmmoType;
        var ammo = ammoType is { } type ? session.QueryHeroAmmo().Where(stack => stack.AmmoType == type).Select(stack => stack.Units).FirstOrDefault() : 0;
        var manaStore = ammoType is null && weapon is not null ? WieldedManaStore(session, weapon) : 0;
        return BarCounterRules.Counter3(session.QueryHero() is not null, ammoType, ammo, manaStore, session.QueryGold());
    }

    /// <summary>Per frame while the bars show: the fate counter ("00" at zero; hidden without a hero, where the original does not call its writer).</summary>
    internal void SyncFate()
    {
        if (_client.GameBarPanel is not { } panel) return;
        if (FateView is null)
        {
            FateView = new AreaFateCounterView { Visible = false };
            panel.AddPart(AreaBarStrip.Top, FateView);
        }
        if (_scene.Session is not { } session || session.QueryHeroFate() is not { } fate || FateOffForSelfTest)
        {
            _fateStamp = null;
            if (FateView.Visible) FateView.Visible = false;
            return;
        }
        var font = _client.BarFont();
        var stamp = (ObjectMark.Of(session), session.Version.Revision, (object?)font);
        if (_fateStamp is { } known && known.Equals(stamp))
        {
            if (!FateView.Visible) FateView.Visible = true;
            return;
        }
        _fateStamp = stamp;
        FateView.Bind(BarCounterRules.FateCounterText(fate.Points), font);
        FateView.Visible = true;
    }
}
