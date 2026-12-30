using Arcanum.Scripting.Scr;

namespace Arcanum.World;

/// <summary>
/// The talks scripts asked for that the dialog start refused for a reason that passes (the NPC fights, flees or is in the middle of an act, the hero may not leave combat mode), kept until they can open. Only where the rules
/// keep them (<see cref="Arcanum.Scripting.Dialog.DialogRuleProfile.RefusedScriptTalkIsLost"/> off): the original forgets such a talk at once. One per NPC, the last one asked. <see cref="AreaDialogFlow"/> decides when one
/// opens or is dropped; this only holds them with their age. Not saved: a load or another map forgets them.
/// </summary>
public sealed class AreaWaitingTalks
{
    /// <summary>How long a talk may wait, in world milliseconds: longer than any blow, spell or opened door, too short for a talk whose moment is long gone. Time in which no talk could open at all does not count.</summary>
    public const long LimitMs = 30_000;

    private readonly List<(ScrDialogStart Talk, long AgeMs, string? From)> _talks = [];
    private long _nowMs;

    public int Count => _talks.Count;

    /// <summary>The waiting talks, the oldest first (a copy: opening one changes the list), each with the NPC who handed the word over by a reply, or null for a talk a script asked for.</summary>
    public IReadOnlyList<(ScrDialogStart Talk, long AgeMs, string? From)> All => [.. _talks];

    /// <summary>A reply handed the word over between <paramref name="npc"/> and a companion who cannot take it yet: the scene of these two is in the middle, so a script of theirs does not begin it anew. Everybody else's talk is free.</summary>
    public bool HoldsBack(string npc) => _talks.Exists(waiting => waiting.From is { } from && (from == npc || waiting.Talk.Npc?.Code == npc));

    /// <summary>The talk waits from <paramref name="nowMs"/> on, its age 0; <paramref name="from"/> as in <see cref="All"/>.</summary>
    public void Add(ScrDialogStart talk, long nowMs, string? from = null)
    {
        if (talk.Npc is not { } npc) return;
        Forget(npc.Code);
        if (_talks.Count == 0) _nowMs = nowMs;
        _talks.Add((talk, 0, from));
    }

    /// <summary>The clock went on to <paramref name="nowMs"/>; the talks grow older by it unless they were <paramref name="held"/> (a fight that holds the hero, an open conversation, a panel).</summary>
    public void Pass(long nowMs, bool held)
    {
        var passed = Math.Max(0, nowMs - _nowMs);
        _nowMs = nowMs;
        if (held || passed == 0) return;
        for (var i = 0; i < _talks.Count; i++) _talks[i] = _talks[i] with { AgeMs = _talks[i].AgeMs + passed };
    }

    /// <summary>The NPC's talk waits no more: it opened, was dropped, or the NPC talks already.</summary>
    public bool Forget(string npc) => _talks.RemoveAll(waiting => waiting.Talk.Npc?.Code == npc) > 0;

    public void Clear() => _talks.Clear();
}
