// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
namespace Arcanum.World;

/// <summary>ARC-WORLD-1162 (SWB5): the answer of a bed's use script to the rest hook: <see cref="RunDefault"/> is the answer 1 (the run-default end and an object with no script on the point), which refuses the hero;
/// <see cref="SkipDefault"/> any other answer, which goes on to the seat; <see cref="NotModelled"/> a run the host could not apply (a script it refuses or cannot read, a teleport from a bed), which decides nothing.</summary>
public enum AreaBedAnswer { RunDefault, SkipDefault, NotModelled }
