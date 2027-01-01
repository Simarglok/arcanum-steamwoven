using Arcanum.Data.Area;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// The client's side of the wisps' glow: what ViewerWispGlow asks back, and the old names, which only pass on to it. New code goes into that class.
public partial class TerrainViewerApp : IWispGlowPort
{
    TerrainCanvas? IWispGlowPort.Canvas => _canvas;
    AreaAiHost? IWispGlowPort.AiHost => _aiHost;
    AreaCompanionGroup? IWispGlowPort.AreaCompanions => _areaCompanions;
    Dictionary<AreaObjectKey, AreaCritterPose> IWispGlowPort.CritterPoses(Dictionary<AreaObjectKey, AreaCritterPose> poses) => CritterPoses(poses);

    internal static bool WispGlowOn { get => ViewerWispGlow.On; private protected set => ViewerWispGlow.On = value; }
    private protected IReadOnlyList<AreaRelight.Light> WispRelitLights() => _wispGlow.RelitLights();
}
