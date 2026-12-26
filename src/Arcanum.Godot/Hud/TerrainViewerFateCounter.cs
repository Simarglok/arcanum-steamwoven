using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-4193: the top bar's fate point counter (BarCounterRules.FateCounterText). The original rewrites it on the bar refresh and the load; here it follows the
// session's revision, which moves on every fate point change, so a frame with the same stamp does nothing.
public partial class TerrainViewerApp
{
    private protected AreaFateCounterView? _fateCounterView;
    private (ObjectMark, long, object?)? _fateCounterStamp;
    private protected bool _fateCounterOffForSelfTest;

    /// <summary>Per frame while the bars show: the fate counter ("00" at zero; hidden without a hero, where the original does not call its writer).</summary>
    private void SyncFateCounter()
    {
        if (_gameBarPanel is null) return;
        if (_fateCounterView is null)
        {
            _fateCounterView = new AreaFateCounterView { Visible = false };
            _gameBarPanel.AddPart(AreaBarStrip.Top, _fateCounterView);
        }
        if (_areaSession is not { } session || session.QueryHeroFate() is not { } fate || _fateCounterOffForSelfTest)
        {
            _fateCounterStamp = null;
            if (_fateCounterView.Visible) _fateCounterView.Visible = false;
            return;
        }
        var font = TextFonts()?.Bar;
        var stamp = (ObjectMark.Of(session), session.Version.Revision, (object?)font);
        if (_fateCounterStamp is { } known && known.Equals(stamp))
        {
            if (!_fateCounterView.Visible) _fateCounterView.Visible = true;
            return;
        }
        _fateCounterStamp = stamp;
        _fateCounterView.Bind(BarCounterRules.FateCounterText(fate.Points), font);
        _fateCounterView.Visible = true;
    }
}
