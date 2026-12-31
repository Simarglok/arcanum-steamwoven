using Arcanum.Data.Area;

namespace Arcanum.World;

/// <summary>
/// The NPCs of the shown map that hold no dialog script and are talked to all the same. In the original a click out of combat mode on any living NPC starts the talk goal 21 (0x54ED30, GT115: no test of a script,
/// hostility, sleep or kind), and the talk request 0x57CC70 finds no script at point 9 and shows the generic greeting (GT220 to GT222): a line over the NPC and no window.
/// They are kept apart from the conversation host's speakers, which stay the dialog NPCs: scripts, companions and the dialog window ask those, and their answers must not depend on whom the player has pointed at
/// (a script's own talk with one lists it as a speaker until the host is replaced, <see cref="AreaConversationHost.ScriptedTalker"/>). An NPC is
/// listed when it is first asked for (the pointer over it, a click), each with a dialog state of its own; nothing is written to the session. An animal is one only where the rules let it speak
/// (<see cref="Arcanum.Scripting.Dialog.DialogRuleProfile.AnimalsGreetInWords"/>, asked every time).
/// </summary>
public sealed class AreaGreeters
{
    private readonly AreaSnapshot _snapshot;
    private readonly Func<AreaObjectRecord, AreaConversationState> _state;
    private readonly Func<bool> _animalsSpeak;
    private readonly Dictionary<string, (AreaSpeaker Speaker, AreaConversationState State, bool Animal)?> _listed = new(StringComparer.Ordinal);
    private Dictionary<AreaObjectKey, AreaObjectRecord>? _rows;

    /// <param name="state">A dialog state that holds this one NPC under index 0; throws <see cref="ArgumentException"/> when its stored values cannot be read.</param>
    /// <param name="animalsSpeak">Whether the rules in force let an animal speak.</param>
    internal AreaGreeters(AreaSnapshot snapshot, Func<AreaObjectRecord, AreaConversationState> state, Func<bool> animalsSpeak)
    {
        _snapshot = snapshot; _state = state; _animalsSpeak = animalsSpeak;
    }

    /// <summary>The NPC of the shown map's own rows under <paramref name="key"/>; null for anything else and for an NPC with a dialog script.</summary>
    public AreaSpeaker? Of(AreaObjectKey key)
    {
        _rows ??= _snapshot.Objects.Where(IsGreeter).ToDictionary(row => row.Key);
        return _rows.TryGetValue(key, out var row) ? Of(row) : null;
    }

    /// <summary>The same for a built row (a critter the session created on the shown map); null too for one whose stored dialog state cannot be read.</summary>
    public AreaSpeaker? Of(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var entity = AreaConversationState.EntityId(row);
        if (_listed.TryGetValue(entity, out var known)) return Speaking(known);
        if (!IsGreeter(row)) return null;
        (AreaSpeaker, AreaConversationState, bool)? made = null;
        try
        {
            made = (new AreaSpeaker(0, row, 0, row.WorldX!.Value, row.WorldY!.Value), _state(row), IsAnimal(row));
        }
        catch (ArgumentException) { }
        _listed[entity] = made;
        return Speaking(made);
    }

    private AreaSpeaker? Speaking((AreaSpeaker Speaker, AreaConversationState State, bool Animal)? listed) =>
        listed is { } npc && (!npc.Animal || _animalsSpeak()) ? npc.Speaker : null;

    /// <summary>Critter flag 0x8 of the row's own fields.</summary>
    public static bool IsAnimal(AreaObjectRecord row) =>
        row.EffectiveFields.FirstOrDefault(field => field.Slot == CritterFlagsSlot) is { Number: { } flags } && (flags & AnimalFlag) != 0;

    private const int CritterFlagsSlot = 36, AnimalFlag = 0x8;

    /// <summary>The listed NPC with this entity id, or null.</summary>
    public AreaSpeaker? Named(string entity) => _listed.GetValueOrDefault(entity)?.Speaker;

    /// <summary>
    /// Whom a talk with one entity is with, when the host lists it as a speaker, as one of these NPCs, or as both: a critter without a dialog script that followed the hero stays listed as the companion it was after it left, and
    /// is then talked to as any other NPC. With neither present the listed speaker stays the target (a body, which the talk goal does not refuse).
    /// </summary>
    public static AreaSpeaker? Talker(AreaSpeaker? listed, Func<AreaSpeaker?> greeter, Func<AreaSpeaker, bool> present)
    {
        ArgumentNullException.ThrowIfNull(greeter); ArgumentNullException.ThrowIfNull(present);
        if (listed is not null && present(listed)) return listed;
        return greeter() is { } other && (listed is null || present(other)) ? other : listed;
    }

    /// <summary>The dialog state of a listed NPC (its index there is the speaker's own, 0); null for a speaker that is not one of these.</summary>
    internal AreaConversationState? StateOf(AreaSpeaker speaker) =>
        _listed.GetValueOrDefault(AreaConversationState.EntityId(speaker.Row)) is { } known && ReferenceEquals(known.Speaker, speaker) ? known.State : null;

    /// <summary>Whether <paramref name="speaker"/> is one of these NPCs.</summary>
    public bool Holds(AreaSpeaker speaker) => StateOf(speaker) is not null;

    /// <summary>An NPC at a known cell that holds no dialog script (<see cref="AreaConversationHost.FindSpeakers"/> lists the others). One of the sectors around a window is one too: a click finds it only when it stands in the window.</summary>
    public static bool IsGreeter(AreaObjectRecord row) =>
        row is { Type: 16, Scope: AreaScope.Core or AreaScope.Context, WorldX: not null, WorldY: not null } && !AreaConversationHost.HasDialogScript(row);
}
