using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The client's side of the bar of the maintained spells: what ViewerMaintainBar asks back, and the old names, which only pass on to it. New code goes into that class.
public partial class TerrainViewerApp : IMaintainBarPort
{
    AreaGameBarPanel? IMaintainBarPort.GameBar => _gameBarPanel;
    (int, int) IMaintainBarPort.BarArtRead => (_gameBarContent?.Art.Count ?? 0, _hotkeyBarArt.Count);
    Texture2D[]? IMaintainBarPort.Art(int number) => Art(number);
    SessionSpellCaster? IMaintainBarPort.SpellCasterNow() => SpellCasterNow();
    bool IMaintainBarPort.ConversationOpen => ConversationOpen;
    bool IMaintainBarPort.AnotherHasTheTurn => AnotherHasTheTurn;
    void IMaintainBarPort.PlayBarSound(int id, string what) => PlayBarSound(id, what);
    void IMaintainBarPort.DescribeSpell(int spell) => DescribeHotkey(_areaSession!, new HotkeyEntry(HotkeyKind.Spell, Index: spell), dragged: false);
    void IMaintainBarPort.HotkeyDescriptionLeft() => HotkeyDescriptionLeft();
    IEnumerable<(AreaObjectKey, string)> IMaintainBarPort.OwnBodies => _groundOnly.Select(body => (body.Key, body.Value.Entity));
    AreaObjectRecord? IMaintainBarPort.CastRow(string id) => _spellCastMap?.Row(id);
    void IMaintainBarPort.FlushSpellLog(string? lead) => FlushSpellLog(lead);
    void IMaintainBarPort.RefreshAreaStatus() => RefreshAreaStatus();

    private protected AreaMaintainBarView? _maintainBarView => _maintainBar.View;
    private protected AreaMaintainMark _maintainMark => _maintainBar.Mark;
    private protected int _maintainStopsForSelfTest => _maintainBar.StopsForSelfTest;
}
