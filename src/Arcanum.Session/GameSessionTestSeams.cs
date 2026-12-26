using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;

namespace Arcanum.Session;

/// <summary>
/// The states of a session that only its own run reaches and a test has to stand in: inside an event pass, inside the spell system, an
/// item the break ruined, an NPC the session dressed. Only tests call these members; they name the state, so the field that holds it can
/// move (ARC-DEV-5898).
/// </summary>
public sealed partial class GameSessionOwner
{
    /// <summary>Until the result is disposed the session answers as inside a <see cref="ProcessEvents"/> pass over this world. No event fires.</summary>
    internal IDisposable InsideEventPassForTests(ISessionEventWorld world)
    {
        _passWorld = world;
        return new TestState(() => _passWorld = null);
    }

    /// <summary>Until the result is disposed the spell system runs, so the goal table refuses calls. Leaving does not start the goals that
    /// waited, as a real end does: the test calls <see cref="DrainCritterStarts"/>.</summary>
    internal IDisposable InsideSpellSystemForTests()
    {
        _spellRunsBusy = true;
        return new TestState(() => _spellRunsBusy = false);
    }

    /// <summary>The item's durability record says it is broken, as the break itself writes it.</summary>
    internal void MarkItemBrokenForTests(string item) => _durability.ChangeCondition(item, new ItemCondition(15, 0, 0, false) with { Broken = true });

    /// <summary>The session's record of what the NPC wears is exactly this (nothing given: it wears nothing), whatever its map data says.</summary>
    internal void SetNpcWornForTests(string npc, params (EquipmentSlot Slot, string Item)[] worn) =>
        _inventory.NpcWorn[npc] = new(worn.ToDictionary(w => w.Slot, w => w.Item));

    private sealed class TestState(Action leave) : IDisposable
    {
        public void Dispose() => leave();
    }
}
