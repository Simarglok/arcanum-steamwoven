using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// The client's side of the fall and the lying body: what ViewerFallenBodies asks back, and the old names, which only pass on to it. New code of these bodies goes into ViewerFallenBodies.
public partial class TerrainViewerApp : IFallenBodiesPort
{
    AreaAiHost? IFallenBodiesPort.AiHost => _aiHost;
    AreaCombatHost? IFallenBodiesPort.CombatHost => _combatHost;
    AreaInventoryHost? IFallenBodiesPort.InventoryHost => _inventoryHost;
    AreaHeroKnockdownHost IFallenBodiesPort.HeroKnockdown => _heroKnockdown;
    AreaGameSettings IFallenBodiesPort.GameSettings => _gameSettings;
    long IFallenBodiesPort.WorldMilliseconds() => WorldMilliseconds();
    TerrainCanvas? IFallenBodiesPort.Canvas => _canvas;
    IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> IFallenBodiesPort.AreaFrames() => AreaFrames();
    IReadOnlyList<AreaDrawCommand>? IFallenBodiesPort.AreaMovingCommands() => AreaMovingCommands();
    IReadOnlyList<AreaInventoryMap> IFallenBodiesPort.CreatedCritterMaps() => CreatedCritterMaps();
    AreaDrawCommand? IFallenBodiesPort.NpcT0Body(AreaObjectKey key) => NpcT0Body(key);
    bool IFallenBodiesPort.TryBodyVisual(AreaVisualKey key, out AreaVisualRecord visual) => TryBodyVisual(key, out visual);
    void IFallenBodiesPort.ShowCreatedCritters(GameSessionOwner session) { SyncAreaGroundBodies(); GiveCreatedCritters(session, CurrentAreaMap); }
    AreaVisualRecord? IFallenBodiesPort.BodyVisualOf(AreaLoadResult area, string entity) => BodyVisualOf(area, entity);
    (AreaInventoryMap Map, AreaObjectRecord Row)? IFallenBodiesPort.NpcRowOf(AreaLoadResult area, string entity) => NpcRowOf(area, entity);
    AreaFallenLoad IFallenBodiesPort.ReadFallenPose(AreaLoadResult area, AreaVisualRecord visual, int animation, NeighborDirection facing) => ReadFallenPose(area, visual, animation, facing);
    void IFallenBodiesPort.SyncWornBodies(AreaLoadResult area, GameSessionOwner session, IEnumerable<(AreaInventoryMap Map, SessionSeedHolder Holder)> holders) => SyncWornBodies(area, session, holders);
    AreaCompanionGroup? IFallenBodiesPort.AreaCompanions => _areaCompanions;
    IReadOnlyList<AreaCompanionTemplate> IFallenBodiesPort.CompanionTemplates => _companionTemplates;
    HashSet<string> IFallenBodiesPort.LivingBeforeRebind => _livingBeforeRebind;
    void IFallenBodiesPort.NoteLivingCompanionsAfresh() => NoteLivingCompanionsAfresh();
    bool IFallenBodiesPort.GroupHolds(string entity) => GroupHolds(entity);
    void IFallenBodiesPort.RebuildGroupOnCompanionDeath(GameSessionOwner session) => RebuildGroupOnCompanionDeath(session);
    void IFallenBodiesPort.RefreshWornCompanions(AreaCompanionGroup? group) => RefreshWornCompanions(group);
    (AreaDrawCommand Command, AreaVisualRecord Visual)? IFallenBodiesPort.DressedCompanion(string entity, AreaObjectRecord row, AreaDrawCommand command, AreaVisualRecord was) => DressedCompanion(entity, row, command, was);
    void IFallenBodiesPort.PlayDyingBark(string entity, AreaObjectRecord row, int animation, long? deathMs) => PlayDyingBark(entity, row, animation, deathMs);
    void IFallenBodiesPort.ForgetDyingBarks() => ForgetDyingBarks();

    private protected Dictionary<AreaObjectKey, AreaDrawCommand> _fallenBodies => _fallen._fallenBodies;
    private protected Dictionary<(int Map, string Entity, int Animation), AreaFallenLoad> _fallenPoses => _fallen._fallenPoses;
    private protected Dictionary<(int Map, string Entity), int> _deathAnimations => _fallen._deathAnimations;
    private protected object? _fallenStamp { get => _fallen._fallenStamp; set => _fallen._fallenStamp = value; }
    private protected Dictionary<(int Map, string Entity), ViewerFallenBodies.LyingShow> _lyingShows => _fallen._lyingShows;
    private protected object? _lyingBaseline { get => _fallen._lyingBaseline; set => _fallen._lyingBaseline = value; }
    private Dictionary<AreaVisualKey, AreaVisualRecord> _fallenVisitorVisuals => _fallen._fallenVisitorVisuals;

    private int DeathAnimationOf(DeathAnimation death) => _fallen.DeathAnimationOf(death);
    private void NoteDeath(string entity, DeathAnimation death) => _fallen.NoteDeath(entity, death);
    private void NoteVisitorsChanged() => _fallen.NoteVisitorsChanged();
    private void RecheckFallenBodies() => _fallen.RecheckFallenBodies();
    private void RetireFallenBodies() => _fallen.RetireFallenBodies();
    private void RedrawFallen(AreaLoadResult area, int runtimeMap, string entity) => _fallen.RedrawFallen(area, runtimeMap, entity);
    private AreaFallenLoad FallenPoseOf(AreaLoadResult area, string entity, AreaVisualRecord visual, int animation) => _fallen.FallenPoseOf(area, entity, visual, animation);
    private int? LyingAnimation(AreaHeroAttackGoal goal) => _fallen.LyingAnimation(goal);
    private bool LyingInFall(string entity) => _fallen.LyingInFall(entity);
    private protected bool DyingPending(int map, string critter, long now) => _fallen.DyingPending(map, critter, now);
    private string? DyingPendingStamp(int map, long now) => _fallen.DyingPendingStamp(map, now);
    private void ProcessLyingAnimations() => _fallen.ProcessLyingAnimations();
    private protected void SyncAreaCombatBodies() => _fallen.SyncAreaCombatBodies();
    private IEnumerable<(AreaCompanionTemplate Template, CellCoord World)> FallenVisitorsHere(GameSessionOwner session, AreaInventoryMap shown) => _fallen.FallenVisitorsHere(session, shown);
}
