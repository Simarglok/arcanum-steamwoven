using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Reaction;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// The partner test of can speak (0x4AD800, answer 4) in both rule modes: an NPC in a talk with the hero says no line to another or to nobody, by each caller whose listener can be an NPC (the fleeing line 0x413EA0, the
/// witness's shout 0x414130, the upset line 0x414370), while its lines to the hero and the lines of everybody else are said. Invented NPCs (the rebind tests' fixture), no original data.
/// </summary>
[TestClass]
public sealed class AreaTalkPartnerLineTests
{
    private const string Hero = AiSchedulerRules.Pc;

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void The_partner_of_the_open_talk_speaks_to_the_hero_alone(RuleMode mode)
    {
        using var s = new Scene(mode);
        foreach (var strict in new[] { false, true })
        {
            s.Partner = null;
            foreach (var listener in new[] { Hero, s.A, null }) Assert.AreEqual(AreaBarkRefusal.None, s.Say(s.B, listener, strict).Refusal, $"no talk, to {listener}, flag {strict}");
            s.Partner = s.B;
            Assert.AreEqual(AreaBarkRefusal.None, s.Say(s.B, Hero, strict).Refusal, $"to the hero, flag {strict}");
            foreach (var listener in new[] { s.A, null })
            {
                var refused = s.Say(s.B, listener, strict);
                Assert.AreEqual(AreaBarkRefusal.CannotSpeak, refused.Refusal, $"to {listener}, flag {strict}");
                Assert.IsTrue(refused.TurnsToListener, "the display is called with a blank line all the same");
                Assert.AreEqual(mode == RuleMode.Original, refused.BlanksBubble(s.Session.Rules.Dialog), "the bubble the speaker has goes under the Original rules alone");
            }
            Assert.AreEqual(AreaBarkRefusal.None, s.Say(s.A, s.B, strict).Refusal, $"an NPC that talks to nobody says its line to the partner, flag {strict}");
        }
        Assert.AreEqual(CanSpeakRules.Free, s.CanSpeak.DialogStart(s.SpeakerB), "the hero's own talk");
        Assert.AreEqual(CanSpeakRules.Free, s.CanSpeak.Forecast(s.SpeakerB));
    }

    // 0x568540: a pick that finds nothing counts as the empty text of a refusal; a line that is said replaces the bubble by itself, and one that is no speaker of the map has none.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_pick_that_finds_nothing_blanks_the_bubble_under_the_original_rules(RuleMode mode)
    {
        using var s = new Scene(mode);
        var rules = s.Session.Rules.Dialog;
        Assert.AreEqual(mode == RuleMode.Original, new AreaBark(AreaBarkRefusal.None, s.SpeakerB, null).BlanksBubble(rules));
        Assert.IsFalse(s.Say(s.B, Hero, refusesFightOrFlee: false).BlanksBubble(rules), "a said line");
        Assert.IsFalse(s.Say("nobody", Hero, refusesFightOrFlee: false).BlanksBubble(rules), "not a speaker of the map");
    }

    // 0x4AABE0 → 0x413EA0: the line of an NPC that begins to flee, to the one it flees from.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void The_partner_that_flees_from_another_says_nothing_and_the_line_comes_without_the_talk(RuleMode mode) =>
        InAndOutOfATalk(mode, s => Assert.IsTrue(s.Ai.SpellFlee(s.B, s.A), s.Ai.TraceOf(s.B)?.Setter), s => (s.B, AreaAiHost.FleeBarkLines, s.A));

    // 0x4AA620 → 0x413EA0: a surrendered NPC that runs from a new attacker.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void The_surrendered_partner_that_another_attacks_says_nothing(RuleMode mode) =>
        InAndOutOfATalk(mode, s =>
        {
            s.Session.SetDangerState(s.Session.Version, new SessionDangerRequest { Entity = s.B, State = DangerState.Surrender, Target = SessionCombatant.Hero });
            Assert.AreEqual(DangerState.Surrender, s.Session.QueryDanger(s.B).State);
            s.Ai.SpellAttacked(s.A, s.B);
        }, s => (s.B, AreaAiHost.FleeBarkLines, s.A));

    // 0x4AEE50 → 0x414130: the shout of a guard that sees a follower of the hero at a door; the hero as the offender still hears it in the talk.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void The_partner_that_witnesses_an_npc_does_not_shout_and_one_that_witnesses_the_hero_does(RuleMode mode)
    {
        InAndOutOfATalk(mode, s =>
        {
            Assert.AreEqual(GameSessionDisposition.Changed, s.Session.ForceJoinParty(s.Session.Version, s.A).Disposition);
            s.Witness(s.A);
        }, s => (s.B, GuardWitnessRules.ShoutLines, s.A), offender: new CellCoord(62, 13));
        using var talk = new Scene(mode);
        talk.Partner = talk.B;
        talk.Witness(Hero);
        CollectionAssert.AreEqual(new[] { (talk.B, GuardWitnessRules.ShoutLines, (string?)Hero) }, talk.Said);
    }

    // 0x4A9650 → 0x4A9AD0 → 0x5678D0: an attack on the hero ends the dialog at once, so the partner may speak before the window is closed.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void The_partner_speaks_to_another_once_an_attack_on_the_hero_has_ended_the_talk(RuleMode mode)
    {
        using var s = new Scene(mode);
        s.Partner = s.B;
        Assert.AreEqual(AreaBarkRefusal.CannotSpeak, s.Say(s.B, s.A, refusesFightOrFlee: false).Refusal);
        s.Ai.SpellAttacked(s.A, Hero);
        Assert.AreEqual(AiConversation.Pc, s.Ai.Conversation(s.B), "the window is still open and the AI gate reads it as before");
        s.Said.Clear();
        Assert.IsTrue(s.Ai.SpellFlee(s.B, s.A), s.Ai.TraceOf(s.B)?.Setter);
        CollectionAssert.AreEqual(new[] { (s.B, AreaAiHost.FleeBarkLines, (string?)s.A) }, s.Said);
    }

