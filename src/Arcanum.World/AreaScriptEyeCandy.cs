using Arcanum.Scripting.Scr;

namespace Arcanum.World;

/// <summary>
/// ARC-SCRIPT-1592 (ledger WE4, WE5): a script's eye-candy action a host applied: play script eye candy (120), the entry <paramref name="Number"/> of the script eye-candy list (<c>Rules\ScriptEyeCandy.mes</c>) and the object it plays on. The hosts keep them
/// in action order (<see cref="AreaScriptHost.TakeEyeCandies"/>, <see cref="AreaUseScriptHost.TakeEyeCandies"/>) for the viewer to play through <see cref="AreaEyeCandyHost.PlayScriptSounded"/>; the run itself goes on at once, as the
/// original's action does (0x44C7A0 only starts the effect). ARC-SCRIPT-1828 (ledger WE12): <paramref name="Stop"/> marks the stop script eye candy action (124, 0x44C800) of the same entry and object, which the viewer takes off through
/// <see cref="AreaEyeCandyHost.StopScript"/> in the same order as the plays. ARC-SCRIPT-3901 (ledger WE11, WE14): <paramref name="Spell"/> marks play spell eye candy (104, 0x456E60), whose number names an entry of the spell eye-candy
/// table (<see cref="AreaEyeCandyHost.PlaySpellSounded"/>).
/// </summary>
public readonly record struct AreaScriptEyeCandy(ScrObjectRef Object, int Number, bool Stop = false, bool Spell = false)
{
    /// <summary>The requests of a run's effects, in action order.</summary>
    public static IEnumerable<AreaScriptEyeCandy> Of(ScrEffects effects)
    {
        ArgumentNullException.ThrowIfNull(effects);
        return Of(effects.EyeCandies);
    }

    /// <summary>
    /// ARC-MAGIC-1830: the requests among the eye candy requests a host holds (the session hands an NPC's rewield and best-items wield scripts' as they ran), in order: the script-list plays (120) and, since ARC-SCRIPT-1828, stops (124,
    /// <see cref="Stop"/>), and since ARC-SCRIPT-3901 the spell-table plays (104, <see cref="Spell"/>).
    /// </summary>
    public static IEnumerable<AreaScriptEyeCandy> Of(IEnumerable<ScrEyeCandy> candies)
    {
        ArgumentNullException.ThrowIfNull(candies);
        return candies.Select(eye => new AreaScriptEyeCandy(eye.Object, eye.Number, eye.Kind == ScrEyeCandyKind.StopScript, eye.Kind == ScrEyeCandyKind.PlaySpell));
    }
}
