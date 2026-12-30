using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the hero's throw asks the client: the hosts of the shown map, the hero's goals and points, the object under the pointer, and what the throw's outcome shows. An answer is asked anew each time and never kept.</summary>
internal interface IHeroThrowPort
{
    /// <summary>The inventory host, which reads the facts and names of items.</summary>
    AreaInventoryHost? InventoryHost { get; }
    /// <summary>The combat host; null while no map with a game is shown.</summary>
    AreaCombatHost? CombatHost { get; }
    /// <summary>The name tables; null before they are read.</summary>
    ObjectDescriptionCatalog? Names { get; }
    /// <summary>The prototypes of the items; null without a game folder.</summary>
    AreaPrototypeItems? PrototypeItems();
    /// <summary>The stored values of an item with a row; null for any other.</summary>
    CombatFields? InventoryItemRow(string item);
    /// <summary>An object's art now (its current art field); null when it does not read.</summary>
    uint? ArtNow(AreaObjectRecord row);
    /// <summary>The flights of the shown map, which decide and launch a throw.</summary>
    AreaProjectileFlights Flights { get; }
    /// <summary>The live places the throws are aimed by.</summary>
    IHeroStrikeLive HeroAttackPorts { get; }

    /// <summary>The hero's goal runs; null without them.</summary>
    AreaHeroRunsHost? HeroRunsHost();
    /// <summary>What the player asks of the hero.</summary>
    HeroRequestHost HeroRequests { get; }
    /// <summary>The hero's attack, its approaches and its walk stop for a throw.</summary>
    void DropWorkForThrow();
    /// <summary>The throw run of the hero's last goal host ends.</summary>
    void EndThrowRun(string reason);
    /// <summary>The weight of the wielded weapon that "default throws"; null for another.</summary>
    int? HeroDefaultThrowWeight();
    /// <summary>The scripts of the hero's spare weapons.</summary>
    Func<string, IReadOnlyList<int>?>? HeroSpareScripts();
    /// <summary>Takes the points of an action in a round; false when it is refused.</summary>
    bool ChargeHeroAction(int cost, string what);
    /// <summary>What the round last said.</summary>
    string TurnBasedNotice { get; }
    /// <summary>A throw that found no ammunition switches the weapon.</summary>
    void HeroThrowOutOfAmmunition(SessionHeroThrowResult result, AreaObjectRecord? aimed);

    /// <summary>What the map is drawn on.</summary>
    TerrainCanvas? Canvas { get; }
    /// <summary>The object under a point of the screen.</summary>
    AreaObjectKey? AreaObjectAtScreen(Vector2 screen);
    /// <summary>The cell of the chart under a point of the screen; null off the chart.</summary>
    CellCoord? PressedCell(Vector2 screen);
    /// <summary>Whether the object is a companion of the hero.</summary>
    bool IsAreaCompanion(AreaObjectKey key);
    /// <summary>The tile an NPC stands on now.</summary>
    CellCoord NpcCell(AreaObjectRecord row);
    /// <summary>The tile an object stands on now; null when it is gone.</summary>
    CellCoord? LiveCell(GameSessionOwner owner, AreaObjectRecord row);
    /// <summary>The tile the hero stands on now.</summary>
    CellCoord HeroCellNow(AreaGridSession session);
    /// <summary>The tile sounds of the hero are heard from.</summary>
    (long X, long Y)? ActorCell();

    /// <summary>Whether a window, a cover or a panel holds the world.</summary>
    bool WorldModal { get; }
    /// <summary>Whether a dialog runs.</summary>
    bool ConversationOpen { get; }
    /// <summary>The clock the swing plays by.</summary>
    long WorldMilliseconds();
    /// <summary>The hero is drawn anew.</summary>
    void PublishWorldSelection();
    /// <summary>The hero as a caster, for the eye candy of a weapon; null without the spell data.</summary>
    SessionSpellCaster? SpellCasterNow();
    /// <summary>Lines of scripts go to the message window.</summary>
    void PostScriptLines(IEnumerable<SessionScriptMessage> lines);
    /// <summary>The eye candy scripts made plays.</summary>
    void QueueScriptEyeCandies(IEnumerable<ScrEyeCandy> candies);
    /// <summary>The items on the ground and in the windows are drawn anew.</summary>
    void SyncAreaInventory();
    /// <summary>The status line of the map is written anew.</summary>
    void RefreshAreaStatus();
}

