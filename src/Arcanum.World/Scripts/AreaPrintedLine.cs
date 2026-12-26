// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
namespace Arcanum.World;

/// <summary>ARC-DEV-309: one printed line of a run with the entry type of the message window the script named (the print line's second
/// number, ledger IS2, PW1).</summary>
public readonly record struct AreaPrintedLine(int Type, string Text);
