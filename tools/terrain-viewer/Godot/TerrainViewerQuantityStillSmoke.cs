using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Locks;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The still-picture step of the stage inv-ui: a stack asked about through real pointer events (a right release, a drag) moves nothing on the screen but the quantity pane. Every frame of
// the opening and of the closing is compared with the picture before it, in the item window (without its lens, which shows the living world; the barter window also without the asked item's cells), in the top strip without
// its clock and in the bottom strip around the pane; the world's view is held by the camera. Both rule modes, the HD option on and off. ARC_QUANTITY_STILL_CAPTURE: a folder for the pictures (never in git).
public partial class ViewerToolsApp
{
    private const int QuantityStillFrames = 3;
    private readonly List<string> _quantityStillFaults = [];

    private async Task RunQuantityStillStepsAsync(List<string> steps)
    {
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        var session = _areaSession!;
        var (rules, settings, suspended, bars) = (session.Rules, _gameSettings, SteamwovenHud.Suspended, _gameBarForSelfTest);
        _gameBarForSelfTest = true;
        _quantityStillFaults.Clear();
        try
        {
            if (AnyWindowOpen) CloseOtherInterfaceWindows();
            await Frames(3);
            var ammo = QuantityStillAmmo(session);
            var crate = QuantityStillCrate(session);
            var gold = session.QueryGold();
            QuantityStillRequire(gold > 1, $"the hero holds coins to ask about ({gold})");
            var asked = 0;
            foreach (var hd in new[] { true, false })
            {
                _gameSettings = _gameSettings with { HdInterface = hd };
                SteamwovenHud.Suspended = !hd;
                SyncInterfaceHd();
                _gameBarPanel!.Relayout();
                await Frames(3);
                foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
                {
                    session.SelectRules(session.Rules.With(mode));
                    var tag = $"{(hd ? "hd" : "legacy")}-{mode}";
                    OpenInventory();
                    foreach (var item in new[] { ammo, SessionHeroGrid.GoldEntity })
                        await QuantityStillAsync($"{tag}-inventory-drag-{(item == ammo ? "ammo" : "gold")}", _inventoryPanel!, _inventoryPanel!._area, item,
                            new(AreaInventoryDrag.IconX + AreaInventoryDrag.IconWidth / 2, AreaInventoryDrag.DropIconY + AreaInventoryDrag.IconHeight / 2));
                    EndInventory();
                    await Frames(2);
                    OpenContainer(crate);
                    await QuantityStillAsync(tag + "-loot-right", _inventoryPanel!, _inventoryPanel!._area, ammo, null);
                    await QuantityStillAsync(tag + "-loot-drag", _inventoryPanel!, _inventoryPanel!._area, ammo,
                        new(AreaLootArtLayout.GridX + 5 * AreaLootArtLayout.CellPixels + 9, AreaLootArtLayout.GridY + 7 * AreaLootArtLayout.CellPixels + 9));
                    EndInventory();
                    await Frames(2);
                    OpenBarterWindow(QuantityStillBarter());
                    await QuantityStillAsync(tag + "-barter-right", _barterPanel!, _barterPanel!._area, ammo, null);
                    await QuantityStillAsync(tag + "-barter-drag", _barterPanel!, _barterPanel!._area, ammo,
                        new(AreaBarterArtLayout.GridX + 5 * AreaBarterArtLayout.CellPixels + 9, AreaBarterArtLayout.GridY + 6 * AreaBarterArtLayout.CellPixels + 9));
                    CloseBarterByPlayer();
                    await Frames(2);
                    asked += 6;
                }
            }
            QuantityStillRequire(_quantityStillFaults.Count == 0, $"pixels outside the quantity pane changed in {_quantityStillFaults.Count} of {asked} questions: {string.Join(", ", _quantityStillFaults)}");
            QuantityStillRequire(session.QueryGold() == gold && session.QueryAmmo(ammo)?.Units == 25, "the cancelled questions moved nothing");
            steps.Add($"the quantity pane opens and closes over a still picture ({asked} questions)");
        }
        finally
        {
            if (AskingQuantityHost is { } asking) asking.CancelQuantity();
            session.SelectRules(rules);
            _gameSettings = settings; SteamwovenHud.Suspended = suspended; _gameBarForSelfTest = bars;
            SyncInterfaceHd();
            _gameBarPanel?.Relayout();
            await Frames(3);
        }
    }