// The hero's throw: the press that starts it, the default throw of a weapon, the swing, and the throw through the session. The item comes from ViewerCursorItem and goes from the cursor when the swing starts; the client's old names
// stand in TerrainViewerHeldThrowPort.cs.
internal sealed class ViewerHeroThrow(ViewerScene scene, IHeroThrowPort client, ViewerSound sound, ViewerCursorItem held)
{
    private readonly ViewerScene _scene = scene;
    private readonly IHeroThrowPort _client = client;
    private readonly ViewerSound _sound = sound;
    private readonly ViewerCursorItem _held = held;

    /// <summary>What the last throw through the session answered (smoke seam).</summary>
    internal SessionHeroThrowResult? _lastHeldThrowForSelfTest;

    /// <summary>
    /// A guarded left press in the game view with an item on the cursor (TT2, TT6): an inactive hero puts it back (0x575770; PROJECT: the
    /// original's press on an object leaves it held then); otherwise it is thrown at the pressed tile, or at the tile of the object under
    /// the pointer (0x54ED30 throws at the object's location).
    /// </summary>
    internal void GameCursorPress(Vector2 screen)
    {
        if (_scene.Actor.Session is not AreaGridSession grid || _client.Canvas is null) return;
        if (_scene.Session!.QueryHeroLife() is not { Status.IsActive: true }) { _held.PutBackGameCursorItem("the hero cannot act"); return; }
        // ARC-COMBAT-1943 (0x54ED30): a polymorphed hero's press with an item on the cursor is refused silently (the item stays held).
        if (HeroClickRules.ThrowRefused(AreaSpellHolds.HeroForms(_scene.Session).Polymorphed)) return;
        if (HeldThrowPressAt(screen, grid) is { } press) ThrowGameCursorItem(press.Tile, press.Pressed);
    }

    /// <summary>What a press at the screen point throws at (TT2, TT6): the tile of the object under the pointer, named unless it is a wall (an occupied bed as its sleeper, <see cref="AreaProjectileFlights.ThrowPress"/>), else the pointed tile; null off the chart.</summary>
    internal (CellCoord Tile, AreaObjectKey? Pressed)? HeldThrowPressAt(Vector2 screen, AreaGridSession grid)
    {
        if (_client.AreaObjectAtScreen(screen) is { } key && HeldThrowPressOn(key) is { } on) return on;
        if (_client.PressedCell(screen) is not { } cell) return null;
        var world = grid.Chart.ToWorld(cell);
        return (new(checked((int)world.X), checked((int)world.Y)), null);
    }

    /// <summary>What a press on an object throws at; null for one that stands nowhere.</summary>
    private (CellCoord Tile, AreaObjectKey? Pressed)? HeldThrowPressOn(AreaObjectKey key)
    {
        // ARC-MAGIC-5630: a critter the session created has no row in the map's snapshot; the projectile rules find it by its key.
        return _client.Flights.PressedRow(_scene.Session!, key) is { } row
            && (AreaHeldThrowPress.AimsAtLiveCell(row.Type, _client.IsAreaCompanion(row.Key), row.WorldX is not null && row.WorldY is not null) ? _client.NpcCell(row) : _client.LiveCell(_scene.Session!, row)) is { } at
            // TT6 (ARC-COMBAT-2425): the press on an object stores the object as the throw goal's target. ARC-SCRIPT-4483 (IAT42): every pressed object but a wall is an
            // object press (a door or scenery too), so a lift that left the hero down puts nothing back; a critter is rolled for (AreaProjectileFlights.HeroThrowStruck), any other object hit at once (HeroThrowThing).
            ? _client.Flights.ThrowPress(at, AreaHeldThrowPress.NamesObject(row.Type) ? key : null) : null;
    }

    /// <summary>The throw that a press on the object, or else on the tile of the map, would ask for with the thing on the cursor; null with none there or for an object that stands nowhere.</summary>
    internal AreaHeroThrow? WouldThrow(AreaObjectKey? key, CellCoord tile) => _held._gameCursorItem is { } held && (key is { } on ? HeldThrowPressOn(on) : (tile, null)) is { } press
        ? new(held.Item, press.Tile, held.Count, held.StackKind, press.Pressed) : null;

    /// <summary>The chance of that throw, and whether it would start at all.</summary>
    internal AreaProjectileFlights Flights => _client.Flights;

