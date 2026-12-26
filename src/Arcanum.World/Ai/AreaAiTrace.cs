// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Simulation.Ai;

namespace Arcanum.World;

/// <summary>ARC-WORLD-092: what the AI overlay shows of one NPC: its last danger update, setter call, perform, run step and reason,
/// hit and attack event.</summary>
public sealed class AreaAiTrace
{
    public string? Danger { get; set; }
    public string? Setter { get; set; }
    public string? Perform { get; set; }
    public string? Step { get; set; }
    public AiExecutorReason Reason { get; set; }
    public string? Hit { get; set; }
    public string? Event { get; set; }
    /// <summary>ARC-DEV-292: its last immediate pass after a hit (<see cref="AreaAiHost.Struck"/>): the session's failure, the gate's stop and whether perform ran; null when none ran.</summary>
    public string? Struck { get; set; }
    /// <summary>ARC-AI-1515: what the hero's hit on its follower did (the attack event's follower branch): the reaction change and the follow check's outcome with the line range named; null when none.</summary>
    public string? FollowerHit { get; set; }
    public string? Reaction { get; set; }
    /// <summary>ARC-WORLD-099: the end-combat scripts (point 16) its subturn ends asked.</summary>
    public int EndCombatScripts { get; set; }
    /// <summary>ARC-WORLD-102: its last spell choice and its last cast call (perform's cast, a casting goal's start or release).</summary>
    public string? Spell { get; set; }
    public string? Cast { get; set; }
    /// <summary>ARC-WORLD-108: its last heal choice and item use.</summary>
    public string? Item { get; set; }
    /// <summary>ARC-WORLD-109: the last skill attempt.</summary>
    public string? Skill { get; set; }
    /// <summary>ARC-WORLD-113: the last throw (or the attack starter's unwield).</summary>
    public string? Throw { get; set; }
    /// <summary>ARC-DEV-364: the grenade step's last answer (0x4AC910): the stop, the grenade and a friend in the blast.</summary>
    public string? Grenade { get; set; }
    /// <summary>ARC-DEV-117: its last fold step, waypoint or standpoint: what the rules decided and what the host did.</summary>
    public string? Route { get; set; }
}
