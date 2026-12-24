using Arcanum.Session;
using Arcanum.Data.Traversal;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Clock;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>ARC-SCRIPT-4149: the game session of a headless scenario: a synthetic clock profile and an invented half-elf hero (as the conversation tests', never read from a player's save). ARC-SCRIPT-4298: sturdy enough (strength, constitution and dexterity 16) to stand a robbery fight that has no hero attack in it (the hero only walks).</summary>
internal static class QuestSession
{
    private static readonly ProfileBinding Clock = new(1, AreaAmbientDriver.ClockPolicy, AreaAmbientDriver.ClockSourceRevision, new string('a', 64), new string('c', 64), 1885, 15);

    // ARC-DEV-4762: with <paramref name="premade"/> the hero is that pre-made one as the game starts it (its stats, experience rules and starting kit), read from the installation. ARC-RENDER-5417: <paramref name="artExists"/> answers its start wield's art test.
    internal static GameSessionOwner Create(int runtimeMap, AreaStepCell start, int intelligence = 8, AreaHeroLoad? premade = null, Func<uint, bool>? artExists = null)
    {
        if (premade is not null)
            return AreaTransitionCoordinator.CreateSession(Clock, Guid.NewGuid(), Guid.NewGuid(), start, runtimeMap, premade, artExists: artExists).Owner
                ?? throw new InvalidOperationException("QUEST_SESSION");
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [16, 16, 16, 8, intelligence, 8, 8, 8, 0, 0], 1, 0, 0, null, null, 385, []) { Portrait = 0 };
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic");
        return AreaTransitionCoordinator.CreateSession(Clock, Guid.NewGuid(), Guid.NewGuid(), start, runtimeMap, load).Owner
            ?? throw new InvalidOperationException("QUEST_SESSION");
    }
}
