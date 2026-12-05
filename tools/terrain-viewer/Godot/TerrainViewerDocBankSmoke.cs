using Arcanum.Scripting.Dialog;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    // ARC-SCRIPT-4144 native observation (stage "doc-bank", only when named, map mode with --hero, AI on, the Shrouded Hills town): the first talk with the doctor
    // (script 1280) up to the agreement; the reply that returns to line 30 calls script 1342, which writes the day standpoint at the bank and walks the doctor there.
    // The hero stands on the only way out of the doctor's house (the cell a companion held in the owner's play check), so under Steamwoven the walk has no way around
    // the hero. The stage requires that the doctor reaches the bank with that talk alone. Only numbers are printed.
    private const int DocScript = 1280;
    private static readonly int[] DocReplies = [2, 53, 55, 58, 64, 385, 361, 79, 91, 98, 100, 113, 115, 118, 120];
    private static readonly CellCoord DocBank = new(90218, 84155), DocHeroStands = new(90214, 84152);

    private async Task RunAreaDocBankSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-SCRIPT-4144 doc-bank smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_DOC_BANK_FAILED");
        }
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid
            || _conversationHost is not { } conversation || _conversationPanel is null || conversation.Speakers.FirstOrDefault(s => s.ScriptId == DocScript) is not { } doctor)
        { GD.Print($"ARC-SCRIPT-4144 native-smoke doc-bank NONE map={_readyMapName} (needs --hero and the doctor of the town on this map)"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true; _aiForSmoke = true;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
            var entity = AreaConversationState.EntityId(doctor.Row);
            AreaSmokePlace(map, map.Chart.ToChart(new(DocHeroStands.X, DocHeroStands.Y)));
            _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            var hostMs = 31_000_000L;
            void Frames(int count)
            {
                for (var frame = 0; frame < count; frame++)
                {
                    _areaSmokeTime++;
                    TickAreaClock(hostMs += 50);
                    WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
                }
            }
            TickAreaClock(hostMs);
            Frames(40);
            var host = AreaAiHostNow();
            Require(host is not null, "no AI host");
            var before = host!.Tile(entity);
            Require(before is not null, "the AI host holds the doctor");
            BeginConversation(doctor);
            for (var i = 0; i < 400 && !ConversationOpen; i++) Frames(1);
            Require(ConversationOpen, "the talk did not open: " + _conversationNotice);
            var chosen = new List<int>();
            for (var turn = 0; turn < 40 && ConversationOpen; turn++)
            {
                var current = _conversationPanel.Conversation;
                Require(current is { Phase: DialogConversationPhase.AwaitingSelection }, $"the talk stopped at {current?.Phase} after {string.Join(',', chosen)}");
                var option = DocReplies.Select(id => current!.Options.FirstOrDefault(o => o.Block is null && o.ResponseId.Value == id)).FirstOrDefault(o => o is not null);
                Require(option is not null, $"none of the expected replies is offered after {string.Join(',', chosen)}");
                chosen.Add(option!.ResponseId.Value);
                _conversationPanel.Choose(option.Number);
                Frames(1);
            }
            Require(!ConversationOpen, "the talk did not end");
            var walk = UseScriptHost(area.Snapshot)?.LastWalk;
            Require(walk == "started", $"the agreement started the doctor's walk: {walk ?? "none"}");
            var heroAt = grid.Chart.ToWorld(((AreaGridSession)_worldActor.Session!).State.CommittedCell);
            bool Arrived() => AreaAiHostNow()?.Tile(entity) is { } at && AiExecutorRules.Distance(at, DocBank) <= 1;
            for (var second = 0; second < 40 && !Arrived(); second++) Frames(20);
            var end = AreaAiHostNow()?.Tile(entity);
            Require(Arrived(), $"the doctor is not at the bank: {end?.X},{end?.Y}");
            GD.Print($"ARC-SCRIPT-4144 native-smoke doc-bank PASS from={before!.Value.X},{before.Value.Y} to={end!.Value.X},{end.Value.Y} hero={heroAt.X},{heroAt.Y} replies={string.Join(',', chosen)}");
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
        }
        await Task.CompletedTask;
    }
}
