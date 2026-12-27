using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-SCRIPT-4298: the script hooks of the shown map's NPCs that a fight needs, wired as the viewer wires them (<c>TerrainViewerAi.cs</c>: <c>AiHeartbeat</c>, <c>AiCombatScript</c>, <c>DyingGoesOn</c>,
/// <c>RunDangerHook</c>), each only a call of the use-script host (it decides everything). Thinner than the viewer's: no refusal log, no heartbeat conversation (ARC-SCRIPT-047), no awards, printed lines or
/// creations of a run; listed in docs/workflow/quest-scenarios.md.
/// </summary>
public sealed partial class QuestWorld
{
    private readonly HashSet<string> _heartbeatTalks = new(StringComparer.Ordinal);

    // The viewer's OpenHeartbeatConversation (ARC-SCRIPT-047) after the frame that ran the tick: the shared flow opens the conversation a heartbeat asked for as a scripted start (AreaDialogFlow.OpenHeartbeatConversation).
    private void OpenHeartbeatTalk() => Dialog.Flow.OpenHeartbeatConversation();

    public int MapNumber => Area.Snapshot.RuntimeMap;

    /// <summary>ARC-WORLD-5877: the lookup of a critter or an item by identity for the open map, the viewer's <c>KnownObjects</c>.</summary>
    public IAreaKnownObjects Known => Inventory.Known(Session, MapNumber);

    private Arcanum.Data.Area.AreaObjectRecord? RowOf(string npc) => Known.Critter(npc);

    // ARC-SCRIPT-4323: the four NPC script hooks are the shared AreaScriptHooks (Arcanum.World), the viewer's too; this world's side only notes what a scenario compares.
    private AreaScriptHooks? _scriptHooks;
    private AreaScriptHooks ScriptHooks => _scriptHooks ??= new(new QuestScriptHooksLive(this));
    private bool AiHeartbeat(AiScriptPoint point, string npc) => ScriptHooks.Heartbeat(point, npc);
    private void AiCombatScript(AiScriptPoint point, string npc, string? triggerer) => ScriptHooks.CombatScript(point, npc, triggerer);
    private bool DyingGoesOn(SessionDyingRequest request) => ScriptHooks.DyingGoesOn(request);
    private void RunDangerHook(SessionDangerHook hook) => ScriptHooks.DangerHook(hook);

    /// <summary>ARC-DEV-4751: the trace lines of the shared script hooks since the world opened, one for each script a hook ran.</summary>
    public List<string> HookTraces { get; } = [];

    private sealed class QuestScriptHooksLive(QuestWorld world) : IScriptHooksLive
    {
        public GameSessionOwner? Session => world.Session;
        public int Map => world.MapNumber;
        public AreaUseScriptHost? Use => world.Use;
        public Arcanum.Data.Area.AreaObjectRecord? RowOf(string npc) => world.RowOf(npc);
        public void QueueTalk(AreaScriptedUse ran) { } // the kit holds no use-script conversation

        public void WeaponMissScripts(IReadOnlyList<int> points, ScrObjectRef weapon, ScrObjectRef attacker, ScrObjectRef victim, string label) =>
            world.Flights.RunWeaponPoints(points, weapon, attacker, victim, label);

        public AreaScriptedUse Taken(AreaUseScriptHost host, AreaScriptedUse ran) => ran; // no awards, printed lines or creations in the kit
        public AreaDialogFlow Flow => world.Dialog.Flow;
        public bool ConversationOpen => world.Dialog.ConversationOpen;
        // The viewer's ScriptCodeOfCast (ARC-DEV-261): a door, container, scenery or trap is known to the cast by its row and to the script by its session entity.
        public string CastCode(string castId) => world.ScriptCodeOfCast(castId);
        public void Trace(string? once, string line) => world.HookTraces.Add(line);
        public void Forget(string once) { }

        // ARC-SCRIPT-4294: a run of a watched heartbeat script is an event.
        public void HeartbeatStarting(string npc, int point, int script)
        {
            if (point == ScrPoint.Heartbeat && world._watchedHeartbeats.ContainsKey(script)) world.Note(new("heartbeat-run", script.ToString()));
        }

        public void HeartbeatTalk(string npc, int point, AreaScriptedUse ran, ScrDialogStart talk, bool dropped)
        {
            if (world._heartbeatTalks.Add($"{npc}|{talk.Script}")) world.Note(new("heartbeat-talk", world.ScriptOf(npc), $"{talk.Script}:{talk.Line}"));
        }

        public void HeartbeatStates(string npc, int point, AreaScriptedUse ran) { }
        public void HeartbeatSkipped(string npc, int point, AreaScriptedUse ran) { }
        public void CombatScriptRan(string npc, int point, AreaScriptedUse ran) { }
        public void DyingRan(SessionDyingRequest request, AreaScriptedUse ran, bool stops) => world.Note(new("dying", world.ScriptOf(request.Victim), $"{ran.Run!.Script} {ran.Run.Outcome}"));
        public AreaScriptedUse Awarded(AreaUseScriptHost host, AreaScriptedUse ran) => ran;
        public int? HomeMapOf(string opener) => world.CompanionHomeMap(opener);
        public void UnlockRan(string entity, string opener, AreaScriptedUse ran) { }
        public Func<ScrTeleport, string?>? DoorTeleportRefusal(Arcanum.Data.Area.AreaObjectRecord door, bool hero) => null;
        public void DoorScriptRan(Arcanum.Data.Area.AreaObjectRecord door, ScrObjectRef opener, bool hero, AreaScriptedUse ran, bool stops) =>
            world.Note(new("door-script", AreaUseScriptHost.EntityId(door), $"{ran.Run?.Script} {ran.Outcome}"));
        public void DangerHookRan(SessionDangerHook hook, int point, AreaScriptedUse ran) => world.Note(new("danger-hook", world.ScriptOf(hook.Attachee), $"{point} {ran.Run!.Outcome}"));
    }

