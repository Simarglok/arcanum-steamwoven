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
    private string? ConversationPartner() => Dialog.Open is not null && Dialog.Flow.Speaker is { } talking
        ? AreaAiPartnerRules.Partner(AreaConversationState.EntityId(talking.Row), null, false, null) : null;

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
