using Arcanum.Input;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// How strongly the empty ones of the near slots are drawn on the play screen. With <see cref="PadEmptySlots.Briefly"/> they stand for <see cref="Stands"/> seconds and fade within <see cref="Fades"/>: after a page where slots
/// are filled or the hero changes, when a game begins or is loaded, and when something else lies on a slot. A press of an empty slot shows them with <see cref="PadEmptySlots.Never"/> too. The time is that of the screen, so
/// no pause of the game stops it; it begins when the play screen is seen, and a page opened meanwhile begins it anew. It reads no clock of its own.
/// </summary>
public sealed class PadEmptySlotsClock
{
    public const double Stands = 3, Fades = .5;
    // A frame that took longer, such as the first one of a game, takes no more of the time than this.
    private const double LongestFrame = .25;

    private static readonly string[] Changing = [PadPages.Of(InterfaceMode.Inventory), PadPages.BagChoice, PadPages.Of(InterfaceMode.Character), PadPages.Spells, PadPutPage.Id, PadPages.Of(InterfaceMode.Barter), PadPages.Belongings];

    private readonly string?[] _names = new string?[PadSlots.All];
    private object? _game;
    private double _last, _left;
    // The time begins when the play screen is seen next; and a press of an empty slot asked for it.
    private bool _waits, _asked;

    /// <summary>0: they are out of view, 1: as the others.</summary>
    public double Strength { get; private set; }

    /// <summary>An empty slot was pressed.</summary>
    public void Ask() => (_waits, _asked) = (true, true);

    /// <summary>One frame with the pad in hand.</summary>
    /// <param name="game">The game that is played; another one is a game that began or was loaded.</param>
    /// <param name="screen">The lowest layer, and <paramref name="top"/> the one on top.</param>
    /// <param name="seen">The near slots have their place on the screen now.</param>
    /// <param name="now">A clock in real time, in seconds.</param>
    public void Step(PadEmptySlots choice, object? game, IReadOnlyList<PadSlot> slots, string screen, string top, bool seen, double now)
    {
        ArgumentNullException.ThrowIfNull(slots);
        var seconds = Math.Clamp(now - _last, 0, LongestFrame);
        _last = now;
        var changed = !Equals(game, _game) | Array.IndexOf(Changing, screen) >= 0 | Array.IndexOf(Changing, top) >= 0;
        _game = game;
        for (var i = 0; i < _names.Length && i < slots.Count; i++)
        {
            if (_names[i] == slots[i].Name) continue;
            (_names[i], changed) = (slots[i].Name, true);
        }
        if (choice == PadEmptySlots.Always) { (_left, _waits, _asked, Strength) = (0, false, false, 1); return; }
        // The choice of a target lies over the world, where the time goes on.
        var page = screen is not (PadLayer.World or PadPages.Turn or PadPages.Choice);
        if (choice == PadEmptySlots.Never && !_asked) (_left, _waits) = (0, false);
        else _waits |= choice == PadEmptySlots.Briefly && changed || _left > 0 && page;
        if (_waits && seen) (_left, _waits) = (Stands + Fades, false);
        else _left = Math.Max(0, _left - seconds);
        _asked &= _waits || _left > 0;
        Strength = _waits ? 1 : Math.Min(1, _left / Fades);
    }
}
