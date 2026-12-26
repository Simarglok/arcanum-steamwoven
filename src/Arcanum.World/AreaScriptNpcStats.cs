/// <summary>ARC-SCRIPT-3894: what get stat reads of an NPC: its life target (its effect list and life) and its stored stats (the 28 of the field, what a spell wrote laid over them).</summary>
public sealed record AreaScriptNpcStats(SessionLifeTarget Target, IReadOnlyList<int> Stats);
