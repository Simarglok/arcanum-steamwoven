using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.ChangeOfPlace;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Travel;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-DEV-4527 (viewer rules S2f): what the transfer, follower-far and teleport-follow scenarios need: a follower joined where it stands, the bodies of the hero's led map NPCs
/// (<see cref="AreaLedMapNpcBodies"/>), the landing of the world map (<see cref="AreaMapChange.Land"/>), and the teleport mode's pick (<see cref="AreaSpellTeleport.Pick"/>). The viewer calls the same decisions.
/// </summary>
public sealed partial class QuestWorld
{
    private readonly AreaLedMapNpcBodies _ledBodies = new();

    // What the map's own templates and dialog speakers cover; both are fixed for this world, and the frame's check asks for them.
    private string[]? _ledCovered;

    // The viewer's LedMapNpcEntities: the shown map's NPCs without a dialog that the hero leads or has led.
    private IReadOnlySet<string> LedEntities() => _ledBodies.Entities(Session, MapNumber, Map,
        _ledCovered ??= [.. _ownTemplates.Select(t => t.Entity), .. AreaConversationHost.FindSpeakers(Area.Snapshot).Select(s => AreaConversationState.EntityId(s.Row))]);

    private Func<GameSessionOwner, IReadOnlySet<string>>? _ledEntities;

    // The viewer's SyncLedMapNpcCompanions: an NPC of the shown map, with a dialog or without, joined or left the party outside a dialog.
    private bool LedPartyChanged() => _ledBodies.Changed(Session, MapNumber, Map, _ownTemplates, Dialog.Open is not null, _ledEntities ??= _ => LedEntities());

    // The viewer's LedMapNpcTemplates: they are companions with a body of the shown scene. The set they were built for is recorded as looked at.
    private IReadOnlyList<AreaCompanionTemplate> LedTemplates()
    {
        if (_companions is null) return [];
        var entities = LedEntities();
        _ledBodies.Built(Session, MapNumber, entities, _ownTemplates);
        return AreaLedMapNpcBodies.Templates(Session, Area, entities, speaker => _companions.Facts(speaker, out _, Session), line => Note(new("led-npc", "body", line)));
    }

    /// <summary>The group bound over the session as it is now (the viewer binds it when a map is published; a load or a landing leaves the kit unbound until the next change).</summary>
    public void BindFollowers() => BindCompanions();

    /// <summary>What the companions' home directory has read (the led NPCs a read was asked for and the templates it built).</summary>
    public AreaHomeDirectory Homes => _homes;

    /// <summary>The shown map's own speaker of the dialog script <paramref name="dialogScript"/> joins the hero where it stands (the follow smoke's join: <c>ForceJoinParty</c>), and the group is bound again. Returns its entity.</summary>
    public string JoinSpeaker(int dialogScript)
    {
        var speaker = AreaConversationHost.FindSpeakers(Area.Snapshot).First(s => s.ScriptId == dialogScript);
        var entity = AreaConversationState.EntityId(speaker.Row);
        if (Session.ForceJoinParty(Session.Version, entity).Disposition != GameSessionDisposition.Changed) throw new InvalidOperationException("QUEST_COMPANION_JOIN");
        _scriptOf[entity] = dialogScript.ToString();
        CompanionsChanged();
        return entity;
    }

    /// <summary>
    /// The follow smoke's second join (ARC-AI-1695): the nearest living free NPC of the shown map that is no dialog speaker, has follow facts and the scene draws joins the hero; the group is bound with its led body
    /// (script 0). <paramref name="farthest"/>: the farthest instead, so the walk up is a check of its own. Not a pre-made hero's NPC (their heartbeats 1781-1792 kill the unchosen ones) and not one whose stored object is off or not drawn. Returns its entity, or null when the map has none.
    /// </summary>
    public string? JoinLedNpc(string dialogCompanion, bool farthest = false)
    {
        if (LedCandidate(dialogCompanion, farthest) is not { } candidate) return null;
        if (Session.ForceJoinParty(Session.Version, candidate).Disposition != GameSessionDisposition.Changed) throw new InvalidOperationException("QUEST_LED_JOIN");
        CompanionsChanged();
        return candidate;
    }