    // ARC-DEV-4751: the fight and item hooks and the guard witnesses of ARC-DEV-4746, wired as the viewer wires them (TerrainViewerAi.cs BuildAiScene and AttachAreaDyingScript).
    private AreaAiScene WithScriptHooks(AreaAiScene scene) => scene with
    {
        ItemUseScript = (npc, item, target) => ScriptHooks.NpcItemUse(npc, item, target),
        CatchingThief = (victim, thief) => ScriptHooks.CatchingThief(victim, thief),
        CaughtThief = (thief, victim) => ScriptHooks.CaughtThief(thief, victim),
        WillKos = (npc, candidate) => ScriptHooks.WillKos(npc, candidate),
        GuardCatchingThief = (witness, actor, guarded) => ScriptHooks.GuardCatchingThief(witness, actor, guarded),
        TakingDamage = (victim, attacker) => ScriptHooks.TakingDamageGoesOn(victim, attacker),
        HitScripts = (attacker, victim, hit) => ScriptHooks.HitScripts(attacker, victim, hit),
        ArmourScripts = (attacker, victim, armour) => ScriptHooks.ArmourScripts(attacker, victim, armour),
    };

    private void BindScriptHooks(GameSessionOwner session)
    {
        session.TakingDamageScript = request => request.Map != MapNumber || ScriptHooks.TakingDamageGoesOn(request.Victim, request.Attacker);
        session.DropScript = request => ScriptHooks.ItemDrop(request);
        session.LeaderKillingScript = request => ScriptHooks.LeaderKilling(request);
    }

    private string ScriptCodeOfCast(string castId) =>
        castId == SessionSpellCaster.Hero || _spells?.Map.Row(castId) is not { } row ? castId : ObjectTargetsNow()?.EntityOfKey(row.Key) ?? castId;

    /// <summary>ARC-DEV-4751: every guard-witness ask of the kit since the world opened that found witnesses (<see cref="AreaGuardWitnesses"/>, the viewer's WitnessesOfObjectHit).</summary>
    public List<AreaGuardWitnessAsk> GuardWitnessAsks { get; } = [];

    private void WitnessesOfObjectHit(AreaAiHost? ai, string entity, Arcanum.Data.Area.AreaObjectRecord row, SessionObjectHostSteps steps, string actor)
    {
        if (AreaGuardWitnesses.ObjectHit(ai, entity, row, steps, actor) is { Reports.Count: > 0 } asked)
        {
            GuardWitnessAsks.Add(asked);
            Note(new("guard-witnesses", ScriptOf(actor), $"{entity} {asked.Mode}"));
        }
    }

    // ARC-DEV-4751: a script's writes on a critter are the shared AreaScriptCritterWrites; this world's side shows nothing and only notes a death.
    private AreaScriptCritterWrites? _scriptWrites;

    /// <summary>The script writes on a critter over this world (the viewer's <c>ScriptWrites</c>).</summary>
    public AreaScriptCritterWrites ScriptWrites => _scriptWrites ??= new(new QuestScriptWritesLive(this));

    private bool IsCompanion(string npc) => _bodies?.Group?.Companions.Any(c => c.Entity == npc) == true;

    private sealed class QuestScriptWritesLive(QuestWorld world) : IScriptWritesLive
    {
        public GameSessionOwner? Session => world.Session;
        public int Map => world.MapNumber;
        public SessionCritterCombat? NpcCombat(string npc) => WorldAssembly.ScriptNpcBuild(world.Combat, world.Session, world.MapNumber, npc, world.IsCompanion(npc)).Combat;
        public SessionCritterCombat? FollowerCombat(string id) => world.Combat.Build(world.Session, id).Combat;
        public SessionSpellCaster? Caster => world.CasterNow();
        public string CastIdOf(string victim) =>
            world._spells?.Map is { } map && world.ObjectTargetsNow()?.KeyOfEntity(victim) is { } key && map.IdOf(key) is { } id ? id : victim;
        public IReadOnlyDictionary<Arcanum.Simulation.Equipment.EquipmentSlot, SessionWearItem>? Worn(string id) => id == SessionSpellCaster.Hero
            ? world.Combat.HeroWornNow(world.Session, world._premade?.KitDurability)
            : WorldAssembly.ScriptNpcWorn(world.Combat, world.Session, world.MapNumber, id, world.IsCompanion(id));
        public AreaAiHost? Ai => world._ai;
        public void Died(string id, Arcanum.Simulation.Combat.DeathAnimation death) => world.Note(new("script-died", world.ScriptOf(id), death.ToString()));
        public void DamageLogged() { }
        public void HeroDown(GameSessionOwner session) => world.Note(new("hero-down", "-"));
        public void LifeChanged() { }
        public void BodiesChanged() { }
        public void SyncCreated(GameSessionOwner session) => world.SyncCreatedCritters();
        public void Trace(string line) { }
    }

    // The portal's unlock script and a door's use script are the shared hooks too (AreaScriptHooks.Unlock, DoorUseStops); the kit's live side notes the door script as an event.
    private bool? UnlockRefused(string entity, string opener) => ScriptHooks.Unlock(entity, opener);
    private bool DoorUseStops(AreaPortal portal, ScrObjectRef opener) =>
        Area.Snapshot.Objects.FirstOrDefault(o => o.Key == portal.Key) is { } row && ScriptHooks.DoorUseStops(row, opener);
}
