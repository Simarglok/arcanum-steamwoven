namespace Arcanum.Simulation.Navigation;

/// <summary>
/// The click route's rule-mode switches (ARC-WORLD-072, contract docs/world/rule-modes.md): the Original value of a switch is
/// <c>true</c>. Read when a click sets a goal (<see cref="RouteFollower.SetTarget"/>), not saved.
/// </summary>
public sealed record NavigationRuleProfile
{
    public required string Name { get; init; }

    /// <summary>Ledger LR4 and LR7 (owner decision 2026-10-21): the original has no long walking route, so a click more than 32
    /// tiles away (the larger axis) cannot start a walk and the PC does not move. Steamwoven follows such a goal along a
    /// <see cref="RouteCorridor"/> (ARC-WORLD-042).</summary>
    public bool FarClickDoesNotMove { get; init; }

    /// <summary>Ledger LR5 (LRA1; ARC-WORLD-073, the owner's decision of 2026-10-21 12:09 that outside combat NPCs do not block the
    /// way): outside combat mode a walk plans and steps through living critters in both modes (the request's flag 0x10, LR2), but the
    /// original checks the tile before each segment's last step for a living PC or NPC and ends the walk on one (0x427110). Steamwoven
    /// walks on through (the stop is the original's bug); Original keeps it.</summary>
    public bool SegmentEndCritterEndsWalk { get; init; }

    /// <summary>ARC-DEV-302 (GT148, GT153; owner decision D8 of 2026-11-07): the original's step start tests no entangled flag, so an entangled PC already running (goal 4, 55 or 56) runs
    /// on to the end of its planned path and only a new order fails at the plan (GT149). Original keeps it; Steamwoven holds an entangled PC's steps as a paralysed one's ("what is the
    /// point of entangling otherwise"). The paralysed and stoned PC is held in both.</summary>
    public bool EntangledPcKeepsMoving { get; init; }

    /// <summary>ARC-WORLD-3694 (ledger LR4, LR5, EX20): the original ends the PC's walk at a refused step and plans nothing again (a
    /// door that closed, a companion that stepped into the way in combat). Steamwoven plans the goal again around it
    /// (<see cref="RouteFollower.DenialReplanMaximum"/>, ARC-WORLD-073; the companion retry of ARC-WORLD-016); Original ends the walk.
    /// Read at each refused step. It is the walk's end only: an approach (use, pickup, talk, attack) is planned again in the original
    /// (goal 61 pops to its parent, ledger LR11 and AP5), so the host does not apply it to one.</summary>
    public bool RefusedStepEndsWalk { get; init; }

    /// <summary>ARC-WORLD-3897 (ledger LR12): in combat mode, real time and in a turn-based round, the original plans around living critters but tests none on a step of the
    /// PC's click walk other than the last of its segment (0x427110; 0x42E9B0 and 0x4305D0 test no occupancy), so a critter that came onto such a step after the plan is walked
    /// through, and a walk that stops there (a new order, no action points) leaves the PC on its tile. Original keeps it; Steamwoven refuses the step (and plans around it).
    /// The straight-line retry (LR4) tests every step in both; goal 8's approaches (use, loot, pickup, talk, item use) are covered since ARC-WORLD-3899 (goal 61 holds goal 5's nodes, LR13), the attack, skill and
    /// item-on-tile walks since ARC-WORLD-3991 (goals 61 and 80, and 5; a cast has no walk, EX13). Since ARC-AI-3908 it covers NPC walks (goals 5, 61, 80) too, in and out of combat mode, flights excepted:
    /// Original passes a living critter on a step other than the stored path's last, Steamwoven refuses it. Read at each step the walk gives.</summary>
    public bool MiddleStepPassesCritters { get; init; }

    /// <summary>
    /// ARC-AI-3997 (ledger LR14): the original's flag builder (0x425BF0) gives an NPC's path request the flag 0x10, living PCs and NPCs passed, when the planning node asks for it and the mover's
    /// own combat-mode bit is clear: every NPC walk and walk query but the attack's approach (0x4280D0) and the back-off. Original keeps it; Steamwoven plans an NPC's walk around living critters (the
    /// owner's decision "NPCs on the way" covers the PC's walks, which pass critters outside combat mode in both modes). Read at each plan and step.
    /// </summary>
    public bool NpcPlanPassesCritters { get; init; }

