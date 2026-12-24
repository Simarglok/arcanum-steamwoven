using Arcanum.Scripting.Dialog;
using Arcanum.Data.Magic;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-WORLD-2543 (0x4AD950, 0x45DFC0, ledger NLD8): the follow facts of an NPC the hero leads read the mind-control controller record. The fixture is the controller test's (an invented spell whose
/// record sets the flag); a branch per case: not controlled, the hero's run (a Dominate-like cast), no record (a script's flag) with the hero leading, another NPC's run (a summon of an NPC the hero then
/// recruited), and the wait timer's flag-only test.
/// </summary>
[TestClass]
public sealed class AreaAiHeroLedMindControlTests
{
    private const int Spell = 61, MindControlled = 0x8000000;
    private static readonly Arcanum.Simulation.Movement.CellCoord HeroCell = new(58, 12), NpcCell = new(59, 14);
    private static readonly PartyConsentFacts Roster = new(MindControlledByPc: false, PcPersuasion: PersuasionTraining.None, PcCharisma: 8, PcAlignment: 0, PcLevel: 3,
        OtherLeaderCharisma: null, Reaction: 0, Thresholds: new(-1000, 2001, 2001, 30), NpcAlignment: 0, NpcLevel: 1, MaxFollowers: 2);

    internal static (AreaAiHostRebindTests.Fixture F, AreaAiHost Host, SessionSpellCaster Caster, SessionSpellRecord Record) Open()
    {
        var f = AreaAiHostRebindTests.Open();
        var steps = AreaAiHostRebindTests.Sector(0, 0);
        AreaAiHost? host = null;
        var spellMap = new AreaSpellCastMap(f.Session, 1, steps, [f.RowA, f.RowB], f.Combat, () => HeroCell, () => null,
            placed: () => host?.Movers.All.ToDictionary(m => m.Key, m => ((long X, long Y)?)(m.Cell.X, m.Cell.Y)) ?? []);
        var events = new AreaEventWorld(() => f.Combat, () => null, ai: () => host);
        var record = AreaHealerCastTests.Record();
        record = record with { Data = record.Data with { Number = Spell, SpellFlagsSet = MindControlled } };
        var caster = new SessionSpellCaster(f.Session, n => n == Spell ? record : null, spellMap, events);
        host = f.Build(f.Scene(0, steps, [new(f.A, f.RowA, NpcCell), new(f.B, f.RowB, NpcCell)]) with { Spells = () => caster });
        return (f, host, caster, record);
    }

