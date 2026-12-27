using Arcanum.Input;
using Arcanum.Session;
using Arcanum.World;
using GamepadLab.Core;

namespace Arcanum.Presentation.Focus;

/// <summary>What the inventory window shows now, as far as the pad's places depend on it. A button's size is its art's; null while it is not drawn.</summary>
public sealed record InventoryFocusState(AreaInventoryView View, AreaInventoryMode Mode)
{
    public AreaInventoryHeld? Held { get; init; }
    public int Scroll { get; init; }
    public int ScrollMax { get; init; }
    public bool HeroDoll { get; init; }
    public bool PartnerDoll { get; init; }
    public (int Width, int Height)? Arrange { get; init; }
    public (int Width, int Height)? TakeAll { get; init; }
    /// <summary>The sizes of the doll and bag buttons, one pair for both sides.</summary>
    public ((int Width, int Height) Doll, (int Width, int Height) Bag)? Toggles { get; init; }
    public bool HeroToggles { get; init; }
    public bool PartnerToggles { get; init; }
}

/// <summary>
/// The pad's places in the inventory, loot, steal and contents windows, made of the hit regions the mouse uses (<see cref="AreaInventoryDrag"/>, <see cref="AreaLootArtLayout"/>,
/// <see cref="AreaHeroDollToggle"/>, <see cref="AreaStatHotSpots"/>). With empty hands the places are the items and the buttons; with an item in hand they are the cells and slots it may be put on
/// and the drop and use boxes. The two sections are the window's two sides.
/// </summary>
public static class InventoryFocus
{
    /// <summary>The window's left side (the hero's doll in the own window, else the holder) and its right side (the pack).</summary>
    public const string Left = "left", Right = "right";
    private const string HolderItem = "holder:item:", HolderCell = "holder:cell:";
    private const int Cell = AreaInventoryDrag.CellPixels;

    public static FocusMap Map(InventoryFocusState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        // The first target is where the pad starts: the pack in the own window, the holder in the others.
        return new(state.Mode == AreaInventoryMode.Own ? [.. Pack(state), .. OwnDoll(state)] : [.. Holder(state), .. HeroSide(state)]);
    }

    /// <summary>
    /// The holder's grid shows eight of its rows. A step up or down that would leave the shown rows scrolls to the next hidden item instead (with an item in hand: by one row); null when nothing is
    /// hidden that way.
    /// </summary>
    public static (int Scroll, string Id)? Beyond(InventoryFocusState state, FocusMap map, FocusTarget from, FocusDirection direction)
    {
        ArgumentNullException.ThrowIfNull(state); ArgumentNullException.ThrowIfNull(map); ArgumentNullException.ThrowIfNull(from);
        if (direction is not (FocusDirection.Up or FocusDirection.Down) || !InHolderGrid(from) || map.Neighbour(from, direction) is { } shown && InHolderGrid(shown)) return null;
        var down = direction == FocusDirection.Down;
        if (state.Held is not null)
        {
            var scroll = state.Scroll + (down ? 1 : -1);
            var cell = int.Parse(from.Id.AsSpan(HolderCell.Length), System.Globalization.CultureInfo.InvariantCulture) + (down ? 1 : -1) * AreaLootArtLayout.Columns;
            return scroll < 0 || scroll > state.ScrollMax ? null : (scroll, HolderCell + Number(cell));
        }
        var hidden = state.View.LootGrid.Where(item => AreaLootArtLayout.ItemRect(item, state.Scroll) is null && (Row(item) >= state.Scroll) == down);
        var next = (down ? hidden.OrderBy(Row) : hidden.OrderByDescending(item => Row(item) + item.Height))
            .ThenBy(item => Math.Abs(AreaLootArtLayout.FullRect(item, state.Scroll).X + Cell / 2.0 - from.Point.X)).FirstOrDefault();
        if (next is null) return null;
        var shownAt = ScrollToShow(state, next);
        return AreaLootArtLayout.ItemRect(next, shownAt) is null ? null : (shownAt, HolderItem + next.Entity);
    }