    private static void QuantityStillRequire(bool value, string why)
    {
        if (value) return;
        GD.Print("ARC-UI-6384 inv-ui quantity still FAIL: " + why);
        throw new InvalidOperationException("AREA_INV_UI_QUANTITY_STILL_FAILED");
    }

    // 25 bullets, as in the owner's report, of the game's own prototype.
    private string QuantityStillAmmo(GameSessionOwner session)
    {
        AdoptBarterData();
        var data = _barterData?.Data;
        QuantityStillRequire(data is not null, "the barter data read");
        const int Bullets = 7059;
        QuantityStillRequire(data!.Prototype(Bullets) is { Object.Type: (int)SessionItemType.Ammo }, "the game data has the bullets' prototype");
        var facts = data.Prototype(Bullets)!.Object;
        var made = session.CreateItemForHero(session.Version, new(SessionItemType.Ammo, Bullets, facts.Name, facts.Description), _ => SessionInsertVerdict.Accepted, ammo: (1, 25));
        QuantityStillRequire(made is { Disposition: GameSessionDisposition.Changed, Item: not null }, $"the hero got the bullets ({made.Disposition} {made.Failure})");
        return made.Item!;
    }

    // The first container of the map that opens at a click: no lock in the way, no use or unlock script.
    private AreaInventoryTarget QuantityStillCrate(GameSessionOwner session)
    {
        var map = _inventoryHost!.Map(CurrentAreaMap)!;
        var crate = _readyArea!.Snapshot.Objects.Where(row => row.Scope == Arcanum.Data.Area.AreaScope.Core && row.Type == ContainerType && map.TryGetEntity(row.Key, out _))
            .Select(row => _inventoryHost.Target(session, CurrentAreaMap, row.Key)).OfType<AreaInventoryTarget>().OrderBy(target => target.Entity, StringComparer.Ordinal)
            .FirstOrDefault(target => target.Kind == AreaInventoryTargetKind.Container && !Arcanum.Data.Traversal.AreaStepInspector.HasUnlockScript(target.Row)
                && !map.Seed.Holders.First(holder => holder.Entity == target.Entity).ScriptPoints.Contains(SessionScriptPoint.Use)
                && Arcanum.Data.Combat.CombatFieldReader.ReadBreakable(target.Row).Fields is { } fields
                && session.AttemptOpen(new(new(CurrentAreaMap), target.Entity), AreaObjectTargets.ContainerBaseline(target.Row, fields), false) == OpenAttempt.Opens);
        QuantityStillRequire(crate is not null, "the map has a container that opens at a click");
        return crate!;
    }

    // The map's trader as a follower, who takes any item for no price: the question does not depend on what this trader buys.
    private AreaBarter QuantityStillBarter()
    {
        var trader = SteamwovenBarter();
        QuantityStillRequire(trader is not null, "the map has a trader");
        return new(_areaSession!, _inventoryHost!, _barterData!.Value.Data!, trader!.Merchant with { Follower = true }, () => 50, _ => true, (item, _) => item);
    }

