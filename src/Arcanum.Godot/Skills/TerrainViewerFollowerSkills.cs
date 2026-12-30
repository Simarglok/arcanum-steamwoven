using Arcanum.Session;
using Arcanum.Simulation.Party;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// The client's side of ViewerFollowerSkills: what it asks back. New code goes into that class.
public partial class TerrainViewerApp : IFollowerSkillsPort
{
    bool IFollowerSkillsPort.FollowerSkillsOn => _gameSettings.FollowerSkills;
    AreaAiHost? IFollowerSkillsPort.AiHost() => AreaAiHostNow();
    AreaInventoryHost? IFollowerSkillsPort.InventoryHost => _inventoryHost;
    SessionPickLockTarget? IFollowerSkillsPort.LockOf(string target) => AiPickLockTarget(target);
    AreaTraps? IFollowerSkillsPort.Traps() => AreaTrapsNow();
    string IFollowerSkillsPort.NameOf(string entity) => _inventoryHost?.Name(_areaSession!, entity, _hoverNames?.Catalog, WindowRecognition) ?? AiName(entity);
    void IFollowerSkillsPort.SayFollowerLine(string follower, LoyaltyLines lines) => SayFollowerLine(follower, lines);
    void IFollowerSkillsPort.ShowPortalNotice(string text) { _portalNotice = text; RefreshAreaStatus(); }
    bool IFollowerSkillsPort.ChargeDisarm()
    {
        ResumeLoadedRound();
        if (ChargeHeroAction(Arcanum.Simulation.Combat.TurnBasedRules.UseSkillCost, "disarm traps")) return true;
        _areaUseStatus = "disarm traps: " + _turnBasedNotice; RefreshAreaStatus();
        return false;
    }
}