    /// <summary>
    /// ARC-SCRIPT-4165 (ledger LR1-LR3, DOC4): the original has no long route for an NPC either: a walk to a tile plans nothing when the straight line is blocked and an axis offset is 32 or more,
    /// so an NPC a script sends home from there stays until its sector is loaded again. Original keeps it; Steamwoven walks a script's walk (69, 74) and a walk to the NPC's own day or night
    /// standpoint along <see cref="RouteCorridor.FarWalk"/> (owner decision on #4165). Wanders and waypoint walks keep the original's reach in both modes. Read at each plan.
    /// </summary>
    public bool FarNpcWalkDoesNotStart { get; init; }

    /// <summary>
    /// ARC-SCRIPT-5190 (ledger UL3, 0x4257E0, 0x426560, 0x426A80): the original's step flag builder and walk set-up treat a walker holding the polymorph spell flag (0x20000) as one that
    /// cannot handle portals, with no type check, so a polymorphed PC meets every closed portal as a wall and never runs its unlock script or opens it. Original keeps it (a stuck polymorphed
    /// hero is a gameplay bug); Steamwoven keeps the hero able to open doors as before. Read at each portal step test and door-goal capability check.
    /// </summary>
    public bool PolymorphedPcMeetsPortalsAsWalls { get; init; }

    /// <summary>
    /// ARC-MAGIC-5460 (ledger CPB2, 0x427110): the original tests no object on a step its walk has planned already (at most 8), a straight-line run (flag 0x400) excepted, so the hero, a companion or an NPC walks
    /// through a piece of Wall of Force or Wall of Stone that came onto such a step, and only the next segment is planned around it. Original keeps it; Steamwoven stops at the piece and plans the walk again.
    /// Read at each step a created piece holds. The coordinator's decision under the owner's rule for original bugs of 2026-10-28.
    /// </summary>
    public bool PlannedStepPassesNewPieces { get; init; }

    /// <summary>
    /// ARC-WORLD-5393 (ledger VG5, VG6, WM122; 0x433C80, 0x434030, 0x42B940): the original tests the PC's load only when a run begins to run (a fresh goal 4's first node, an object click). A run click on a
    /// walk in progress and a further town-map waypoint of an always-run hero turn the run flag on whatever the load (their load test is dead code), and nothing stops a runner who becomes overloaded on the way.
    /// Original keeps the three cases; Steamwoven tests the load in each (a gameplay bug under the owner's rule for original bugs of 2026-10-28). Read when the flag is set and at each step.
    /// </summary>
    public bool OverloadedRunnerRunsOn { get; init; }

    /// <summary>
    /// ARC-MAGIC-5489 (ledger CPB3, 0x43F1C0): the original's break of a scenery sets no off, destroyed or no-block flag, so a piece of Wall of Stone brought to 0 hit points looks the same, still blocks and takes no more damage
    /// until the spell ends. Original keeps it; in Steamwoven the broken piece is gone and its way is free (the owner's rule for original bugs of 2026-10-28). Read whenever the pieces are asked.
    /// </summary>
    public bool BrokenPieceStillBlocks { get; init; }

    /// <summary>
    /// ARC-COMBAT-5524 (ledger VIG1, GT230; 0x42E9B0 with 0x4B8040): a walk of the current participant under Fast Turn Based is one jump over the stored path of at most 8 tiles, and the click's walk ends there. The tiles between
    /// fire nothing (traps, tile scripts), the end tile its script and jump point but no trap; a door or window past the first tile and a living critter before the last are not asked; a refused tile is paid; a failed payment lets the
    /// next participant decide with the mover on its old tile; the view stays. Original keeps it; Steamwoven takes ordinary steps at once, each with all an ordinary step does, on to the clicked tile while action points last, and the
    /// view does as on any walk (it stays, unless the stick made it follow). The coordinator's decision under the owner's rule for original bugs of 2026-10-28. Read when the walk goes on.
    /// </summary>
    public bool FastWalkIsOneJump { get; init; }

    /// <summary>
    /// ARC-RENDER-5552 (ledger WO11, 0x426A80): in the original a critter that starts to flee while its body stands off its tile's centre (a push cut half way, a map offset) first steps the way opposite to its facing, whatever
    /// lies there, so it can step aside or back toward its attacker, or into a wall, which ends that start of the flight. Original keeps it; Steamwoven flees along the plain path. The coordinator's decision under the
    /// owner's rule for original bugs of 2026-10-28. Read when the move away is planned.
    /// </summary>
    public bool OffCentreFlightStepsBack { get; init; }

