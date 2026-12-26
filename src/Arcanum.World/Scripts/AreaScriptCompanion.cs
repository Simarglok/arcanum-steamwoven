// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data.Area;

namespace Arcanum.World;

/// <summary>ARC-SCRIPT-3530 (ledger XM1): one companion the party holds on the shown map: its session entity, the object record of its home map (the original keeps one object
/// wherever it stands, FM3; the record resolver answers it by identity) and that map's number, which keeps the record's state.</summary>
public sealed record AreaScriptCompanion(string Entity, AreaObjectRecord Row, int HomeMap);
