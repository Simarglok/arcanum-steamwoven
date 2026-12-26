using Arcanum.Data.Written;
using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The reading window's documents of the looks and of the kit check: the longest of the installed module for each of the six papers, and the script-given pictures of <paramref name="pictures"/> (each by its art number).</summary>
    private IReadOnlyList<(string Name, WrittenDocument Document)> ReadingLookDocuments(params (string Name, int Art)[] pictures)
    {
        var (session, texts, prototypes) = (_areaSession!, _readingData!.Data!.Texts, _readingData.Data.Prototypes);
        static bool Shown(WrittenDocument? document) => document is { Readable: true, Body.Count: > 0 };
        static int Length(WrittenDocument? document) => document!.Body.Sum(message => message.Text.Length);
        // Lines 0 to 9 of the newspaper file are the masthead's; a clean article has its headline, its text and no markup left.
        WrittenDocument? Paper(int prototype) => Enumerable.Range(10, 2990).Select(line => session.QueryWrittenDocument(new((int)WrittenSubtype.Newspaper, line) { Prototype = prototype }, texts))
            .Where(document => Shown(document) && document!.StartLine % 10 == 0 && document.Body.Count >= 2 && !document.Body.Any(message => message.Text.Contains('['))).OrderByDescending(Length).FirstOrDefault();
        WrittenDocument? Item(WrittenSubtype subtype) => prototypes.Values.Where(fact => fact.Subtype == (int)subtype)
            .Select(fact => session.QueryWrittenDocument(fact with { Prototype = 0 }, texts)).Where(Shown).OrderByDescending(Length).FirstOrDefault();
        var documents = new (string Name, WrittenDocument? Document)[]
        {
            ("book", Item(WrittenSubtype.Book)), ("newspaper", Paper(0)), ("note", Item(WrittenSubtype.Note)), ("telegram", Item(WrittenSubtype.Telegram)),
            ("plaque", Enumerable.Range(0, 4000).Select(line => session.QueryWrittenDocument(new((int)WrittenSubtype.Plaque, line), texts)).FirstOrDefault(Shown)),
            ("vendnews", Paper(WrittenTexts.NewspaperAlternatePrototype)), .. pictures.Select(picture => (picture.Name, session.QueryWrittenDocument(new((int)WrittenSubtype.Picture, picture.Art), texts))),
        };
        return [.. documents.Where(entry => entry.Document is not null).Select(entry => (entry.Name, entry.Document!))];
    }

    /// <summary>The pictures the game opens, each with a sheet in the kit: every sheet of the table that is not one of the window's own papers.</summary>
    private static (string Name, int Art)[] SheetedPictures => [.. SteamwovenKitTable.ReadingSheets.Keys.Except(AreaReadingArtLayout.BackgroundArts).Order().Select(art => ($"picture{art}", art))];

    /// <summary>A picture nothing in the game opens and the kit has no sheet of.</summary>
    private const int UnsheetedPictureArt = 627;

    private async Task WaitReadingDataAsync(Func<int, Task> frames, Action<bool, string> require)
    {
        for (long until = 0; _readingData is null && SmokeWaiting(ref until);) { AdoptReadingData(); await frames(1); }
        require(_areaSession is not null && _readingData?.Data is not null, "the reading window's check needs a session and the module's written texts");
    }

    /// <summary>ARC-UI-3034: the variant "reading" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS): the whole reading window with each of its six papers and the nine script-given pictures at each size of ARC_STEAMWOVEN_SIZES, in the looks of
    /// <see cref="CaptureBigButtonStatesAsync"/> (over the kit the run was given, and the original), with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE. The crop of each picture is the lens.</summary>
    private async Task CaptureReadingLooksAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        require(BigButtonsOn, "the variant reading needs ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE");
        await WaitReadingDataAsync(frames, require);
        var hudWasShown = _hud?.Visible ?? false;
        if (_hud is not null) _hud.Visible = false;
        try
        {
            var documents = ReadingLookDocuments(SheetedPictures);
            require(documents.Count == 15, "the module has a document of each of the six papers and the nine pictures (got " + string.Join(", ", documents.Select(entry => entry.Name)) + ")");
            foreach (var size in SteamwovenSizes())
            {
                window.ContentScaleSize = size;
                await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                panel.Relayout();
                foreach (var (name, document) in documents)
                {
                    OpenReading(document, "looks", replaceWindows: true);
                    await frames(6);
                    require(ReadingOpen && _readingPanel?._artView is { ArtSet: true, Visible: true }, $"the {name} opened in the original's look at {size}");
                    var view = _readingPanel!._artView;
                    var lens = AreaReadingArtLayout.Lens;
                    var target = new BigButtonTarget("reading", name, AreaReadingArtLayout.LensArt, new Rect2(lens.X, lens.Y, lens.Side, lens.Side),
                        point => view.GetGlobalTransformWithCanvas() * point, _ => { }, (_, _) => { }, view.QueueRedraw) { Looks = ["after", "original"] };
                    await CaptureBigButtonStatesAsync($"kit-{size.X}x{size.Y}", size, panel, target, frames, require, ["idle"], whole: true);
                    CloseReadingByPlayer();
                    await frames(2);
                }
            }
        }
        finally
        {
            if (ReadingOpen) EndReading();
            if (_hud is not null) _hud.Visible = hudWasShown;
        }
    }

    /// <summary>
    /// ARC-UI-3034 (AC2): the reading window over the synthetic kit: with the side bar, the desk and the paper of the document in the set the window draws none of its own two background arts and holds that one paper; with any of the three missing
    /// (<paramref name="lacking"/>) that document's window is its own art whole, and so is a script-given picture without a sheet (art 627) with a complete set.
    /// </summary>
    private async Task CheckKitReadingAsync(AreaGameBarPanel panel, SteamwovenHudPlan plan, string tag, Func<int, Task> frames, Action<bool, string> require, string? lacking = null)
    {
        await WaitReadingDataAsync(frames, require);
        var zone = SteamwovenWindowZone.ZoneOf(plan);
        var documents = ReadingLookDocuments(("picture", 626), ("unsheeted", UnsheetedPictureArt));
        require(new[] { "book", "picture", "unsheeted" }.All(name => documents.Any(entry => entry.Name == name)), $"[{tag}] the module has a book and the two pictures");
        foreach (var (name, document) in documents)
        {
            if (ReadingOpen) EndReading();
            await frames(3);
            OpenReading(document, "kit", replaceWindows: true);
            await frames(6);
            require(ReadingOpen && _readingPanel?._artView is { ArtSet: true, Visible: true }, $"[{tag}] the {name} opens in the original's look");
            var view = _readingPanel!._artView;
            var art = document.BackgroundArt;
            var paper = SteamwovenKitTable.ReadingSheets.GetValueOrDefault(art)?.Part;
            var kitHere = paper is not null && lacking is not ("backdrop.writensidebar" or "backdrop.readingdesk") && lacking != paper;
            var state = kitHere ? "over the kit's side bar, desk and paper" : "its own art whole";
            require(AreaGameBarPanel.KitBackgroundWindow == (kitHere ? SteamwovenKitWindow.Reading : null) && panel.KitForSelfTest().Background.Count == (kitHere ? 2 : 0), $"[{tag}] the {name} without {lacking ?? "nothing"} is {state} (window {AreaGameBarPanel.KitBackgroundWindow})");
            require(view._kitSheet.Shown == kitHere && AreaKitSheetsProbes.ShownForSelfTest().SequenceEqual(kitHere ? [art] : []), $"[{tag}] the {name}'s kit papers are {(kitHere ? "its one" : "none")} (got {string.Join(",", AreaKitSheetsProbes.ShownForSelfTest())})");
            require(view._ownArts.SequenceEqual(kitHere ? [] : [AreaReadingArtLayout.FrameArt, art]), $"[{tag}] the {name} is {state}: its own arts drawn are {string.Join(",", view._ownArts)}");
            require(AreaLensPlace.Surface == (kitHere ? AreaKitLens.CornerOf(SteamwovenKitWindow.Reading) : null), $"[{tag}] the {name}'s lens stands at {(kitHere ? "the surface's" : "its own")} place (got {AreaLensPlace.Surface})");
            RequireOneLensRing(tag, "reading " + name, kitHere, require);
            using (var shot = GetViewport().GetTexture().GetImage())
            {
                var ratio = new Vector2(shot.GetWidth(), shot.GetHeight()) / GetViewport().GetVisibleRect().Size;
                int side = 0, sheet = 0, total = 0;
                for (var y = zone.Y + 6; y < zone.Bottom - 6; y += 6)
                    for (var x = zone.X + 6; x < zone.Right - 6; x += 6)
                    {
                        var pixel = shot.GetPixel(Math.Clamp((int)(x * ratio.X), 0, shot.GetWidth() - 1), Math.Clamp((int)(y * ratio.Y), 0, shot.GetHeight() - 1));
                        total++;
                        if (Near(pixel, KitReadSide)) side++;
                        if (Near(pixel, KitReadPaper)) sheet++;
                    }
                var (sideShare, sheetShare) = ((double)side / total, (double)sheet / total);
                // The synthetic paper is opaque over the whole right part, so the desk shows nowhere.
                require(KitLookCapture || (kitHere ? sideShare > 0.05 && sheetShare > 0.3 : sideShare < 0.005 && sheetShare < 0.005), $"[{tag}] the {name}'s pixels are {(kitHere ? "" : "not ")}the kit's side bar and paper (shares {sideShare:F3}, {sheetShare:F3})");
            }
            if (name is "book" or "picture") await CaptureHudAsync($"steamwoven-{tag}-reading-{name}-{(kitHere ? "kit" : "own")}{(lacking is null ? "" : "-without-" + lacking)}", frames);
            CloseReadingByPlayer();
            await frames(4);
            require(!ReadingOpen && AreaGameBarPanel.KitBackgroundWindow is null && AreaKitSheetsProbes.ShownForSelfTest().Count == 0 && view._kitSheet.Texture is null
                && !SteamwovenKitStoreProbes.ResidentForSelfTest().Any(path => System.IO.Path.GetFileName(path).StartsWith("sheet.", StringComparison.Ordinal)), $"[{tag}] the {name} closed leaves no kit part of its window");
        }
    }
}
