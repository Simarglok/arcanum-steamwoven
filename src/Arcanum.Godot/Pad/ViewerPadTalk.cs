using Arcanum.Presentation.Pad;
using Arcanum.Scripting.Dialog;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The open talk for its page on the pad. Every order goes to the window of the talk, as a click or a digit does.</summary>
internal sealed class ViewerPadTalk(ViewerPad pad, IViewerPadPort client) : IPadTalkPort
{
    public DialogNpcLine? Line => client.Talk?.Conversation?.NpcLine;
    public string Notice => client.Talk?.Notice ?? string.Empty;
    public IReadOnlyList<DialogOption> Answers => client.Talk?.Conversation is { Phase: DialogConversationPhase.AwaitingSelection } talk ? talk.Options : [];
    public bool CanLeave => client.Talk is { LeaveOffered: true };
    public double Seconds => pad.ControllerNow;
    public double AnswersWait => client.Controls.Preferences.AnswersWaitSeconds;

    public string? Name => client.TalkName;
    public (double X, double Y)? Speaker => Units(client.TalkHeads?.Speaker);
    public (double X, double Y)? Hero => Units(client.TalkHeads?.Hero);

    // Where the head will be once the world stands at its height, so that the line does not wander with it.
    private (double, double)? Units(Vector2? head)
    {
        if (head is not { } at) return null;
        var (scale, x, y) = PadPicture.Place(client.ViewSize.X, client.ViewSize.Y);
        return (Math.Round((at.X - x) / scale), Math.Round((at.Y - _toGo - y) / scale));
    }

    // Units a second: the world glides to its place and back, and does not jump.
    private const double LiftSpeed = 700;
    private double _lifted, _toGo;

    /// <summary>Once a frame: the world stands higher while the pad shows a talk (<see cref="PadTalkPage.Lift"/>), and at once as before when another device is in hand.</summary>
    public void LiftWorld(bool plays, bool talks)
    {
        var (now, was) = (pad.ControllerNow, client.WorldLift);
        var seconds = Math.Clamp(now - _lifted, 0, .1);
        (_lifted, _toGo) = (now, 0);
        if (!talks && was == 0) return;
        if (!plays) { client.WorldLift = 0; return; }
        var (scale, _, y) = PadPicture.Place(client.ViewSize.X, client.ViewSize.Y);
        var wanted = 0d;
        if (talks && client.TalkFeet is var (hero, speaker) && client.TalkHeads is { Speaker: var head, Hero: var other })
            wanted = Math.Round(scale * PadTalkPage.Lift((Math.Max(hero.Y, speaker.Y) + was - y) / scale, (Math.Min(head.Y, other?.Y ?? head.Y) + was - y) / scale, client.WorldLiftRoom / scale, Look));
        // The places are read from the lifted picture, so the last pixel may waver.
        if (wanted > 0 && Math.Abs(wanted - was) <= 1) return;
        var step = Math.Max(1, Math.Round(LiftSpeed * scale * seconds));
        client.WorldLift = was < wanted ? Math.Min(wanted, was + step) : Math.Max(wanted, was - step);
        if (talks) _toGo = wanted - client.WorldLift;
    }

    public double Measure(string text, double size, bool heavy) => pad.Measure(text, size, heavy);
    public PadLook Look => pad.Look;
    public void Choose(int number) => client.Talk?.Choose(number);
    public void Leave() => client.Talk?.Leave();
}
