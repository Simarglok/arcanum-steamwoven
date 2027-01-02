using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>ARC-DEV-4422: what the talk scenarios need of the world: the followers' join and the combat threats the dialog's combat-mode leave reads.</summary>
public sealed partial class QuestWorld
{
    /// <summary>The set-up that makes an NPC of the shown map follow the hero (the session's forced join, as the viewer's follower smokes join a speaker).</summary>
    public bool Join(string entity)
    {
        if (Session.ForceJoinParty(Session.Version, entity).Disposition == GameSessionDisposition.Rejected) return false;
        CompanionsChanged();
        return true;
    }

    // The viewer's ConversationPartnerEntity (ARC-DEV-126): the NPC of the open dialog (the kit holds no barter or item service window).
    private string? ConversationPartner() => AreaAiPartnerRules.Partner(Dialog.Open is not null && Dialog.Flow.Speaker is { } talking ? AreaConversationState.EntityId(talking.Row) : Dialog.Flow.AcceptedPartner);

    /// <summary>The one pause of the frame loop (the viewer's <c>WorldPause</c>), asked before each frame; null: nothing pauses. In a paused frame the clocks stand and nobody moves.</summary>
    public Func<bool>? PauseHeld { get; set; }

    // The viewer's ConversationEnded and ProcessConversationEnd: the AI host ends the talk with this NPC (a blow on the hero, a partner that turns to a fight), and the window goes at the next safe point.
    private string? _talkEnding;
    private void AskTalkEnd(string npc) { _talkEnding = npc; Dialog.Flow.EndAccepted(npc); }
    private void EndAskedTalk()
    {
        if (_talkEnding is not { } npc) return;
        _talkEnding = null;
        if (Dialog.Open is { } open && Dialog.Flow.Speaker is { } speaker && AreaConversationState.EntityId(speaker.Row) == npc) Dialog.Flow.EndConversation(open, resume: false);
    }

    private void BindClickFacts()
    {
        Actions.SpokenWithDead = entity => AreaHeroClickFacts.SpokenWithDead(Session, Combat, entity);
        Actions.SilentDead = entity => Session.QueryNpcDead(entity) && !Actions.SpokenWithDead(entity);
    }

    /// <summary>The viewer's click on a body it picked (its <c>inv:</c> target, the loot's), as <c>ClickContainer</c> for a container.</summary>
    public HeroRequestResult ClickBody(AreaSpeaker speaker)
    {
        var target = Inventory.Target(Session, MapNumber, speaker.Row.Key) ?? throw new InvalidOperationException("QUEST_NO_BODY");
        var id = "inv:" + target.Entity;
        _lootTargets[id] = target;
        return Actions.Requests.Apply(new ObjectClickRequest(id));
    }

    internal IReadOnlyList<SessionCombatThreat> ThreatsNow() => _ai is { } ai && ReferenceEquals(ai.Session, Session) ? ai.CombatThreats() : [];
}
