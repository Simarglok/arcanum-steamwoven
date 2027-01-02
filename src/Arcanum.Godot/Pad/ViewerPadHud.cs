using Arcanum.Data.Area;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Session.Launcher;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What <see cref="ViewerPadHud"/> asks of the client.</summary>
internal interface IViewerPadHudPort : IViewerPadFacesPort
{
    /// <summary>The game is one the HUD can tell of, and nothing that only the strips have is open: no typed order, no menu of a follower, no palette.</summary>
    bool StripsMayGo { get; }
    /// <summary>A window of the game, its menu or the list of saves is open.</summary>
    bool WindowOpen { get; }
    /// <summary>Something covers the world for a moment, after which the HUD stands there again.</summary>
    bool HudWaits { get; }
    /// <summary>The HUD came or went: the strips and what goes with them follow in the same frame.</summary>
    void HudChanged();
    AreaBarLights BarLights { get; }
    BarCounter3 HeroCounter(GameSessionOwner session);
    IReadOnlyList<PadHudCompanion> HudCompanions(GameSessionOwner session);
    string CombatantName(SessionCombatant who);
    string SpellName(int spell);
    /// <summary>The order the clock of the strips writes its date in.</summary>
    AreaClockDateOrder DateOrder { get; }
    AreaMessageLog MessageLog { get; }
    Vector2 ViewSize { get; }
    void AddLayer(CanvasLayer layer);
}

/// <summary>
/// The HUD of the pad in the client: whether it stands now, its canvas and what it shows. While it stands the original's strips and what goes with them (the vials,
/// the lamps of a round, the frames of the followers, the small windows of a bar the player hid) are not drawn; the player's own F10 is not touched. The same holds
/// without the HUD wherever the pad has the screen (<see cref="HasScreen"/>), such as in a talk.
/// </summary>
internal sealed class ViewerPadHud(ViewerScene scene, IViewerPadHudPort client)
{
    // Over the world and under the texts over the heads, the numbers of damage and the bars of life (1).
    private const int Number = 0;
    // Names and lives of companions are not known at once after a load, and no revision tells when they are.
    private const double AskAgain = .25;

    // Longer than the device in hand takes to change (ActiveDeviceTracker), after which the keyboard's strips stand anyway.
    private const double Aside = 1;

    private readonly PadHudMessages _messages = new();
    private readonly PadHudRoundTracks _round = new();
    private PadHudFacts? _facts;
    private bool _ordered;
    // The game the pictures of the fighters were made in.
    private ObjectMark? _pictured;
    private double _seconds, _asideUntil = double.NegativeInfinity;
    private (object? Session, long Revision, long Minute, int Lights, IReadOnlyList<string> Messages, long Asked, Vector2 View, IReadOnlyList<PadElement> Slots, GlyphFamily Family, PadLook Look, int Parts, string Told, PadTurnLamps? Lamps, FightMarksChoice Marks)? _stamp;

    // The game whose strip is lit.
    private object? _lit;

    /// <summary>The HUD stands in place of the strips, by the last frame. Who asks for the place or the values of the HUD asks this.</summary>
    public bool Stands { get; private set; }

    /// <summary>The pad's interface has the screen, with the HUD or without it, and lets the world be seen: neither the strips nor anything else of the original's stands there. By the last frame.
    /// Behind a layer that covers the world the strips stay, unseen, since some windows need them.</summary>
    public bool HasScreen { get; private set; }

    /// <summary>A key that works on the strips has brought them back for a moment.</summary>
    internal bool StepsAside => _seconds < _asideUntil;

    /// <summary>The pictures of the slots by their names, for the canvas.</summary>
    internal Func<string, Texture2D?> Picture { get; set; } = _ => null;

    /// <summary>The pictures of those who have a turn.</summary>
    internal ViewerPadFaces? Faces { get; set; }

    /// <summary>The player sees somebody who is in the round.</summary>
    internal Func<SessionCombatant, bool> Sees { get; set; } = _ => true;

    /// <summary>How the player wants the marks of a fight to look.</summary>
    internal Func<FightMarksChoice> Marks { get; set; } = () => FightMarksChoice.Workshop;

    /// <summary>A round made by hand in place of the one of the game.</summary>
    internal Func<PadHudFacts, PadHudFacts>? FactsForSelfTest { get; set; }

    /// <summary>The facts are read again in the next frame.</summary>
    internal void AskForSelfTest() => _stamp = null;

    /// <summary>The kit it is drawn with.</summary>
    internal PadKitPictures? Parts { get; set; }

    /// <summary>Where the HUD is drawn; null until it first stands.</summary>
    internal PadCanvas? Canvas { get; private set; }

    /// <summary>Where the line of prompts is free from: behind what the HUD has at its left end. The strip lies under the line.</summary>
    internal double LineEnd(PadLook look) => !Stands ? 0 : Elements.Where(element => element.Box.Bottom > PadPicture.PromptLine.Y - look.Raise && element.Box.Y < PadPicture.PromptLine.Bottom - look.Raise)
        .Select(element => element.Box.Right + 12).DefaultIfEmpty(0).Max();

    /// <summary>What is shown now, the slots too.</summary>
    internal IReadOnlyList<PadElement> Elements { get; private set; } = [];

