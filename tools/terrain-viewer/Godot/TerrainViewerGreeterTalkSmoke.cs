using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// A living NPC without a dialog script hovers as a talk; the real left click walks the hero up to it (goal 21) and it says the generic greeting as a bubble, with no
// window and no conversation slot.
public partial class ViewerToolsApp
{
    private const string GreeterTalkCode = "ARC-SCRIPT-6390";

    private async Task RunAreaGreeterTalkSmokeAsync()
    {
        if (_conversationHost is not { } host || _areaSession is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid || !TalkMapActive)
        { GD.Print($"{GreeterTalkCode} native-smoke greeter-talk NONE map={_readyMapName} (no session)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print($"{GreeterTalkCode} greeter-talk smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_GREETER_TALK_SMOKE_FAILED");
        }
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var commands = area.Plan.Commands.Where(c => c.Identity is not null).GroupBy(c => c.Identity!.Value).ToDictionary(g => g.Key, g => g.First());
        var rows = area.Snapshot.Objects.Where(row => row.Type == 16 && row.WorldX is not null && row.WorldY is not null && commands.ContainsKey(row.Key)
            && !(row.EffectiveFields.SingleOrDefault(f => f.Slot == 31)?.Elements.Any(e => e.Key == Arcanum.Scripting.Scr.ScrPoint.Dialog && e.Words is [_, _, > 0]) ?? false) && !AreaGreeters.IsAnimal(row)).ToArray();
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        var tried = new List<object>(); object? passed = null;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            foreach (var row in rows.Take(12))
            {
                if (host.Greeters.Of(row.Key) is not { } greeter) { Require(false, $"prototype {row.PrototypeNumber}: a living NPC without a dialog script is a talk target"); return; }
                if (!SpeakerPresent(greeter)) { tried.Add(new { row.PrototypeNumber, Skipped = "not here or dead" }); continue; }
                var at = map.Chart.ToChart(new(greeter.WorldX, greeter.WorldY));
                CellCoord? start = null;
                foreach (var (dx, dy) in new[] { (6, 0), (-6, 0), (0, 6), (0, -6), (5, 5), (-5, -5), (5, -5), (-5, 5) })
                {
                    var near = new CellCoord(at.X + dx, at.Y + dy);
                    if (!map.Chart.Contains(near)) continue;
                    try { start = AreaSmokeStandable(map, near, 1); break; } catch (InvalidOperationException) { }
                }
                if (start is not { } from) { tried.Add(new { row.PrototypeNumber, Skipped = "no standable cell" }); continue; }
                AreaSmokePlace(map, from);
                if (await HoverPointAsync(this, commands[row.Key]) is not { } pixel) { tried.Add(new { row.PrototypeNumber, Skipped = "not pickable in view" }); continue; }
                HoverAtForSelfTest(pixel);
                var hover = HoverActionForSelfTest;
                HoverReleaseForSelfTest();
                Require(hover is AreaHoverAction.Talk or AreaHoverAction.WalkToTalk, $"prototype {row.PrototypeNumber} hover {hover}");
                _voiceStart = null;
                AreaSmokeClick(pixel);
                Require(ShownHeroRunsHost?.TalkTarget == AreaConversationState.EntityId(row) || _voiceStart is not null || _talkOpenPending is not null, $"prototype {row.PrototypeNumber}: the click started the talk goal ({_conversationNotice})");
                var frames = 0;
                for (; frames < 600 && !ConversationOpen && _voiceStart is null; frames++) AreaSmokeTalkFrame();
                Require(!ConversationOpen, $"prototype {row.PrototypeNumber}: no window opens");
                if (_voiceStart is not { } answered)
                {
                    // A wall or a closed door between them ends the walk; the next NPC is tried.
                    tried.Add(new { row.PrototypeNumber, Skipped = _conversationNotice ?? "the walk did not reach it" });
                    CancelTalkApproach("smoke retry"); StopWorldRoute("ROUTE_REPLACED_BY_TALK");
                    continue;
                }
                Require(answered.Status == AreaConversationStartStatus.GenericGreeting && answered.Conversation is null, $"prototype {row.PrototypeNumber}: {answered.Status} {answered.Detail}");
                Require(host.ReactionOpen is null && !WorldModal, $"prototype {row.PrototypeNumber}: no conversation slot and no modal window");
                if (answered.GreetingLine is not { } line) { tried.Add(new { row.PrototypeNumber, Skipped = answered.Detail }); continue; }
                // The game's own frame, not a stepped one, takes the floated lines.
                for (long until = 0; _floaters?.Bubbles.Of(AreaConversationState.EntityId(row)) is null && SmokeWaiting(ref until, 5_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(_floaters?.Bubbles.Of(AreaConversationState.EntityId(row)) is { } bubble && bubble.Text == line, $"prototype {row.PrototypeNumber}: the line is a bubble over the NPC");
                await CaptureGreeterAsync("after");
                // The greeting reads the hero's state from the viewer's own hosts: the armour part is the drawn body's, and an invisible hero gets the line for it (class group 22000, override 10021).
                Require(host.PcArtCode?.Invoke() == WantedHeroBody().Armor, $"the greeting's armour part {host.PcArtCode?.Invoke()} is the drawn body's {WantedHeroBody().Armor}");
                var owner = _areaSession!;
                owner.WriteObjectFlag(owner.Version, SessionSpellCaster.Hero, SessionObjectFlagField.Spell, SessionSpellCaster.InvisibleSpellFlag, true);
                var unseen = host.Begin(greeter, greetingRefused: _ => false);
                owner.WriteObjectFlag(owner.Version, SessionSpellCaster.Hero, SessionObjectFlagField.Spell, SessionSpellCaster.InvisibleSpellFlag, false);
                Require(unseen.GreetingLine is not null && (unseen.Detail.Contains("Generated 22", StringComparison.Ordinal) || unseen.Detail.Contains("Override 10021", StringComparison.Ordinal)),
                    $"prototype {row.PrototypeNumber}: an invisible hero's greeting ({unseen.Detail})");
                for (long until = 0; _floaters?.Bubbles.Of(AreaConversationState.EntityId(row))?.Text != unseen.GreetingLine && SmokeWaiting(ref until, 5_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(_floaters?.Bubbles.Of(AreaConversationState.EntityId(row))?.Text == unseen.GreetingLine, $"prototype {row.PrototypeNumber}: the invisible hero's line is a bubble over the NPC");
                await CaptureGreeterAsync("invisible");
                passed = new { Prototype = row.PrototypeNumber, Hover = hover.ToString(), Frames = frames, Status = answered.Status.ToString() };
                break;
            }
            GD.Print($"{GreeterTalkCode} native-smoke greeter-talk {(passed is not null ? "PASS" : "NONE")} " + System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Greeters = rows.Length, Passed = passed, Tried = tried }));
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
    }

    // With ARC_AREA_GREETER_CAPTURE set to a folder the view is saved there for the graphics report (never committed, never judged).
    private async Task CaptureGreeterAsync(string name)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_GREETER_CAPTURE") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        image.SavePng(System.IO.Path.Combine(folder, name + ".png"));
    }
}
