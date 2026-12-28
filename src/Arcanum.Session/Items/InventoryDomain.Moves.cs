using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

// Items that change hands: between the hero, the lists of NPCs and containers and the ground, new ones and destroyed ones. Each item is in one place, and an item that is not where its map's data put it is recorded
// as taken, so that no seed shows it there. Who carries what decides how fast an NPC walks, so the session is told before an NPC's list changes.
internal sealed partial class InventoryDomain
{
    /// <summary>Whom to tell before something an NPC carries changes: the NPC whose added list does, the item of a map's data that leaves its place or comes back to it, the stack whose units are written.</summary>
    internal void WatchLoads(Action<string> npcList, Action<string> mapItem, Action<SessionAmmoRecord> stack)
    {
        NpcListChanging = npcList;
        Taken.Changing = mapItem;
        StackChanging = stack;
    }

    private Action<string>? _leavesContainer;

    /// <summary>Whom to tell the item that leaves the list the session keeps of a container: a junk pile's item no longer decays.</summary>
    internal void WatchContainers(Action<string> leaves) => _leavesContainer = leaves;

    // ---- from the hero ----

    /// <summary>The item leaves the hero's kit, taken or made items. Returns the record it lies on the ground with, once <see cref="LayOnGround"/> is told.</summary>
    internal SessionPlacedItem TakeFromHero(string entity, SessionMapId map, CellCoord cell)
    {
        var placed = Hero.KitItem(entity) is { } kit ? new SessionPlacedItem(entity, kit.Kind, SessionPlacedSource.Kit, null, map, cell)
            : Hero.PcItem(entity) is { } pc ? new(entity, pc.Kind, SessionPlacedSource.Pc, pc.Origin, map, cell)
            : Hero.MadeItem(entity) is { } made ? new(entity, made.Kind, SessionPlacedSource.Made, null, map, cell, made.Complexity)
            : throw new InvalidOperationException("PLACED_ITEM_NOT_HELD");
        Hero.Remove(entity);
        return placed;
    }

    /// <summary>The hero hands an item over: it joins the end of the holder's list and stays taken.</summary>
    internal void GiveFromHero(string holder, SessionMadeItem item, bool container)
    {
        Hero.Remove(item.Entity);
        if (container) AddToContainer(holder, item);
        else AddToNpc(holder, item);
    }

    /// <summary>A kit item (no origin) or one of a map's data in a holder's list remembers where it came from, so that it returns there when the hero gets it back.</summary>
    internal void RememberOrigin(string item, SessionMapId? origin) => Hero.SetGiven(new(item, origin));

    // ---- from the ground and the map ----

    /// <summary>An NPC picks up an item the session keeps on the ground; <see cref="AddToNpc"/> then gives it a place in the list.</summary>
    internal void PickUpForNpc(SessionPlacedItem placed)
    {
        Hero.Remove(placed.Entity);
        if (placed.Source is SessionPlacedSource.Kit or SessionPlacedSource.Pc) RememberOrigin(placed.Entity, placed.Origin);
    }

    /// <summary>An item of a map's data leaves its place for the list of a holder that did not have it.</summary>
    internal void TakeFromMapForHolder(string item, SessionMapId origin, SessionItemWeight facts)
    {
        TakeFromMap(item, facts);
        RememberOrigin(item, origin);
    }

    /// <summary>The place of an item of a map's data, before it is taken, stays known as the last one it lay on.</summary>
    internal void NoteLastDrop(string entity, CellCoord cell) => Hero.NoteLastDrop(entity, cell);

    // ---- to the ground ----

    /// <summary>The item lies on the ground, last of those that do.</summary>
    internal void LayOnGround(SessionPlacedItem placed) => Hero.AddPlaced(placed);

    /// <summary>An item the session added to a holder's list lies on the ground; it is no longer given to anybody.</summary>
    internal void LayFromHolder(SessionPlacedItem placed)
    {
        RemoveFromNpc(placed.Entity);
        Hero.TakeGiven(placed.Entity);
        Hero.AddPlaced(placed);
    }

    /// <summary>An item a holder had from its map's data lies on the ground, with its weight and, for a stack, its units.</summary>
    internal void LayFromMap(SessionPlacedItem placed, SessionItemWeight facts, SessionAmmoRecord? stack = null)
    {
        ForgetSlot(placed.Entity);
        TakeFromMap(placed.Entity, facts);
        if (stack is { } units) AddStack(units);
        Hero.AddPlaced(placed);
    }

    /// <summary>An item on the ground lies on another cell now, the last of the items there.</summary>
    internal void MoveOnGround(SessionPlacedItem placed, CellCoord cell) => Hero.MovePlaced(placed with { Cell = cell });

    // ---- new and destroyed items ----

    /// <summary>A new item is in a holder's list from the start.</summary>
    internal void MakeInHolder(string holder, SessionMadeItem item, bool container)
    {
        if (container) AddToContainer(holder, item);
        else AddToNpc(holder, item);
        Taken.Add(item.Entity);
    }

    /// <summary>A new item lies on the ground from the start.</summary>
    internal void MakeOnGround(SessionPlacedItem placed)
    {
        Hero.AddPlaced(placed);
        Taken.Add(placed.Entity);
    }

    /// <summary>A made item an old save kept without its complexity has the one of its prototype, wherever it is held.</summary>
    internal void LearnComplexity(SessionMadeItem item, int complexity)
    {
        var known = item with { Complexity = complexity };
        if (!Hero.ReplaceMade(known)) Lists.Replace(known);
    }

    /// <summary>The same for a made item on the ground.</summary>
    internal void LearnComplexity(SessionPlacedItem placed, int complexity) => Hero.ReplacePlaced(placed with { Complexity = complexity });

    /// <summary>The item is destroyed: out of every list, its slot, its pile and the ground, with its units or coins, its marks and where it came from; no seed shows it again.
    /// With <paramref name="keepScript"/> its script slots and weight stay for the script that still runs on it.</summary>
    internal void Destroy(string entity, bool keepScript)
    {
        Hero.Remove(entity);
        Hero.ForgetLastDrop(entity);
        RemoveFromNpc(entity);
        // ARC-WORLD-103: a deleted item an NPC wore is worn no more.
        Unwear(entity);
        // ARC-WORLD-066: a deleted ammunition stack is gone with its units; ARC-WORLD-071: a gold pile with its coins, a given item with
        // its origin.
        ForgetStack(entity);
        Hero.TakeGiven(entity);
        ForgetMarks(entity);
        if (!keepScript) ForgetScriptsAndWeight(entity);
        // ARC-WORLD-063: a deleted item leaves its junk pile.
        Objects.LeaveItem(entity);
        // Taken hides an item from every seed view and from pickup and loot.
        Taken.Add(entity);
    }

    /// <summary>A destroyed made item leaves no record: no seed lists it, so nothing has to hide it. Only its number stays used.</summary>
    internal void ForgetDiscarded(string entity, int number)
    {
        Taken.Remove(entity);
        ForgetSlot(entity);
        LastDiscardedMade = Math.Max(LastDiscardedMade, number);
    }
}
