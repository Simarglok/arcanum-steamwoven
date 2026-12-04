using Arcanum.Scripting.Scr;

namespace Arcanum.Session;

/// <summary>ARC-SCRIPT-3567, ARC-SCRIPT-3586, ARC-SCRIPT-3598: a committed item run with something left for the host to apply, and the runtime map the move was made on (a sector toggle names no map of its own).</summary>
public sealed record SessionItemScriptHandUp(int Map, ScrEffects Effects, IReadOnlyList<ScrObjectStateRequest> ObjectStates);

public sealed partial class GameSessionOwner
{
    /// <summary>ARC-SCRIPT-3567: the most committed item runs with something for the host that wait for it; the oldest goes when a further one comes (noted in the run-time record).</summary>
    public const int MaxPendingItemScriptHandUps = 256;

    // ARC-SCRIPT-3567, ARC-SCRIPT-3586: the effects of committed item runs that play a sound, open a reading or the schematic window, fade or end the game, spend ammunition, set an auto-level scheme, create an object or toggle a sector's
    // blocked state, and (ARC-SCRIPT-3598) of those that use an item with a skill or teleport the hero or an NPC. This project cannot reference the shared applier (Arcanum.World), so the session hands the runs up and the host applies them through it. Not state: never saved, and the host takes them in the frame the move was
    // made in; a save first has the host apply them and is refused while any waits (ARC-SCRIPT-3599, <see cref="HasUnappliedItemRunEffects"/>).
    private readonly List<SessionItemScriptHandUp> _itemScriptHandUps = [];

    /// <summary>
    /// ARC-SCRIPT-3567, ARC-SCRIPT-3586: the committed item runs since the last call that carry something for the host, in run order. The host applies those parts of each through the shared applier
    /// (<c>ScrEffectApplier.ApplyItemHandUp</c>); everything else of a run the session has applied itself.
    /// </summary>
    public IReadOnlyList<SessionItemScriptHandUp> TakeItemScriptHandUps()
    {
        ThrowIfDisposed();
        var handUps = _itemScriptHandUps.ToArray();
        _itemScriptHandUps.Clear();
        return Array.AsReadOnly(handUps);
    }

    /// <summary>ARC-SCRIPT-3567: whether <see cref="TakeItemScriptHandUps"/> has anything to give.</summary>
    public bool HasItemScriptHandUps => _itemScriptHandUps.Count > 0;

    /// <summary>ARC-SCRIPT-3599: whether the committed item moves left something the host has not applied yet: a hand-up (<see cref="TakeItemScriptHandUps"/>) or an experience award with its follower
    /// step (<see cref="TakeItemScriptAwards"/>). Neither is saved, so the save writers refuse a session that answers true.</summary>
    public bool HasUnappliedItemRunEffects => _itemScriptHandUps.Count > 0 || _itemScriptAwards.Count > 0 || _itemScriptPointWrites.Count > 0;

    private static bool HasHandUp(ScrEffects effects) =>
        effects.Sounds.Count > 0 || effects.Readings.Count > 0 || effects.Fades.Count > 0 || effects.Slides.Any(slide => slide.Kind == ScrSlideKind.EndGame)
        || effects.AmmoUses.Count > 0 || effects.Schemes.Count > 0 || effects.Schematics.Count > 0 || effects.Creations.Count > 0 || effects.SkillUses.Count > 0 || effects.Teleports.Count > 0
        || effects.WorldChanges.Any(change => change.Change == ScrWorldChange.SectorBlocked);

    // ARC-SCRIPT-3586: the state a sector of the map ends in under the hand-ups the host has not applied yet, or null: a later move of the same frame toggles from it.
    private bool? PendingSectorBlocked(int map, int x, int y) =>
        _itemScriptHandUps.Where(handUp => handUp.Map == map).SelectMany(handUp => handUp.Effects.WorldChanges)
            .Where(change => change.Change == ScrWorldChange.SectorBlocked && change.A == x && change.B == y).Select(change => (bool?)change.Blocked).LastOrDefault();

    // ARC-SCRIPT-3586: whether a hand-up the host has not applied yet sets a scheme of the PC: an earlier move of the same frame's.
    private bool PendingScheme(Func<ScrObjectRef, bool> isPc) => _itemScriptHandUps.Any(handUp => handUp.Effects.Schemes.Any(request => isPc(request.Object)));

    // ARC-SCRIPT-3586: the creations on the map that wait for the host, which the check of a further move's creations counts with its own (the session's budgets do not know them yet).
    private IEnumerable<ScrCreateRequest> PendingCreations(int map) => _itemScriptHandUps.Where(handUp => handUp.Map == map).SelectMany(handUp => handUp.Effects.Creations);

    // ARC-SCRIPT-3598: the use item with skill requests and the teleports that wait for the host, which the check of a further move's counts with its own.
    private IEnumerable<ScrSkillUse> PendingSkillUses => _itemScriptHandUps.SelectMany(handUp => handUp.Effects.SkillUses);

    private IEnumerable<ScrTeleport> PendingTeleports => _itemScriptHandUps.SelectMany(handUp => handUp.Effects.Teleports);

    // ARC-SCRIPT-3597: the object-state requests that wait for the host, which the check of a further move's requests counts with its own.
    private IEnumerable<ScrObjectStateRequest> PendingObjectStates => _itemScriptHandUps.SelectMany(handUp => handUp.ObjectStates);

    // ARC-SCRIPT-3597: whether a script could read what a request changes, so that a run made before the host applied it would read the old state. No script command reads an item's inventory display bit or written start line, or an animation.
    private static bool ReadByScripts(ScrObjectStateRequest request) =>
        request.Change is not (ScrObjectStateChange.ToggleItemInventoryDisplay or ScrObjectStateChange.SetWrittenStart or ScrObjectStateChange.PerformAnimation);

    // ARC-SCRIPT-4091 (ledger IHR1): a request whose change, and the changes of the scripts it raises, a later run can see only by asking about shared state: damage (item 6050's wield-off 30077)
    // and the off toggle of a scenery (item 6054's insert-item script 1239). Every other request a script could read holds a later run back whatever it asks.
    private static bool SeenOnlyByQuestions(ScrObjectStateRequest request, ISessionItemScriptHost host) => request.Change switch
    {
        ScrObjectStateChange.Damage => true,
        ScrObjectStateChange.ToggleOff => (host as ISessionItemWorldHost)?.ObjectType(request.Object) == (int)SessionResidentKind.Scenery,
        _ => false,
    };

    // ARC-SCRIPT-3597: set while the world host checks object-state requests, which may dry-run further item moves: such a move with requests of its own is refused, so the check cannot recurse.
    private bool _checkingItemObjectStates;

    private void QueueItemScriptHandUps(int map, IEnumerable<(ScrEffects Effects, ScrObjectStateRequest[] States)> runs)
    {
        foreach (var (effects, states) in runs)
        {
            if (_itemScriptHandUps.Count == MaxPendingItemScriptHandUps)
            {
                _itemScriptHandUps.RemoveAt(0);
                ScrRefusalRecord.Shared.RejectEffects(0, ScrPoint.Use, "session-item", "an item run's handed-up effects were dropped: the host did not take them");
            }
            _itemScriptHandUps.Add(new(map, effects, Array.AsReadOnly(states)));
        }
    }
}
