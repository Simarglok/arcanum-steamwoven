using System.Diagnostics;
using Arcanum.Data.Combat;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Hotkeys;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The windows with chosen items in them (./arcanum smoke pr --stages bar --windows items): ARC_AREA_ITEM_PICTURES=PROTOTYPE,... names what the hero, the map's trader and its first container get. (ARC-UI-6180)
public partial class ViewerToolsApp
{
    private bool _itemWindowsFilled;

    /// <summary>
    /// The inventory, loot and barter windows, three quick slots and an item in the hand, each saved as PREFIX-hud-items-TAG-NAME.png, and the last given piece of armour or weapon broken; NAME-worn is the same window with
    /// the first of the given items that fits each slot on the hero's doll and the last on the other party's, never one item on both (in the picture only, nobody wears them). Of every opening one line says how long the
    /// call and the longest of the next frames took, and how many item pictures showed the original first and for how long (<see cref="ItemPictures.Swaps"/>).
    /// </summary>
    private async Task CaptureItemWindowsAsync(string tag, Func<int, Task> frames, Action<bool, string> require)
    {
        var session = _areaSession;
        require(session is not null && _inventoryHost is not null, $"[{tag}] the item windows need a session with a hero");
        for (long until = 0; _barterData is null && SmokeWaiting(ref until);) { AdoptBarterData(); await frames(1); }
        // The first opening of a container makes its stock anew, so it is opened once before it is filled.
        if (!_itemWindowsFilled && SteamwovenLootTarget() is { } first) { OpenContainerContents(first); await frames(2); EndInventory(); await frames(2); }
        if (!_itemWindowsFilled) { _itemWindowsFilled = true; await FillItemWindowsAsync(session!, SteamwovenLootTarget()?.Entity, frames, require); }
        var loot = SteamwovenLootTarget();

        async Task Open(string name, Action open, Func<bool> isOpen, Action close, Func<Task>? inside = null)
        {
            if (isOpen()) close();
            await frames(3);
            ItemPictures.Swaps = default;
            var clock = Stopwatch.StartNew();
            open();
            var call = clock.Elapsed.TotalMilliseconds;
            double longest = 0;
            for (var frame = 0; frame < 12; frame++)
            {
                clock.Restart();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                longest = Math.Max(longest, clock.Elapsed.TotalMilliseconds);
            }
            require(isOpen(), $"[{tag}] the {name} window opened");
            await WaitFramesResampledAsync(frames);
            await frames(4);
            GD.Print(FormattableString.Invariant($"ARC-UI-6180 item windows [{tag}] {name}: open {call:F1} ms, longest frame {longest:F1} ms, original shown first {ItemPictures.Swaps.Count} times, at most {ItemPictures.Swaps.LongestMilliseconds:F1} ms, kept {ItemPictures.Bytes / 1024} KB"));
            await CaptureHudAsync($"items-{tag}-{name}", frames);
            if (inside is not null) await inside();
            close();
            await frames(3);
        }

        async Task Dolls(string name, AreaInventoryGridArea area)
        {
            area.SetHeroDoll(true); area.SetBodyDoll(true);
            // Each doll has items of its own, as in play: a texture is drawn at one size only.
            var whole = area._view!.Grid.Where(item => !item.Broken).ToArray();
            var doll = DollOfGivenItems(whole);
            var others = DollOfGivenItems([.. whole.Reverse().Where(item => doll.All(slot => slot.Entity != item.Entity))]);
            area.Render(area._view with { Doll = doll, BodyDoll = others, HeroRatings = RatingsOfGivenWeapon(area._view.HeroRatings, doll), BodyRatings = RatingsOfGivenWeapon(area._view.BodyRatings, others) });
            await frames(3);
            await WaitFramesResampledAsync(frames);
            await frames(4);
            require(ReferenceEquals(area._view!.Doll, doll), $"[{tag}] the {name} window still shows the given items as worn");
            GD.Print($"ARC-UI-6179 worn pictures [{tag}] {name}: " + string.Join(' ', doll.Where(slot => slot.Entity is not null).Select(slot =>
                $"{slot.Slot}={slot.Name}:{(InventoryItemArt(slot.Entity!, worn: true) is { } art ? $"{art.GetWidth()}x{art.GetHeight()}{(art is HdInterfaceTexture { IsHd: true } ? "hd" : "")}" : "none")}")));
            await CaptureHudAsync($"items-{tag}-{name}-worn", frames);
        }

        // The trader first: nothing in that window was shown before, the longest wait for the HD pictures.
        if (SteamwovenBarter() is { } barter) await Open("barter", () => OpenBarterWindow(barter), () => BarterOpen, CloseBarterByPlayer, async () =>
        {
            await CheckHeldOverBarsAsync("barter", _barterPanel!._area, _barterPanel.SetArtLook, true, require);
            await Dolls("barter", _barterPanel._area);
        });
        else GD.Print($"ARC-UI-6180 item windows [{tag}] barter SKIP (the map has no trader)");
        await Open("inventory", () => OpenInventory(), () => InventoryOpen, EndInventory, async () =>
        {
            var area = _inventoryPanel!._area;
            if (session!.QueryHeroGrid().Items.LastOrDefault(item => item.Entity != SessionHeroGrid.GoldEntity && item.Width * item.Height > 2) is not { } item) return;
            area.PressAt(AreaInventoryGridArea.CellCentre(item.Slot));
            require(area.Held?.Entity == item.Entity, $"[{tag}] the press took {item.Entity} into the hand");
            var over = area.ScreenPointForSelfTest(new Vector2(AreaInventoryDrag.GridX - 60, AreaInventoryDrag.GridY + 120));
            GetViewport().PushInput(new InputEventMouseMotion { Position = over, GlobalPosition = over }, true);
            await WaitFramesResampledAsync(frames);
            await frames(4);
            await CaptureHudAsync($"items-{tag}-hand", frames);
            var slot = _hotkeyBarView!._slots[5];
            area.MoveAt(area.GetGlobalTransformWithCanvas().AffineInverse() * (slot.GetGlobalTransformWithCanvas() * (slot.Size / 2)) / area._scale);
            area.QueueRedraw();
            await frames(4);
            await CaptureHudAsync($"items-{tag}-hand-slot", frames);
            area.Hold(null);
            await CheckHeldOverBarsAsync("inventory", area, _inventoryPanel.SetArtLook, false, require);
            await Dolls("inventory", area);
        });
        if (PartnerDollNpc() is { } npc) await Open("body", () => OpenInventory(npc), () => InventoryOpen, EndInventory, () => Dolls("body", _inventoryPanel!._area));
        else GD.Print($"ARC-UI-6180 item windows [{tag}] body SKIP (no NPC of the map wears an item)");
        if (loot is not null) await Open("loot", () => OpenContainerContents(loot), () => ContainerLootOpen, EndInventory,
            () => CheckHeldOverBarsAsync("loot", _inventoryPanel!._area, _inventoryPanel.SetArtLook, true, require));
        else GD.Print($"ARC-UI-6180 item windows [{tag}] loot SKIP (the map has no container)");
        await CaptureHudAsync($"items-{tag}-slots", frames);
    }

