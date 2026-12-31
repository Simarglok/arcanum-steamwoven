using Arcanum.Presentation;
using Arcanum.Simulation.Ai;
using Arcanum.Data.Area;
using Arcanum.Data.Objects;
using Arcanum.Input;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-MAGIC-015 (magic plan MT20a-2): the hero's casting in the AREA view, through ARC-MAGIC-014's cast host. M shows the spell
// pane (the hero's known spells); a spell pressed there is activated as the original's spell UI does (0x57BC70, ledger SU rows):
// cast at once at the hero's tile, or the targeting cursor opens with the spell's BEGIN area (an aggressive spell spares the
// hero's party unless an Alt key is held), or with Shift an object spell that may target its caster is cast at the hero. In the
// cursor a left press casts at the object under the pointer, else at the hero when its tile is under it, else at the tile, when
// that passes the area test (0x57C110: affordable, line of fire, then the run); the cursor stays open after a cast, as in the
// original, until a right press, another activation, a window or a map change. A started run's casting goal plays: its start
// (4 action points in a turn-based round, the pre-animation check), the release frame (the target re-check and BEGIN), the end.
// The message window shows the spell.mes messages of the cast host's log only (ARC-MAGIC-5502). Since
// ARC-MAGIC-017 the goal is timed by the cast entry's eye candy on the hero (ViewerEyeCandy.cs).
// ARC-MAGIC-019 (SU13): a cast while a goal plays is queued beneath it (at most 4, none in a turn-based round) and plays when the
// goals before it are done; a goal refused at its start, or one cut short, drops the casts queued behind it.
// ARC-UI-016: the cast host knows the hero's items (kit and taken), so an item can be a cast's source. The pane's weapon button
// (shown while the wielded weapon qualifies, 0x556EF0) opens the weapon's spell pane (bar mode 8); a slot pressed there is activated
// for the weapon (0x57C040 → 0x57BC70: its holder casts, the weapon is the source and pays from its charges) and the cursor keeps the
// weapon as the cast's source. The pane returns to the spell list when the weapon leaves the weapon slot (the inventory callback
// 0x5570D0).
public partial class TerrainViewerApp
{
    private protected SessionSpellRecord[]? _spellRecords => _spellReader.Records;
    private readonly KeptWith<GameSessionOwner, SessionSpellCaster> _spellCasters = new();
    private protected SessionSpellCaster? _spellCaster => _spellCasters.Of(_areaSession);
    private protected readonly ShownCastMap _castMaps = new();
    // The ids and rows of the map shown now, for every reader, from the first lookup after a load or a map change on; while a cast host's log is posted, that host's own.
    private protected AreaSpellCastMap? _spellCastMap => _castMaps.Posting(_areaSession) ?? ShownCastMapNow();
    private AreaSpellCastMap? _castHostMap => _castMaps.OfHost(_areaSession);
    private protected AreaSpellPane? _spellPane;
    private protected SpellTargeting? _spellTargeting;
    // ARC-UI-016: the item whose spell pane is open (bar mode 8), or null for the spell list.
    private protected string? _itemPaneItem;
    // The weapon pane last built and what it was built from (the session's revision, the weapon, open, the spell data).
    private protected ((ObjectMark, long, string, bool, object?) Stamp, AreaWeaponSpellPane? Pane)? _weaponPaneCache;
    private protected string? _spellNotice;
    // The Alt keys held, left and right apart (the original adds the non-party bit back only when the last one is released).
    private bool _spellAltLeft, _spellAltRight;
    private protected int _spellLogSeen;
    private protected int _spellCasts;

    // ARC-DEV-4421: the casting goal and its queue are the shared AreaHeroCastGoals (Arcanum.World), the headless quest kit's too; the viewer's side is ViewerHeroCastLive (TerrainViewerSpellCastGoal.cs).
    private AreaHeroCastGoals? _heroCast;
    private protected AreaHeroCastGoals HeroCast => _heroCast ??= new(new ViewerHeroCastLive(this));
    private protected HeroCastGoal? _spellGoal => _heroCast?.Playing;
    private protected IReadOnlyList<HeroCastGoal> _spellQueue => _heroCast?.Queue ?? [];

    private protected bool SpellMapActive => AttackMapActive && _readyArea is not null && _worldActor.Session is AreaGridSession;

    /// <summary>The records in the rules' types, once the spell data is there.</summary>
    private protected SessionSpellRecord[]? SpellRecordsNow()
    {
        AdoptSpellData();
        return _spellRecords;
    }

    /// <summary>The cast host over the shown map, rebuilt when the session, the map or its actor change.</summary>
    private protected SessionSpellCaster? SpellCasterNow()
    {
        if (SpellRecordsNow() is not { } records || ShownCastMapNow() is not { } map || _areaSession is not { } owner || _readyArea is not { } area) return null;
        if (ReferenceEquals(map, _castHostMap)) return _spellCaster;
        using (_castMaps.PostHostLog())
        {
            CancelSpellCast("the map changed");
            // ARC-MAGIC-5467: the overlay runs are the session's and go on under the new host (a window move, a door change, a load's restored runs, ARC-MAGIC-1280, the travellers' at a map change).
            TakeUnpostedEyeCandy();
            ClearEyeCandy("the map changed");
        }
        var runtimeMap = area.Snapshot.RuntimeMap;
        var made = new SessionSpellCaster(owner, _spellReader.Record, map, AreaEvents,
            id => HeroItemSpells(id, true) ?? _combatHost!.NpcItemSpells(owner, id) ?? _combatHost.ContainerItemSpells(owner, id));
        // ARC-DEV-4420: the hooks are wired by the shared AreaSpellCasterHost, the headless quest kit's too.
        AreaSpellCasterHost.Wire(made, new()
        {
            Combat = new AreaCombatWorld(runtimeMap, AreaScanCritters, AreaCombatantFacts),
            Ai = () => _aiHost,
            TakingDamage = TakingDamageGoesOn,
            ViolenceFilter = () => _gameSettings.ViolenceFilter,
            RaiseScript = RaiseGoesOn,
            DamageStepApplied = AskNearDeathOfCastStep, DamageStepEnded = HeroWeaponLostToSpell,
            UseObject = UseScriptOfCast,
            LaunchTrapShot = Flights.LaunchTrapShot,
            TrapFires = firing => EyeCandyHostNow()?.PlayTrapFired(firing),
            TrapVictimHandled = (firing, victim) => EyeCandyHostNow()?.PlayTrapVictim(firing, victim),
            Teleport = NewSpellTeleportHost(),
            // The hero's effect tables (effect.mes, the module's gameeffect.mes); a rule the session refuses is none.
            EffectDefinitions = number => AreaSpellCasterHost.EffectDefinition(_areaEffectRules, number),
            ItemScripts = () => _inventoryHost?.ItemScripts(owner),
            Summon = WireSummon, Prototypes = () => _createdPrototypeRead,
        });
        _spellCasters.Set(owner, made); _castMaps.SetHost(owner, map); _spellLogSeen = 0;
        GD.Print($"ARC-MAGIC-015 cast-host map={runtimeMap} records={records.Length} item-triggers=on");
        return made;
    }

