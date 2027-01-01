using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>The end of a fight as a set-up of a scenario of the dead (<see cref="QuestAfterDeath"/>).</summary>
public static class QuestFightEnd
{
    /// <summary>
    /// Set-up: the fight round the hero is over: every beast and thug in play within <paramref name="reach"/> tiles that has no dialog and follows nobody dies. A player ends the fight too before calling a spirit or raising one:
    /// a hit breaks the hero's cast, and the foes would kill the raised one again.
    /// </summary>
    public static void EndFight(this QuestWorld world, int reach = 60)
    {
        var talkers = world.Talk.Speakers.Select(speaker => AreaConversationState.EntityId(speaker.Row)).ToHashSet(StringComparer.Ordinal);
        foreach (var npc in world.Ai.Scene.Npcs.Select(npc => npc.Entity).Where(npc => !talkers.Contains(npc)).ToArray())
        {
            if (world.Session.QueryNpcDead(npc) || world.IsOff(npc) || world.Session.QueryCompanion(npc).LedByPc || world.CellOf(npc) is not { } at) continue;
            if (Math.Max(Math.Abs(at.X - world.HeroCell.X), Math.Abs(at.Y - world.HeroCell.Y)) <= reach) world.Session.Kill(world.Session.Version, world.LifeOf(npc));
        }
        world.Frames(2);
    }
}
