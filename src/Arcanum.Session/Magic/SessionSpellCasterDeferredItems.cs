namespace Arcanum.Session;

public sealed partial class SessionSpellCaster
{
    // The spell steps of item moves asked for from inside the run rules (a spell's damage that disarms, an acid that breaks a worn item), in the order they were asked.
    private readonly Queue<Action> _deferredItemSteps = new();
    private bool _runningDeferred;

    /// <summary>
    /// Runs a spell step of an item move, or keeps it until the run rules are idle: the session refuses an action on the runs from inside them, where the original acts at once. A kept step sees the item as it
    /// was when it was asked for, <paramref name="holder"/>'s, wherever the move has put it since. It answers nothing to the caller then (<see cref="SessionItemTriggerResult.None"/>).
    /// </summary>
    internal SessionItemTriggerResult RunOrDefer(string item, string holder, Func<SessionItemTriggerResult> step)
    {
        if (!_owner.SpellRulesActing) return step();
        var facts = Item(item);
        _deferredItemSteps.Enqueue(() =>
        {
            using var held = HeldAs(item, holder, facts);
            step();
        });
        return SessionItemTriggerResult.None;
    }

    // A step's own actions end in a firing too: the steps after it wait until it is over.
    private void RunDeferredItemSteps()
    {
        if (_runningDeferred || _owner.SpellRulesActing) return;
        _runningDeferred = true;
        try { while (_deferredItemSteps.TryDequeue(out var step)) step(); }
        finally { _runningDeferred = false; }
    }

    // An action or pass that throws (a host's callback, a step) ends the steps it left waiting: nothing left over runs on a later, unrelated action.
    private T EndingItemSteps<T>(Func<T> act)
    {
        try { return act(); }
        catch { _deferredItemSteps.Clear(); throw; }
    }
}