    // What the given weapon asks of the hero's own strength, on either doll: the values of the installed prototype, no lent ones. (ARC-UI-6331)
    private SessionDollRatings? RatingsOfGivenWeapon(SessionDollRatings? ratings, IReadOnlyList<AreaDollSlot> doll)
    {
        var session = _areaSession!;
        if (ratings is null || doll.FirstOrDefault(slot => slot.Slot == EquipmentSlot.Weapon)?.Entity is not { } entity || session.QueryHeroAttack() is not { } hero
            || _inventoryHost!.Wearable(session, entity, _areaKitWear)?.Item is not { Weapon: not null } weapon) return ratings;
        var needed = EquipmentRules.MinimumStrength(weapon, 0, doll.Any(slot => slot is { Slot: EquipmentSlot.Shield, Entity: not null }));
        GD.Print($"ARC-UI-6331 given weapon {entity} needs strength {needed}, the hero has {hero.Combatant.Strength}");
        return ratings with { WeaponTooHeavy = DollRatings.TooHeavy(needed, hero.Combatant.Strength), WeaponMinimumStrength = needed };
    }

    // The nine slots with the first of the hero's given items that fits each.
    private AreaDollSlot[] DollOfGivenItems(IReadOnlyList<AreaGridItem> grid)
    {
        var doll = new Dictionary<EquipmentSlot, AreaDollSlot>();
        foreach (var item in grid)
        {
            if (HeroItemKind(_areaSession!, item.Entity) is not { } kind || _barterData?.Data?.Prototype(kind.Prototype) is not { Item.PaperDollArt: not null } facts) continue;
            var slot = facts.Object.Type == CombatFieldReader.WeaponType ? EquipmentSlot.Weapon : CombatItemArt.Coverage(facts.Item.InventoryArt) switch
            {
                0 => EquipmentSlot.Armor, 1 => EquipmentSlot.Shield, 2 => EquipmentSlot.Helmet, 3 => EquipmentSlot.Gauntlets, 4 => EquipmentSlot.Boots, 5 => EquipmentSlot.Ring1, _ => EquipmentSlot.Medallion,
            };
            if (!doll.TryAdd(slot, new(slot, item.Entity, item.Name)) && slot == EquipmentSlot.Ring1) doll.TryAdd(EquipmentSlot.Ring2, new(EquipmentSlot.Ring2, item.Entity, item.Name));
        }
        return [.. Enum.GetValues<EquipmentSlot>().Select(slot => doll.GetValueOrDefault(slot) ?? new(slot, null, null))];
    }

