using System.Buffers.Binary;
using Arcanum.Data;
using Arcanum.Presentation;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Arcanum.World.Tests;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-COMBAT-021: the AREA hero falls when it goes unconscious, lies on the fall's last frame and gets up when it comes round
/// (ledger UC1–UC4).</summary>
[TestClass]
public sealed class AreaHeroKnockdownTests
{
    private static readonly AreaKnockdownClip Fall = new(10, 10), GetUp = new(5, 10);
    private static bool Yes() => true;

    [TestMethod]
    public void AnUnconsciousHeroFallsLiesAndGetsUpWhenItComesRound()
    {
        var knockdown = new AreaHeroKnockdown();
        Assert.IsFalse(knockdown.Tick(16, down: false, settled: true, Yes, Fall, GetUp));
        // A step under way ends first (UC1's knockdown plays on the settled critter here).
        Assert.IsFalse(knockdown.Tick(16, down: true, settled: false, Yes, Fall, GetUp));
        Assert.AreEqual(AreaKnockdownStage.Standing, knockdown.Stage);
        Assert.IsTrue(knockdown.Tick(16, down: true, settled: true, Yes, Fall, GetUp));
        Assert.AreEqual((AreaKnockdownStage.Falling, 0), (knockdown.Stage, knockdown.Frame));
        Assert.IsTrue(knockdown.Lying);
        // 10 frames at 10 fps: frame 4 at 450 ms, the last frame held from 1000 ms.
        knockdown.Tick(450, true, true, Yes, Fall, GetUp);
        Assert.AreEqual((AreaKnockdownStage.Falling, 4), (knockdown.Stage, knockdown.Frame));
        knockdown.Tick(550, true, true, Yes, Fall, GetUp);
        Assert.AreEqual((AreaKnockdownStage.Down, 9), (knockdown.Stage, knockdown.Frame));
        // Still unconscious: it stays down, asking nothing.
        var asked = 0;
        bool Refuse() { asked++; return false; }
        knockdown.Tick(10_000, true, true, Refuse, Fall, GetUp);
        Assert.AreEqual((AreaKnockdownStage.Down, 9, 0), (knockdown.Stage, knockdown.Frame, asked));
        // Conscious again: a refused get-up (another participant's subturn, no action points) keeps it down; the next try stands it up.
        knockdown.Tick(16, false, true, Refuse, Fall, GetUp);
        Assert.AreEqual((AreaKnockdownStage.Down, 1), (knockdown.Stage, asked));
        Assert.IsTrue(knockdown.Tick(16, false, true, Yes, Fall, GetUp));
        Assert.AreEqual((AreaKnockdownStage.GettingUp, 0), (knockdown.Stage, knockdown.Frame));
        knockdown.Tick(250, false, true, Yes, Fall, GetUp);
        Assert.AreEqual((AreaKnockdownStage.GettingUp, 2), (knockdown.Stage, knockdown.Frame));
        knockdown.Tick(250, false, true, Yes, Fall, GetUp);
        Assert.AreEqual((AreaKnockdownStage.Standing, false), (knockdown.Stage, knockdown.Lying));
    }

    private sealed class Live(Arcanum.Session.GameSessionOwner session, ActorDiagnosticProfile profile) : IHeroKnockdownLive
    {
        public int GotUps;
        public long Ms;
        public Arcanum.Session.GameSessionOwner? Loaded;
        public long Generation = 1;
        public Arcanum.Session.GameSessionOwner? Session => Loaded ?? session;
        public bool Settled = true;
        public int Facing = 4;
        public ActorDiagnosticProfile? Body2;
        public AreaKnockdownBody? Body => new(Generation, Body2 ?? profile, Settled, 4, Facing);
        public long Milliseconds => Ms;
        public bool ViolenceFilter => false;
        public Arcanum.Simulation.Goals.GoalRun? DownRun { get; set; }
        public (int Animation, int Frame)? HeroArt => null;
        public bool InTurnBasedRound { get; set; }
        public int Charges;
        public bool Pays = true;
        public bool ChargeGetUp(int actionPoints) { Charges++; return Pays; }
        public void StopHeroForKnockdown() { }
        public void ClearHeroArt() { }
        public void GotUp() => GotUps++;
        public readonly List<int> Cries = [];
        public void DyingStarts(int animation) => Cries.Add(animation);
        public void Log(string line) { }
    }

