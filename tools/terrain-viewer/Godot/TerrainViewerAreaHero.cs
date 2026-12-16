using Arcanum.Scripting.GlobalFlags;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-WORLD-027: with --hero the AREA session starts as that original pre-made hero (read during the background load):
// the session's player character, gold and starting kit, the hero's main-menu flag, and the hero's own DLG facts in
// conversations. The status line names the hero; without --hero it says the diagnostic PC profile is in use.
public partial class TerrainViewerApp
{
    private (Arcanum.Session.GameSessionOwner Session, long Revision, string Text)? _heroStatus;

    private string HeroStatusText()
    {
        if (_areaSession is not { } session) return "";
        if (_heroStatus is not { } cached || !ReferenceEquals(cached.Session, session) || cached.Revision != session.Version.Revision)
            _heroStatus = cached = (session, session.Version.Revision, AreaStartingHero.Summary(session));
        return " | " + cached.Text;
    }
}
