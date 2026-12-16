using Arcanum.Data.Area;
using Arcanum.Data.Magic;
using Arcanum.Data.Maps;
using Arcanum.Data.Traversal;
using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Party;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using GamepadLab.Core;
using Godot;
using ScrPoint = Arcanum.Scripting.Scr.ScrPoint;
using System.Text.Json;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: seams the tool app sets and the game reads; null, false or zero in play.
public partial class TerrainViewerApp
{
    private protected bool _worldFocusSimulationForSelfTest;

    // ARC-UI-2304: forces the strip's weapon parts off (the diagnostic pane takes the weapon again), for the "before" capture only.
    private protected bool _weaponStripOffForSelfTest;

    // ARC-UI-2311: hides the strip's counters, for the "before" capture only.
    private protected bool _barCountersOffForSelfTest;

    // ARC-RENDER-1544: smoke only, set while the stage draws as the viewer did before the change (the weapon letter of the map art), to capture the "before" image.
    private protected bool _weaponArtOldDrawing;

    // Charges the host made (step, attack, pickup, loot, use) with their cost and outcome, for the smoke.
    private protected readonly List<(string What, int Cost, AreaHeroCharge Charge)> _chargeLog = [];

    // ARC-WORLD-081: the PC's place the script world reports while the plants smoke runs (null: the walking actor's cell).
    private protected CellCoord? _plantSmokePcCell;

    // ARC-UI-2461: the background the bar's kit smoke forces over the game's own (null in play).
    private protected (SteamwovenBackdropFamily Family, SteamwovenKitWindow? Window)? _smokeKitBackdrop;

    // ARC-DEV-139 (MIG13 S8): a missile is a goal run on the session's animation clock, which a native smoke does not tick by itself: the missile loops drive the clock as the AI and portal smokes do (a frame is 50
    // host milliseconds).
    private protected long _spellSmokeHostMs;

    // ARC-UI-016 smoke: spell facts lent to the hero's wielded weapon (see the cast smoke) and where they came from.
    private protected SessionItemSpells? _lentItemSpellsForSelfTest;

    // ARC-UI-1113: with ARC_AREA_SKILLPANE_CAPTURE=PREFIX saves the bottom strip as PREFIX-before.png (Skills down, the pane not drawn: how the window
    // looked before the pane), PREFIX-after.png (the pane drawn) and PREFIX-hover.png (the pointer on the pick pocket button, its name written);
    // never committed (the report's images). Runs inside the smoke, so nothing else reads what it leaves.
    private protected bool _skillBarHiddenForCapture;

    // ARC-COMBAT-015: the session's last attack result on an NPC and the walks stopped at a clear shot, for the ranged smoke.
    private protected SessionAttackResult? _lastCritterAttackForSelfTest;

    private protected int _clearShotStops;

    // ARC-AI-1757: the strikes an NPC landed on an object through the AI host (shooter, struck object's entity, damage this strike dealt), for the npc-object stage.
    private protected readonly List<(string Shooter, string? Struck, int? Damage)> _npcObjectStrikesForSelfTest = [];

    // ARC-DEV-351: the objects the opens of maps notified through their teleported marks (entity, map, cell), for the follower-home smoke.
    private protected readonly List<(string Entity, int Map, AreaStepCell Cell)> _teleportedNoticesForSmoke = [];

    private protected CancellationTokenSource? _walkPlanCancellation;

    private protected string? _smokeCompanion;

    // About two to three times the slowest frame period observed over five runs (121-169 ms, once 301 ms; the owner's Mac, 2026-10-21): the
    // budget bounds stalls (a visible window; frames are paced at the display rate and other processes move them), not a frame rate.
    internal const long CensusFrameBudgetMs = 750;
}
