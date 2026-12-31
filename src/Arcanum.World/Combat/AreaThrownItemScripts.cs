using Arcanum.Data.Area;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-MAGIC-042 (technology queue slice T-m1, ledger TI4–TI6): what the shown map's host gives the run of a thrown item's hit or miss script (points 7 and 8): which basic prototypes name critters, who stands around a tile, and what
/// happens to a critter the run made. <see cref="Critter"/> says whether a script's basic prototype number (the prototype file is the number + <see cref="AreaPrototypeItems.PrototypeOffset"/>) names a critter prototype the session can create;
/// without it a transform is refused. <see cref="CrittersNear"/> lists the NPCs of the shown map within <paramref name="reach"/> tiles of a tile on both axes, not destroyed or switched off, the dead included (the vicinity list of the
/// original, ledger TG4; the PC is the run's own); without it the vicinity is empty. <see cref="PcCell"/> is the PC's live cell. <see cref="CritterMade"/> is told each critter the run made at once, so the host adds it to its
/// world before the run's later requests (an attack names it as the attacker); <see cref="Attack"/> raises the attack event of the first entity on the second (the AI host's attack event with no fan-out, 0x4A9650 flags 2) and
/// answers what it did; without it a run with an attack is refused. <see cref="CritterRow"/> (ARC-SCRIPT-3658) answers the record a new critter of a script's basic prototype would have, whose attachments call script ex and change script read
/// before the critter is made; without it a call script ex of the made critter refuses the run. <see cref="CritterTile"/> (ARC-SCRIPT-2975) answers the tile of a listed critter; with it the vicinity list puts the hero and a made critter at their place of the original's sector order, without it they come last. <see cref="SectorEntries"/> (ARC-MAGIC-5646) answers the shown map's record of sector entries, which orders the critters of a sector; without it the hero is before the listed ones.
/// </summary>
public sealed record AreaThrownItemWorld(Func<int, bool>? Critter, Func<CellCoord, int, IReadOnlyList<string>>? CrittersNear, Func<CellCoord?> PcCell, Action<string>? CritterMade = null,
    Func<string, string, string>? Attack = null, Func<int, AreaObjectRecord?>? CritterRow = null, Func<string, CellCoord?>? CritterTile = null, Func<AreaSectorEntries?>? SectorEntries = null)
{
    /// <summary>The creature a run makes of an item, by prototype file numbers (the item's, the one its script names): <see cref="Arcanum.Data.Objects.OwnPrototypes.Made"/>; null: always the one the script names.</summary>
    public Func<int, int, int>? Made { get; init; }
}

/// <summary>What a run of a thrown item's hit or miss script came to: the item has no script at the point (<see cref="NoScript"/>, nothing happened), the host has no script content (<see cref="ContentUnavailable"/>), the dispatcher
/// or the host refused the run (<see cref="Refused"/>, nothing applied: a script outside the admitted set, a request the host cannot take, an effect the host does not keep), or it ran and its requests were applied in order
/// (<see cref="Applied"/>; <see cref="Stopped"/> when one of them failed and the later ones were left, as the original's failed creation stops the action).</summary>
public enum AreaThrownItemOutcome { NoScript, ContentUnavailable, Refused, Applied, Stopped }

/// <summary>One run of a thrown item's script: the outcome, the point, the item, the dispatcher's result and a detail (identifiers and statuses only). <see cref="Critter"/> is the critter the item became, <see cref="Followed"/> whether the
/// run made it follow the PC and <see cref="Attacks"/> the attacks it raised (attacker, victim, what the host answered).</summary>
public sealed record AreaThrownItemRun(AreaThrownItemOutcome Outcome, int Point, string Item, ScrRunResult? Run, string Detail)
{
    /// <summary>ARC-SCRIPT-3587: what the use host made of the run's effects (its printed lines and teleport are the viewer's); null for a run that did not reach it.</summary>
    public AreaScriptedUse? Effects { get; init; }
    public string? Critter { get; init; }
    public bool Followed { get; init; }
    public IReadOnlyList<(string Attacker, string Victim, string Detail)> Attacks { get; init; } = [];
}