    // The shown map's cast map, made when the session, the map, its walker, its doors or its combat host are not the ones the last was made for. It needs no spell data, and the cast host built later in the frame takes the same one.
    private AreaSpellCastMap? ShownCastMapNow()
    {
        if (!SpellMapActive || _areaSession is not { } owner || _worldActor.Session is not AreaGridSession grid || _readyArea is not { } area) return null;
        if (_castMaps.Of(owner, area, grid, _areaPortals, _combatHost!) is { } known) return known;
        var number = area.Snapshot.RuntimeMap; // The hooks below outlive the shown map with the session: none may capture area, or the old load result stays.
        var map = new AreaSpellCastMap(owner, number, grid.Snapshot, area.Snapshot.Objects, _combatHost!, HeroWorldCell, AreaLineOfFireNow,
            AreaIsRemoved, SpellPlacedCompanions, HeroHolds, SpellVisitingCompanions,
            // ARC-DEV-255: damage to a door, window, container, scenery or trap goes through the object-attack host's baselines.
            row => ObjectTargets()?.Target(owner, row.Key, AreaTrapped),
            // ARC-COMBAT-025: the hero's starting kit, so the items it wears take an acid's damage.
            () => _areaKitDurability,
            // ARC-MAGIC-1232 (DW2): a spell's weapon drop (Disarm) places the item as a critical drop does.
            AreaDropMapNow);
        // ARC-AI-2124 (GW9): a spell's damage on an object runs its hit steps (damage line, break, guard witnesses) inside that damage step, as the original's damage end does, not when the cast log is flushed.
        map.ObjectHitMade = LogObjectHits;
        // ARC-TECHNOLOGY-5471 (ledger LT6): a trap marker the hero laid takes damage and is picked as the map's own trap objects are.
        // ARC-MAGIC-5489: so does a scenery the session created (a piece of Wall of Stone).
        var sceneries = new AreaCreatedSceneryTargets(owner, number, () => _createdPrototypeRead);
        map.CreatedTarget = entity => AreaTrapsNow()?.LaidTarget(entity) ?? sceneries.Target(entity);
        (map.Prototypes, map.Trapped) = (() => _createdPrototypeRead, AreaTrapped);
        map.Inventory = () => AreaMapInventoryNow(owner, number);
        map.DrawnEntityOfKey = key => _groundOnly.TryGetValue(key, out var drawn) ? drawn.Entity : null;
        map.DrawnKeyOfEntity = entity => PlacedKey(number, entity) is var key && _groundOnly.ContainsKey(key) ? key : null;
        // ARC-COMBAT-1934 (0x4ADE00): an NPC caster's line of fire starts at its pixel offset, as the AI host reads it for sight.
        map.ParentOffset = id => _aiHost?.ShooterOffset(id) ?? (0, 0);
        return _castMaps.Set(owner, area, grid, _areaPortals, _combatHost!, map);
    }

    // ARC-UI-016: the entities the hero holds now (listed or worn), once per session revision: a taken row is no map object then.
    private (ObjectMark Owner, long Revision, HashSet<string> Held)? _heroHeld;

    private bool HeroHolds(string id)
    {
        if (_areaSession is not { } owner) return false;
        if (_heroHeld is not { } known || !ReferenceEquals(known.Owner, ObjectMark.Of(owner)) || known.Revision != owner.Version.Revision)
        {
            var held = owner.QueryPcInventory().Select(item => item.Entity).Concat(owner.QueryEquipment().Worn.Select(worn => worn.Entity))
                .ToHashSet(StringComparer.Ordinal);
            _heroHeld = known = (ObjectMark.Of(owner), owner.Version.Revision, held);
        }
        return known.Held.Contains(id);
    }

    // ARC-UI-016: the spell facts of an item the hero holds, kit or taken; the cast host's item lookup asks it first, then the shown
    // map's NPCs (ARC-UI-031).
    // ARC-DEV-140: thrownOnMap lets the cast host's lookup see a thrown item lying on the map; item use does not.
    private protected SessionItemSpells? HeroItemSpells(string id, bool thrownOnMap = false) =>
        _lentItemSpellsForSelfTest is { } lent && lent.Entity == id ? lent
        : _areaSession is { } owner && _inventoryHost is { } host ? host.ItemSpells(owner, id, _areaKitItemSpells, thrownOnMap) : null;

    // ARC-MAGIC-021: the companions' rows where they stand now (the committed cell), none while on another map. ARC-WORLD-102: the NPCs
    // the AI walked stand on their cells too (a caster's range and line of fire, a target's tile).
    // ARC-DEV-4420: the placement is the shared AreaSpellCasterHost.Placed, the headless quest kit's too.
    private IReadOnlyDictionary<AreaObjectKey, (long X, long Y)?> SpellPlacedCompanions() =>
        _readyArea is { } area ? AreaSpellCasterHost.Placed(_aiHost, area.Snapshot.RuntimeMap, SpellCreatedCritters(), _areaCompanions, SpellFallen())
            : new Dictionary<AreaObjectKey, (long X, long Y)?>();

    // ARC-DEV-076 (MIG3), ARC-MAGIC-4644: the companions whose rows the shown window does not hold (another window of this map, or their home map): spell targets, casters and party members through their home record.
    private IReadOnlyList<(string Entity, AreaObjectRecord Row)> SpellVisitingCompanions() =>
        [.. (_areaCompanions is { } group && _readyArea is { } area && group.Map.RuntimeMap == area.Snapshot.RuntimeMap
            // ARC-WORLD-5729: and the dead ones lying here, which the group no longer holds.
            ? [.. group.CastVisitors(), .. SpellFallen().Where(fallen => !GroupHolds(fallen.Entity))]
            : Array.Empty<(string Entity, AreaObjectRecord Row)>()).Concat(SpellCreatedCritters().Select(created => (created.Made.Entity, created.Row)))];

    private IReadOnlyList<(string Entity, AreaObjectRecord Row)> SpellFallen() =>
        _areaSession is { } session && _inventoryHost is { } host ? host.FallenHere(session, CurrentAreaMap) : [];

