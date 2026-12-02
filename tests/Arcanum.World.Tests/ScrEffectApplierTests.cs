using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-3525 (slice 2a): the shared applier of a script run's session-state effects, over a synthetic session (invented flag and script
/// numbers, no original data). Both script hosts call it, so these cases hold for the use host and the dialog host alike.
/// </summary>
[TestClass]
public sealed class ScrEffectApplierTests
{
    private static GameSessionOwner Create()
    {
        var profile = new ProfileBinding(1, "steamwoven-normalized-clock-v1", "9bd80511f8663a41a25a20a701959e394e0065e4ffc68a8dc69fe19c23678d52",
            new string('a', 64), new string('c', 64), 1885, 15);
        var identity = new GlobalFlagIdentity(new(Guid.Parse("11111111-1111-1111-1111-111111111111")), new(Guid.Parse("22222222-2222-2222-2222-222222222222")));
        var flags = new GlobalFlagOwnerDescriptor(identity, new(Guid.Parse("33333333-3333-3333-3333-333333333333")), 0, [new FlagId(3)],
            [new GlobalFlagBootstrapValue(new FlagId(3), false)]);
        var result = GameSessionOwner.Create(new GameSessionDescriptor(profile, flags, new(new(79), new(100, 200), NeighborDirection.XPlus), null));
        Assert.AreEqual(GameSessionFailure.None, result.Failure);
        return result.Owner!;
    }

    private static ScrEffects Effects(ScrFlagWrite[]? flags = null, ScrCallRequest[]? calls = null) => new(null, null, flags ?? [], null, calls: calls);

    private static string? State(GameSessionOwner session, ScrEffects effects) =>
        ScrEffectApplier.ApplyState(session, effects, _ => true, _ => { }, null, null);

    private static bool FlagValue(GameSessionOwner session) =>
        session.Flags.Read(new GlobalFlagReadRequest(new GlobalFlagRequestId(Guid.NewGuid()), session.Flags.Version, new FlagId(3))).Value == true;

    [TestMethod]
    public void EmptyEffectsApplyNothing()
    {
        using var session = Create();
        Assert.IsNull(State(session, ScrEffects.None));
        Assert.IsNull(ScrEffectApplier.ApplyCalls(session, ScrEffects.None));
        Assert.AreEqual(0, session.QueryScriptCalls().Count);
    }

    [TestMethod]
    public void GlobalFlagWriteApplies()
    {
        using var session = Create();
        Assert.IsFalse(FlagValue(session));
        Assert.IsNull(State(session, Effects([new(3, true)])));
        Assert.IsTrue(FlagValue(session));
    }

    [TestMethod]
    public void UnknownGlobalFlagIsRefusedWithAReason()
    {
        using var session = Create();
        Assert.AreEqual("a global flag write was rejected", State(session, Effects([new(3, true), new(77, true)])));
        Assert.IsTrue(FlagValue(session), "the earlier write stays applied: the original applies as it goes");
    }

    private static string? HandUp(GameSessionOwner session, ScrEffects effects, ScrObjectRef pc, ScrEffectOutputs outputs, Func<ScrEffects, bool>? create = null,
        Func<IReadOnlyList<ScrObjectStateRequest>, string?>? objectStates = null, Func<ScrSkillUse, string?>? skillUse = null, Func<IReadOnlyList<ScrTeleport>, string?>? teleports = null) =>
        ScrEffectApplier.ApplyItemHandUp(session, new(79, effects, effects.ObjectStates), obj => obj == pc, _ => null, _ => null, create ?? (_ => true), objectStates ?? (_ => null),
            skillUse ?? (_ => null), teleports ?? (_ => null), outputs);

    // ARC-SCRIPT-3598: the skill uses start after the object states, then the teleports are recorded; a refused object state or skill use stops neither the other requests nor the teleports, and the first reason is the answer.
    [TestMethod]
    public void An_item_runs_skill_uses_and_teleports_go_to_the_host_after_the_object_states()
    {
        using var session = Create();
        var pc = new ScrObjectRef(79, "pc");
        var npc = new ScrObjectRef(79, "npc");
        var effects = new ScrEffects(null, null, [], null, objectStates: [new(ScrObjectStateChange.Kill, pc)],
            skillUses: [new(npc, null, pc, 14, 5), new(npc, null, pc, 14, 6)], teleports: [new(npc, 5076, 5, 6, null)]);
        var order = new List<string>();
        Assert.AreEqual("state", HandUp(session, effects, pc, new(), objectStates: _ => { order.Add("state"); return "state"; },
            skillUse: use => { order.Add($"skill {use.Modifier}"); return "skill"; }, teleports: asked => { order.Add($"teleports {asked.Count}"); return null; }));
        CollectionAssert.AreEqual(new[] { "state", "skill 5", "skill 6", "teleports 1" }, order);
        Assert.AreEqual("teleport refused", HandUp(session, effects, pc, new(), teleports: _ => "teleport refused"));
        Assert.IsNull(HandUp(session, effects, pc, new()));
    }