    // One question about item, by a right release on it (dropAt null) or by its drag to the frame's point dropAt, then its Cancel.
    private async Task QuantityStillAsync(string name, IAreaQuantityHost host, AreaInventoryGridArea area, string item, Vector2? dropAt)
    {
        void Move(Vector2 at) => GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
        void Button(Vector2 at, MouseButton button, bool pressed) => GetViewport().PushInput(new InputEventMouseButton
        {
            ButtonIndex = button, Pressed = pressed, Position = at, GlobalPosition = at,
            ButtonMask = !pressed ? 0 : button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right,
        }, true);
        async Task<Image> Shot()
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            return GetViewport().GetTexture().GetImage();
        }
        QuantityStillRequire(host.IsOpen, $"{name}: the window opened");
        await WaitFramesResampledAsync(async count => { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); });
        var cell = _areaSession!.QueryHeroGrid().Items.FirstOrDefault(held => held.Entity == item);
        QuantityStillRequire(cell is not null, $"{name}: {item} lies on the hero's grid");
        var from = area.ScreenPointForSelfTest(AreaInventoryGridArea.CellCentre(cell!.Slot));
        var to = dropAt is { } point ? area.ScreenPointForSelfTest(point) : from;
        // The pointer waits where the release comes, so its own hover is in the picture before.
        Move(to);
        for (var i = 0; i < 8; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var window = area.GetGlobalRect();
        var camera = GetViewport().CanvasTransform;
        using var before = await Shot();
        var trace = new List<string>();
        var worst = 0;
        async Task Watch(string when)
        {
            for (var frame = 1; frame <= QuantityStillFrames; frame++)
            {
                using var now = await Shot();
                var moved = QuantityStillDifference(before, now, window, cell.Slot, area);
                worst = Math.Max(worst, moved);
                trace.Add($"{when}{frame}: window y {area.GetGlobalRect().Position.Y - window.Position.Y:+0.0;-0.0;0} pixels {moved}");
                if (GetViewport().CanvasTransform != camera) { worst = int.MaxValue; trace.Add("the camera moved"); }
                QuantityStillSave(now, $"{name}-{when}{frame}");
            }
        }
        QuantityStillSave(before, name + "-before");
        if (dropAt is null) { Button(from, MouseButton.Right, true); Button(from, MouseButton.Right, false); }
        else { Move(from); Button(from, MouseButton.Left, true); Move(to); Button(to, MouseButton.Left, false); }
        await Watch("open");
        QuantityStillRequire(host.Asking, $"{name}: the stack asks how many ({_inventoryStatus})");
        host.CancelQuantity();
        await Watch("close");
        QuantityStillRequire(!host.Asking, $"{name}: the question closed");
        GD.Print($"ARC-UI-6384 quantity still {name}: worst {worst} | {string.Join(" | ", trace)}");
        if (worst != 0) _quantityStillFaults.Add($"{name} {worst}");
    }

    private static void QuantityStillSave(Image image, string name)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_QUANTITY_STILL_CAPTURE") is not { Length: > 0 } folder) return;
        QuantityStillRequire(image.SavePng(System.IO.Path.Combine(folder, name + ".png")) == Error.Ok, "the capture was saved");
    }

    // The pixels of the item window and of both strips, outside the pane, that differ between the two pictures.
    private int QuantityStillDifference(Image before, Image now, Rect2 window, int slot, AreaInventoryGridArea area)
    {
        var visible = GetViewport().GetVisibleRect().Size;
        QuantityStillRequire(before.GetSize() == now.GetSize(), "the pictures have one size");
        var scale = new Vector2(before.GetWidth(), before.GetHeight()) / visible;
        var strip = _gameBarPanel!.ScreenFrame(visible);
        var unit = area.FrameScale;
        Rect2 Bar(float x, float y, float width, float height) => new(strip.Origin + new Vector2(x, y) * strip.Scale, new Vector2(width, height) * strip.Scale);
        // The clock's window runs with the game time.
        List<Rect2> left = [.. AreaRoundView.VisibleRects().Select(rect => rect.Grow(3 * unit)), _quantityPaneView!._background.GetGlobalRect().Grow(1),
            Bar(AreaClockLayout.WindowX, AreaClockLayout.WindowY, AreaClockLayout.WindowWidth, AreaClockLayout.WindowHeight)];
        // The barter window takes the asked item's art, at most 4 x 4 cells from its slot, off the grid (ledger QW2).
        if (ReferenceEquals(area, _barterPanel?._area))
            left.Add(new(window.Position + (AreaInventoryGridArea.CellCentre(slot) - Vector2.One * AreaInventoryDrag.CellPixels / 2) * unit, Vector2.One * 4 * AreaInventoryDrag.CellPixels * unit));
        Rect2[] held = [window, Bar(0, 0, AreaGameBarLayout.ScreenWidth, AreaGameBarLayout.TopHeight), Bar(0, AreaGameBarLayout.BottomTop, AreaGameBarLayout.ScreenWidth, AreaGameBarLayout.BottomHeight)];
        var (width, height) = (before.GetWidth(), before.GetHeight());
        using var first = (Image)before.Duplicate();
        using var second = (Image)now.Duplicate();
        first.Convert(Image.Format.Rgba8); second.Convert(Image.Format.Rgba8);
        var a = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(first.GetData());
        var b = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(second.GetData());
        var different = 0;
        for (var y = 0; y < height; y++)
        {
            if (a.Slice(y * width, width).SequenceEqual(b.Slice(y * width, width))) continue;
            for (var x = 0; x < width; x++)
            {
                if (a[y * width + x] == b[y * width + x]) continue;
                var at = new Vector2(x + .5f, y + .5f) / scale;
                if (held.Any(rect => rect.HasPoint(at)) && !left.Any(rect => rect.HasPoint(at))) different++;
            }
        }
        return different;
    }
}