    // ARC-MAGIC-053: the critters the session created on the shown map with their rows (built from their prototypes, by identity): spell targets and party members like a map NPC, found by the cast map as
    // visitors (a created critter is no row of the map's file). None without the module's prototypes or an area session.
    private IReadOnlyList<(SessionCreatedObject Made, AreaObjectRecord Row)> SpellCreatedCritters()
    {
        if (_areaSession is not { } session || _createdPrototypeRead is null || _readyArea is null) return [];
        var map = new SessionMapId(CurrentAreaMap);
        var found = new List<(SessionCreatedObject, AreaObjectRecord)>();
        foreach (var made in session.QueryCreatedObjects(map))
            if (made.Kind == SessionCreatedKind.Critter && CreatedCrittersRow(made.Entity) is { } row) found.Add((made, row));
        return found;
    }

    /// <summary>The cast host for the event pump: the shown map's, built as soon as the session holds a run (its ticks and end need
    /// the map's magic world); without runs the host already built, or none (plain passes).</summary>
    private SessionSpellCaster? SpellCasterForEvents()
    {
        if (_areaSession is not { } owner) return null;
        if (owner.QuerySpellRuns().Count > 0) return SpellCasterNow();
        return ReferenceEquals(ShownCastMapNow(), _castHostMap) ? _spellCaster : null;
    }

    private protected CellCoord? HeroWorldCell()
    {
        if (_worldActor.Session is not AreaGridSession grid) return null;
        var cell = grid.Chart.ToWorld(grid.State.CommittedCell);
        return new(checked((int)cell.X), checked((int)cell.Y));
    }

    // ---- the pane (M) ----

    /// <summary>The original Spells key (M, acting on its release as the original's scancode handler does, SU14) shows or hides the
    /// spell pane while the hero can cast. Returns true when the key belongs to it, so it is not reported as a reserved,
    /// unimplemented original key.</summary>
    private bool RouteSpellKey(WorldKeyDecision decision)
    {
        if (decision.Key != WorldKey.M || !SpellMapActive || _areaSession?.QueryHero() is null) return false;
        if (decision.Pressed || decision.Echo) return true;
        if (!_worldFocused || WorldModal || WorldUiFocus) { _spellNotice = "M ignored: palette, dialog, window or UI focus owns input"; RefreshAreaStatus(); return true; }
        TurnSpellPane(_spellPane?.Shown != true);
        RefreshAreaStatus();
        return true;
    }

    private void TurnSpellPane(bool on) => PaneKey(on, on ? ShowSpellPane : () => { _spellPane?.HidePane(); _spellNotice = null; });

    private protected void ShowSpellPane()
    {
        if (_spellPane is null)
        {
            _spellPane = new AreaSpellPane(); AddChild(_spellPane);
            _spellPane.Activated += spell => PressPaneSpell(spell);
            _spellPane.WeaponToggled += ToggleWeaponPane;
            _spellPane.ItemActivated += ActivateItemSlot;
            // ARC-UI-027: a right press there starts a drag onto the hotkey bar.
            _spellPane.SpellDragStarted += HotkeyPaneDrag;
            _spellPane.ItemDragStarted += HotkeyWeaponPaneDrag;
        }
        AdoptSpellData();
        // ARC-UI-2304: the spells mode replaces bar mode 8 (0x5506C0 with 1).
        _itemPaneItem = null; _weaponPaneCache = null;
        _spellPane.ListInStrip = SpellListInStrip;
        _spellPane.Show(AreaSpellCasting.Known(_areaSession!, _spellData?.Data), DiagnosticWeaponPane());
        _spellNotice = _spellData?.Data is null ? "spell data loading" : null;
    }

    /// <summary>A spell of the pane was pressed (the diagnostic pane's button, or ARC-UI-053's release over its icon in the bottom strip):
    /// ARC-UI-022: the press becomes the latest recent action first (0x57EFA0), then the activation.</summary>
    /// <returns>As <see cref="ActivateSpell(int, string?, bool, bool)"/>.</returns>
    private protected bool PressPaneSpell(int spell)
    {
        RecordRecentAction(Arcanum.Simulation.Hotkeys.HotkeyEntry.ForSpell(spell));
        return ActivateSpell(spell);
    }

    /// <summary>Per frame: the pane follows the hero's spell book; the casting goal plays; a window, a lost hero or another map
    /// closes the cursor and ends the goal.</summary>
    private protected void ProcessAreaSpells()
    {
        // ARC-DEV-338 (B53): a run that has no casting goal begins by its magic-tech event (a script's cast without a caster, 0x455C30: 2 ms later), which the frame step fires: its Begin
        // components (the eye candy of the ghost of Brego, the spoken-with-dead flag) log into the cast host with no call of the viewer's own behind them. Posted here on each world frame.
        if (_spellCaster is { } cast && ReferenceEquals(cast.Owner, _areaSession) && cast.Log.Count > _spellLogSeen) FlushSpellLog(null);
        // ARC-UI-016: the pane leaves the weapon's spells when the weapon leaves its slot, shown or not (0x5570D0 on the removal).
        if (_itemPaneItem is not null && _itemPaneItem != HeroWeapon()) WeaponPaneNow();
        if (_spellPane?.Shown == true)
        {
            if (!SpellMapActive || _areaSession?.QueryHero() is null) _spellPane.HidePane();
            else _spellPane.Show(AreaSpellCasting.Known(_areaSession, _spellData?.Data), DiagnosticWeaponPane());
        }
        if (_spellTargeting is not null && (!SpellMapActive || TargetsDroppedByModal || ConversationOpen)) CancelSpellTargeting("a window opened or the map changed");
        // The palette, which no longer sends a key's cancel ahead, drops the other cursors as it drops the spell's.
        if (TargetsDroppedByModal && TargetCursorOpen) { CloseTargetCursor("a window opened"); RefreshAreaStatus(); }
        // Another map, actor or session rebuilds the host, which ends the goal through its own host first; no host ends it too.
        if (_spellGoal is not null && SpellCasterNow() is null) CancelSpellCast("the map changed");
        HeroCast.Tick();
    }

    // ---- the casting goals' ports (ARC-DEV-183) ----

    internal AiCastGoalStart HeroStartCast(int run) => HeroCast.StartCast(run);
    internal bool HeroFaceCast(int _) => true;
    internal AiCastSwing HeroBeginCast(int run) => HeroCast.BeginCast(run);
    internal bool HeroCastActionFrame(int run) => HeroCast.ActionFrame(run);
    internal bool HeroReleaseCast(int run) => HeroCast.ReleaseCast(run);
    internal void HeroCastEnds(int run, HeroCastEnd how) => HeroCast.Ends(run, how);
    internal void HeroCastInterrupted(int run, string why) => HeroCast.Interrupted(run, why);

