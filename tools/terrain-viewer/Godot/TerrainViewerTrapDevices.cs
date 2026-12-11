using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// ARC-WORLD-124 (E6-b; ledger IA13, TP2, TP3): the hero's use of a trap device whose slot 1 holds a spell (the timed bombs 15154 and 15193); ARC-WORLD-125 (E6-c): a device whose slot 1 is empty (the script traps,
// items 15100 and 15120) copies its own use script onto a portal, a container or a marker. ARC-DEV-4455: the decisions live in AreaItemAimHost (Arcanum.World); the viewer reads the last uses.
public partial class TerrainViewerApp
{
    /// <summary>The last placement a trap device use made (the smoke and the self-test read it).</summary>
    internal SessionTrapDeviceUse? LastTrapDeviceUse => ItemAimHost.LastTrapDeviceUse;

    /// <summary>The last script trap use (ARC-WORLD-125; the smoke and the self-test read it).</summary>
    internal SessionScriptTrapUse? LastScriptTrapUse => ItemAimHost.LastScriptTrapUse;
}