    /// <summary>
    /// ARC-WORLD-5698 (ledger WO6, 0x426040 over 0x426560): in the original the walk of a hero whose body stands off its tile's centre (a push cut half way) begins with the tile it faces, and when that tile refuses the step the click is lost:
    /// the hero waits a second and other walk clicks in it are lost too, or with a living critter there the walk ends at once. Original keeps it; Steamwoven plans the ordinary route then. The coordinator's decision under the owner's rule
    /// for original bugs of 2026-10-28. Read when the walk is planned.
    /// </summary>
    public bool OffCentreWalkLosesClick { get; init; }

    /// <summary>
    /// The original's walk moves by its ART's frames and seldom ends a step exactly on the centre; a retarget on a straight way (a second click, the held button) plans with what is
    /// left there, so the hero takes one more tile straight on before it turns, and loses the click when that tile refuses the step (<see cref="OffCentreWalkLosesClick"/>; ledger R5747-1, 0x4305D0 and 0x426560). Whether it does depends on the frame the walk is on. Original
    /// keeps it; Steamwoven turns at the centre at once. The owner's rule for doubtful behaviour of 2026-12-27. Read when a retargeted walk is planned.
    /// </summary>
    public bool RetargetWalksOneMoreTile { get; init; }

    /// <summary>
    /// In the original a follower starts after its leader, is stood beside a leader more than 30 tiles away and leaves a shared tile only at its next AI pass, 250 ms to 5 s after the last one by
    /// its distance then. Original keeps it; in Steamwoven it does so at once. The owner's rule for doubtful behaviour of 2026-12-27. Read while no run of the follower is under way (ledger R5879-4, 0x4AD610).
    /// </summary>
    public bool FollowWaitsForAiPass { get; init; }

    /// <summary>
    /// The original's follower runs whole segments to the tile before the leader's and asks its range (2, spread out 5) only between two of them, so it stops 1 or 2 tiles away, a
    /// spread out one too. Original keeps it; in Steamwoven it stops at the range, so a spread out companion stays spread out. The owner's rule for doubtful behaviour of 2026-12-27. Read when a run starts (ledger R5879-1 and R5879-2, 0x427990 and 0x425130)
    /// and at each plan of an NPC the AI host walks near a leader or an object (R6276-1).
    /// </summary>
    public bool FollowRunEndsBesideLeader { get; init; }

    /// <summary>
    /// The original's range test counts only a wall on the first step toward the target, so an NPC stands content before a door it cannot open, with its leader or the thing it wants to use behind it. Original keeps it; in Steamwoven such a
    /// door counts as a wall. The owner's rule for doubtful behaviour of 2026-12-27. Read at each range test of an NPC the AI host runs and of
    /// the hero's uses and approaches (ledger R6276-4 and R6350, 0x425840).
    /// </summary>
    public bool RangeTestPassesLockedDoors { get; init; }

    /// <summary>
    /// The original's range test refuses a target whose own tile is blocked ground, so the hero can never use the few doors, windows and containers that were placed on such a tile. Original keeps it; in Steamwoven only a wall
    /// between counts for the hero. The owner's rule for doubtful behaviour of 2026-12-27. Read at each range test of the hero's uses and approaches (ledger R6350-1, 0x425840 and 0x4D7110).
    /// </summary>
    public bool HeroRangeTestRefusesBlockedGround { get; init; }

    /// <summary>
    /// The original's follower starts beyond 4 tiles (spread out 7) and walks only up to that distance, so it always runs, in bursts behind a leader who walks. Original keeps it; in
    /// Steamwoven it walks after a leader its walk keeps up with, and runs when it falls behind. The owner's rule for doubtful behaviour of 2026-12-27. Read at each follow decision (ledger R5879-5, 0x4346A0 and 0x425340).
    /// </summary>
    public bool FollowerAlwaysRuns { get; init; }

    /// <summary>
    /// The original's planner takes a window as any other step at 50 more, for every NPC whose body jumps, so a townsman on its daily way leaves the house through the window when the door is six tiles farther. Original
    /// keeps it; in Steamwoven a calm NPC that nobody leads goes round by the door and takes a window only when there is no other way in or that way burns. The owner's rule for doubtful behaviour of 2026-12-27. Read at each plan of an NPC
    /// (ledger R5777-2, 0x425BF0 and 0x41F9F0).
    /// </summary>
    public bool CalmNpcJumpsWindows { get; init; }