/// <summary>
/// ARC-MAGIC-042 (T-m1, TI4–TI6): the run of the hit (7) or miss (8) script of the hero's thrown item at its landing. The original runs the weapon's point 7 on a hit and 8 on a miss with the weapon as the attachee, the attacker as
/// the triggerer and the target as the extra object, whatever the weapon's type (0x4B3770, and the range end 0x4B2870 for a flight that ended short); a thrown item lies on the landing tile before it runs. Installed items reach it two ways (ledger TZ17, ARC-SCRIPT-3697): the six creature items (flag 0x20, prototypes 15086, 15112, 15136, 15153, 15192 and 15232), whose scripts transform the item into a critter of a basic prototype (action 40), make it follow the PC with the follow check skipped (21), or, for
/// 29017, attack everyone in the vicinity (36); and 24 more scripts on weapons, which a thrown weapon runs too (ARC-SCRIPT-2835, ledger TZ108: the set admits their commands and the census baseline holds no row). The census counts both under this set (<c>ScriptContextCensus</c>).
/// <para>The set is <see cref="Admission"/>. ARC-SCRIPT-3587 (slice 2i of epic #3523): the run's effects are checked and applied by the shown map's use host as a use run's (<see cref="AreaUseScriptHost.ApplyThrownRun"/>, the shared <see cref="ScrEffectApplier"/>),
/// so no effect family the use host applies is refused here. This host keeps only what a thrown item alone needs: the transform of the attachee (<see cref="ScrObjectStateChange.Transform"/>). ARC-SCRIPT-3657 (ledger TZ2, TZ7–TZ9): the later actions of the
/// run name the made critter (<see cref="IScrHost.RebindsTransformedAttachee"/>), also in the vicinity around it, which holds it. Its object-state requests are checked and applied one by one in action order, once it exists
/// (one the use host cannot apply is left out and the run is <see cref="AreaThrownItemOutcome.Stopped"/>); its other effects (sounds, eye candy, floated and printed lines and the like) are checked and applied together after the run's own
/// (<see cref="AreaUseScriptHost.ApplyThrownTail"/>). A transform after the item destroyed itself still makes the critter where the item landed. A transform of any other object or a second one refuses the run, as does a transform of an item with a destroy
/// script, and a follow of the made critter by anyone but the PC or a critter near the landing tile (ARC-SCRIPT-1842). The run is checked before anything applies except the made critter's requests; what fails after (the session refuses the transform or the
/// follow, for example when its party records are full) stops the run with <see cref="AreaThrownItemOutcome.Stopped"/> and what was applied stays. ARC-SCRIPT-3646: the item's own local flags and counters are written back unless the run destroyed or transformed it (ledger TZ1), and the item may destroy itself when it has no destroy script (TZ4).</para>
/// <para>ARC-SCRIPT-4373 (ledger IAT20): the run is an immediate run of the use host (<see cref="AreaUseScriptHost.BeginThrownRun"/>): the effect groups before the run's transform apply at their line, in action order; the transform and every later line stay collected and go on as above. A run refused after lines applied is <see cref="AreaThrownItemOutcome.Stopped"/>.</para>
/// <para>ARC-SCRIPT-3658 (ledger TZ11–TZ16): the run calls scripts (7), runs another slot (81) and changes one (99). Slots of the item at other points are kept as its own write-back is (<see cref="AreaUseScriptHost.ApplyThrownRun"/>), slots of the made
/// critter, read from its prototype before it exists (<see cref="AreaThrownItemWorld.CritterRow"/>), are kept once it is made; a destroy script the run writes on the item counts as one it has (#3659). Not built: the item's dialog (#3670).</para>
/// <para>Limits: the old art's rotation is not carried (<see cref="GameSessionOwner.TransformPlacedItem"/>); only a critter prototype is made (the original makes any basic prototype); only
/// the hero's throw lands here; the created critter's own scripts (points 9, 19 and 26) are not run; a follower made this way has no companion body: it is in the party (led by the PC) but the AI host does not walk it after the hero. Caller-serialized; no Godot.</para>
/// </summary>
public sealed class AreaThrownItemScripts
{
    /// <summary>The NPCs of the shown map that stand within <paramref name="reach"/> tiles of <paramref name="tile"/> on both axes, as the AI host places them (the map NPCs, the created critters and the followers):
    /// the <see cref="AreaThrownItemWorld.CrittersNear"/> of the viewer and the quest kit.</summary>
    public static IReadOnlyList<string> CrittersNear(AreaAiHost? ai, CellCoord tile, int reach)
    {
        if (ai is null) return [];
        var near = new List<string>();
        foreach (var entity in ai.Scene.Npcs.Select(npc => npc.Entity).Concat(ai.Scene.Shared.Followers?.Npcs.Select(npc => npc.Entity) ?? []).Distinct(StringComparer.Ordinal))
            if (ai.Tile(entity) is { } at && Math.Abs((long)at.X - tile.X) <= reach && Math.Abs((long)at.Y - tile.Y) <= reach) near.Add(entity);
        return near;
    }

