using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The written things that come to the hero: one that A held takes is read as soon as it is his, and one that a talk or a script gave him is named for a while, so that Menu held can read it. Taken and read are they by the rules of the game,
/// as by a press in the world and by the button Read of the bag; when it refuses one of the two, it tells why itself.
/// </summary>
internal sealed class ViewerPadPapers(ViewerScene scene, IViewerPadChoicePort game, ViewerPad pad, ViewerPadWorld world)
{
    /// <summary>For so many seconds the plate of what was given stands.</summary>
    internal const double Stands = 9;
    // The hero stopped on his way, or what he was sent for is not his: nothing that comes later is meant.
    private const double Waits = 2;
    // The heartbeat of every NPC revises the session, so the things of the hero are not looked through at each revision.
    private const double LooksAgain = .1;
    // What came in a window of the game, as from a chest, may be seen only after it closed.
    private const double After = .3;

    private readonly HashSet<string> _known = new(StringComparer.Ordinal);
    private (object Session, long Revision)? _stamp;
    private (string Item, string Name, double? Until)? _given;
    // A press on a written thing in the world comes next, runs, and is to be followed by the reading.
    private bool _armed, _takes, _reads;
    private double _rests, _looked, _elsewhere = double.NegativeInfinity;

    /// <summary>What was given and can be read by a hold now.</summary>
    public string? Given => _given is { Until: { } until } given && pad.ControllerNow < until && pad.Controllers.Settings.Preferences.Holds == PadHoldMode.Hold ? given.Name : null;

    /// <summary>The press that follows is that of A held.</summary>
    public void WillRead() => _armed = true;

    /// <summary>The player pressed on a target.</summary>
    public void Pressed(bool paper) => (_armed, _takes, _reads, _rests) = (false, paper, paper && _armed, 0);

    public void Stopped() => (_takes, _reads) = (false, false);

    public void ReadGiven()
    {
        if (_given is not { } given) return;
        _given = null;
        Read(given.Item);
    }

    private void Read(string item)
    {
        var used = game.ItemAim.UseInHand(item, AreaItemUseSource.UseIcon, shift: false);
        if (used.After is { } after) after(); else if (used.Message.Length > 0) pad.Tell(used.Message);
    }

    /// <summary>Once a frame, on every screen.</summary>
    public void Step(double seconds)
    {
        // The press of A held follows in the same moment, or there was none: in a turn he may only go nearer.
        _armed = false;
        if (scene.Session is not { } session) { _stamp = null; return; }
        var clock = pad.ControllerNow;
        var inWorld = pad.Layers.Screen is PadLayer.World or PadPages.Turn;
        if (_given is { Until: null } waits && inWorld && pad.Plays) _given = waits with { Until = pad.ControllerNow + Stands };
        var gives = inWorld || pad.Layers.Screen == PadPages.Of(InterfaceMode.Dialog);
        if (!gives) _elsewhere = clock;
        _rests = _takes && !world.HeroWalks ? _rests + seconds : 0;
        if (_rests > Waits) Stopped(); else if (!inWorld) _reads = false;
        var stamp = (ObjectMark.Of(session), session.Version.Revision);
        if (_stamp == stamp || Equals(_stamp?.Session, stamp.Item1) && Math.Abs(clock - _looked) < LooksAgain) return;
        _looked = clock;
        var another = _stamp is not { } was || !Equals(was.Session, stamp.Item1);
        _stamp = stamp;
        var now = Papers(session);
        if (another) (_given, _takes, _reads) = (null, false, false);
        else if (now.FirstOrDefault(item => !_known.Contains(item)) is { } came) Came(came, gives && Math.Abs(clock - _elsewhere) > After);
        _known.Clear();
        _known.UnionWith(now);
        if (_given is { } given && !_known.Contains(given.Item)) _given = null;
    }

    private void Came(string item, bool given)
    {
        var (takes, reads) = (_takes, _reads);
        (_takes, _reads) = (false, false);
        if (reads && pad.Plays) Read(item);
        // What he took himself, in the world or in a window, needs no word. A label of ours for a thing without a name is none.
        else if (!takes && given && pad.Plays) _given = (item, game.ItemAim.NameOf(item) is var name && name.StartsWith('[') ? string.Empty : name, null);
    }

    private static List<string> Papers(GameSessionOwner session) =>
        [.. session.QueryHeroKit().Where(item => item.Kind.Type == SessionItemType.Written).Select(item => item.Entity), .. session.QueryPcInventory().Where(item => item.Kind.Type == SessionItemType.Written).Select(item => item.Entity),
            .. session.QueryMadeItems().Where(item => item.Kind.Type == SessionItemType.Written).Select(item => item.Entity)];
}