    // ---- the weapon's spell pane (ARC-UI-016) ----

    /// <summary>The hero's wielded weapon (slot 1004), or null.</summary>
    private string? HeroWeapon() =>
        _areaSession?.QueryEquipment().Worn.FirstOrDefault(worn => worn.Slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon)?.Entity;

    /// <summary>The weapon button and the weapon's spell pane now: the pane closes (bar mode 0) once its item is no longer the wielded
    /// weapon (the inventory callback 0x5570D0); null without a weapon the cast host knows.</summary>
    private protected AreaWeaponSpellPane? WeaponPaneNow()
    {
        var weapon = HeroWeapon();
        if (_itemPaneItem is not null && _itemPaneItem != weapon)
        {
            GD.Print($"ARC-UI-016 item-pane-close item={_itemPaneItem} weapon={weapon ?? "none"}");
            _itemPaneItem = null;
            ClearMessagePaneName();
        }
        if (weapon is null || _areaSession is not { } owner || SpellCasterNow() is not { } caster) return null;
        var stamp = (ObjectMark.Of(owner), owner.Version.Revision, weapon, _itemPaneItem == weapon, (object?)_spellData?.Data);
        if (_weaponPaneCache is { } cached && cached.Stamp.Equals(stamp)) return cached.Pane;
        var pane = AreaSpellCasting.WeaponPane(caster.ItemPane(weapon), _itemPaneItem == weapon, _spellData?.Data);
        _weaponPaneCache = (stamp, pane);
        return pane;
    }

    /// <summary>ARC-UI-2304: the diagnostic pane's weapon button and pane only while the bottom strip does not draw them.</summary>
    private AreaWeaponSpellPane? DiagnosticWeaponPane() => WeaponPaneInStrip ? null : WeaponPaneNow();

    /// <summary>The diagnostic pane's weapon button (0x556EA0 with no object: the wielded weapon; 0x5506C0: a second press returns to mode 0).</summary>
    private void ToggleWeaponPane()
    {
        if (_itemPaneItem is not null) _itemPaneItem = null;
        else if (WeaponPaneNow() is { ButtonShown: true } pane) _itemPaneItem = pane.Item;
        ClearMessagePaneName();
        GD.Print($"ARC-UI-016 item-pane open={_itemPaneItem ?? "no"}");
        if (_spellPane?.Shown == true && _areaSession is { } owner) _spellPane.Show(AreaSpellCasting.Known(owner, _spellData?.Data), DiagnosticWeaponPane());
        RefreshAreaStatus();
    }

    /// <summary>A slot pressed in the weapon's spell pane (0x57C040): the slot's spell is activated for the weapon when it names a spell
    /// without item triggers; otherwise nothing.</summary>
    private void ActivateItemSlot(int slot) { if (_itemPaneItem is { } item) ActivateItemSlot(item, slot); }

    private bool ActivateItemSlot(string item, int slot)
    {
        if (SpellCasterNow() is not { } caster || caster.Item(item) is not { } spells || slot < 0 || slot >= spells.Spells.Count) return false;
        var spell = spells.Spells[slot];
        var activates = ItemSpellPaneRules.CanActivate(spell, caster.ItemTriggered);
        GD.Print($"ARC-UI-016 item-activate item={item} slot={slot} spell={spell} activates={activates}");
        return activates && ActivateSpell(spell, item);
    }

    // ---- activation and the cursor ----

    /// <summary>A spell pressed in the pane (0x57BC70); ARC-UI-016: with <paramref name="item"/> the item is the cast's source and its
    /// holder, the hero, the caster.</summary>
    private protected bool ActivateSpell(int spell, string? item = null) => ActivateSpell(spell, item, Godot.Input.IsKeyPressed(Key.Alt), Godot.Input.IsKeyPressed(Key.Shift));

    /// <param name="alt">An aggressive spell may pick the hero's party (the Alt keys).</param>
    /// <param name="shift">A spell that may be cast at the hero is, at once (the Shift keys).</param>
    /// <returns>The cursor opened or the cast began; false: the activation was refused, <see cref="_spellNotice"/> says why.</returns>
    private protected bool ActivateSpell(int spell, string? item, bool alt, bool shift)
    {
        if (_spellTargeting is not null) CancelSpellTargeting(null);
        if (_areaSession is not { } owner || SpellCasterNow() is null || _spellRecords is not { } records || spell < 0 || spell >= records.Length)
        { _spellNotice = "no spell can be cast here (needs --hero and the spell data)"; RefreshAreaStatus(); return false; }
        var record = records[spell];
        var begin = record.Areas.Length > 0 ? record.Areas[0].Targets : 0;
        var active = owner.QueryHeroLife() is { Status: { IsDead: false, IsUnconscious: false } };
        // ARC-MAGIC-1128 (SU3): the inventory bit opens the caster's inventory before the cursor's tests; the cursor then stands over the window.
        var inventory = active && record.Data.Enabled && SpellUiRules.TargetsInventory(begin);
        if (inventory && !OpenInventoryForSpell()) { RefreshAreaStatus(); return false; }
        if (active && record.Data.Enabled && !inventory) CloseTargetCursor("a spell was chosen"); // 0x57BC70 leaves any open mode before the action points are asked
        var activation = SpellUiRules.Activate(active, record.Data.Enabled, begin, record.Resist.Aggressive, alt, shift, owner.QueryActionPointCheck(SessionCombatant.Hero, TurnBasedRules.CastSpellCost));
        // ARC-MAGIC-1128: the quick cast at the hero (Shift) would skip the pick's area test, which refuses the hero for an inventory spell (it is no item in an inventory): the cursor opens instead.
        if (inventory && activation.Kind == SpellActivationKind.CastAtPlayer) activation = new(SpellActivationKind.Target, activation.Mask);
        GD.Print($"ARC-MAGIC-015 activate spell={spell} kind={activation.Kind} mask=0x{activation.Mask:X}" + (item is null ? "" : " item=" + item));
        var acts = activation.Kind is not (SpellActivationKind.Nothing or SpellActivationKind.NoActionPoints);
        switch (activation.Kind)
        {
            case SpellActivationKind.Nothing: _spellNotice = "the hero cannot cast now"; break;
            case SpellActivationKind.NoActionPoints:
                _spellNotice = "not enough action points";
                PostActionPointRefusal(spell);
                break;
            case SpellActivationKind.CastAtCaster:
                acts = HeroWorldCell() is { } cell && CastSpell(spell, null, AreaSpellCastMap.Location(cell), item);
                break;
            case SpellActivationKind.Target:
            case SpellActivationKind.CastAtPlayer:
                // A window open keeps the cursor from opening, but a spell cast at the hero still casts (before ARC-DEV-110 the cursor
                // opened and the per-frame guard closed it, and the cast ran).
                if (OpenSpellTargeting(new(spell, record, activation.Mask, item), inventory))
                {
                    _spellNotice = $"{AreaSpellsPage.SpellName(_spellData?.Data, spell)}: left-click a target, right click cancels";
                    _hoverStamp = null;
                }
                else if (activation.Kind != SpellActivationKind.CastAtPlayer) { acts = false; break; }
                if (activation.Kind == SpellActivationKind.CastAtPlayer) acts = CastSpell(spell, SessionSpellCaster.Hero, SpellLocation.None, item);
                break;
        }
        RefreshAreaStatus();
        return acts;
    }