    private async Task FillItemWindowsAsync(GameSessionOwner session, string? container, Func<int, Task> frames, Action<bool, string> require)
    {
        var facts = _barterData?.Data;
        require(facts is not null, "the item windows need the item prototypes");
        var numbers = (System.Environment.GetEnvironmentVariable("ARC_AREA_ITEM_PICTURES") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(int.Parse).ToArray();
        require(numbers.Length > 0, "ARC_AREA_ITEM_PICTURES names the prototypes to show");
        var trader = _conversationHost is { } host
            ? Enumerable.Range(0, host.Speakers.Count).Select(index => (Id: AreaConversationState.EntityId(host.Speakers[index].Row), Index: index))
                .FirstOrDefault(row => BarterModel(host, row.Id, row.Index, substitute: true, "ARC-UI-6180 item windows").Barter is not null).Id
            : null;
        var made = new List<(string Entity, SessionItemKind Kind)>();
        foreach (var number in numbers)
        {
            if (facts!.Prototype(number) is not { Object: { } row } || !Enum.IsDefined((SessionItemType)row.Type)) { GD.Print($"ARC-UI-6180 item windows: prototype {number} is no item"); continue; }
            var kind = new SessionItemKind((SessionItemType)row.Type, number, row.Name, row.Description);
            if (container is not null)
            {
                var spare = session.CreateItemForHero(session.Version, kind, AreaInventoryHost.DiagnosticInsertCheck, AreaEvents.ItemScriptHost);
                var put = spare.Item is { } stored ? session.GiveItemToContainer(session.Version, container, stored, AreaInventoryHost.DiagnosticInsertCheck, scripts: AreaEvents.ItemScriptHost) : spare;
                if (session.QueryHolderItems(container)?.Any(item => item.Entity == spare.Item) != true)
                    GD.Print($"ARC-UI-6180 item windows: prototype {number} is not in the container ({spare.Disposition} {spare.Failure}, {put.Disposition} {put.Failure} {put.Verdict})");
            }
            var own = session.CreateItemForHero(session.Version, kind, _inventoryHost!.InsertCheck, AreaEvents.ItemScriptHost);
            if (own.Item is { } entity && session.QueryHeroGrid().Items.Any(item => item.Entity == entity)) made.Add((entity, kind));
            if (trader is not null) _ = session.AddItemToNpc(session.Version, trader, kind, AreaInventoryHost.DiagnosticInsertCheck);
        }
        GD.Print($"ARC-UI-6180 item windows: the hero holds {made.Count} of {numbers.Length} (trader {trader ?? "none"}, container {container ?? "none"})");
        var grid = session.QueryHeroGrid().Items.ToDictionary(item => item.Entity);
        var slot = 1;
        foreach (var small in made.Where(item => grid[item.Entity] is { Width: 1, Height: 1 }).Take(3)) session.AssignHotkey(session.Version, slot++, HotkeyEntry.ForItem(small.Entity));
        if (made.LastOrDefault(item => item.Kind.Type is SessionItemType.Weapon or SessionItemType.Armor).Entity is { } broken)
            _ = session.DamageItem(session.Version, broken, new ItemCondition(20, 0, 0, false), ItemDurabilityLimits.MaxDamageStep);
        await frames(3);
    }
}