    /// <summary>The scroll at which the target is shown whole: the item the pad stands on is lifted by its first cell.</summary>
    public static int ScrollFor(InventoryFocusState state, FocusTarget target)
    {
        ArgumentNullException.ThrowIfNull(state); ArgumentNullException.ThrowIfNull(target);
        return target.Id.StartsWith(HolderItem, StringComparison.Ordinal) && state.View.LootGrid.FirstOrDefault(item => HolderItem + item.Entity == target.Id) is { } item
            ? ScrollToShow(state, item) : state.Scroll;
    }

    private static int ScrollToShow(InventoryFocusState state, AreaLootGridItem item)
    {
        var last = Row(item) + item.Height - AreaLootArtLayout.ShownRows;
        return Math.Clamp(Row(item) < state.Scroll ? Row(item) : Math.Max(state.Scroll, Math.Min(last, Row(item))), 0, state.ScrollMax);
    }

    private static int Row(AreaLootGridItem item) => item.Location / AreaLootArtLayout.Columns;

    private static bool InHolderGrid(FocusTarget target) => target.Id.StartsWith(HolderItem, StringComparison.Ordinal) || target.Id.StartsWith(HolderCell, StringComparison.Ordinal);

    private static IEnumerable<FocusTarget> Pack(InventoryFocusState state)
    {
        const float left = AreaInventoryDrag.GridX, top = AreaInventoryDrag.GridY;
        if (state.Held is not null)
            for (var cell = 0; cell < SessionHeroGrid.Columns * SessionHeroGrid.Rows; cell++)
                yield return Place("hero:cell:" + Number(cell), Right, (left + cell % SessionHeroGrid.Columns * Cell, top + cell / SessionHeroGrid.Columns * Cell, Cell, Cell));
        else
            foreach (var item in state.View.Grid)
                yield return Item("hero:item:" + item.Entity, Right,
                    (left + item.Slot % SessionHeroGrid.Columns * Cell, top + item.Slot / SessionHeroGrid.Columns * Cell, item.Width * Cell, item.Height * Cell));
        foreach (var target in Buttons(state)) yield return target;
    }

    private static IEnumerable<FocusTarget> Buttons(InventoryFocusState state)
    {
        if (state.Held is null)
        {
            if (state.Arrange is { } arrange) yield return Place("hero:arrange", Right, Sized(AreaInventoryArtLayout.ArrangeButton, arrange));
        }
        else if (state.Mode != AreaInventoryMode.Contents)
        {
            yield return Place("hero:use-box", Right, (AreaInventoryDrag.IconX, AreaInventoryDrag.UseIconY, AreaInventoryDrag.IconWidth, AreaInventoryDrag.IconHeight));
            yield return Place("hero:drop-box", Right, (AreaInventoryDrag.IconX, AreaInventoryDrag.DropIconY, AreaInventoryDrag.IconWidth, AreaInventoryDrag.IconHeight));
        }
    }

    private static IEnumerable<FocusTarget> OwnDoll(InventoryFocusState state) =>
        Slots("hero", Left, state.View.Doll, state.Held, AreaInventoryDrag.SlotRects.Select(entry => (entry.Key, entry.Value))).Concat(HeroLines(state, Left));

    private static IEnumerable<FocusTarget> HeroSide(InventoryFocusState state)
    {
        if (state.HeroDoll)
        {
            foreach (var target in Slots("hero", Right, state.View.Doll, state.Held, AreaHeroDollToggle.SlotRects.Select(entry => (entry.Key, entry.Value)))) yield return target;
            foreach (var target in Buttons(state).Concat(HeroLines(state, Right))) yield return target;
        }
        else foreach (var target in Pack(state)) yield return target;
        if (state is { HeroToggles: true, Held: null, Toggles: { } size })
        {
            yield return Place("hero:doll", Right, Sized(AreaHeroDollToggle.DollButton, size.Doll));
            yield return Place("hero:bag", Right, Sized(AreaHeroDollToggle.BagButton, size.Bag));
        }
    }

