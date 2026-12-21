using System.Buffers.Binary;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-SCRIPT-3618: the viewer's order for a save (apply the item moves' hand-ups, then capture) as the three save paths run it. Called by the "script-critters" stage on the real map.
public partial class ViewerToolsApp
{
    private const int HandUpExamineScript = 7810, HandUpItemPrototype = 7800, HandUpFadeSeconds = 60;

    /// <summary>The host of one made item's examine run: the script is its own program, the answers are those of a hero with no other world.</summary>
    private sealed class SaveHandUpScriptHost(GameSessionOwner session, ScrProgram program) : ISessionItemScriptHost
    {
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => null;
        public ScrScriptLookup Script(int number) => number == HandUpExamineScript ? ScrScriptLookup.Of(program) : ScrScriptLookup.Missing;
        public bool GlobalFlag(int index) => false;
        public int StoryState() => 0;
        public bool IsMonsterGenerator(ScrObjectRef attachee) => false;
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrDialogState.Normal;
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => false;
        public ScrObjectRef? Player() => new ScrObjectRef(session.QueryActor().Map.RuntimeMap, SessionEventKinds.PlayerEntity);
        public ScrObjectRef? Leader(ScrObjectRef critter) => null;
        public bool IsJilted(ScrObjectRef critter) => false;
        public bool IsPc(ScrObjectRef critter) => critter.Code == SessionEventKinds.PlayerEntity;
        public SessionPrintedLine PrintedLine(int script, int line) => new(SessionPrintedLineStatus.NoDialog, string.Empty, "no dialog");
    }

    // A script of two actions: a fade of the given seconds (a clock jump the host applies, so the saved clock shows it), then "run default".
    private static ScrProgram SaveHandUpProgram(int seconds)
    {
        (int Type, (byte Kind, int Value)[] Operands)[] actions =
        [
            (ScrCatalogue.Action.Fade, [(3, seconds), (3, 0), (3, 0), (3, 0)]),
            (ScrCatalogue.Action.ReturnRunDefault, []),
        ];
        var bytes = new byte[64 + actions.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), actions.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), actions.Length);
        for (var line = 0; line < actions.Length; line++)
        {
            var slot = bytes.AsSpan(64 + line * 132 + 44, 44);
            BinaryPrimitives.WriteInt32LittleEndian(slot, actions[line].Type);
            for (var i = 0; i < actions[line].Operands.Length; i++)
            {
                slot[4 + i] = actions[line].Operands[i].Kind;
                BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], actions[line].Operands[i].Value);
            }
        }
        var read = ScrProgram.Read(bytes);
        return read.Status == ScrReadStatus.Read ? read.Program! : throw new InvalidOperationException("the hand-up program did not read: " + read.Status);
    }

    // One examine run of a made item the hero holds: it commits and leaves a hand-up (a fade) for the host. Returns the item.
    private static string QueueSaveHandUp(GameSessionOwner session, Action<bool, string> require)
    {
        var made = session.CreateItemForHero(session.Version, new(SessionItemType.Armor, HandUpItemPrototype, 7801, 7802), _ => SessionInsertVerdict.Accepted);
        require(made.Disposition == GameSessionDisposition.Changed && made.Item is not null, $"the item of the hand-up is made: {made.Disposition} {made.Failure}");
        var item = made.Item!;
        require(session.StoreItemScriptSlot(session.Version, new(item, SessionScriptPoint.Examine, HandUpExamineScript, 0, 0)).Disposition == GameSessionDisposition.Changed, "its examine script is set");
        var ran = session.RunItemExamine(session.Version, item, new SaveHandUpScriptHost(session, SaveHandUpProgram(HandUpFadeSeconds)));
        require(ran.Disposition == GameSessionDisposition.Changed && ran.Failure == GameSessionFailure.None, $"the examine run commits: {ran.Disposition} {ran.Failure}");
        require(session.HasItemScriptHandUps && session.HasUnappliedItemRunEffects, "the run left a hand-up for the host");
        return item;
    }

    /// <summary>
    /// ARC-SCRIPT-3618: each viewer save path (F7, the save window's save, the bug report's capture) with an item move's hand-up still queued: the viewer applies it first (the clock jump of its fade),
    /// so the saved clock holds the jump and the session has no unapplied run effect left. Run as a block of stage "script-critters".
    /// </summary>
    private void CheckSaveHandUps(GameSessionOwner session, Action<bool, string> require)
    {
        var saveFolder = System.IO.Directory.CreateTempSubdirectory("arc-script-3618-").FullName;
        var library = _saveLibraryForSelfTest;
        var items = new List<string>();
        try
        {
            _saveLibraryForSelfTest = new(saveFolder);
            var fresh = _saveLibraryForSelfTest!;
            var jump = HandUpFadeSeconds * 1000L;

            var start = session.QueryClockSnapshot().GameTimestampMs;
            items.Add(QueueSaveHandUp(session, require));
            QuickSave();
            var quick = fresh.AutoSlot.Read().Snapshot;
            require(quick is not null, $"F7 saved with the hand-up queued: {_quickSaveStatus}");
            require(!session.HasUnappliedItemRunEffects, "F7 left no hand-up unapplied");
            require(quick!.Clock.GameTimestampMs >= start + jump, $"the F7 save holds the hand-up's clock jump ({quick.Clock.GameTimestampMs} from {start})");

            start = session.QueryClockSnapshot().GameTimestampMs;
            items.Add(QueueSaveHandUp(session, require));
            var name = SaveGame(null, "hand-up save window", null, "self-test ", AreaSaveMessageRoute.Window);
            require(name is not null, $"the save window's save is made with the hand-up queued: {_quickSaveStatus}");
            var window = fresh.Slot(name!).Read().Snapshot;
            require(window is not null && !session.HasUnappliedItemRunEffects, "the window's save read back, no hand-up unapplied");
            require(window!.Clock.GameTimestampMs >= start + jump, $"the window's save holds the hand-up's clock jump ({window.Clock.GameTimestampMs} from {start})");

            start = session.QueryClockSnapshot().GameTimestampMs;
            items.Add(QueueSaveHandUp(session, require));
            var (report, missing) = CaptureBugReportSave(null, DateTime.Now);
            require(report is not null, $"the bug report's save is captured with the hand-up queued: {missing}");
            require(!session.HasUnappliedItemRunEffects, "the bug report left no hand-up unapplied");
            require(report!.Snapshot.Clock.GameTimestampMs >= start + jump, $"the bug report's save holds the hand-up's clock jump ({report.Snapshot.Clock.GameTimestampMs} from {start})");
            GD.Print($"ARC-SCRIPT-3618 save-handups PASS paths=f7,window,bug-report jump-ms={jump}");
        }
        finally
        {
            _saveLibraryForSelfTest = library;
            foreach (var item in items) session.DestroyUsedItemWithLines(session.Version, item);
            System.IO.Directory.Delete(saveFolder, recursive: true);
        }
    }
}