    /// <summary>
    /// The press of the held item at <paramref name="tile"/> (TT2, TT6; ARC-DEV-182, MIG13 S12b): the refusals that leave the item on the cursor (a companion on the tile, a boomerang still away, a hero that cannot act), then
    /// the throw goal 37 of the goal table starts through <see cref="ThrowRequest"/> (no approach: the hero throws from where it stands). The goal's nodes begin the throw (the points, the throw art, the turn), and
    /// at the action frame <see cref="HeroThrowItem"/> throws through the session (<see cref="PerformHeroThrow"/>). Without a hero-runs host (the synthetic fixtures) the throw is made at once. True when the throw started or was made.
    /// </summary>
    internal bool ThrowGameCursorItem(CellCoord tile, AreaObjectKey? pressed = null)
    {
        if (_held._gameCursorItem is not { } held || _scene.Session is not { } owner || _scene.Actor.Session is not AreaGridSession grid || _client.CombatHost is null) return false;
        // ARC-DEV-4777: the refusals are Arcanum.World's (AreaProjectileFlights.ThrowStartRefusal), checked before the round's points are charged.
        var (stays, goesBack) = AreaHeldThrow.NotStarted(_client.Flights.ThrowStartRefusal(held.Item, tile, pressed));
        if (stays is not null) { _held.SetHeldThrowNotice(stays); _client.RefreshAreaStatus(); return false; }
        if (goesBack is not null) { _held.PutBackGameCursorItem(goesBack); return false; }
        if (held.Dragged) { _sound.PlayCursorPutBack(held.Item, held.Owner, owner, defaultThrow: false); _held._gameCursorItem = held = held with { Dragged = false }; } // back, lifted again and thrown by the one press: one sound (0x57E8B0)
        if (_client.HeroRunsHost() is null)
        {
            _client.DropWorkForThrow();
            if (!_client.ChargeHeroAction(owner.QueryHeroThrowCost(), "throw")) { _held.SetHeldThrowNotice(_client.TurnBasedNotice ?? "the throw was refused"); _client.RefreshAreaStatus(); return false; }
            _held._gameCursorItem = null;
            return PerformHeroThrow(held, tile, pressed) is not null;
        }
        var result = _client.HeroRequests.Apply(new ThrowRequest(held.Item, tile, OnObject: pressed is not null));
        if (result.Outcome != HeroRequestOutcome.Done) { _held.SetHeldThrowNotice("the throw was refused"); _client.RefreshAreaStatus(); return false; }
        _throwPressed = pressed; // the goal's nodes read it from the next step on; a refused press leaves that of the throw that is queued
        return true;
    }

    /// <summary>
    /// ARC-COMBAT-2524 (ledger RH2, TW1, TW11): a combat click on a critter with the hero's wielded weapon "default throwing" starts the throw goal 37 at the critter's <b>tile</b>, never at the critter itself (the
    /// builder writes the item and a location only), so the throw rolls as a throw at a location: the line of fire names only a living, non-shoot-through blocker before the tile, and a hit lands on the tile striking nothing. The item
    /// is the session's choice (<see cref="GameSessionOwner.QueryDefaultThrowItem"/>: a spare of the weapon's prototype, else the wielded one); the throw goal needs no walk and takes the throw's points (<see cref="BeginThrowSwing"/>). True
    /// when a throw started, or was refused with its notice; false when there was nothing to start. Either way a caller that took the default-throw branch
    /// (<see cref="HeroTakesDefaultThrow"/>) starts no attack goal (ARC-COMBAT-3981).
    /// </summary>
    internal bool TryDefaultThrowClick(AreaCombatTarget target) => TryDefaultThrowAt(target.Row, critter: true, target.Entity, starter: false);

    /// <summary>
    /// ARC-COMBAT-2735 (ledger RH2, TW1): the Alt attack on a door, window, container, scenery or wall with a "default throws" weapon wielded: the attack start builds the throw goal with the object's <b>location</b> as for any
    /// attacker target, so the click throws at the object's tile and strikes no object unless the line of fire names a blocker. The answer is <see cref="TryDefaultThrowClick"/>'s.
    /// </summary>
    internal bool TryDefaultThrowObjectClick(AreaObjectRecord row, string entity) => TryDefaultThrowAt(row, critter: false, entity, starter: false);

