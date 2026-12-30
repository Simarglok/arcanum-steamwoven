using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-SKILLS-1156 (E6-a second half, ledger SP3, TT5, TT6): the disarm traps skill in map mode. The hotkey bar's Disarm traps entry arms the
// skill cursor (interface mode 2, skill target, as the pick pocket's); the next left press on a trapped chest, door, scenery or a known trap
// object runs the hero's disarm roll (GameSessionOwner.RollHeroDisarmTrap through AreaTraps.Disarm: the turn-based charge of 4 action points, the
// check with the trap object's difficulty, the master's third roll, success removes the trap, an expert's critical success makes its device in the
// pack, a critical failure sets it off); a right press, a window or another cursor cancels. A trap the hero does not know is no trap to disarm
// (TT5): the press says so and rolls nothing. NOT READY: the reach of the press (the original's skill-bar press builds the invocation at once; no walk
// is read for it).
public partial class TerrainViewerApp
{
    // True while the armed skill cursor is the disarm traps one (the pick pocket's shares interface mode 2).
    private bool _disarmArmed;

    /// <summary>The last disarm press, for the smoke.</summary>
    private protected AreaTrapDisarm? _lastDisarm;

    /// <summary>ARC-SKILLS-1156: the armed skill cursor is the disarm traps one.</summary>
    private protected bool DisarmArmed => _disarmArmed && TargetModeOpen(InterfaceMode.SkillTarget);

    /// <summary>The hotkey bar's Disarm traps entry (the skill bar's start): arms the skill cursor; the next left press on a trap runs the skill.</summary>
    private string ArmDisarmTraps()
    {
        if (_areaSession?.QueryHero() is null || !InventoryActive || AreaTrapsNow() is null) return "disarm traps: no hero, no area inventory or no trap host here";
        CancelArmedLockpicks("disarm traps armed");
        CancelSpellTargeting("disarm traps armed");
        CancelPendingOrder("disarm traps armed");
        if (PickPocketArmed) CancelPickPocket("disarm traps armed");
        if (!OpenTargetMode(InterfaceMode.SkillTarget, _ => _disarmArmed = false)) return "disarm traps: not ready (a window is open)";
        _disarmArmed = true;
        GD.Print("ARC-SKILLS-1156 disarm armed");
        return "disarm traps: press a trapped object";
    }

    private protected void CancelDisarm(string why)
    {
        if (!DisarmArmed) { _disarmArmed = false; return; }
        CloseTargetMode(InterfaceMode.SkillTarget);
        _disarmArmed = false;
        _areaUseStatus = "disarm traps cancelled: " + why;
    }

    /// <summary>The armed press: the pressed object's known trap (a chest, door, scenery or trap object under the pixel), else a known trap object on the pressed tile,
    /// runs the skill; anything else cancels it. The press leaves the skill's cursor mode.</summary>
    private void DisarmPress(Vector2 screen)
    {
        if (DisarmArmed) CloseTargetMode(InterfaceMode.SkillTarget);
        _disarmArmed = false;
        DisarmOn(AreaObjectAtScreen(screen), screen, _followerSkills.EitherCtrlHeld());
    }

    /// <summary>Disarms the known trap of an object or, where a pointer pressed, on the tile there: the hero, or the better follower unless he does it <paramref name="myself"/>.</summary>
    private void DisarmOn(AreaObjectKey? pressed, Vector2? screen, bool myself)
    {
        if (_areaSession is null || AreaTrapsNow() is not { } traps || ActorCell() is null)
        {
            _areaUseStatus = "disarm traps cancelled: not ready"; RefreshAreaStatus(); return;
        }
        CancelTalkApproach("a disarm press replaced it"); CancelAreaUseApproach("a disarm press replaced it"); CancelInventoryApproach(null);
        var row = KnownTrapOf(pressed) ?? (screen is { } at ? KnownTrapOnTile(at, traps) : null);
        if (row is null)
        {
            _areaUseStatus = "disarm traps: no known trap there"; GD.Print("ARC-SKILLS-1156 disarm press found no known trap");
            // The original's cursor takes any object: one without a trap and one whose trap the hero does not know end in the same failure. Here nothing is rolled or paid for it.
            if (pressed is not null) TellSkill(SkillResultLines.TrapFailure);
            RefreshAreaStatus(); return;
        }
        PerformDisarm(row, traps, myself);
    }

    /// <summary>The object with a trap the party knows; null when it has none.</summary>
    private AreaObjectRecord? KnownTrapOf(AreaObjectKey? pressed)
    {
        if (_readyArea is not { } area || AreaTrapsNow() is not { } traps) return null;
        // ARC-TECHNOLOGY-5459: a laid trap marker is drawn as the created object it is; its picture is a target as its tile is (0x4F28A0 tries the pixel first).
        if (pressed is { } drawn && _groundOnly.TryGetValue(drawn, out var laid) && traps.LaidMarker(laid.Entity) is { } marker && traps.KnownTrap(marker)) return marker;
        return pressed is { } key && area.Snapshot.Objects.FirstOrDefault(o => o.Key == key) is { } hit && traps.KnownTrap(hit) ? hit : null;
    }

    private AreaObjectRecord? KnownTrapOnTile(Vector2 screen, AreaTraps traps)
    {
        // A trap object is not drawn until spotted and then has no pixels of its own: the pressed tile's known trap objects are the target.
        return PressedCell(screen) is { } cell ? traps.KnownTrapObjectsOn(cell).FirstOrDefault() : null;
    }

    /// <summary>The skill itself on a row: one roll through the session, its consequences on the status line and in the log.</summary>
    private void PerformDisarm(AreaObjectRecord row, AreaTraps traps, bool myself)
    {
        var session = _areaSession!;
        ResumeLoadedRound();
        var world = session.QueryCombatRound() is not null ? AreaCombatWorldNow() : null;
        var byFollower = _followerSkills.DisarmByFollower(row, myself, out var refused);
        if (refused) return;
        var disarm = byFollower ?? traps.Disarm(row, world, _inventoryHost!.InsertCheck);
        _lastDisarm = disarm;
        if (disarm is null) { _areaUseStatus = "disarm traps: no known trap there"; RefreshAreaStatus(); return; }
        // ARC-COMBAT-020: the charge's round events (a refused charge's next subturn) go to the round log.
        if (disarm.Roll.Charge is { } charge) LogRound(charge.Events);
        if (disarm.Script is { } ordinary && UseScriptHost(_readyArea!.Snapshot) is { } scriptHost) Awarded(scriptHost, ordinary);
        var line = disarm.Describe();
        GD.Print($"ARC-SKILLS-1156 disarm entity={AreaUseScriptHost.EntityId(row)} {System.Text.Json.JsonSerializer.Serialize(new { disarm.Roll.Disposition, disarm.Roll.Failure, Outcome = disarm.Outcome.ToString(), SecondRoll = disarm.Roll.SecondRoll, Device = disarm.Device?.Item, Removed = disarm.Roll.Disarm?.State.Removed })}");
        _areaUseStatus = "disarm traps: " + line;
        SyncAreaInventory();
        TellSkill(AreaSkillLines.Disarm(disarm.Roll), byFollower is null ? HeroFloater : _followerSkills.LastHandOver!);
        RefreshAreaStatus();
    }
}
