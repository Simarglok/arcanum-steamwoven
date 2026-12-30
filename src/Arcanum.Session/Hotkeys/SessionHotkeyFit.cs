using Arcanum.Simulation.Hotkeys;

namespace Arcanum.Session;

/// <summary>Why an entry cannot lie on a slot of the hotkey bar.</summary>
public enum HotkeyRefusal
{
    None, NoHero,
    /// <summary>The hero does not hold the thing.</summary>
    NotHeld,
    /// <summary>The hero wears the thing or has it in the hand.</summary>
    Worn,
    GoldOrAmmunition,
    /// <summary>The thing, or another one of its kind, lies on another slot.</summary>
    KindOnAnotherSlot,
}

/// <summary>What the hotkey bar takes from outside: the one rule for a drop of the mouse, a key and the gamepad. The mouse and the window's keys
/// also refuse a second thing of a kind over the slot that holds the first (<see cref="GameSessionOwner.QueryHotkeyHoldsSameKind"/>).</summary>
internal static class SessionHotkeyFit
{
    /// <summary>Why <paramref name="entry"/> cannot lie on <paramref name="slot"/>. A spell and a skill always can, a spell of a thing while the hero holds the thing.</summary>
    /// <param name="kindOf">The kind of a thing the hero holds; null for another one.</param>
    /// <param name="worn">The hero wears the thing.</param>
    public static HotkeyRefusal Of(int slot, HotkeyEntry entry, bool hasHero, IReadOnlyList<HotkeyEntry> hotkeys, Func<string, SessionItemKind?> kindOf, Func<string, bool> worn)
    {
        if (!hasHero) return HotkeyRefusal.NoHero;
        if (entry.Item is not { } item) return HotkeyRefusal.None;
        if (kindOf(item) is not { } kind) return HotkeyRefusal.NotHeld;
        if (entry.Kind != HotkeyKind.Item) return HotkeyRefusal.None;
        if (worn(item)) return HotkeyRefusal.Worn;
        if (kind.Type is SessionItemType.Ammo or SessionItemType.Gold) return HotkeyRefusal.GoldOrAmmunition;
        return Enumerable.Range(0, hotkeys.Count).Any(i => i != slot && hotkeys[i] is { Kind: HotkeyKind.Item, Item: { } other } && (other == item || kind.Prototype != GameSessionOwner.NoSpareLookupPrototype && kindOf(other)?.Prototype == kind.Prototype))
            ? HotkeyRefusal.KindOnAnotherSlot : HotkeyRefusal.None;
    }

    /// <summary>The refusal as the session answers it.</summary>
    public static GameSessionFailure Failure(HotkeyRefusal refusal) => refusal switch
    {
        HotkeyRefusal.None => GameSessionFailure.None, HotkeyRefusal.NoHero => GameSessionFailure.HotkeysUnavailable, HotkeyRefusal.GoldOrAmmunition => GameSessionFailure.InvalidHotkey, _ => GameSessionFailure.ItemNotAvailable,
    };
}
