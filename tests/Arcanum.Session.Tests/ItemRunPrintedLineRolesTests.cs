using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.CreatedItemScriptTests;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.InsertItemScriptTests;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-3235 (ledger NM4, requirement FR-DIALOG-003): GameSessionOwner.ItemScriptEffects hands the triggerer and attachee of each print line
// of an item run to ISessionItemScriptHost.PrintedLineOf, with the NPC-triggerer flag. A recording host over an NPC-triggered new pile and a hero examine;
// the host's own role reading is tested in AreaItemScriptHostTests. Invented scripts and texts.
[TestClass]
public sealed class ItemRunPrintedLineRolesTests
{
    private const int Prototype = 7810, ExamineScript = 811;
    private static readonly SessionItemKind Armor = new(SessionItemType.Armor, Prototype, 7811, 7812);
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;

    private sealed record Asked(int Script, int Line, ScrObjectRef? Triggerer, ScrObjectRef? Attachee, bool NpcTriggerer);

    private sealed class RecordingHost(ISessionItemScriptHost inner) : ISessionItemScriptHost
    {
        public List<Asked> Lines { get; } = [];
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => inner.Slot(attachee, point);
        public ScrScriptLookup Script(int number) => inner.Script(number);
        public bool GlobalFlag(int index) => inner.GlobalFlag(index);
        public int StoryState() => inner.StoryState();
        public bool IsMonsterGenerator(ScrObjectRef attachee) => inner.IsMonsterGenerator(attachee);
        public ScrDialogState DialogState(ScrObjectRef attachee) => inner.DialogState(attachee);
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => inner.CheckTrapBeforeUse(triggerer, attachee);
        public bool IsTrapObject(ScrObjectRef attachee) => inner.IsTrapObject(attachee);
        public ScrObjectRef? Player() => inner.Player();
        public ScrObjectRef? Leader(ScrObjectRef critter) => inner.Leader(critter);
        public bool IsJilted(ScrObjectRef critter) => inner.IsJilted(critter);
        public bool IsPc(ScrObjectRef critter) => inner.IsPc(critter);
        public SessionPrintedLine PrintedLine(int script, int line) => inner.PrintedLine(script, line);
        public SessionPrintedLine PrintedLineForNpc(int script, int line) => inner.PrintedLineForNpc(script, line);
        public SessionPrintedLine PrintedLineOf(int script, int line, ScrObjectRef? triggerer, ScrObjectRef? attachee, bool npcTriggerer)
        {
            Lines.Add(new Asked(script, line, triggerer, attachee, npcTriggerer));
            return new(SessionPrintedLineStatus.Shown, $"roles {line}", "test");
        }
    }

    [TestMethod]
    public void An_npc_triggered_pickup_passes_the_npc_and_the_new_item_to_the_line_host()
    {
        using var owner = CreateWith(HalfElf());
        var seed = Seed();
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, seed).Failure);
        owner.AttachItemScripts(Prototypes);
        var host = new RecordingHost(new Host(owner));
        var given = owner.GiveGoldToNpc(owner.Version, "virgil", 40, new SessionItemKind(SessionItemType.Gold, GoldProto, 3200, 33200), Accept, host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (given.Disposition, given.Failure));
        Assert.AreEqual(2, host.Lines.Count, "the get script's line and the insert-item script's line");
        Assert.IsTrue(host.Lines.All(line => line.NpcTriggerer), "the NPC flag is passed");
        Assert.IsTrue(host.Lines.All(line => line.Triggerer is { Code: "virgil" } && line.Attachee is { Code: "made:1" }), "the triggerer is the receiving NPC, the attachee the new pile");
        CollectionAssert.AreEqual(new[] { (GetScript, 5), (InsertScript, 6) }, host.Lines.Select(line => (line.Script, line.Line)).ToArray());
        CollectionAssert.AreEqual(new[] { "roles 5", "roles 6" }, given.Messages.Select(message => message.Text).ToArray(), "the host's answer is the shown text");
    }

    [TestMethod]
    public void A_hero_run_passes_the_hero_as_the_triggerer_and_no_npc_flag()
    {
        using var owner = CreateWith(HalfElf());
        owner.AttachItemScripts(prototype => prototype == Prototype ? [new(SessionScriptPoint.Examine, ExamineScript, 3, 0), new(SessionScriptPoint.Use, 0, 0, 0)] : null);
        var entity = owner.NextObjectEntity(SessionObjectOrigin.Made)!;
        owner.CreateMadeItem(new(entity, Armor, SessionCreatePlace.HeroList, new SessionItemWeight(1, 0, 0)));
        var inner = new Host(owner);
        inner.Programs[ExamineScript] = Program(C(ScrCatalogue.Action.PrintLine, (Number, 1), (Number, 6)), C(ScrCatalogue.Action.ReturnSkipDefault));
        var host = new RecordingHost(inner);
        var ran = owner.RunItemExamine(owner.Version, entity, host);
        Assert.AreEqual(1, ran.Messages.Count);
        var asked = host.Lines.Single();
        Assert.AreEqual((ExamineScript, 1, false), (asked.Script, asked.Line, asked.NpcTriggerer));
        Assert.AreEqual(SessionEventKinds.PlayerEntity, asked.Triggerer?.Code);
        Assert.AreEqual(entity, asked.Attachee?.Code);
    }
}