    /// <summary>
    /// ARC-COMBAT-3982 (ledger TA2, 0x434B00): the attack starter's default throw on a critter or an object: as the click's, but the item thrown is the wielded weapon itself, never a spare
    /// (<see cref="GameSessionOwner.QueryAttackStartThrowItem"/>).
    /// </summary>
    internal bool TryDefaultThrowStart(AreaCombatTarget? target, AreaObjectRecord row, string entity) => target is { } critter ? TryDefaultThrowAt(critter.Row, critter: true, critter.Entity, starter: true)
        : TryDefaultThrowAt(row, critter: false, entity, starter: true);

    // ARC-DEV-4777: which item, which tile and the repeat click are Arcanum.World's (AreaDefaultThrow); the viewer puts the item on its cursor and presses the tile.
    private bool TryDefaultThrowAt(AreaObjectRecord row, bool critter, string targetName, bool starter)
    {
        if (_scene.Session is not { } owner || _client.InventoryHost is null || _client.HeroRunsHost() is null || _scene.Actor.Session is not AreaGridSession) return false;
        if (AreaDefaultThrow.Tile(_client.HeroAttackPorts, owner, row, critter) is not { } tile) return false;
        return _held._defaultThrow.Try(owner, _client.HeroDefaultThrowWeight(), starter, tile, _held._gameCursorItem?.Item, _client.HeroRunsHost()?.ThrowRun is not null,
            (item, at) =>
            {
                _held._gameCursorItem = new ViewerCursorItem.GameCursorItem(item, _client.InventoryHost.ItemName(owner, item, _client.Names), owner, _scene.CurrentMap);
                var started = ThrowGameCursorItem(at);
                GD.Print($"{(starter ? "ARC-COMBAT-3982 default-throw-start" : "ARC-COMBAT-2524 default-throw-click")} item={item} target={targetName} tile={at.X},{at.Y} started={started}");
                return started;
            },
            () => _held._gameCursorItem = null, _client.HeroSpareScripts());
    }

    // The throw run in progress: the item, its tile and name while the hero's swing plays (the cursor is empty from the swing's start, TT2).
    private sealed record HeroThrowSwing(ViewerCursorItem.GameCursorItem Held, CellCoord Tile, AreaAttackPlayer Player, ActorDiagnosticAction Action, int Octant)
    {
        // The item left the hero at the action frame: a cut after it leaves nothing in the pack to say.
        public bool Thrown { get; set; }
    }
    private HeroThrowSwing? _throwSwing;

    // ARC-COMBAT-2425 (TT6): the critter the press named, kept for the throw goal's action frame (the original keeps the object in the goal's frame). It is not saved: a throw run a load restored throws at the location.
    private AreaObjectKey? _throwPressed;

    /// <summary>The throw swing plays (the combat-mode exit gate's attempt-attack test reads it, with the attack's).</summary>
    internal bool ThrowPlaying => _throwSwing?.Player is { Playing: true };

    /// <summary>
    /// The throw goal's first node (ARC-DEV-182, 0x42BD40 → 0x42C390 → 0x42CB10): the points of the throw (a turn-based round charges them; TT4 the Original setting nothing), the throw art (animation 14) and the hero's pose turned toward the tile (the pose only: the idle facing is not changed).
    /// The cursor empties here (TT2). Null when the throw cannot begin: the item stays on the cursor and the status line says why.
    /// </summary>
    internal Arcanum.Simulation.Ai.AiAttackSwing? HeroBeginThrow(string item, CellCoord tile)
    {
        // ARC-DEV-317: a throw run a load restored before its start finds the cursor empty (the cursor is not saved): the item it names goes back on it.
        if (_held._gameCursorItem is null && _scene.Session is { } restored && RestoredThrow(restored, item) && _held.RestoredCursorItem(restored, item) is { } back)
        {
            _held._gameCursorItem = back;
            GD.Print($"ARC-DEV-317 throw-adopt item={item} node=1 count={back.Count?.ToString() ?? "-"}");
        }
        if (_held._gameCursorItem is not { } held || held.Item != item || _scene.Session is not { } owner || _scene.Actor.Session is not AreaGridSession) return null;
        _throwOwner = ObjectMark.Of(owner);
        return BeginThrowSwing(held, tile, replay: false);
    }

    // ARC-DEV-317 (MIG14 S9b): the session whose throws the viewer has seen (set at the press and at the swing's start); a throw run of another session is one a load restored (the cursor and the swing are not saved).
    private ObjectMark? _throwOwner;