    // One act of the AI host outside of a talk, where the line is said, and with its speaker in the hero's talk, where the same line is asked and refused.
    private static void InAndOutOfATalk(RuleMode mode, Action<Scene> act, Func<Scene, (string, LoyaltyLines, string?)> line, CellCoord? offender = null)
    {
        foreach (var talks in new[] { false, true })
        {
            using var s = new Scene(mode, offender);
            if (talks) s.Partner = s.B;
            act(s);
            CollectionAssert.AreEqual(new[] { line(s) }, s.Asked, "the AI host asks for the line in both cases: " + string.Join("; ", s.Asked));
            CollectionAssert.AreEqual(talks ? [] : new[] { line(s) }, s.Said, talks ? "in the talk" : "without a talk");
        }
    }

    // A far from B unless placed, B a guard near the hero, with the AI host's lines said through the shared speech as the client says them.
    private sealed class Scene : IDisposable
    {
        private const int GuardClassSlot = 85, GuardClass = 5, Portal = 1;
        private readonly AreaAiHostRebindTests.Fixture _fixture;
        private readonly AreaConversationHost _talk;
        private string? _ending;

        public Scene(RuleMode mode, CellCoord? a = null)
        {
            _fixture = AreaAiHostRebindTests.Open(changeB: row => row with
            {
                DirectFields = [.. row.DirectFields.Select(Guard)], EffectiveFields = [.. row.EffectiveFields.Select(Guard)],
            });
            Assert.AreNotEqual(GameSessionDisposition.Rejected, Session.SelectRules(mode));
            Ai = _fixture.Build(_fixture.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [new(A, _fixture.RowA, a ?? new CellCoord(2, 2)), new(B, _fixture.RowB, new CellCoord(60, 14))]) with
            {
                ConversationPartner = () => Partner, ConversationEnded = npc => _ending = npc, ConversationEnding = npc => _ending == npc, LineOfFire = () => new Field(), GuardCatchingThief = (_, _, _) => true,
            });
            CanSpeak = new(() => Session, () => _fixture.Combat, () => Ai, speaker => Session.QueryNpcDead(AreaConversationState.EntityId(speaker.Row)));
            var plan = new AreaSourcePlan(5000, AreaAiHostRebindTests.Map, new AreaSectorCoordinate(0, 0), 0, "maps/talk-partner", [new AreaInputIdentity(new AreaInputKey(AreaSourceRole.Module), 1, new string('a', 64))], []);
            var snapshot = new AreaSnapshot(new object(), 1, plan, [], [], [_fixture.RowA, _fixture.RowB], [], new AreaReconciliation(2, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), []);
            SpeakerB = new AreaSpeaker(1, _fixture.RowB, 0, 0, 0);
            _talk = new AreaConversationHost(snapshot, [new AreaSpeaker(0, _fixture.RowA, 0, 0, 0), SpeakerB], null, Session);
            Ai.AiBarks = (npc, lines, listener) =>
            {
                Asked.Add((npc, lines, listener));
                if (Say(npc, listener, refusesFightOrFlee: false).Refusal == AreaBarkRefusal.None) Said.Add((npc, lines, listener));
            };
        }

        public GameSessionOwner Session => _fixture.Session;
        public string A => _fixture.A;
        public string B => _fixture.B;
        public AreaAiHost Ai { get; }
        public AreaCanSpeak CanSpeak { get; }
        public AreaSpeaker SpeakerB { get; }

        /// <summary>The NPC of the open dialog window, or null.</summary>
        public string? Partner { get; set; }
        public List<(string Speaker, LoyaltyLines Lines, string? Listener)> Asked { get; } = [];
        public List<(string Speaker, LoyaltyLines Lines, string? Listener)> Said { get; } = [];

        public AreaBark Say(string entity, string? listener, bool refusesFightOrFlee) =>
            AreaFollowerSpeech.Say(_talk, CanSpeak, Session, entity, listener, refusesFightOrFlee, (_, _) => new AreaSaidLine("line", -1, null));

        public void Witness(string offender) => Ai.GuardWitnesses(offender, "door-1", Portal, 6402, new CellCoord(61, 13), GuardWitnessMode.Attempt, Loudness.Loud);

        public void Dispose() => _fixture.Dispose();

        private static AreaFieldValue Guard(AreaFieldValue field) => field.Slot == GuardClassSlot ? field with { Number = GuardClass } : field;
    }

    // Open ground: everybody sees everybody.
    private sealed class Field : ILineOfFireMap<AreaObjectRecord>
    {
        private static readonly (int X, int Y)[] Offsets = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];
        public bool Contains(CellCoord tile) => tile.X >= 0 && tile.Y >= 0 && tile.X < 128 && tile.Y < 128;
        public CellCoord? Step(CellCoord from, int rotation) { var next = new CellCoord(from.X + Offsets[rotation].X, from.Y + Offsets[rotation].Y); return Contains(next) ? next : null; }
        public IEnumerable<LineOfFirePiece<AreaObjectRecord>> Edge(CellCoord tile, int edge) => [];
        public IEnumerable<LineOfFireObject<AreaObjectRecord>> Objects(CellCoord tile) => [];
    }
}
