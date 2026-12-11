using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4456 (viewer rules S1c): what an inventory host hands to the next one when a map change or a window move tears it down (ARC-DEV-075, ARC-DEV-314, ARC-DEV-1151): the record maps the resolver read (a window of the
/// main map included), the rows and weights of the items the hero holds (a window of the main map is runtime map 1 each time, so the window an item was taken from is not held afterwards and its row, which gives the item's
/// shown name, would be lost with the host: "[unknown object]"), and the carried items whose row could not be read. The viewer's <c>UnbindAreaInventory</c>/<c>BindAreaInventory</c> and the headless kit call this one carry.
/// </summary>
public sealed record AreaInventoryCarry(IReadOnlyList<AreaInventoryMap> RecordMaps, IReadOnlyDictionary<string, AreaHeldRow> HeldRows, IReadOnlyCollection<(string Entity, int Origin)> Unread)
{
    /// <summary>Nothing handed over (a fresh run, a load).</summary>
    public static AreaInventoryCarry None { get; } = new([], new Dictionary<string, AreaHeldRow>(), []);

    /// <summary>What the host being torn down hands on; the rows and the unread list only when a session still holds the items.</summary>
    public static AreaInventoryCarry Of(AreaInventoryHost leaving, GameSessionOwner? session)
    {
        ArgumentNullException.ThrowIfNull(leaving);
        return new(leaving.Resolver.Maps, session is null ? new Dictionary<string, AreaHeldRow>() : leaving.HeldRows(session), session is null ? [] : leaving.UnreadCarried(session));
    }

    /// <summary>The rows and the unread list handed to the next host (the record maps go into its record source).</summary>
    public void Hand(AreaInventoryHost next)
    {
        ArgumentNullException.ThrowIfNull(next);
        next.Retain(HeldRows);
        next.RetainUnread(Unread);
    }
}
