using Arcanum.Presentation.Pad;
using Arcanum.Scripting.Dialog;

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

    public (double X, double Y)? Speaker
    {
        get
        {
            if (client.TalkSpeaker is not { } at) return null;
            var view = client.ViewSize;
            var (scale, x, y) = PadPicture.Place(view.X, view.Y);
            return (Math.Round((at.X - x) / scale), Math.Round((at.Y - y) / scale));
        }
    }

    // Units a second: the world glides to its place and back, and does not jump.
    private const double LiftSpeed = 700;
    private double _lifted;

    /// <summary>Once a frame: the world stands higher while the pad shows a talk (<see cref="PadTalkPage.Lift"/>), and at once as before when another device is in hand.</summary>
    public void LiftWorld(bool plays, bool talks)
    {
        var (now, was) = (pad.ControllerNow, client.WorldLift);
        var seconds = Math.Clamp(now - _lifted, 0, .1);
        _lifted = now;
        if (!talks && was == 0) return;
        if (!plays) { client.WorldLift = 0; return; }
        var (scale, _, y) = PadPicture.Place(client.ViewSize.X, client.ViewSize.Y);
        var wanted = 0d;
        if (talks && client.TalkFeet is var (hero, speaker) && client.TalkSpeaker is { } head)
            wanted = Math.Round(scale * PadTalkPage.Lift((Math.Max(hero.Y, speaker.Y) + was - y) / scale, (head.Y + was - y) / scale, client.WorldLiftRoom / scale, Look));
        // The places are read from the lifted picture, so the last pixel may waver.
        if (wanted > 0 && Math.Abs(wanted - was) <= 1) return;
        var step = Math.Max(1, Math.Round(LiftSpeed * scale * seconds));
        client.WorldLift = was < wanted ? Math.Min(wanted, was + step) : Math.Max(wanted, was - step);
    }

    public double Measure(string text, double size, bool heavy) => pad.Measure(text, size, heavy);
    public PadLook Look => pad.Look;
    public void Choose(int number) => client.Talk?.Choose(number);
    public void Leave() => client.Talk?.Leave();
}
