using Arcanum.Data;

namespace Arcanum.Scripting.Dialog;

/// <summary>
/// ARC-SCRIPT-4639, ARC-SCRIPT-5409 (0x415BA0 cases 0xF, 0x15 and 0x22, 0x413A90, 0x4182D0): a refused JO, UW or ET does not end the talk. The NPC says a line of the reason (its override
/// record 11999 + first / 100 first, else a pick of its generated file) and one generic PC reply (600..699) is offered, carrying the clicked reply's own response; the
/// JO, UW or ET node is not entered. The screen is a talk screen like the trainer's (<see cref="TrainerTalk"/>).
/// </summary>
public sealed partial class DialogConversation
{
    private sealed record TalkRefusal(int First, int Last, DialogOperationSource Source);

    private TalkRefusal? _talkRefusal;

    private void OpenRefusal(OfferPlan plan, TalkRefusal refusal)
    {
        var record = plan.Reply.Record;
        var value = record.ResponseValue ?? 0;
        // The reply's response was overwritten by the JO, UW or ET node in the offer plan: it is planned again from the record.
        var own = PlanFollow(value, CurrentNode, out var frontier, out var failure);
        if (own is null)
        {
            Stop(frontier, failure);
            return;
        }
        DlgRecord? target = null;
        if (own.Transition == DialogOptionTransition.Direct && !_document.TryGetRecord(value, out target)) target = null;
        _talk = new TrainerTalk(plan.Reply with { Transition = own.Transition, Target = target, ScriptLine = own.Line }, own.Target, refusal.Source);
        if (!GenerateTalkLine((facts, sources, port) => DialogGreeting.NpcRange(refusal.First, refusal.Last, facts, sources, port, _request.Names, _request.Encoding, _options.MaxTextBytes),
                out var text, out var origin))
        {
            return;
        }
        if (!PcTalkLine(600, 699, classLine: false, out var answer)) return;
        Present(new DialogNpcLine(CurrentNode, text, origin), [answer with { Choice = new TrainerChoice(TrainerChoiceKind.Refused) }]);
    }
}