    [TestMethod]
    public void AnItemRunsHandedUpObjectStatesGoToTheHostAfterTheTogglesAndAnUnmadeCreationStopsNone()
    {
        using var session = Create();
        var pc = new ScrObjectRef(79, "pc");
        var effects = new ScrEffects(null, null, [], null, creations: [new(5000, pc)], objectStates: [new(ScrObjectStateChange.Kill, pc), new(ScrObjectStateChange.Disband, pc)]);
        var applied = new List<ScrObjectStateChange>();
        Assert.AreEqual("a create object was not made", HandUp(session, effects, pc, new(), _ => false, states => { applied.AddRange(states.Select(state => state.Change)); return null; }));
        CollectionAssert.AreEqual(new[] { ScrObjectStateChange.Kill, ScrObjectStateChange.Disband }, applied);
        Assert.AreEqual("refused", HandUp(session, effects, pc, new(), objectStates: _ => "refused"));
    }

    [TestMethod]
    public void AnItemRunsSectorToggleAndCreationsGoThroughTheSharedSteps()
    {
        using var session = Create();
        var pc = new ScrObjectRef(79, "pc");
        var effects = new ScrEffects(null, null, [], null,
            schematics: [new(pc)], creations: [new(5000, pc)],
            worldChanges: [new(ScrWorldChange.SectorBlocked, 1, 1, true), new(ScrWorldChange.GeneratorBlocked, 5, 0, true)]);
        var outputs = new ScrEffectOutputs();
        var created = 0;
        Assert.IsNull(HandUp(session, effects, pc, outputs, run => { created += run.Creations.Count; return true; }));
        Assert.AreEqual((1, 1), (created, outputs.TakeSchematics().Count));
        Assert.IsTrue(session.QuerySectorBlocked(new SessionMapId(79), 1, 1));
        Assert.AreNotEqual(true, session.QueryGeneratorSlot(5)?.Blocked, "the session applied the generator toggles of an item run itself");

        Assert.AreEqual("a create object was not made", HandUp(session, new ScrEffects(null, null, [], null, creations: [new(5000, pc)], worldChanges: [new(ScrWorldChange.SectorBlocked, 2, 2, true)]), pc, outputs, _ => false));
        Assert.IsTrue(session.QuerySectorBlocked(new SessionMapId(79), 2, 2), "a creation that fails stops no toggle: later moves planned over it");
    }

    [TestMethod]
    public void AnItemRunsShowsGoThroughTheSharedSteps()
    {
        using var session = Create();
        var pc = new ScrObjectRef(79, "pc");
        var other = new ScrObjectRef(79, "npc");
        var effects = new ScrEffects(null, null, [], null,
            sounds: [new(ScrSoundKind.Effect, 3000)],
            readings: [new(ScrReadingKind.Book, 1020, pc), new(ScrReadingKind.Book, 1021, other)],
            fades: [new(3600, 0, 0, 0)],
            slides: [new(ScrSlideKind.EndGame, 0)]);
        var before = session.QueryClockSnapshot().GameTimestampMs;
        var outputs = new ScrEffectOutputs();
        Assert.IsNull(HandUp(session, effects, pc, outputs));
        CollectionAssert.AreEqual(new[] { 3000 }, outputs.TakeSounds().Select(sound => sound.Id).ToArray());
        CollectionAssert.AreEqual(new[] { 1020 }, outputs.TakeReadings().Select(reading => reading.Number).ToArray(), "only the PC reads");
        Assert.AreEqual(1, outputs.TakeFadeClears());
        Assert.IsTrue(outputs.TakeEndGame());
        Assert.AreEqual(before + 3_600_000, session.QueryClockSnapshot().GameTimestampMs);
    }

    [TestMethod]
    public void DeferredCallsAreQueuedInActionOrder()
    {
        using var session = Create();
        var pc = new ScrObjectRef(79, "pc");
        var calls = new[]
        {
            new ScrCallRequest(ScrCallKind.Schedule, 100, 5, pc, pc, 1000),
            new ScrCallRequest(ScrCallKind.Schedule, 200, 6, pc, pc, 500),
        };
        Assert.IsNull(ScrEffectApplier.ApplyCalls(session, Effects(calls: calls)));
        CollectionAssert.AreEqual(new[] { 100, 200 }, session.QueryScriptCalls().OrderBy(c => c.Sequence).Select(c => c.Call.Script).ToArray());
        // The remove request (action order) takes the scheduled call of that script out again.
        Assert.IsNull(ScrEffectApplier.ApplyCalls(session, Effects(calls: [new(ScrCallKind.Remove, 100, 0, null, pc, 0)])));
        CollectionAssert.AreEqual(new[] { 200 }, session.QueryScriptCalls().Select(c => c.Call.Script).ToArray());
    }
}
