namespace Arcanum.Simulation.Items;

/// <summary>What gold and ammunition are counted by when two of them meet: the prototype and the coins or units (fields 0xA5 and 0x8E).</summary>
public readonly record struct ItemStack(int Prototype, int Units);

/// <summary>
/// How two stacks of gold or ammunition become one (0x462930, 0x466640; ledger AM1, R5774-1): an item that enters a holder joins the first item of the
/// holder's list with the same prototype, whatever its ammunition type, name or flags. Any other kind of item never joins (the caller gives it no stack);
/// so the finder's exception, prototype 15085, a generic item, needs no word here. Godot-free.
/// </summary>
public static class StackMergeRules
{
    /// <summary>
    /// The place in the holder's list (null: an item that is no stack) of the stack that takes the incoming one; −1 when none does. The original adds with a plain
    /// 32-bit add; a sum past the number range, which would leave a negative stack, is no merge here: the next stack is asked, else the item stays one of its own.
    /// </summary>
    public static int Target(IReadOnlyList<ItemStack?> holder, ItemStack incoming)
    {
        ArgumentNullException.ThrowIfNull(holder);
        for (var i = 0; i < holder.Count; i++)
            if (holder[i] is { } stack && stack.Prototype == incoming.Prototype && (long)stack.Units + incoming.Units <= int.MaxValue) return i;
        return -1;
    }
}