    /// <summary>
    /// ARC-MAGIC-1128 (0x57BC70, SU3): an activation whose BEGIN area has the inventory bit opens the caster's own inventory first. ARC-MAGIC-1336 (read again in 0x57BC70): the barter (4) and steal (0xB) windows are
    /// closed first (0x573440), a loot window (10) is kept and the cursor stands over it (its holder's items and the hero's are the targets), and the own window opens unless an inventory window is open
    /// then; another window of the stack (the spell pane is a bar panel, the other windows replace it) refuses.
    /// </summary>
    private bool OpenInventoryForSpell()
    {
        if (!InventoryActive) { _spellNotice = "a spell on an inventory item needs the hero's inventory here"; return false; }
        if (WindowOpen(InterfaceMode.Barter)) EndBarter();
        if (WindowOpen(InterfaceMode.Steal)) EndInventory();
        if (!InventoryOpen)
        {
            if (AnyWindowOpen) { _spellNotice = "targeting cancelled: a window is open"; GD.Print("ARC-MAGIC-1128 inventory-target not opened: a window is open"); return false; }
            OpenInventory();
        }
        if (WindowOpen(InterfaceMode.Inventory) || WindowOpen(InterfaceMode.Loot)) return true;
        _spellNotice = "the inventory did not open";
        return false;
    }

    /// <summary>ARC-DEV-110 (MIG16 S3): the targeting cursor opens as interface mode 1 on the viewer's stack (the original's 0x57BC70 pushes
    /// it). ARC-MAGIC-1128: with <paramref name="overInventory"/> (the BEGIN area has the inventory bit) it is pushed over the inventory window, which stays and picks the target (<see cref="InventoryItemPicked"/>);
    /// without it the mode replaces the top. A window open takes the place the cursor would open in: the cursor does not open, as the per-frame window guard used to close it at once.</summary>
    private protected bool OpenSpellTargeting(SpellTargeting targeting, bool overInventory = false)
    {
        if (AnyWindowOpen && !overInventory)
        {
            _spellNotice = "targeting cancelled: a window opened or the map changed";
            GD.Print("ARC-MAGIC-015 targeting-cancel a window is open");
            return false;
        }
        // One target mode at a time: the other cursors and a pending order leave first, each with its notice.
        CancelArmedLockpicks("a spell's cursor took the next press");
        if (PickPocketArmed) CancelPickPocket("a spell's cursor took the next press");
        CancelDisarm("a spell's cursor took the next press");
        CancelPendingOrder("a spell's cursor took the next press");
        if (!OpenTargetMode(InterfaceMode.SpellTarget, _ => ClearSpellTargeting(), overInventory))
        {
            _spellNotice = "targeting cancelled: the interface mode did not open";
            return false;
        }
        _spellTargeting = targeting;
        if (overInventory && _inventoryPanel is not null) _inventoryPanel.TargetPicking = true;
        return true;
    }

    /// <summary>The leave case of interface mode 1 (SU5): the cursor closes. Runs from the mode's leave step only.</summary>
    private void ClearSpellTargeting()
    {
        _spellTargeting = null; _hoverStamp = null;
        if (_inventoryPanel is not null) _inventoryPanel.TargetPicking = false;
    }

    /// <summary>The cursor's cancel (0x57BFF0): the cursor closes (mode 1 leaves the stack, and the mode below it, if any, goes too, SA38);
    /// a goal already playing goes on.</summary>
    private protected void CancelSpellTargeting(string? why)
    {
        if (_spellTargeting is null) return;
        // ARC-MAGIC-1336: a cursor over a loot window takes the window with it when it leaves (SA38); the stack only hides the panel, so the loot window's close runs here (the lid, the junk pile, the theft).
        var lootHolder = WindowOpen(InterfaceMode.Loot) ? _inventoryPanel?.Holder : null;
        var lootOpen = WindowOpen(InterfaceMode.Loot);
        CloseTargetMode(InterfaceMode.SpellTarget);
        if (lootOpen && !WindowOpen(InterfaceMode.Loot)) FinishInventoryClose(lootHolder);
        if (why is not null) { _spellNotice = "targeting cancelled: " + why; GD.Print("ARC-MAGIC-015 targeting-cancel " + why); }
    }

    /// <summary>Closes the cursor and ends a playing goal (a goal ended before its release frame frees its run, 0x429CD0).</summary>
    private protected void CancelSpellCast(string? why)
    {
        CancelSpellTargeting(why);
        HeroCast.Cancel(why ?? "cancelled");
    }

    /// <summary>The Alt keys while the cursor is open (0x57C0B0, 0x57C0E0): an aggressive spell may then pick the hero's party.</summary>
    private void TrackSpellModifiers(InputEventKey key)
    {
        if (key.Keycode != Key.Alt || key.Echo) return;
        if (key.Location == KeyLocation.Right) _spellAltRight = key.Pressed; else _spellAltLeft = key.Pressed;
        if (_spellTargeting is not { } targeting) return;
        var aggressive = targeting.Record.Resist.Aggressive;
        targeting.Mask = key.Pressed ? SpellUiRules.AltPressed(targeting.Mask, aggressive)
            : SpellAltHeld ? targeting.Mask : SpellUiRules.AltReleased(targeting.Mask, aggressive);
        _hoverStamp = null;
    }

    /// <summary>ARC-MAGIC-021: while the cursor is open, the map objects its pick sees through (SU15), for the screen pick; else null.</summary>
    private Func<AreaObjectKey, bool>? SpellPickSpared()
    {
        if (_spellTargeting is not { } targeting || SpellCasterNow() is not { } caster) return null;
        var spared = caster.PickSpared(SessionSpellCaster.Hero, targeting.Mask);
        return key => SpellPickId(key) is { } id && spared(id);
    }

