using Arcanum.Scripting.Scr;

namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>ARC-SCRIPT-3567: the most committed item runs with something to show that wait for the host; the oldest goes when a further one comes (noted in the run-time record).</summary>
    public const int MaxPendingItemScriptShows = 256;

    // ARC-SCRIPT-3567: the effects of committed item runs that play a sound, open a reading, fade or end the game. This project cannot reference the shared applier (Arcanum.World), so the session hands the
    // runs up and the host applies them through it. Not state: never saved, and the host takes them in the frame the move was made in; a fade's clock jump of a move whose runs are not taken before a save is lost.
    private readonly List<ScrEffects> _itemScriptShows = [];

    /// <summary>
    /// ARC-SCRIPT-3567: the effects of the committed item runs since the last call that carry a sound, a reading, a fade or an end-game request, in run order. The host applies those parts of each through the shared applier
    /// (<c>ScrEffectApplier.ApplySounds</c> and <c>ApplyShow</c>); everything else of a run the session has applied itself.
    /// </summary>
    public IReadOnlyList<ScrEffects> TakeItemScriptShows()
    {
        ThrowIfDisposed();
        var shows = _itemScriptShows.ToArray();
        _itemScriptShows.Clear();
        return Array.AsReadOnly(shows);
    }

    /// <summary>ARC-SCRIPT-3567: whether <see cref="TakeItemScriptShows"/> has anything to give.</summary>
    public bool HasItemScriptShows => _itemScriptShows.Count > 0;

    private static bool HasShow(ScrEffects effects) =>
        effects.Sounds.Count > 0 || effects.Readings.Count > 0 || effects.Fades.Count > 0 || effects.Slides.Any(slide => slide.Kind == ScrSlideKind.EndGame);

    private void QueueItemScriptShows(IEnumerable<ScrEffects> shows)
    {
        foreach (var effects in shows)
        {
            if (_itemScriptShows.Count == MaxPendingItemScriptShows)
            {
                _itemScriptShows.RemoveAt(0);
                ScrRefusalRecord.Shared.RejectEffects(0, ScrPoint.Use, "session-item", "an item run's sounds, readings or fades were dropped: the host did not take them");
            }
            _itemScriptShows.Add(effects);
        }
    }
}
