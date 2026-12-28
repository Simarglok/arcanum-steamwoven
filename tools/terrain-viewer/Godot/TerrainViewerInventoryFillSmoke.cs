using Arcanum.Presentation;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The dark red fills of the inventory window, read back from the screen: under the remembered item of the identify and repair windows, under the item a pointer rests on in the hero's own window (ARC-UI-6396) and under a too heavy weapon every pixel is the window's own with (64, 0, 0) added, or
    /// the item's picture unchanged; an item on the cursor lies over the fill and the weapon. The weapon is the one the hero wields, the remembered item the hero's largest grid item. With a <paramref name="capture"/> prefix the two pictures are saved. (ARC-UI-6259)
    /// </summary>
    private async Task<string> CheckInventoryFillsAsync(AreaInventoryGridArea area, Func<int, Task> frames, Action<bool, string> require, string? capture = null, bool check = true)
    {
        var (view, service, held, pointer) = (area._view, area.ServiceFrame, area.Held, area._pointer);
        require(view is { Grid.Count: > 0, HeroRatings: not null } && area.Look is not null, "the inventory window shows an item and the hero's ratings");
        var item = view!.Grid.OrderByDescending(entry => entry.Width * entry.Height).First();
        // A state the game can reach: the hero's own weapon in its hand, or one from the bag.
        var weapon = view.Doll.FirstOrDefault(slot => slot.Slot == EquipmentSlot.Weapon && slot.Entity is not null);
        require(weapon is not null && area.Look!.ItemArt(weapon.Entity!) is not null, "the hero wields a weapon with a picture");
        async Task<Image> Shown(AreaInventoryView shown, AreaServiceFrame? frame, bool rest = false)
        {
            area.SetService(frame);
            area.ResetStill();
            if (rest) area.StillAt(AreaInventoryGridArea.CellCentre(item.Slot));
            area.Render(shown);
            await frames(3);
            await WaitFramesResampledAsync(frames);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            return GetViewport().GetTexture().GetImage();
        }
        AreaInventoryView Weapon(bool heavy) => view with
        {
            HeroRatings = view.HeroRatings! with { WeaponTooHeavy = heavy, WeaponMinimumStrength = 12 },
        };
        var weaponRect = AreaInventoryDrag.SlotRects[EquipmentSlot.Weapon];
        var cells = AreaServiceArtLayout.SelectedRect(view, item.Entity)!.Value;
        var report = new List<string>();
        try
        {
            foreach (var (name, plain, filled, rect, rest) in new[]
            {
                ("weapon", (Weapon(false), (AreaServiceFrame?)null), (Weapon(true), (AreaServiceFrame?)null), new Rect2(weaponRect.X, weaponRect.Y, weaponRect.Width, weaponRect.Height), false),
                ("selected", (view, new AreaServiceFrame(null, "", null)), (view, new AreaServiceFrame(null, "", item.Entity)), new Rect2(cells.X, cells.Y, cells.Width, cells.Height), false),
                // With a too heavy weapon in the hand: the fill of the bag and the doll's own fill, line and covers show together.
                ("rested", (Weapon(true), null), (Weapon(true), null), new Rect2(cells.X, cells.Y, cells.Width, cells.Height), true),
            })
            {
                using var before = await Shown(plain.Item1, plain.Item2);
                using var after = await Shown(filled.Item1, filled.Item2, rest);
                // The line with the minimum strength lies over the picture, so its box is read apart. (ARC-UI-6331)
                var line = area.MinimumStrengthForSelfTest;
                if (check) require(line is not null == (name != "selected"), $"the line with the minimum strength belongs to a too heavy weapon alone ({name}: {line})");
                if (capture is not null) require(after.SavePng($"{capture}-{name}.png") == Error.Ok, "the picture is saved");
                if (capture is not null && rest) require(before.SavePng($"{capture}-{name}-before.png") == Error.Ok, "the picture is saved");
                var scale = GetViewport().GetVisibleRect().Size.X > 0 ? before.GetWidth() / GetViewport().GetVisibleRect().Size.X : 1;
                var corner = area.GetGlobalTransformWithCanvas() * (rect.Position * area._scale) * scale;
                var end = area.GetGlobalTransformWithCanvas() * (rect.End * area._scale) * scale;
                var box = line is { } printed ? area.GetGlobalTransformWithCanvas() * new Rect2(new Vector2(printed.Place.X, printed.Place.Y) * area._scale, new Vector2(printed.Place.Width, printed.Place.Height) * area._scale) : default;
                box = new Rect2(box.Position * scale, box.Size * scale).Grow(2);
                var (added, kept, wrong, letters) = (0, 0, 0, 0);
                for (var y = (int)corner.Y + 2; y < (int)end.Y - 2; y++)
                    for (var x = (int)corner.X + 2; x < (int)end.X - 2; x++)
                    {
                        var (a, b) = (before.GetPixel(x, y), after.GetPixel(x, y));
                        bool Is(int red) => Math.Abs(b.R8 - Math.Min(255, a.R8 + red)) <= 1 && Math.Abs(b.G8 - a.G8) <= 1 && Math.Abs(b.B8 - a.B8) <= 1;
                        if (line is not null && box.HasPoint(new Vector2(x, y))) { if (Math.Min(b.R8, Math.Min(b.G8, b.B8)) > Math.Max(a.R8, Math.Max(a.G8, a.B8)) + 40) letters++; continue; }
                        if (Is(64)) added++;
                        else if (Is(0)) kept++;
                        // The soft edge of an item lets a part of the fill through.
                        else if (b.R8 < a.R8 - 1 || b.R8 > a.R8 + 65 || Math.Abs(b.G8 - a.G8) > 1 || Math.Abs(b.B8 - a.B8) > 1) wrong++;
                    }
                report.Add($"{name} added={added} item={kept} wrong={wrong}" + (line is { } shown ? $" line=\"{shown.Text}\" at {shown.Place} letters={letters}" : ""));
                if (check && name == "weapon" && line is { } text) require(text.Text.EndsWith(": 12", StringComparison.Ordinal) && letters > 20, $"the minimum strength is printed over the weapon: {report[^1]}");
                if (check) require(added > 100 && wrong == 0, $"the fill of the {name} place is added to the window's picture: {report[^1]}");
                if (!check || !rest) continue;
                var changed = 0;
                foreach (var slot in AreaInventoryDrag.SlotRects.Values)
                {
                    var from = area.GetGlobalTransformWithCanvas() * (new Vector2(slot.X, slot.Y) * area._scale) * scale;
                    var to = area.GetGlobalTransformWithCanvas() * (new Vector2(slot.X + slot.Width, slot.Y + slot.Height) * area._scale) * scale;
                    for (var y = (int)from.Y + 2; y < (int)to.Y - 2; y++)
                        for (var x = (int)from.X + 2; x < (int)to.X - 2; x++)
                            if (before.GetPixel(x, y) != after.GetPixel(x, y)) changed++;
                }
                report.Add($"doll under the rest changed={changed}");
                require(changed == 0, $"the bag's fill leaves the doll's pictures, line and covers alone: {report[^1]}");
            }
            if (check)
            {
                // The held item over the slot: where its picture covers the weapon the two looks are the same.
                area._pointer = new Vector2(weaponRect.X + weaponRect.Width / 2f, weaponRect.Y + weaponRect.Height / 2f) * area._scale;
                using var bare = await Shown(Weapon(false), null);
                area.Hold(new(item.Entity, null, 0));
                using var light = await Shown(Weapon(false), null);
                using var heavy = await Shown(Weapon(true), null);
                var (covered, same) = (0, 0);
                var scale = bare.GetWidth() / GetViewport().GetVisibleRect().Size.X;
                var corner = area.GetGlobalTransformWithCanvas() * (new Vector2(weaponRect.X, weaponRect.Y) * area._scale) * scale;
                var end = area.GetGlobalTransformWithCanvas() * (new Vector2(weaponRect.X + weaponRect.Width, weaponRect.Y + weaponRect.Height) * area._scale) * scale;
                for (var y = (int)corner.Y + 2; y < (int)end.Y - 2; y++)
                    for (var x = (int)corner.X + 2; x < (int)end.X - 2; x++)
                    {
                        var (was, a, b) = (bare.GetPixel(x, y), light.GetPixel(x, y), heavy.GetPixel(x, y));
                        if (Math.Abs(was.R8 - a.R8) + Math.Abs(was.G8 - a.G8) + Math.Abs(was.B8 - a.B8) < 60) continue;
                        covered++;
                        if (Math.Abs(a.R8 - b.R8) <= 1 && Math.Abs(a.G8 - b.G8) <= 1 && Math.Abs(a.B8 - b.B8) <= 1) same++;
                    }
                report.Add($"held covered={covered} unchanged={same}");
                require(covered > 100 && same >= covered * 3 / 4, $"the held item lies over the fill and the weapon: {report[^1]}");
                // The cover of the empty gauntlets' slot, whose last row is the first of the weapon's slot, lies over the weapon's fill and picture; the cover is a unit narrower than the slot. (ARC-UI-6468)
                area.Hold(null);
                AreaInventoryView Bare(bool tooHeavy) => Weapon(tooHeavy) with { Doll = [.. view.Doll.Where(slot => slot.Slot != EquipmentSlot.Gauntlets)] };
                using var under = await Shown(Bare(false), null);
                using var over = await Shown(Bare(true), null);
                var gloves = AreaInventoryDrag.SlotRects[EquipmentSlot.Gauntlets];
                var top = area.GetGlobalTransformWithCanvas() * (new Vector2(gloves.X, weaponRect.Y) * area._scale) * scale;
                var bottom = area.GetGlobalTransformWithCanvas() * (new Vector2(gloves.X + gloves.Width - 1, gloves.Y + gloves.Height) * area._scale) * scale;
                var (shared, tinted) = (0, 0);
                for (var y = Mathf.CeilToInt(top.Y); y < Mathf.FloorToInt(bottom.Y); y++)
                    for (var x = Mathf.CeilToInt(top.X); x < Mathf.FloorToInt(bottom.X); x++)
                    {
                        shared++;
                        if (under.GetPixel(x, y) != over.GetPixel(x, y)) tinted++;
                    }
                report.Add($"cover over the weapon's fill shared={shared} changed={tinted}");
                require(shared > 50 && tinted == 0, $"the empty gauntlets' cover lies over the weapon's fill: {report[^1]}");
            }
        }
        finally { area.ResetStill(); area._pointer = pointer; area.Hold(held); area.SetService(service); area.Render(view); await frames(2); }
        return string.Join(", ", report);
    }

    /// <summary>
    /// The hero's grid item under a resting pointer is filled in this window too, exactly its cells; the fill stays when the pointer only moves, goes with the hero's doll on, comes back with the bag and ends when the pointer rests on no item.
    /// A window whose grid is empty checks nothing and says so. (ARC-UI-6396)
    /// </summary>
    private async Task RequireRestedFillAsync(string window, AreaInventoryGridArea area, Action<bool, string> require, bool leave = false)
    {
        async Task Frames() { for (var i = 0; i < 3; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        if (area._view!.Grid.OrderByDescending(entry => entry.Width * entry.Height).FirstOrDefault() is not { } item) { GD.Print($"ARC-UI-6396 rested-fill SKIP {window}: the hero's grid is empty"); return; }
        var cells = AreaServiceArtLayout.SelectedRect(area._view, item.Entity)!.Value;
        // At the scale of the moment: a window just opened may take its own scale a frame later.
        AreaFillLayer.Fill Wanted() => new(new Rect2(new Vector2(cells.X, cells.Y) * area._scale, new Vector2(cells.Width, cells.Height) * area._scale), AreaServiceArtLayout.SelectedFill);
        bool Filled() => area._fillLayer._fills.Contains(Wanted());
        // The rests below are given by calls. A motion of the real mouse would be a rest of its own 35 ms later and rightly end the fill, so the window takes no mouse meanwhile.
        var filter = area.MouseFilter;
        (area._pointerOver, area.MouseFilter) = (false, Control.MouseFilterEnum.Ignore);
        try
        {
            area.ResetStill(); area.QueueRedraw();
            await Frames();
            require(!Filled(), $"the {window} window fills nothing before the pointer rests");
            area.StillAt(AreaInventoryGridArea.CellCentre(item.Slot));
            await Frames();
            require(Filled(), $"the {window} window fills the cells of {item.Entity} under the resting pointer (remembered {area.Remembered ?? "none"}, pointer over {area._pointerOver}, wanted {Wanted()}, filled {string.Join("; ", area._fillLayer._fills)})");
            area.MoveAt(new Vector2(1, 1));
            await Frames();
            require(Filled(), $"a move alone keeps the {window} window's fill");
            if (area.HeroTogglesShown)
            {
                var doll = area.HeroDoll;
                area.SetHeroDoll(true); await Frames();
                require(!Filled(), $"the {window} window with the hero's doll on has no fill in the grid");
                area.SetHeroDoll(doll); await Frames();
                require(Filled() != doll, $"the {window} window's bag has the fill again");
            }
        }
        finally { area.MouseFilter = filter; }
        if (leave)
        {
            // Real pointer events: a rest on the item, then the pointer goes off the window, where no more movement reaches it.
            async Task Rest(Vector2 at, bool filled)
            {
                GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
                for (long until = 0; Filled() != filled && SmokeWaiting(ref until);) await Frames();
            }
            area.StillAt(new Vector2(-1, -1));
            await Rest(area.GetGlobalTransformWithCanvas() * (AreaInventoryGridArea.CellCentre(item.Slot) * area._scale), true);
            require(Filled(), $"the pointer's own rest fills the cells in the {window} window");
            var outside = area.GetGlobalTransformWithCanvas() * new Vector2(area.Size.X / 2, area.Size.Y + 20);
            require(GetViewport().GetVisibleRect().HasPoint(outside) && area._pointerOver, $"there is room beside the {window} window");
            await Rest(outside, false);
            require(!area._pointerOver && !Filled(), $"a rest off the {window} window ends the fill");
        }
        area.StillAt(new Vector2(-1, -1));
        await Frames();
        require(!Filled(), $"a rest on no item ends the {window} window's fill");
        area.ResetStill();
        GD.Print($"ARC-UI-6396 rested-fill PASS {window} item={item.Entity}");
    }

    /// <summary>The open inventory window with a too heavy weapon and with a remembered item, saved beside ARC_AREA_BAR_CAPTURE with HD off and on. It checks nothing, so the same file takes the pictures of an older version. (ARC-UI-6259)</summary>
    private async Task CaptureInventoryFillsAsync(string tag, Func<int, Task> frames, Action<bool, string> require)
    {
        var hd = _gameSettings.HdInterface;
        try
        {
            foreach (var on in new[] { false, true })
            {
                _gameSettings = _gameSettings with { HdInterface = on };
                SyncInterfaceHd();
                await frames(6);
                var prefix = System.IO.Path.GetFullPath(System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE")!) + $"-fill-{tag}-{(on ? "hd" : "original")}";
                GD.Print("ARC-UI-6259 fills " + await CheckInventoryFillsAsync(_inventoryPanel!._area, frames, require, prefix, check: false));
            }
        }
        finally { _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd(); await frames(4); }
    }
}
