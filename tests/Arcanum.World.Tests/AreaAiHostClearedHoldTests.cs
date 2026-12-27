using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Whether an NPC is held (0x45D790: spell flag 0x10000, critter flag 0x40) is its data's flag with the session's write over it, for the AI host and for the fight alike (ledger R6279): a hold of the
/// data that the session cleared holds nobody, and one the session laid on an NPC whose data has none holds it. Invented data.
/// </summary>
[TestClass]
public sealed class AreaAiHostClearedHoldTests
{
    private const int SpellFlagsSlot = 19, CritterFlagsSlot = 36;

    private static (AreaAiHostRebindTests.Fixture Fixture, AreaAiHost Host) Open(bool stoned, bool held)
    {
        var (slot, flag) = stoned ? (SpellFlagsSlot, SessionSpellCaster.StonedSpellFlag) : (CritterFlagsSlot, SessionSpellCaster.ParalysedCritterFlag);
        var f = AreaAiHostRebindTests.Open(changeB: row => held ? row with { EffectiveFields = [.. row.EffectiveFields.Select(e => e.Slot == slot ? AreaAiHostRebindTests.Field(slot, flag) : e)] } : row);
        return (f, f.Build(f.Scene(64, AreaAiHostRebindTests.Sector(2, 0), [new AreaAiNpc(f.B, f.RowB, new CellCoord(130, 10))])));
    }

    private static void Write(AreaAiHostRebindTests.Fixture f, bool stoned, bool on, bool dataHas)
    {
        var (field, flag) = stoned ? (SessionObjectFlagField.Spell, SessionSpellCaster.StonedSpellFlag) : (SessionObjectFlagField.Critter, SessionSpellCaster.ParalysedCritterFlag);
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.WriteObjectFlag(f.Session.Version, f.B, field, flag, on, dataHas).Disposition);
    }

    // What every reader says of the NPC: the AI host's start gate, the follower's hold, a target scan and the fight's combatant.
    private static void AssertHeld(AreaAiHostRebindTests.Fixture f, AreaAiHost host, bool stoned, bool held, string when)
    {
        Assert.AreEqual(!held, host.Active(f.B), when + ": can act");
        Assert.AreEqual(held ? FollowHold.Held : FollowHold.None, host.FollowHoldOf(f.B), when + ": the follower's hold");
        var seen = host.Find(f.B)!;
        Assert.AreEqual(held, stoned ? seen.Stoned : seen.Stunned, when + ": as a target");
        var build = f.Combat.Build(f.Session, AreaAiHostRebindTests.Map, f.B).Combat!;
        var life = f.Session.QueryLife(build.Target).View!;
        var conditions = f.Session.Levelled(build).Combatant(life.Status, life.Record.State, f.Session.Rules.Combat).Conditions;
        Assert.AreEqual(held, conditions.HasFlag(stoned ? CombatantConditions.Stoned : CombatantConditions.Paralyzed), when + ": in the fight");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void A_hold_of_the_data_the_session_cleared_holds_the_npc_no_more(bool stoned)
    {
        var (f, host) = Open(stoned, held: true);
        using var fixture = f;
        AssertHeld(f, host, stoned, held: true, "the data's hold");
        Assert.AreEqual("refused by the movement gate", host.OrderWalk(f.B, new CellCoord(130, 17)));
        Write(f, stoned, on: false, dataHas: true);
        AssertHeld(f, host, stoned, held: false, "cleared");
        Assert.AreEqual("started", host.OrderWalk(f.B, new CellCoord(130, 17)));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void A_hold_the_session_laid_on_a_free_npc_holds_it_until_it_ends(bool stoned)
    {
        var (f, host) = Open(stoned, held: false);
        using var fixture = f;
        AssertHeld(f, host, stoned, held: false, "free");
        Write(f, stoned, on: true, dataHas: false);
        AssertHeld(f, host, stoned, held: true, "laid");
        Write(f, stoned, on: false, dataHas: false);
        AssertHeld(f, host, stoned, held: false, "ended");
    }
}