    // The press is the session's first throw the viewer has seen (a cursor emptied before the first node is not a restored throw), and the lifted count rides in the frame (ARC-DEV-317).
    // The hero's attack, approaches and walk stop here and not at the press: a press that is refused leaves them.
    internal int? ThrowStarts(string item)
    {
        _client.DropWorkForThrow();
        _throwOwner = ObjectMark.Of(_scene.Session);
        return _held._gameCursorItem is { } held && held.Item == item ? held.Count : null;
    }

    private bool RestoredThrow(GameSessionOwner owner, string item)
    {
        if (ReferenceEquals(_throwOwner, ObjectMark.Of(owner)) || _client.HeroRunsHost()?.ThrowRun is not { } run || run.Bottom.Item != item) return false;
        _throwOwner = ObjectMark.Of(owner);
        _throwPressed = null; // a throw run a load restored holds no pressed object (TT6: not saved)
        return true;
    }

    // The throw's swing: the throw art, the hero's pose turned to the tile, the cursor emptied. <paramref name="replay"/> (ARC-DEV-317): a restored swing that was paid before the save plays again from its first frame, charging nothing.
    private Arcanum.Simulation.Ai.AiAttackSwing? BeginThrowSwing(ViewerCursorItem.GameCursorItem held, CellCoord tile, bool replay)
    {
        if (_scene.Session is not { } owner || _scene.Actor.Session is not AreaGridSession session) return null;
        var item = held.Item;
        var animation = Arcanum.Simulation.Equipment.WeaponArtRules.ThrowAnimation;
        if (HeroAttackArt.Clip(_scene.Actor.Profile, animation) is not var (action, art, rateTable))
        { _held.SetHeldThrowNotice($"not thrown: the hero's body has no ART for animation {animation}"); _client.RefreshAreaStatus(); return null; }
        if (!replay && !_client.ChargeHeroAction(owner.QueryHeroThrowCost(), "throw")) { _held.SetHeldThrowNotice(_client.TurnBasedNotice ?? "the throw was refused"); _client.RefreshAreaStatus(); return null; }
        var attack = owner.QueryHeroAttack();
        var clip = HeroThrowClip.Of(art, _scene.Actor.Profile.Attack!, rateTable, attack?.Speed, attack?.WeaponSpeed);
        var octant = HeroThrowOctant(session, tile);
        _held._gameCursorItem = null;
        _throwSwing = new HeroThrowSwing(held, tile, new AreaAttackPlayer(clip, _client.WorldMilliseconds()), action, octant);
        _scene.Actor.AttackPose = (action, octant, 0);
        GD.Print($"ARC-DEV-182 throw-start item={item} tile={tile.X},{tile.Y} animation={animation} drawn={action} frames={clip.Frames} action={clip.ActionFrame} pause={clip.PauseMs}" + (replay ? " replay" : ""));
        _client.PublishWorldSelection();
        return HeroThrowClip.Swing(clip);
    }

    /// <summary>The hero's facing octant for a throw at <paramref name="tile"/>: toward the tile, else the facing it has.</summary>
    private int HeroThrowOctant(AreaGridSession session, CellCoord tile) =>
        AreaCombatHost.Facing(session.State.CommittedCell, session.Chart.ToChart(new(tile.X, tile.Y))) is { } facing ? DiagnosticGridActor.Octant(facing)
            : DiagnosticGridActor.RenderState(session.State).Facing;

    /// <summary>The held throws' swing effects the viewer asked (smoke seam): the thrown weapon's prototype and whether its kind-1 entry played.</summary>
    internal readonly List<(int Prototype, bool Played)> HeroThrowSwingsForSelfTest = [];

    /// <summary>The steps per tick of the projectiles the viewer launched (smoke seam), by launch order.</summary>
    internal readonly List<int> ProjectileStepsForSelfTest = [];

