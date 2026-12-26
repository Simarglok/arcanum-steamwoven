// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
namespace Arcanum.World;

/// <summary>A bed's use run: the answer and the run it came from (its printed lines, dialog and detail).</summary>
public sealed record AreaBedScriptRun(AreaBedAnswer Answer, AreaScriptedUse Use);
