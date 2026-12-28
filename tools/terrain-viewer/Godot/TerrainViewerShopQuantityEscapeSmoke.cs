using GamepadLab.Core;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// Escape while the opening shop asks how many of a stack move, in the stage menu, by real key events and from the character editor on, where the part also ends. Steamwoven: one Escape cancels the
// question and the shop stays; Original: one Escape is the character editor again (0x546EE0, ledger R6394-1). Neither moves a unit or a coin. The pad's cancel follows the same switch.
// ARC_SHOP_QUANTITY_CAPTURE: a folder for the pictures (never in git).
public partial class ViewerToolsApp
{
    private async Task ShopQuantityEscapeSmokeAsync(Func<Task<AreaShopSession>> shopOpened)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-UI-6457 shop quantity escape FAIL: " + why);
            throw new InvalidOperationException("AREA_SHOP_QUANTITY_ESCAPE_FAILED");
        }
        void Escape(bool pressed) => GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = pressed }, true);
        async Task Capture(string name)
        {
            if (System.Environment.GetEnvironmentVariable("ARC_SHOP_QUANTITY_CAPTURE") is not { Length: > 0 } folder) return;
            for (var i = 0; i < 8; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            Require(image.SavePng(System.IO.Path.Combine(folder, name + ".png")) == Error.Ok, "the capture was saved");
        }
        void PadCancel() => HandleMainMenuPulse(new(default, default, false, true, false, false, false, false, false, 0, 0, InputMethod.Gamepad, true, "smoke"));
        var session = _areaSession!;
        var prior = session.Rules;
        try
        {
            foreach (var original in new[] { false, true })
                foreach (var pad in new[] { false, true })
                {
                    var tag = (original ? "original" : "steamwoven") + (pad ? " pad" : " key");
                    session.SelectRules(prior.With(original ? RuleMode.Original : RuleMode.Steamwoven));
                    if (_mainMenu!.Window == AreaMenuWindow.CharacterEditor)
                        HandleMainMenuKey(new InputEventKey { Pressed = true, Keycode = Key.Enter });
                    var shop = await shopOpened();
                    var (panel, owner, before) = (_barterPanel!, shop.Owner!, _barter!.View());
                    var stack = before.Wares.First(line => line.Stack && line.Kind.Type == SessionItemType.Ammo && line.Count > 1 && _barter.CanTrade(before, line, false));
                    BuyFromMerchant(stack.Entity);
                    panel.PressQuantity(QuantityAction.Up);
                    Require(panel.Asking && _quantityMove is { BarterSell: false }, $"[{tag}] the stack asks how many");
                    if (!pad) await Capture($"escape-{(original ? "original" : "steamwoven")}-asking");
                    if (pad) PadCancel();
                    else
                    {
                        Escape(true);
                        Require(panel.Asking && _mainMenu!.Window == AreaMenuWindow.Shop, $"[{tag}] the press of Escape does nothing");
                        Escape(false);
                    }
                    Require(!panel.Asking && _quantityMove is null && !TargetModeOpen(InterfaceMode.QuantityPicker), $"[{tag}] the question ended (stack {StackText()})");
                    if (original)
                        Require(_mainMenu!.Window == AreaMenuWindow.CharacterEditor && CharacterEditorShown && !BarterOpen && shop.Owner is null && _mainMenu.Creation is { Kit: null, Shop: null },
                            $"[{tag}] one Escape is the character editor, the shop's session gone: {_mainMenu.Window}");
                    else
                        Require(_mainMenu!.Window == AreaMenuWindow.Shop && BarterOpen && ReferenceEquals(shop.Owner, owner) && _barter!.View() is var after && after.HeroGold == before.HeroGold
                            && after.Wares.First(line => line.Entity == stack.Entity).Count == stack.Count, $"[{tag}] the shop stays and nothing is bought");
                    if (!pad) await Capture($"escape-{(original ? "original" : "steamwoven")}-after");
                    GD.Print($"ARC-UI-6457 shop quantity escape {tag}: window {_mainMenu.Window}");
                }
        }
        finally { session.SelectRules(prior); }
        Require(_mainMenu!.Window == AreaMenuWindow.CharacterEditor, "the part ends in the character editor");
        GD.Print("ARC-UI-6457 native-smoke shop quantity escape PASS");
    }
}