    /// <summary>The throw goal's action frame (0x42AB90 → 0x4B3C00): the item is thrown through the session. False when the swing is gone or the session refuses.</summary>
    internal bool HeroThrowItem(string item, CellCoord tile)
    {
        // ARC-DEV-317: a throw a load restored between its start and its action frame: the swing is rebuilt (the item is still in the pack) and plays again; the item leaves now.
        if (_throwSwing is null && _scene.Session is { } restored && RestoredThrow(restored, item) && _held.RestoredCursorItem(restored, item) is { } held)
        {
            BeginThrowSwing(held, tile, replay: true);
            GD.Print($"ARC-DEV-317 throw-adopt item={item} node=2 swing={_throwSwing is not null}");
        }
        if (_throwSwing is not { } swing || swing.Held.Item != item) return false;
        // A window that opened this frame cuts the throw before the item leaves (the guards of ProcessHeroThrow run a frame later).
        if (_client.WorldModal || _client.ConversationOpen) return false;
        var pressed = _throwPressed;
        _throwPressed = null;
        swing.Thrown = PerformHeroThrow(swing.Held, tile, pressed) is not null;
        return swing.Thrown;
    }

    /// <summary>The throw goal ends (it threw, or refused, or was interrupted): the pose is cleared.</summary>
    internal void HeroThrowEnds(string item, Arcanum.Simulation.Ai.AiExecutorReason reason)
    {
        _throwPressed = null;
        // ARC-COMBAT-2524: a default throw whose first node refused (no points, no throw ART) leaves the weapon in the hand: the cursor it waited on is emptied.
        if (_held._defaultThrow.Ends(item) && _held._gameCursorItem?.Item == item) _held._gameCursorItem = null;
        // A throw that never began (unpaid, no ART) has said why; one cut after the item left has nothing to say; only a swing cut before it left leaves the item in the pack.
        if (_throwSwing is { } swing && swing.Held.Item == item)
        {
            _throwSwing = null; _scene.Actor.AttackPose = null; _client.PublishWorldSelection();
            if (reason == Arcanum.Simulation.Ai.AiExecutorReason.ActionRefused && !swing.Thrown) { _held.SetHeldThrowNotice("the throw was stopped (the item stays in the pack)"); _client.RefreshAreaStatus(); }
        }
    }

    /// <summary>Per frame: the throw swing's pose (the throw itself is the goal's); the guards of the attack apply (a window, the hero's state, the run gone).</summary>
    internal void ProcessHeroThrow()
    {
        if (_throwSwing is not { } swing) return;
        if (_scene.Session is not { } owner || _scene.Actor.Session is not AreaGridSession || !ReferenceEquals(swing.Held.Owner, owner) || swing.Held.Map != _scene.CurrentMap || _client.WorldModal || _client.ConversationOpen
            || owner.QueryHeroLife() is not { Status.IsActive: true } || _client.HeroRunsHost() is { ThrowRun: null })
        {
            EndHeroThrow("the throw was interrupted");
            return;
        }
        var changed = false;
        foreach (var (_, update) in swing.Player.Advance(_client.WorldMilliseconds(), () => owner.QueryHeroLife() is { Status.IsActive: true }))
        {
            changed = true;
            if (update.Kind == AttackUpdateKind.Ended || !swing.Player.Playing) break;
        }
        if (_throwSwing == swing && swing.Player.Playing && changed) { _scene.Actor.AttackPose = (swing.Action, swing.Octant, swing.Player.Playback.Frame); _client.PublishWorldSelection(); }
        else if (_throwSwing == swing && !swing.Player.Playing) { _scene.Actor.AttackPose = null; _client.PublishWorldSelection(); }
    }

    /// <summary>The throw run is cut (a cancel): the run ends and the pose goes.</summary>
    internal void EndHeroThrow(string why)
    {
        _throwPressed = null;
        try { _client.EndThrowRun("ROUTE_STOPPED_BY_THROW_END"); }
        catch (ObjectDisposedException) { /* a replaced session */ }
        if (_throwSwing is not null) { _throwSwing = null; _scene.Actor.AttackPose = null; GD.Print("ARC-DEV-182 throw-cancel " + why); _client.PublishWorldSelection(); }
    }

