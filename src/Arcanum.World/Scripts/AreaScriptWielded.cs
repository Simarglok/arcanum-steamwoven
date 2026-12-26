// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
namespace Arcanum.World;

/// <summary>ARC-SCRIPT-3528 (ledger MSC3): what an NPC holds on the weapon location (1004): whether an item is there and its use art (item field 0x5F, null when not read).</summary>
public sealed record AreaScriptWielded(bool Wields, uint? UseArt);
