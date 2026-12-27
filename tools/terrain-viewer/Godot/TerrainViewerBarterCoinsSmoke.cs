using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The coins step of the stage barter: coins released on the other side of the barter window, by the window's own releases.
public partial class ViewerToolsApp
{
    /// <summary>
    /// A right release on coins, then their drag onto the other grid (0x575360, 0x575200, ledger R6453). With a merchant the hero's coins go back and nothing is asked. With a companion each opens the quantity
    /// question: Cancel moves nothing, Accept moves the count shown; the companion's own coins then come back to the hero in the same two ways. A hero with fewer than five coins is given five first.
    /// </summary>
    private async Task<string> BarterCoinsStepAsync(GameSessionOwner session, AreaConversationHost talk, string entity, int index, bool companion)
    {
        const int Count = 2;
        const string Released = "(released)"; // stands until the app answers the release
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-6453 barter coins smoke: " + why); }
        if (companion && !session.QueryCompanion(entity).LedByPc && session.ForceJoinParty(session.Version, entity) is { Disposition: GameSessionDisposition.Rejected } join)
            return $"not driven (the speaker did not join: {join.Failure})";
        if (!companion && session.QueryCompanion(entity).LedByPc) return "not driven (the speaker already follows the hero)";
        if (session.QueryGold() < 5) Require(session.GiveGoldToHero(session.Version, 5).Disposition == GameSessionDisposition.Changed, "the hero got coins to give");
        QueueDialogBarter(talk, (entity, index));
        TakeDialogBarter();
        if (!BarterOpen || _barterPanel is not { ArtMode: true } panel || panel._area is not { BarterLook: true } grid) { if (BarterOpen) CloseBarterByPlayer(); return "not driven (the window did not open with the art)"; }
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Require(_barter!.Merchant.Follower == companion, "the window is the companion's only when the speaker follows the hero");
        // frames: a release reaches the app by a deferred call, within a few frames
        async Task Frames(Func<bool> done) { for (var frame = 0; frame < 8 && !done(); frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        static Vector2 Cell(float x, float y) => new(x + AreaBarterArtLayout.CellPixels / 2f, y + AreaBarterArtLayout.CellPixels / 2f);
        int Lying() => session.QueryNpcGold(entity) ?? 0;
        Vector2 Coins(bool partner)
        {
            var view = panel.ArtView!;
            if (partner)
            {
                var pile = view.LootGrid.FirstOrDefault(item => item.Kind.Type == SessionItemType.Gold);
                Require(pile is not null, "the companion's coins lie on its grid");
                var row = pile!.Location / AreaBarterArtLayout.Columns;
                grid.ScrollLoot(row - grid.LootScroll);
                return Cell(AreaBarterArtLayout.GridX + pile.Location % AreaBarterArtLayout.Columns * AreaBarterArtLayout.CellPixels, AreaBarterArtLayout.GridY + (row - grid.LootScroll) * AreaBarterArtLayout.CellPixels);
            }
            var own = view.Grid.FirstOrDefault(item => item.Entity == SessionHeroGrid.GoldEntity);
            Require(own is not null, "the hero's coins lie on its grid");
            return AreaInventoryGridArea.CellCentre(own!.Slot);
        }
        void Drag(bool partner)
        {
            grid.PressAt(Coins(partner));
            Require(grid.Held is { } held && held.Partner == partner, "a press on the coins holds them");
            grid.ReleaseAt(partner ? AreaInventoryGridArea.CellCentre(0) : Cell(AreaBarterArtLayout.GridX, AreaBarterArtLayout.GridY));
        }
        await BarterCoinsCaptureAsync($"{(companion ? "companion" : "merchant")}-open");
        foreach (var partner in companion ? new[] { false, true } : [false])
            foreach (var (name, release) in new (string, Action)[] { ("right release", () => grid.RightReleaseAt(Coins(partner))), ("drag", () => Drag(partner)) })
                foreach (var accept in companion ? new[] { false, true } : [false])
                {
                    var (gold, lying, whose) = (session.QueryGold(), Lying(), partner ? "companion's" : "hero's");
                    _barterText.Note(Released);
                    release();
                    await Frames(() => panel.Asking || _barterText.Message != Released);
                    await BarterCoinsCaptureAsync($"{(companion ? "companion" : "merchant")}-{whose}-{name}");
                    Require(panel.Asking == companion, $"a {name} of the {whose} coins {(companion ? "asks how many" : "asks nothing")}: {_barterText.Message}");
                    Require(_barterText.Message != Released, $"a {name} of the {whose} coins reached the trade");
                    if (companion)
                    {
                        Require(_quantityMove is { } asked && asked.BarterSell == !partner && asked.Units == (partner ? lying : gold), $"the question is over the whole pile ({name}, {whose})");
                        panel.PressQuantity(QuantityAction.Digit, Count);
                        if (accept) panel.AcceptQuantity(); else panel.CancelQuantity();
                        await Frames(() => _quantityMove is null);
                    }
                    var moved = !accept ? 0 : partner ? -Count : Count;
                    Require(BarterOpen && !panel.Asking && grid.Held is null && session.QueryGold() == gold - moved && Lying() == lying + moved,
                        $"{name} of the {whose} coins, {(accept ? "Accept" : "no Accept")}: the hero {gold} -> {session.QueryGold()}, the other {lying} -> {Lying()}: {_barterText.Message}");
                    if (accept) await BarterCoinsCaptureAsync($"companion-{whose}-{name}-accepted");
                }
        await BarterCoinsCaptureAsync($"{(companion ? "companion" : "merchant")}-end");
        CloseBarterByPlayer();
        return companion ? $"PASS companion {Count} there and back by a right release and by a drag, Cancel nothing" : "PASS merchant the hero's coins went back after a right release and after a drag, nothing asked";
    }

    // ARC_BARTER_COINS_CAPTURE: a folder for the pictures after each release (never in git).
    private async Task BarterCoinsCaptureAsync(string name)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_BARTER_COINS_CAPTURE") is not { Length: > 0 } folder) return;
        for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var shot = GetViewport().GetTexture().GetImage();
        if (shot.SavePng(System.IO.Path.Combine(folder, name.Replace("'", "").Replace(' ', '-') + ".png")) != Error.Ok) throw new InvalidOperationException("the capture was not saved: " + name);
    }
}
