// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Traps;

namespace Arcanum.World;

/// <summary>
/// The scene of a map that has nothing but its ground and its NPCs: no door, bed, trap, companion, script, spell or dialog, full light, a hero that stands idle and nothing that flies. The tests, the dialog stage and the quest kit
/// start from it and name with <c>with</c> what they are about. It is internal on purpose: the game client cannot reach it and has to supply every member of <see cref="AreaAiScene"/> itself.
/// </summary>
internal static class AreaAiEmptyScene
{
    /// <summary>The scene over the given ground, NPCs and hero cell; each call has request lists of its own.</summary>
    public static AreaAiScene On(int map, AreaChart chart, AreaStepSnapshot steps, IReadOnlyList<AreaAiNpc> npcs, AreaCombatHost combat, Func<CellCoord?> heroCell) => new()
    {
        RuntimeMap = map, Chart = chart, Steps = steps, Npcs = npcs, Combat = combat, HeroCell = heroCell, Shared = Shared, LedOut = [],
        // The map is loaded whole, and the map list holds only it.
        ShowsWindow = false, LoadedSteps = null, SectorsTouched = null, MapListed = listed => listed == map, Homecomings = [], ScriptTeleports = [],
        // Nothing lies, stands or is drawn on the map; without a line of fire map an NPC neither sees nor hears.
        Beds = null, Traps = () => null, LineOfFire = () => null, DropMap = () => null, Screen = () => null, TileScriptOn = _ => false, CellLight = _ => AttackRules.MaxLightLevel,
        ObjectFacts = _ => null, ObjectAttackTarget = _ => null, PickLockTarget = _ => null, TargetTrapClass = _ => TrapClass.None,
        // No art, sound or spell data is read.
        AnimationClip = (_, _) => null, AttackArt = (_, _) => null, HeroHasCrouchArt = () => true, AlertedSound = _ => null, Spells = () => null, CastEyeCandy = (_, _) => null, MissileArt = _ => false,
        // Nothing flies: a shot or a throw lands at once, and no object takes a shot meant for a critter.
        LaunchThrown = null, LaunchShot = null, LaunchShotAtObject = null, ObjectTarget = null, ObjectStruck = (_, _, _, _, _) => { },
        // The hero stands idle in real time, wears nothing the scene knows and is not pushed.
        HeroIdle = () => true, HeroFallCut = () => false, HeroRotation = () => null, HeroWorn = () => null, HeroItemCondition = _ => null, HeroPush = null, HeroCombatMode = () => SessionCombatModeContext.RealTime,
        HeroTurnBased = () => false, FightMayBegin = () => true, HeroAutoAttack = () => false, FastTurnBased = () => false, NextTurnDecides = () => { }, ObserverStep = _ => null,
        // No window is open.
        ConversationPartner = () => null, HeroSwitchedOff = () => false, ConversationEnded = _ => { }, ConversationEnding = _ => false, LootWindowOpen = () => false,
        // No script runs, so every default goes on.
        ItemScripts = () => null, ItemUseScript = (_, _, _) => true, WillKos = (_, _) => true, CatchingThief = (_, _) => true, CaughtThief = (_, _) => { }, GuardCatchingThief = (_, _, _) => true,
        TakingDamage = (_, _) => true, HitScripts = (_, _, _) => { }, ArmourScripts = (_, _, _) => { },
    };

    private static readonly IReadOnlySet<AreaObjectKey> NoObjects = new HashSet<AreaObjectKey>();

    /// <summary>The shared part of the empty map.</summary>
    public static AreaAiSharedPorts Shared { get; } = new()
    {
        DoorWorld = () => null, ShutDoorOf = (_, _) => null, OpenRestOf = (_, _) => { }, PassagesOf = _ => null,
        Companions = () => [], Followers = null, FollowFacts = _ => null,
        Slippery = _ => false, Removed = () => NoObjects, IsRemoved = _ => false, SwitchedOn = () => [], Pieces = () => AreaOccupancy.None.Pieces, KnownTraps = () => AreaTrapCells.None, Fires = _ => null, WayLight = _ => null,
        // Without the table every NPC reads row values 0; without timing a step takes the live step's time.
        Parameters = null, Timing = null, BodyTiming = (_, _) => null, NpcSheet = _ => null,
        Heartbeat = (_, _) => true, CombatScript = (_, _, _) => { },
    };
}