    /// <summary>The commands a thrown item's script may use: <see cref="ScrAdmissionSet.S1"/> (control flow, the returns, local flags and counters, arithmetic, global flags and story state), transform (40), force follow (21) and
    /// attack (36), the readings of the combat hit and miss scripts of the weapons (ARC-SCRIPT-2835: get stat, is named, is undead, is animal, get object type, assign object, random, loop for, distance between, remove this script, is dead and magick/tech adjustment and its cancel chance, answered by the shown map's use host), call script (7), call script ex (81) and change script (99) (ARC-SCRIPT-3658, ledger TZ11–TZ15; a called script runs under this set too), the actions whose effects the use host applies (<see cref="ScrEffectApplier.HostEffectActions"/>), the single-object focus kinds and everyone or anyone in the vicinity.</summary>
    public static ScrAdmissionSet Admission { get; } = new("S33-thrown-item", ScrAdmissionSet.S1.Conditions.Concat([ScrCatalogue.Condition.IsNamed, ScrCatalogue.Condition.IsUndead, ScrCatalogue.Condition.IsAnimal, ScrCatalogue.Condition.IsDead, ScrCatalogue.Condition.IsInCombat, ScrCatalogue.Condition.InfluencedBySpell, ScrCatalogue.Condition.FollowingPc]),
        ScrAdmissionSet.S1.Actions.Concat([ScrCatalogue.Action.GetStat, ScrCatalogue.Action.GetObjectType, ScrCatalogue.Action.AssignObject, ScrCatalogue.Action.Random, ScrCatalogue.Action.LoopFor, ScrCatalogue.Action.LoopEnd, ScrCatalogue.Action.LoopBreak, ScrCatalogue.Action.MagickTechAdjustment, ScrCatalogue.Action.GetMagickTechAdjustment, ScrCatalogue.Action.DistanceBetween, ScrCatalogue.Action.RemoveThisScript, ScrCatalogue.Action.CallScriptIn, ScrCatalogue.Action.AddEffect, ScrCatalogue.Action.AdjustStat]).Append(ScrCatalogue.Action.TransformObject).Append(ScrCatalogue.Action.CallScript).Append(ScrCatalogue.Action.CallScriptEx).Append(ScrCatalogue.Action.ChangeScript).Union(ScrEffectApplier.HostEffectActions), ScrAdmissionSet.S1.ValueKinds,
        [ScrFocusKind.Triggerer, ScrFocusKind.Attachee, ScrFocusKind.ExtraObject, ScrFocusKind.Player, ScrFocusKind.EveryoneInVicinity, ScrFocusKind.AnyoneInVicinity, ScrFocusKind.CurrentLoopedObject, ScrFocusKind.EveryoneInGroup], counterIndexWraps: true);

    private readonly GameSessionOwner _session;
    private readonly AreaItemScriptHost _items;
    private readonly AreaThrownItemWorld _world;
    private readonly int _shownMap;
    private readonly AreaUseScriptHost _effects;