    // A visiting companion's row is another map's, so it has no id here (its key could name another row of this map).
    private protected string? SpellPickId(AreaObjectKey key) => _spellCastMap?.IdOf(key);

    // A key-up lost to a focus change cannot leave an Alt held: some Alt must still be down (as the attack's left Alt).
    private bool SpellAltHeld => (_spellAltLeft || _spellAltRight) && Godot.Input.IsKeyPressed(Key.Alt);

    /// <summary>The map tile under a screen point; null beyond the edge of the map's coordinates.</summary>
    private SpellLocation? PointedTile(Vector2 screen)
    {
        if (_canvas is null || _worldActor.Session is not AreaGridSession grid) return null;
        return PressedCell(screen) is { } cell && grid.Chart.ToWorld(cell) is { X: >= 0 and <= uint.MaxValue, Y: >= 0 and <= uint.MaxValue } at ? new SpellLocation((uint)at.X, (uint)at.Y) : null;
    }

    /// <summary>What the cursor would cast at under the screen point (ARC-MAGIC-021: the pick 0x4F28A0's order, SU15–SU19): the object
    /// the screen pick finds there (seeing through what the mask spares), else the objects on the tile under the point (in the
    /// order of its list, <see cref="AreaTileList"/>), else the tile; an object that fails stands for its own tile once more. Null when the cursor is
    /// closed or there is no cast host; with no tile under the point only the object is tried.</summary>
    private protected (string? Object, SpellLocation Tile, SpellTargetTest Test)? SpellTargetAt(Vector2 screen)
    {
        if (_spellTargeting is not { } targeting || SpellCasterNow() is not { } caster || _spellCastMap is null || _canvas is null || _worldActor.Session is not AreaGridSession) return null;
        var at = AreaObjectAtScreen(screen, spared: SpellPickSpared(), mask: 0) is { } found ? SpellPickId(found) : null;
        var pick = caster.PickTarget(SessionSpellCaster.Hero, targeting.Spell, targeting.Mask, at, PointedTile(screen));
        return (pick.Object?.Id, pick.Tile, pick.Test);
    }

    /// <summary>A left press while the cursor is open (the mode-1 branch of 0x54DE50): a target that passes is cast at; otherwise the
    /// "not damaged" failure shows spell.mes 606 and the cursor stays.</summary>
    private void SpellTargetClick(Vector2 screen)
    {
        if (_spellTargeting is not { } targeting) return;
        // SU9: the game view picks only with no inventory window open; with one open the window's own press picks (ARC-MAGIC-1128).
        if (InventoryOpen) return;
        if (SpellTargetAt(screen) is not { } pick) { _spellNotice = "no target here"; RefreshAreaStatus(); return; }
        // ARC-INPUT-1356: a refused press says what the pointer was over (a report of a missed creature then shows whether it missed the body or hit a corpse).
        if (!pick.Test.Passes) GD.Print("ARC-INPUT-1356 target-refused " + PickRefusalDetail(screen));
        SpellTargetApply(targeting, pick.Object, pick.Tile, pick.Test);
    }

    /// <summary>
    /// ARC-MAGIC-1128 (the mode-1 branch of the inventory window's mouse handler 0x573850, picker 0x575FA0, ledger IW44): a left press on an item of the window with the spell's cursor open takes the item as the object target and
    /// casts at it (0x57C110). The pick runs the same area test as the game view's (<see cref="SessionSpellCaster.PickTarget"/> with the item as the point's object, no tile: an item the test refuses is no target).
    /// </summary>
    private void InventoryItemPicked(string item)
    {
        // The game view's guards of a press (WorldRouteClick): a hero lying down, another participant's turn in a round, a map transfer under way.
        if (HeroLyingDown || AnotherHasTheTurn || AreaTransferPending) { _heroItems.Answers.Note(AreaChoiceEnd.NotNow); _spellNotice = "the hero cannot act now"; RefreshAreaStatus(); return; }
        if (_itemAiming is { } aim && TargetModeOpen(InterfaceMode.ItemTarget) && SpellUiRules.TargetsInventory(aim.Mask)) { ItemAimInventoryPick(aim, item); return; }
        if (_spellTargeting is not { } targeting || !SpellUiRules.TargetsInventory(targeting.Mask) || SpellCasterNow() is not { } caster) return;
        var pick = caster.PickTarget(SessionSpellCaster.Hero, targeting.Spell, targeting.Mask, item, null);
        GD.Print($"ARC-MAGIC-1128 inventory-pick spell={targeting.Spell} item={item} passes={pick.Test.Passes} reason=0x{pick.Test.Reason:X}");
        SpellTargetApply(targeting, pick.Object?.Id, pick.Tile, pick.Test);
    }

    /// <summary>The click's tail: a target that passes is cast at; otherwise the "not damaged" failure shows spell.mes 606 and the cursor stays.</summary>
    private void SpellTargetApply(SpellTargeting targeting, string? target, SpellLocation tile, SpellTargetTest test)
    {
        if (!test.Passes)
        {
            if (SpellUiRules.NoTargetMessage(test.Reason) is { } message)
            {
                PostSpellMessage(message);
            }
            else _spellNotice = "not a valid target";
            _heroItems.Answers.Note(AreaChoiceEnd.Unfit);
            GD.Print($"ARC-MAGIC-015 target-refused spell={targeting.Spell} reason=0x{test.Reason:X}");
            RefreshAreaStatus();
            return;
        }
        CastSpell(targeting.Spell, target, tile, targeting.Item);
    }

    // ---- the cast and its goal ----

