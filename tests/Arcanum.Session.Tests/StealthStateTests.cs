using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Reaction;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// The hero's and its followers' concealment (ARC-SKILLS-008, ledger ST1–ST6). NPC ids are invented.
[TestClass]
public sealed class StealthStateTests
{
    private const string Pal = "oid:pal", Stranger = "oid:stranger";

    private static GameSessionOwner Owner()
    {
        var owner = CreateWith(HalfElf());
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Pal).Disposition);
        return owner;
    }

    // The session restored from its own save with these concealed NPCs: a state a save may hold.
    private static GameSessionOwner ConcealedFromSave(GameSessionOwner from, params string[] npcs) => Restore(WithConcealed(from, npcs));

    private static GameSessionSnapshot WithConcealed(GameSessionOwner from, string[] npcs)
    {
        var saved = from.Capture();
        return new(saved.SchemaVersion, saved.Identity, saved.Revision, saved.Clock, saved.Flags, saved.Actor, saved.Maps.ToArray(), saved.Story, saved.Party,
            saved.Hero, saved.Inventory, saved.Equipment, saved.Durability, saved.Schematics, saved.Effects, saved.Experience, saved.Advancement,
            saved.Random, saved.Life, saved.Reactions, saved.Combat, saved.CombatMode, new SessionConcealmentState(false, npcs), saved.Danger, saved.Events, saved.Lighting, saved.Sound);
    }

    // Ledger ST1, R6478-3: 0x45EE90 with 1 asks 0x45EFA0 for the crouch ART of each critter and returns before the flags without one.
    [TestMethod]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void AFollowerWithoutACrouchArtSneaksUnderSteamwovenOnlyAndItsOwnFollowersAreAskedForThemselves(RuleMode mode, bool sneaks)
    {
        using var owner = Owner();
        owner.SelectRules(mode);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Summon, Pal).Disposition);
        owner.AskCrouchArt(entity => entity != Pal);

        Assert.AreEqual(GameSessionDisposition.Changed, owner.ToggleHeroConcealment(owner.Version).Disposition);

        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Hero));
        Assert.AreEqual(sneaks, owner.IsConcealed(SessionCombatant.Critter(Pal)));
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Summon)), "the follower's follower has the ART");
        owner.ToggleHeroConcealment(owner.Version);
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Hero));
        Assert.AreEqual(0, owner.QueryConcealment().Npcs.Count, "standing up asks for no ART");
    }

    [TestMethod]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void AHeroInAShapeWithoutACrouchArtStartsToSneakUnderSteamwovenOnly(RuleMode mode, bool sneaks)
    {
        using var owner = Owner();
        owner.SelectRules(mode);
        owner.AskCrouchArt(entity => entity != SessionEventKinds.PlayerEntity);

        owner.ToggleHeroConcealment(owner.Version);
        Assert.AreEqual(sneaks, owner.IsConcealed(SessionCombatant.Hero));
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Pal)), "0x45EE30 goes on to the followers whatever the hero's own call did");

        if (sneaks) return;
        owner.ToggleHeroConcealment(owner.Version);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Pal)), "the hero is still up, so the next press asks to sneak again");
        owner.AskCrouchArt(null);
        owner.ToggleHeroConcealment(owner.Version);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Hero), "back in its own body");
    }

    [TestMethod]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void AJoinerWithoutACrouchArtTakesTheHerosConcealmentUnderSteamwovenOnly(RuleMode mode, bool sneaks)
    {
        using var owner = CreateWith(HalfElf());
        owner.SelectRules(mode);
        owner.AskCrouchArt(entity => entity != Pal);
        owner.ToggleHeroConcealment(owner.Version);

        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Pal).Disposition);

        Assert.AreEqual(sneaks, owner.IsConcealed(SessionCombatant.Critter(Pal)));
    }

    [TestMethod]
    public void AHostThatThrowsAtTheCrouchArtCountsAsHavingOneAndIsTold()
    {
        using var owner = Owner();
        owner.SelectRules(RuleMode.Original);
        using var watch = new HostErrorWatch();
        owner.AskCrouchArt(_ => throw new KeyNotFoundException("a host's fault"));
        owner.ToggleHeroConcealment(owner.Version);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Hero) && owner.IsConcealed(SessionCombatant.Critter(Pal)));
        CollectionAssert.AreEqual(new[] { "AskCrouchArt in MayConceal", "AskCrouchArt in MayConceal" }, watch.Places);
    }

    // ARC-COMBAT-4129: the set is not bounded by the party's 64 records: the followers of an NPC follower are in the hero's chain.
    [TestMethod]
    public void AConcealedSetAboveThePartysBoundSavesAndRestores()
    {
        using var owner = Owner();
        owner.ToggleHeroConcealment(owner.Version);
        for (var i = 0; i < GameSessionLimits.PolicyMaxCompanions; i++)
            Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, $"oid:led{i:D3}", Pal).Disposition);
        Assert.AreEqual(GameSessionLimits.PolicyMaxCompanions + 1, owner.QueryConcealment().Npcs.Count);

        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));

        CollectionAssert.AreEqual(owner.QueryConcealment().Npcs.ToArray(), restored.QueryConcealment().Npcs.ToArray());
    }

    // ARC-COMBAT-4129: a full set takes no further NPC, so the save the session writes still restores; one entry more is refused.
    [TestMethod]
    public void AFullConcealedSetTakesNoMoreAndItsSaveRestores()
    {
        using var owner = Owner();
        var others = Enumerable.Range(0, SessionConcealmentState.MaxNpcs).Select(i => $"oid:waiter{i:D5}").ToArray();
        using var full = ConcealedFromSave(owner, others);

        Assert.AreEqual(GameSessionDisposition.Changed, full.ToggleHeroConcealment(full.Version).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, full.ForceJoinLeader(full.Version, Summon, Pal).Disposition);

        Assert.AreEqual(SessionConcealmentState.MaxNpcs, full.QueryConcealment().Npcs.Count);
        Assert.IsFalse(full.IsConcealed(SessionCombatant.Critter(Pal)));
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(full.Capture())));
        Assert.AreEqual(SessionConcealmentState.MaxNpcs, restored.QueryConcealment().Npcs.Count);
        Assert.AreEqual(GameSessionFailure.BudgetExceeded, GameSessionOwner.Restore(WithConcealed(owner, [.. others, "oid:zz"]), RestoreOptions()).Failure);
    }

    // ARC-COMBAT-4116 (ledger ATB37): the wait of a hero's follower is a leave (0x4AA7A0 → 0x45E040): the interrupt, then 0x45EE30 with 0 on a concealed waiter and its follower tree.
    [TestMethod]
    public void TheWaitOfTheHerosFollowerInterruptsItAndEndsAConcealedOnesConcealmentWithItsFollowers()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Summon, Pal).Disposition);
        owner.ToggleHeroConcealment(owner.Version);
        var told = new List<string>();
        owner.ConcealmentNotice = calls => told.AddRange(calls.Select(c => $"{c.Entity}:{c.Concealed?.ToString() ?? "interrupt"}"));
        var revision = owner.Version.Revision;

        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, Pal).Disposition);

        CollectionAssert.AreEqual(new[] { $"{Pal}:interrupt", $"{Pal}:False", $"{Summon}:False" }, told);
        Assert.AreEqual(revision + 1, owner.Version.Revision);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Hero));
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Critter(Pal)));
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Critter(Summon)));
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(0, restored.QueryConcealment().Npcs.Count);
    }

    [TestMethod]
    public void AHostThatThrowsAtTheConcealmentNoticeChangesNothingAndIsTold()
    {
        using var owner = Owner();
        using var watch = new HostErrorWatch();
        owner.ConcealmentNotice = _ => throw new KeyNotFoundException("a host's fault");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ToggleHeroConcealment(owner.Version).Disposition);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Hero));
        CollectionAssert.AreEqual(new[] { "ConcealmentNotice in TellConcealment" }, watch.Places);
    }

    // The change of place orders an unconscious follower to wait with the same 0x4AA7A0 (ledger social FM2).
    [TestMethod]
    public void TheChangeOfPlacesWaitOrderEndsTheWaitersConcealmentToo()
    {
        using var owner = Owner();
        owner.ToggleHeroConcealment(owner.Version);
        var list = owner.QueryTransferMoveList(new() { NoFatigue = entity => entity == Pal });
        Assert.AreEqual(Pal, list.Waiting.Single().Entity, "setup: the follower is ordered to wait");
        var told = new List<string>();
        owner.ConcealmentNotice = calls => told.AddRange(calls.Select(c => $"{c.Entity}:{c.Concealed?.ToString() ?? "interrupt"}"));

        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, new(Cave, new(10, 20), NeighborDirection.XPlus), [], list).Disposition);

        CollectionAssert.AreEqual(new[] { $"{Pal}:interrupt", $"{Pal}:False" }, told);
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Critter(Pal)));
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Hero));
    }

    [TestMethod]
    public void TheWaitOfAnUnconcealedFollowerOfTheHeroOnlyInterruptsIt()
    {
        using var owner = Owner();
        var told = new List<string>();
        owner.ConcealmentNotice = calls => told.AddRange(calls.Select(c => $"{c.Entity}:{c.Concealed?.ToString() ?? "interrupt"}"));

        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, Pal).Disposition);
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.WaitParty(owner.Version, Pal).Disposition);

        CollectionAssert.AreEqual(new[] { $"{Pal}:interrupt" }, told, "an NPC already waiting leaves nobody");
    }

    [TestMethod]
    public void TheToggleConcealsTheHeroAndEveryFollowerInOneRevisionAndClearsThemAgain()
    {
        using var owner = Owner();
        var before = owner.Version.Revision;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ToggleHeroConcealment(owner.Version).Disposition);
        Assert.AreEqual((true, true, before + 1), (owner.IsConcealed(SessionCombatant.Hero), owner.IsConcealed(SessionCombatant.Critter(Pal)), owner.Version.Revision));
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Critter(Stranger)));
        owner.ToggleHeroConcealment(owner.Version);
        Assert.AreEqual((false, 0), (owner.QueryConcealment().Hero, owner.QueryConcealment().Npcs.Count));
    }

    [TestMethod]
    public void AJoiningFollowerTakesTheHerosStateAndALeavingOneLosesIt()
    {
        using var owner = Owner();
        owner.ToggleHeroConcealment(owner.Version);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Stranger).Disposition);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Stranger)), "joins concealed");
        owner.LeaveParty(owner.Version, Stranger, new PartyLeave(Force: true));
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Critter(Stranger)));
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Pal)));
    }

    [TestMethod]
    public void ADialogEndsTheConcealmentOfTheHeroAndItsWholeFollowerTree()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Stranger).Disposition);
        owner.ToggleHeroConcealment(owner.Version);
        var revision = owner.Version.Revision;
        var talk = owner.EndConcealmentForDialog(owner.Version, Pal);
        Assert.AreEqual(GameSessionDisposition.Changed, talk.Disposition);
        // 0x567460 runs 0x45EE30 on the concealed hero, which reaches its recursive follower list (0x441260): the other follower stands up too (ARC-SKILLS-2142).
        Assert.AreEqual((false, false, false), (owner.IsConcealed(SessionCombatant.Hero), owner.IsConcealed(SessionCombatant.Critter(Pal)),
            owner.IsConcealed(SessionCombatant.Critter(Stranger))), "the hero's whole follower list stands up");
        Assert.AreEqual(revision + 1, owner.Version.Revision);
    }

    // ARC-COMBAT-4112 (ledger ATB37): the calls the host is told, in the original's order, once the state is committed.
    [TestMethod]
    public void TheHostIsToldTheConcealmentCallsOfAToggleAJoinAndALeaveAtTheWrite()
    {
        using var owner = Owner();
        var told = new List<string>();
        owner.ConcealmentNotice = calls => told.AddRange(calls.Select(c => $"{c.Entity}:{c.Concealed?.ToString() ?? "interrupt"}:{owner.IsConcealed(SessionCombatant.Hero)}"));
        owner.ToggleHeroConcealment(owner.Version);
        CollectionAssert.AreEqual(new[] { "pc:True:True", $"{Pal}:True:True" }, told, "the group's critter first, then its followers");
        told.Clear();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Stranger).Disposition);
        CollectionAssert.AreEqual(new[] { $"{Stranger}:True:True" }, told, "a join takes its leader's state");
        told.Clear();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.LeaveParty(owner.Version, Stranger, new PartyLeave(Force: true)).Disposition);
        CollectionAssert.AreEqual(new[] { $"{Stranger}:interrupt:True", $"{Stranger}:False:True" }, told, "the leave's interrupt, then the clear of a concealed leaver");
        told.Clear();
        owner.ToggleHeroConcealment(owner.Version);
        told.Clear();
        owner.ForceJoinParty(owner.Version, Stranger);
        owner.LeaveParty(owner.Version, Stranger, new PartyLeave(Force: true));
        CollectionAssert.AreEqual(new[] { $"{Stranger}:False:False", $"{Stranger}:interrupt:False" }, told, "an unconcealed join still calls; an unconcealed leaver is only interrupted");
    }

    // The unwait under an NPC leader is a join too (0x4AA8C0 → 0x45DE90).
    [TestMethod]
    public void TheUnwaitUnderAnNpcLeaderTellsTheJoinsCall()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Summon, Pal).Disposition);
        owner.ToggleHeroConcealment(owner.Version);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, Summon).Disposition);
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Critter(Summon)), "setup: the wait's leave cleared it");
        var told = new List<string>();
        owner.ConcealmentNotice = calls => told.AddRange(calls.Select(c => $"{c.Entity}:{c.Concealed?.ToString() ?? "interrupt"}"));

        Assert.AreEqual(GameSessionDisposition.Changed, owner.UnwaitParty(owner.Version, Summon, PartyStateTests.Facts(), force: true).Disposition);

        CollectionAssert.AreEqual(new[] { $"{Summon}:True" }, told);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Summon)), "it takes its concealed leader's state");
    }

    [TestMethod]
    public void ADialogWithAStrangerStandsUpTheHerosFollowersOfFollowersToo()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Summon, Pal).Disposition);
        owner.ToggleHeroConcealment(owner.Version);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Summon)));
        var talk = owner.EndConcealmentForDialog(owner.Version, Stranger);
        Assert.AreEqual(GameSessionDisposition.Changed, talk.Disposition);
        Assert.AreEqual((false, false, false), (owner.IsConcealed(SessionCombatant.Hero), owner.IsConcealed(SessionCombatant.Critter(Pal)),
            owner.IsConcealed(SessionCombatant.Critter(Summon))), "the partner is no follower: the hero's own tree stands up, depth included");
    }

    // 0x412FD0 opens the reaction conversation, 0x567460 uncovers both sides only once the talk opens.
    [TestMethod]
    public void AReactionConversationUncoversNobodyAndTheOpenedDialogTakesItsOwnRevision()
    {
        using var owner = Owner();
        owner.ToggleHeroConcealment(owner.Version);
        var told = 0;
        owner.ConcealmentNotice = calls => told += calls.Count;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.BeginReactionConversation(owner.Version, Pal,
            new ReactionNpcFacts(50, Arcanum.Simulation.Character.CharacterRace.Human, false, false)).Disposition);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Hero) && owner.IsConcealed(SessionCombatant.Critter(Pal)), "the reaction conversation uncovers nobody");
        Assert.AreEqual(0, told, "and interrupts nobody");

        var before = owner.Version;
        var opened = owner.EndConcealmentForDialog(before, Pal);
        Assert.AreEqual((GameSessionDisposition.Changed, before.Revision + 1), (opened.Disposition, owner.Version.Revision));
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Hero) || owner.IsConcealed(SessionCombatant.Critter(Pal)));
        Assert.AreEqual(2, told);
        Assert.AreEqual(GameSessionFailure.StaleVersion, owner.EndConcealmentForDialog(before, Pal).Failure);
        Assert.AreEqual((GameSessionDisposition.NoChange, before.Revision + 1), (owner.EndConcealmentForDialog(owner.Version, Pal).Disposition, owner.Version.Revision), "nobody is hidden any more");
    }

    [TestMethod]
    public void AnAttackOnAFollowerEndsTheWholePartysConcealmentEvenOnAMissAndOnAStrangerNothing()
    {
        using var owner = Owner();
        owner.ToggleHeroConcealment(owner.Version);
        var stranger = SessionCritterCombat.From(Stranger, AttackStateTests.Npc(material: 0, hpAdjustment: 5000, critterFlags: 0)).Combat!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttackCritter(owner.Version, new(stranger)).Failure);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Hero) && owner.IsConcealed(SessionCombatant.Critter(Pal)), "a stranger's attack event is not the party's");
        var pal = SessionCritterCombat.From(Pal, AttackStateTests.Npc(material: 0, hpAdjustment: 5000, critterFlags: 0)).Combat!;
        var missed = false;
        for (var attempt = 0; attempt < 200 && !missed; attempt++)
        {
            if (!owner.IsConcealed(SessionCombatant.Hero)) owner.ToggleHeroConcealment(owner.Version);
            var revision = owner.Version.Revision;
            var result = owner.AttackCritter(owner.Version, new(pal));
            Assert.AreEqual((GameSessionFailure.None, GameSessionDisposition.Changed), (result.Failure, result.Disposition));
            Assert.AreEqual((false, 0), (owner.QueryConcealment().Hero, owner.QueryConcealment().Npcs.Count), "the attacker's party is the victim's");
            if (result.Recipient is null && result.Resolution!.Fate == FateUse.None)
            {
                missed = true;
                Assert.AreEqual(revision + 1, owner.Version.Revision, "a miss changes only the concealment, in one revision");
            }
        }
        Assert.IsTrue(missed, "a miss in 200 attacks");
    }

    [TestMethod]
    public void ConcealmentRoundTripsThroughTheSnapshotAndRestoreChecksIt()
    {
        using var owner = Owner();
        owner.ToggleHeroConcealment(owner.Version);
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        StringAssert.Contains(text, "\"concealment\":{\"hero\":true,\"npcs\":[\"oid:pal\"]}");
        using var restored = Restore(Decode(text));
        Assert.IsTrue(restored.IsConcealed(SessionCombatant.Critter(Pal)) && restored.IsConcealed(SessionCombatant.Hero));
        // ARC-COMBAT-4126: no party link is asked: a handle cleared without a leave keeps the bit on a critter nobody leads.
        using var stranger = Restore(Decode(text.Replace("\"npcs\":[\"oid:pal\"]", "\"npcs\":[\"oid:stranger\"]")));
        Assert.IsTrue(stranger.IsConcealed(SessionCombatant.Critter("oid:stranger")));
        Assert.AreEqual(SnapshotDecodeFailure.NotCanonical,
            GameSessionSnapshotCodec.TryDecode(text.Replace("\"npcs\":[\"oid:pal\"]", "\"npcs\":[\"oid:pal\",\"oid:pal\"]")).Failure);
    }

    [TestMethod]
    public void TheMarginIsZeroUntilTheHeroIsConcealedAndFollowsTheObserversPerceptionAndTheCheckKind()
    {
        // Dexterity 20 and 5 points of prowling, untrained.
        var stats = Defaults(); stats[2] = 20;
        int[] basic = new int[12]; basic[(int)Skill.Prowling] = 5;
        using var owner = CreateWith(HalfElf(stats) with { Advancement = SessionHeroAdvancement.None with { BasicSkills = [.. basic] } });
        var observer = new SkillDifficultyFacts { Light = 255 };
        Assert.AreEqual(new SessionProwlingMargin(0, null, null), owner.HeroProwlingMargin(8, observer, seeing: true));
        owner.ToggleHeroConcealment(owner.Version);
        var sight = owner.HeroProwlingMargin(8, observer, seeing: true);
        var request = new SkillEffectivenessFacts { OpponentValue = 8, LocalPc = true };
        var level = owner.QueryHeroSkills()![Skill.Prowling].Level;
        Assert.IsTrue(level > 0);
        Assert.AreEqual(SkillCheckRules.Effectiveness(Skill.Prowling, level, request), sight.Effectiveness, "opposed by the observer's perception");
        Assert.IsTrue(owner.HeroProwlingMargin(1, observer, seeing: true).Effectiveness > owner.HeroProwlingMargin(10, observer, seeing: true).Effectiveness);
        // An untrained prowler without cover: the sight check's prowling term is +50, the hearing check's (no armour) 0; full light
        // still costs an untrained prowler 30 against an observer without dark sight in the sight check only.
        var hearing = owner.HeroProwlingMargin(8, observer, seeing: false);
        Assert.AreEqual((50, 30, 0, 0), (sight.Difficulty!.Skill, sight.Difficulty.Light, hearing.Difficulty!.Skill, hearing.Difficulty.Light));
        Assert.AreEqual(StealthRules.Margin(sight.Effectiveness!.Value, sight.Difficulty.Total), sight.Margin);
        Assert.AreEqual(100, owner.HeroProwlingMargin(8, observer with { ProwlerHidden = true }, seeing: true).Margin, "a blocker between them: difficulty −100");
        // A sleeping observer (the check's target critter) lowers the difficulty by 50.
        var asleep = owner.HeroProwlingMargin(8, observer with { TargetConditions = SkillTargetConditions.Sleeping }, seeing: false);
        Assert.AreEqual((-50, -50), (asleep.Difficulty!.Awareness, asleep.Difficulty.Total - hearing.Difficulty.Total));
    }

    // ARC-AI-1517 (0x4A9650 → 0x45EE30, VBG6): the attack event's concealment step the host runs for any attacker.
    [TestMethod]
    public void TheAttackEventsConcealmentStepEndsTheHerosGroupForAHeroOrFollowerVictimInOneRevisionAndNoOtherVictim()
    {
        using var owner = Owner();
        owner.ToggleHeroConcealment(owner.Version);
        var revision = owner.Version.Revision;
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.EndConcealmentForAttackEvent(owner.Version, SessionCombatant.Critter(Stranger)).Disposition, "a stranger is no PC group");
        Assert.AreEqual((true, true, revision), (owner.IsConcealed(SessionCombatant.Hero), owner.IsConcealed(SessionCombatant.Critter(Pal)), owner.Version.Revision));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.EndConcealmentForAttackEvent(owner.Version, SessionCombatant.Critter(Pal)).Disposition);
        Assert.AreEqual((false, 0, revision + 1), (owner.QueryConcealment().Hero, owner.QueryConcealment().Npcs.Count, owner.Version.Revision), "a follower victim: the hero and every follower");
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.EndConcealmentForAttackEvent(owner.Version, SessionCombatant.Hero).Disposition, "nothing left to end");
        owner.ToggleHeroConcealment(owner.Version);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.EndConcealmentForAttackEvent(owner.Version, SessionCombatant.Hero).Disposition);
        Assert.AreEqual((false, 0), (owner.QueryConcealment().Hero, owner.QueryConcealment().Npcs.Count), "a hero victim: the same group");
    }

    [TestMethod]
    public void TheAttackEventsConcealmentStepOnAWaitingFollowerEndsTheHerosGroupAndLeavesTheWaitingOneAlone()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Stranger).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, Pal).Disposition);
        owner.ToggleHeroConcealment(owner.Version);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.EndConcealmentForAttackEvent(owner.Version, SessionCombatant.Critter(Pal)).Disposition);
        Assert.AreEqual((false, false), (owner.IsConcealed(SessionCombatant.Hero), owner.IsConcealed(SessionCombatant.Critter(Stranger))), "the hero and the follower list");
    }

    // ARC-COMBAT-4117 (0x4A9650 at 0x4A9816..0x4A982E): 0x45EE30 runs for a concealed head only, so an unconcealed hero's followers keep their own concealment,
    // an attacked one included. Concealed under a calm hero is a state a save holds.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnAttackUnderAnUnconcealedHeroLeavesTheFollowersConcealment(bool waiting)
    {
        using var calm = Owner();
        if (waiting) Assert.AreEqual(GameSessionDisposition.Changed, calm.WaitParty(calm.Version, Pal).Disposition);
        using var owner = ConcealedFromSave(calm, Pal);
        var told = new List<SessionConcealmentCall>();
        owner.ConcealmentNotice = told.AddRange;
        var revision = owner.Version.Revision;
        foreach (var victim in new[] { SessionCombatant.Hero, SessionCombatant.Critter(Pal) })
            Assert.AreEqual(GameSessionDisposition.NoChange, owner.EndConcealmentForAttackEvent(owner.Version, victim).Disposition);
        Assert.AreEqual(revision, owner.Version.Revision);
        var pal = SessionCritterCombat.From(Pal, AttackStateTests.Npc(material: 0, hpAdjustment: 5000, critterFlags: 0)).Combat!;
        for (var attempt = 0; attempt < 20; attempt++)
            Assert.AreEqual(GameSessionFailure.None, owner.AttackCritter(owner.Version, new(pal)).Failure);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Pal)));
        Assert.AreEqual(0, told.Count);
    }

    [TestMethod]
    public void TheAttackEventsConcealmentStepIsRefusedForAStaleVersion()
    {
        using var owner = Owner();
        var stale = owner.Version;
        owner.ToggleHeroConcealment(owner.Version);
        Assert.AreEqual(GameSessionFailure.StaleVersion, owner.EndConcealmentForAttackEvent(stale, SessionCombatant.Hero).Failure);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Hero));
    }

    [TestMethod]
    public void AWaitingFollowerKeepsItsOwnStateAndUnwaitingCopiesTheHerosAgain()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, Pal).Disposition);
        owner.ToggleHeroConcealment(owner.Version);
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Critter(Pal)), "a waiting NPC is not in the follower list");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.UnwaitParty(owner.Version, Pal, PartyStateTests.Facts(), true).Disposition);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Pal)), "following again takes the hero's state");
    }

    [TestMethod]
    public void TheUnconcealGoalsEndNodeLeavesAFollowerOfASneakingHeroConcealed()
    {
        // ARC-AI-1653 (0x42AFB0 → 0x45EE30): unless its leader is concealed.
        using var owner = Owner();
        owner.ToggleHeroConcealment(owner.Version);
        var revision = owner.Version.Revision;
        var kept = owner.EndNpcConcealmentForUnconceal(owner.Version, Pal);
        Assert.AreEqual((GameSessionDisposition.NoChange, revision), (kept.Disposition, owner.Version.Revision), "the sneaking hero leads it: nothing changes");
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Pal)));
    }

    [TestMethod]
    public void TheUnconcealEndNodeEndsAnNpcConcealmentWhoseLeaderIsNotConcealedAndRefusesAStaleVersionAndABadId()
    {
        using var calm = Owner();
        // A waiting NPC keeps its leader and the hero's toggle passes it by. Concealed under a calm hero, which since ARC-COMBAT-4116 only a save holds.
        Assert.AreEqual(GameSessionDisposition.Changed, calm.WaitParty(calm.Version, Pal).Disposition);
        using var owner = ConcealedFromSave(calm, Pal);
        var stale = new GameSessionVersion(owner.Identity, owner.Version.Revision - 1);
        owner.ToggleHeroConcealment(owner.Version);
        owner.ToggleHeroConcealment(owner.Version);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Pal)), "the hero's toggle leaves a waiting NPC's own state");
        Assert.AreEqual(GameSessionFailure.StaleVersion, owner.EndNpcConcealmentForUnconceal(stale, Pal).Failure);
        Assert.AreEqual(GameSessionFailure.InvalidCompanion, owner.EndNpcConcealmentForUnconceal(owner.Version, "").Failure);
        var revision = owner.Version.Revision;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.EndNpcConcealmentForUnconceal(owner.Version, Pal).Disposition);
        Assert.AreEqual((false, false, revision + 1), (owner.IsConcealed(SessionCombatant.Critter(Pal)), owner.IsConcealed(SessionCombatant.Hero), owner.Version.Revision));
    }

    [TestMethod]
    public void TheToggleIsRefusedWithoutALivingHero()
    {
        using var heroless = GameSessionOwner.Create(Descriptor()).Owner!;
        Assert.AreEqual(GameSessionFailure.ConcealmentUnavailable, heroless.ToggleHeroConcealment(heroless.Version).Failure);
        using var dead = Owner();
        dead.Kill(dead.Version, SessionLifeTarget.Hero);
        Assert.AreEqual(GameSessionFailure.ConcealmentUnavailable, dead.ToggleHeroConcealment(dead.Version).Failure);
        using var stale = Owner();
        Assert.AreEqual(GameSessionFailure.StaleVersion, stale.ToggleHeroConcealment(new(stale.Identity, 99)).Failure);
    }

    // ARC-WORLD-2118 (0x45EE30 reaches the recursive follower list; the join 0x45DE90 gives the joiner its leader's state): the followers of a companion sneak with the hero.
    private const string Summon = "oid:critter:7", Imp = "oid:imp";

    [TestMethod]
    public void TheToggleReachesTheFollowersOfAFollowerAndTheSnapshotKeepsThem()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Summon, Pal).Disposition);
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Critter(Summon)));
        owner.ToggleHeroConcealment(owner.Version);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Summon)), "a companion's summon sneaks with the hero");
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        using var restored = Restore(Decode(text));
        Assert.IsTrue(restored.IsConcealed(SessionCombatant.Critter(Summon)));
        owner.ToggleHeroConcealment(owner.Version);
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Critter(Summon)));
    }

    private sealed class NoFacts : ISessionEventWorld
    {
        public Arcanum.Simulation.Combat.LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    [TestMethod]
    public void AWaitUnderANpcLeaderThatRunsOutKeepsTheConcealmentAndTheSaveLoads()
    {
        // ARC-COMBAT-4126: the former waiter is outside the hero's chain with its bit still set (here saved while it waits).
        using var owner = Owner();
        // Not the invented created critter of the tests above: a created id the session does not hold reads as destroyed and its timer is dropped (ARC-SCRIPT-4154), and this save helper keeps no created objects.
        const string summon = "oid:waiter";
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, summon, Pal).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, summon, new PartyWaitFacts(0, PersuasionTraining.None, 10, false)).Disposition);
        using var waiting = ConcealedFromSave(owner, summon);
        Assert.AreEqual(ClockMutationDisposition.Changed, waiting.AdvanceGameTime(waiting.QueryClockSnapshot().Token, 1, ClockAdvanceReason.OrdinaryAdvance).Disposition);
        Assert.AreEqual(summon, waiting.ProcessEvents(new NoFacts()).Waits.Single().Entity);
        Assert.IsNull(waiting.QueryLeader(summon));
        Assert.IsTrue(waiting.IsConcealed(SessionCombatant.Critter(summon)));
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(waiting.Capture())));
        Assert.IsTrue(restored.IsConcealed(SessionCombatant.Critter(summon)));
    }

    [TestMethod]
    public void AJoinUnderANpcLeaderTakesThatLeadersConcealmentAndANpcOutsideTheChainConcealsNoOne()
    {
        using var owner = Owner();
        owner.ToggleHeroConcealment(owner.Version);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Summon, Pal).Disposition);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Summon)), "the concealed companion's summon");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Imp, Summon).Disposition);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Imp)), "the joiner takes the state of its own leader");
        // A leader outside the hero's chain conceals no one, concealed hero or not.
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Imp, Stranger).Disposition);
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Critter(Imp)));
        // The hero's own join gives the state to the joiner's followers as well.
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Summon, Stranger).Disposition);
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Critter(Summon)));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Stranger).Disposition);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Stranger)) && owner.IsConcealed(SessionCombatant.Critter(Summon)) && owner.IsConcealed(SessionCombatant.Critter(Imp)),
            "0x45EE30 reaches the joiner's own followers");
    }

    [TestMethod]
    public void ALeavingCompanionTakesItsFollowersOutOfTheHerosConcealmentAndAnAttackEndsTheWholeTree()
    {
        using var owner = Owner();
        owner.ForceJoinLeader(owner.Version, Summon, Pal);
        owner.ToggleHeroConcealment(owner.Version);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.LeaveParty(owner.Version, Pal, new PartyLeave(Force: true)).Disposition);
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Critter(Pal)));
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Critter(Summon)), "the summon is no longer in the hero's chain");
        owner.ForceJoinParty(owner.Version, Pal);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Summon)), "the companion's rejoin gives its followers the hero's state");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.EndConcealmentForAttackEvent(owner.Version, SessionCombatant.Hero).Disposition);
        Assert.AreEqual(0, owner.QueryConcealment().Npcs.Count);
        // An NPC follower that leaves its NPC leader is revealed.
        owner.ToggleHeroConcealment(owner.Version);
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Summon)));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.LeaveParty(owner.Version, Summon, new PartyLeave(Force: true)).Disposition);
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Critter(Summon)));
    }

    [TestMethod]
    public void TheUnconcealEndReadsTheNpcLeadersConcealment()
    {
        using var owner = Owner();
        owner.ForceJoinLeader(owner.Version, Summon, Pal);
        owner.ForceJoinLeader(owner.Version, Imp, Summon);
        owner.ToggleHeroConcealment(owner.Version);
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.EndNpcConcealmentForUnconceal(owner.Version, Imp).Disposition, "its leader, the summon, is concealed");
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.EndNpcConcealmentForUnconceal(owner.Version, Summon).Disposition, "its leader, the companion, is concealed");
        Assert.IsTrue(owner.IsConcealed(SessionCombatant.Critter(Imp)));
    }

    [TestMethod]
    public void AnAttackOnAFollowerOfAFollowerEndsTheHerosWholeConcealment()
    {
        using var owner = Owner();
        owner.ForceJoinLeader(owner.Version, Summon, Pal);
        owner.ToggleHeroConcealment(owner.Version);
        // 0x4A9650: the victim's PC-chain head (0x45DDA0) is the hero, so the hit on the companion's summon reveals the hero and the whole tree.
        Assert.AreEqual(GameSessionDisposition.Changed, owner.EndConcealmentForAttackEvent(owner.Version, SessionCombatant.Critter(Summon)).Disposition);
        Assert.IsFalse(owner.IsConcealed(SessionCombatant.Hero) || owner.IsConcealed(SessionCombatant.Critter(Pal)) || owner.IsConcealed(SessionCombatant.Critter(Summon)));
        // A critter outside the hero's chain is no group of the session's.
        owner.ForceJoinLeader(owner.Version, Imp, Stranger);
        owner.ToggleHeroConcealment(owner.Version);
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.EndConcealmentForAttackEvent(owner.Version, SessionCombatant.Critter(Imp)).Disposition);
    }
}
