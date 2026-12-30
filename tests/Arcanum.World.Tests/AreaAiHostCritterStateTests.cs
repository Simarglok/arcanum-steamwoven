using System.Reflection;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-DEV-137 (MIG13 S6, goal-table.md §3.5): the AI host steps the critter-state goals the session starts on an NPC's life step. A death plays the dying goal frame by frame and leaves
/// its last frame (the pool of the viewer waits for the run), a knock-down of a conscious NPC falls, gets up and stands, a stun lasts its animation's plays (the count from constitution) and then clears the stunned bit
/// (at once when the viewer reads no stun ART). The host records the art the goals set. Invented sectors and NPCs, no original data.
/// </summary>
[TestClass]
public sealed class AreaAiHostCritterStateTests
{
    private static (AreaAiHostRebindTests.Fixture Fixture, AreaAiHost Host, SessionLifeTarget Target, Arcanum.World.FrameStep Step) Open(Func<string, int, AiAnimationClip?>? clips)
    {
        var f = AreaAiHostRebindTests.Open();
        var scene = f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]) with { AnimationClip = clips ?? ((_, _) => null) };
        var host = f.Build(scene);
        var target = f.Combat.Build(f.Session, f.A).Combat?.Target ?? throw new AssertFailedException("the NPC has no combat build");
        return (f, host, target, host.Frames());
    }

    private static bool Running(AreaAiHost host, string who) => host.Session.QueryGoals().RunsOf(who).Any(r => r.Bottom.Goal is GoalType.AnimateStunned or GoalType.KnockDown or GoalType.GetUp or GoalType.Dying);

    private static int Drive(AreaAiHost host, Arcanum.World.FrameStep step, string who, Action? each = null)
    {
        var frames = 0;
        for (; frames < 400 && Running(host, who); frames++)
        {
            step.AdvanceHost(50);
            each?.Invoke();
        }
        return frames;
    }

    private sealed class OverlayPorts : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    [TestMethod]
    public void TheBodyDecayOfAMapNpcLeavesNoGoalRunOfIt()
    {
        // ARC-SCRIPT-3964 (0x43CCA0 → 0x423FF0, TZ64): the decay's destroy reaches the AI host (ISessionAiWorld.Destroy), which kills every run of the NPC. The pass runs through the cast host, as the frame step's does.
        using var f = AreaAiHostRebindTests.Open();
        var steps = AreaAiHostRebindTests.Sector(0, 0);
        AreaAiHost? host = null;
        var caster = new SessionSpellCaster(f.Session, _ => null, new AreaSpellCastMap(f.Session, 1, steps, [f.RowA, f.RowB], f.Combat, () => new(0, 0), () => null),
            new AreaEventWorld(() => f.Combat, () => null, ai: () => host));
        host = f.Build(f.Scene(0, steps, [AreaAiHostRebindTests.NpcA(f)]) with { Spells = () => caster });
        var target = f.Combat.Build(f.Session, f.A).Combat?.Target ?? throw new AssertFailedException("the NPC has no combat build");
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.Kill(f.Session.Version, target).Disposition);
        // The second NPC stands for another object, whose overlay stays.
        foreach (var owner in new[] { f.A, f.B })
            Assert.IsTrue(f.Session.StartGoal(new(owner, GoalStarters.NoInterrupt, new GoalFrame(GoalType.EyeCandy)), new OverlayPorts()).Started, owner);
        Assert.AreEqual(f.A, caster.CastIdOf(f.A), "a map NPC's cast id is its entity: its spell runs and overlays are told under it");
        Assert.AreEqual(ClockMutationDisposition.Changed,
            f.Session.AdvanceGameTime(f.Session.QueryClockSnapshot().Token, BloodPoolRules.CritterDecayDelayMs, ClockAdvanceReason.OrdinaryAdvance).Disposition);

        var fired = caster.ProcessEvents().BodyDecays.Single();

        Assert.AreEqual((f.A, SessionBodyDecayOutcome.Removed), (fired.Entity, fired.Outcome));
        Assert.AreEqual(0, f.Session.QueryGoals().RunsOf(f.A).Count(r => !r.Done), "no goal run of the corpse is left");
        Assert.AreEqual(1, f.Session.QueryGoals().RunsOf(f.B).Count(r => !r.Done), "another object's run stays");
    }

    [TestMethod]
    public void AKilledNpcPlaysItsDyingGoalFrameByFrameAndKeepsTheLastFrame()
    {
        var (f, host, target, step) = Open((_, animation) => animation == 7 ? new(5, 10) : null);
        using var fixture = f;
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.Kill(f.Session.Version, target).Disposition);
        Assert.IsTrue(host.DyingRunning(f.A), "the kill started the dying goal on the table");
        var seen = new SortedSet<int>();
        var frames = Drive(host, step, f.A, () => { if (host.ArtOf(f.A) is { } art) seen.Add(art.Frame); });
        Assert.IsTrue(frames < 400, "the dying goal ended");
        Assert.IsFalse(host.DyingRunning(f.A), "the pool of blood no longer waits");
        Assert.AreEqual((7, 4), host.ArtOf(f.A), $"the last frame stays; frames={frames} trace={host.TraceOf(f.A)?.Step} seen={string.Join(",", seen)}");
        Assert.IsTrue(seen.Count >= 3, "its frames were shown on the way: " + string.Join(",", seen));
        Assert.AreEqual(DyingAnimationRules.FallDown, host.ShownAnimation(f.A));
    }

    // Ledger R5781-1: the fall goes to its last frame at once, whatever killed. A standing NPC would play 17 for the head blow, 18 for damage with no hit location (a spell, a burn, a trap) and the whole fall for a death spell.
    [TestMethod]
    [DataRow("head blow")]
    [DataRow("spell or fire")]
    [DataRow("death spell")]
    public void AnNpcKilledWhileItFallsLiesAtOnceOnTheLastFrameOfItsFall(string how)
    {
        var (f, host, target, step) = Open(Clips);
        using var fixture = f;
        KnockDown(f, target);
        for (var i = 0; i < 100 && host.ArtOf(f.A) is not (7, 3); i++) step.AdvanceHost(50);
        Assert.AreEqual((7, 3), host.ArtOf(f.A), "the kill comes at a middle frame of the fall");
        var damage = how switch
        {
            "head blow" => new LifeDamage { HitPoints = 5000, Location = HitLocation.Head },
            "spell or fire" => new LifeDamage { HitPoints = 5000 },
            _ => new LifeDamage { HitPoints = 5000, PlainDeath = true },
        };
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ApplyDamage(f.Session.Version, target, damage).Disposition);
        Assert.IsTrue(host.DyingRunning(f.A) && host.DeathKeepsFall(f.A));
        step.AdvanceHost(50);
        Assert.IsFalse(host.DyingRunning(f.A), "the pool of blood comes in the same step");
        Assert.AreEqual((7, 11), host.ArtOf(f.A));
        Assert.IsTrue(host.DeathKeepsFall(f.A));
        var loaded = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f)]) with { AnimationClip = Clips });
        Assert.AreEqual((7, 11), (loaded.ShownAnimation(f.A), loaded.ShownFrame(f.A)), "and lies so for a host that sees the body for the first time");
    }

    [TestMethod]
    [DataRow("fall not started")]
    [DataRow("waits to get up")]
    [DataRow("gets up")]
    public void AnNpcKilledBeforeItFallsOrWhileItGetsUpPlaysTheKillsAnimation(string when)
    {
        var (f, host, target, step) = Open(Clips);
        using var fixture = f;
        KnockDown(f, target);
        bool Ready() => when switch
        {
            "fall not started" => true,
            "waits to get up" => host.RunOf(f.A)?.Bottom.Goal == GoalType.GetUp,
            _ => host.ArtOf(f.A) is (8, 1),
        };
        for (var i = 0; i < 100 && !Ready(); i++) step.AdvanceHost(50);
        Assert.IsTrue(Ready());
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ApplyDamage(f.Session.Version, target, new LifeDamage { HitPoints = 5000 }).Disposition);
        var dying = f.Session.QueryGoals().RunsOf(f.A).Single(r => !r.Done && r.Bottom.Goal == GoalType.Dying).Bottom.Animation;
        Assert.AreEqual(DyingAnimationRules.BlownOutChunk, dying);
        Assert.IsFalse(host.DeathKeepsFall(f.A), "said at the kill, when the host may still show the fall");
        var seen = new SortedSet<int>();
        Drive(host, step, f.A, () => { if (host.ArtOf(f.A) is (18, var frame)) seen.Add(frame); });
        Assert.AreEqual((18, 4), host.ArtOf(f.A));
        Assert.IsTrue(seen.Count > 2, "frame by frame: " + string.Join(",", seen));
    }

    private static void Raise(AreaAiHostRebindTests.Fixture f, SessionLifeTarget target)
    {
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.Heal(f.Session.Version, target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Disposition);
        Assert.IsTrue(f.Session.QueryLife(target).View?.Status is { IsDead: false, IsUnconscious: false }, "alive and awake");
    }

    // Ledger R6321-1: the raise writes the standing art, whatever animation the NPC died in; nothing looks at the art between the death and the raise in the last two rows.
    [TestMethod]
    [DataRow("plain fall", 7)]
    [DataRow("head blow", 17)]
    [DataRow("spell or fire", 18)]
    [DataRow("killed in its fall", 7)]
    [DataRow("killed in its fall, raised in the same step", 7)]
    [DataRow("raised before the dying goal's first step", 0)]
    public void ARaisedNpcStandsAtOnceWhateverAnimationItDiedIn(string how, int lies)
    {
        var (f, host, target, step) = Open(Clips);
        using var fixture = f;
        WorldAssembly.BindKillNotice(f.Session, host, f.Session.QueryActor().Map.RuntimeMap);
        if (how.StartsWith("killed in its fall", StringComparison.Ordinal))
        {
            KnockDown(f, target);
            for (var i = 0; i < 100 && host.ArtOf(f.A) is not (7, 3); i++) step.AdvanceHost(50);
            Assert.AreEqual((7, 3), host.ArtOf(f.A));
        }
        var damage = new LifeDamage { HitPoints = 5000, Location = how == "head blow" ? HitLocation.Head : default, PlainDeath = how is "plain fall" or "raised before the dying goal's first step" };
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ApplyDamage(f.Session.Version, target, damage).Disposition);
        if (!how.Contains("raised", StringComparison.Ordinal))
        {
            Drive(host, step, f.A);
            Assert.AreEqual(lies, host.ArtOf(f.A)?.Animation);
        }

        Raise(f, target);

        Assert.IsNull(host.ArtOf(f.A), "at once");
        Assert.AreEqual((0, 0), (host.ShownAnimation(f.A), host.ShownFrame(f.A)));
        for (var i = 0; i < 40; i++) { step.AdvanceHost(50); Assert.IsFalse(host.ArtOf(f.A) is { Animation: not 0 }, "and it stays up"); }
        Assert.IsFalse(host.DyingRunning(f.A));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnNpcRaisedWhileItsDeathStillPlaysStands(bool plain)
    {
        var (f, host, target, step) = Open(Clips);
        using var fixture = f;
        f.Session.ApplyDamage(f.Session.Version, target, new LifeDamage { HitPoints = 5000, PlainDeath = plain });
        for (var i = 0; i < 100 && host.ArtOf(f.A) is not (7 or 18, 2); i++) step.AdvanceHost(50);
        Assert.AreEqual((plain ? 7 : 18, 2), host.ArtOf(f.A), "the death is under way");

        Raise(f, target);

        for (var i = 0; i < 40; i++) { Assert.IsNull(host.ArtOf(f.A)); step.AdvanceHost(50); }
        Assert.IsFalse(host.DyingRunning(f.A), "the dying goal ran out");
    }

    [TestMethod]
    public void ALivingNpcKnockedDownKeepsItsFallAlsoAfterADeathAndARaise()
    {
        var (f, host, target, step) = Open(Clips);
        using var fixture = f;
        for (var life = 0; life < 2; life++)
        {
            KnockDown(f, target);
            var seen = new SortedSet<int>();
            Drive(host, step, f.A, () => { if (host.ArtOf(f.A) is (7, var frame)) seen.Add(frame); });
            CollectionAssert.IsSubsetOf(new[] { 0, 5, 11 }, seen.ToArray(), $"life {life}: the whole fall shows: {string.Join(",", seen)}");
            f.Session.ApplyDamage(f.Session.Version, target, new LifeDamage { Fatigue = 5000 });
            Drive(host, step, f.A);
            Assert.AreEqual((7, 11), host.ArtOf(f.A), $"life {life}: the unconscious one lies");
            Assert.AreEqual(GameSessionDisposition.Changed, f.Session.Kill(f.Session.Version, target).Disposition);
            Drive(host, step, f.A);
            Raise(f, target);
            Assert.IsNull(host.ArtOf(f.A), $"life {life}: raised, it stands");
        }
    }

    private static AiAnimationClip? Clips(string npc, int animation) => animation switch { 7 => new(12, 10), 8 => new(5, 10), _ => new(5, 10) };

    private static void KnockDown(AreaAiHostRebindTests.Fixture f, SessionLifeTarget target) =>
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.ApplyDamage(f.Session.Version, target, new LifeDamage { Effects = CriticalHitEffects.Knockdown, HitPoints = 1 }).Disposition);

    [TestMethod]
    public void TheEndOfAnNpcsDyingAnimationFiresItsWornItemsDyingEvent()
    {
        // ARC-MAGIC-3592 (0x42FF40): the dying goal's last node, not the kill, asks for the event through the shown map's cast host.
        using var f = AreaAiHostRebindTests.Open();
        var steps = AreaAiHostRebindTests.Sector(0, 0);
        var item = f.B; // any valid entity id serves as the worn item
        var map = DispatchProxy.Create<ISpellCastMap, WornMap>();
        ((WornMap)(object)map).Inner = new AreaSpellCastMap(f.Session, 1, steps, [f.RowA, f.RowB], f.Combat, () => new(0, 0), () => null);
        ((WornMap)(object)map).Wearer = f.A;
        ((WornMap)(object)map).Item = item;
        AreaAiHost? host = null;
        var caster = new SessionSpellCaster(f.Session, _ => null, map, new AreaEventWorld(() => f.Combat, () => null, ai: () => host));
        var triggers = new Triggers();
        caster.ItemTriggers = triggers;
        host = f.Build(f.Scene(0, steps, [AreaAiHostRebindTests.NpcA(f)]) with { AnimationClip = (_, animation) => animation == 7 ? new(5, 10) : null, Spells = () => caster });
        var step = host.Frames();
        var target = f.Combat.Build(f.Session, f.A).Combat?.Target ?? throw new AssertFailedException("the NPC has no combat build");
        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.Kill(f.Session.Version, target).Disposition);
        Assert.IsTrue(host.DyingRunning(f.A));
        Drive(host, step, f.A, () => { if (host.DyingRunning(f.A)) Assert.AreEqual(0, triggers.Calls.Count, "the animation still plays"); });
        Assert.IsFalse(host.DyingRunning(f.A));
        CollectionAssert.AreEqual(new[] { (0x100000u, item, f.A, (string?)null) }, triggers.Calls, "the dying with no other object, once");
    }

    public class WornMap : DispatchProxy
    {
        public ISpellCastMap Inner = null!;
        public string Wearer = "", Item = "";
        protected override object? Invoke(MethodInfo? method, object?[]? args) =>
            method!.Name == nameof(ISpellCastMap.WornItems) && (string)args![0]! == Wearer
                ? new[] { new SpellAcidItem(Item, 1005, true, 0) } : method.Invoke(Inner, args);
    }

    private sealed class Triggers : ISessionItemTriggers
    {
        public List<(uint Mask, string Item, string Holder, string? Other)> Calls { get; } = [];
        public bool Supports(string item) => true;
        public SessionItemTriggerResult Fire(uint eventMask, string item, string holder, string? other = null, SpellLocation tile = default, string? runOther = null)
        {
            Calls.Add((eventMask, item, holder, other));
            return SessionItemTriggerResult.None;
        }
        public SessionItemTriggerResult Withdraw(uint eventMask, string item, string holder) => SessionItemTriggerResult.None;
        public SessionItemTriggerResult Remove(string item, string holder) => SessionItemTriggerResult.None;
    }

    [TestMethod]
    public void ADeathByAHeadHitShowsTheDecapitationAnimation()
    {
        var (f, host, target, step) = Open((_, animation) => new(3, 10));
        using var fixture = f;
        Assert.AreEqual(GameSessionDisposition.Changed,
            f.Session.ApplyDamage(f.Session.Version, target, new LifeDamage { HitPoints = 5000, Location = HitLocation.Head }).Disposition);
        var run = host.Session.QueryGoals().RunsOf(f.A).Single();
        Assert.AreEqual(GoalType.Dying, run.Bottom.Goal);
        Assert.IsTrue(run.Bottom.Animation is 7 or 17, "the death animation of the damage: " + run.Bottom.Animation);
        Drive(host, step, f.A);
        Assert.AreEqual(run.Bottom.Animation, host.ArtOf(f.A)?.Animation);
    }

    [TestMethod]
    public void AKnockedDownConsciousNpcFallsGetsUpAndStandsAndBecomesTheRightMover()
    {
        var (f, host, target, step) = Open((_, animation) => animation switch { 7 => new(4, 10), 8 => new(3, 20), _ => null });
        using var fixture = f;
        f.Session.ApplyDamage(f.Session.Version, target, new LifeDamage { Effects = CriticalHitEffects.Knockdown, HitPoints = 1 });
        var shown = new List<int>();
        var lying = false;
        Drive(host, step, f.A, () =>
        {
            if (host.ArtOf(f.A) is { } art && (shown.Count == 0 || shown[^1] != art.Animation)) shown.Add(art.Animation);
            lying |= host.Mover(f.A).KnockedDown;
        });
        CollectionAssert.AreEqual(new[] { 7, 8 }, shown, "the fall, then the get-up");
        Assert.IsTrue(lying, "while it lay conscious the executor saw it knocked down");
        Assert.IsNull(host.ArtOf(f.A), "standing again");
        Assert.IsFalse(host.Mover(f.A).KnockedDown);
    }

    [TestMethod]
    public void AStunLastsItsAnimationsPlaysAndThenClearsTheStunnedBit()
    {
        var (f, host, target, step) = Open((_, animation) => animation == 23 ? new(3, 10) : null);
        using var fixture = f;
        f.Session.ApplyDamage(f.Session.Version, target, new LifeDamage { Effects = CriticalHitEffects.Stun });
        Assert.IsTrue(f.Session.QueryLifeRecord(f.A)!.Value.State.Conditions.HasFlag(LifeConditions.Stunned));
        var before = host.NowMs;
        var frames = Drive(host, step, f.A);
        Assert.IsTrue(frames < 400, "the stun ended");
        // One play of 3 frames at 10 per second is 2 delays of 100 ms; the count (20 − constitution) / 2 of the fixture's NPC is at least 1.
        Assert.IsTrue(host.NowMs - before >= 200, $"it played its animation: {host.NowMs - before} ms");
        Assert.IsFalse(f.Session.QueryLifeRecord(f.A)!.Value.State.Conditions.HasFlag(LifeConditions.Stunned), "the end node cleared the bit");
        Assert.IsNull(host.ArtOf(f.A), "and stood the critter up");
    }

    [TestMethod]
    public void AStunWhoseArtTheViewerCannotReadEndsAtOnce()
    {
        var (f, host, target, step) = Open(null);
        using var fixture = f;
        f.Session.ApplyDamage(f.Session.Version, target, new LifeDamage { Effects = CriticalHitEffects.Stun });
        Drive(host, step, f.A);
        Assert.IsFalse(f.Session.QueryLifeRecord(f.A)!.Value.State.Conditions.HasFlag(LifeConditions.Stunned));
        Assert.IsNull(host.ArtOf(f.A));
    }

    [TestMethod]
    public void TheAiGateSeesAStunRunAsTheStunAnimationRunning()
    {
        var (f, host, target, _) = Open((_, animation) => animation == 23 ? new(3, 10) : null);
        using var fixture = f;
        Assert.IsFalse(host.StunAnimationRunning(f.A));
        f.Session.ApplyDamage(f.Session.Version, target, new LifeDamage { Effects = CriticalHitEffects.Stun });
        Assert.IsTrue(host.StunAnimationRunning(f.A), "the first run is the stun: the gate does not clear its bit (GT35)");
    }

    // The original reads the first run only and so frees a stunned critter that spreads out (ledger R6693-5): a technical bug, fixed in both settings.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void ASpreadOutThatBeganBeforeTheStunDoesNotHideItFromTheAiGate(RuleMode mode)
    {
        var (f, host, target, _) = Open((_, animation) => animation == 23 ? new(3, 10) : null);
        using var fixture = f;
        Assert.AreNotEqual(GameSessionDisposition.Rejected, f.Session.SelectRules(mode));
        Assert.IsTrue(f.Session.StartGoal(new(f.A, GoalStarters.NoInterrupt, new GoalFrame(GoalType.SpreadOut)), new OverlayPorts()).Started);
        f.Session.ApplyDamage(f.Session.Version, target, new LifeDamage { Effects = CriticalHitEffects.Stun });
        Assert.AreEqual(GoalType.SpreadOut, f.Session.QueryGoals().FirstRunOf(f.A)!.Bottom.Goal, "the stun's interrupt leaves it in the lower slot");
        Assert.IsTrue(host.StunAnimationRunning(f.A));
    }

    [TestMethod]
    public void AnNpcWithNoGoalShowsWhatItsLifeSaysAndAStaleDyingArtGoesWhenItLives()
    {
        var (f, host, target, step) = Open(null);
        using var fixture = f;
        Assert.AreEqual(0, host.ShownAnimation(f.A));
        f.Session.ApplyDamage(f.Session.Version, target, new LifeDamage { Fatigue = 5000 });
        Assert.AreEqual(DyingAnimationRules.FallDown, host.ShownAnimation(f.A), "an unconscious NPC with no art written lies in its fall");
        host.ShowArt(f.A, 17, 2);
        Assert.IsNull(host.ArtOf(f.A), "a dying animation of a critter that is not dead is a stale write");
    }
}