    /// <summary>The same without the slots.</summary>
    internal IReadOnlyList<PadElement> Values { get; private set; } = [];

    /// <summary>Once a frame.</summary>
    /// <param name="plays">The pad is in hand and plays by layers.</param>
    /// <param name="layers">The layers on the screen.</param>
    /// <param name="seconds">A clock in real time.</param>
    /// <param name="notice">What stands beside the prompts now.</param>
    /// <param name="look">The size of the text the player chose.</param>
    /// <param name="slots">The slots that stand in view, the same list as long as nothing changed.</param>
    /// <param name="fading">How strongly the empty ones of them are drawn.</param>
    /// <param name="lamps">The points of the turn that runs, with what is chosen; null outside a round.</param>
    public void Sync(bool plays, PadStack layers, double seconds, float opacity, string? notice, IReadOnlyList<PadElement> slots, double fading, GlyphFamily family, PadLook look, PadTurnLamps? lamps)
    {
        _seconds = seconds;
        if (!plays) _asideUntil = double.NegativeInfinity;
        // A change of place, a question over the world, a movie and the cover of a death lie over the world for a while: the strips do not flash up behind them.
        var may = plays && seconds >= _asideUntil && client.StripsMayGo;
        var stands = may && !client.WindowOpen && (layers.ShowsHud || Stands && client.HudWaits);
        Stand(stands, stands || may && (layers.OverWorld || HasScreen && client.HudWaits));
        if (!plays) _messages.Forget();
        _messages.Step(client.MessageLog, seconds, notice, Stands, HasScreen && !Stands);
        Canvas?.InGame(ObjectMark.Of(scene.Session));
        if (!Stands || scene.Session is not { } session) { Canvas?.Clear(); _round.Clear(); _stamp = null; return; }
        if (Canvas is null) client.AddLayer(Canvas = new("PadHud", Number) { Picture = Picture, Parts = Parts });
        var marks = Marks();
        var stamp = (ObjectMark.Of(session), session.Version.Revision, session.QueryClockSnapshot().GameTimestampMs / 60_000, client.BarLights.LitMask, _messages.Shown, (long)(seconds / AskAgain), client.ViewSize, slots, family, look, Parts?.Count ?? 0, string.Join('|', Canvas.Strip?.Run.Tells ?? []), lamps, marks);
        Faces?.Step(seconds, PadPicture.Place(client.ViewSize.X, client.ViewSize.Y).Scale);
        var changed = _stamp != stamp;
        if (changed || _round.Moves)
        {
            _stamp = stamp;
            var told = Canvas.Strip?.Run.Tells ?? [];
            // While only an accent runs the facts are those of its first frame.
            if (changed) _facts = PadHudFacts.Read(session, client.HeroCounter(session), client.BarLights, client.HudCompanions(session), client.CombatantName, client.SpellName, client.DateOrder, Sees, ViewerPadFaces.NameOf) is { } read
                ? read with { Tells = told, Takes = lamps?.Takes ?? 0, Cue = lamps?.Cue ?? 0, Way = lamps?.Way ?? 0, Act = lamps?.Act, Most = lamps?.Most ?? 0 } : null;
            if (changed && _facts is not null && FactsForSelfTest is { } other) _facts = other(_facts);
            var facts = _facts;
            // The pictures of the last fight go before those of this one are made.
            // So do those of another game: a load may lead from one fight into the next.
            var game = stamp.Item1;
            if (facts is { Order.Count: > 0 } && (!_ordered || _pictured != game)) { Faces?.Clear(); _pictured = game; }
            _ordered = facts is { Order.Count: > 0 };
            var round = _round.Step(facts, marks, PadKitFiles.Theme, seconds * 1000);
            // What burns of the strip is drawn by its light, which moves.
            Canvas.ShowHud(measure =>
            {
                Elements = [.. Values = facts is null ? [] : PadHud.Elements(facts, _messages.Shown, measure, look, round), .. slots];
                return Canvas.LightsStrip ? [.. Elements.Select(element => element.Role is "strip.lamp" or "strip.line" ? element with { Part = 0 } : element)] : Elements;
            }, family, look);
            Canvas.LightStrip(Values, session.QueryHeroExperience(), _lit != stamp.Item1);
            _lit = stamp.Item1;
        }
        Canvas.Stand(opacity, (float)fading);
    }

    internal AreaObjectKey? KeyOf(SessionCombatant who) => client.KeyOf(who);
    internal bool Accompanies(SessionCombatant who) => client.Accompanies(who);
    internal ViewerPadFaces FacesIn(ViewerPadWorld world) => new(client, world);

    /// <summary>A key that works on the strips was pressed: they are back at once, before the keyboard counts as the device in hand.</summary>
    public void StepAside()
    {
        if (!HasScreen) return;
        _asideUntil = _seconds + Aside;
        Stand(false, false);
    }

    /// <summary>A message the log shows and does not keep.</summary>
    public void Tell(AreaMessageEntry entry) => _messages.Tell(entry);

    private void Stand(bool stands, bool hasScreen)
    {
        if (Stands == stands && HasScreen == hasScreen) return;
        (Stands, HasScreen) = (stands, hasScreen);
        client.HudChanged();
    }
}
