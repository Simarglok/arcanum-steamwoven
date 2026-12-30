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

    public double Measure(string text, double size, bool heavy) => pad.Measure(text, size, heavy);
    public PadLook Look => pad.Look;
    public void Choose(int number) => client.Talk?.Choose(number);
    public void Leave() => client.Talk?.Leave();
}
