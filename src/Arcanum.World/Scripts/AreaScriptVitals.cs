// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
namespace Arcanum.World;

/// <summary>ARC-SCRIPT-1481 (VT1–VT3): the vitals of an NPC of the shown map for get hit points (107), get fatigue points (108) and get stat of the poison level (24): the current and maximum hit points and fatigue and the poison level,
/// as the session's life status gives them (<see cref="AreaScriptWorld.Vitals"/>).</summary>
public readonly record struct AreaScriptVitals(int HitPoints, int MaxHitPoints, int Fatigue, int MaxFatigue, int Poison);
