using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Objects;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-DEV-4552 (viewer rules slice S3 remainder (e)): the kit's hero throws. The request, the goal 37 and its nodes are the hero runs host's; the throw, the flight, the strike and the thrown item's script are
/// <see cref="AreaProjectileFlights"/>'s and <see cref="AreaThrownItemScripts"/>', the viewer's own. The throw's swing has a fixed length (the viewer's comes from the throw art), and the status line, sounds,
/// floaters and drawing are not hosted.
/// </summary>
public sealed partial class QuestWorld
{
    private const int ThrowSwingMs = 500;

    /// <summary>What the session made of each hero throw since the world opened.</summary>
    public List<AreaHeroThrowOutcome> HeroThrows { get; } = [];

    /// <summary>The runs of thrown items' scripts since the world opened.</summary>
    public List<AreaThrownItemRun> ThrownItemRuns { get; } = [];

    /// <summary>The location notifications queued for critters a thrown item's script made (ARC-DEV-402, TG9).</summary>
    public List<(string Entity, CellCoord Cell)> CreationNotices { get; } = [];

    /// <summary>The group is bound again over the session's placements (the viewer's <c>BindAreaCompanions</c> after a placement was recorded): only where a companion that died fell is written first, nothing the others walked.</summary>
    public void RebindCompanions()
    {
        _bodiesStamp = "?"; // no set of entities reads so: the bind runs
        if (BindCompanions()) _aiStale = true;
    }

    /// <summary>Whether the location notification of <paramref name="entity"/> still waits for the frame to take it.</summary>
    public bool TileNoticePending(string entity) => _npcTiles.Pending.Any(notice => notice.Npc == entity);

    private readonly AreaDefaultThrow _defaultThrow = new();
    // The item on the kit's game cursor, from the press to the goal's action frame.
    private string? _cursorItem;

    /// <summary>ARC-DEV-4777: the default-throw weight a test lends the wielded weapon (the windowed smoke lent its bow one), overriding the pre-made hero's kit table.</summary>
    public int? LentThrowWeight { get; set; }

    /// <summary>ARC-DEV-4777: the item waiting on the kit's game cursor for its throw goal; null when none.</summary>
    public string? CursorItem => _cursorItem;

    private int? DefaultThrowWeight => LentThrowWeight ?? Inventory?.WieldedThrowWeight(Session, _premade?.KitThrowWeight) ?? AreaDefaultThrow.KitWeight(Session, _premade?.KitThrowWeight);

    private bool TakesDefaultThrow => AreaDefaultThrow.Takes(Session, DefaultThrowWeight);

    // The viewer's TryDefaultThrowAt: the item on the cursor, then the tile pressed.
    private bool TryDefaultThrow(AreaObjectRecord row, bool critter, bool starter)
    {
        if (AreaDefaultThrow.Tile(HeroPorts, Session, row, critter) is not { } tile) return false;
        return _defaultThrow.Try(Session, DefaultThrowWeight, starter, tile, _cursorItem, Actions.Runs.ThrowRun is not null,
            (item, at) => ThrowItem(item, at), () => _cursorItem = null, Inventory?.SpareScripts(Session));
    }

    /// <summary>The steps per tick of the hero's flights since the world opened, in launch order.</summary>
    public List<int> FlightPaces { get; } = [];

    /// <summary>
    /// The viewer's press of a held item on a tile (TT2, TT6): the hero's throw goal 37 starts, and <see cref="Frames"/> plays it (<paramref name="seed"/> sets the session's random stream at the action frame;
    /// <paramref name="pressed"/> is the object under the press). False when the press was refused.
    /// </summary>
    public bool ThrowItem(string item, CellCoord tile, ulong? seed = null, AreaObjectKey? pressed = null)
    {
        (tile, pressed) = Flights.ThrowPress(tile, pressed);
        if (Flights.ThrowStartRefusal(item, tile, pressed) is var refused && refused != AreaHeroThrowRefusal.None)
        {
            Note(new("hero-throw-refused", item, $"{tile.X},{tile.Y} {refused}"));
            return false;
        }
        Actions.ThrowDrops = CancelAttack;
        // A refused press leaves the throw that is queued as it is; the goal's nodes read what follows from the next step on.
        if (Actions.Requests.Apply(new ThrowRequest(item, tile, pressed)).Outcome != HeroRequestOutcome.Done) return false;
        Actions.ThrowSwing = new(ThrowSwingMs, ThrowSwingMs);
        Actions.ThrowAction = (thrown, at) =>
        {
            // The stream is set at the action frame (ARC-COMBAT-2435: the draws before it are not the scenario's to count).
            if (seed is { } from) Session.RestoreRandom(new SessionRandomState(from, 0));
            _cursorItem = null;
            return ThrowNow(thrown, at, pressed);
        };
        Actions.ThrowEnds = ended => { if (_defaultThrow.Ends(ended) && _cursorItem == ended) _cursorItem = null; };
        _cursorItem = item;
        return true;
    }

