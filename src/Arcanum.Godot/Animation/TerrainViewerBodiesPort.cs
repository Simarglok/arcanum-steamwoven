using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// The client's side of the standing and walking bodies: what ViewerBodies asks back, and the old names, which only pass on to it. New code of these bodies goes into ViewerBodies.
public partial class TerrainViewerApp : IBodiesPort
{
    AreaAiHost? IBodiesPort.AiHost => _aiHost;
    AreaCompanionGroup? IBodiesPort.AreaCompanions => _areaCompanions;
    IReadOnlyList<AreaCompanionTemplate> IBodiesPort.CompanionTemplates => _companionTemplates;
    AreaCombatHost? IBodiesPort.CombatHost => _combatHost;
    AreaInventoryHost? IBodiesPort.InventoryHost => _inventoryHost;
    long IBodiesPort.WorldMilliseconds() => WorldMilliseconds();
    TerrainCanvas? IBodiesPort.Canvas => _canvas;
    AreaDrawnBodies? IBodiesPort.AreaOverlay => _areaOverlay;
    IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> IBodiesPort.AreaFrames() => AreaFrames();
    AreaExtraArt? IBodiesPort.ExtraArt() => ExtraArt();
    Dictionary<AreaVisualKey, AreaVisualRecord> IBodiesPort.ExtraVisuals => _extraVisuals;
    Dictionary<AreaObjectKey, AreaDrawCommand> IBodiesPort.GroundBodies => _groundBodies;
    AreaDrawCommand? IBodiesPort.NpcT0Body(AreaObjectKey key) => NpcT0Body(key);
    bool IBodiesPort.TryBodyVisual(AreaVisualKey key, out AreaVisualRecord visual) => TryBodyVisual(key, out visual);
    (AreaInventoryMap Map, AreaObjectRecord Row)? IBodiesPort.NpcRowOf(AreaLoadResult area, string entity) => NpcRowOf(area, entity);
    uint? IBodiesPort.CurrentArt(AreaObjectRecord row) => Number(row, CurrentArtSlot);
    bool IBodiesPort.WeaponArtOldDrawing => _weaponArtOldDrawing;
    bool IBodiesPort.PlaysStand(AreaAiHost host, string entity) => PlaysStand(host, entity);
    AreaDrawCommand? IBodiesPort.FidgetBody(AreaAiHost host, string entity, AreaObjectRecord row, AreaDrawCommand command, AreaVisualRecord visual, int octant) => FidgetBody(host, entity, row, command, visual, octant);
    void IBodiesPort.NoteGaitFrame(AreaObjectKey key, AreaObjectRecord row, ActorDiagnosticAction action, int frame, CellCoord cell) => NoteGaitFrame(key, row, action, frame, cell);
    CellCoord IBodiesPort.WorldCellCoord(AreaGridSession grid) => WorldCellCoord(grid);
    Dictionary<AreaObjectKey, AreaDrawCommand> IBodiesPort.FallenBodies => _fallenBodies;
    IEnumerable<(AreaCompanionTemplate Template, CellCoord World)> IBodiesPort.FallenVisitorsHere(GameSessionOwner session, AreaInventoryMap shown) => FallenVisitorsHere(session, shown);
    void IBodiesPort.RedrawFallen(AreaLoadResult area, int runtimeMap, string entity) => RedrawFallen(area, runtimeMap, entity);
    void IBodiesPort.RedrawFallen(IReadOnlySet<AreaObjectKey> bodies) => _fallen.RedrawFallen(bodies);
    IReadOnlyList<AreaAiNpc> IBodiesPort.MapNpcs() => MapNpcs();
    void IBodiesPort.RecheckFallenBodies() => RecheckFallenBodies();

