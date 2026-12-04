using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-3567: the sounds, readings, fades and end game of an item run are admitted and handed up to the host (which applies them through the shared applier). Invented prototype, script and numbers.
[TestClass]
public sealed class ItemScriptShowTests
{
    private const int Prototype = 7800, ExamineScript = 810;
    private static readonly SessionItemKind Kind = new(SessionItemType.Armor, Prototype, 7801, 7802);

    private sealed class Host(GameSessionOwner session, ScrProgram program) : ISessionItemScriptHost
    {
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => null;
        public ScrScriptLookup Script(int number) => number == ExamineScript ? ScrScriptLookup.Of(program) : ScrScriptLookup.Missing;
        public bool GlobalFlag(int index) => ReadFlag(session, index) ?? false;
        public int StoryState() => 0;
        public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrDialogState.Normal;
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => false;
        public ScrObjectRef? Player() => new ScrObjectRef(session.QueryActor().Map.RuntimeMap, SessionEventKinds.PlayerEntity);
        public ScrObjectRef? Leader(ScrObjectRef critter) => null;
        public bool IsJilted(ScrObjectRef critter) => false;
        public bool IsPc(ScrObjectRef critter) => critter.Code == SessionEventKinds.PlayerEntity;
        public SessionPrintedLine PrintedLine(int script, int line) => new(SessionPrintedLineStatus.Shown, $"line {script}/{line}", "test");
    }

    private static (GameSessionOwner Owner, string Entity, Host Host) Setup(params (int Type, (byte Kind, int Value)[] Operands)[] lines)
    {
        var owner = CreateWith(HalfElf());
        owner.AttachItemScripts(prototype => prototype == Prototype ? [new(SessionScriptPoint.Examine, ExamineScript, 3, 0)] : null);
        var entity = owner.NextObjectEntity(SessionObjectOrigin.Made)!;
        owner.CreateMadeItem(new(entity, Kind, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0)));
        return (owner, entity, new Host(owner, Program(lines)));
    }

    [TestMethod]
    public void Shows_of_a_committed_run_wait_for_the_host_once()
    {
        var (owner, entity, host) = Setup(
            C(ScrCatalogue.Action.PlaySoundScheme, (Number, 15), (Number, 39)),
            C(ScrCatalogue.Action.ShowBook, (Number, 1020), ((byte)ScrFocusKind.Triggerer, 0)),
            C(ScrCatalogue.Action.Fade, (Number, 3600), (Number, 0), (Number, 0), (Number, 0)),
            C(ScrCatalogue.Action.EndGame),
            C(ScrCatalogue.Action.ReturnRunDefault));
        using var _ = owner;
        var start = owner.QueryClockSnapshot().GameTimestampMs;
        var ran = owner.RunItemExamine(owner.Version, entity, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (ran.Disposition, ran.Failure));
        Assert.IsTrue(owner.HasItemScriptHandUps);
        var shows = owner.TakeItemScriptHandUps();
        Assert.AreEqual(1, shows.Count);
        Assert.AreEqual((1, 1, 1, 1), (shows[0].Effects.Sounds.Count, shows[0].Effects.Readings.Count, shows[0].Effects.Fades.Count, shows[0].Effects.Slides.Count));
        Assert.AreEqual(start, owner.QueryClockSnapshot().GameTimestampMs, "the fade's clock jump is the applier's");
        Assert.IsFalse(owner.HasItemScriptHandUps);
        Assert.AreEqual(0, owner.TakeItemScriptHandUps().Count);
    }

    [TestMethod]
    public void A_declining_run_with_only_a_sound_commits_and_hands_it_up()
    {
        var (owner, entity, host) = Setup(C(ScrCatalogue.Action.PlaySoundScheme, (Number, 15), (Number, 39)), C(ScrCatalogue.Action.ReturnSkipDefault));
        using var _ = owner;
        var ran = owner.RunItemExamine(owner.Version, entity, host);
        Assert.AreEqual((GameSessionDisposition.Changed, SessionScriptPoint.Examine), (ran.Disposition, ran.DeclinedBy));
        Assert.AreEqual(1, owner.TakeItemScriptHandUps().Count);
    }

    [TestMethod]
    public void A_refused_run_hands_nothing_up()
    {
        var (owner, entity, host) = Setup(C(ScrCatalogue.Action.PlaySoundScheme, (Number, 15), (Number, 39)), C(ScrCatalogue.Action.AddEffect, ((byte)0, 0), (Number, 50), (Number, 5)));
        using var _ = owner;
        var ran = owner.RunItemExamine(owner.Version, entity, host);
        Assert.AreEqual(GameSessionDisposition.Rejected, ran.Disposition);
        Assert.IsFalse(owner.HasItemScriptHandUps);
    }

    [TestMethod]
    public void The_queue_is_bounded()
    {
        var (owner, entity, host) = Setup(C(ScrCatalogue.Action.PlaySoundScheme, (Number, 15), (Number, 39)), C(ScrCatalogue.Action.ReturnRunDefault));
        using var _ = owner;
        for (var i = 0; i <= GameSessionOwner.MaxPendingItemScriptHandUps; i++) owner.RunItemExamine(owner.Version, entity, host);
        Assert.AreEqual(GameSessionOwner.MaxPendingItemScriptHandUps, owner.TakeItemScriptHandUps().Count);
    }
}
