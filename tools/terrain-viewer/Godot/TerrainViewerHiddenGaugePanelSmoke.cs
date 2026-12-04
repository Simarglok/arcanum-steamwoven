using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    /// <summary>ARC-UI-4032, a part of the bar toggle smoke (the bar hidden by F10): over a drawn pixel of the compact health and fatigue
    /// panel the world hover keeps its state and a left click starts no world action; over a colour-key pixel both reach the world. The
    /// hero's fatigue is lowered for transparent rows and restored. The click carries Shift, which the world answers without a walk.</summary>
    private async Task RunAreaHiddenGaugePanelSmokeAsync(Func<int, Task> frames)
    {
        static void Require(bool value, string why) { if (!value) { GD.Print("ARC-UI-4032 hidden gauge panel smoke FAIL " + why); throw new InvalidOperationException("ARC-UI-4032 hidden gauge panel smoke: " + why); } }
        var session = _areaSession!;
        var amount = AreaLife.From(session.QueryHeroLife()!).MaxFatigue / 2;
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        var hurt = session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = amount });
        Require(hurt.Disposition != GameSessionDisposition.Rejected, "the fatigue damage landed: " + hurt.Failure);
        _worldFocusSimulationForSelfTest = true;
        try
        {
            _worldFocused = true;
            await frames(3);
            for (long until = 0; !_worldGate.IsOpen && SmokeWaiting(ref until);) await frames(1);
            Require(WorldClickInputOpen, $"the world takes input (gate {_worldGate.IsOpen})");
            Require(_interfaceWindows.Bar.Hidden && _heroGauges is { ShownForSelfTest: true } shown && !shown.PlacementForSelfTest.InBars, "the compact panel over a hidden bar");
            var panel = _heroGauges!.CompactForSelfTest;
            Vector2 At(int x, int y) => panel.GetGlobalTransformWithCanvas() * new Vector2(x + .5f, y + .5f);
            // The outline, the divider and the fatigue fill; above the half-empty fatigue column only the colour key.
            (string Name, Vector2 At)[] drawn = [("outline", At(0, 10)), ("divider", At(AreaCompactPanelLayout.Divider.X, 10)), ("fatigue fill", At(36, 95))];
            var keys = new[] { At(36, 10), At(30, 20), At(44, 30), At(28, 38) }.Where(p => AreaObjectAtScreen(p) is null).ToArray();
            Require(keys.Length >= 2, $"two colour-key points over bare ground ({keys.Length})");
            Require(drawn.All(p => _heroGauges.CompactCovers(p.At)) && keys.All(p => !_heroGauges.CompactCovers(p)), "the drawn pixels take the pointer, the colour key does not");

            HoverAtForSelfTest(keys[0]);
            Require(_hoverOverWorld, "the hover over the colour key is over the world");
            var kept = _hoverStamp;
            foreach (var (name, at) in drawn)
            {
                _hoverPointerForSelfTest = at; UpdateAreaHover();
                Require(Equals(_hoverStamp, kept), $"the hover over the {name} keeps its state");
            }
            _hoverPointerForSelfTest = keys[1]; UpdateAreaHover();
            Require(!Equals(_hoverStamp, kept) && _hoverOverWorld, "the hover over the colour key reaches the world");
            HoverReleaseForSelfTest();

            void Click(Vector2 at)
            {
                GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                foreach (var pressed in new[] { true, false })
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, ShiftPressed = true, Position = at, GlobalPosition = at });
            }
            foreach (var (name, at) in drawn)
            {
                _worldRouteClick = "none";
                Click(at); await frames(2);
                Require(_worldRouteClick == "none" && !HeroWalking, $"a click on the {name} starts no world action: {_worldRouteClick}");
            }
            _worldRouteClick = "none";
            Click(keys[0]); await frames(2);
            Require(_worldRouteClick.Contains("Shift held", StringComparison.Ordinal) && !HeroWalking, "a click on the colour key reaches the world: " + _worldRouteClick);
            GD.Print("ARC-UI-4032 native-smoke hidden-gauge-panel PASS");
        }
        finally
        {
            HoverReleaseForSelfTest();
            GetViewport().PushInput(new InputEventMouseMotion { Position = GetViewport().GetVisibleRect().Size / 2, GlobalPosition = GetViewport().GetVisibleRect().Size / 2 });
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Fatigue = amount });
            await frames(2);
        }
    }
}
