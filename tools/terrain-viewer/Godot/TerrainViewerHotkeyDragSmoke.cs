using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Hotkeys;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>ARC-UI-5392: the variant "hotkeydrag" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS): the dragged pictures' three looks at each size of ARC_STEAMWOVEN_SIZES, with ARC_STEAMWOVEN_BIGBUTTONS=1 and ARC_AREA_BAR_CAPTURE.</summary>
    private async Task CaptureHotkeyDragLooksAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        require(BigButtonsOn && _areaSession is not null && _hotkeyBarView is not null, "the variant hotkeydrag needs ARC_STEAMWOVEN_BIGBUTTONS=1, a session and the bar");
        var hudWasShown = _hud?.Visible ?? false;
        if (_hud is not null) _hud.Visible = false;
        try
        {
            foreach (var size in SteamwovenSizes())
            {
                window.ContentScaleSize = size;
                await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                panel.Relayout();
                await WaitFramesResampledAsync(frames);
                await CheckHotkeyDragPictureAsync(_areaSession!, _hotkeyBarView!, frames, require, $"kit-{size.X}x{size.Y}", size, panel);
            }
        }
        finally { if (_hud is not null) _hud.Visible = hudWasShown; }
    }

    /// <summary>
    /// ARC-UI-5392 (HK15, CU7): a right press on a slot shows on the pointer the item's inventory art with its top-left (2, 2) units left of and above the pointer, whatever icon the slot shows, and the
    /// cursor art's top-left on the pointer; a skill entry keeps its slot's icon, centred. Checked for an item larger than a slot and one that fits it (what the hero holds), and a skill; every drag ends on its own slot.
    /// With <paramref name="size"/> and ARC_STEAMWOVEN_BIGBUTTONS=1 each is captured in the three looks (<see cref="CaptureBigButtonStatesAsync"/>), <paramref name="spell"/> too.
    /// </summary>
    private async Task CheckHotkeyDragPictureAsync(GameSessionOwner session, AreaHotkeyBarView view, Func<int, Task> frames, Action<bool, string> require, string tag = "", Vector2I size = default, AreaGameBarPanel? panel = null, int spell = 0)
    {
        const int Slot = 3;
        var looks = panel is not null && BigButtonsOn && size != default;
        var before = session.QueryHotkeys().Entries[Slot];
        var items = session.QueryHeroKit().Select(kit => (kit.Entity, kit.Kind)).Concat(session.QueryPcInventory().Select(pc => (pc.Entity, pc.Kind)))
            .Where(item => item.Kind.Type is not (SessionItemType.Ammo or SessionItemType.Gold))
            .Select(item => (item.Entity, Size: InventoryItemArtSize(session, item.Entity, item.Kind))).Where(item => item.Size is not null).ToArray();
        // A worn item takes no slot: an unworn one is taken first, else a worn piece (not the weapon) comes off for the check and goes back on after it.
        var worn = session.QueryEquipment().Worn.ToDictionary(piece => piece.Entity, piece => piece.Slot, StringComparer.Ordinal);
        items = [.. items.Where(item => !worn.TryGetValue(item.Entity, out var at) || at != EquipmentSlot.Weapon).OrderBy(item => worn.ContainsKey(item.Entity))];
        var large = items.Where(item => !HotkeyBarRules.ItemShowsInventoryArt((int)item.Size!.Value.Width, (int)item.Size.Value.Height))
            .Select(item => item.Entity).FirstOrDefault();
        var small = items.Where(item => HotkeyBarRules.ItemShowsInventoryArt((int)item.Size!.Value.Width, (int)item.Size.Value.Height)).Select(item => item.Entity).FirstOrDefault();
        if (looks)
        {
            // For the pictures: a large armour and a small one made for the hero, whatever the hero holds.
            string Made(Func<uint, uint, bool> fits)
            {
                for (var prototype = 8000; prototype < 8500; prototype++)
                {
                    var kind = new SessionItemKind(SessionItemType.Armor, prototype, 0, 0);
                    if (InventoryItemIcons()?.InventoryFrame(kind, null).Frame is not { } frame || !fits((uint)frame.Width, (uint)frame.Height)) continue;
                    if (session.CreateItemForHero(session.Version, kind, _ => SessionInsertVerdict.Accepted) is { Disposition: GameSessionDisposition.Changed, Item: { } made }) return made;
                }
                throw new InvalidOperationException("ARC-UI-5392 hotkey-drag smoke: no armour of that size");
            }
            large = Made((width, height) => width is > 64 and <= 100 && height is > 90 and <= 130);
            small = Made((width, height) => width <= 32 && height <= 32);
        }
        require(large is not null, $"the hero holds an item whose art is larger than a slot ({items.Length} items)");
        var entries = new List<(string Name, HotkeyEntry Entry)> { ("large", HotkeyEntry.ForItem(large!)) };
        if (small is not null) entries.Add(("small", HotkeyEntry.ForItem(small)));
        entries.Add(("skill", HotkeyEntry.ForSkill(SkillBarButton.Prowling)));
        if (looks) entries.Add(("spell", HotkeyEntry.ForSpell(spell)));

        void Button(bool pressed)
        {
            var at = view.SlotCentreForSelfTest(Slot); // viewport coordinates, for a window scaled down by the content scale
            GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
            GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = pressed, Position = at, GlobalPosition = at, ButtonMask = pressed ? MouseButtonMask.Right : 0 }, true);
        }
        // The pointer over the play view, left of the slot's middle.
        var pointer = new Vector2(HotkeyBarRules.SlotX[Slot], -110);
        var cursor = new TextureRect { Name = "SmokeCursor", MouseFilter = Control.MouseFilterEnum.Ignore, ZIndex = 2, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, Visible = false };
        view.AddChild(cursor);
        var lent = new List<string>();
        try
        {
            foreach (var (name, entry) in entries)
            {
                if (entry is { Kind: HotkeyKind.Item, Item: { } piece } && worn.TryGetValue(piece, out var place))
                {
                    require(session.Unequip(session.Version, place, _ => SessionInsertVerdict.Accepted).Disposition == GameSessionDisposition.Changed, $"{piece} taken off for the {name} entry");
                    lent.Add(piece);
                }
                if (name == "spell") require(HotkeyIcon(entry) is { Length: > 0 }, "the spell has an icon");
                else require(session.AssignHotkey(session.Version, Slot, entry).Disposition == GameSessionDisposition.Changed, $"the {name} entry goes on slot {Slot}");
                await frames(2);
                var icon = HotkeyIcon(entry) is { Length: > 0 } drawn ? drawn[0] : null;
                view._pointerForSelfTest = view.GetGlobalTransformWithCanvas() * pointer;
                if (name == "spell")
                {
                    // The picture alone: the hero knows no spell here, so the session takes no such entry.
                    view.SetDrag(true, icon, icon!.GetSize() / 2);
                }
                else Button(true);
                await frames(3);
                var item = entry.Kind == HotkeyKind.Item;
                var picture = item ? InventoryItemArt(entry.Item!) : icon;
                var hot = item ? new Vector2(2, 2) : picture!.GetSize() / 2;
                require(picture is not null && view._ghost.Visible && ReferenceEquals(view._ghost.Texture, picture), $"the {name} entry's drag shows its {(item ? "inventory art" : "icon")} (picture {picture is not null}, shown {view._ghost.Visible}, dragging {_hotkeyDrag is not null})");
                require(view._ghost.Size.IsEqualApprox(picture!.GetSize()) && view._ghost.Position.DistanceTo(pointer - hot) < 0.01f, $"the {name} picture is {picture.GetSize()} with the pointer at {hot} (got {view._ghost.Size} at {view._ghost.Position})");
                if (name == "large") require(!ReferenceEquals(picture, icon) && picture.GetSize().X * picture.GetSize().Y > HotkeyBarRules.IconSize * HotkeyBarRules.IconSize, $"the large item's picture is not its slot's icon ({picture.GetSize()})");
                if (name != "spell") require(view.IconForSelfTest(Slot) is null && _hotkeyDrag is not null, "the slot is empty while its entry is dragged");
                if (_cursorShown is not null) require(_cursorAtCorner == item, $"the cursor art's {(item ? "top-left" : "hot point")} is on the pointer for the {name} entry");
                if (looks)
                {
                    var frame = CursorContent()!.Art[AreaCursorArt.Gauntlet].Frames[0];
                    cursor.Texture = ImageTexture.CreateFromImage(Image.CreateFromData(frame.Width, frame.Height, false, Image.Format.Rgba8, frame.Rgba));
                    // The looks: as built, as it was (the slot's icon centred, the cursor's own hot point) and the original's reading of 0x57E5D0 (one 800 x 600 surface, so the cursor scales with it).
                    void Pose()
                    {
                        var original = _originalCompositionForced == true;
                        var now = AreaKitFlatFaces.SuppressedForSelfTest.Contains(HotkeyBarRules.SlotArt);
                        view._pointerForSelfTest = view.GetGlobalTransformWithCanvas() * pointer;
                        if (now) view.SetDrag(true, icon, icon!.GetSize() / 2);
                        else view.SetDrag(true, picture, original && !item ? new Vector2(16, 31) : hot);
                        var unit = original ? 1 : 1 / view.GetGlobalTransformWithCanvas().Scale.X;
                        cursor.Size = new Vector2(frame.Width, frame.Height) * unit;
                        cursor.Position = pointer - (item && !now ? Vector2.Zero : new Vector2(frame.HotX, frame.HotY) * unit);
                        cursor.Visible = !original || item;
                    }
                    var target = new BigButtonTarget("hotkeydrag", name, HotkeyBarRules.SlotArt, new Rect2(pointer.X - 36, pointer.Y - 36, 150, 160), point => view.GetGlobalTransformWithCanvas() * point, _ => { }, (_, _) => { }, Pose);
                    await CaptureBigButtonStatesAsync(tag, size, panel!, target, frames, require, ["idle"], whole: name == "large");
                    cursor.Visible = false;
                }
                view._pointerForSelfTest = null;
                if (name == "spell") view.SetDrag(false, null);
                else
                {
                    Button(false);
                    require(_hotkeyDrag is null && session.QueryHotkeys().Entries[Slot] == entry, $"the {name} entry dropped on its own slot stays there: {_hotkeyNotice}");
                }
                await frames(2);
                require(!view._ghost.Visible, "the picture goes with the drag");
                if (_cursorShown is not null) require(!_cursorAtCorner, "the cursor's own hot point is back on the pointer");
            }
            session.ClearHotkey(session.Version, Slot);
            foreach (var piece in lent) require(WearFromHotkey(session, piece, worn[piece]) is null, $"{piece} worn again");
            GD.Print($"ARC-UI-5392 native-smoke hotkey-drag PASS {tag} large={large} small={small ?? "-"} entries={string.Join(",", entries.Select(entry => entry.Name))}");
        }
        finally
        {
            view._pointerForSelfTest = null;
            cursor.QueueFree();
            if (_hotkeyDrag is not null) HideHotkeyBar();
            session.ClearHotkey(session.Version, Slot);
            if (!before.IsEmpty) session.AssignHotkey(session.Version, Slot, before);
            // The items made for the pictures lit the bar's Inventory button; the window's opening puts it out.
            if (looks) { OpenInventory(); await frames(2); EndInventory(); }
            await frames(1);
        }
    }
}
