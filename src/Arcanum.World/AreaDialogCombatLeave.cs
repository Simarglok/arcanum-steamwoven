using Arcanum.Session;

namespace Arcanum.World;

/// <summary>ARC-DEV-4422: the combat-mode leave a dialog start asks for (the viewer's dialog live side and the quest kit's). False when the hero must stay in combat mode (under attack); a
/// refused deactivation of a stunned hero lets the dialog go ahead, as the source does.</summary>
public static class AreaDialogCombatLeave
{
    public static (bool Proceeds, SessionCombatModeResult Result) Apply(GameSessionOwner session, SessionCombatModeContext context, SessionCombatExit exit)
    {
        var result = session.LeaveHeroCombatMode(session.Version, context, exit);
        return (result.Refusal != SessionCombatModeRefusal.UnderAttack, result);
    }
}
