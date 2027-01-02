using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// A part of the stage "pad-turn": everybody the hero sees stands in the order of the turns with a picture of his own, one he does not see is not there and nothing tells of him, and the panel of the points says what the plan takes.
    /// With ARC_PAD_TURN_CAPTURE it saves every style of the order and of the points with twelve long names, at rest, in the middle of its motion and in another's turn.
    /// </summary>
    /// <param name="step">So many seconds pass for the pad, and it has shown that moment: the clock stands still for one more frame, as the HUD follows in the frame after.</param>
    private async Task PadFightOrderAsync(string look, Func<int, Task> go, Func<double, Task> step, Func<string, Task> picture, bool capture)
    {
        var (hud, settings, sees) = (_pad.Hud, _launcherSettings, _pad.Hud.Sees);
        PadElement? Of(string id) => hud.Elements.FirstOrDefault(element => element.Id == id);
        var round = _areaSession!.QueryCombatRound()!;
        var seen = round.Participants.Count(sees);
        PadTurnRequire(seen > 1 && Of("order 1 name") is { Text: "Your turn", Marked: true } && hud.Elements.Count(element => element.Kind == PadElementKind.Face) == Math.Min(4, seen),
            $"{look}: {seen} of {round.Participants.Count} are seen and stand in the order: {PadHudTexts}");
        foreach (var face in hud.Elements.Where(element => element.Kind == PadElementKind.Face))
            PadTurnRequire(face.Picture is { } name && (hud.Faces!.Picture(name) is { } made && made.GetWidth() > 0 || name.Contains("hero", StringComparison.Ordinal) && _areaSession.QueryHero()!.Portrait <= 0), $"{look}: {face.Id} has the picture {face.Picture}");
        PadTurnRequire(_pad.Turn.Lamps is { Takes: > 0, Way: > 0, Most: > 0 } lamps && Of("turn words") is { } words && words.Text.StartsWith($"Move {lamps.Way}", StringComparison.Ordinal), $"{look}: the panel tells the plan {_pad.Turn.Lamps}: {PadHudTexts}");
        try
        {
            hud.Sees = who => who.IsHero;
            await go(8);
            PadTurnRequire(Of("order 1 name") is not null && Of("order 2 name") is null && Of("order more") is null, $"{look}: who is not seen is not missed: {PadHudTexts}");
            hud.Sees = sees;
            await go(8);
            PadTurnRequire(Of("order 2 name") is not null, $"{look}: he is seen again: {PadHudTexts}");
            // Somebody is not seen because the camera looks elsewhere: then only the hero's own sight counts.
            ((IViewerPadTurnPort)this).MoveView(new(6000, 0));
            await go(4);
            foreach (var who in round.Participants.Where(who => !who.IsHero))
            {
                var (key, hero) = (((IViewerPadFacesPort)this).KeyOf(who), _aiHost?.HeroSees(who.Entity!));
                PadTurnRequire(key is not { } body || !_canvas!.AreaBodyOpen(body), $"{look}: {who.Entity} is out of the view");
                PadTurnRequire(hud.Accompanies(who) ? sees(who) : !sees(who) || hero == true, $"{look}: {who.Entity} from far away: in the order {sees(who)}, a companion {hud.Accompanies(who)}, the hero sees him {hero}");
            }
            ((IPadWorldHost)this).CentreView();
            await go(8);
            // The accent of a new turn runs and ends by itself, in every style.
            foreach (var style in new[] { "36", "36b", "37", "37a" })
            {
                _launcherSettings = _launcherSettings with { FightMarks = FightMarksChoice.Workshop.With(FightMark.Order, style) };
                await go(8);
                var lit = style[..2] == "36" ? "order line" : "order light";
                var full = Of(lit)!.Colour.A;
                hud.FactsForSelfTest = facts => facts with { Order = [.. facts.Order.Skip(1), facts.Order[0]] };
                hud.AskForSelfTest();
                await step(.01);
                var begun = Of(lit)!.Colour.A;
                await go(4);
                PadTurnRequire(begun < full && Of(lit)!.Colour.A == full, $"{look}: {style}: the light of a new turn goes from {begun} to {Of(lit)!.Colour.A} of {full}");
                hud.FactsForSelfTest = null;
                hud.AskForSelfTest();
            }
            await go(8);
            if (!capture) return;
            await PadOrderPicturesAsync(step, picture);
        }
        finally { (hud.Sees, hud.FactsForSelfTest, _launcherSettings) = (sees, null, settings); }
        hud.AskForSelfTest();
        await go(4);
    }

    private async Task PadOrderPicturesAsync(Func<double, Task> step, Func<string, Task> picture)
    {
        var hud = _pad.Hud;
        var pictures = _pad._world.Things.Where(thing => thing is { Kind: Arcanum.World.PadNearKind.Person, Dead: false }).Select(thing => KnownObjects()?.CritterOf(thing.Key)).OfType<string>()
            .Concat(_areaSession!.QueryCombatRound()!.Participants.Select(who => who.Entity).OfType<string>()).Distinct().Select(npc => ViewerPadFaces.NameOf(SessionCombatant.Critter(npc))).ToArray();
        string[] names = ["Hero", "Ailing Wolf", "The Keeper of the Lighthouse", "Gilbert Bates", "Bandit"];
        PadFightTurn Turn(int i) => new(names[i % names.Length], i == 0, Picture: i == 0 ? ViewerPadFaces.NameOf(SessionCombatant.Hero) : pictures.Length == 0 ? null : pictures[i % pictures.Length]);
        PadFightTurn[] From(int first) => [.. Enumerable.Range(first, 4).Select(i => Turn(i % names.Length))];
        // Short frames, so that a picture is taken in the middle of an accent of 60 ms.
        async Task Shown(Func<PadHudFacts, PadHudFacts> facts, params double[] steps)
        {
            hud.FactsForSelfTest = facts;
            hud.AskForSelfTest();
            foreach (var seconds in steps) await step(seconds);
        }
        foreach (var (order, points) in new[] { ("36", "38"), ("36b", "38b"), ("37", "39"), ("37a", "38") })
        {
            _launcherSettings = _launcherSettings with { FightMarks = FightMarksChoice.Workshop.With(FightMark.Order, order).With(FightMark.Points, points) };
            PadHudFacts Mine(PadHudFacts facts) => facts with { Points = 16, Most = 16, Takes = 0, Way = 0, Acting = null, Order = From(0), OrderMore = 8, OrderActs = true };
            var style = $"{order}-{points}";
            // The lamps that were left before the plan changed still burn, and only then.
            void Accent(bool runs, string when) => PadTurnRequire(runs == hud.Elements.Any(element => element.Id.EndsWith(" before", StringComparison.Ordinal)), $"{style} {when}: the accent of the lamps");
            await Shown(facts => Mine(facts) with { Takes = 12, Way = 7, Act = "Strike" }, .5, .5, .5, .5);
            Accent(false, "rest");
            await picture($"order-{style}-rest");
            await Shown(Mine, .5, .5);
            await Shown(facts => Mine(facts) with { Takes = 12, Way = 7, Act = "Strike" }, .01, .025);
            Accent(points != "39", "plan-moving");
            await picture($"order-{style}-plan-moving");
            await Shown(facts => Mine(facts) with { Takes = 18, Way = 14, Act = "Strike" }, .5, .5);
            Accent(false, "short");
            await picture($"order-{style}-short");
            PadHudFacts Other(PadHudFacts facts) => Mine(facts) with { Points = null, Acting = names[2], Cue = 2, Order = From(2) };
            await Shown(Other, .01, .03);
            await picture($"order-{style}-turn-moving");
            await Shown(Other, .5, .5);
            await picture($"order-{style}-another");
        }
    }
}