    private protected Dictionary<(AreaEntryIdentity Entry, int Palette), AreaBodyMoves> _bodyMoves => _bodies._bodyMoves;
    private protected Dictionary<(AreaEntryIdentity Entry, int Palette, int Animation, int Weapon, int Shield), AreaBodyArmedLoad> _armedArts => _bodies._armedArts;
    private protected int _bodyWalkDraws => _bodies._bodyWalkDraws;
    private protected int _npcArmedStandDraws => _bodies._npcArmedStandDraws;
    private protected int _npcArmedWalkDraws => _bodies._npcArmedWalkDraws;
    private protected HashSet<AreaFrameKey> _npcAttackFrames => _bodies._npcAttackFrames;
    private protected Dictionary<string, HashSet<AreaFrameKey>> _npcAttackFramesOf => _bodies._npcAttackFramesOf;
    private protected Dictionary<AreaObjectKey, HashSet<AreaFrameKey>> _sneakFramesOf => _bodies._sneakFramesOf;
    private protected bool _observeStealthDraws { get => _bodies._observeStealthDraws; set => _bodies._observeStealthDraws = value; }
    private protected object? _bodyStyleStamp { get => _bodies._bodyStyleStamp; set => _bodies._bodyStyleStamp = value; }
    private protected Dictionary<string, ViewerBodies.WornCompanion> _wornCompanions => _bodies._wornCompanions;
    private protected Dictionary<AreaObjectKey, AreaDrawCommand> _traitBodies => _bodies._traitBodies;
    private Dictionary<AreaObjectKey, AreaDrawCommand> _wornBodies => _bodies._wornBodies;
    internal static uint TraitArtId(uint old, SessionTraitArt art) => AreaNpcWornArt.TraitArt(old, art);

    private IReadOnlyList<AreaDrawCommand> AnimateCompanions(AreaCompanionGroup group, IReadOnlyList<AreaDrawCommand> commands) => _bodies.AnimateCompanions(group, commands);
    private IReadOnlyList<AreaDrawCommand> AnimateAiMovers(AreaAiHost host, IReadOnlyList<AreaDrawCommand> commands, long now) => _bodies.AnimateAiMovers(host, commands, now);
    private bool AiMoversAnimating(AreaAiHost host, long now) => _bodies.AiMoversAnimating(host, now);
    private IReadOnlyList<AreaDrawCommand> UnmovedArmedBodies(AreaAiHost host, long now) => _bodies.UnmovedArmedBodies(host, now);
    private void NoteRewielded(AreaAiHost host, string npc) => _bodies.NoteRewielded(host, npc);
    private bool WasRewielded(AreaAiHost host, string npc) => _bodies.WasRewielded(host, npc);

    private protected GaitTiming? NpcBodyTiming(string entity, AreaObjectRecord row) => _bodies.NpcBodyTiming(entity, row);
    private AreaVisualRecord? BodyVisualOf(AreaLoadResult area, string entity) => _bodies.BodyVisualOf(area, entity);
    private AreaBodyMoves BodyMovesOf(AreaLoadResult area, AreaVisualRecord visual) => _bodies.BodyMovesOf(area, visual);
    private protected AreaBodyArmedLoad ArmedArt(AreaLoadResult area, AreaVisualRecord visual, string entity, int animation, int weapon, int shield) => _bodies.ArmedArt(area, visual, entity, animation, weapon, shield);
    private AreaAiAttackArt? NpcAttackArt(AreaAiNpc npc, AreaAiAttackArtRequest wanted) => _bodies.NpcAttackArt(npc, wanted);
    private protected AreaFallenLoad ReadFallenPose(AreaLoadResult area, AreaVisualRecord visual, int animation, Arcanum.Simulation.Movement.NeighborDirection facing) => _bodies.ReadFallenPose(area, visual, animation, facing);
    private AreaCreatedCritterArtLoad ReadCritterArt(uint art, AreaLoadResult area, AreaExtraArt extra) => _bodies.ReadCritterArt(art, area, extra);
    private void CloseBodyArchives() => _bodies.CloseBodyArchives();
    private void ResetBodyMoves() => _bodies.ResetBodyMoves();

    private bool SyncTraitBodies() => _bodies.SyncTraitBodies();
    private void RetireTraitBodies() => _bodies.RetireTraitBodies();
    private AreaDrawCommand? PlanBody(AreaObjectKey key) => _bodies.PlanBody(key);
    private void SyncWornBodies(AreaLoadResult area, GameSessionOwner session, IEnumerable<(AreaInventoryMap Map, SessionSeedHolder Holder)> holders) => _bodies.SyncWornBodies(area, session, holders);
    private void RetireWornBodies() => _bodies.RetireWornBodies();
    private void RefreshWornCompanions(AreaCompanionGroup? group) => _bodies.RefreshWornCompanions(group);
    private void RecheckWornCompanions() => _bodies.RecheckWornCompanions();
    private void ForgetWornCompanions() => _bodies.ForgetWornCompanions();
    private (AreaDrawCommand Command, AreaVisualRecord Visual)? DressedCompanion(string entity, AreaObjectRecord row, AreaDrawCommand command, AreaVisualRecord was) => _bodies.DressedCompanion(entity, row, command, was);
    private protected void SyncAreaBodyStyles() => _bodies.SyncAreaBodyStyles();
}
