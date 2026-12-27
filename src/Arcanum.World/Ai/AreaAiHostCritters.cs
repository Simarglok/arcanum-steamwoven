// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Party;

namespace Arcanum.World;

// What the host reads of a critter: its flags, conditions, life, faction and combat values.
public sealed partial class AreaAiHost
{
    // ARC-WORLD-1162: the critter flag 0x1000 as the session left it (an NPC seated in a bed is written there) over the data's.
    public bool Sleeping(string npc) => Fields(npc)?.Critter is { } critter && (_session.QueryObjectFlags(npc).Critter(unchecked((int)critter.Flags)) & unchecked((int)SleepingFlag)) != 0;
    // Object flags 0x102: not drawn or switched off in its map data, or (ARC-WORLD-114) switched off by a script (gone from the scene).
    public bool Hidden(string npc) => Fields(npc) is { } fields && (ObjectFlagsOf(npc, fields.Object.Flags) & (DontDraw | OffObject)) != 0 || Gone(npc);

    // ARC-DEV-358: an NPC's object flags (obj_f_flags) as the spells left them: the session's written change (invisible, translucent, shrunk, water walking, stoned, don't-draw) over its data's.
    private uint SpellFlagsOf(string id, uint stored) => unchecked((uint)_session.QueryObjectFlags(id).Spell(unchecked((int)stored)));

    private uint ObjectFlagsOf(string id, uint stored) => AreaObjectFlags.Of(_session, id, stored);

    // ARC-MAGIC-1142: an NPC's NPC flags (obj_f_npc_flags, 0x118) and critter flags (0xDA) as the session left them (a charm's kill-on-sight override, the attack event's clear, the undead bit) over its data's.
    private uint NpcFlagsOf(string id, uint stored) => unchecked((uint)_session.QueryObjectFlags(id).Npc(unchecked((int)stored)));

    private uint CritterFlagsOf(string id, uint stored) => unchecked((uint)_session.QueryObjectFlags(id).Critter(unchecked((int)stored)));
    public bool PcHidden => _scene.HeroSwitchedOff();
    public AiConversation Conversation(string npc) => _scene.ConversationPartner() == npc ? AiConversation.Pc : AiConversation.None;
    // The dialog end callback 0x5F848C is stored once by the dialog UI's init (0x567377 → 0x4A84D0) and never cleared: it is always set (ARC-DEV-177, the S11e read GT138).
    public bool ConversationCallback => true;
    public void EndConversation(string npc) => _scene.ConversationEnded(npc);

    // IAiItemSearchWorld (ARC-AI-1139): the blinded condition (critter flag 0x80) and the interface object test (no window holds an object here); ARC-AI-1309: the ground, the pickup starter and the
    // goal's end are in AreaAiHostGround.cs.
    public bool Blinded(string npc) => LifeState(npc)?.Conditions.HasFlag(LifeConditions.Blinded) ?? false;

    /// <summary>ARC-AI-1636 (0x4294F0: the target's object flags 0x1 destroyed and 0x2 off): a map row the session removed, or an object that is no critter (<see cref="AreaAiScene.ObjectFacts"/>) destroyed or switched off.</summary>
    public bool Gone(string id)
    {
        if (id == Pc) return false;
        // A map row or companion the host runs is told by its key; only an id that is none of those (and no created critter) can be an object of the scene, which the cast map answers at some cost.
        var created = id.StartsWith(SessionCreatedObject.CritterPrefix, StringComparison.Ordinal);
        // ARC-WORLD-5877: the removed set of the map names the map's own rows only, so a companion body and a created critter are also asked of the session by identity.
        if (TryNpc(id, out var npc)) return RemovedKey(npc.Row.Key) || (created || _followers.ContainsKey(id)) && AreaCreatedCritters.Gone(_session, _scene.RuntimeMap, id, npc.Row);
        if (!created && _scene.ObjectFacts(id) is { } facts) return facts.Destroyed || facts.Off;
        // ARC-AI-1369: an NPC or created critter the host does not hold (a window forgot it, or the session still holds a critter the host has not synced) is told by its row's key.
        // ARC-WORLD-5877: and the body of a companion carried here, which the session answers for by identity.
        return _scene.Combat.RowKey(_scene.RuntimeMap, id) is { } row ? RemovedKey(row) : _scene.Combat.Known(_session, _scene.RuntimeMap).Gone(id);
    }

    private bool RemovedKey(AreaObjectKey key) => _scene.Shared.IsRemoved(key);

    /// <summary>ARC-AI-1636 (0x429450 and 0x4294F0 test the target's death only for a type 15 or 16): an object that is no critter is never dead; an id the host knows nothing of counts as dead, as before.</summary>
    public bool DeadCritter(string id) => Status(id) is { } status ? status.IsDead : _scene.ObjectFacts(id) is null;

