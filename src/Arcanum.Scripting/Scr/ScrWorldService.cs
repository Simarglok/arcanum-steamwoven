namespace Arcanum.Scripting.Scr;

/// <summary>
/// ARC-SCRIPT-3526 (epic #3523, slice 3): every question the interpreter asks a host about the world, in one interface. A host answers it by deriving from
/// <see cref="ScrDelegatingQueries"/> and naming the world service it forwards to. The run's writes (<see cref="IScrQuestWrites"/>) are no question and stay the host's own.
/// </summary>
public interface IScrWorldService : IScrSkillQueries, IScrObjectQueries, IScrAreaQueries, IScrReactionQueries, IScrStatQueries, IScrVitalQueries, IScrItemQueries, IScrCritterQueries,
    IScrCritterStateQueries, IScrCritterFieldQueries, IScrStatAdjustQueries, IScrMagickTechQueries, IScrPortalQueries, IScrGroupQueries, IScrContainerQueries,
    IScrWorldQueries, IScrObjectStateQueries, IScrSpellQueries, IScrStoryQueries, IScrStoreQueries, IScrWorldObjectQueries, IScrItemArtQueries, IScrGoldFollowerQueries,
    IScrItemVicinityQueries;

/// <summary>
/// ARC-SCRIPT-3526: answers every question of <see cref="IScrWorldService"/> with <see cref="World"/>. A host overrides the questions it answers itself. <see cref="World"/>
/// is read on every question; a host whose world service may be absent throws from it, so it must hold a query command in a run's set only while the service is there.
/// </summary>
public abstract class ScrDelegatingQueries : IScrWorldService
{
    /// <summary>The world service the questions go to.</summary>
    protected abstract IScrWorldService World { get; }

