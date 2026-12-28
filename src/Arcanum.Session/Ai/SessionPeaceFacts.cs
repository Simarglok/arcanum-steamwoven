using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Reaction;

namespace Arcanum.Session;

/// <summary>The reaction facts peace needs when it makes peace with the hero's side (the NPC's standard reaction raised to 50).</summary>
public sealed record SessionPeaceReaction(ReactionNpcFacts Npc, ReactionPcFacts Pc);

/// <summary>
/// One NPC's facts for peace and stop attacking: the setter's facts for its NONE request, the reaction facts a peace with the
/// hero's side needs (<see cref="Reaction"/>) and the combat-mode facts stop attacking needs when the NPC is in combat mode
/// (<see cref="CombatMode"/>, the toggle's refusals).
/// </summary>
public sealed record SessionPeaceFacts
{
    public DangerSetterFacts Setter { get; init; } = new();
    public SessionPeaceReaction? Reaction { get; init; }
    public SessionCombatModeContext? CombatMode { get; init; }

    /// <summary>
    /// The host's part of stop attacking: the interrupt of the NPC's runs at priority 3 (0x424070), called after the peace is written and before the combat-mode exit (0x4AA4A0). It answers the
    /// combat-mode facts as the interrupt left them: its end nodes put a concealed NPC in the crouch (0x42B090), which refuses the exit (0x4B3F80). None (a session without a host): the exit reads <see cref="CombatMode"/>.
    /// </summary>
    public Func<SessionCombatModeContext?>? Interrupt { get; init; }

    // The facts the exit reads: the pose the interrupt left, made here; a dry run makes none.
    internal SessionCombatModeContext? AtExit(bool dry) => Interrupt is { } interrupt && !dry ? interrupt() : CombatMode;
}