    /// <summary>The NPC <see cref="JoinLedNpc"/> would take, left as it is: a scenario joins it in its own way (a spell, a script).</summary>
    public string? LedCandidate(string dialogCompanion, bool farthest = false)
    {
        var speakers = AreaConversationHost.FindSpeakers(Area.Snapshot).Select(s => s.Row.Key).ToHashSet();
        var here = HeroCell;
        return Session.QueryMapInventory(new(MapNumber))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && h.Entity != dialogCompanion && Session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (h.Entity, Row: Map.TryGetRow(h.Entity, out var row) ? row : null))
            .Where(c => c.Row is { Type: 16, WorldX: not null, WorldY: not null } row && !speakers.Contains(row.Key)
                && (Combat.Fields(c.Entity)?.Object.Flags & 0x102) == 0 && Area.Plan.Commands.Any(command => command.Identity == row.Key)
                && AreaUseScriptHost.LoadedSlot(row, Arcanum.Scripting.Scr.ScrPoint.Heartbeat)?.Script is not (>= 1781 and <= 1792)
                && _companions?.Facts(new AreaSpeaker(AreaCompanionTemplate.LedMapNpcIndexBase, row, 0, row.WorldX.Value, row.WorldY.Value), out _, Session) is not null)
            .OrderBy(c => (farthest ? -1 : 1) * Math.Max(Math.Abs(c.Row!.WorldX!.Value - here.X), Math.Abs(c.Row.WorldY!.Value - here.Y))).ThenBy(c => c.Entity, StringComparer.Ordinal)
            .Select(c => c.Entity).FirstOrDefault();
    }

    /// <summary>
    /// The hero's landing on the start map (the world map's journey, the teleport mode's pick, the debug teleport), as the viewer's <c>LandWorldMap</c> takes it from the start map shown: the shared
    /// <see cref="AreaMapChange.Land"/>, then the window around the landing loaded over the same session with the hero and the followers stood on that tile; a debug teleport (<paramref name="debugTeleport"/>) names the sector alone, so they stand on the walkable tile nearest its middle. This world is spent.
    /// </summary>
    public QuestWorld Land(TravelLocation landing, bool debugTeleport = false)
    {
        var start = WorldData.StartRuntime;
        if (MapNumber != start) throw new InvalidOperationException("QUEST_LANDING_OFF_THE_START_MAP_NOT_MODELLED");
        var facing = Hero.StandingDirection;
        var landed = AreaMapChange.Land(Session, ChangeOfPlaceCaller.WorldMapLanding, AreaChangeOfPlace.LandingFlags, start, new(checked((int)landing.X), checked((int)landing.Y)), facing, Live,
            _ => { }, _ => { }, run => Note(new("change-of-place", "hero", run.Status.ToString())), (_, _) => ChangeOfPlaceReadiness.Failed);
        if (landed.Status != AreaMapChange.SubmitStatus.Completed) throw new InvalidOperationException("QUEST_LANDING_REFUSED " + landed.Refusal);
        return debugTeleport ? Landed(landed, facing, default, new AreaSectorCoordinate(landing.X >> 6, landing.Y >> 6))
            : Landed(landed, facing, new(checked((int)landing.X), checked((int)landing.Y)), null);
    }

    // A transfer to a place of this map outside the shown window, as the viewer's SubmitBeyondWindow takes it.
    private QuestWorld LandBeyondWindow(AreaMapTransfer transfer)
    {
        var facing = Hero.StandingDirection;
        var landed = AreaMapChange.Land(Session, transfer, facing, Live, _ => { }, run => Note(new("change-of-place", "hero", run.Status.ToString())));
        if (landed.Status != AreaMapChange.SubmitStatus.Completed) throw new InvalidOperationException("QUEST_LANDING_REFUSED " + landed.Refusal);
        return Landed(landed, facing, new(checked((int)transfer.Arrival.X), checked((int)transfer.Arrival.Y)), null);
    }

    private QuestWorld Landed(AreaMapChange.Landed landed, NeighborDirection facing, CellCoord arrival, AreaSectorCoordinate? sector)
    {
        var start = MapNumber;
        var next = Open(_root, Launch.AreaMapName!, arrival, 8, Session, AreaInventoryCarry.Of(Inventory, Session), sector);
        foreach (var (frame, @event) in Log.Events) next.Log.Add(frame, @event);
        next.FrameCount = FrameCount;
        var here = new SessionMapId(next.MapNumber);
        var spawn = next.Chart.ToWorld(next.Chart.Spawn); var cell = new CellCoord(checked((int)spawn.X), checked((int)spawn.Y));
        var placed = AreaMapChange.PlaceArrival(Session, new(start, facing, false, landed.Leaving, landed.Bodyless), null, here, cell);
        if (placed.Disposition == GameSessionDisposition.Rejected) throw new InvalidOperationException("QUEST_ARRIVAL_REFUSED " + placed.Failure);
        next.TakeMarks(here);
        foreach (var notice in AreaMapChange.LandedNotices(Session, landed.Travelled, here, cell)) next.TeleportedNotices.Add(notice);
        next.BindCompanions();
        next.Note(new("landed", "hero", $"{next.HeroCell.X},{next.HeroCell.Y}"));
        return next;
    }

    /// <summary>
    /// A Teleportation cast of the hero on itself (the four components of the run), as the follower smoke casts it, and then the pick of <paramref name="click"/> in the teleport mode the cast opened
    /// (<see cref="AreaSpellTeleport.Pick"/>: the anti-teleport test and the cost). The landing is <see cref="Land"/>. Returns what the cast logged, the pick and the hero's fatigue before and after it.
    /// </summary>
    public (string Log, AreaTeleportPick Pick, int FatigueBefore, int FatigueAfter) CastTeleport(TravelLocation click)
    {
        var caster = AimLive.Caster ?? throw new InvalidOperationException("QUEST_NO_CAST_HOST");
        var host = SpellTeleportHost();
        caster.Teleport = host;
        var hero = caster.RunObject(SessionSpellCaster.Hero) ?? throw new InvalidOperationException("QUEST_NO_HERO");
        var cell = HeroCell; var spot = new SpellLocation(checked((uint)cell.X), checked((uint)cell.Y));
        var log = "";
        var spell = 0;
        for (var component = 0; component < 4; component++)
        {
            var start = caster.Log.Count;
            caster.Apply(new SpellRun(0, 4, SpellRunAction.Begin, hero, hero, spot, hero, spot, null, SpellRunFlags.Active), component, new(hero, spot));
            foreach (var entry in caster.Log.Skip(start).Where(e => e.Kind is SpellCastEventKind.TeleportMap or SpellCastEventKind.Message))
            {
                log += $"{entry.Kind}:{entry.Value}";
                if (entry.Kind == SpellCastEventKind.TeleportMap) spell = entry.Value;
            }
        }
        var before = caster.CurrentFatigue(hero);
        var pick = AreaSpellTeleport.Pick(Session, WorldData, click, spell, host, () => caster.PayTeleportCost(SessionSpellCaster.Hero, spell));
        return (log, pick, before, caster.CurrentFatigue(hero));
    }

    /// <summary>The anti-teleport test over this world's map data (the viewer's <c>NewSpellTeleportHost</c>).</summary>
    public AreaSpellTeleport SpellTeleportHost() => new(() => WorldData, () => MapNumber, id => id == SessionSpellCaster.Hero ? HeroCell : null, Session.Rules.Travel);

    private void TakeMarks(SessionMapId here)
    {
        var (notices, refused) = AreaMapChange.TakeTeleportedMarks(Session, here);
        if (refused is { } failure) Note(new("teleported-marks-refused", here.RuntimeMap.ToString(), failure.ToString()));
        foreach (var notice in notices) { TeleportedNotices.Add(notice); Note(new("teleported", notice.Entity, $"{notice.Cell.X},{notice.Cell.Y}")); }
    }
}
