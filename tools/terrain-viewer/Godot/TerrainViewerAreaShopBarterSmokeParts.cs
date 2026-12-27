using Arcanum.Data.Traversal;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaShopBarter.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>ARC-UI-069: the menu smoke's shop part: the opening shop in the original's look (MW30): the strips and the art buttons, the
    /// barter window's original look docked at the screen's (0, 41) with the merchant's wares in its grid, no round view (IW33); the pointer
    /// over Back lights it, and with <paramref name="back"/> a click on it (pressed and released over itself) goes back to the editor. The
    /// stage runs on the game's data, so the art is required (without it the shop's diagnostic window is the self-test's).
    /// ARC_AREA_SHOP_CAPTURE saves an in-app readback of the window to the caller's ignored path (and the same window with a ware's item window as PATH-item.png, ARC-UI-3230).</summary>
    private async Task ShopArtForSmoke(Action<bool, string> require, bool back)
    {
        async Task Frames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
        }
        var panel = _mainMenuPanel!;
        var art = panel._shopArt;
        require(panel.ShopArtMode && !panel.PanelVisibleForSelfTest() && _barterPanel is { ArtMode: true, Docked: true, RoundViewShown: false }
            && _barterPanel.ArtView is { LootGrid.Count: > 0, Holder: not null },
            $"the shop shows its art with the barter window's original look: {_premadeArtContent?.Detail} wares={_barterPanel?.ArtView?.LootGrid.Count}");
        await Frames(2);
        var corner = _barterPanel!._area.GetGlobalRect().Position;
        var (wx, wy, _, _) = AreaShopArtLayout.Window;
        var expected = art.ScreenPointForSelfTest(wx, wy);
        require(corner.DistanceTo(expected) < 1, $"the barter window stands at the screen's (0, 41): {corner} (expected {expected})");
        // ARC-UI-2924: in the column layout the shop stands in the fitted plate: its place, the black beside it, the strips' buttons and the barter window at the screen's (0, 41), per size.
        if (ColumnMenuSmokeOn())
            await TwoStripScreenColumnForSmoke("shop", () => (art.Position, art.Scale.X), () => _barterPanel!._area.GetGlobalRect().Position,
                () => art._hovered?.ToString(), ShopStripSpots(), require, Frames, KitShopView);
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_SHOP_CAPTURE") is { Length: > 0 } capture)
        {
            using var image = GetViewport().GetTexture().GetImage();
            require(image.SavePng(capture) == Error.Ok, "the capture saved to " + capture);
        }
        var (wares, hero) = (_barterPanel.ArtView!.LootGrid.Count, _barterPanel.ArtView.Grid.Count);
        // ARC-UI-2283: no two wares of the merchant's grid cover the same cell (the created wares were laid out as 1 x 1 cells and drew over each other).
        var cells = new HashSet<(int X, int Y)>();
        var overlapping = _barterPanel.ArtView.LootGrid.Where(item => AreaLootArtLayout.GridLocation(item.Location))
            .Count(item => !Enumerable.Range(0, item.Width * item.Height).Select(i => (item.Location % AreaLootArtLayout.Columns + i % item.Width, item.Location / AreaLootArtLayout.Columns + i / item.Width))
                .Select(cell => cells.Add(cell)).ToArray().All(added => added));
        require(overlapping == 0, $"the shop's wares do not overlap in the grid: {overlapping} of {wares} overlap");
        // ARC-UI-1806: the bet box of the docked window (the same hover as the dialog's window): a ware carried over it asks the gate (art 344 or 346 with its line), nothing is bet.
        var bet = await BarterGambleHoverSmokeAsync();
        require(bet.StartsWith("art ", StringComparison.Ordinal), "the docked window's bet box answers a carried ware: " + bet);
        // The line is the merchant's own, read from the generated NPC files through the shop's script content, not the window's fallback text.
        var betLine = bet.Contains("line '", StringComparison.Ordinal) ? bet[(bet.IndexOf("line '", StringComparison.Ordinal) + 6)..^1] : "";
        require(betLine.Length > 0 && !AreaBarter.IsBetFallback(betLine), $"the shop merchant's bet line is a generated NPC line: '{betLine}'");
        var gate = _barterPanel.ArtView!.LootGrid.FirstOrDefault() is { } first ? _barter!.CheckGamble(first.Entity).Gate.Refusal.ToString() : "no ware";
        var (_, bx, by) = AreaShopArtLayout.Button(AreaShopArtButton.Back);
        var over = art.ScreenPointForSelfTest(bx + 15, by + 15);
        // ARC-UI-3120: the editor's refusal is still the newest stored entry (the ring goes on across the two windows), so a hover is shown only 3 s after it (ML2).
        _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
        // ARC-UI-3156: a smoke window is a real window, and its engine can take the view's hover away at any frame (see BarSmokePointer). So the pointer comes onto Back from the
        // strip beside the buttons, and its motion, what it lights and writes, and the click's press and release have no frame between them.
        void Motion(Vector2 at) => GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        Motion(art.ScreenPointForSelfTest(AreaPremadeBrowserArtLayout.ScreenWidth / 2, 5));
        require(art._hovered is null, $"the strip beside the buttons lights none: {art._hovered}");
        Motion(over);
        require(art._hovered == AreaShopArtButton.Back && art.FrameForSelfTest(AreaShopArtButton.Accept) == 0,
            $"the pointer over Back lights it (and darkens the focus): hovered={art._hovered} back={art.FrameForSelfTest(AreaShopArtButton.Back)} accept={art.FrameForSelfTest(AreaShopArtButton.Accept)} at={over}");
        // ARC-UI-3120: entering Back writes its hint (MainMenu.mes 6999, a new line, 7002) to the bottom message window; the shop's window is the editor's.
        var (shopTitle, shopBody) = (_mainMenu!.Texts.Original(AreaMainMenuTexts.ButtonHintTitle), _mainMenu.Texts.Original(AreaShopArtLayout.BackHint));
        require(panel.MessageWindowShownForSelfTest && (shopTitle is null || shopBody is null || panel.MessageLog.Shown is { Kind: AreaMessageKind.Hover } shopHint && shopHint.Title == shopTitle + "\n" + shopBody
            && panel._messageView.IconForSelfTest() == AreaMessageLayout.Icon(AreaMessageKind.Hover)),
            $"the pointer on Back writes its hint to the bottom message window: '{panel.MessageLog.Shown?.Title}' (expected '{shopTitle}' + '{shopBody}')");
        // ARC-UI-3230 (MW32 F1): the pointer resting on a ware writes the item window (its type icon and name) to the same window; leaving it clears nothing (0x573850 has no clear).
        if (_barterPanel.ArtView.LootGrid.FirstOrDefault() is { } ware)
        {
            BarterPointerStill(ware.Entity);
            require(panel.MessageLog.Shown is { Kind: AreaMessageKind.Item } itemWindow && itemWindow.Title.Length > 0,
                $"the pointer on a ware writes the item window to the bottom message window: {panel.MessageLog.Shown?.Kind} '{panel.MessageLog.Shown?.Title}'");
            require(_barterText.Quote is { Length: > 0 } spoken && !spoken.StartsWith("Buy ", StringComparison.Ordinal) && !spoken.Contains("%d", StringComparison.Ordinal),
                $"the merchant quotes the ware in its own words: '{_barterText.Quote}'");
            await Frames(2);
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_SHOP_CAPTURE") is { Length: > 0 } itemCapture)
            {
                using var image = GetViewport().GetTexture().GetImage();
                require(image.SavePng(System.IO.Path.ChangeExtension(itemCapture, null) + "-item.png") == Error.Ok, "the item hover capture saved next to " + itemCapture);
            }
            var shownItem = panel.MessageLog.Shown;
            BarterPointerStill(null);
            require(ReferenceEquals(panel.MessageLog.Shown, shownItem) && _barterText.Quote == "", $"leaving the ware leaves its item window in place and clears the quote: '{_barterText.Quote}'");
        }
        if (back)
            foreach (var pressed in new[] { true, false })
                GetViewport().PushInput(new InputEventMouseButton
                {
                    ButtonIndex = MouseButton.Left, Pressed = pressed, Position = over, GlobalPosition = over, ButtonMask = pressed ? MouseButtonMask.Left : 0,
                });
        await Frames(1);
        GD.Print("ARC-UI-069 native-smoke shop art PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            Corner = $"{corner.X},{corner.Y}", Wares = wares, Hero = hero, Bet = bet, Gate = gate, Back = back }));
    }
}