    /// <summary>
    /// The original's start of an item use on a tile (a trap device) is the only one of the hero's starts that asks neither the always-run rule nor the keys, so the hero always walks there, at 2 action points a cell in a round. Original
    /// keeps it; in Steamwoven the walk goes by Always Run and Ctrl, as one to a tile does. The owner's rule for doubtful behaviour of 2026-12-27. Read at the start (ledger R6718-3, 0x4355F0).
    /// </summary>
    public bool TileUseWalks { get; init; }

    /// <summary>
    /// The original's repeats of a held left button (every 250 ms) know nothing of what the hero has just noticed: he stops before a door or a container because he noticed its trap, and the next repeat uses it again and sets the trap
    /// off; a trap on the ground before him he steps onto. Original keeps it; in Steamwoven the repeats leave a thing alone whose trap was noticed during the hold and lead him onto no such trap, and only a new press does. The owner's rule
    /// for doubtful behaviour of 2026-12-27. Read at each repeat and on a held walk's step, at a door and before a trap (ledger R6823-1, 0x428A10 and 0x54DE50; R6828-1, 0x427110).
    /// </summary>
    public bool HeldPressSpringsNoticedTrap { get; init; }

    /// <summary>
    /// A walker of the original uses and opens one leaf of a double door on a step, the first shut one, and walks through the other, which stays shut (ledger R6808-3). Original keeps it; in Steamwoven the other leaf swings open with the
    /// first, without a use, points, a trap or a script. The owner's rule for doubtful behaviour of 2026-12-27. Read when a step of the hero, a companion or an NPC starts.
    /// </summary>
    public bool OtherLeafStaysShut { get; init; }

    /// <summary>
    /// The flag that keeps a hidden walker without prowling training to the dark leaves out the original's straight line, and the flags of a straight walk forbid the search. So such a hero gets no way at all from the first repeat of
    /// a held button on and toward a place no way leads to, and a flight has no straight line either. Original keeps it; in Steamwoven the straight line goes as for anyone else. The owner's rule for doubtful behaviour of
    /// 2026-12-27. Read at each plan; a stick, which the original does not have, walks in both (ledger R6995-3, 0x426560 and 0x41F3C0).
    /// </summary>
    public bool HiddenWalkerHasNoStraightLine { get; init; }

    /// <summary>
    /// An NPC of the original (a companion too) that walks to a tile, onto an object or away from an enemy looks for a way of at most four times the distance and five steps more; a longer way round is no way, and it stays. Original keeps
    /// it; in Steamwoven the search has the request's whole budget and the NPC walks the long way. The owner's rule for doubtful behaviour of 2026-12-27. Read at each plan (ledger R7005-1, 0x426320).
    /// </summary>
    public bool NpcLongWayRoundIsNoWay { get; init; }

    public static readonly NavigationRuleProfile Steamwoven = new() { Name = "steamwoven" };

    public static readonly NavigationRuleProfile Original = new() { Name = "original", NpcLongWayRoundIsNoWay = true, HiddenWalkerHasNoStraightLine = true, CalmNpcJumpsWindows = true, FollowWaitsForAiPass = true, FollowRunEndsBesideLeader = true, RangeTestPassesLockedDoors = true, HeroRangeTestRefusesBlockedGround = true, FollowerAlwaysRuns = true, OffCentreFlightStepsBack = true, OffCentreWalkLosesClick = true, RetargetWalksOneMoreTile = true, FastWalkIsOneJump = true, FarClickDoesNotMove = true, SegmentEndCritterEndsWalk = true, EntangledPcKeepsMoving = true, RefusedStepEndsWalk = true, MiddleStepPassesCritters = true, NpcPlanPassesCritters = true, FarNpcWalkDoesNotStart = true, PolymorphedPcMeetsPortalsAsWalls = true, PlannedStepPassesNewPieces = true, BrokenPieceStillBlocks = true, OverloadedRunnerRunsOn = true, TileUseWalks = true, HeldPressSpringsNoticedTrap = true, OtherLeafStaysShut = true };

    public static IReadOnlyList<NavigationRuleProfile> All { get; } = new[] { Steamwoven, Original };

    public static NavigationRuleProfile? FromName(string? name) => All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
}
