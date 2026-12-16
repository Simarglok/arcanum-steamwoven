using Arcanum.Data.Audio;
using Arcanum.Data.Maps;
using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAudioScheme.cs; the game names none of them.
public partial class ViewerToolsApp
{
    private void Execute(SchemeCommand command, SoundCatalog catalog, GameSessionOwner session) =>
        Execute(command, catalog, _schemeVoices, session.QueryClockSnapshot().Hour, session);
}