    internal static void Cast(AreaAiHostRebindTests.Fixture f, SessionSpellCaster caster, SessionSpellRecord record, string by, string target, bool hero)
    {
        var who = caster.Facts(by)!; var at = caster.Facts(target)!;
        var started = f.Session.StartSpellRun(f.Session.Version, new(new(Spell, who, who, at, at.Location, ParentIsLocalPlayer: hero)), record.Run, caster.InvocationWorld(), f.Session.SpellRolls);
        Assert.AreEqual(GameSessionDisposition.Changed, started.Disposition, $"{started.Failure} {started.Creation?.Status}");
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.WriteObjectFlag(f.Session.Version, target, SessionObjectFlagField.Spell, MindControlled, true, dataHas: false).Disposition);
    }

    internal static void Lead(AreaAiHostRebindTests.Fixture f, string npc, string leader) =>
        Assert.AreNotEqual(GameSessionDisposition.Rejected, f.Session.ForceJoinLeader(f.Session.Version, npc, leader).Disposition);

    [TestMethod]
    public void An_NPC_that_is_not_mind_controlled_keeps_both_bits_clear()
    {
        var (f, host, _, _) = Open();
        using (f)
        {
            var facts = host.WithMindControl(Roster with { MindControlledByPc = true, MindControllerFound = true }, f.B);
            Assert.IsFalse(facts.MindControlledByPc); Assert.IsFalse(facts.MindControllerFound);
            Assert.IsFalse(host.WithMindControl(new PartyWaitFacts(6, PersuasionTraining.None, 8, false), f.B).MindControlled);
        }
    }

    [TestMethod]
    public void A_hero_cast_control_is_accepted_by_the_check_and_refuses_an_unforced_leave()
    {
        var (f, host, caster, record) = Open();
        using (f)
        {
            Lead(f, f.B, SessionSpellCaster.Hero);
            Cast(f, caster, record, SessionSpellCaster.Hero, f.B, hero: true);
            var facts = host.WithMindControl(Roster, f.B);
            Assert.IsTrue(facts.MindControlledByPc, "the controller is the hero, the proposed leader");
            Assert.IsTrue(facts.MindControllerFound);
            Assert.IsTrue(host.WithMindControl(new PartyWaitFacts(2, PersuasionTraining.None, 8, false), f.B).MindControlled, "the wait timer reads the flag");
            Assert.AreEqual(FollowConsent.Accepted, FollowConsentRules.Evaluate(new(facts.MindControlledByPc, facts.PcPersuasion, facts.PcCharisma, facts.PcAlignment, facts.PcLevel, null, false,
                -100, facts.Thresholds, facts.NpcAlignment, facts.NpcLevel, 0, 0, true)));
        }
    }

    [TestMethod]
    public void A_flag_without_a_controller_record_is_accepted_by_the_chain_to_the_hero_and_refuses_no_leave()
    {
        var (f, host, _, _) = Open();
        using (f)
        {
            Lead(f, f.B, SessionSpellCaster.Hero);
            Assert.AreEqual(GameSessionDisposition.Changed, f.Session.WriteObjectFlag(f.Session.Version, f.B, SessionObjectFlagField.Spell, MindControlled, true, dataHas: false).Disposition);
            var facts = host.WithMindControl(Roster, f.B);
            Assert.IsTrue(facts.MindControlledByPc, "no controller record: the chain from the follower reaches a PC");
            Assert.IsFalse(facts.MindControllerFound, "no record, so 0x45DFC0 does not refuse the unforced leave");
        }
    }

    [TestMethod]
    public void Another_controller_accepts_nothing_and_still_refuses_the_leave()
    {
        var (f, host, caster, record) = Open();
        using (f)
        {
            // An NPC caster's creature that the hero then recruited: the run's parent is the NPC, not the hero.
            Lead(f, f.B, SessionSpellCaster.Hero);
            Cast(f, caster, record, f.A, f.B, hero: false);
            var facts = host.WithMindControl(Roster, f.B);
            Assert.IsFalse(facts.MindControlledByPc, "another controller: the ordinary tests follow");
            Assert.IsTrue(facts.MindControllerFound, "any controller record refuses an unforced leave");
        }
    }

    // ARC-AI-5608 (0x4C0D00, 0x4C0DE0): the reaction the talk (its gates and the barter price) and the AI read, and the change of a dialog line.
    [TestMethod]
    public void The_heros_control_raises_a_low_reaction_to_50_in_the_talk_and_the_ai_and_stops_its_changes_until_it_ends()
    {
        var (f, host, caster, record) = Open();
        using (f)
        {
            var talk = Lowered(f, host);
            var low = talk.Reaction(0);
            Cast(f, caster, record, SessionSpellCaster.Hero, f.B, hero: true);
            Assert.IsTrue(talk.NpcFactsFor(0).MindControlledByPc);
            Assert.AreEqual((50, 50), (talk.Reaction(0), host.StandardReaction(f.B)!.Value));
            foreach (var delta in new[] { -10, 10 }) talk.Execute(Change(delta));
            Assert.AreEqual(Stored, f.Session.QueryReactionRecord(f.B)!.Value.Remembered, "no change reaches a controlled NPC");

            Assert.AreEqual(GameSessionDisposition.Changed, f.Session.WriteObjectFlag(f.Session.Version, f.B, SessionObjectFlagField.Spell, MindControlled, false, dataHas: false).Disposition);
            Assert.AreEqual((low, low), (talk.Reaction(0), host.StandardReaction(f.B)!.Value), "the control ended: the stored value again");
            Assert.AreEqual(DialogCommandResult.Applied, talk.Execute(Change(7)));
            Assert.AreEqual(low + 7, talk.Reaction(0));
        }
    }

    [TestMethod]
    public void The_heros_control_leaves_a_reaction_above_50_as_it_is()
    {
        var (f, host, caster, record) = Open();
        using (f)
        {
            var talk = Lowered(f, host, 90);
            var high = talk.Reaction(0);
            Assert.IsGreaterThan(50, high);
            Cast(f, caster, record, SessionSpellCaster.Hero, f.B, hero: true);
            Assert.AreEqual((high, high), (talk.Reaction(0), host.StandardReaction(f.B)!.Value));
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Another_controller_or_a_flag_without_one_leaves_the_reaction_and_its_changes(bool controller)
    {
        var (f, host, caster, record) = Open();
        using (f)
        {
            var talk = Lowered(f, host);
            var low = talk.Reaction(0);
            if (controller) Cast(f, caster, record, f.A, f.B, hero: false);
            else Assert.AreEqual(GameSessionDisposition.Changed, f.Session.WriteObjectFlag(f.Session.Version, f.B, SessionObjectFlagField.Spell, MindControlled, true, dataHas: false).Disposition);
            Assert.IsFalse(talk.NpcFactsFor(0).MindControlledByPc);
            Assert.AreEqual((low, low), (talk.Reaction(0), host.StandardReaction(f.B)!.Value));
            Assert.AreEqual(DialogCommandResult.Applied, talk.Execute(Change(-7)));
            Assert.AreEqual((low - 7, low - 7), (talk.Reaction(0), host.StandardReaction(f.B)!.Value));
        }
    }

    private const int Stored = 20;

    private static ReactionCommand Change(int delta) => new(AreaConversationState.Npc(0), AreaConversationState.PcParticipant, DialogReactionMode.Adjust, delta);

    // The NPC's talk state, its remembered reaction set to the stored value.
    private static AreaConversationState Lowered(AreaAiHostRebindTests.Fixture f, AreaAiHost host, int stored = Stored)
    {
        var talk = new AreaConversationState(f.Session, new(1), [f.B], 50, rows: [f.RowB]);
        Assert.AreEqual(DialogCommandResult.Applied, talk.Execute(Change(stored - talk.NpcFactsFor(0).BaseReaction)));
        Assert.AreEqual(stored, f.Session.QueryReactionRecord(f.B)!.Value.Remembered);
        Assert.AreEqual(talk.Reaction(0), host.StandardReaction(f.B)!.Value);
        return talk;
    }
}
