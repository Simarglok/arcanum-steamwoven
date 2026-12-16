using Arcanum.TerrainViewer.Core;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerMapNoteEntry.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal AreaMapNoteEntryView? MapNoteViewForSelfTest => _mapNoteView is { Visible: true } ? _mapNoteView : null;

    /// <summary>The smoke's typing: the open entry gets <paramref name="text"/> in place of its own, as the keys would type it.</summary>
    internal void TypeMapNoteForSelfTest(string text)
    {
        if (!_mapNote.IsOpen) OpenMapNote();
        _mapNote.Clear();
        foreach (var c in text) _mapNote.Type(c);
        _worldMapPanel!.SetNoteText(_mapNote.Text);
    }
}
