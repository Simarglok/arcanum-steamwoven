using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Sound;
using Arcanum.World;

namespace Arcanum.Presentation.Audio;

/// <summary>The looping voices of the shown map's sceneries, one per entity at most; the client answers it over its sound output.</summary>
public interface ISceneryLoopVoices
{
    /// <summary>The sceneries with a voice.</summary>
    IReadOnlyCollection<string> Voiced { get; }
    /// <summary>Whether the voice of <paramref name="entity"/> still sounds (the sound output may have dropped it).</summary>
    bool Sounds(string entity);
    /// <summary>Starts the looping voice on the scenery's tile; a start that fails (no file, no free voice) leaves none.</summary>
    void Start(AreaScenerySound scenery, SoundCue cue, PositionalSize size);
    void Stop(string entity);
}

/// <summary>
/// When a looping scenery sounds (ARC-UI-5771, ledger R5771-1 to R5771-7): a voice ends with its loop in both rule modes. In the Original
/// setting the begin of a loop decides once (<see cref="SceneryLoopSoundRules.Decide"/>), a scenery that is switched off at its begin when it
/// is switched on, and a voice then stays whatever the distance and the switch. In Steamwoven every loop is decided again when
/// the player character steps or a scenery is switched: it sounds while it is there and within its range.
/// </summary>
public sealed class SceneryLoopSounds(ISceneryLoopVoices voices)
{
    // The loops that began and wait for their one decision (Original).
    private readonly HashSet<string> _due = new(StringComparer.Ordinal);
    private (CellCoord Pc, IReadOnlySet<AreaObjectKey>? Off, SoundRuleProfile Rules)? _decided;

    private bool _beginAgain;

    /// <summary>The loops were given up (another map or window): what waited is forgotten.</summary>
    public void Reset() { _due.Clear(); _decided = null; _beginAgain = false; }

    /// <summary>The running loops count as begun now: every sound was stopped for a change of map that did not come, so no new host begins them.</summary>
    public void BeginAgain() => _beginAgain = true;

    /// <summary>Per frame, after the loops stepped. While the world is <paramref name="silent"/> (a journey, a movie, the hero's death) nothing is decided and the begins wait in the host; afterwards Steamwoven decides every loop again. <paramref name="off"/> holds the map objects that are switched off or gone now (a kept set: the same one while nothing changed).</summary>
    public void Tick(AreaSceneryHost host, CellCoord pc, IReadOnlySet<AreaObjectKey>? off, PositionalProfile profile, SoundRuleProfile rules, bool silent = false)
    {
        ArgumentNullException.ThrowIfNull(host); ArgumentNullException.ThrowIfNull(rules);
        if (silent) { _decided = null; return; }
        var begins = host.TakeSoundBegins();
        _due.UnionWith(begins);
        if (begins.Count == 0 && !_beginAgain && _decided is { } last && last.Pc == pc && ReferenceEquals(last.Off, off) && last.Rules == rules) return;
        _decided = (pc, off, rules);
        var running = host.Sounds().ToDictionary(sound => sound.Entity, StringComparer.Ordinal);
        if (_beginAgain) { _due.UnionWith(running.Keys); _beginAgain = false; }
        foreach (var ended in voices.Voiced.Where(entity => !running.ContainsKey(entity)).ToArray()) voices.Stop(ended);
        foreach (var (entity, scenery) in running)
        {
            var isOff = scenery.Key is { } key && off?.Contains(key) == true;
            if (isOff)
            {
                if (!rules.SwitchedOffSceneryKeepsSounding && voices.Voiced.Contains(entity)) voices.Stop(entity);
                continue;
            }
            if (!_due.Remove(entity) && rules.SceneryLoopSoundDecidedAtBeginOnly) continue;
            Decide(scenery, pc, profile);
        }
        _due.RemoveWhere(entity => !running.ContainsKey(entity));
    }

    /// <summary>The voices of the loops that ended stop at once (ledger R5771-4).</summary>
    public void StopEnded(AreaSceneryHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        foreach (var entity in host.TakeEndedSounds()) { _due.Remove(entity); if (voices.Voiced.Contains(entity)) voices.Stop(entity); }
    }

    private void Decide(AreaScenerySound scenery, CellCoord pc, PositionalProfile profile)
    {
        if (SoundCueRules.Misc(SceneryType, scenery.SoundEffect, MiscSoundAction.Animating) is not { } cue) return;
        var size = PositionalSoundRules.Size(SceneryType, scenery.SceneryFlags);
        var distance = SceneryLoopSoundRules.Distance(scenery.X, scenery.Y, pc.X, pc.Y);
        switch (SceneryLoopSoundRules.Decide(SceneryLoopSoundRules.RangeTiles(profile, size), distance, voices.Sounds(scenery.Entity)))
        {
            case SceneryLoopSoundDecision.Start: voices.Start(scenery, cue, size); break;
            case SceneryLoopSoundDecision.Stop: voices.Stop(scenery.Entity); break;
        }
    }

    private const int SceneryType = Arcanum.Simulation.Animation.SceneryAnimationRules.SceneryType;
}
