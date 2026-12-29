using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>What <see cref="PadWorldPage"/> orders of the game.</summary>
public interface IPadWorldHost
{
    /// <summary>The skill bar's Prowling button.</summary>
    void Prowl();
    void NextZoom();
    /// <summary>What the key Home does.</summary>
    void CentreView();
}

/// <summary>
/// The world. The original's picture stands there and takes the other buttons; the pad has the two sticks pressed. The left one prowls or, when the player
/// chose so, switches between walking and running. The right one goes to the next step of the zoom and, held, centres the view.
/// </summary>
/// <param name="gait">What the switch changes.</param>
/// <param name="choice">How the player chooses the gait now.</param>
public sealed class PadWorldPage(IPadWorldHost host, PadGait gait, Func<PadGaitChoice> choice) : PadOriginalPage(PadLayer.World, null, null, null,
    PadLayer.Row(Prowl, "Prowl", ControllerButtons.L3) with { Quiet = true },
    PadLayer.Row(Gait, "Walk or run", ControllerButtons.L3) with { Quiet = true },
    PadLayer.Row(Zoom, "Zoom", ControllerButtons.R3, Centre, "Centre") with { Quiet = true })
{
    public const string Prowl = "prowl", Gait = "gait", Zoom = "zoom", Centre = "centre";

    public override bool Can(string action, string? focus) => action switch
    {
        Prowl => choice() == PadGaitChoice.Tilt,
        Gait => choice() == PadGaitChoice.Switch,
        _ => true
    };

    public override void Do(string action, string? focus)
    {
        switch (action)
        {
            case Prowl: host.Prowl(); break;
            case Gait: gait.Switch(); break;
            case Zoom: host.NextZoom(); break;
            case Centre: host.CentreView(); break;
        }
    }
}