    /// <summary>The cast at a target (0x57C110) and, when the run starts, its casting goal's start (0x429B50).</summary>
    /// <returns>A run began and its casting goal plays or waits.</returns>
    private protected bool CastSpell(int spell, string? target, SpellLocation tile, string? item = null, Func<SessionSpellCaster, SpellCastAttempt>? script = null)
    {
        if (SpellCasterNow() is not { } caster) return false;
        // ARC-DEV-318: a restored cast not adopted yet is the playing one; this host has seen the session's casts from now on.
        HeroCast.SeeSession();
        // ARC-DEV-244: a script's cast by the PC (script) starts the run through the script entry point (no cost test, the free and unresistable flags) and then plays the same casting goal.
        var attempt = script is null ? caster.CastAt(SessionSpellCaster.Hero, spell, target, tile, item) : script(caster);
        _spellCasts++; _heroItems.Answers.Note(AreaChoiceEnd.NotNow);
        GD.Print($"ARC-MAGIC-015 cast spell={spell} target={target ?? $"tile {tile.X},{tile.Y}"}{(item is null ? "" : " item=" + item)} outcome={attempt.Outcome} message={attempt.Message}"
            + $" creation={attempt.Run?.Creation?.Status} check={attempt.Run?.Creation?.Check} failure={attempt.Run?.Failure}");
        if (attempt.Outcome != SpellCastAttemptOutcome.Started || attempt.RunId is not { } run)
        {
            // A script's refusal is silent (the invocation check shows no message, GT183).
            FlushSpellLog(script is not null ? null : attempt.Outcome switch
            {
                SpellCastAttemptOutcome.Refused => "the cast was refused: " + (attempt.Run?.Creation?.Check?.ToString() ?? attempt.Run?.Failure.ToString()),
                SpellCastAttemptOutcome.Nothing => "the hero cannot cast now",
                _ => null,
            });
            RefreshAreaStatus();
            return false;
        }
        // The goal asks for its action points when it starts, some frames later, and under the Original rules it says nothing when they do not suffice.
        var points = _areaSession!.QueryActionPointCheck(SessionCombatant.Hero, TurnBasedRules.UseItemCost);
        var plays = HeroCast.Cast(caster, run, spell, target, tile, byPlayer: script is null);
        if (plays && points) _heroItems.Answers.Note(AreaChoiceEnd.Cast);
        return plays;
    }

    /// <summary>
    /// ARC-DEV-244 (MIG13 follow-up of S14f, GT183/GT184): a script's cast (48, 118, 121, 122) whose caster is the PC: the cast host's script entry point (<see cref="SessionSpellCaster.CastByScript"/> with the hero as
    /// source and parent) starts the run, and the casting goal plays as the hero's own cast does (queued under a playing cast, a round's action points). A hero who is down casts nothing (a project choice: the original has no
    /// test). The text says what happened.
    /// </summary>
    private protected string CastByScriptAsHero(string target, int spell, bool free, bool unresistable)
    {
        if (_areaSession is not { } session || SpellCasterNow() is null) return "no cast host";
        if (session.QueryHeroLife() is not { Status.IsActive: true }) return "the hero is down";
        var before = _spellCasts; var playing = _spellGoal; var waiting = _spellQueue.Count;
        CastSpell(spell, target, SpellLocation.None, null, caster => caster.CastByScript(SessionSpellCaster.Hero, spell, target, free, unresistable));
        if (_spellCasts == before) return "not cast";
        if (_spellGoal is not null && !ReferenceEquals(_spellGoal, playing)) return "cast, the casting goal plays";
        return _spellQueue.Count > waiting ? "cast, queued under the playing cast" : "not started: refused or freed";
    }

    /// <summary>The cast host's new log entries: the spell messages go to the message window, <paramref name="lead"/> (the viewer's own word on the cast) to the log and the diagnostic status line.</summary>
    private protected void FlushSpellLog(string? lead)
    {
        if (_spellCaster is not { } caster) return;
        var from = _spellLogSeen;
        _spellLogSeen = caster.Log.Count;
        using (_castMaps.PostHostLog()) PostSpellLog(lead, caster.Log.Skip(from));
        LogObjectHits();
        LogItemHits();
    }

    /// <summary>ARC-DEV-255 (GT195): the hits damage that is no hero attack (a spell, a script, a burn, a trap) dealt to a door, window, container,
    /// scenery or trap since the last call, logged; since ARC-DEV-260 the object's trap and its BUST script run for a hit that broke it (the trap has no
    /// triggerer; the BUST breaker is the hit's attacker, none without one, ARC-SCRIPT-4265); since ARC-AI-2112 a hit with an actor (a spell's caster) then calls the guard witnesses, and since ARC-AI-2124 that hit is taken the moment the damage step makes it (<see cref="AreaSpellCastMap.ObjectHitMade"/>), the rest at the cast log's flush. A trap's or a script's own damage queues hits in turn, which the next round takes (bounded). The redraw of what a hit destroyed
    /// or busted follows from the session's version (the per-frame inventory sync).</summary>
    private protected void LogObjectHits()
    {
        // A trap or script of a break is running: the hits its damage queues wait for the loop that runs it (RunObjectBreakSteps).
        if (_objectBreakRunning) return;
        var any = false;
        for (var round = 0; round < MaxObjectBreakRounds && _castHostMap?.TakeObjectHits() is { Count: > 0 } hits; round++)
        {
            any = true;
            foreach (var hit in hits)
            {
                // ARC-SCRIPT-4548: the lines a broken container's scripts printed come before what follows the break.
                PostScriptLines(hit.Messages);
                // ARC-AI-2123: a zero hit on a whole object has nothing to log, float or break; the guards still see it.
                if (hit.WitnessOnly)
                {
                    if (hit.Actor is { } witnessed && _castHostMap?.Row(hit.Id) is { } wholeRow)
                        WitnessesOfObjectHit(hit.Id, wholeRow, hit.Host, witnessed == SessionSpellCaster.Hero ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : witnessed);
                    continue;
                }
                GD.Print($"ARC-DEV-255 object-damage target={hit.Id} damage={hit.Hit.Damage - hit.Hit.DamageBefore} total={hit.Hit.Damage} broken={hit.Hit.Broken} break={hit.Hit.Break} host={hit.Host}");
                // ARC-COMBAT-1138: the damage function floats the object's damage line whoever dealt it (CH12, CH13).
                FloatObjectDamage(hit.Id, _castHostMap?.Row(hit.Id), AreaCombatFloaters.Of(hit));
                if (_castHostMap?.Row(hit.Id) is { } row)
                {
                    // ARC-SCRIPT-4265 (OD15): the hit's attacker (a spell run's parent, a trap shot's shooter) is the BUST breaker.
                    RunObjectBreakSteps(row, hit.Host, false, false, hit.Breaker);
                    // ARC-AI-2112 (GW10, 0x4B4390 → 0x4AEE50): after the break, the guards see or hear the caster's spell damage on a portal, container or scenery (the host's gate admits the hero and a player character's follower).
                    if (hit.Actor is { } caster) WitnessesOfObjectHit(hit.Id, row, hit.Host, caster == SessionSpellCaster.Hero ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : caster);
                }
            }
        }
        if (!any) return;
        SyncAreaInventory();
        RefreshAreaStatus();
    }

    // ARC-DEV-260: a window breaks again on every hit (ODA3), so a trap or BUST script that damages its own window could chain without end; the hits a
    // run queues are taken in at most this many rounds per call (the rest wait for the next call), and a nested call stands off (_objectBreakRunning).
    private const int MaxObjectBreakRounds = 8;

