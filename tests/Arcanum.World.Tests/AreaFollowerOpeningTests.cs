using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Reaction;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The can-open test of a follower's inventory (0x575080, <see cref="AreaFollowerOpening"/>) in both rule modes: who is refused, whose runs end and that a look ends none. Invented sectors, no original data.</summary>
[TestClass]
public sealed class AreaFollowerOpeningTests
{
    [TestMethod]
    [DataRow(DangerState.None, true)]
    [DataRow(DangerState.CombatFocus, false)]
    [DataRow(DangerState.Flee, false)]
    [DataRow(DangerState.Surrender, true)]
    public void A_follower_that_fights_or_flees_is_refused_and_a_surrendered_one_is_not(DangerState state, bool opens)
    {
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            using var f = AreaAiHostRebindTests.Open();
            f.Session.SelectRules(mode);
            var (host, opening, follower) = Build(f, f.RowA);
            if (state != DangerState.None) SetDanger(f.Session, f.A, state);
            Assert.AreEqual(state, host.ReadDanger(f.A));
            AssertAll(opening, f.Session, follower, opens, $"{mode} {state}");
            Assert.IsTrue(opening.Open(f.Session, follower, f.A) && opening.CanOpen(f.Session, follower, f.A), "the follower of the open window always passes");
        }
    }

    [TestMethod]
    public void A_priority_3_run_refuses_and_stays()
    {
        using var f = AreaAiHostRebindTests.Open();
        var (host, opening, follower) = Build(f, f.RowA);
        host.PerformAttack(f.A, AiSchedulerRules.Pc);
        var run = host.RunOf(f.A);
        Assert.IsNotNull(run);
        if (host.ReadDanger(f.A) != DangerState.None) SetDanger(f.Session, f.A, DangerState.None);
        Assert.AreEqual(DangerState.None, host.ReadDanger(f.A), "only the run refuses here");
        AssertAll(opening, f.Session, follower, opens: false, "attack run");
        Assert.AreSame(run, host.RunOf(f.A));
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Original, false)]
    public void Opening_ends_a_walk_a_look_does_not_and_the_drawn_menu_does_in_original_only(RuleMode mode, bool walksOnAfterDrawing)
    {
        using var f = AreaAiHostRebindTests.Open();
        f.Session.SelectRules(mode);
        var interrupted = 0;
        var (host, opening, follower) = Build(f, f.RowA, () => interrupted++);
        host.OrderWalk(f.A, new CellCoord(40, 10));
        Assert.IsNotNull(host.RunOf(f.A));
        Assert.IsTrue(opening.CanOpen(f.Session, follower, null));
        Assert.IsNotNull(host.RunOf(f.A), "a look ends no run");
        Assert.AreEqual(0, interrupted);
        Assert.IsTrue(opening.Drawn(f.Session, follower, null));
        Assert.AreEqual(walksOnAfterDrawing, host.RunOf(f.A) is not null);
        Assert.AreEqual(walksOnAfterDrawing ? 0 : 1, interrupted);
        Assert.IsTrue(opening.Open(f.Session, follower, null));
        Assert.IsNull(host.RunOf(f.A), "the opened window stops the follower in both modes");
    }

    [TestMethod]
    [DataRow(36, 0x20000000)]
    [DataRow(36, 0x8)]
    [DataRow(19, 0x4000)]
    public void The_flags_refuse(int slot, int flag)
    {
        using var f = AreaAiHostRebindTests.Open(changeB: row => row with
        {
            EffectiveFields = [.. row.EffectiveFields.Where(field => field.Slot != slot), new AreaFieldValue(slot, AreaPresence.Value, AreaValueOrigin.Instance, flag, [], null)],
        });
        var opening = new AreaFollowerOpening(Speak(f, null, null), () => f.Combat);
        Assert.AreEqual(slot == 19 ? (0u, (uint)flag) : ((uint)flag, 0u), opening.FlagWords(f.Session, f.B));
        AssertAll(opening, f.Session, new AreaSpeaker(1, f.RowB, 0, 0, 0), opens: false, $"{slot} {flag:X}");
    }

    private static AreaCanSpeak Speak(AreaAiHostRebindTests.Fixture f, AreaAiHost? host, Action? interrupted) =>
        new(() => f.Session, () => f.Combat, () => host, speaker => f.Session.QueryNpcDead(AreaConversationState.EntityId(speaker.Row)), _ => interrupted?.Invoke());

    private static (AreaAiHost Host, AreaFollowerOpening Opening, AreaSpeaker Follower) Build(AreaAiHostRebindTests.Fixture f, AreaObjectRecord row, Action? interrupted = null)
    {
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f, row)]));
        return (host, new(Speak(f, host, interrupted), () => f.Combat), new AreaSpeaker(0, row, 0, 0, 0));
    }

    private static void AssertAll(AreaFollowerOpening opening, GameSessionOwner session, AreaSpeaker follower, bool opens, string what)
    {
        Assert.AreEqual(opens, opening.CanOpen(session, follower, null), what + ": the look");
        Assert.AreEqual(opens, opening.Drawn(session, follower, null), what + ": the drawn row");
        Assert.AreEqual(opens, opening.Open(session, follower, null), what + ": the open");
    }

    private static void SetDanger(GameSessionOwner session, string entity, DangerState state)
    {
        var danger = session.SetDangerState(session.Version, new SessionDangerRequest
        {
            Entity = entity, State = state, Target = SessionCombatant.Hero,
            Reaction = new(new(60, CharacterRace.Human, false, false), new(CharacterRace.HalfElf, 0, 0, [], [], [], false), 30),
        });
        Assert.AreEqual(GameSessionDisposition.Changed, danger.Disposition, danger.Failure.ToString());
    }
}
