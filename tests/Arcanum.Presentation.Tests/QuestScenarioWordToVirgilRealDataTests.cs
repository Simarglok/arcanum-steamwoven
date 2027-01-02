using Arcanum.Input;
using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using GamepadLab.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// On the installed data (opt-in <c>DAT_ROOT</c>): the agent of the Molochean Hand at the way out of the Crash Site (heartbeat 1717, talk 1714) and Virgil (talk 1324, 1715 in this scene), who takes the word by a reply. The scripts look
/// for the next speaker in the vicinity, 10 tiles. Ids only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class QuestScenarioWordToVirgilRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private const int Agent = 1714, Virgil = 1324, SceneFlag = 2320;
    // Three tiles from the place the agent's heartbeat gives them (92964, 82671).
    private static readonly CellCoord Hero = new(92961, 82671);

    private sealed class Scene : IDisposable
    {
        public Scene(string root, RuleMode mode, int behind, Action<QuestWorld, string>? before = null)
        {
            World = QuestWorld.Open(root, Map, Hero);
            World.UseRules(mode);
            Companion = World.AddCompanion(Virgil);
            World.StartAi();
            Behind(behind);
            before?.Invoke(World, Companion);
            var flags = World.Session.Flags;
            Assert.AreEqual(GlobalFlagWriteDisposition.Applied, flags.Write(new(new GlobalFlagRequestId(Guid.NewGuid()), flags.Version, new FlagId(SceneFlag), true)).Disposition);
            if (!World.WaitUntil(() => World.Dialog.ConversationOpen, 4000)) Assert.Fail("the agent's talk did not open: " + string.Join(" | ", World.Log.Events.TakeLast(12)));
            Assert.AreEqual(Agent, World.Dialog.Flow.VoiceStart?.DialogScript);
        }

        public QuestWorld World { get; }
        public string Companion { get; }
        public int Distance => World.CellOf(Companion) is { } at && World.CellOf(World.EntityOf(Agent)) is { } from ? Math.Max(Math.Abs(at.X - from.X), Math.Abs(at.Y - from.Y)) : -1;
        public (int? Script, int? Node) Now => (World.Dialog.Flow.VoiceStart?.DialogScript, World.Dialog.Open?.CurrentNode.Value);

        /// <summary>Virgil on a free cell as many tiles behind the hero.</summary>
        public void Behind(int tiles)
        {
            foreach (var (dx, dy) in new[] { (-1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1) })
                if (World.Ai.PlaceTeleported(Companion, new(Hero.X + dx * tiles, Hero.Y + dy * tiles)) .Contains("->")) return;
            Assert.Fail($"no free cell {tiles} tiles from the hero");
        }

        /// <summary>The reply that hands the word on: the first one offered that goes back to the script.</summary>
        public void HandOver()
        {
            var open = World.Dialog.Open!;
            var reply = open.Options.First(o => o.Block is null && o.Transition == DialogOptionTransition.ScriptLine);
            Assert.IsTrue(World.Dialog.Choose(reply.ResponseId.Value));
        }

        public void Dispose() => World.Dispose();
    }

    private static string? Root()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }

    // Every talk of the scene in its order when the first reply is taken each time: the word goes over seven times.
    private static readonly (int? Script, int? Node)[] Whole = [(1714, 1), (1715, 1), (1715, 5), (1715, 11), (1714, 100), (1715, 19), (1714, 105), (1715, 23), (1714, 110), (1715, 27), (1714, 115), (1715, 31), (1715, 35), (1715, 39)];

    [TestMethod, TestCategory("RealData")]
    [DataRow(2)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(20)]
    public void Steamwoven_plays_the_scene_through_with_virgil_so_far_behind(int behind)
    {
        if (Root() is not { } root) return;
        using var s = new Scene(root, RuleMode.Steamwoven, behind);
        var talks = new List<(int?, int?)>();
        while (s.World.Dialog.Open is { } open && talks.Count < 30)
        {
            talks.Add(s.Now);
            // He is put back each time: the way to him and the way back to the agent are both as long.
            s.Behind(behind);
            Assert.IsTrue(s.World.Dialog.Choose(open.Options.First(o => o.Block is null).ResponseId.Value));
        }
        CollectionAssert.AreEqual(Whole, talks, string.Join(" ", talks));
        s.World.Frames(300);
        Assert.IsFalse(s.World.Dialog.ConversationOpen, "the scene is over");
    }

    [TestMethod, TestCategory("RealData")]
    public void Virgil_walks_up_while_he_has_the_word()
    {
        if (Root() is not { } root) return;
        using var s = new Scene(root, RuleMode.Steamwoven, 20);
        s.Behind(20);
        s.HandOver();
        Assert.AreEqual((1715, 1), s.Now);
        Assert.IsTrue(s.World.WaitUntil(() => s.Distance <= 6, 600), $"he stands {s.Distance} tiles off");
        Assert.AreEqual((1715, 1), s.Now, "his talk stayed open on the way");
    }

    // The pad is in hand with its interface, and the pause is the client's own rule over the kit's one window, the talk.
    private static Func<bool> PadPause(QuestWorld world, Func<bool> menuOpen)
    {
        var pad = new ControllerFoundation(_ => default, settings: new(ControlChoice.Gamepad));
        pad.Observe(DeviceSignal.PadButton(1, 4)); pad.Update(1.3);
        Assert.IsTrue(pad.HoldsPause(PadPauseSurface.Window, inRound: false), "the pad is in hand and its pause is on");
        return () => pad.HoldsPause(AreaPadPause.Surfaces(world.Dialog.ConversationOpen ? InterfaceMode.Dialog : InterfaceMode.Game, world.Dialog.ConversationOpen, menuOpen(), worldGoesOn: false), inRound: false);
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, 5)]
    [DataRow(RuleMode.Steamwoven, 11)]
    [DataRow(RuleMode.Steamwoven, 20)]
    [DataRow(RuleMode.Original, 5)]
    [DataRow(RuleMode.Original, 11)]
    [DataRow(RuleMode.Original, 20)]
    public void With_the_pad_in_hand_virgil_walks_up_while_the_agent_s_talk_is_open_and_stands_under_the_menu(RuleMode mode, int behind)
    {
        if (Root() is not { } root) return;
        var menu = false;
        using var s = new Scene(root, mode, behind);
        s.Behind(behind);
        int FromHero() { var at = s.World.CellOf(s.Companion)!.Value; return Math.Max(Math.Abs(at.X - s.World.HeroCell.X), Math.Abs(at.Y - s.World.HeroCell.Y)); }
        Assert.AreEqual(behind, FromHero());
        var agent = s.World.CellOf(s.World.EntityOf(Agent));
        s.World.PauseHeld = PadPause(s.World, () => menu);
        menu = true;
        var stood = s.World.CellOf(s.Companion);
        s.World.Frames(100);
        Assert.AreEqual(stood, s.World.CellOf(s.Companion), "the menu over the talk stops him");
        menu = false;
        Assert.IsTrue(s.World.WaitUntil(() => FromHero() <= 3, 600), $"he stands {FromHero()} tiles from the hero");
        Assert.AreEqual((Agent, 1), s.Now, "the talk stayed open on his way");
        Assert.AreEqual(agent, s.World.CellOf(s.World.EntityOf(Agent)), "the partner of the talk stays");
        s.HandOver();
        Assert.AreEqual((1715, 1), s.Now, "he is near now and takes the word, in the original too");
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Original, false)]
    public void A_blow_or_a_fight_ends_the_talk_with_the_pad_in_the_same_frame_as_with_the_mouse(RuleMode mode, bool blow)
    {
        if (Root() is not { } root) return;
        var ends = new List<(int Frames, CellCoord? Agent, CellCoord? Virgil)>();
        foreach (var pad in new[] { false, true })
        {
            using var s = new Scene(root, mode, 5);
            if (pad) s.World.PauseHeld = PadPause(s.World, () => false);
            var agent = s.World.EntityOf(Agent);
            s.World.Frames(100);
            Assert.AreEqual((Agent, 1), s.Now, "in peace the talk stays open");
            var (session, from) = (s.World.Session, s.World.FrameCount);
            if (blow) s.World.Ai.SpellAttacked(agent, AiSchedulerRules.Pc);
            else Assert.AreEqual(GameSessionDisposition.Changed, session.SetDangerState(session.Version, new SessionDangerRequest
            {
                Entity = agent, State = DangerState.CombatFocus, Target = SessionCombatant.Hero,
                Reaction = new SessionDangerReaction(new(50, CharacterRace.Human, false, false), new(CharacterRace.Human, 0, 0, [], [], [], false), 0),
            }).Disposition);
            Assert.IsTrue(s.World.WaitUntil(() => !s.World.Dialog.ConversationOpen, 600), $"the fight ended no talk, pad {pad}");
            ends.Add((s.World.FrameCount - from, s.World.CellOf(agent), s.World.CellOf(s.Companion)));
        }
        Assert.AreEqual(ends[0], ends[1]);
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(10, true)]
    [DataRow(11, false)]
    [DataRow(20, false)]
    public void The_original_finds_him_within_ten_tiles_and_begins_the_scene_anew_beyond(int distance, bool found)
    {
        if (Root() is not { } root) return;
        using var s = new Scene(root, RuleMode.Original, distance);
        for (var behind = distance; s.Distance != distance && behind > distance - 7; behind--) s.Behind(behind);
        Assert.AreEqual(distance, s.Distance, "the tiles between him and the agent");
        s.HandOver();
        if (found) { Assert.AreEqual((1715, 1), s.Now); return; }
        Assert.IsFalse(s.World.Dialog.ConversationOpen, "the reply closed the talk");
        Assert.IsTrue(s.World.WaitUntil(() => s.World.Dialog.ConversationOpen, 600));
        Assert.AreEqual((Agent, 1), s.Now, "the agent's heartbeat asked for the first line again");
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Original, false)]
    public void A_word_he_cannot_take_yet_waits_for_him_and_the_original_loses_it(RuleMode mode, bool fights)
    {
        if (Root() is not { } root) return;
        using var s = new Scene(root, mode, 5);
        var session = s.World.Session;
        var life = new AreaCombatHost(s.World.Inventory, session: () => s.World.Session).Critter(s.Companion)!.Target;
        if (fights)
            Assert.AreEqual(GameSessionDisposition.Changed, session.SetDangerState(session.Version, new SessionDangerRequest { Entity = s.Companion, State = DangerState.CombatFocus, Target = SessionCombatant.Critter(s.World.EntityOf(Agent)) }).Disposition);
        else Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, life, new LifeDamage { Fatigue = 500 }).Disposition);
        s.HandOver();
        Assert.IsFalse(s.World.Dialog.ConversationOpen, "he cannot speak");
        s.World.Frames(600);
        if (mode == RuleMode.Steamwoven) Assert.IsFalse(s.World.Dialog.ConversationOpen, $"nobody begins the scene anew: {s.Now}");
        session = s.World.Session;
        if (fights) session.SetDangerState(session.Version, new SessionDangerRequest { Entity = s.Companion, State = DangerState.None });
        else
        {
            Assert.AreNotEqual(GameSessionDisposition.Rejected, session.Heal(session.Version, life, new LifeHeal { Fatigue = 1000 }).Disposition);
        }
        Assert.IsTrue(s.World.WaitUntil(() => s.World.Dialog.ConversationOpen, 1200));
        Assert.AreEqual(mode == RuleMode.Steamwoven ? (1715, 1) : (Agent, 1), s.Now);
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Original, false)]
    public void A_dead_or_waiting_virgil_is_not_offered_the_word(RuleMode mode, bool dead)
    {
        if (Root() is not { } root) return;
        using var s = new Scene(root, mode, 5, (world, companion) =>
        {
            var session = world.Session;
            var done = dead ? session.Kill(session.Version, new AreaCombatHost(world.Inventory, session: () => world.Session).Critter(companion)!.Target).Disposition : session.WaitParty(session.Version, companion).Disposition;
            Assert.AreEqual(GameSessionDisposition.Changed, done);
            world.CompanionsChanged();
        });
        Assert.IsFalse(s.World.Dialog.Open!.Options.Any(o => o.Block is null && o.Transition == DialogOptionTransition.ScriptLine), "the replies lead on with the agent");
    }
}