    /// <summary>
    /// The session's throw of <paramref name="held"/> at <paramref name="tile"/> (TT2 → <see cref="GameSessionOwner.ThrowHeroItem"/>): the struck critter is the
    /// line of fire's living NPC blocker, else the critter the press named (TT6, TW11), else none: a tile press names no critter (the line of fire skips the target tile's own objects, TW10); a companion named is NOT READY (the item stays). <see cref="AreaProjectileFlights.HeroThrowStruck"/> never names a dead critter as the struck object (the line of fire passes it and the tile fallback skips it, so the item flies to the location), as the original's line of fire never does (ARC-COMBAT-2416, TW9); the press itself still takes an object's tile with no dead filter, and the original's click-through of corpses in combat mode is not reproduced. The session rolls against a corpse only for a struck critter that died before the roll (ARC-COMBAT-2392). ARC-COMBAT-2425 (TW11): the critter standing on a pressed tile is not named; the item lands there striking nothing (the original's hit with no struck object), a hit roll with no defender and the miss's scatter strikes of such a throw are NOT READY (#2435). On success each shot flies.
    /// </summary>
    internal SessionHeroThrowResult? PerformHeroThrow(ViewerCursorItem.GameCursorItem held, CellCoord tile, AreaObjectKey? pressed = null)
    {
        if (_scene.Session is not { } owner || _scene.Actor.Session is not AreaGridSession grid || _client.CombatHost is null) return null;
        var from = _client.HeroCellNow(grid);
        var ask = new AreaHeroThrow(held.Item, tile, held.Count, held.StackKind, pressed);
        // ARC-COMBAT-2698: the refused weapon's sound fields are read while it is still the hero's (the refusal's sound plays after it left the list).
        var thrownSounds = _sound.EntitySounds(held.Item);
        // ARC-RENDER-2035: the thrown weapon's prototype, read while the item is still the hero's.
        var thrownWeapon = AreaProjectileFlights.ThrownWeaponPrototype(owner, held.Item);
        var thrown = _client.Flights.ThrowHeroItem(ask);
        if (thrown.Refusal == AreaHeroThrowRefusal.Companion)
        {
            _held.SetHeldThrowNotice("throwing at a companion is NOT READY (the item stays in the pack)");
            _client.RefreshAreaStatus();
            return null;
        }
        if (thrown.Refusal == AreaHeroThrowRefusal.NoFacts) { _held.SetHeldThrowNotice("not thrown: its facts do not read here"); return null; }
        var (result, aimed, wearable) = (thrown.Result!, thrown.Aimed, thrown.Wearable);
        _lastHeldThrowForSelfTest = result;
        GD.Print($"ARC-UI-063 throw item={held.Item} tile={tile.X},{tile.Y} struck={thrown.AimedEntity ?? "none"} disposition={result.Disposition}"
            + $" failure={result.Failure} outcome={result.Attack?.Resolution?.Outcome.ToString() ?? "-"} shots={result.Shots.Count}"
            + $" destination={(result.Destination is { } d ? $"{d.X},{d.Y}" : "-")} cost={owner.QueryHeroThrowCost()}"
            + (result.ScriptDeclined ? " script-declined" : "") + (result.AmmunitionShort ? " out-of-ammunition" : "") + (result.Scripts.Count > 0 ? $" scripts={result.Scripts.Count}" : "") + (result.Messages.Count > 0 ? $" lines={result.Messages.Count}" : ""));
        // ARC-COMBAT-1955: a line the item's removal or throw script printed goes to the message window, and the eye candy they made plays (a refused throw whose scripts changed nothing shows none).
        _client.PostScriptLines(result.Messages);
        _client.QueueScriptEyeCandies(result.EyeCandies);
        if (result.Disposition == GameSessionDisposition.Rejected || result.Failure != GameSessionFailure.None)
        {
            // A refusal after the scripts took effect is a changed session with the failure named: the item did not leave.
            _held.SetHeldThrowNotice(AreaHeldThrow.Refusal(result.Failure, held.Name) + " (it stays in the pack)");
            if (result.Disposition != GameSessionDisposition.Rejected) _client.SyncAreaInventory();
            _client.RefreshAreaStatus();
            // A refusal after the scripts took effect keeps its own notice: the throw goal's end must not replace it with "stopped".
            return result.Disposition == GameSessionDisposition.Rejected ? null : result;
        }
        // ARC-COMBAT-2415 (TW8, 0x4B65D0): the thrown weapon's ammunition check refused: the item left the pack and lies on the hero's tile switched off (the original plays its out-of-ammunition sound).
        if (result.AmmunitionShort)
        {
            _held.SetHeldThrowNotice($"{held.Name} not thrown: no ammunition for it (it lies switched off on the hero's tile)");
            // ARC-COMBAT-2698 (0x4B3170): the out-of-ammunition sound on the hero, then the auto switch (a PC thrower only; 0x4B83E0).
            if (_client.ActorCell() is { } sounded) _sound.PlayAmmunitionRefusalSound(thrownSounds, sounded.X, sounded.Y);
            _client.HeroThrowOutOfAmmunition(result, aimed?.Row);
            _client.SyncAreaInventory(); _client.RefreshAreaStatus();
            return result;
        }
        if (result.ScriptDeclined)
        {
            _held.SetHeldThrowNotice($"{held.Name} stays: its throw script kept it (it is back in the pack)");
            _client.SyncAreaInventory(); _client.RefreshAreaStatus();
            return result;
        }
        if (result.Disposition == GameSessionDisposition.NoChange) { _held.SetHeldThrowNotice("the hero cannot act (the item stays in the pack)"); _client.RefreshAreaStatus(); return null; }
        // ARC-RENDER-2035 (RH10, 0x4B3C00 → 0x4B3170): the throw's swing, the weapon list's kind 1 on the hero turned to its facing, for a thrown weapon object only (a thrown non-weapon plays none); every throw that was taken, hit or miss,
        // after the refusals above (a refused script or an attack out of ammunition ends before the swing).
        if (thrownWeapon is { } swung)
            SelfTestLists.Record(HeroThrowSwingsForSelfTest, (swung, _client.SpellCasterNow() is { } caster && caster.WeaponAttackEffect(SessionSpellCaster.Hero, WeaponHitEffectRules.Swing, swung,
                _throwSwing is { } swinging && swinging.Held.Item == held.Item ? swinging.Octant : _scene.Actor.Session is AreaGridSession gridNow ? HeroThrowOctant(gridNow, tile) : 0)));
        var (art, unfaced) = HeldThrowArt(held.Item, wearable);
        var hit = thrown.Hit;
        _client.Flights.LaunchHeroThrow(ask, thrown, art, unfaced, thrownWeapon);
        _held.SetHeldThrowNotice(AreaHeldThrow.Thrown(held.Name, tile, aimed?.Entity, result.Attack?.Resolution is not null, hit, result.Destination));
        _client.Flights.ResolveHeroThrow(ask, thrown, thrownWeapon);
        _client.SyncAreaInventory(); _client.RefreshAreaStatus();
        return result;
    }

