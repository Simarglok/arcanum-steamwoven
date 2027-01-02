using Arcanum.Input;
using Arcanum.Presentation.Hud;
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

    public bool AnswersLead => client.Controls.Preferences.Answers == PadAnswers.Leads;

    public string? Name => client.TalkName;
    public (double X, double Y)? Speaker => Units(Heads?.Speaker);
    public (double X, double Y)? Hero => Units(Heads?.Hero);

    /// <summary>The places over the heads of the two, in pixels of the view; null when they are not both on the shown map.</summary>
    internal (Vector2 Speaker, Vector2 Hero)? Heads
    {
        get
        {
            if (client.TalkFeet is not var (hero, speaker)) return null;
            var over = new Vector2(0, TextBubbleRules.OverHead * AreaGameBarPanel.ScreenScale(client.ViewSize));
            return (speaker - over, hero - over);
        }
    }

    // Where the head will be once the world stands at its height, so that the line does not wander with it.
    private (double, double)? Units(Vector2? head)
    {
        if (head is not { } at) return null;
        var (scale, x, y) = PadPicture.Place(client.ViewSize.X, client.ViewSize.Y);
        return (Math.Round((at.X - x) / scale), Math.Round((at.Y - _glide.ToGo - y) / scale));
    }

    private readonly PadTalkGlide _glide = new();

    /// <summary>The world has not come to its height yet.</summary>
    internal bool Gliding => _glide.ToGo != 0;

    /// <summary>Once a frame: the world stands higher while the pad shows a talk (<see cref="PadTalkPage.Lift"/>), and at once as before when another device is in hand.</summary>
    public void LiftWorld(bool plays, bool talks)
    {
        var (now, was) = (pad.ControllerNow, client.WorldLift);
        if (!talks && was == 0) { _glide.Rest(now); return; }
        if (!plays) { _glide.Rest(now); client.WorldLift = 0; return; }
        var (scale, _, y) = PadPicture.Place(client.ViewSize.X, client.ViewSize.Y);
        var wanted = 0d;
        if (talks && client.TalkFeet is var (hero, speaker) && Heads is var (head, other))
            wanted = Math.Round(scale * PadTalkPage.Lift((Math.Max(hero.Y, speaker.Y) + was - y) / scale, (Math.Min(head.Y, other.Y) + was - y) / scale, client.WorldLiftRoom / scale, Look));
        client.WorldLift = _glide.Go(now, was, wanted, scale);
        if (!talks) _glide.Rest(now);
    }

    public double Measure(string text, double size, bool heavy) => pad.Measure(text, size, heavy);
    public PadLook Look => pad.Look;
    public void Choose(int number) => client.Talk?.Choose(number);
    public void Leave() => client.Talk?.Leave();
}
