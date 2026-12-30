using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-2306: the original's map note entry (bottom strip bar mode 6, ledger BM0, BM4; exe 0x564030, 0x564070, 0x5640C0, 0x564000, 0x5672A0, 0x5672D0, 0x567320, text
// entry 0x566F00). The quill of the world map window (Steamwoven rules: the retail executable has no way to enter its state, WM126) starts a note; the text is typed on
// the strip: art 200, the 50-character entry, Done (Enter), Clear, Cancel and the radio group of the marker. The bars stay up while the map is open, as the window lies
// between the strips in the original's screen. Escape leaves the entry (the menu does not open over it).
public partial class TerrainViewerApp
{
    private protected readonly MapNoteEntry _mapNote = new();
    private protected AreaMapNoteEntryView? _mapNoteView;
    private (object? Art, object? Font)? _mapNoteShown;
    private int _mapNoteShownRevision = -1;

    /// <summary>The window's questions to the host (set once with the panel): whether the strip can run the entry now, whether the rules give a quill, and the radio group's marker.</summary>
    private void BindMapNoteEntry(AreaWorldMapPanel panel)
    {
        panel.NoteEntryAvailable = () => WorldMapOpen && _gameBarPanel is { Visible: true } && MapNoteReady();
        panel.QuillInReach = () => _areaSession is { Rules.Interface.MapQuillUnreachable: false };
        panel.NoteMarkerType = () => _mapNote.Marker;
    }

    // The entry can run when the strip's art and the marker font read (the bars themselves are up while the map is open).
    private bool MapNoteReady() => _worldMapArtLook?.Font is not null && Art(MapNoteEntry.BackgroundArt) is { Length: > 0 };

    /// <summary>Per frame while the bars show: the entry over the strip while the map window's quill has a note open; the entry follows the window's (opened by a press on
    /// the map, closed by the accept, Escape, a right press or the window going away).</summary>
    private protected void SyncMapNoteEntry()
    {
        if (_gameBarPanel is null) return;
        if (_mapNoteView is null)
        {
            _mapNoteView = new AreaMapNoteEntryView { Visible = false };
            _gameBarPanel.AddPart(AreaBarStrip.Bottom, _mapNoteView);
            _mapNoteView.ButtonPressed += _ => PlayBarSound(AreaGameBarLayout.PressSound, "note entry button");
            _mapNoteView.ButtonReleased += MapNoteButtonReleased;
            _mapNoteView.MarkerPressed += _ => PlayBarSound(AreaGameBarLayout.PressSound, "note entry marker");
            _mapNoteView.MarkerReleased += MapNoteMarkerReleased;
        }
        var panel = _worldMapPanel;
        var ready = MapNoteReady();
        var wanted = WorldMapOpen && panel is { EditingNote: true };
        if (wanted && !ready) { panel!.CancelNoteEdit(); wanted = false; }
        if (wanted && !_mapNote.IsOpen) OpenMapNote();
        else if (!wanted && _mapNote.IsOpen) { _mapNote.Close(); GD.Print("ARC-UI-2306 note entry closed"); }
        var shown = _mapNote.IsOpen;
        if (_mapNoteView.Visible != shown) _mapNoteView.Visible = shown;
        if (!shown) return;
        var font = _worldMapArtLook!.Font;
        var stamp = ((object?)_hotkeyBarArt, (object?)font);
        if (_mapNoteShown != stamp)
        {
            _mapNoteShown = stamp;
            _mapNoteView.Bind(new(First(Art(MapNoteEntry.BackgroundArt)), [.. MapNoteEntry.Buttons.Select(b => Art(b.Art))], [.. MapNoteEntry.Markers.Select(m => Art(m.Art))], font));
            _mapNoteShownRevision = -1;
        }
        if (_mapNoteShownRevision != _mapNote.Revision)
        {
            _mapNoteShownRevision = _mapNote.Revision;
            _mapNoteView.SetState(_mapNote.Text, _mapNote.Marker);
            panel!.SetNoteText(_mapNote.Text);
        }
    }

    private protected void OpenMapNote()
    {
        _mapNote.Open(_worldMapPanel!.NoteEntryOpenedText);
        GD.Print($"ARC-UI-2306 note entry opened text=\"{_mapNote.Text}\" marker={_mapNote.Marker}");
    }

    /// <summary>The bars went away (the menu, a window): the entry ends as Escape does, and its pane goes.</summary>
    private void HideMapNoteEntry()
    {
        if (_worldMapPanel is { EditingNote: true }) _worldMapPanel.CancelNoteEdit();
        if (_mapNote.Close()) GD.Print("ARC-UI-2306 note entry closed: the bars went away");
        if (_mapNoteView is not null) _mapNoteView.Visible = false;
    }

    /// <summary>A key while the window's note entry is open: Enter accepts (0x5640C0), Escape leaves, the rest is the entry's (0x566F00). The entry owns every key; true always.</summary>
    private bool HandleMapNoteKey(InputEventKey key)
    {
        var panel = _worldMapPanel!;
        var code = key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;
        if (!key.Pressed) return true;
        if (!_mapNote.IsOpen) OpenMapNote();
        if (code is Key.Enter or Key.KpEnter) { if (!key.Echo) EndMapNote(true); return true; }
        if (code == Key.Escape) { if (!key.Echo) EndMapNote(false); return true; }
        AreaStripEntryKeys.Edit(key, _mapNote.Type, _mapNote.Press);
        panel.SetNoteText(_mapNote.Text);
        return true;
    }

    /// <summary>Enter or the Done button (0x567320 → 0x5640C0): the typed text goes to the note list, the entry ends. Escape: it ends without that.</summary>
    private protected void EndMapNote(bool accept)
    {
        var panel = _worldMapPanel!;
        panel.SetNoteText(_mapNote.Text);
        if (accept) panel.AcceptNoteEdit(); else panel.CancelNoteEdit();
        GD.Print($"ARC-UI-2306 note entry {(accept ? "accepted" : "left")} text=\"{_mapNote.Text}\"");
        _mapNote.Close();
    }

    private protected void MapNoteButtonReleased(MapNoteAction action, bool over)
    {
        if (!over || !_mapNote.IsOpen || _worldMapPanel is not { EditingNote: true }) return;
        PlayBarSound(AreaGameBarLayout.ReleaseSound, "note entry button");
        if (AnotherHasTheTurn) return; // GB12
        GD.Print($"ARC-UI-2306 note entry button={action}");
        if (action == MapNoteAction.Done) { EndMapNote(true); return; }
        if (action == MapNoteAction.Clear) _mapNote.Clear(); else _mapNote.Cancel();
        _worldMapPanel.SetNoteText(_mapNote.Text);
    }

    private protected void MapNoteMarkerReleased(int type, bool over)
    {
        if (!over || !_mapNote.IsOpen) return;
        PlayBarSound(AreaGameBarLayout.ReleaseSound, "note entry marker");
        if (!AnotherHasTheTurn && _mapNote.Select(type)) GD.Print($"ARC-UI-2306 note entry marker={type}");
    }
}
