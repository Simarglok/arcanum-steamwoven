using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The client's side of the bar's counters: what ViewerBarCounters asks back, and the old names, which only pass on to it. New code goes into that class.
public partial class TerrainViewerApp : IBarCountersPort
{
    AreaGameBarPanel? IBarCountersPort.GameBarPanel => _gameBarPanel;
    AreaArtFontFace? IBarCountersPort.BarFont() => TextFonts()?.Bar;
    string? IBarCountersPort.Mode8Item => _weaponBarShown is { Open: true } ? _itemPaneItem : null;
    object? IBarCountersPort.BarArtMark => _hotkeyBarArt;
    object? IBarCountersPort.BarterDataMark() { AdoptBarterData(); return _barterData?.Data; }
    Texture2D[]? IBarCountersPort.Art(int number) => Art(number);
    int IBarCountersPort.WieldedPrototypeManaStore(GameSessionOwner session) => HeroWeaponPrototype(session, null) is { } prototype ? CombatPrototype(prototype)?.Item?.ManaStore ?? 0 : 0;
    SessionSpellCaster? IBarCountersPort.SpellCasterNow() => SpellCasterNow();

    private protected AreaBarCounterView? _barCountersView => _barCounters.StripView;
    private protected bool _barCountersOffForSelfTest { get => _barCounters.StripOffForSelfTest; set => _barCounters.StripOffForSelfTest = value; }
    private protected AreaFateCounterView? _fateCounterView => _barCounters.FateView;
    private protected bool _fateCounterOffForSelfTest { get => _barCounters.FateOffForSelfTest; set => _barCounters.FateOffForSelfTest = value; }
    private protected int WieldedManaStore(GameSessionOwner session, SessionWornItem weapon) => _barCounters.WieldedManaStore(session, weapon);
}