    /// <summary>ARC-COMBAT-025 (OD1–OD4, OD12): the hits that same damage dealt to items (lying on the ground or worn by a critter since an acid), logged with
    /// what the host owes: the trap and the BUST script of an item lying on the map run as for any broken object (ARC-DEV-260, <see cref="RunObjectBreakSteps"/>); a worn item's
    /// BUST script already ran inside the damage step (ARC-SCRIPT-4206, <see cref="HeldItemBroke"/>).</summary>
    private void LogItemHits()
    {
        // A trap or script of a break is running: the hits its damage queues wait for the loop that runs it.
        if (_objectBreakRunning) return;
        var any = false;
        for (var round = 0; round < MaxObjectBreakRounds && _castHostMap?.TakeItemHits() is { Count: > 0 } hits; round++)
        {
            any = true;
            foreach (var hit in hits)
            {
                GD.Print($"ARC-COMBAT-025 item-damage target={hit.Id} condition={hit.Item.Condition} break={hit.Item.Break} host={hit.Host}");
                // ARC-COMBAT-1138: an item lying on the map floats its damage line over the cell it lay on; a worn item has no row and no cell to float over.
                if ((hit.Lay ?? _castHostMap?.Row(hit.Id)) is { } row)
                {
                    FloatObjectDamage(hit.Id, row, AreaCombatFloaters.Of(hit));
                    RunObjectBreakSteps(row, hit.Host, false, false, hit.Breaker);
                }
                // ARC-SCRIPT-2722: an item with no map row has no break steps to run; show the destroy point's run its gate left (the host runs the point only for an item of the shown map's rows, so this is rare and drains a stale run).
                else if (_readyArea is { } itemArea && UseScriptHost(itemArea.Snapshot) is { } itemHost) ShowDestroyPointRuns(itemHost, hit.Id);
            }
        }
        if (!any) return;
        SyncAreaInventory();
        RefreshAreaStatus();
    }

    /// <summary>Log entries as <see cref="FlushSpellLog"/> takes them (ARC-MAGIC-018: also a replaced host's own entries, for a
    /// missile that left with it).</summary>
    private protected void PostSpellLog(string? lead, IEnumerable<SpellCastEvent> entries)
    {
        // ARC-MAGIC-5502: the original shows none of the viewer's own words: they stay out of the message window.
        if (lead is not null) { GD.Print($"ARC-MAGIC-015 notice {lead}"); _spellNotice = lead; }
        // A snapshot: a tile script run by a relocation event may cast and flush the log in turn (ARC-MAGIC-038), and the nested flush owns the entries added meanwhile.
        var taken = entries.ToArray();
        foreach (var entry in taken)
        {
            GD.Print($"ARC-MAGIC-015 log kind={entry.Kind} run={entry.Run} value={entry.Value} object={entry.Object} detail={entry.Detail}");
            var early = PostsEyeCandyTakenEarly(entry);
            if (!early) TakeEyeCandyEvent(entry);
            if (!early || entry.Kind != SpellCastEventKind.Freed) TakeSummonEvent(entry);
            TakeKnockbackEvent(entry);
            TakeMovementEvent(entry);
            TakeTeleportEvent(entry);
            TakeHoldEvent(entry);
            // ARC-AI-2084 (0x454A10 → 0x4AEE50, mode 0, loud): the guards near a portal or container whose lock a spell cleared; the alert is logged for a critter caster, which the host's rule limits to the hero and its followers.
            if (entry is { Kind: SpellCastEventKind.LockGuardAlert, Object: { } guarded, Actor: { } caster } && ObjectRowByEntity(guarded) is { } guardedRow)
                WitnessesOfLockSpell(guarded, guardedRow, caster == SessionSpellCaster.Hero ? Arcanum.Simulation.Ai.AiSchedulerRules.Pc : caster);
            TakeTraitEvent(entry);
            TakeIdentifyEvent(entry);
            // ARC-MAGIC-1745: a line a wield script of an NPC's rewield printed (the TraitIdx magick and tech points) goes to the message window as any script's printed line.
            if (entry is { Kind: SpellCastEventKind.ItemScriptLine, Text: { } text }) PostScriptLines([new(entry.Detail, 0, entry.Value, text)]);
            // ARC-MAGIC-1830: an eye candy request of the same scripts plays on the object it names, as any script's.
            if (entry is { Kind: SpellCastEventKind.ItemScriptEyeCandy, EyeCandy: { } candy }) QueueScriptEyeCandies([candy]);
            if (AreaSpellCasting.PlayerMessage(entry, _spellData?.Data?.Texts) is { } message) PostSpellMessage(message);
        }
        // ARC-MAGIC-045: a run wrote or took off an object flag (invisible, translucent, shrunk, don't-draw): the bodies are styled again without waiting for the next selection.
        if (taken.Any(e => e.Kind is SpellCastEventKind.ObjectFlagWritten or SpellCastEventKind.ObjectFlagKept)) SyncAreaBodyStyles();
    }

    // ARC-MAGIC-5502: a spell message as the original posts it: the installed text alone, with the entry type of its number.
    private string? PostSpellMessage(int number)
    {
        if (AreaSpellCasting.Message(_spellData?.Data?.Texts, number) is { } message) return PostSpellMessage(message);
        GD.Print($"ARC-MAGIC-5502 spell message {number} has no text");
        return null;
    }

    // ARC-MAGIC-5564 (SPM6): Steamwoven's own line for a cast of the player refused for too few action points; the Original rules post nothing.
    private void PostActionPointRefusal(int spell)
    {
        var record = SpellRecordsNow() is { } records && spell >= 0 && spell < records.Length ? records[spell] : null;
        if (_areaSession is { } session && AreaSpellCasting.ActionPointRefusal(session.Rules.Interface, record) is { } line) PostSpellMessage(line);
    }

    private string PostSpellMessage(AreaMessageEntry message)
    {
        PostMessage(message, "magic");
        return _spellNotice = message.Title;
    }

    private string SpellStatus() => !SpellMapActive || _areaSession?.QueryHero() is null ? ""
        : " | M spells" + (_spellTargeting is { } t ? $" (targeting spell {t.Spell})" : "") + (_spellGoal is { } g ? $" (casting run {g.Run}" + (_spellQueue.Count > 0 ? $", {_spellQueue.Count} queued)" : ")") : "")
          + (_spellNotice is null ? "" : ": " + _spellNotice);

    /// <summary>Outside a turn-based round a casting goal charges no action points: the world it is given then is never asked.</summary>
    private protected sealed class NoSpellCombat : ISessionCombatWorld
    {
        public static readonly NoSpellCombat Instance = new();

        public IReadOnlyList<SessionCombatCandidate> ScanCombatants(SessionMapId map) => [];

        public SessionCombatantFacts? CombatantFacts(SessionMapId map, string entity) => null;
    }
}