    /// <summary>ARC-WORLD-4594: whether the critter is dead (its cell then holds no step for any mover, as the original's tile test skips a critter
    /// its dead test calls dead, ledger LR12). The session's death marks (<see cref="GameSessionOwner.QueryNpcDead"/>) answer first.
    /// ARC-WORLD-4635: the original's test is maximum hit points minus damage (0x45D8D0), which a drop of the maximum (poison, a stat write, an
    /// effect) reaches with no death and so no mark: the life is evaluated once per <see cref="SessionNpcLifeStamp"/>, never per step. An NPC
    /// with no life, or whose build fails, is alive.</summary>
    public bool MoverDead(string id)
    {
        if (id == Pc) return _session.QueryHeroLife()?.Status.IsDead == true;
        if (_session.QueryNpcDead(id)) return true;
        var stamp = _session.QueryNpcLifeStamp(id);
        if (_deadByLife.TryGetValue(id, out var known) && known.Stamp == stamp) return known.Dead;
        LifeEvaluations++;
        var dead = Status(id)?.IsDead == true;
        _deadByLife[id] = (stamp, dead);
        return dead;
    }

    // ARC-WORLD-4635: MoverDead's answers by NPC, emptied by a rebind (another scene's combat facts).
    private readonly Dictionary<string, (SessionNpcLifeStamp Stamp, bool Dead)> _deadByLife = new(StringComparer.Ordinal);

    /// <summary>ARC-WORLD-4635: how often <see cref="MoverDead"/> evaluated an NPC's life (tests).</summary>
    internal int LifeEvaluations { get; private set; }

    public bool Unconscious(string id) => Status(id)?.IsUnconscious ?? false;

    // ARC-DEV-302: the spell and critter flags the spells wrote (the session's) over the critter's data; the hero has no data flags here.
    public bool Stoned(string id) => (_session.QueryObjectFlags(id).Spell(id == Pc ? 0 : unchecked((int)(Fields(id)?.Object.SpellFlags ?? 0))) & StonedSpell) != 0
        && (id == Pc || Fields(id) is not null);

    /// <summary>ARC-AI-1519: critter flag 0x20 (the stun condition, or the flag the data or a spell wrote), without paralysis 0x40, as the sight and hearing checks read it.</summary>
    private bool Stunned(string id) =>
        id == Pc ? (HeroLifeState()?.Conditions.HasFlag(LifeConditions.Stunned) ?? false) || (_session.QueryObjectFlags(Pc).Critter(0) & unchecked((int)StunnedCritter)) != 0 :
        (LifeState(id)?.Conditions.HasFlag(LifeConditions.Stunned) ?? false) || Fields(id)?.Critter is { } critter && (CritterFlagsOf(id, critter.Flags) & StunnedCritter) != 0;

    public bool Paralysed(string id) => (_session.QueryObjectFlags(id).Critter(id == Pc ? 0 : unchecked((int)(Fields(id)?.Critter?.Flags ?? 0))) & ParalysedCritter) != 0
        && (id == Pc || Fields(id)?.Critter is not null);

    // ---- perform's world (IAiPerformWorld) ----

    /// <summary>Active (0x45D790): not dead, unconscious, stunned, paralysed or stoned.</summary>
    public bool Active(string id)
    {
        if (Status(id) is not { } status || status.IsDead || status.IsUnconscious) return false;
        if (id == Pc) return status.IsActive;
        return Build(id) is { } build && !build.Facts.Traits.HasFlag(LifeTraits.Stoned) && !build.Facts.Traits.HasFlag(LifeTraits.Paralyzed)
            && !Stoned(id) && !Paralysed(id) && !(LifeState(id)?.Conditions.HasFlag(LifeConditions.Stunned) ?? false);
    }

    /// <summary>ARC-DEV-302 (GT145): the spell flag entangled (0x1000000) the spells wrote over the critter's data.</summary>
    public bool Entangled(string id) => (_session.QueryObjectFlags(id).Spell(id == Pc ? 0 : unchecked((int)(Fields(id)?.Object.SpellFlags ?? 0))) & EntangledSpell) != 0
        && (id == Pc || Fields(id) is not null);

    /// <summary>What keeps a follower from walking after its leader: it cannot act (<see cref="Active"/>, and the stunned flag), or it is entangled and finds no way. Nothing for one without a life here.
    /// Asked before each step of a follower, so its combat values are read once. The flags are the data's with the session's writes over them; the build's traits are the data's alone and would keep a hold a script took away.</summary>
    public FollowHold FollowHoldOf(string id)
    {
        if (RawBuild(id) is not { } build || _session.QueryLife(build.Target).View is not { } life || Fields(id) is not { } fields) return FollowHold.None;
        var written = _session.QueryObjectFlags(id);
        var spell = (uint)written.Spell(unchecked((int)fields.Object.SpellFlags));
        var critter = (uint)written.Critter(unchecked((int)(fields.Critter?.Flags ?? 0)));
        if (life.Status.IsDead || life.Status.IsUnconscious || life.Record.State.Conditions.HasFlag(LifeConditions.Stunned)
            || (spell & StonedSpell) != 0 || (critter & (StunnedCritter | ParalysedCritter)) != 0) return FollowHold.Held;
        return (spell & EntangledSpell) != 0 ? FollowHold.Entangled : FollowHold.None;
    }