    public virtual int? SkillLevel(ScrObjectRef obj, int skill) => World.SkillLevel(obj, skill);
    public virtual int QuestState(ScrObjectRef obj, int quest) => World.QuestState(obj, quest);
    public virtual bool HoldsItemNamed(ScrObjectRef obj, int name) => World.HoldsItemNamed(obj, name);
    public virtual int NameOf(ScrObjectRef obj) => World.NameOf(obj);
    public virtual bool IsMindControlled(ScrObjectRef obj) => World.IsMindControlled(obj);
    public virtual int? WieldedItemName(ScrObjectRef obj, int location) => World.WieldedItemName(obj, location);
    public virtual bool HasReputation(ScrObjectRef obj, int reputation) => World.HasReputation(obj, reputation);
    public virtual int? ObjectType(ScrObjectRef obj) => World.ObjectType(obj);
    public virtual int? AreaOf(ScrObjectRef obj) => World.AreaOf(obj);
    public virtual int? ReactionOf(ScrObjectRef npc, ScrObjectRef pc) => World.ReactionOf(npc, pc);
    public virtual int? EffectiveStat(ScrObjectRef obj, int stat) => World.EffectiveStat(obj, stat);
    public virtual bool IsDumbByBackground(ScrObjectRef obj) => World.IsDumbByBackground(obj);
    public virtual (int Current, int Maximum)? HitPoints(ScrObjectRef obj) => World.HitPoints(obj);
    public virtual (int Current, int Maximum)? FatiguePoints(ScrObjectRef obj) => World.FatiguePoints(obj);
    public virtual bool? IsIdentified(ScrObjectRef obj) => World.IsIdentified(obj);
    public virtual int? PowerRatio(ScrObjectRef item, ScrObjectRef owner) => World.PowerRatio(item, owner);
    public virtual bool ItemsBeingRewielded() => World.ItemsBeingRewielded();
    public virtual bool? IsAnimal(ScrObjectRef obj) => World.IsAnimal(obj);
    public virtual bool? IsInCombat(ScrObjectRef obj) => World.IsInCombat(obj);
    public virtual bool? MetPcBefore(ScrObjectRef npc, ScrObjectRef pc) => World.MetPcBefore(npc, pc);
    public virtual bool? IsInvisible(ScrObjectRef obj) => World.IsInvisible(obj);
    public virtual bool? IsSurrendered(ScrObjectRef obj) => World.IsSurrendered(obj);
    public virtual bool? IsInDialog(ScrObjectRef obj) => World.IsInDialog(obj);
    public virtual bool? CanSee(ScrObjectRef observer, ScrObjectRef target) => World.CanSee(observer, target);
    public virtual bool? CanHear(ScrObjectRef listener, ScrObjectRef source) => World.CanHear(listener, source);
    public virtual bool? IsInvulnerable(ScrObjectRef obj) => World.IsInvulnerable(obj);
    public virtual bool? IsUndead(ScrObjectRef obj) => World.IsUndead(obj);
    public virtual bool? IsProwling(ScrObjectRef obj) => World.IsProwling(obj);
    public virtual bool? HasBadAssociates(ScrObjectRef obj) => World.HasBadAssociates(obj);
    public virtual bool? IsMonsterOfType(ScrObjectRef obj, int type) => World.IsMonsterOfType(obj, type);
    public virtual int? SocialClassOf(ScrObjectRef obj) => World.SocialClassOf(obj);
    public virtual int? OriginOf(ScrObjectRef obj) => World.OriginOf(obj);
    public virtual int? FactionOf(ScrObjectRef obj) => World.FactionOf(obj);
    public virtual int? ArmorOf(ScrObjectRef obj) => World.ArmorOf(obj);
    public virtual int? WeaponType(ScrObjectRef obj) => World.WeaponType(obj);
    public virtual int? ArmorCoverage(ScrObjectRef item) => World.ArmorCoverage(item);
    public virtual int? GoldHeld(ScrObjectRef obj) => World.GoldHeld(obj);
    public virtual bool CanAdjustGold(ScrObjectRef obj, int amount) => World.CanAdjustGold(obj, amount);
    public virtual bool? HasMaxFollowers(ScrObjectRef obj) => World.HasMaxFollowers(obj);
    public virtual bool? IsWaitingForLeader(ScrObjectRef obj) => World.IsWaitingForLeader(obj);
    public virtual bool CanAdjustStat(ScrObjectRef obj, int stat) => World.CanAdjustStat(obj, stat);
    public virtual int? MagickCancelPercent(ScrObjectRef item, ScrObjectRef attacker, ScrObjectRef target) => World.MagickCancelPercent(item, attacker, target);
    public virtual IReadOnlyList<ScrObjectRef> PortalsInVicinity(ScrObjectRef centre) => World.PortalsInVicinity(centre);
    public virtual IReadOnlyList<ScrObjectRef> FollowersOf(ScrObjectRef leader) => World.FollowersOf(leader);
    public virtual IReadOnlyList<ScrObjectRef> ContainersInVicinity(ScrObjectRef centre) => World.ContainersInVicinity(centre);
    public virtual IReadOnlyList<ScrObjectRef> ItemsInVicinity(ScrObjectRef centre) => World.ItemsInVicinity(centre);
    public virtual IReadOnlyList<ScrObjectRef> SceneryInVicinity(ScrObjectRef centre) => World.SceneryInVicinity(centre);
    public virtual IReadOnlyList<ScrObjectRef> CrittersInVicinity(ScrObjectRef centre) => World.CrittersInVicinity(centre);
    public virtual IReadOnlyList<ScrObjectRef> CrittersInVicinityPcFirst(ScrObjectRef centre) => World.CrittersInVicinityPcFirst(centre);
    public virtual IReadOnlyList<ScrObjectRef> FarSpeakers(ScrObjectRef centre) => World.FarSpeakers(centre);
    public virtual int Random(int low, int high) => World.Random(low, high);
    public virtual (long X, long Y)? Location(ScrObjectRef obj) => World.Location(obj);
    public virtual bool? IsDead(ScrObjectRef obj) => World.IsDead(obj);
    public virtual bool? IsSwitchedOff(ScrObjectRef obj) => World.IsSwitchedOff(obj);
    public virtual int? SpellFlags(ScrObjectRef obj) => World.SpellFlags(obj);
    public virtual bool? IsInfluencedBy(ScrObjectRef obj, int spell) => World.IsInfluencedBy(obj, spell);
    public virtual bool? KnowsSpell(ScrObjectRef obj, int spell) => World.KnowsSpell(obj, spell);
    public virtual int? MasteredCollege(ScrObjectRef obj) => World.MasteredCollege(obj);
    public virtual ScrGameTime? Time() => World.Time();
    public virtual int GlobalQuestState(int quest) => World.GlobalQuestState(quest);
    public virtual bool? RumorKnown(ScrObjectRef obj, int rumor) => World.RumorKnown(obj, rumor);
    public virtual bool RumorQuelled(int rumor) => World.RumorQuelled(rumor);
    public virtual bool? HasBlessing(ScrObjectRef obj, int number, bool curse) => World.HasBlessing(obj, number, curse);
    public virtual int GlobalVariable(int index) => World.GlobalVariable(index);
    public virtual int PcVariable(ScrObjectRef pc, int index) => World.PcVariable(pc, index);
    public virtual bool PcFlag(ScrObjectRef pc, int index) => World.PcFlag(pc, index);
    public virtual bool? IsOpen(ScrObjectRef obj) => World.IsOpen(obj);
    public virtual bool? CanOpen(ScrObjectRef obj) => World.CanOpen(obj);
    public virtual bool SectorBlocked(int x, int y) => World.SectorBlocked(x, y);
    public virtual bool GeneratorBlocked(int slot) => World.GeneratorBlocked(slot);
}
