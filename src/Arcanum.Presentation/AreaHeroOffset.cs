using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>ARC-WORLD-5697 (ledger WO10): the hero's pixel offset between its drawn body and a save, shared by the viewer and the headless quest kit.</summary>
public static class AreaHeroOffset
{
    /// <summary>
    /// Before a save: records the offset the hero's object holds now, which is what the actor stands at (<see cref="DiagnosticGridActor.Rest"/>) and, while a push slides it, the slide's last sample (every tick writes the
    /// object's fields, WO9). The push itself is not saved, so such a save loads as an interrupted slide.
    /// </summary>
    public static void Record(GameSessionOwner session, DiagnosticGridActor actor, AreaKnockbackHost? pushes)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(actor);
        var slide = pushes?.SlideOffset(AiSchedulerRules.Pc) ?? (0, 0);
        session.RecordHeroOffset(SessionHeroOffset.Inside((actor.Rest.X + slide.X, actor.Rest.Y + slide.Y)));
    }

    /// <summary>After a load stood the hero on its saved tile: the actor gets the saved offset as it is. Without one the hero stays on the centre.</summary>
    public static void Restore(GameSessionOwner session, DiagnosticGridActor actor)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(actor);
        actor.OffCentreStand = (session.QueryHeroOffset() ?? (0, 0), null);
    }
}
