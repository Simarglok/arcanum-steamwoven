using Arcanum.Scripting.Scr;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-3561 (slice 2b of epic #3523): what a script run's presentation effects leave for the viewer, kept the same way by every host that applies a run through
/// <see cref="ScrEffectApplier"/>: effect sounds (action 82, 83 and a fade without a movie), reading requests of the PC, fades with a movie, schematic window requests, how many fades emptied the speech bubbles, and
/// the end-game request (132). Each Take method hands over what the runs applied since the last call, in order, and empties it.
/// </summary>
internal sealed class ScrEffectOutputs
{
    internal List<ScrSound> Sounds { get; } = [];
    internal List<ScrReadingRequest> Readings { get; } = [];
    internal List<AreaScriptFade> Fades { get; } = [];
    internal List<AreaSchematicScriptOpen> Schematics { get; } = [];
    internal int FadeClears { get; set; }
    internal bool EndGame { get; set; }

    internal IReadOnlyList<ScrSound> TakeSounds() => Drain(Sounds);

    internal IReadOnlyList<ScrReadingRequest> TakeReadings() => Drain(Readings);

    internal IReadOnlyList<AreaScriptFade> TakeFades() => Drain(Fades);

    internal IReadOnlyList<AreaSchematicScriptOpen> TakeSchematics() => Drain(Schematics);

    internal int TakeFadeClears()
    {
        var count = FadeClears;
        FadeClears = 0;
        return count;
    }

    internal bool TakeEndGame()
    {
        var asked = EndGame;
        EndGame = false;
        return asked;
    }

    private static T[] Drain<T>(List<T> list)
    {
        var taken = list.ToArray();
        list.Clear();
        return taken;
    }
}
