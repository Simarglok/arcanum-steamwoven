using Arcanum.Data.Audio;
using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerHeroDeath.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>A test's or smoke's cleanup: drops a death in any stage with its screen and sounds.</summary>
    private void StopHeroDeath()
    {
        StopDeathSound(ref _deathVoice); StopDeathSound(ref _deathMusic);
        _heroDeathPanel?.Close();
        _endGameAsked = false;
        _heroDeath.Stop(_heroDeathHost?.HeroDead ?? false);
    }
}