    /// <summary>The goal's action frame (0x4B3C00): the session's throw, then the flights and the blows it resolves at once.</summary>
    private bool ThrowNow(string item, CellCoord tile, AreaObjectKey? pressed)
    {
        var ask = new AreaHeroThrow(item, tile, Pressed: pressed);
        var weapon = AreaProjectileFlights.ThrownWeaponPrototype(Session, item); // read while the item is still the hero's
        var thrown = Flights.ThrowHeroItem(ask);
        HeroThrows.Add(thrown);
        Note(new("hero-throw", item, $"{tile.X},{tile.Y} {thrown.Refusal} {thrown.Result?.Disposition} {thrown.Result?.Failure}"));
        if (thrown.Result is not { Disposition: GameSessionDisposition.Changed, Failure: GameSessionFailure.None, AmmunitionShort: false, ScriptDeclined: false }) return false;
        Flights.LaunchHeroThrow(ask, thrown, (uint?)LentMissileArt, true, weapon);
        Flights.ResolveHeroThrow(ask, thrown, weapon);
        return true;
    }

    /// <summary>The companion templates of the critters the session created that are in the party (the viewer's <c>CreatedCompanionTemplates</c>), with the body their art gives.</summary>
    private IReadOnlyList<AreaCompanionTemplate> CreatedPartyTemplates(AreaGridSession grid)
    {
        const int CurrentArtSlot = 0;
        var map = new SessionMapId(MapNumber);
        if (_companions is null || Session.QueryCreatedObjects(map).All(made => made.Kind != SessionCreatedKind.Critter)) return [];
        // As the viewer's, the rows need no AI host: the group is bound before the host is built (a load, a new window).
        var created = CreatedReader();
        Inventory.Resolver.SetCreated(created.Maps(map));
        return AreaCompanionTemplate.ForCreatedParty(Session, created.Npcs(map), npc =>
            {
                if (npc.Row.EffectiveFields.FirstOrDefault(f => f.Slot == CurrentArtSlot && f.Presence == AreaPresence.Value)?.Number is not { } aid) return null;
                _extraArt ??= new(_stack);
                if (AreaCreatedCritterArt.Load(unchecked((uint)aid), Area.ArtSources, _extraArt.MappedName) is not { Visual: { } visual, Pose: { } pose }) return null;
                return (AreaScenePlan.PlaceRow(Area.Plan.Chart, npc.Row, visual) with { Frame = pose.Key }, visual);
            }, speaker => _companions.Facts(speaker, out _, Session), map, grid.Chart, speaker => Inventory.IsDeadNpc(Session, MapNumber, speaker.Row.Key));
    }

    private AreaObjectRecord? ScriptCritterRow(int number)
    {
        if (number < 0 || number > SessionCreatedObject.MaxPrototype - AreaPrototypeItems.PrototypeOffset) return null;
        _createdPrototypes ??= ContentPrototypes.Open(_stack);
        return CreatedObjectRows.Critter(_createdPrototypes.Read, number + AreaPrototypeItems.PrototypeOffset, SessionCreatedObject.CritterPrefix + "1", MapNumber, 0, 0).Row;
    }

    // The viewer's RunThrownItemScript (ARC-MAGIC-042): the script of the hero's thrown item runs where it landed; a critter it made is handed to the AI host and, following, to the companions.
    private void RunThrownScript(AreaProjectile projectile, string item, CellCoord tile, int point, string? target)
    {
        if (projectile.Thrower is not null || projectile.Shooter is not null || !ReferenceEquals(projectile.Owner, Session) || projectile.Map != MapNumber
            || Inventory.ItemScripts(Session) is not { } items || _ai is not { } ai) return;
        var world = new AreaThrownItemWorld(number => ScriptCritterRow(number) is not null, (at, reach) => AreaThrownItemScripts.CrittersNear(_ai, at, reach), () => HeroCell,
            CritterMade: entity =>
            {
                SyncCreatedCritters();
                QueuedInventories.Add(entity);
                if (Session.QueryCreatedObject(entity) is not { } made) return;
                CreationNotices.Add((entity, new(made.Cell.X, made.Cell.Y)));
                _npcTiles.Queue(entity, null, new(made.Cell.X, made.Cell.Y), held: true);
            },
            Attack: (attacker, victim) => $"{ai.ScriptAttack(attacker, victim)}", CritterRow: ScriptCritterRow, CritterTile: entity => ai.Tile(entity), SectorEntries: SectorEntriesNow)
        { Made = (thrown, creature) => Arcanum.Data.Objects.OwnPrototypes.Made(ReadPrototypes(), thrown, creature) };
        var ran = new AreaThrownItemScripts(Session, items, world, Use).Run(point, item, tile, target);
        if (ran.Outcome == AreaThrownItemOutcome.NoScript) return;
        ThrownItemRuns.Add(ran);
        Note(new("thrown-item-script", item, $"point={point} {ran.Outcome} critter={ran.Critter ?? "none"} followed={ran.Followed} {ran.Detail}"));
        if (ran.Followed) CompanionsChanged();
    }
}
