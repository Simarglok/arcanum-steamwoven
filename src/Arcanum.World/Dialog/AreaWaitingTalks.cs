using Arcanum.Scripting.Scr;

namespace Arcanum.World;

/// <summary>
/// The talks scripts asked for that the dialog start refused for a reason that passes (the NPC fights, flees or is in the middle of an act, the hero may not leave combat mode), kept until they can open. Only where the rules
/// keep them (<see cref="Arcanum.Scripting.Dialog.DialogRuleProfile.RefusedScriptTalkIsLost"/> off): the original forgets such a talk at once. One per NPC, the last one asked. <see cref="AreaDialogFlow"/> decides when one
/// opens or is dropped; this only holds them with their age. Not saved: a load or another map forgets them.
/// </summary>
public sealed class AreaWaitingTalks
{
    /// <summary>How long a talk may wait, in world milliseconds: longer than any blow, spell or opened door, too short for a talk whose moment is long gone.</summary>
    public const long LimitMs = 30_000;

    private readonly List<(ScrDialogStart Talk, long SinceMs)> _talks = [];

    public int Count => _talks.Count;

    /// <summary>The waiting talks, the oldest first (a copy: opening one changes the list).</summary>
    public IReadOnlyList<(ScrDialogStart Talk, long SinceMs)> All => [.. _talks];

    public void Add(ScrDialogStart talk, long nowMs)
    {
        if (talk.Npc is not { } npc) return;
        Forget(npc.Code);
        _talks.Add((talk, nowMs));
    }

    /// <summary>The NPC's talk waits no more: it opened, was dropped, or the NPC talks already.</summary>
    public bool Forget(string npc) => _talks.RemoveAll(waiting => waiting.Talk.Npc?.Code == npc) > 0;

    public void Clear() => _talks.Clear();

    /// <summary>Whether a talk asked at <paramref name="sinceMs"/> is too old now; a clock that went back is another world's.</summary>
    public static bool TooOld(long sinceMs, long nowMs) => nowMs < sinceMs || nowMs - sinceMs > LimitMs;
}
