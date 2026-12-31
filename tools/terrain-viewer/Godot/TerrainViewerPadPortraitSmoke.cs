using Arcanum.Input;
using Arcanum.Session;
using Arcanum.Simulation.Party;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>A player who fights by turns with the pad and then takes the mouse has the followers' portraits again: in the round, after a fight that ended under the pad's HUD, and when the follower
    /// left and came back under it. The devices change by their events and the viewer's own frames; only they bring the strip back (a group bound anew under the HUD leaves it hidden).</summary>
    private async Task PortraitsAfterPadFightAsync(GameSessionOwner session, string follower, Action<string, bool, string> fact)
    {
        var (settings, bars, clock) = (_gameSettings, _gameBarForSelfTest, 20_000.0);
        async Task Frames(int count) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task Send(InputEvent input) { GetViewport().PushInput(input); clock += .3; await Frames(2); }
        async Task Pad(string when)
        {
            foreach (var pressed in new[] { true, false }) await Send(new InputEventJoypadButton { ButtonIndex = JoyButton.LeftStick, Pressed = pressed, Device = SimulatedPadId });
            fact($"pad in hand, {when}: its HUD stands in place of the portraits", _pad.Plays && _pad.Hud.HasScreen && _followerPortraits is { Visible: false }, Seen());
        }
        async Task Mouse(string when)
        {
            clock += 2.5; // a motion right after a press of the pad is its trackpad's
            await Send(new InputEventMouseMotion { Position = new(400, 300), GlobalPosition = new(400, 300), Relative = new(40, 0) });
            fact($"mouse in hand, {when}: the portraits are back", !_pad.Hud.HasScreen && _followerPortraits is { Visible: true } strip && strip.EntitiesForSelfTest.Contains(follower), Seen());
        }
        string Seen() => $"plays {_pad.Plays} screen {_pad.Hud.HasScreen} strip {_followerPortraits?.Visible} [{string.Join(",", _followerPortraits?.EntitiesForSelfTest ?? [])}] round {session.QueryCombatRound() is not null} stack {string.Join(",", _interfaceWindows.Stack.Modes)}";
        bool Round() => session.StartCombatRound(session.Version, AreaCombatWorldNow()).Disposition == GameSessionDisposition.Changed;
        ResetControllersForSelfTest();
        try
        {
            (_controllerClockForSelfTest, _gameBarForSelfTest) = (() => clock, true);
            _gameSettings = settings with { Control = ControlChoice.Gamepad, PadPreferences = PadPreferences.Default }; ConfigureControllers();
            await Pad("before the fight");
            fact("a round starts under the pad's HUD", Round(), Seen());
            await Frames(2);
            await Mouse("in the round");
            fact("the round goes on with the mouse", session.QueryCombatRound() is not null, Seen());
            await Pad("in the round");
            session.EndCombatRound(session.Version);
            await Frames(2);
            fact("the round ended under the pad's HUD", session.QueryCombatRound() is null, Seen());
            await Mouse("after the fight");
            await Pad("while he leaves and comes back");
            session.LeaveParty(session.Version, follower, new PartyLeave(Force: true)); BindAreaCompanions();
            await Frames(2);
            fact("he left under the pad's HUD", session.QueryCompanion(follower).Standing != CompanionStanding.Following && _areaCompanions?.Companions.Any(c => c.Entity == follower) != true, Seen());
            session.ForceJoinParty(session.Version, follower); BindAreaCompanions();
            fact("he came back under the pad's HUD", session.QueryCompanion(follower).Standing == CompanionStanding.Following && _followerPortraits is { Visible: false }, Seen());
            await Mouse("after he came back");
        }
        finally
        {
            if (session.QueryCombatRound() is not null) session.EndCombatRound(session.Version);
            (_gameSettings, _gameBarForSelfTest) = (settings, bars);
            ResetControllersForSelfTest();
            await Frames(1);
        }
    }
}
