using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// More pictures of the variant "schematic" of the Steamwoven bar smoke, taken at each size: the whole schematic window with each record of ARC_STEAMWOVEN_SCHEM_RECORDS (art numbers), and the map note's pane with its Clear button and its three
    /// marker buttons in every state. Looks "after" (the kit the run was given) and "original" (HD off). (ARC-UI-5956)
    /// </summary>
    private async Task CaptureSchematicRecordsAsync(Vector2I size, AreaGameBarPanel panel, AreaSchematicWindowView view, AreaSchematicsView shown, Func<int, Task> frames, Action<bool, string> require)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_SCHEM_RECORDS") is not { Length: > 0 } list || _schematicData?.Data is not { } data) return;
        foreach (var art in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse))
        {
            var record = data.Catalog.Records.FirstOrDefault(candidate => candidate.Art == art);
            // A picture no record of the catalogue shows (art 534) stands on the page open now.
            var page = record is null ? shown with { RecordArt = art } : shown with
            {
                RecordArt = art, Name = AreaSchematics.CatalogText(data, record.NameText, AreaHoverIndex.TextProfile), Description = AreaSchematics.CatalogText(data, record.DescriptionText, AreaHoverIndex.TextProfile),
            };
            view.Render(page);
            await frames(4);
            var (x, y) = AreaSchematicWindowLayout.RecordArtAt;
            var (width, height) = SteamwovenKitTable.SchematicRecordUnits;
            await CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, panel, new("schematic", $"record{art}", art, new Rect2(x, y, width, height), point => view.GetGlobalTransformWithCanvas() * point, _ => { }, (_, _) => { },
                () => { view.Place(); view.QueueRedraw(); }) { Looks = ["after", "original"], Margin = 14 }, frames, require, ["idle"], whole: true);
        }
    }

    private async Task CaptureMapNoteLooksAsync(Vector2I size, AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        for (long until = 0; Art(MapNoteEntry.BackgroundArt) is null && SmokeWaiting(ref until);) await frames(1);
        Texture2D? One(int art) => Art(art) is { Length: > 0 } read ? read[0] : null;
        var fonts = TextFonts()!;
        var note = new AreaMapNoteEntryView();
        var root = panel._strips[AreaBarStrip.Bottom];
        panel.AddPart(AreaBarStrip.Bottom, note);
        try
        {
            void Bind(int marker)
            {
                note.Bind(new(One(MapNoteEntry.BackgroundArt), [.. MapNoteEntry.Buttons.Select(button => Art(button.Art))], [.. MapNoteEntry.Markers.Select(button => Art(button.Art))], fonts.Text));
                note.SetState("Old mine", marker);
            }
            var strip = new Rect2(0, 0, AreaGameBarLayout.ScreenWidth, AreaGameBarLayout.BottomHeight);
            Bind(0);
            await frames(3);
            BigButtonTarget Target(string name, int art, Rect2 units, int marker, Control? rect)
            {
                var (hover, held) = (false, false);
                void Pose() { if (rect is not null) PoseStripButton(rect, hover, held); }
                return new("note", name, art, units, point => root.GetGlobalTransformWithCanvas() * point, at => { hover = units.HasPoint(at); Pose(); }, (at, on) => { held = on; hover &= on; Pose(); }, () => Bind(marker)) { Looks = ["after", "original"], Margin = units == strip ? 0 : 6 };
            }
            await CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, panel, Target("pane", MapNoteEntry.BackgroundArt, strip, 1, null), frames, require, ["idle"]);
            foreach (var (name, index) in new[] { ("done", 0), ("clear", 1), ("cancel", 2) })
                await CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, panel, Target(name, MapNoteEntry.Buttons[index].Art, note._buttons[index].GetRect(), 1, note._buttons[index]), frames, require);
            // Another marker is the chosen one, so each stands at rest until it is pressed.
            for (var i = 0; i < MapNoteEntry.Markers.Count; i++)
                await CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, panel, Target($"marker{MapNoteEntry.Markers[i].Art}", MapNoteEntry.Markers[i].Art, note._markers[i].GetRect(), (i + 1) % MapNoteEntry.Markers.Count, note._markers[i]), frames, require);
        }
        finally { note.QueueFree(); await frames(2); }
    }
}