    /// <summary>ARC-WORLD-2144 (0x459040, mask OSF_MIND_CONTROLLED): the controller of a mind-controlled NPC, the parent of the spell run that holds it (see <see cref="SessionSpellCaster.AiMindController"/>); null when the NPC is not mind controlled or no cast host is built.</summary>
    public string? MindController(string npc) => _scene.Spells() is { } spells && Fields(npc)?.Object is { } o
        ? spells.AiMindController(npc, unchecked((int)SpellFlagsOf(npc, o.SpellFlags))) : null;

    private CombatFields? Fields(string id) => id == Pc ? null : _scene.Combat.Fields(id);

    // ARC-SCRIPT-049: an NPC's faction now: a script's set faction (AreaUseScriptHost.FactionProperty), else its fields'.
    private int? Faction(string id) => Fields(id)?.Npc?.Faction is not { } loaded ? null
        : AreaConversationHost.FactionNow(_session, new SessionMapId(_scene.RuntimeMap), id, loaded);

    // ARC-AI-5474 (0x45D290): an NPC's origin now, a dialog action or's (SessionNpcOrigin, 0x45D2D0) over its fields'; the hero has none (0). The record is found by the NPC, so a companion on another map keeps its own.
    private int Origin(string id, CombatNpcFields npc) =>
        AreaConversationHost.OriginNow(_session, new SessionMapId(_scene.RuntimeMap), id, npc.Origin);

    // The NPC's build as the map data gives it: enough for readers of its target, life status and life state (no list applied).
    private SessionCritterCombat? RawBuild(string id) => id == Pc ? null : _scene.Combat.Build(_session, id).Combat is { } raw ? _session.WithNpcSector(raw) : null;

    // ARC-MAGIC-027: the NPC's combat values under its effect list (speed, strength and the rest, resistances), for the readers of its combat values. ARC-AI-5508: a levelled follower's with its saved sheet's skills and level, as the session's own attack reads them.
    private SessionCritterCombat? Build(string id) => RawBuild(id) is { } combat ? _session.Levelled(combat) : null;

    // ARC-SCRIPT-1773: the hero's conditions (stunned, blinded) as the session's life state has them, for the sight and hearing checks with the hero as the observer.
    private LifeState? HeroLifeState() => _session.QueryHeroLife()?.Record.State;

    private LifeState? LifeState(string id) => RawBuild(id) is { } build ? _session.QueryLife(build.Target).View?.Record.State : null;

    private LifeStatus? Status(string id) => id == Pc ? _session.QueryHeroLife()?.Status
        : RawBuild(id) is { } build ? _session.QueryLife(build.Target).View?.Status : null;

    private (SessionCombatant Who, SessionLifeTarget Life)? Life(string id) =>
        RawBuild(id) is { } build && Status(id) is { IsDead: false } ? (SessionCombatant.Critter(id), build.Target) : null;

    private SessionNpcAttackValues? Values(string id)
    {
        if (Build(id) is not { } build || Status(id) is not { } status || LifeState(id) is not { } state) return null;
        try { return build.AttackValues(status, state, _session.Rules.Combat, _scene.Combat.WornItems(_session, id)?.Keys); }
        catch (ArgumentException) { return null; }
    }

    /// <summary>ARC-AI-4169 (ledger DN1, 0x45F550 → 0x4AEB10): whether the NPC may handle portals: slot 16 of its AI parameter row; an NPC whose row is not readable here may. ARC-SCRIPT-2888 adds the polymorph test of the step test's own flag builder (<see cref="Polymorphed"/>), which is not part of that function.</summary>
    [OriginalFunction(0x4AEB10, OriginalFunctionScope.Partial)]
    public bool MayHandlePortals(string npc) => (Row(npc) is not { } row || row.OpensPortals != 0) && !Polymorphed(npc);

    /// <summary>ARC-SCRIPT-2888 (ledger UL3): a walker whose spell flags hold the polymorph bit (OSF_POLYMORPHED of the spell flags, set by the Polymorph spell's ObjFlag component) meets every closed portal as a wall too: the original's step flag 1, no unlock script.</summary>
    public bool Polymorphed(string npc) => Fields(npc) is { } fields && (SpellFlagsOf(npc, fields.Object.SpellFlags) & PolymorphedSpell) != 0;
}
