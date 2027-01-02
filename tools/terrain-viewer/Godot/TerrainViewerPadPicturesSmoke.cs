using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private bool _padBagMeasured;

    // With HD on and a pack (ARC_HD_PACK) every picture on the page that the pack holds is its HD one, with HD off none is; and none is a texture of the game's windows.
    private async Task PadPicturesHdAsync(string look, Action<bool, string> require, Func<int, Task> frames, PadCanvas? on = null)
    {
        var canvas = on ?? _pad.Canvas!;
        HdInterfaceTexture[] Shown() => [.. canvas.Things.Shown.Select(thing => thing.Texture).OfType<HdInterfaceTexture>()];
        await frames(1);
        var names = canvas.Marks.Where(mark => mark.Kind == PadMarkKind.Picture).Select(mark => canvas.Picture(mark.Text)).OfType<HdInterfaceTexture>().ToArray();
        require(!Shown().Intersect(names).Any() && Shown().Distinct().Count() == Shown().Length, $"{look}: the pad draws each picture with a texture of its own");
        if (!InterfaceHd.Enabled || InterfaceHd.Pack is not { } pack) { require(Shown().All(picture => !picture.IsHd), $"{look}: without HD the pictures are the original's"); return; }
        bool Held(HdInterfaceTexture picture) => picture.FrameForBoard is { Hd: { } sprite } frame && pack.ResolveSprite(sprite, frame.Rgba).Status == Arcanum.Data.Hd.HdFrameStatus.Hd;
        for (long until = 0; Shown().Any(picture => !picture.IsHd && Held(picture)) && SmokeWaiting(ref until);) await frames(1);
        require(Shown().Any(Held) && Shown().Where(Held).All(picture => picture.IsHd), $"{look}: the pictures of the page are the pack's: {Shown().Count(picture => picture.IsHd)} of {Shown().Count(Held)}");
    }

    // The part of the stage "pad-slots" on the pictures: slot 1 holds a spell, slot 2 a thing, slot 3 a skill, slot 4 nothing, and each shows what the mouse's bar or the bag has for it. They follow the slots and HD in the next frame.
    private async Task PadSlotPicturesAsync(string look, Action<bool, string> require, Func<int, Task> frames)
    {
        var (session, canvas) = (_areaSession!, _pad.Hud.Canvas!);
        string[] Shown() => [.. canvas.Marks.Where(mark => mark.Kind == PadMarkKind.Picture).Select(mark => mark.Text)];
        string Of(int slot) => _pad.Hud.Elements.SingleOrDefault(element => element.Id == $"slot {slot} picture")?.Picture ?? string.Empty;
        var (bar, entries) = (Shown(), session.QueryHotkeys().Entries);
        require(bar.SequenceEqual([Of(1), Of(2), Of(3)]) && Of(4).Length == 0 && canvas.Things.Shown.Count == 3, $"{look}: three pictures for three filled slots: {string.Join(", ", bar)}, {canvas.Things.Shown.Count} drawn");
        require(canvas.Picture(Of(1)) == HotkeyIcon(entries[0])?[0] && canvas.Picture(Of(3)) == HotkeyIcon(entries[2])?[0], $"{look}: the spell and the skill have the icons of the original's bar");
        require(canvas.Picture(Of(2)) is { } thing && thing == InventoryItemArt(entries[1].Item!), $"{look}: the thing has its picture of the bag");
        await PadPicturesHdAsync(look + ", the slots", require, frames, canvas);
        if (InterfaceHd.Enabled && InterfaceHd.Pack is not null)
        {
            var settings = _gameSettings;
            _gameSettings = settings with { HdInterface = false }; SyncInterfaceHd(); await frames(1);
            require(canvas.Things.Shown.Count == 3 && canvas.Things.Shown.All(shown => shown.Texture is not HdInterfaceTexture { IsHd: true }), $"{look}: without HD the slots show the original's pictures in the next frame");
            _gameSettings = settings; SyncInterfaceHd();
            await PadPicturesHdAsync(look + ", HD again", require, frames, canvas);
        }
        session.ClearHotkey(session.Version, 1); await frames(1);
        require(Shown().SequenceEqual([bar[0], bar[2]]), $"{look}: an emptied slot has no picture in the next frame: {string.Join(", ", Shown())}");
        session.AssignHotkey(session.Version, 1, entries[1]); await frames(1);
        require(Shown().SequenceEqual(bar), $"{look}: and a filled one has it: {string.Join(", ", Shown())}");
        // What a frame in which nothing changes pays for the pictures.
        const int times = 2000;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < times; i++) canvas.Stand(1);
        var each = clock.Elapsed.TotalMicroseconds / times;
        GD.Print($"ARC-GPAD-7021 slot pictures {look}: {each:F1} us a frame");
        require(each < 200, $"{look}: the pictures of the slots cost {each:F1} us a frame");
    }

    // What stands on the screen is the picture: its opaque pixels are there, give or take a pixel of place. A copy that went is a white or an empty box and has none of them. A picture under a shade, a box or another picture is left out. Answers the places looked at.
    private List<Rect2> RequirePadPixels(string look, Image screen, Action<bool, string> require)
    {
        var (canvas, seenOnes) = (_pad.Canvas!, new List<Rect2>());
        var drawn = canvas.Marks.Select((mark, index) => (mark, index)).Where(one => one.mark.Kind == PadMarkKind.Picture && canvas.Picture(one.mark.Text) is not null).ToArray();
        require(drawn.Length == canvas.Things.Shown.Count, $"{look}: every picture of the page is drawn: {canvas.Things.Shown.Count} of {drawn.Length}");
        static bool Meet(PadBox one, PadBox other) => one.X < other.Right && other.X < one.Right && one.Y < other.Bottom && other.Y < one.Bottom;
        bool Free(PadMark mark, int index) => !canvas.Marks.Skip(index + 1).Any(later => later.Kind == PadMarkKind.Cover || later.Kind is PadMarkKind.Fill or PadMarkKind.Picture && Meet(mark.Box, later.Box));
        foreach (var ((texture, place, colour), (mark, index)) in canvas.Things.Shown.Zip(drawn))
        {
            if (!Free(mark, index)) continue;
            if (colour != Colors.White || texture is not HdInterfaceTexture { IsHd: true } picture || picture.AreaImageBytes() is not { } copy) continue;
            seenOnes.Add(place);
            var (size, at, best) = (picture.AreaPixelSize, (GetViewport().GetStretchTransform() * place).Position, 0d);
            for (var dy = -1; dy <= 1; dy++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    var (opaque, right) = (0, 0);
                    for (var y = 0; y < size.Y; y++)
                        for (var x = 0; x < size.X; x++)
                        {
                            var i = (y * size.X + x) * 4;
                            var (sx, sy) = ((int)MathF.Round(at.X) + x + dx, (int)MathF.Round(at.Y) + y + dy);
                            if (copy[i + 3] < 250 || sx < 0 || sy < 0 || sx >= screen.GetWidth() || sy >= screen.GetHeight()) continue;
                            opaque++;
                            var seen = screen.GetPixel(sx, sy);
                            if (Math.Abs(seen.R8 - copy[i]) <= 24 && Math.Abs(seen.G8 - copy[i + 1]) <= 24 && Math.Abs(seen.B8 - copy[i + 2]) <= 24) right++;
                        }
                    best = opaque < 20 ? 1 : Math.Max(best, right / (double)opaque);
                }
            var box = GetViewport().GetStretchTransform() * place;
            var white = Enumerable.Range((int)box.Position.Y + 1, Math.Max(1, (int)box.Size.Y - 2)).SelectMany(y => Enumerable.Range((int)box.Position.X + 1, Math.Max(1, (int)box.Size.X - 2)).Select(x => (x, y)))
                .Where(pixel => pixel.x < screen.GetWidth() && pixel.y < screen.GetHeight()).Average(pixel => screen.GetPixel(pixel.x, pixel.y) == Colors.White ? 1d : 0);
            // A thing shown larger than the pack holds it is the pack's whole picture, enlarged: its pixels are not one to one.
            var enlarged = size == new Vector2I(picture.GetWidth(), picture.GetHeight()) * 4 && box.Size.X > size.X + 1;
            require((best > .5 || enlarged) && white < .9, $"{look}: the picture at {place} stands on the screen: {best:P0} of its {size.X}x{size.Y} pixels, {white:P0} white");
        }
        return seenOnes;
    }

    // The pictures stay on the screen when the garbage is collected: the bag's page with a thing in focus, drawn small in its cell and large in the panel, and then the original's window under it.
    private async Task PadPicturesKeptAsync(string look, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<Task> shift, Func<bool> drawn)
    {
        if (!InterfaceHd.Enabled || InterfaceHd.Pack is null) return;
        var weapon = PadBagThings(require)["weapon"];
        async Task Collect() { for (var i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); await frames(4); } }
        async Task<Image> Screen()
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            return GetViewport().GetTexture().GetImage();
        }
        // The part of the pixels that changed by more than so many levels, of those that stood still before.
        double Changed(Image first, Image again, Image now, Rect2 place, int by = 0)
        {
            var at = GetViewport().GetStretchTransform() * place;
            var (left, top, right, bottom) = (Math.Max(0, (int)at.Position.X + 1), Math.Max(0, (int)at.Position.Y + 1), Math.Min(now.GetWidth(), (int)at.End.X - 1), Math.Min(now.GetHeight(), (int)at.End.Y - 1));
            var (still, other) = (0, 0);
            for (var y = top; y < bottom; y++)
                for (var x = left; x < right; x++)
                {
                    if (first.GetPixel(x, y) != again.GetPixel(x, y)) continue;
                    still++;
                    var (was, then) = (first.GetPixel(x, y), now.GetPixel(x, y));
                    if (Math.Max(Math.Abs(was.R8 - then.R8), Math.Max(Math.Abs(was.G8 - then.G8), Math.Abs(was.B8 - then.B8))) > by) other++;
                }
            require(still > 20, $"{look}: the picture stands still: {still} pixels of {place}");
            return other / (double)still;
        }

        double Same(Image one, Image other, Rect2 place)
        {
            var (at, all, same) = (GetViewport().GetStretchTransform() * place, 0, 0);
            for (var y = Math.Max(0, (int)at.Position.Y); y < Math.Min(one.GetHeight(), at.End.Y); y++)
                for (var x = Math.Max(0, (int)at.Position.X); x < Math.Min(one.GetWidth(), at.End.X); x++) { all++; if (one.GetPixel(x, y) == other.GetPixel(x, y)) same++; }
            return all == 0 ? 0 : same / (double)all;
        }

        await mouse();
        OpenInventory(); await frames(3);
        for (long until = 0; InventoryItemArt(weapon) is not HdInterfaceTexture { IsHd: true } && SmokeWaiting(ref until);) await frames(1);
        require(!drawn() && InventoryOpen && InventoryItemArt(weapon) is HdInterfaceTexture { IsHd: true }, $"{look}: the original's bag has the thing in HD");
        // The window stands when it looks the same ten frames later: its other pictures come one by one.
        var (window, windowAgain) = (await Screen(), await Screen());
        for (long until = 0; SmokeWaiting(ref until);)
        {
            await Collect(); await frames(10);
            window.Dispose(); (window, windowAgain) = (windowAgain, await Screen());
            if (Same(window, windowAgain, _inventoryPanel!._area.GetGlobalRect()) > .999) break;
        }

        await press(JoyButton.LeftStick);
        _pad.Layers.SetFocus("bag " + weapon); await frames(3);
        var things = _pad.Canvas!.Things;
        await PadPicturesHdAsync(look, require, frames); await frames(3);
        using var page = await Screen(); await frames(3);
        using var pageAgain = await Screen();
        await Collect(); await frames(10);
        using var pageNow = await Screen();
        var looked = (RequirePadPixels(look, page, require), RequirePadPixels(look + ", garbage collected", pageNow, require));
        var panel = things.Shown.Select(thing => thing.Place).MaxBy(place => place.Position.X);
        require(looked.Item1.SequenceEqual(looked.Item2) && looked.Item1.Contains(panel) && looked.Item1.Count > 1, $"{look}: the pixels of the panel's picture and of the cells' were looked at: {looked.Item1.Count} of {things.Shown.Count}");
        GD.Print($"ARC-GPAD-6619 pad pictures looked at {look}: {looked.Item1.Count} of {things.Shown.Count}");
        var places = things.Shown.Select(thing => thing.Place).ToArray();
        var worst = places.Max(place => Changed(page, pageAgain, pageNow, place));
        require(drawn() && worst == 0, $"{look}: the pictures of the page stay after the collection: {worst:P1} of one changed, of the panel's {Changed(page, pageAgain, pageNow, panel):P1}");

        // By a key: a motion of the mouse has the window draw again, which hides a copy that went.
        await shift(); await frames(3);
        require(!drawn() && InventoryOpen, $"{look}: a key gives the original's bag back");
        await Collect(); await frames(10);
        using var windowNow = await Screen();
        // The wood of the window comes back a few levels off at 1920x1080; a picture that went or has another size is far more.
        // The half with the grid: the round view beside it shows the world, which moves.
        var bag = _inventoryPanel!._area.GetGlobalRect();
        var gone = Changed(window, windowAgain, windowNow, new(bag.Position + new Vector2(bag.Size.X * .45f, 0), new(bag.Size.X * .55f, bag.Size.Y)), 64);
        window.Dispose(); windowAgain.Dispose();
        require(gone < .001, $"{look}: the original's bag stands there as before the pad: {gone:P2} changed");

        if (!_padBagMeasured) { _padBagMeasured = true; await PadFullBagAsync(require, frames, press); }
        await press(JoyButton.LeftStick); await press(JoyButton.B);
        require(PadWorldShown(), $"{look}: B leaves the bag: {StackText()}");
    }

    // How many pictures the pad keeps, and how large they are, when the bag is full of different things and each had the focus.
    private async Task PadFullBagAsync(Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press)
    {
        var (session, data, made) = (_areaSession!, _barterData!.Value.Data!, new List<string>());
        await press(JoyButton.LeftStick);
        try
        {
            for (var (number, full) = (1, 0); number < 20000 && full < 400; number++)
            {
                if (data.Prototype(number) is not { Object: { } row } || !Enum.IsDefined((SessionItemType)row.Type)) continue;
                if (session.CreateItemForHero(session.Version, new((SessionItemType)row.Type, number, row.Name, row.Description), _ => SessionInsertVerdict.Accepted, AreaEvents.ItemScriptHost).Item is not { } item) continue;
                if (session.QueryHeroGrid().Items.Any(placed => placed.Entity == item)) { made.Add(item); full = 0; continue; }
                session.DestroyItem(session.Version, item, new ItemCondition(20, 0, 0, false));
                full++;
            }
            _inventoryPanel!.Render(InventoryView(null), _inventoryStatus); await frames(3);
            string[] bag = [.. _pad.Layers.Top.Elements().Where(element => element.Id.StartsWith("bag ", StringComparison.Ordinal)).Select(element => element.Id)];
            foreach (var id in bag) { _pad.Layers.SetFocus(id); await frames(2); }
            await PadPicturesHdAsync("full bag", require, frames);
            var things = _pad.Canvas!.Things;
            require(bag.Length > made.Count, $"the page has the things of the full bag: {bag.Length} for {made.Count} made");
            require(things.Shown.Count > bag.Length && things.Count <= Math.Max(PadThingPictures.Most, things.Shown.Count), $"the full bag is drawn within the bound: {things.Count} for {bag.Length} things");
            var size = GetViewport().GetTexture().GetSize();
            GD.Print($"ARC-GPAD-6619 pad pictures things={bag.Length} shown={things.Shown.Count} kept={things.Count} bytes={things.Bytes} view={size.X}x{size.Y} hd-copies-of-all={ItemPictures.Bytes}");
        }
        finally { foreach (var item in made) session.DestroyItem(session.Version, item, new ItemCondition(20, 0, 0, false)); }
        _inventoryPanel!.Render(InventoryView(null), _inventoryStatus); await frames(3);
    }
}
