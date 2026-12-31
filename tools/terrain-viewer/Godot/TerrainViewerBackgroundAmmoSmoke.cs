using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// A new character whose background gives a firearm and bullets (block 71 of the installed table): a part of the stage menu.
public partial class ViewerToolsApp
{
    private const int FirearmBackground = 71, FirearmPrototype = 6103, BulletPrototype = 7059, BackgroundBullets = 50;

    /// <summary>New Game, New Character, the background, Accept in the editor and in the opening shop: the hero's side of the shop and the started game hold the firearm and one pile of
    /// 50 bullets. With <c>ARC_BACKGROUND_AMMO_CAPTURE=PREFIX</c> it writes PREFIX-character.png, PREFIX-shop.png and PREFIX-accept.png before it judges the last two.</summary>
    private async Task BackgroundAmmunitionForSmoke(Action<bool, string> require, Action<int> choose, AreaMainMenuTexts texts)
    {
        async Task Shot(string name)
        {
            for (var i = 0; i < 4; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }
            if (System.Environment.GetEnvironmentVariable("ARC_BACKGROUND_AMMO_CAPTURE") is not { Length: > 0 } prefix) return;
            using var image = GetViewport().GetTexture().GetImage();
            require(image.SavePng($"{prefix}-{name}.png") == Error.Ok, "the capture saved to " + prefix);
        }
        var before = _areaSession;
        OpenMainMenu(texts);
        choose(10); choose(50); choose(421);
        var creation = _mainMenu!.Creation!;
        for (var i = 0; creation.Background != FirearmBackground && i < 200; i++) _mainMenuPanel!.CreationPressForSelfTest(AreaNewCharacterButton.BackgroundNext);
        require(creation.Background == FirearmBackground, "the human man is offered the background");
        _mainMenuPanel!.NameClickForSelfTest();
        foreach (var typed in "Gunner") HandleMainMenuKey(new InputEventKey { Pressed = true, Keycode = Key.A, Unicode = typed });
        HandleMainMenuKey(new InputEventKey { Pressed = true, Keycode = Key.Enter });
        await Shot("character");
        _mainMenuPanel.AcceptForSelfTest();
        HandleMainMenuKey(new InputEventKey { Pressed = true, Keycode = Key.Enter });
        require(_mainMenu.Window == AreaMenuWindow.Shop, "the opening shop opened: " + _mainMenu.Notice);
        for (long until = 0; _mainMenu is { Window: AreaMenuWindow.Shop, ShopNote: AreaMainMenu.ShopLoading } && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await Shot("shop");
        var note = _mainMenu.ShopNote;
        var shown = BarterOpen ? _barter!.View().Hero.Where(line => line.Kind.Prototype is FirearmPrototype or BulletPrototype).Select(line => $"{line.Kind.Prototype}x{line.Count}").Order().ToArray() : [];
        HandleMainMenuKey(new InputEventKey { Pressed = true, Keycode = Key.Enter });
        await Shot("accept");
        require(!MainMenuOpen && !ReferenceEquals(before, _areaSession), $"Accept started the game: '{_mainMenu?.Notice}', the shop said '{note}'");
        require(shown.SequenceEqual([$"{FirearmPrototype}x1", $"{BulletPrototype}x{BackgroundBullets}"]), "the hero's side of the shop: " + string.Join(' ', shown));
        var kit = _areaSession!.QueryHeroKit();
        require(_areaSession.QueryHeroAmmo() is [{ AmmoType: 1, Units: BackgroundBullets }] && kit.Count(item => item.Kind.Prototype == FirearmPrototype) == 1,
            "the started game holds the firearm and its bullets: " + string.Join(' ', kit.Select(item => $"{item.Entity}:{item.Kind.Prototype}")));
        GD.Print("ARC-WORLD-6857 native-smoke background ammunition PASS " + System.Text.Json.JsonSerializer.Serialize(new { creation.Background, Bullets = BackgroundBullets, Kit = kit.Count }));
    }
}