    /// <summary>The thrown item's projectile art (PF2): a weapon's projectile art (field 127), else the item's own art (its current art,
    /// drawn unfaced); null when neither reads (the flight is not drawn).</summary>
    private (uint? Art, bool Unfaced) HeldThrowArt(string item, SessionWearableItem? wearable)
    {
        if (wearable?.Item.Weapon is not null)
        {
            // The item left the hero with the throw: a starting-kit item is read by its number, any other from its row or prototype.
            var missile = (_scene.Kit.Durability?.FirstOrDefault(kit => kit?.Entity == item)
                ?? ((_client.InventoryItemRow(item) ?? MadeItemFields(item)) is { } fields ? SessionWearItem.FromCombatFields(item, fields) : null))?.MissileArt;
            if (missile is { } art) return (art, false);
        }
        if (item == SessionHeroGrid.GoldEntity) return (_client.PrototypeItems()?.Item(AreaBarterData.GoldPrototype)?.Art, true); // ARC-UI-094: the coins fly as the gold prototype's art
        // ARC-SCRIPT-1779: the ground art a script's change art number wrote for the item is its art in flight.
        if (_scene.Session?.QueryObjectArt(new SessionMapId(_scene.CurrentMap), item) is { } written) return (written, true);
        // ARC-WORLD-5810: the item's own row, wherever its map is.
        if (_client.InventoryHost?.KnownRow(item) is { } row && _client.ArtNow(row) is { } own) return (own, true);
        // ARC-DEV-315: an item the session made has no row: its prototype's current art.
        if (_scene.Session is { } session && AreaMadeItems.Art(session, item, prototype => _client.PrototypeItems()?.Item(prototype)?.Art) is { } madeArt) return (madeArt, true);
        return (_scene.Kit.ArtOf(item), true);
    }

    /// <summary>ARC-DEV-315: the stored fields of an item the session made (no row in any map: a copy of its prototype), or null for any other item.</summary>
    private Arcanum.Data.Combat.CombatFields? MadeItemFields(string item) =>
        _scene.Session is { } session && AreaMadeItems.Prototype(session, item) is { } prototype ? _client.PrototypeItems()?.Fields(prototype) : null;
}
