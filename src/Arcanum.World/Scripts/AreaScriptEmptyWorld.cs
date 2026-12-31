// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// What a script finds on an empty map with no game around it: nobody stands there, nothing lies there, no question has an answer, and there is no AI host, life step, cast host or change of place an action could use, so a run that needs one is left
/// unapplied. The tests, the dialog stage and the quest kit start from it and name with <c>with</c> what they are about. It is internal on purpose: the game client cannot reach it and has to supply every member of <see cref="AreaScriptWorld"/> itself.
/// </summary>
internal static class AreaScriptEmptyWorld
{
    /// <summary>The empty map; it holds no state, so everyone shares it.</summary>
    public static AreaScriptWorld World { get; } = new()
    {
        // No map is shown, so the PC stands where the session placed it and nothing can be created.
        PcCell = () => null, Gone = _ => false, Item = _ => null, TakenBack = (_, item) => item, DropMap = () => null, MapArea = () => null, StartMapAreaAt = _ => null, SectorAptitude = _ => 0, SectorEntries = () => null, Openable = _ => null, ArtExists = null,
        // Every object stands where its row puts it; nobody travels with the hero and nobody was created.
        CritterCell = _ => null, NpcFacing = _ => null, Companions = () => [], CreatedRow = _ => null, Critter = _ => false,
        // Nothing is known of any critter.
        Vitals = _ => null, NpcStats = _ => null, Aptitude = _ => null, NpcEffectTarget = _ => null, StandardReaction = _ => null, CanSee = (_, _) => null, CanHear = (_, _) => null,
        BodyArmorUseArt = () => null, NpcBodyArmor = _ => null, HeroWeaponUseArt = () => null, NpcWeapon = _ => null, PeaceFacts = _ => new(),
        // Nobody listens to what a run did.
        CritterMade = _ => { }, TransformMade = _ => { }, ObjectDestroyed = _ => { }, HeroKilled = _ => { },
        // No life step; a kill a test gives may take every NPC.
        Kill = null, CanKill = _ => true, ScriptDamage = null, ScriptDamageAsk = _ => true, ScriptHeal = null, HealFatigue = null, ScriptHealLife = null, CarryVitals = null,
        // No AI host and no cast host.
        ScriptWalk = null, ScriptAnimate = null, ScriptSteal = null, ScriptProne = null, ScriptCast = null, ScriptStopSpell = null, ScriptAttack = null, ScriptReaction = null, ScriptUseItemWithSkill = null,
        // No change of place.
        NpcTeleportRefusal = null, RequestNpcTeleport = null, HeroTeleportRefusal = null, RequestHeroTeleport = null,
    };
}
