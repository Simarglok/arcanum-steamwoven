using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Data.Magic;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// The client's side of the eye candy: what ViewerEyeCandy asks back, and the old names, which only pass on to it. New code of the eye candy goes into ViewerEyeCandy.
public partial class TerrainViewerApp : IEyeCandyPort
{
    bool IEyeCandyPort.SpellMapActive => SpellMapActive;
    AreaSpellDataLoad? IEyeCandyPort.SpellData => _spellData;
    SessionSpellCaster? IEyeCandyPort.SpellCaster => _spellCaster;
    SessionSpellCaster? IEyeCandyPort.SpellCasterNow() => SpellCasterNow();
    int IEyeCandyPort.SpellLogSeen => _spellLogSeen;
    AreaSpellCastMap? IEyeCandyPort.SpellCastMap => _spellCastMap;
    AreaSpellCastMap? IEyeCandyPort.CastHostMap => _castHostMap;
    AreaSpellCastMap? IEyeCandyPort.ShownCastMapNow() => ShownCastMapNow();
    void IEyeCandyPort.EyeCandyNotPlayed(int index, int run, uint play) => EyeCandyNotPlayed(index, run, play);
    bool IEyeCandyPort.EyeCandySoundKnown(int id) => EyeCandySoundKnown(id);
    AreaFireBurner IEyeCandyPort.FireBurnerFor(GameSessionOwner session) => FireBurnerFor(session);
    AreaAiHost? IEyeCandyPort.AreaAiHostNow() => AreaAiHostNow();
    AreaCompanionGroup? IEyeCandyPort.AreaCompanions => _areaCompanions;
    CellCoord? IEyeCandyPort.HeroWorldCell() => HeroWorldCell();
    CellCoord? IEyeCandyPort.LiveCell(GameSessionOwner owner, AreaObjectRecord row) => LiveCell(owner, row);
    CellCoord? IEyeCandyPort.CreatedCell(GameSessionOwner owner, string entity) => CreatedCell(owner, entity);
    TerrainCanvas? IEyeCandyPort.Canvas => _canvas;
    AreaExtraArt? IEyeCandyPort.ExtraArt() => ExtraArt();
    Dictionary<AreaVisualKey, AreaVisualRecord> IEyeCandyPort.ExtraVisuals => _extraVisuals;
    HashSet<string> IEyeCandyPort.GroundReported => _groundReported;
    IReadOnlyDictionary<AreaFrameKey, DecodedAreaFrame> IEyeCandyPort.AreaFrames() => AreaFrames();
    IReadOnlyList<AreaDrawCommand>? IEyeCandyPort.AreaMovingCommands() => AreaMovingCommands();

    private protected List<ViewerEyeCandy.ShownEyeCandy> _eyeCandies => _eyeCandy._eyeCandies;
    private protected Dictionary<AreaObjectKey, AreaDrawCommand> _eyeCandyBodies => _eyeCandy._eyeCandyBodies;
    private protected HashSet<int> _eyeCandyDrawnForSelfTest => _eyeCandy._eyeCandyDrawnForSelfTest;
    private protected AreaEyeCandyHost? _eyeCandyHost => _eyeCandy._eyeCandyHost;
    private protected AreaEyeCandyHost? ShownEyeCandyHost => _eyeCandy.ShownEyeCandyHost;
    private protected AreaEyeCandyHost? EyeCandyHostNow() => _eyeCandy.EyeCandyHostNow();
    private AreaEyeCandyHost? RestoredEyeCandyHost() => _eyeCandy.RestoredEyeCandyHost();

    private protected SpellEyeCandyTable? EyeCandyTable => _eyeCandy.EyeCandyTable;
    private SpellEyeCandyEntry? EyeCandyEntryOf(int entry) => _eyeCandy.EyeCandyEntryOf(entry);
    private protected static EyeCandyParts PartsOf(SpellEyeCandyFlags flags) => ViewerEyeCandy.PartsOf(flags);
    private protected int WeaponFlightSteps(int? weaponPrototype) => _eyeCandy.WeaponFlightSteps(weaponPrototype);

    private CastEyeCandyAnimation StartCastEyeCandy(int run, int spell, long now, out CastEyeCandyAnimation probe) => _eyeCandy.StartCastEyeCandy(run, spell, now, out probe);
    private void EndCastEyeCandy(int run) => _eyeCandy.EndCastEyeCandy(run);
    private CastEyeCandyAnimation? NpcCastEyeCandy(string npc, int spell) => _eyeCandy.NpcCastEyeCandy(npc, spell);
    private void PlayEyeCandy(string obj, int index, int run, uint play = 0, int limit = -1) => _eyeCandy.PlayEyeCandy(obj, index, run, play, limit);
    private bool WeaponEyeCandyAddNow(string owner, int entry, int limit, int rotation) => _eyeCandy.WeaponEyeCandyAddNow(owner, entry, limit, rotation);
    private void TakeEyeCandyEvent(SpellCastEvent entry) => _eyeCandy.TakeEyeCandyEvent(entry);
    private void TakeUnpostedEyeCandy() => _eyeCandy.TakeUnpostedEyeCandy();
    private bool PostsEyeCandyTakenEarly(SpellCastEvent entry) => _eyeCandy.PostsEyeCandyTakenEarly(entry);

    private protected void ProcessAreaEyeCandy() => _eyeCandy.ProcessAreaEyeCandy();
    private void FollowEyeCandyBodies() => _eyeCandy.FollowEyeCandyBodies();
    private protected void ClearEyeCandy(string why) => _eyeCandy.ClearEyeCandy(why);
    private protected CellCoord? EyeCandyCell(GameSessionOwner owner, string obj) => _eyeCandy.EyeCandyCell(owner, obj);

    private int EyeCandyLightCount() => _eyeCandy.EyeCandyLightCount();
    private int EyeCandyLightKey() => _eyeCandy.EyeCandyLightKey();
    private void AddEyeCandyLights(AreaLightingPlan lighting, AreaLocalLighting local, ActorDiagnosticPlacementInput placement, IReadOnlyDictionary<AreaObjectKey, AreaCritterPose> poses,
        IReadOnlySet<AreaObjectKey>? absent, Dictionary<int, StationaryLightFrame> frames, List<StationaryLight> lights, Func<long, long, int, int, bool> near) =>
        _eyeCandy.AddEyeCandyLights(lighting, local, placement, poses, absent, frames, lights, near);
}