    /// <param name="effects">The shown map's use host, which checks and applies the run's effects and answers the open, sector and generator questions.</param>
    /// <param name="items">The item script host of the shown map's inventory (the attachments of map items and the game's scripts); the session's own slots (made items) are asked first.</param>
    /// <param name="shownMap">The shown map's runtime number: the map of the PC and the NPCs of a run.</param>
    public AreaThrownItemScripts(GameSessionOwner session, AreaItemScriptHost items, AreaThrownItemWorld world, AreaUseScriptHost effects)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _world = world ?? throw new ArgumentNullException(nameof(world));
        _effects = effects ?? throw new ArgumentNullException(nameof(effects));
        _shownMap = effects.ShownMap;
    }

    /// <summary>The attachment of <paramref name="item"/> at <paramref name="point"/>, as a run reads it: the session's kept or prototype slot (a made item), else the loaded one of a map item under the session's map changes (ARC-SCRIPT-3646); null without a script there.</summary>
    public ScrSlot? Slot(string item, int point)
    {
        if (_session.QueryItemScriptSlot(item, point) is { } kept) return new(kept.Script, kept.LocalFlags, kept.Counters);
        return _session.QueryPlacedItems().FirstOrDefault(placed => placed.Entity == item) is { } p && RefOf(p) is var of && _items.Slot(of, point) is { } loaded ? _effects.LyingItemSlot(of, point, loaded) : null;
    }

    private static ScrObjectRef RefOf(SessionPlacedItem placed) => new((placed.Origin ?? placed.Map).RuntimeMap, placed.Entity);

    /// <summary>
    /// Runs the script of <paramref name="item"/> at <paramref name="point"/> (<see cref="ScrPoint.Hit"/> or <see cref="ScrPoint.Miss"/>) for a throw of the hero that landed it on <paramref name="tile"/> (the item lies there, in the session's
    /// placed items), with <paramref name="target"/> as the extra object (null for a flight that ended short) and applies it. NoScript (nothing asked of the host) for an item with no script there.
    /// </summary>
    public AreaThrownItemRun Run(int point, string item, CellCoord tile, string? target = null)
    {
        using var _host = ScrRefusalRecord.ForHost("thrown-item");
        var ran = RunCore(point, item, tile, target);
        // ARC-SCRIPT-3555: a refusal of the host's own (the dispatcher records the failed lines itself, the use host the effects it refuses).
        if (ran.Outcome is AreaThrownItemOutcome.Refused or AreaThrownItemOutcome.ContentUnavailable && ran.Effects is null)
            ScrRefusalRecord.Shared.RejectEffects(ran.Run?.Script ?? 0, point, ScrRefusalRecord.CurrentHost, ran.Detail);
        return ran;
    }

    private AreaThrownItemRun RunCore(int point, string item, CellCoord tile, string? target)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (point is not (ScrPoint.Hit or ScrPoint.Miss)) throw new ArgumentOutOfRangeException(nameof(point));
        if (Slot(item, point) is not { Script: not 0 }) return new(AreaThrownItemOutcome.NoScript, point, item, null, "no script");
        if (_session.QueryPlacedItems().FirstOrDefault(placed => placed.Entity == item) is not { } placed)
            return new(AreaThrownItemOutcome.Refused, point, item, null, "the item does not lie on the ground");
        var itemRef = RefOf(placed);
        var host = new Host(this, itemRef, tile);
        if (!host.ContentReady) return new(AreaThrownItemOutcome.ContentUnavailable, point, item, null, "no script content");
        // ARC-SCRIPT-4373 (ledger IAT20): the run is an immediate run of the use host; the item's own slot is read before any line applies.
        var loaded = _items.Slot(itemRef, point);
        using var immediate = _effects.BeginThrownRun(itemRef, tile, at => _items.Slot(itemRef, at), () => Slot(item, ScrPoint.Destroy) is { Script: > 0 }, _session.Rules.Scripts, Admission);
        // A refusal after lines applied at their line keeps them (IAD4): the run is Stopped, not Refused (nothing applied).
        AreaThrownItemOutcome Refusal() => immediate.Scope.Applied ? AreaThrownItemOutcome.Stopped : AreaThrownItemOutcome.Refused;
        ScrRunResult run;
        try
        {
            run = ScrDispatcher.RunObject(new(point, itemRef, new ScrObjectRef(_shownMap, AreaScriptHost.PcCode), target is null ? null : new ScrObjectRef(_shownMap, target)), host, immediate.Options);
        }
        catch (InvalidOperationException ex) { return new(Refusal(), point, item, null, "the host could not answer: " + ex.Message); }
        if (run.Stop == ScrStop.NoScript) return new(AreaThrownItemOutcome.NoScript, point, item, run, "no script");
        if (run.Stop is ScrStop.UnreadableScript or ScrStop.MissingScript)
            return new(Refusal(), point, item, run, $"script {run.Script} {run.Stop}");
        return Apply(point, item, itemRef, run, tile, immediate, loaded, placed);
    }

    private AreaThrownItemRun Apply(int point, string item, ScrObjectRef itemRef, ScrRunResult run, CellCoord tile, AreaUseScriptHost.ThrownImmediate immediate, ScrSlot? loaded, SessionPlacedItem placed)
    {
        // The prototype file a transform makes: the script's number, or our own creature in its place.
        int Made(int number) => _world.Made?.Invoke(placed.Kind.Prototype, number + AreaPrototypeItems.PrototypeOffset) ?? number + AreaPrototypeItems.PrototypeOffset;
        AreaThrownItemRun Refused(string why) => new(immediate.Scope.Applied ? AreaThrownItemOutcome.Stopped : AreaThrownItemOutcome.Refused, point, item, run, $"script {run.Script}: {why}");
        // The requests of this host: the transform of the attachee into a critter prototype, then every object-state request that names the made critter (the interpreter's placeholder). The rest are the use host's.
        var placeholder = ScrTransformedObject.Placeholder(itemRef.Map, 1);
        var own = new HashSet<ScrObjectStateRequest>();
        var transformed = false;
        // ARC-SCRIPT-3658: also a destroy script the run's own change script or call script ex writes on the item counts, so a later destroy or transform does not skip it.
        var destroyScript = Slot(item, ScrPoint.Destroy) is { Script: > 0 } || run.Effects.SlotWrites.Any(w => w.Attachee == itemRef && w.Point == ScrPoint.Destroy && w.Slot.Script > 0);
        foreach (var request in run.Effects.ObjectStates)
        {
            if (request.Change == ScrObjectStateChange.Transform)
            {
                // Only here: the use host has no transform. A second one names the made critter, not the item.
                if (transformed || request.Object != itemRef) return Refused("a transform of any other object, or a second one, is not modelled");
                // TZ2: the original runs the old object's destroy point first and keeps the item on its refusal (0x43CCA0); a lying item's destroy point is not run here (#3659).
                if (destroyScript) return Refused("the transform runs the item's destroy script, which is not modelled");
                if (_world.Critter is not { } critter || !critter(Made(request.Value) - AreaPrototypeItems.PrototypeOffset)) return Refused($"prototype {request.Value} is no critter prototype the session can create");
                transformed = true;
            }
            else if (request.Object != placeholder && request.Other != placeholder) continue;
            else if (request.Change == ScrObjectStateChange.MakeFollow && request.Object == placeholder)
            {
                // ARC-SCRIPT-1842 (#1322): the leader is the PC or a critter the world names around the landing tile (the original's join 0x45DE90 does not test the leader; an object that is no critter would be a leader no host
                // describes, as in the use host's make follow).
                if (request.Other is not { } leader || leader.Code != AreaScriptHost.PcCode && (leader.Map != _shownMap || _world.CrittersNear?.Invoke(tile, ScrWorld.VicinityReach).Contains(leader.Code) != true))
                    return Refused("a follow of anyone but the PC or a critter near the landing tile is not modelled");
            }
            else if (request.Change == ScrObjectStateChange.Attack && request.Other == placeholder && request.Object != placeholder && _world.Attack is null) return Refused("no attack host");
            own.Add(request);
        }
        // The effects of other families that name the made critter wait until it is made.
        var (others, named) = run.Effects.SplitByName(placeholder);
        var (rest, madeSlots) = others.TakeSlotWrites(placeholder);
        // Without the prototype's record the made critter's slot was not read, and a write would clear its flags and counters (TZ11 keeps them).
        if (madeSlots.Count > 0 && _world.CritterRow is null) return Refused("a slot of the made critter is not modelled without its prototype's record");
        string? made = null; var followed = false; var attacks = new List<(string, string, string)>(); string? stopped = null; var leftOut = new List<string>(); string? tailRefused = null;
        ScrObjectRef Bound(ScrObjectRef obj) => obj == placeholder ? new(_shownMap, made!) : obj;
        bool ApplyOwn(ScrObjectStateRequest request)
        {
            if (request.Change == ScrObjectStateChange.Transform)
            {
                var prototype = Made(request.Value);
                var share = _session.IsItemDestroyed(item) ? 100 : _effects.ItemShare(placed);
                SessionCreatedObject? created; string failure;
                // ARC-SCRIPT-3657 (ledger TZ7, 0x447220 case 0x28 tests no destroyed flag): an item that destroyed itself earlier in the run still becomes the critter where it landed; the second destroy does nothing.
                if (_session.IsItemDestroyed(item))
                {
                    var result = _session.CreateObject(_session.Version, SessionCreatedKind.Critter, prototype, placed.Map, tile);
                    (created, failure) = (result.Object, $"{result.Disposition} {result.Failure}");
                }
                else
                {
                    var result = _session.TransformPlacedItem(_session.Version, item, prototype);
                    (created, failure) = (result.Critter, $"{result.Disposition} {result.Failure}");
                }
                if (created is null) { stopped = $"the transform did not happen ({failure})"; return false; }
                made = created.Entity;
                _world.CritterMade?.Invoke(made);
                if (!_effects.CarryItemShare(made, share)) leftOut.Add($"the item's {share} % of hit points could not be carried to the made critter");
                // ARC-SCRIPT-3658 (TZ13): the slots call script ex and change script wrote on the made critter are kept at once, as the original writes them before its later actions.
                foreach (var write in madeSlots)
                    if (!_effects.WriteObjectSlot(write with { Attachee = new ScrObjectRef(_shownMap, made) })) leftOut.Add($"the point {write.Point} slot of the made critter could not be kept (a point the host does not keep, no element there, or the session refused)");
                return true;
            }
            var bound = request with { Object = Bound(request.Object), Other = request.Other is { } other ? Bound(other) : null };
            if (request.Change == ScrObjectStateChange.MakeFollow && request.Object == placeholder)
            {
                var joined = _session.ForceJoinLeader(_session.Version, made!, request.Other!.Value.Code);
                if (joined.Disposition == GameSessionDisposition.Rejected) { stopped = $"the follow was refused ({joined.Failure})"; return false; }
                followed = true;
                return true;
            }
            // TZ8 (0x4A9650): an attack of an object on itself does nothing (a vicinity loop after the transform holds the made critter).
            if (request.Change == ScrObjectStateChange.Attack && request.Object == placeholder && request.Other == placeholder) return true;
            if (request.Change == ScrObjectStateChange.Attack && request.Other == placeholder)
            {
                attacks.Add((made!, bound.Object.Code, _world.Attack!(made!, bound.Object.Code)));
                return true;
            }
            // ARC-SCRIPT-3657 (TZ2): any other request on the made critter is the use host's, checked now that the critter exists.
            var (ok, why) = _effects.ApplyMadeRequest(bound);
            if (why is not null) leftOut.Add(why);
            if (!ok) stopped = $"the session refused {request.Change} of the made critter";
            return ok;
        }
        var (used, started) = _effects.ApplyThrownRun(run.WithEffects(rest), itemRef, tile, own, ApplyOwn, loaded, point => _items.Slot(itemRef, point), destroyScript, immediate);
        var applied = used.Outcome is AreaScriptedUseOutcome.NoTeleport or AreaScriptedUseOutcome.Teleport;
        if (applied && made is not null && !named.IsEmpty)
        {
            var madeRef = new ScrObjectRef(_shownMap, made);
            var tail = _effects.ApplyThrownTail(run.WithEffects(named.Rebind(placeholder, madeRef)), madeRef);
            if (tail.Outcome is AreaScriptedUseOutcome.NoTeleport or AreaScriptedUseOutcome.Teleport)
                used = used with { Lines = [.. used.Lines, .. tail.Lines], Printed = [.. used.Printed, .. tail.Printed], NpcTeleports = [.. used.NpcTeleports, .. tail.NpcTeleports] };
            else tailRefused = tail.Detail;   // the use host noted this refusal itself
        }
        // A request left out on the made critter is noted for the run-time record.
        foreach (var why in leftOut) ScrRefusalRecord.Shared.RejectEffects(run.Script ?? 0, point, ScrRefusalRecord.CurrentHost, why);
        if (tailRefused is not null) leftOut.Add(tailRefused);
        var outcome = applied && leftOut.Count == 0 ? AreaThrownItemOutcome.Applied : applied || started ? AreaThrownItemOutcome.Stopped
            : used.Outcome == AreaScriptedUseOutcome.ContentUnavailable ? AreaThrownItemOutcome.ContentUnavailable : AreaThrownItemOutcome.Refused;
        var detail = outcome == AreaThrownItemOutcome.Applied ? $"script {run.Script} {run.Outcome}: critter {made ?? "none"}, followed={followed}, attacks={attacks.Count}"
            : stopped is not null ? $"script {run.Script}: {stopped}" : leftOut.Count > 0 ? $"script {run.Script}: {string.Join("; ", leftOut)}" : used.Detail;
        return new(outcome, point, item, run, detail) { Critter = made, Followed = followed, Attacks = attacks, Effects = used };
    }

    // The run's world: the item's own attachment and the game's scripts (the item script host), the PC and the shown map's NPCs around the landing tile.
    private sealed class Host(AreaThrownItemScripts owner, ScrObjectRef item, CellCoord tile) : IScrHost, IScrWorldQueries, IScrWorldObjectQueries,
        IScrStatQueries, IScrItemQueries, IScrObjectQueries, IScrCritterQueries, IScrCritterStateQueries, IScrMagickTechQueries, IScrObjectStateQueries, IScrSpellQueries, IScrGroupQueries, IScrStatAdjustQueries
    {
        // ARC-SCRIPT-2835: the reading commands of the weapons' hit and miss scripts are answered as the use host answers them (a thrown run is a use run of it, ARC-SCRIPT-3587).
        private AreaUseScriptHost Use => owner._effects;
        public int? EffectiveStat(ScrObjectRef obj, int stat) => Use.EffectiveStat(obj, stat);
        public bool IsDumbByBackground(ScrObjectRef obj) => Use.IsDumbByBackground(obj);
        public bool? IsIdentified(ScrObjectRef obj) => Use.IsIdentified(obj);
        public int? PowerRatio(ScrObjectRef it, ScrObjectRef holder) => Use.PowerRatio(it, holder);
        public bool ItemsBeingRewielded() => Use.ItemsBeingRewielded();
        public int QuestState(ScrObjectRef obj, int quest) => Use.QuestState(obj, quest);
        public bool HoldsItemNamed(ScrObjectRef obj, int name) => Use.HoldsItemNamed(obj, name);
        public int NameOf(ScrObjectRef obj) => Use.NameOf(obj);
        public bool IsMindControlled(ScrObjectRef obj) => Use.IsMindControlled(obj);
        public int? WieldedItemName(ScrObjectRef obj, int location) => Use.WieldedItemName(obj, location);
        public bool HasReputation(ScrObjectRef obj, int reputation) => Use.HasReputation(obj, reputation);
        public int? ObjectType(ScrObjectRef obj) => Use.ObjectType(obj);
        public int? MagickCancelPercent(ScrObjectRef it, ScrObjectRef attacker, ScrObjectRef target) => Use.MagickCancelPercent(it, attacker, target);
        public bool? IsDead(ScrObjectRef obj) => Use.IsDead(obj);
        public bool? IsSwitchedOff(ScrObjectRef obj) => Use.IsSwitchedOff(obj);
        public int? SpellFlags(ScrObjectRef obj) => Use.SpellFlags(obj);
        public bool? IsInfluencedBy(ScrObjectRef obj, int spell) => Use.IsInfluencedBy(obj, spell);
        public bool? KnowsSpell(ScrObjectRef obj, int spell) => Use.KnowsSpell(obj, spell);
        public int? MasteredCollege(ScrObjectRef obj) => Use.MasteredCollege(obj);
        public IReadOnlyList<ScrObjectRef> FollowersOf(ScrObjectRef leader) => Use.FollowersOf(leader);
        public bool CanAdjustStat(ScrObjectRef obj, int stat) => Use.CanAdjustStat(obj, stat);
        public bool? IsAnimal(ScrObjectRef obj) => Use.IsAnimal(obj);
        public bool? IsInCombat(ScrObjectRef obj) => Use.IsInCombat(obj);
        public bool? MetPcBefore(ScrObjectRef npc, ScrObjectRef pc) => Use.MetPcBefore(npc, pc);
        public bool? IsInvisible(ScrObjectRef obj) => Use.IsInvisible(obj);
        public bool? IsSurrendered(ScrObjectRef obj) => Use.IsSurrendered(obj);
        public bool? IsInDialog(ScrObjectRef obj) => Use.IsInDialog(obj);
        public bool? CanSee(ScrObjectRef observer, ScrObjectRef target) => Use.CanSee(observer, target);
        public bool? CanHear(ScrObjectRef listener, ScrObjectRef source) => Use.CanHear(listener, source);
        public bool? IsInvulnerable(ScrObjectRef obj) => Use.IsInvulnerable(obj);
        public bool? IsUndead(ScrObjectRef obj) => Use.IsUndead(obj);
        public bool? IsProwling(ScrObjectRef obj) => Use.IsProwling(obj);
        public bool? HasBadAssociates(ScrObjectRef obj) => Use.HasBadAssociates(obj);
        public bool? IsMonsterOfType(ScrObjectRef obj, int type) => Use.IsMonsterOfType(obj, type);

        // ARC-SCRIPT-3587: the open, sector and generator questions of the toggles are the shown map's use host's.
        private IScrWorldObjectQueries Shown => owner._effects;
        public bool? IsOpen(ScrObjectRef obj) => Shown.IsOpen(obj);
        public bool? CanOpen(ScrObjectRef obj) => Shown.CanOpen(obj);
        public bool SectorBlocked(int x, int y) => Shown.SectorBlocked(x, y);
        public bool GeneratorBlocked(int slot) => Shown.GeneratorBlocked(slot);

        internal bool ContentReady => owner._items.HasContent;

        // ARC-SCRIPT-3658: call script ex and change script read the slot of any object: the item's here, any other as the use host reads it.
        public ScrSlot? Slot(ScrObjectRef attachee, int point) => attachee == item ? owner.Slot(item.Code, point) : owner._effects.Slot(attachee, point);
        public bool AnswersTransformedSlots => owner._world.CritterRow is not null;
        public ScrSlot? TransformedSlot(int basicPrototype, int point) => owner._world.CritterRow?.Invoke(basicPrototype) is { } row ? AreaUseScriptHost.LoadedSlot(row, point) : null;
        public ScrScriptLookup Script(int number) => owner._items.Script(number);
        public bool GlobalFlag(int index) => owner._items.GlobalFlag(index);
        public int StoryState() => owner._session.QueryStoryState();
        // ARC-SCRIPT-3657 (TZ2): the later actions of a run name the critter its transform makes, which stands on the landing tile.
        public bool RebindsTransformedAttachee => true;
        public bool AnswersTransformedVicinity => true;

        public bool IsMonsterGenerator(ScrObjectRef attachee) => !ScrTransformedObject.Is(attachee) && owner._effects.IsMonsterGenerator(attachee);
        public ScrDialogState DialogState(ScrObjectRef attachee) => ScrTransformedObject.Is(attachee) ? ScrDialogState.Normal : owner._effects.DialogState(attachee);
        public ScrTrapCheck CheckTrapBeforeUse(ScrObjectRef triggerer, ScrObjectRef attachee) => ScrTrapCheck.NoTrap;
        public bool IsTrapObject(ScrObjectRef attachee) => !ScrTransformedObject.Is(attachee) && owner._effects.IsTrapObject(attachee);
        public ScrObjectRef? Player() => new ScrObjectRef(owner._shownMap, AreaScriptHost.PcCode);
        public bool IsPc(ScrObjectRef critter) => critter.Code == AreaScriptHost.PcCode;
        // ARC-SCRIPT-1842 (0x45DE00): the session's leader, the PC or an NPC leader named on the critter's map.
        public ScrObjectRef? Leader(ScrObjectRef critter) => IsPc(critter) ? null : owner._session.QueryLeader(critter.Code) switch
        {
            null => null,
            AreaScriptHost.PcCode => Player(),
            var leader => new ScrObjectRef(critter.Map, leader),
        };
        public bool SameObject(ScrObjectRef a, ScrObjectRef b) => AreaScriptHost.SameCritter(a, b);
        public bool IsJilted(ScrObjectRef critter) => !IsPc(critter) && owner._session.QueryCompanion(critter.Code).Jilted;

        public IReadOnlyList<ScrObjectRef> SceneryInVicinity(ScrObjectRef centre) => [];

        /// <summary>TG4: the shown map's PCs and NPCs within <see cref="ScrWorld.VicinityReach"/> tiles of the item's tile, in the original's order as far as it is read (ARC-SCRIPT-2975, ledger VL2-VL4, VL6): sector rows from the low y, sectors from the low x, newest first inside a sector; by the record of sector entries (ARC-MAGIC-5646, VL10), the AI host's list order between equal entries, a critter the transform made before all of them.</summary>
        public IReadOnlyList<ScrObjectRef> CrittersInVicinity(ScrObjectRef centre)
        {
            if (centre != item && !ScrTransformedObject.Is(centre) || owner._world.CrittersNear is not { } near) return [];
            var tileOf = owner._world.CritterTile;
            var entries = owner._world.SectorEntries?.Invoke();
            var found = new List<(ScrObjectRef Ref, CellCoord? Cell, int Rank, long Entered, int Index)>();
            var index = 0;
            foreach (var entity in near(tile, ScrWorld.VicinityReach)) found.Add((new ScrObjectRef(owner._shownMap, entity), tileOf?.Invoke(entity), 2, entries?.Of(entity) ?? 0, index++));
            // ARC-SCRIPT-3657 (TZ8): around the critter the transform made, the list holds that critter too (0x44B4E0 leaves the centre in).
            if (ScrTransformedObject.Is(centre)) found.Add((centre, tile, 0, long.MaxValue, 0));
            if (owner._world.PcCell() is { } pc && Math.Abs((long)pc.X - tile.X) <= ScrWorld.VicinityReach && Math.Abs((long)pc.Y - tile.Y) <= ScrWorld.VicinityReach)
                found.Add((new ScrObjectRef(owner._shownMap, AreaScriptHost.PcCode), pc, 1, entries?.Of(null) ?? 1, 0));
            // Without the tiles of the listed critters the host cannot place the others: its own list order, then the made critter and the hero.
            if (found.Any(f => f.Cell is null)) return found.OrderBy(f => f.Rank switch { 2 => 0, 0 => 1, _ => 2 }).ThenBy(f => f.Index).Select(f => f.Ref).ToList();
            return found.OrderBy(f => (long)f.Cell!.Value.Y >> 6).ThenBy(f => (long)f.Cell!.Value.X >> 6).ThenByDescending(f => f.Entered).ThenByDescending(f => f.Index).Select(f => f.Ref).ToList();
        }

        public int Random(int low, int high) => owner._session.Roll("script.random", low, high).Roll?.Value ?? throw new InvalidOperationException("AREA_THROWN_ITEM_RANDOM_REFUSED");

        public (long X, long Y)? Location(ScrObjectRef obj) => obj == item || ScrTransformedObject.Is(obj) ? (tile.X, tile.Y) : IsPc(obj) && owner._world.PcCell() is { } pc ? (pc.X, pc.Y) : owner._effects.Location(obj);   // ARC-SCRIPT-2835: any other object (the target, a critter of the vicinity loop) is placed as the use host places it
    }
}
