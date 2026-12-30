using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// A stack of ammunition dragged onto the bet box of the opening shop, in the stage menu: it asks how many units are staked (ledger R6496-1), Cancel bets nothing, and one unit is staked.
// The new character learns Gambling here and the merchant is given it, because the installed merchant does not gamble. ARC_SHOP_QUANTITY_CAPTURE: a folder for the pictures (never in git).
public partial class ViewerToolsApp
{
    private async Task ShopBetQuestionSmokeAsync(AreaShopSession shop)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-UI-6516 shop bet question FAIL: " + why);
            throw new InvalidOperationException("AREA_SHOP_BET_QUESTION_FAILED");
        }
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task Capture(string name)
        {
            if (System.Environment.GetEnvironmentVariable("ARC_SHOP_QUANTITY_CAPTURE") is not { Length: > 0 } folder) return;
            await Frames(8);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            Require(image.SavePng(System.IO.Path.Combine(folder, name + ".png")) == Error.Ok, "the capture was saved");
        }
        var (panel, owner, shown, rules) = (_barterPanel!, shop.Owner!, _barter!, _areaSession!.Rules);
        var area = panel._area;
        owner.OpenHeroEditor();
        var learned = owner.SpendHeroPoint(owner.Version, AdvancementTrack.BasicSkill, (int)Skill.Gambling);
        owner.CloseHeroEditor();
        Require(learned.Disposition == GameSessionDisposition.Changed, "the character learns Gambling: " + learned.Failure);
        _barter = new AreaBarter(owner, shop.Inventory, _barterData!.Value.Data!, shown.Merchant, () => 50, _ => true, (item, _) => shop.Inventory.Name(owner, item, _hoverNames?.Catalog),
            merchantGambling: () => new(Skill.Gambling, 3, 3, 0, SkillTraining.None));
        // The merchant's own coins, those she paid it (ledger R6545-1): refused in Steamwoven, staked by count in Original. The installed merchant shows its container, so here it shows its own list.
        async Task CoinsAsync()
        {
            _barter = new AreaBarter(owner, shop.Inventory, _barterData!.Value.Data!, shown.Merchant with { Container = null }, () => 50, _ => true, (item, _) => shop.Inventory.Name(owner, item, _hoverNames?.Catalog),
                merchantGambling: () => new(Skill.Gambling, 3, 3, 0, SkillTraining.None)) { Lines = shown.Lines };
            SyncAreaBarter(force: true);
            await Frames(2);
            var box = new Vector2(AreaBarterArtLayout.GambleBox.X + 4, AreaBarterArtLayout.GambleBox.Y + 4);
            foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
            {
                _areaSession!.SelectRules(rules.With(mode)); owner.SelectRules(mode);
                var pile = panel.ArtView!.LootGrid.FirstOrDefault(item => item.Kind.Type == SessionItemType.Gold);
                Require(pile is not null && AreaBarterArtLayout.ItemRect(pile, area.LootScroll) is not null, $"[{mode}] the merchant's own coins are shown");
                var rect = AreaBarterArtLayout.ItemRect(pile!, area.LootScroll)!.Value;
                var (hers, its) = (owner.QueryGold(), owner.QueryNpcGold(shown.Merchant.Entity) ?? 0);
                area.PressAt(new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f));
                Require(area.Held is { Partner: true }, $"[{mode}] the coins are on the cursor");
                area.TrackGambleAt(box);
                Require(area.GambleArtNow == (mode == RuleMode.Original ? AreaBarterArtLayout.GambleOnArt : AreaBarterArtLayout.GambleRefusedArt), $"[{mode}] the bet box: {area.BarterFrame!.Quote}");
                await Capture($"coins-{mode}".ToLowerInvariant());
                area.ReleaseAt(box);
                // frames: a release reaches the app by a deferred call, within a few frames
                for (var frame = 0; frame < 8 && !panel.Asking; frame++) await Frames(1);
                Require(panel.Asking == (mode == RuleMode.Original && its > 1), $"[{mode}] a pile of {its} asks how many: {panel.Asking}");
                if (panel.Asking) { panel.PressQuantity(QuantityAction.Up); panel.AcceptQuantity(); await Frames(2); }
                var moved = owner.QueryGold() - hers;
                Require(moved == its - (owner.QueryNpcGold(shown.Merchant.Entity) ?? 0) && (moved == 0 || mode == RuleMode.Original && moved == 1), $"[{mode}] {moved} coins moved");
                GD.Print($"ARC-UI-6545 native-smoke shop bet coins mode={mode} pile={its} moved={moved} said={_barterText.Quote}");
            }
        }
        try
        {
            var view = _barter.View();
            var pair = view.Wares.Where(line => line.Stack && line.Count > 1 && _barter.CheckGamble(line.Entity).Allowed)
                .Select(line => (Line: line, Item: panel.ArtView!.LootGrid.FirstOrDefault(item => item.Entity == line.Entity)))
                .FirstOrDefault(found => found.Item is not null && AreaBarterArtLayout.ItemRect(found.Item, area.LootScroll) is not null);
            Require(pair.Item is not null, "a stack she may stake is shown");
            var rect = AreaBarterArtLayout.ItemRect(pair.Item!, area.LootScroll)!.Value;
            var box = new Vector2(AreaBarterArtLayout.GambleBox.X + 4, AreaBarterArtLayout.GambleBox.Y + 4);
            int Left() => _barter!.View().Wares.FirstOrDefault(line => line.Entity == pair.Line.Entity)?.Count ?? 0;
            async Task Release(string name)
            {
                area.PressAt(new(rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f));
                Require(area.Held is { Partner: true }, "the stack is on the cursor");
                area.TrackGambleAt(box);
                Require(area.GambleArtNow == AreaBarterArtLayout.GambleOnArt, "the gate passes: " + area.BarterFrame!.Quote);
                area.ReleaseAt(box);
                // frames: a release reaches the app by a deferred call, within a few frames
                for (var frame = 0; frame < 8 && !panel.Asking; frame++) await Frames(1);
                Require(panel.Asking && _quantityMove is { Bet: not null } move && move.Units == pair.Line.Count, "the released stack asks how many are staked");
                Require(QuantityPaneForSelfTest is { } pane && pane.IsVisibleInTree(), "the original's pane asks");
                await Capture(name);
            }
            foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
            {
                _areaSession!.SelectRules(rules.With(mode)); owner.SelectRules(mode);
                var (roll, gold, revision) = (owner.QueryGamblingRoll(), owner.QueryGold(), owner.Version.Revision);
                await Release($"bet-{mode}-asking".ToLowerInvariant());
                panel.CancelQuantity();
                Require(Left() == pair.Line.Count && owner.QueryGold() == gold, $"[{mode}] Cancel bets nothing");
                Require(mode == RuleMode.Original ? owner.Version.Revision > revision : owner.QueryGamblingRoll() == roll && owner.Version.Revision == revision, $"[{mode}] the roll after Cancel: {roll} to {owner.QueryGamblingRoll()}");
            }
            var coins = owner.QueryGold();
            await Release("bet-again");
            panel.PressQuantity(QuantityAction.Up);
            await Capture("bet-one");
            panel.AcceptQuantity();
            await Frames(2);
            Require(!panel.Asking && (Left() == pair.Line.Count - 1 && owner.QueryGold() == coins || Left() == pair.Line.Count && owner.QueryGold() == coins - pair.Line.Quote.Price),
                $"one unit is staked: {Left()} of {pair.Line.Count} left, {coins} to {owner.QueryGold()}: {_barterText.Message}");
            await Capture("bet-one-after");
            await CoinsAsync();
            GD.Print($"ARC-UI-6516 native-smoke shop bet question PASS stack={pair.Line.Text} price={pair.Line.Quote.Price} said={_barterText.Quote}");
        }
        finally
        {
            _areaSession!.SelectRules(rules); owner.SelectRules(rules);
            _barter = shown;
            SyncAreaBarter(force: true);
        }
    }
}
