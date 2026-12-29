using Arcanum.Presentation.Pad;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The HUD of the pad in the client: whether it stands now, its canvas and what it shows. While it stands the original's strips and what goes with them (the vials,
/// the lamps of a round, the frames of the followers, the small windows of a bar the player hid) are not drawn; the player's own F10 is not touched.
/// </summary>
internal sealed class ViewerPadHud(ViewerScene scene, IViewerPadPort client)
{
    // Over the world and under the texts over the heads, the numbers of damage and the bars of life (1).
    private const int Number = 0;
    // Names and lives of companions are not known at once after a load, and no revision tells when they are.
    private const double AskAgain = .25;

    private readonly PadHudMessages _messages = new();
    private (object? Session, long Revision, long Minute, int Lights, IReadOnlyList<string> Messages, long Asked, Godot.Vector2 View)? _stamp;

    /// <summary>The HUD stands in place of the strips, by the last frame.</summary>
    public bool Stands { get; private set; }

    /// <summary>Where the HUD is drawn; null until it first stands.</summary>
    internal PadCanvas? Canvas { get; private set; }

    /// <summary>What is shown now.</summary>
    internal IReadOnlyList<PadElement> Elements { get; private set; } = [];

    /// <summary>Once a frame.</summary>
    /// <param name="asked">The pad plays and the screen shows the HUD.</param>
    /// <param name="seconds">A clock in real time.</param>
    public void Sync(bool asked, double seconds, float opacity)
    {
        _messages.Step(client.Messages, seconds);
        // A change of place and the question whether to quit lie over the world for a moment: the strips do not flash up behind them.
        var stood = Stands;
        Stands = client.HudFits && (asked || Stands && client.HudWaits);
        if (Stands != stood) client.HudChanged();
        if (!Stands || scene.Session is not { } session) { Canvas?.Clear(); return; }
        if (Canvas is null) client.AddLayer(Canvas = new("PadHud", Number));
        var stamp = (ObjectMark.Of(session), session.Version.Revision, session.QueryClockSnapshot().GameTimestampMs / 60_000, client.BarLights.LitMask, _messages.Shown, (long)(seconds / AskAgain), client.ViewSize);
        if (_stamp != stamp)
        {
            _stamp = stamp;
            var facts = PadHudFacts.Read(session, client.HeroCounter(session), client.BarLights, client.HudCompanions(session), client.CombatantName, client.SpellName);
            Canvas.ShowHud(measure => Elements = facts is null ? [] : PadHud.Elements(facts, _messages.Shown, measure));
        }
        Canvas.Stand(opacity);
    }
}