    private static IEnumerable<FocusTarget> Holder(InventoryFocusState state)
    {
        if (state.PartnerDoll)
        {
            var rects = AreaLootArtLayout.BodySlotRects.Select(entry => (entry.Key, ((float)entry.Value.X, (float)entry.Value.Y, (float)entry.Value.Width, (float)entry.Value.Height)));
            foreach (var target in Slots("holder", Left, state.View.BodyDoll, state.Held, rects)) yield return target;
            if (state.Held is null)
            {
                yield return Place("holder:weapon-lines", Left, AreaStatHotSpots.PartnerWeaponSpot);
                yield return Place("holder:armour-lines", Left, AreaStatHotSpots.PartnerArmourSpot);
            }
        }
        else if (state.Held is not null)
            for (var place = 0; place < AreaLootArtLayout.Columns * AreaLootArtLayout.ShownRows; place++)
                yield return Place(HolderCell + Number(place + state.Scroll * AreaLootArtLayout.Columns), Left,
                    (AreaLootArtLayout.GridX + place % AreaLootArtLayout.Columns * Cell, AreaLootArtLayout.GridY + place / AreaLootArtLayout.Columns * Cell, Cell, Cell));
        else
            foreach (var item in state.View.LootGrid)
                if (AreaLootArtLayout.ItemRect(item, state.Scroll) is { } rect) yield return Item(HolderItem + item.Entity, Left, rect);
        if (state.Held is not null) yield break;
        if (state.TakeAll is { } takeAll) yield return Place("holder:take-all", Left, Sized(AreaLootArtLayout.TakeAll, takeAll));
        if (state is { PartnerToggles: true, Toggles: { } size })
        {
            yield return Place("holder:doll", Left, Sized(AreaLootArtLayout.DollButton, size.Doll));
            yield return Place("holder:bag", Left, Sized(AreaLootArtLayout.BagButton, size.Bag));
        }
    }

    // An empty slot is a place only for an item in hand.
    private static IEnumerable<FocusTarget> Slots(string side, string section, IReadOnlyList<AreaDollSlot> doll, AreaInventoryHeld? held,
        IEnumerable<(Arcanum.Simulation.Equipment.EquipmentSlot Slot, (float X, float Y, float Width, float Height) Rect)> rects) =>
        rects.Where(entry => held is not null || doll.Any(slot => slot.Slot == entry.Slot && slot.Entity is not null))
            .Select(entry => Place($"{side}:slot:{entry.Slot}", section, entry.Rect));

    private static IEnumerable<FocusTarget> HeroLines(InventoryFocusState state, string section) => state.Held is not null ? [] :
    [
        Place("hero:weapon-lines", section, AreaStatHotSpots.HeroSpot(state.Mode, weapon: true)),
        Place("hero:armour-lines", section, AreaStatHotSpots.HeroSpot(state.Mode, weapon: false)),
    ];

    private static (float, float, float, float) Sized((int X, int Y) at, (int Width, int Height) size) => (at.X, at.Y, size.Width, size.Height);

    private static FocusTarget Place(string id, string section, (float X, float Y, float Width, float Height) rect) => new(id, section, new(rect.X, rect.Y, rect.Width, rect.Height));

    // An item is pressed at its first cell, so in the hand it stands with that cell on the cell it is put on.
    private static FocusTarget Item(string id, string section, (float X, float Y, float Width, float Height) rect) =>
        new(id, section, new(rect.X, rect.Y, rect.Width, rect.Height), new Vec2(rect.X + Cell / 2.0, rect.Y + Cell / 2.0));

    private static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