    // ARC-RENDER-5593 (ledger WO7): a conscious hero gets up with no goal 63 on the table, so the host tells the get-up's end (the pixel offset 0, 0); a body without a get-up ART stands up at once.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheHostTellsTheEndOfTheGetUpOnceWithOrWithoutItsArt(bool arts)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var profile = Profile(arts, arts);
        var live = new Live(session, profile);
        var host = new AreaHeroKnockdownHost(live);
        void Tick() { live.Ms += 60_000; host.Tick(); }
        Tick();
        host.ForceDown(true);
        Tick(); Tick();
        Assert.AreEqual((AreaKnockdownStage.Down, 0), (host.Stage, live.GotUps));
        host.ForceDown(false);
        Tick(); Tick(); Tick();
        Assert.AreEqual((AreaKnockdownStage.Standing, 1), (host.Stage, live.GotUps));
    }

    private static Arcanum.Simulation.Goals.GoalRun DyingRun(int animation, bool lying) =>
        new(Arcanum.Simulation.Ai.AiSchedulerRules.Pc, new(0, 1), Arcanum.Simulation.Ai.AiExecutorRules.DyingFrame(animation, lying));

    // Ledger R5781-1 (0x42FFE0): the dying goal's end node leaves the last frame, so a hero killed at a middle frame of its fall lies at once.
    [TestMethod]
    public void AHeroKilledAtAMiddleFrameOfItsFallLiesOnTheLastFrameAtTheNextStep()
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var live = new Live(session, Profile(true, true));
        var host = new AreaHeroKnockdownHost(live);
        host.Tick();
        host.ForceDown(true);
        host.Tick();
        live.Ms += 150; host.Tick();
        Assert.AreEqual((AreaKnockdownStage.Falling, 1), (host.Stage, host.Pose!.Value.Frame), "a middle frame of three");
        Assert.AreEqual(Arcanum.Session.GameSessionDisposition.Changed, session.Kill(session.Version, Arcanum.Session.SessionLifeTarget.Hero).Disposition);
        live.DownRun = DyingRun(Arcanum.Simulation.Combat.DyingAnimationRules.Decapitation, lying: false);
        live.Ms += 1; host.Tick();
        Assert.AreEqual((AreaKnockdownStage.Down, true), (host.Stage, host.FellDown), "the dying goal, which waits for this, ends at its next step");
        Assert.AreEqual((ActorDiagnosticAction.FallDown, 2), (host.Pose!.Value.Action, host.Pose.Value.Frame));
        Assert.AreEqual(0, live.Cries.Count, "a hero that dies in its fall is silent (DA2, DA3)");
    }

    // The fall's goal had started when the kill came, but no frame has drawn it: the original's art shows it already. A hero in the middle of a step reaches its cell first.
    [TestMethod]
    public void AHeroKilledInAFallNoFrameHasDrawnLiesOnceItsStepHasEnded()
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var live = new Live(session, Profile(true, true)) { Settled = false };
        var host = new AreaHeroKnockdownHost(live);
        host.Tick();
        session.Kill(session.Version, Arcanum.Session.SessionLifeTarget.Hero);
        live.DownRun = DyingRun(Arcanum.Simulation.Combat.DyingAnimationRules.Decapitation, lying: true);
        live.Ms += 1; host.Tick();
        Assert.AreEqual(AreaKnockdownStage.Standing, host.Stage, "the step under way ends first");
        live.Settled = true;
        live.Ms += 1; host.Tick();
        Assert.AreEqual((AreaKnockdownStage.Down, 2), (host.Stage, host.Pose!.Value.Frame));
    }

    // Ledger R6355-5: the last step of the dying goal (0x42FF40) gives the flat flag, bringing the dead back (0x4B58C0) takes it; a knocked-out or falling hero is upright.
    [TestMethod]
    public void TheHeroLiesFlatFromTheEndOfItsDyingUntilItIsBroughtBack()
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var live = new Live(session, Profile(true, true));
        var host = new AreaHeroKnockdownHost(live);
        void Tick(long ms) { live.Ms += ms; host.Tick(); }
        host.Tick();
        host.ForceDown(true);
        Tick(1); Tick(1000);
        Assert.AreEqual((AreaKnockdownStage.Down, false), (host.Stage, host.LiesFlat), "knocked down");
        host.ForceDown(false);
        Tick(1); Tick(1000);
        Assert.AreEqual((AreaKnockdownStage.Standing, false), (host.Stage, host.LiesFlat));
        session.Kill(session.Version, Arcanum.Session.SessionLifeTarget.Hero);
        live.DownRun = DyingRun(Arcanum.Simulation.Combat.DyingAnimationRules.FallDown, lying: false);
        Assert.IsFalse(host.LiesFlat, "dead, still standing");
        Tick(1); Tick(150);
        Assert.AreEqual((AreaKnockdownStage.Falling, false), (host.Stage, host.LiesFlat), "falling");
        Tick(1000);
        Assert.AreEqual((AreaKnockdownStage.Down, true), (host.Stage, host.LiesFlat));
        // The same dead hero in a loaded game, or on a new window of the map, lies at once.
        var loaded = new AreaHeroKnockdownHost(live);
        loaded.Tick();
        Assert.IsTrue(loaded.LiesFlat, "loaded");
        Assert.AreEqual(1, live.Cries.Count, "a death found by a load is not heard again");
        live.DownRun = null;
        session.Heal(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new Arcanum.Simulation.Combat.LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        Assert.AreEqual((AreaKnockdownStage.Down, false), (host.Stage, host.LiesFlat), "brought back: upright at once");
        Tick(1);
        Assert.AreEqual((AreaKnockdownStage.Standing, false), (host.Stage, host.LiesFlat));
    }

    private static readonly Arcanum.Simulation.Combat.LifeHeal FullRaise = new() { Full = true, Fatigue = 1000, Resurrect = true };

    // Ledger R6321-1 (0x4B58C0): the raise writes the standing art, whatever the hero was drawn in: the middle of its death, its last frame, or a round's subturn of another critter.
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void ARaisedHeroStandsAtTheNextStepWithNoGetUpAndNoActionPoints(bool lies, bool round)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var live = new Live(session, Profile(true, true)) { InTurnBasedRound = round };
        var host = new AreaHeroKnockdownHost(live);
        host.Tick();
        session.Kill(session.Version, Arcanum.Session.SessionLifeTarget.Hero);
        live.DownRun = DyingRun(Arcanum.Simulation.Combat.DyingAnimationRules.FallDown, lying: false);
        live.Ms += 1; host.Tick();
        Assert.IsTrue(host.MayWait(getUp: false) && host.DyingPending, "the dying goal and the pool of blood wait for the fall");
        live.Ms += lies ? 60_000 : 150; host.Tick();
        Assert.AreEqual(lies ? AreaKnockdownStage.Down : AreaKnockdownStage.Falling, host.Stage);
        Assert.AreEqual(Arcanum.Session.GameSessionDisposition.Changed, session.Heal(session.Version, Arcanum.Session.SessionLifeTarget.Hero, FullRaise).Disposition);
        Assert.IsFalse(host.MayWait(getUp: false) || host.DyingPending, "the dying goal and the pool of a living hero have no fall to wait for");
        live.Ms += 1; host.Tick();
        Assert.AreEqual((AreaKnockdownStage.Standing, 0, 1), (host.Stage, live.Charges, live.GotUps));
        Assert.IsNull(host.Pose);
        live.DownRun = null;
        live.Ms += 1; host.Tick();
        Assert.IsTrue(host is { Stage: AreaKnockdownStage.Standing, DyingPending: false }, "a pool still pending here would be left at the hero's next faint");
    }

    // Ledger R6875-1 to R6875-4 (0x5597C0): the hero's own sheet ends his knock-down and get-up in Original; in Steamwoven both play on.
    [TestMethod]
    [DataRow(Arcanum.Session.RuleMode.Original, false)]
    [DataRow(Arcanum.Session.RuleMode.Original, true)]
    [DataRow(Arcanum.Session.RuleMode.Steamwoven, false)]
    public void TheSheetCutsAFallWhereItIsAndAnOrderGetsTheHeroUp(Arcanum.Session.RuleMode mode, bool round)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        session.SelectRules(mode);
        var live = new Live(session, Profile(true, true));
        var host = new AreaHeroKnockdownHost(live);
        host.Tick();
        host.ForceDown(true);
        host.Tick();
        live.Ms += 150; host.Tick();
        var frame = host.Pose!.Value.Frame;
        Assert.AreEqual(AreaKnockdownStage.Falling, host.Stage);
        live.InTurnBasedRound = round;
        var cut = mode == Arcanum.Session.RuleMode.Original && !round;
        Assert.AreEqual(cut, host.InterruptForSheet(), "nothing is cut in Steamwoven, nor in a round on another's subturn");
        live.InTurnBasedRound = false;
        host.ForceDown(false);
        Assert.AreEqual((cut, !cut), (host.FallCut, host.LyingDown), "a cut fall takes orders");
        live.Ms += 60_000; host.Tick();
        if (!cut)
        {
            Assert.AreEqual(AreaKnockdownStage.Down, host.Stage, "the fall plays on behind the sheet");
            Assert.AreEqual(HeroOrderRise.Stands, host.RisesForOrder());
            return;
        }
        Assert.AreEqual((AreaKnockdownStage.Falling, ActorDiagnosticAction.FallDown, frame, 0), (host.Stage, host.Pose!.Value.Action, host.Pose.Value.Frame, live.Charges), "he stays on the frame, unasked");
        // A second knock-down is over at once and leaves him where he is (0x435A90 refuses the fall's art).
        Assert.IsTrue(host.FellDown);
        // Another facing turns the pose; another body keeps the frame.
        live.Facing = 6; live.Body2 = Profile(true, true);
        live.Ms += 1; host.Tick();
        Assert.AreEqual((AreaKnockdownStage.Falling, 6, frame), (host.Stage, host.Pose!.Value.Octant, host.Pose.Value.Frame));
        Assert.AreEqual(HeroOrderRise.Rising, host.RisesForOrder());
        live.Ms += 1; host.Tick();
        Assert.AreEqual((AreaKnockdownStage.GettingUp, true, HeroOrderRise.Rising), (host.Stage, host.LyingDown, host.RisesForOrder()), "the order waits for the get-up");
        live.Ms += 60_000; host.Tick();
        Assert.AreEqual((AreaKnockdownStage.Standing, false, HeroOrderRise.Stands), (host.Stage, host.LyingDown, host.RisesForOrder()), "and goes on when he stands");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AHeroFelledAgainInAnOrdersGetUpRisesFromTheSecondCutToo(bool faint)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        session.SelectRules(Arcanum.Session.RuleMode.Original);
        var live = new Live(session, Profile(true, true));
        var host = new AreaHeroKnockdownHost(live);
        void Tick(long ms) { live.Ms += ms; host.Tick(); }
        host.Tick();
        host.ForceDown(true);
        Tick(0); Tick(150);
        Assert.IsTrue(host.InterruptForSheet());
        Assert.AreEqual(HeroOrderRise.Rising, host.RisesForOrder());
        Tick(1);
        Assert.AreEqual(AreaKnockdownStage.GettingUp, host.Stage);
        if (faint) session.ApplyDamage(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new() { Fatigue = session.QueryHeroLife()!.Status.Fatigue + 3 });
        else host.ForceDown(true);
        Tick(1); Tick(150);
        Assert.AreEqual(AreaKnockdownStage.Falling, host.Stage);
        Assert.IsTrue(host.InterruptForSheet() && host.FallCut);
        Tick(1);
        if (faint)
        {
            session.Heal(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new() { Fatigue = 1000 });
            live.InTurnBasedRound = true;
            Tick(1);
            Assert.AreEqual(AreaKnockdownStage.Falling, host.Stage, "the first order's payment does not raise him on another's subturn");
            live.InTurnBasedRound = false;
        }
        else
        {
            Assert.IsFalse(host.LyingDown, "he takes the next order");
            Assert.AreEqual(HeroOrderRise.Rising, host.RisesForOrder());
        }
        Tick(1); Tick(60_000);
        Assert.AreEqual((AreaKnockdownStage.Standing, false), (host.Stage, host.LyingDown));
    }

    [TestMethod]
    [DataRow(Arcanum.Session.RuleMode.Original)]
    [DataRow(Arcanum.Session.RuleMode.Steamwoven)]
    public void TheSheetEndsTheGetUpStandingAtOnce(Arcanum.Session.RuleMode mode)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        session.SelectRules(mode);
        var live = new Live(session, Profile(true, true));
        var host = new AreaHeroKnockdownHost(live);
        host.Tick();
        host.ForceDown(true);
        host.Tick();
        live.Ms += 60_000; host.Tick();
        host.ForceDown(false);
        live.Ms += 200; host.Tick();
        Assert.AreEqual(AreaKnockdownStage.GettingUp, host.Stage);
        var original = mode == Arcanum.Session.RuleMode.Original;
        Assert.AreEqual(original, host.InterruptForSheet());
        live.Ms += 1; host.Tick();
        Assert.AreEqual(original ? (AreaKnockdownStage.Standing, 1) : (AreaKnockdownStage.GettingUp, 0), (host.Stage, live.GotUps));
    }

    [TestMethod]
    public void AFaintWhoseFallTheSheetCutGetsUpByItsRecoveryAndADeathLiesAtOnce()
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        session.SelectRules(Arcanum.Session.RuleMode.Original);
        var live = new Live(session, Profile(true, true));
        var host = new AreaHeroKnockdownHost(live);
        void Faint()
        {
            host.Tick();
            session.ApplyDamage(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new() { Fatigue = session.QueryHeroLife()!.Status.Fatigue + 3 });
            host.Tick();
            live.Ms += 150; host.Tick();
            Assert.IsTrue(host.InterruptForSheet() && host.FallCut && host.LyingDown, "an unconscious hero takes no order");
            live.Ms += 60_000; host.Tick();
            Assert.AreEqual(AreaKnockdownStage.Falling, host.Stage);
        }
        Faint();
        session.Heal(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new() { Fatigue = 1000 });
        live.Ms += 1; host.Tick();
        Assert.AreEqual(AreaKnockdownStage.GettingUp, host.Stage);
        live.Ms += 60_000; host.Tick();
        Faint();
        session.Kill(session.Version, Arcanum.Session.SessionLifeTarget.Hero);
        live.Ms += 1; host.Tick();
        Assert.AreEqual((AreaKnockdownStage.Down, false), (host.Stage, host.FallCut));
    }

    /// <summary>A hero whose fall ended a moment ago, conscious or fainted, in a round on another's subturn (the fixture has no round of its own) or in real time.</summary>
    private static (Live Live, AreaHeroKnockdownHost Host, Action<long> Tick) Felled(Arcanum.Session.GameSessionOwner session, Arcanum.Session.RuleMode mode, bool faint = false, bool round = true)
    {
        session.SelectRules(mode);
        var live = new Live(session, Profile(true, true));
        var host = new AreaHeroKnockdownHost(live);
        void Tick(long ms) { live.Ms += ms; host.Tick(); }
        host.Tick();
        live.InTurnBasedRound = round;
        if (faint) session.ApplyDamage(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new() { Fatigue = session.QueryHeroLife()!.Status.Fatigue + 3 });
        else host.ForceDown(true);
        Tick(0); Tick(60_000);
        Assert.AreEqual((AreaKnockdownStage.Down, 0), (host.Stage, live.GotUps));
        host.ForceDown(false);
        return (live, host, Tick);
    }

    // Ledger R6878-1 to R6878-3 (0x42E460, 0x42E590, 0x42B090): the get-up of a conscious hero is asked for once, 200 ms after his fall; refused on another's subturn, he stands at once for nothing. Steamwoven lets him lie until his own.
    [TestMethod]
    [DataRow(Arcanum.Session.RuleMode.Original)]
    [DataRow(Arcanum.Session.RuleMode.Steamwoven)]
    public void AConsciousHeroFelledOnAnothersSubturnStandsAtOnceInOriginalAndLiesInSteamwoven(Arcanum.Session.RuleMode mode)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var (live, host, tick) = Felled(session, mode);
        tick(199);
        Assert.AreEqual((AreaKnockdownStage.Down, true), (host.Stage, host.LyingDown), "the wait of 200 ms");
        tick(1);
        if (mode == Arcanum.Session.RuleMode.Original)
        {
            Assert.AreEqual((AreaKnockdownStage.Standing, 0, 1, false), (host.Stage, live.Charges, live.GotUps, host.LyingDown), "no animation, nothing paid");
            Assert.IsNull(host.Pose);
            return;
        }
        tick(60_000);
        Assert.AreEqual((AreaKnockdownStage.Down, 0, 0), (host.Stage, live.Charges, live.GotUps));
        live.InTurnBasedRound = false;
        tick(1);
        Assert.AreEqual(AreaKnockdownStage.GettingUp, host.Stage);
    }

    private sealed class Alone : Arcanum.Session.ISessionCombatWorld
    {
        public IReadOnlyList<Arcanum.Session.SessionCombatCandidate> ScanCombatants(Arcanum.Session.SessionMapId map) => [new(Arcanum.Session.SessionCombatant.Hero, new(0, 0))];
        public Arcanum.Session.SessionCombatantFacts? CombatantFacts(Arcanum.Session.SessionMapId map, string entity) => null;
    }

    // Ledger R6878-2, R6878-3: on his own subturn the begin is paid after the same 200 ms; points he cannot pay refuse it, and he stands. Steamwoven asks at once and lets him lie.
    [TestMethod]
    [DataRow(Arcanum.Session.RuleMode.Original, true, AreaKnockdownStage.GettingUp)]
    [DataRow(Arcanum.Session.RuleMode.Original, false, AreaKnockdownStage.Standing)]
    [DataRow(Arcanum.Session.RuleMode.Steamwoven, true, AreaKnockdownStage.GettingUp)]
    [DataRow(Arcanum.Session.RuleMode.Steamwoven, false, AreaKnockdownStage.Down)]
    public void OnHisOwnSubturnTheHeroPaysOrIsRefused(Arcanum.Session.RuleMode mode, bool pays, AreaKnockdownStage then)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        Assert.AreEqual(Arcanum.Session.GameSessionDisposition.Changed, session.StartCombatRound(session.Version, new Alone()).Disposition);
        Assert.IsTrue(session.QueryCombatRound() is { Actor.IsHero: true });
        var (live, host, tick) = Felled(session, mode);
        live.Pays = pays;
        if (mode == Arcanum.Session.RuleMode.Original)
        {
            tick(199);
            Assert.AreEqual((AreaKnockdownStage.Down, 0), (host.Stage, live.Charges), "nothing is asked in the wait");
        }
        tick(1);
        Assert.AreEqual((then, 1), (host.Stage, live.Charges), "asked once");
        Assert.AreEqual(then == AreaKnockdownStage.Standing ? 1 : 0, live.GotUps);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnotherBodyInTheFallOrInTheWaitKeepsTheOneGetUp(bool inTheWait)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        session.SelectRules(Arcanum.Session.RuleMode.Original);
        var live = new Live(session, Profile(true, true)) { InTurnBasedRound = true };
        var host = new AreaHeroKnockdownHost(live);
        void Tick(long ms) { live.Ms += ms; host.Tick(); }
        host.Tick();
        host.ForceDown(true);
        Tick(0); Tick(50);
        Assert.AreEqual(AreaKnockdownStage.Falling, host.Stage);
        if (inTheWait) Tick(60_000);
        live.Body2 = Profile(true, true);
        Tick(0);
        host.ForceDown(false);
        Tick(199);
        Assert.AreEqual(AreaKnockdownStage.Down, host.Stage);
        Tick(1);
        Assert.AreEqual((AreaKnockdownStage.Standing, 0, 1), (host.Stage, live.Charges, live.GotUps));
    }

    // Ledger R6880-1: the wait is the goal's own, so a round that begins or ends in it changes only what the begin asks.
    [TestMethod]
    [DataRow(true, AreaKnockdownStage.Standing)]
    [DataRow(false, AreaKnockdownStage.GettingUp)]
    public void ARoundThatBeginsOrEndsInTheWaitDoesNotShortenIt(bool begins, AreaKnockdownStage then)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var (live, host, tick) = Felled(session, Arcanum.Session.RuleMode.Original, round: !begins);
        tick(100);
        live.InTurnBasedRound = begins;
        tick(99);
        Assert.AreEqual(AreaKnockdownStage.Down, host.Stage);
        tick(1);
        Assert.AreEqual((then, 0), (host.Stage, live.Charges));
    }

    // Ledger R6878-1 to R6878-3 (0x42E460, 0x42E590, 0x42B090): outside a round too the begin comes 200 ms after the fall, and a hero who cannot act by then stands at once. Steamwoven asks at once and lets him lie until he can act.
    [TestMethod]
    [DataRow(Arcanum.Session.RuleMode.Original, false)]
    [DataRow(Arcanum.Session.RuleMode.Original, true)]
    [DataRow(Arcanum.Session.RuleMode.Steamwoven, false)]
    [DataRow(Arcanum.Session.RuleMode.Steamwoven, true)]
    public void InRealTimeTheOneGetUpWaitsAndARefusedOneStandsInOriginalOnly(Arcanum.Session.RuleMode mode, bool paralysed)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var (live, host, tick) = Felled(session, mode, round: false);
        if (paralysed) Paralyse(session, true);
        if (mode == Arcanum.Session.RuleMode.Original)
        {
            tick(199);
            Assert.AreEqual((AreaKnockdownStage.Down, true), (host.Stage, host.LyingDown), "the wait of 200 ms");
            tick(1);
            Assert.AreEqual((paralysed ? AreaKnockdownStage.Standing : AreaKnockdownStage.GettingUp, paralysed ? 1 : 0), (host.Stage, live.GotUps));
        }
        else
        {
            tick(1);
            Assert.AreEqual(paralysed ? AreaKnockdownStage.Down : AreaKnockdownStage.GettingUp, host.Stage);
            if (paralysed)
            {
                tick(60_000);
                Assert.AreEqual((AreaKnockdownStage.Down, 0), (host.Stage, live.GotUps));
                Paralyse(session, false);
                tick(1);
                Assert.AreEqual(AreaKnockdownStage.GettingUp, host.Stage);
            }
        }
        Assert.AreEqual(0, live.Charges, "nothing is paid outside a round");
    }

    private static void Paralyse(Arcanum.Session.GameSessionOwner session, bool on)
    {
        session.WriteObjectFlag(session.Version, Arcanum.Session.SessionSpellCaster.Hero, Arcanum.Session.SessionObjectFlagField.Critter, Arcanum.Session.SessionSpellCaster.ParalysedCritterFlag, on);
        Assert.AreEqual(!on, session.QueryHeroLife()!.Status.IsActive);
    }

    // Ledger R6881-1, R6881-2 (GT36, GT37 e): a stun in the fall is lost, also when the fall ends before the stun's first step, and he stands for nothing; in the 200 ms after the fall it interrupts the get-up's goal: he stands and it plays.
    // Steamwoven lets the stun last and him lie.
    [TestMethod]
    [DataRow(Arcanum.Session.RuleMode.Original, true, true)]
    [DataRow(Arcanum.Session.RuleMode.Original, true, false)]
    [DataRow(Arcanum.Session.RuleMode.Original, false, true)]
    [DataRow(Arcanum.Session.RuleMode.Original, false, false)]
    [DataRow(Arcanum.Session.RuleMode.Steamwoven, true, true)]
    [DataRow(Arcanum.Session.RuleMode.Steamwoven, true, false)]
    [DataRow(Arcanum.Session.RuleMode.Steamwoven, false, true)]
    [DataRow(Arcanum.Session.RuleMode.Steamwoven, false, false)]
    public void AStunOnALyingHeroIsLostInTheFallInOriginalOnly(Arcanum.Session.RuleMode mode, bool inTheFall, bool round)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        session.SelectRules(mode);
        var live = new Live(session, Profile(true, true)) { InTurnBasedRound = round };
        var host = new AreaHeroKnockdownHost(live);
        void Tick(long ms) { live.Ms += ms; host.Tick(); }
        host.Tick();
        host.ForceDown(true);
        Tick(0); Tick(50);
        if (!inTheFall) Tick(60_000);
        Assert.AreEqual(inTheFall ? AreaKnockdownStage.Falling : AreaKnockdownStage.Down, host.Stage);
        Stun(session);
        host.ForceDown(false);
        Tick(60_000); Tick(60_000);
        Assert.AreEqual((AreaKnockdownStage.Down, 0), (host.Stage, live.GotUps), "the stun has ended the goal that waits: only its own step answers");
        var original = mode == Arcanum.Session.RuleMode.Original;
        Assert.AreEqual(original && inTheFall, host.LosesStun());
        Assert.AreEqual((original ? AreaKnockdownStage.Standing : AreaKnockdownStage.Down, original ? 1 : 0, 0), (host.Stage, live.GotUps, live.Charges));
        Assert.IsFalse(host.LosesStun(), "a later step of the stun finds him standing, or lying in Steamwoven");
        host.StunEnds();
        Assert.IsTrue(session.QueryHeroLife()!.Status.IsActive);
        Tick(1);
        Assert.AreEqual(original ? AreaKnockdownStage.Standing : round ? AreaKnockdownStage.Down : AreaKnockdownStage.GettingUp, host.Stage);
    }

    // Ledger R6878-4, R6881-1: a hero who fainted and came round on another's subturn lies with no goal, in the fall's art: a stun is lost on him.
    [TestMethod]
    public void AStunOnAHeroWhoCameRoundOnAnothersSubturnIsLost()
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var (_, host, tick) = Felled(session, Arcanum.Session.RuleMode.Original, faint: true);
        session.Heal(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new() { Fatigue = 1000 });
        tick(1);
        Assert.AreEqual(AreaKnockdownStage.Down, host.Stage);
        Stun(session);
        Assert.IsTrue(host.LosesStun());
        Assert.AreEqual(AreaKnockdownStage.Standing, host.Stage);
    }

    // A goal's step can come before the first Tick after a load or on a new map: the fall of before is not this hero's, so his stun plays.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AStunOfALoadedHeroIsNotLostInTheFallOfBefore(bool load)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        using var loaded = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        session.SelectRules(Arcanum.Session.RuleMode.Original);
        loaded.SelectRules(Arcanum.Session.RuleMode.Original);
        var live = new Live(session, Profile(true, true));
        var host = new AreaHeroKnockdownHost(live);
        host.Tick();
        host.ForceDown(true);
        host.Tick();
        live.Ms += 50; host.Tick();
        Assert.AreEqual(AreaKnockdownStage.Falling, host.Stage);
        if (load) live.Loaded = loaded; else live.Generation++;
        Stun(live.Session!);
        Assert.IsFalse(host.LosesStun());
        host.Tick();
        Assert.AreEqual((AreaKnockdownStage.Standing, false, 0), (host.Stage, host.LosesStun(), live.GotUps));
    }

    // Ledger R6861-1: in Original the place alone can read a wounded hero as dead; his fall goes on as a living hero's, and so does the loss of the stun.
    [TestMethod]
    public void AStunInTheFallIsLostWhenThePlaceAloneReadsTheHeroAsDead()
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero(background: 66);
        session.SelectRules(Arcanum.Session.RuleMode.Original);
        session.HeroGround = () => new(0, OutdoorTile: true);
        session.ApplyDamage(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new() { HitPoints = session.QueryHeroLife()!.Status.HitPoints - 1 });
        var live = new Live(session, Profile(true, true));
        var host = new AreaHeroKnockdownHost(live);
        host.Tick();
        host.ForceDown(true);
        host.Tick();
        live.Ms += 50; host.Tick();
        Stun(session);
        host.ForceDown(false);
        session.HeroGround = () => new(0);
        Assert.IsTrue(session.QueryHeroLife()!.Status is { IsDead: true, DeadOnlyHere: true });
        live.Ms += 60_000; host.Tick();
        Assert.AreEqual(AreaKnockdownStage.Down, host.Stage);
        Assert.AreEqual((true, AreaKnockdownStage.Standing), (host.LosesStun(), host.Stage));
    }

    // The stun of a hero who stands or gets up plays (the art is not the fall's), and a faint or a death keeps the hero down.
    [TestMethod]
    [DataRow("stands")]
    [DataRow("falls")]
    [DataRow("gets up")]
    [DataRow("faint")]
    [DataRow("death")]
    public void OnlyTheFallOfAConsciousHeroLosesTheStun(string what)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        session.SelectRules(Arcanum.Session.RuleMode.Original);
        var live = new Live(session, Profile(true, true));
        var host = new AreaHeroKnockdownHost(live);
        void Tick(long ms) { live.Ms += ms; host.Tick(); }
        host.Tick();
        if (what != "stands") { host.ForceDown(true); Tick(0); Tick(50); host.ForceDown(false); }
        if (what == "gets up") { Tick(60_000); Tick(200); }
        if (what == "faint") session.ApplyDamage(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new() { Fatigue = session.QueryHeroLife()!.Status.Fatigue + 3 });
        if (what == "death") session.Kill(session.Version, Arcanum.Session.SessionLifeTarget.Hero);
        var stage = host.Stage;
        Assert.AreEqual(what switch { "stands" => AreaKnockdownStage.Standing, "gets up" => AreaKnockdownStage.GettingUp, _ => AreaKnockdownStage.Falling }, stage);
        Assert.AreEqual(what == "falls", host.LosesStun());
        Assert.AreEqual(what == "falls" ? AreaKnockdownStage.Standing : stage, host.Stage);
    }

    private static void Stun(Arcanum.Session.GameSessionOwner session)
    {
        session.ApplyDamage(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new() { Effects = Arcanum.Simulation.Combat.CriticalHitEffects.Stun });
        Assert.IsTrue(session.QueryHeroLife()!.Status is { IsActive: false, IsUnconscious: false, IsDead: false }, "the hero is stunned");
    }

    // What happens in the 200 ms outside a round: a second knock-down starts no new fall and no new wait (GT29), a faint ends the wait and its recovery gets him up, a death keeps him down, and the sheet stands him up (R6875-3).
    [TestMethod]
    [DataRow("knock-down")]
    [DataRow("faint")]
    [DataRow("death")]
    [DataRow("sheet")]
    public void WhatHappensInTheWaitOutsideARound(string what)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var (live, host, tick) = Felled(session, Arcanum.Session.RuleMode.Original, round: false);
        tick(100);
        switch (what)
        {
            case "knock-down":
                host.ForceDown(true);
                tick(50);
                host.ForceDown(false);
                tick(49);
                Assert.AreEqual(AreaKnockdownStage.Down, host.Stage);
                tick(1);
                Assert.AreEqual(AreaKnockdownStage.GettingUp, host.Stage);
                break;
            case "faint":
                session.ApplyDamage(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new() { Fatigue = session.QueryHeroLife()!.Status.Fatigue + 3 });
                tick(60_000);
                Assert.AreEqual(AreaKnockdownStage.Down, host.Stage);
                session.Heal(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new() { Fatigue = 1000 });
                tick(1);
                Assert.AreEqual(AreaKnockdownStage.GettingUp, host.Stage, "the recovery starts it with no wait (0x45E610)");
                break;
            case "death":
                session.Kill(session.Version, Arcanum.Session.SessionLifeTarget.Hero);
                tick(60_000);
                Assert.AreEqual((AreaKnockdownStage.Down, 0), (host.Stage, live.GotUps));
                break;
            default:
                Assert.IsTrue(host.InterruptForSheet());
                Assert.AreEqual((AreaKnockdownStage.Standing, 1), (host.Stage, live.GotUps));
                tick(60_000);
                Assert.AreEqual((AreaKnockdownStage.Standing, 1), (host.Stage, live.GotUps));
                break;
        }
    }

    // Ledger R6878-4 (0x434DE0, 0x4348E0): a faint ends the knock-down's run, so a hero who comes round on another's subturn lies on, in Original too.
    [TestMethod]
    public void AFaintedHeroWhoComesRoundOnAnothersSubturnLiesOnInOriginalToo()
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var (live, host, tick) = Felled(session, Arcanum.Session.RuleMode.Original, faint: true);
        session.Heal(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new() { Fatigue = 1000 });
        tick(1); tick(60_000);
        Assert.AreEqual((AreaKnockdownStage.Down, 0, 0), (host.Stage, live.Charges, live.GotUps));
    }

    [TestMethod]
    public void AHeroThatComesRoundFromAFaintStillGetsUp()
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var live = new Live(session, Profile(true, true));
        var host = new AreaHeroKnockdownHost(live);
        host.Tick();
        session.ApplyDamage(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new() { Fatigue = session.QueryHeroLife()!.Status.Fatigue + 3 });
        host.Tick();
        live.Ms += 60_000; host.Tick();
        Assert.AreEqual(AreaKnockdownStage.Down, host.Stage);
        session.Heal(session.Version, Arcanum.Session.SessionLifeTarget.Hero, new() { Fatigue = 1000 });
        live.Ms += 1; host.Tick();
        Assert.AreEqual((AreaKnockdownStage.GettingUp, ActorDiagnosticAction.GetUp), (host.Stage, host.Pose!.Value.Action));
    }

    // Ledger DA3: the dying start plays the dying sound of the animation the kill chose, a frame late too when the goal starts late; a second death sounds again.
    [TestMethod]
    public void EachDeathOfTheHeroIsHeardOnceWithItsAnimation()
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var live = new Live(session, Profile(true, true));
        var host = new AreaHeroKnockdownHost(live);
        void Tick(long ms) { live.Ms += ms; host.Tick(); }
        host.Tick();
        session.Kill(session.Version, Arcanum.Session.SessionLifeTarget.Hero);
        Tick(1);
        Assert.AreEqual(0, live.Cries.Count, "no dying goal yet");
        live.DownRun = DyingRun(Arcanum.Simulation.Combat.DyingAnimationRules.Decapitation, lying: false);
        Tick(1); Tick(1);
        live.DownRun = null;
        session.Heal(session.Version, Arcanum.Session.SessionLifeTarget.Hero, FullRaise);
        Tick(1);
        session.Kill(session.Version, Arcanum.Session.SessionLifeTarget.Hero);
        live.DownRun = DyingRun(Arcanum.Simulation.Combat.DyingAnimationRules.FallDown, lying: false);
        Tick(1); Tick(1);
        CollectionAssert.AreEqual(new[] { Arcanum.Simulation.Combat.DyingAnimationRules.Decapitation, Arcanum.Simulation.Combat.DyingAnimationRules.FallDown }, live.Cries);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AHeroKilledStandingOrGettingUpPlaysTheKillsAnimation(bool gettingUp)
    {
        using var session = Arcanum.World.Tests.ConversationSessionFixture.CreateWithHero();
        var live = new Live(session, Profile(true, true));
        var host = new AreaHeroKnockdownHost(live);
        host.Tick();
        if (gettingUp)
        {
            host.ForceDown(true);
            host.Tick();
            live.Ms += 1000; host.Tick();
            host.ForceDown(false);
            host.Tick();
            live.Ms += 50; host.Tick();
            Assert.AreEqual(AreaKnockdownStage.GettingUp, host.Stage);
        }
        session.Kill(session.Version, Arcanum.Session.SessionLifeTarget.Hero);
        live.DownRun = DyingRun(Arcanum.Simulation.Combat.DyingAnimationRules.FallDown, lying: false);
        live.Ms += 1; host.Tick();
        Assert.AreEqual((AreaKnockdownStage.Falling, 0), (host.Stage, host.Pose!.Value.Frame), "from its first frame");
        live.Ms += 150; host.Tick();
        Assert.AreEqual((AreaKnockdownStage.Falling, 1), (host.Stage, host.Pose!.Value.Frame), "the kill's own fall is played, not cut");
        CollectionAssert.AreEqual(new[] { Arcanum.Simulation.Combat.DyingAnimationRules.FallDown }, live.Cries, "the dying sound plays once, where the animation starts");
        live.Ms += 200; host.Tick();
        Assert.AreEqual((AreaKnockdownStage.Down, 2), (host.Stage, host.Pose!.Value.Frame));
    }

    [TestMethod]
    public void AHeroDownAgainWhileGettingUpFallsFromTheStart()
    {
        var knockdown = new AreaHeroKnockdown();
        knockdown.Rebase(down: true, Fall);
        Assert.AreEqual((AreaKnockdownStage.Down, 9), (knockdown.Stage, knockdown.Frame));
        knockdown.Tick(16, false, true, Yes, Fall, GetUp);
        knockdown.Tick(200, false, true, Yes, Fall, GetUp);
        Assert.AreEqual(AreaKnockdownStage.GettingUp, knockdown.Stage);
        knockdown.Tick(16, true, true, Yes, Fall, GetUp);
        Assert.AreEqual((AreaKnockdownStage.Falling, 0), (knockdown.Stage, knockdown.Frame));
        // A conscious hero at a load stands.
        knockdown.Rebase(down: false, Fall);
        Assert.AreEqual((AreaKnockdownStage.Standing, 0, false), (knockdown.Stage, knockdown.Frame, knockdown.Lying));
    }

    [TestMethod]
    public void ABodyWithoutTheArtsStillLiesWhileDown()
    {
        var knockdown = new AreaHeroKnockdown();
        knockdown.Tick(16, true, true, Yes, null, null);
        Assert.AreEqual((AreaKnockdownStage.Down, true), (knockdown.Stage, knockdown.Lying));
        knockdown.Tick(16, false, true, Yes, null, null);
        Assert.AreEqual(AreaKnockdownStage.Standing, knockdown.Stage);
        Assert.Throws<ArgumentOutOfRangeException>(() => knockdown.Tick(-1, false, true, Yes, null, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => knockdown.Tick(double.NaN, false, true, Yes, null, null));
    }

    private static ActorDiagnosticResource Res(ActorDiagnosticAction action, uint selector, int frames) => new(action, selector, 1, 0, 8, frames, 10);

    private static ActorDiagnosticProfile Profile(bool fall, bool getUp)
    {
        var human = ActorDiagnosticProfile.HumanFixedArea;
        return ActorDiagnosticProfile.ForHeroBody(human.Idle, human.Walk, human.Run!, human.Vault!, human.Attack!, 195,
            fall ? Res(ActorDiagnosticAction.FallDown, ActorDiagnosticProfile.HumanFallDownSelector, 3) : null,
            getUp ? Res(ActorDiagnosticAction.GetUp, ActorDiagnosticProfile.HumanGetUpSelector, 2) : null);
    }

    [TestMethod]
    public void AHeroBodyCarriesTheFallAndGetUpOnlyTogether()
    {
        var both = Profile(true, true);
        CollectionAssert.AreEqual(new[] { ActorDiagnosticAction.Idle, ActorDiagnosticAction.Walk, ActorDiagnosticAction.Run, ActorDiagnosticAction.Vault,
            ActorDiagnosticAction.Attack, ActorDiagnosticAction.FallDown, ActorDiagnosticAction.GetUp }, both.Actions.ToArray());
        Assert.AreEqual(ActorDiagnosticAction.FallDown, both.ActionFor(ActorDiagnosticProfile.HumanFallDownSelector));
        Assert.AreEqual(ActorDiagnosticAction.GetUp, both.ActionFor(ActorDiagnosticProfile.HumanGetUpSelector));
        Assert.AreEqual(3, both.Resource(ActorDiagnosticAction.FallDown).FramesPerGroup);
        // The selectors: animation 7 and 8 in bits 6..10, no weapon; a body's over them names its fall file.
        Assert.AreEqual(ActorDiagnosticProfile.HumanFallDownSelector, ActorDiagnosticProfile.HumanSelector(ActorDiagnosticAction.FallDown));
        Assert.AreEqual(ActorDiagnosticProfile.HumanFixedArea.Run!.Selector, ActorDiagnosticProfile.HumanSelector(ActorDiagnosticAction.Run));
        var elf = HeroBody.For(Arcanum.Simulation.Character.CharacterRace.Elf, Arcanum.Simulation.Character.CharacterGender.Male)!.Value;
        Assert.AreEqual("art/critter/EFM/EFMUWXAh.art", elf.ArtPath(elf.Selector(ActorDiagnosticProfile.HumanFallDownSelector)));
        Assert.AreEqual("art/critter/EFM/EFMUWXAi.art", elf.ArtPath(elf.Selector(ActorDiagnosticProfile.HumanGetUpSelector)));
        foreach (var half in new[] { Profile(true, false), Profile(false, true), ActorDiagnosticProfile.HumanFixedArea })
        {
            Assert.IsNull(half.FallDown); Assert.IsNull(half.GetUp);
            Assert.AreEqual(5, half.Actions.Count);
            Assert.Throws<TerrainViewerException>(() => half.Resource(ActorDiagnosticAction.FallDown));
            Assert.Throws<TerrainViewerException>(() => half.ActionFor(ActorDiagnosticProfile.HumanGetUpSelector));
        }
    }

    // A minimal 8-bit ART: 8 groups of `frames` 1×1 frames each moving the anchor (1, 1), palette 0 white unless `palette` is false.
    internal static byte[] Art(int frames, int fps = 10, int actionFrame = 0, bool palette = true)
    {
        const int headerBytes = 132, paletteBytes = 1024, frameHeaderBytes = 28;
        var total = 8 * frames;
        var table = headerBytes + paletteBytes;
        var payload = table + total * frameHeaderBytes;
        var bytes = new byte[payload + total];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), fps);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), 8);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), palette ? 1u : 0u);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28), actionFrame);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(32), frames);
        bytes[headerBytes + 4] = 255; bytes[headerBytes + 5] = 255; bytes[headerBytes + 6] = 255; bytes[headerBytes + 7] = 255;
        for (var index = 0; index < total; index++)
        {
            var frame = table + index * frameHeaderBytes;
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame), 1);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame + 4), 1);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame + 8), 1);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame + 20), 1);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(frame + 24), 1);
            bytes[payload + index] = 1;
        }
        return bytes;
    }

    internal static HeroBodyLoad LoadWoman(params (string Name, byte[] Payload)[] downArts)
    {
        var path = Path.Combine(Path.GetTempPath(), $"arc-combat-021-{Guid.NewGuid():N}.dat");
        try
        {
            File.WriteAllBytes(path, AreaCombatTests.Dat([("art/critter/HMF/HMFUWXAa.art", Art(1)), ("art/critter/HMF/HMFUWXAb.art", Art(2)),
                ("art/critter/HMF/HMFUWXAg.art", Art(2)), ("art/critter/HMF/HMFUWXAn.art", Art(2)), ("art/critter/HMF/HMFUWXBu.art", Art(3, actionFrame: 1)),
                .. downArts]));
            using var archive = DatArchive.Open(path);
            return HeroBodyArt.Load(archive, HeroBody.HumanFemale);
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void AHeroBodyReadsItsFallAndGetUpOnlyWhenBothRead()
    {
        // Five used groups a frame: 1 + 2 + 2 + 2 + 3 = 10 frames → 50 keys, with a 4-frame fall and a 3-frame get-up 35 more.
        var both = LoadWoman(("art/critter/HMF/HMFUWXAh.art", Art(4, 11)), ("art/critter/HMF/HMFUWXAi.art", Art(3, 14)));
        Assert.AreEqual((4, 11, 3, 14), (both.Profile.FallDown!.FramesPerGroup, both.Profile.FallDown.RawFramesPerSecond,
            both.Profile.GetUp!.FramesPerGroup, both.Profile.GetUp.RawFramesPerSecond));
        Assert.AreEqual((85, 85), (both.Profile.DistinctKeys, both.Textures.Count));
        Assert.AreEqual(ActorDiagnosticProfile.HumanFallDownSelector, both.Profile.FallDown.Selector);
        Assert.AreEqual(ActorDiagnosticAction.FallDown, both.Plan(new ActorDiagnosticPlacementInput(6, 1, 0, 0, 0, 0, ActorDiagnosticRenderBranch.NormalUncached,
            100, false, ActorDiagnosticAction.FallDown, 5, 3, 0, 0, 0, 0, 0, 0)).Current.Action);
        // Without both, or with one that does not read in the body's palette, the body loads without them (no failure).
        foreach (var load in new[] { LoadWoman(), LoadWoman(("art/critter/HMF/HMFUWXAh.art", Art(4))),
            LoadWoman(("art/critter/HMF/HMFUWXAh.art", Art(4)), ("art/critter/HMF/HMFUWXAi.art", Art(3, palette: false))),
            LoadWoman(("art/critter/HMF/HMFUWXAh.art", [1, 2, 3]), ("art/critter/HMF/HMFUWXAi.art", Art(3))) })
        {
            Assert.IsNull(load.Profile.FallDown); Assert.IsNull(load.Profile.GetUp);
            Assert.AreEqual((50, 50, 5), (load.Profile.DistinctKeys, load.Textures.Count, load.Profile.Actions.Count));
        }
        // A required ART that does not read still fails the body.
        Assert.ThrowsExactly<TerrainViewerException>(() =>
        {
            var path = Path.Combine(Path.GetTempPath(), $"arc-combat-021-{Guid.NewGuid():N}.dat");
            try
            {
                File.WriteAllBytes(path, AreaCombatTests.Dat([("art/critter/HMF/HMFUWXAa.art", Art(1, palette: false))]));
                using var archive = DatArchive.Open(path);
                HeroBodyArt.Load(archive, HeroBody.HumanFemale);
            }
            finally { File.Delete(path); }
        });
    }

    /// <summary>ARC-COMBAT-1793 (AC1): the hero body reads the optional bloody dying ARTs (17, 18, 19; weapon part cleared like the fall) each on its own, within the key cap; a missing or over-cap one is a typed fallback to the fall.</summary>
    [TestMethod]
    public void AHeroBodyReadsTheBloodyDyingArtsEachOptionally()
    {
        var fall = ("art/critter/HMF/HMFUWXAh.art", Art(4, 11)); var getUp = ("art/critter/HMF/HMFUWXAi.art", Art(3, 14));
        // Five used groups a frame: 50 keys, the fall and get-up 35 more, then 5 a frame of each dying ART.
        var all = LoadWoman(fall, getUp, ("art/critter/HMF/HMFUWXAr.art", Art(6, 12)), ("art/critter/HMF/HMFUWXAs.art", Art(7, 13)), ("art/critter/HMF/HMFUWXAt.art", Art(5, 9)));
        Assert.AreEqual((6, 12, 7, 13, 5, 9), (all.Profile.Decapitation!.FramesPerGroup, all.Profile.Decapitation.RawFramesPerSecond, all.Profile.BlownOutChunk!.FramesPerGroup,
            all.Profile.BlownOutChunk.RawFramesPerSecond, all.Profile.SeveredLeg!.FramesPerGroup, all.Profile.SeveredLeg.RawFramesPerSecond));
        Assert.AreEqual((85 + 5 * (6 + 7 + 5), 85 + 5 * (6 + 7 + 5)), (all.Profile.DistinctKeys, all.Textures.Count));
        Assert.AreEqual(ActorDiagnosticProfile.HumanDecapitationSelector, all.Profile.Decapitation.Selector);
        Assert.AreEqual(ActorDiagnosticProfile.HumanBlownOutChunkSelector, all.Profile.BlownOutChunk.Selector);
        Assert.AreEqual(ActorDiagnosticProfile.HumanSeveredLegSelector, all.Profile.SeveredLeg.Selector);
        Assert.AreEqual(ActorDiagnosticAction.SeveredLeg, all.Profile.ActionFor(ActorDiagnosticProfile.HumanSeveredLegSelector));
        Assert.AreEqual(ActorDiagnosticAction.Decapitation, all.Plan(new ActorDiagnosticPlacementInput(6, 1, 0, 0, 0, 0, ActorDiagnosticRenderBranch.NormalUncached,
            100, false, ActorDiagnosticAction.Decapitation, 5, 3, 0, 0, 0, 0, 0, 0)).Current.Action);
        // The animation the dying goal names picks the ART; the plain fall (7) and any other number pick the fall.
        Assert.AreEqual((ActorDiagnosticAction.Decapitation, 6), (all.Profile.DyingArt(17)!.Value.Action, all.Profile.DyingArt(17)!.Value.Resource.FramesPerGroup));
        Assert.AreEqual(ActorDiagnosticAction.BlownOutChunk, all.Profile.DyingArt(18)!.Value.Action);
        Assert.AreEqual(ActorDiagnosticAction.SeveredLeg, all.Profile.DyingArt(19)!.Value.Action);
        Assert.AreEqual(ActorDiagnosticAction.FallDown, all.Profile.DyingArt(7)!.Value.Action);
        Assert.AreEqual(ActorDiagnosticAction.FallDown, all.Profile.DyingArt(0)!.Value.Action);
        // One missing, or one that does not read in the body's palette: that ART falls back to the fall, the others still load.
        foreach (var partial in new[] { LoadWoman(fall, getUp, ("art/critter/HMF/HMFUWXAr.art", Art(6)), ("art/critter/HMF/HMFUWXAt.art", Art(5))),
            LoadWoman(fall, getUp, ("art/critter/HMF/HMFUWXAr.art", Art(6)), ("art/critter/HMF/HMFUWXAs.art", Art(7, palette: false)), ("art/critter/HMF/HMFUWXAt.art", Art(5))),
            LoadWoman(fall, getUp, ("art/critter/HMF/HMFUWXAr.art", Art(6)), ("art/critter/HMF/HMFUWXAs.art", [1, 2, 3]), ("art/critter/HMF/HMFUWXAt.art", Art(5))) })
        {
            Assert.IsNull(partial.Profile.BlownOutChunk);
            Assert.IsNotNull(partial.Profile.Decapitation); Assert.IsNotNull(partial.Profile.SeveredLeg);
            Assert.AreEqual(ActorDiagnosticAction.FallDown, partial.Profile.DyingArt(18)!.Value.Action);
            Assert.AreEqual(ActorDiagnosticAction.Decapitation, partial.Profile.DyingArt(17)!.Value.Action);
            Assert.AreEqual(85 + 5 * (6 + 5), partial.Profile.DistinctKeys);
        }
        // Over the key cap (768): 85 keys + 5 x 64 frames twice fits (725); a third such ART (1045) is left out and falls back to the fall; a smaller later one would still fit, a larger one would not.
        var capped = LoadWoman(fall, getUp, ("art/critter/HMF/HMFUWXAr.art", Art(64)), ("art/critter/HMF/HMFUWXAs.art", Art(64)), ("art/critter/HMF/HMFUWXAt.art", Art(64)));
        Assert.IsNotNull(capped.Profile.Decapitation); Assert.IsNotNull(capped.Profile.BlownOutChunk);
        Assert.IsNull(capped.Profile.SeveredLeg);
        Assert.AreEqual(ActorDiagnosticAction.FallDown, capped.Profile.DyingArt(19)!.Value.Action);
        Assert.AreEqual(ActorDiagnosticAction.BlownOutChunk, capped.Profile.DyingArt(18)!.Value.Action);
        Assert.AreEqual(85 + 5 * 128, capped.Profile.DistinctKeys);
        // An ART with more frames than the decoder admits (64 a group) does not read: a typed fallback too.
        Assert.IsNull(LoadWoman(fall, getUp, ("art/critter/HMF/HMFUWXAr.art", Art(100))).Profile.Decapitation);
        // A body with no fall takes no dying art either: nothing is drawn falling (the hero lies without a drawn fall).
        var bare = LoadWoman(("art/critter/HMF/HMFUWXAr.art", Art(6)));
        Assert.IsNull(bare.Profile.Decapitation);
        Assert.IsNull(bare.Profile.DyingArt(17)); Assert.IsNull(bare.Profile.DyingArt(7));
    }

    [TestMethod]
    public void TheDownPoseWinsOverTheAttackPoseOnASettledActor()
    {
        using var fixture = new GridWireFixture();
        var actor = new DiagnosticGridActor();
        actor.Configure(fixture.Snapshot, SimulationTime.At(0), StepDuration.Of(8));
        actor.AttackPose = (ActorDiagnosticAction.Attack, 3, 4);
        Assert.AreEqual((ActorDiagnosticAction.Attack, 3, 4), (actor.State.Action, actor.State.Facing, actor.CurrentFrame));
        actor.DownPose = (ActorDiagnosticAction.FallDown, 6, 2);
        Assert.AreEqual((ActorDiagnosticAction.FallDown, 6, 2), (actor.State.Action, actor.State.Facing, actor.CurrentFrame));
        actor.DownPose = null;
        Assert.AreEqual(ActorDiagnosticAction.Attack, actor.State.Action);
        // A new session drops both poses.
        actor.DownPose = (ActorDiagnosticAction.GetUp, 1, 0);
        actor.Configure(fixture.Snapshot, SimulationTime.At(0), StepDuration.Of(8));
        Assert.IsNull(actor.DownPose);
        Assert.AreEqual(ActorDiagnosticAction.Idle, actor.State.Action);
    }

    [TestMethod]
    public void AConcealedHeroCrouchesWhereItStandsUnderEveryOtherPose()
    {
        using var fixture = new GridWireFixture();
        var body = LoadWoman(("art/critter/HMF/HMFUWXAf.art", Art(4)));
        Assert.AreEqual(ActorDiagnosticProfile.HumanCrouchSelector, body.Profile.Crouch!.Selector);
        Assert.AreEqual(ActorDiagnosticAction.Crouch, body.Profile.ActionFor(ActorDiagnosticProfile.HumanCrouchSelector));
        var actor = new DiagnosticGridActor();
        actor.Configure(fixture.Snapshot, SimulationTime.At(0), StepDuration.Of(8));
        actor.Crouch = AreaCrouchFrame.Last;
        Assert.AreEqual(ActorDiagnosticAction.Idle, actor.State.Action, "a body without the ART stands");
        actor.UseProfile(body.Profile, body.Timing);
        var facing = actor.StandingFacing;
        Assert.AreEqual((ActorDiagnosticAction.Crouch, facing, 3), (actor.State.Action, actor.State.Facing, actor.CurrentFrame));
        actor.TurnedFacing = ((facing + 2) % 8, actor.Session!.State.Facing);
        Assert.AreEqual((ActorDiagnosticAction.Crouch, (facing + 2) % 8), (actor.State.Action, actor.State.Facing), "a turn in place stays crouched");
        actor.Crouch = AreaCrouchFrame.First;
        Assert.AreEqual((ActorDiagnosticAction.Crouch, 0), (actor.State.Action, actor.CurrentFrame));
        actor.AttackPose = (ActorDiagnosticAction.Attack, 3, 1);
        Assert.AreEqual(ActorDiagnosticAction.Attack, actor.State.Action);
        actor.AttackPose = null; actor.Crouch = null;
        Assert.AreEqual(ActorDiagnosticAction.Idle, actor.State.Action);
        Assert.IsTrue(actor.ObserveCrouch(null, concealed: true)); Assert.AreEqual(3, actor.CurrentFrame);
        actor.AttackPose = (ActorDiagnosticAction.Attack, 3, 1);
        Assert.IsTrue(actor.ObserveCrouch(null, concealed: true)); actor.AttackPose = null;
        Assert.AreEqual((ActorDiagnosticAction.Crouch, 0), (actor.State.Action, actor.CurrentFrame), "the attack's end node writes the first frame");
        Assert.IsFalse(actor.ObserveCrouch(null, concealed: true)); Assert.IsTrue(actor.ObserveCrouch(null, concealed: false));
    }

    // 0x45EE90 writes the last frame, a run's end node (0x42B090) the first.
    [TestMethod]
    public void TheCrouchShowsItsLastFrameUntilTheHeroHasDoneSomething()
    {
        var crouch = new AreaHeroCrouch();
        Assert.IsNull(crouch.Observe(null, concealed: false, acts: false));
        Assert.AreEqual(AreaCrouchFrame.Last, crouch.Observe(null, true, false));
        Assert.AreEqual(AreaCrouchFrame.Last, crouch.Observe(null, true, false));
        Assert.AreEqual(AreaCrouchFrame.First, crouch.Observe(null, true, true));
        Assert.AreEqual(AreaCrouchFrame.First, crouch.Observe(null, true, false));
        Assert.IsNull(crouch.Observe(null, false, false));
        Assert.AreEqual(AreaCrouchFrame.Last, crouch.Observe(null, true, false), "concealed again");
    }
}
