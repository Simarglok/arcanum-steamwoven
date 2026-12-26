// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
namespace Arcanum.World;

/// <summary>What a scripted use did: ran with a teleport of the player (<see cref="Teleport"/>), ran without one, was refused
/// by the dispatcher or by the session, found no script content, or asked for a teleport the caller cannot take (then
/// nothing of the run is applied).</summary>
public enum AreaScriptedUseOutcome { Teleport, NoTeleport, Refused, EffectsRejected, ContentUnavailable, TeleportRefused }
