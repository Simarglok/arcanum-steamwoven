using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Reaction;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>What is wrong with the marks at the target of the pad: a critter or trap has the original's two rings in their art and colour of the moment, any other thing the lower ring in white over it and the bright draw, and the pad draws no ring of its own.</summary>
    private string? PadRingFault(AreaObjectKey key)
    {
        var (self, canvas) = (key == TerrainCanvas.ActorSentinel, _canvas!);
        var type = self ? AreaHoverRingRules.FirstRingType : HoverIndex()!.Row(key).Type;
        var arts = AreaHoverRingRules.TargetArts(type, HeroInCombatMode);
        var plain = _pad.Canvas!.Marks.Any(mark => mark.Kind == PadMarkKind.Ring);
        if (HoverRingContent()?.Art(arts.Over) is null) return plain ? null : "without the art of the ring the pad draws its own, and there is none";
        if (plain) return "the pad draws a ring of its own";
        if (canvas.AreaRing is not { } ring || ring.Target != key) return $"the ring is at {canvas.AreaRing?.Target.SourceIndex}, not at {key.SourceIndex}";
        var reaction = type == AreaHoverRingRules.NpcType && HoverEntity(key) is { } entity ? _aiHost?.StandardReaction(entity) : null;
        var colour = AreaHoverRingRules.Colour(type, reaction, HoverRingContent()!.Colours);
        if (ring.Colour != colour) return $"its colour is {ring.Colour}, not {colour}";
        var drawn = canvas.AreaRingDrawnForSelfTest();
        var seen = (drawn.Under?.Visual.SourceIndex / 64 ?? 0, drawn.Over?.Visual.SourceIndex / 64 ?? 0);
        if (seen != arts) return $"it is drawn from {seen}, not from {arts}";
        AreaObjectKey? lit = !self && AreaHoverWindow.Highlighted(HoverIndex()!.Row(key)) ? key : null;
        return canvas.AreaHighlight == lit ? null : $"the bright draw is at {canvas.AreaHighlight?.SourceIndex}";
    }

    /// <summary>The part of the stage "pad-target" for the ring: while the target stays the same its ring takes the colour of each of the seven reactions and in combat mode the ring of the attack. With pictures it also stands at a companion and a chest.</summary>
    /// <param name="stand">Puts the hero beside a thing of the map and makes it the target.</param>
    private async Task PadRingsAsync(AreaObjectKey talker, IReadOnlyList<AreaObjectRecord> rows, Func<AreaObjectRecord, Task<bool>> stand, Func<int, Task> frames, Func<string, Task>? picture, Action<bool, string> require)
    {
        var (session, ai) = (_areaSession!, _aiForSmoke);
        string? joined = null;
        async Task Ringed(string what, AreaObjectKey key)
        {
            for (long until = 0; (_pad.MarkedTarget != key || PadRingFault(key) is not null) && SmokeWaiting(ref until);) await frames(1);
            require(_pad.MarkedTarget == key && PadRingFault(key) is null, $"ring, {what}: {PadRingFault(key)}");
            if (picture is not null) await picture("ring-" + what);
        }
        try
        {
            _aiForSmoke = true;
            for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await frames(1);
            var (host, npc) = (AreaAiHostNow()!, HoverEntity(talker)!);
            var before = host.StandardReaction(npc)!.Value;
            var colours = new List<string>();
            foreach (var reaction in new[] { 120, 90, 70, 50, 30, 10, -20 })
            {
                host.ScriptReaction(npc, reaction, set: true);
                var category = ReactionRules.Category(host.StandardReaction(npc)!.Value);
                await Ringed($"{(int)category}-{category}", talker);
                colours.Add($"{category} {_canvas!.AreaRing?.Colour}");
            }
            require(colours.Select(colour => colour[colour.IndexOf(' ')..]).Distinct().Count() > 1, "ring: seven reactions: " + string.Join(", ", colours));
            GD.Print("pad-target rings " + string.Join(", ", colours));
            ToggleCombatMode();
            await Ringed("attack", talker);
            ToggleCombatMode();
            host.ScriptReaction(npc, before, set: true);
            await Ringed("peace", talker);
            if (picture is null) return;
            foreach (var chest in rows.Where(row => AreaHoverWindow.Kind(row.Type) == AreaHoverWindowKind.Container).OrderBy(row => HoverIndex()!.Name(row.Key)?.Contains("Chest", StringComparison.OrdinalIgnoreCase) == true ? 0 : 1).Take(12))
                if (await stand(chest)) { await Ringed("chest", chest.Key); break; }
            if (_companionTemplates.FirstOrDefault(t => t.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(t.Speaker) && session.QueryCompanion(t.Entity).Standing == CompanionStanding.Free) is not { } friend) return;
            require(session.ForceJoinParty(session.Version, friend.Entity).Disposition != GameSessionDisposition.Rejected, "the companion joined");
            joined = friend.Entity;
            if (await stand(friend.Speaker.Row)) await Ringed("companion", friend.Speaker.Row.Key);
        }
        finally
        {
            if (joined is not null) { session.LeaveParty(session.Version, joined, new PartyLeave(Force: true)); BindAreaCompanions(); PublishWorldSelection(); }
            if (HeroInCombatMode) ToggleCombatMode();
            _aiForSmoke = ai; RetireAiHost(); _aiHostStamp = null;
        }
    }
}
