using Arcanum.Scripting.Scr;

namespace Arcanum.Session;

/// <summary>ARC-SCRIPT-4009: what an item event's run needs of an NPC that is not its wearer (the recipient of a give or a sale, the NPC that picks an item up or loses it): its life target and stored stats.</summary>
public sealed record SessionItemCritter(SessionLifeTarget Target, IReadOnlyList<int> Stored);

public sealed partial class GameSessionOwner
{
    internal sealed partial class ItemScriptRuns
    {
        // ARC-SCRIPT-4009 (GS1, GS5; 0x4B0490, 0x4E9F70, 0x4EA100): an NPC of the move's map that is not the wearer, with its effect list as the runs so far left it and the actions on it in order.
        private sealed class Recipient(NpcWearer npc, List<SessionEffect> entries, Dictionary<int, SessionEffectDefinition> definitions)
        {
            internal NpcWearer Npc { get; } = npc;
            internal List<SessionEffect> Entries { get; } = entries;
            internal Dictionary<int, SessionEffectDefinition> Definitions { get; } = definitions;
            internal List<NpcEffectOp> Ops { get; } = [];
        }

        private readonly Dictionary<string, Recipient> _recipients = new(StringComparer.Ordinal);

        /// <summary>ARC-SCRIPT-4009: the move has a second instance of runs (a source pile's before a new pile's or stack's, or a hero's runs beside a merchant's slot wear). Each would plan an NPC's list from its own
        /// copy, so this one answers and changes no NPC but its wearer: such a read or effect refuses the move.</summary>
        internal bool WearerOnly { get; init; }

        /// <summary>ARC-SCRIPT-4627: the NPC a worn item is destroyed or dropped off, as its wearer context gives it: the recipient of a change no line applied when the host describes no such critter (no shown map).</summary>
        internal NpcWearer? RemovedFrom { get; init; }

        // The NPC the session lists and the host knows the values of; null for the hero, the wearer and any other object.
        private Recipient? Other(ScrObjectRef obj)
        {
            if (WearerOnly || obj.Map != _map || obj.Code == Wearer || obj.Code == SessionEventKinds.PlayerEntity || !_owner.KnownNpc(obj.Code)) return null;
            if (_recipients.TryGetValue(obj.Code, out var known)) return known;
            var facts = (_host as ISessionItemWorldHost)?.ScriptCritter(obj);
            _owner.ThrowIfDisposed();
            var npc = facts is not null ? new NpcWearer(obj.Code, facts.Target, _owner.NpcStatsOverSheet(obj.Code, facts.Stored)) : RemovedFrom?.Entity == obj.Code ? RemovedFrom : null;
            if (npc is null || _owner.QueryNpcEffects(npc.Target) is not { } view) return null;
            var made = new Recipient(npc, [.. view.Entries], view.Definitions.ToDictionary(rule => rule.Number));
            _recipients.Add(obj.Code, made);
            return made;
        }

        // GS5: the getter answers 0 for an object that is no PC or NPC, before effects and the clamp (a container or junk pile an item is put into), for each of the stats 0 to 27.
        private int? OtherStat(ScrObjectRef obj, int stat) =>
            _owner.IsContainerHolder(obj.Code) ? stat is >= 0 and < SessionCritterIndexedWrites.StatCount ? 0 : null
            : Other(obj) is { } other ? _owner.NpcScriptStat(other.Npc, stat, other.Entries, other.Definitions) : null;

        // One effect action on an NPC that is not the wearer; any other object is not the session's.
        private GameSessionFailure PlanRecipient(ScrEffectRequest change) =>
            Other(change.Object) is { } other ? PlanNpc(change, other.Entries, other.Definitions, other.Ops, wearer: false) : GameSessionFailure.ItemScriptUnsupported;

        private bool RecipientChanges => _recipients.Values.Any(recipient => recipient.Ops.Count > 0);

        private GameSessionFailure PrepareRecipients()
        {
            foreach (var recipient in _recipients.Values.Where(recipient => recipient.Ops.Count > 0))
            {
                var failure = _owner.ChangeNpcOps(_owner.Version, recipient.Npc.Target, recipient.Ops, dryRun: true, revise: false).Failure;
                if (failure != GameSessionFailure.None) return failure;
            }
            return GameSessionFailure.None;
        }

        private void CommitRecipients()
        {
            foreach (var recipient in _recipients.Values.Where(recipient => recipient.Ops.Count > 0))
                if (_owner.ChangeNpcOps(_owner.Version, recipient.Npc.Target, recipient.Ops, dryRun: false, revise: false).Failure != GameSessionFailure.None)
                    throw new InvalidOperationException("ITEM_SCRIPT_NPC_EFFECTS_COMMIT");
        }
    }
}
