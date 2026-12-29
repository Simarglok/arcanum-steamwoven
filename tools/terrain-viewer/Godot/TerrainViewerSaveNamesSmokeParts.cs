using Arcanum.Presentation;
using Arcanum.Session;
using Godot;

namespace Arcanum.TerrainViewer;

// Names of saves with letters the original's font does not have, in the rows and the questions of the save window (ARC-UI-6678).
public partial class ViewerToolsApp
{
    private static readonly string[] SaveNamesForSmoke = ["Tarant, the northern gate 12", "Tarant мост", "Перед походом в Тарант", "Ёжик, Щука и «Цеппелин» – 7", "Γειά σου"];
    private const string TypedSaveNameForSmoke = "Мост у Shrouded Hills";

    /// <summary>With HD off and, in a run with ARC_SAVE_HD_VERIFY=1, with HD on: a row whose letters the original's font has does not change by a pixel, every other one shows its letters, and both questions
    /// hold the whole name. ARC_SAVE_NAMES_CAPTURE=PREFIX saves the windows, "before" being the names without the letters, as they were drawn.</summary>
    private async Task SaveNamesBeyondTheFontForSmoke(Action<bool, string> require)
    {
        var art = _saveListPanel!._art;
        await SaveNamesLookForSmoke("off", require);
        if (HdVerifyOn("ARC_SAVE_HD_VERIFY"))
            await HdInterfaceForSmoke("save names", () => (art.ScreenPointForSelfTest(0, 0), art.ScreenPointForSelfTest(800, 600)), async _ =>
            {
                EnsureHdTextFont();
                await SaveNamesLookForSmoke("on", require);
            }, require);
        _saveListPanel!.Render(_saveList!, null);
        await HdSmokeFrames(2);
    }

    private async Task SaveNamesLookForSmoke(string hd, Action<bool, string> require)
    {
        var panel = _saveListPanel!;
        var shown = _saveList!.SelectedEntry!;
        var prefix = System.Environment.GetEnvironmentVariable("ARC_SAVE_NAMES_CAPTURE");
        static string Without(string name) => new([.. name.Where(letter => letter <= 255)]);

        AreaSaveList List(Func<string, string> name) =>
            new(AreaSaveListMode.Save, [.. SaveNamesForSmoke.Select((text, index) => shown with { Name = $"slot{index:0000}", Summary = shown.Summary! with { Description = name(text) } })])
            { Description = name(TypedSaveNameForSmoke) };

        async Task<Image> Shot(AreaSaveList list, string name)
        {
            panel.Render(list, null);
            await HdSmokeFrames(3);
            var image = GetViewport().GetTexture().GetImage();
            if (prefix is { Length: > 0 }) require(image.SavePng($"{prefix}-hd-{hd}-{name}.png") == Error.Ok, "the capture of the names is saved: " + name);
            return image;
        }

        var (named, plain) = (List(text => text), List(Without));
        named.Select(0); plain.Select(0);
        using var before = await Shot(plain, "before");
        using var after = await Shot(named, "after");
        var transform = GetViewport().GetFinalTransform();
        for (var slot = 0; slot <= SaveNamesForSmoke.Length; slot++)
        {
            var name = slot == 0 ? TypedSaveNameForSmoke : SaveNamesForSmoke[slot - 1];
            var (x, y, width, height) = AreaSaveListArtLayout.Row(slot);
            var (from, to) = (transform * panel._art.ScreenPointForSelfTest(x, y), transform * panel._art.ScreenPointForSelfTest(x + width, y + height));
            var changed = 0;
            for (var py = (int)from.Y; py < Math.Min(after.GetHeight(), (int)to.Y); py++)
                for (var px = (int)from.X; px < Math.Min(after.GetWidth(), (int)to.X); px++)
                    if (before.GetPixel(px, py) != after.GetPixel(px, py)) changed++;
            // A letter is at least a few pixels of ink.
            var beyond = name.Count(letter => letter > 255);
            require(beyond == 0 ? changed == 0 : changed >= beyond * 4, $"hd {hd}: the row \"{name}\" with {beyond} letters past the font changed {changed} pixels");
            GD.Print($"ARC-UI-6678 save names hd={hd} row={slot} beyond={beyond} changed={changed}");
        }
        foreach (var deletes in new[] { false, true })
        {
            named.Select(3);
            if (deletes) named.RequestDelete(); else named.Confirm();
            using var question = await Shot(named, deletes ? "delete" : "overwrite");
            // The box keeps the text it laid out: a letter without a glyph is not in it.
            var asked = string.Concat(panel._dialog._lines.Select(AreaArtGlyphs.TextOf));
            require(panel._dialog.Visible && asked.Contains("Перед", StringComparison.Ordinal) && asked.Contains("Тарант", StringComparison.Ordinal), $"hd {hd}: the question names the save: {asked}");
            named.Cancel();
        }
        GD.Print($"ARC-UI-6678 native-smoke save names PASS hd={hd}");
    }
}
