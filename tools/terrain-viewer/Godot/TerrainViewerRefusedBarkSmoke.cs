using Arcanum.Data.Area;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private const int MuteCritterFlag = 0x2000;

    /// <summary>
    /// A bark that is refused (ledger R6905-1; stage floaters, whose clock and settings the caller holds and restores): a dialog NPC with a persistent line over its head is mute and is asked for a fleeing line. Under the Original rules its
    /// bubble goes and nothing takes its place, under Steamwoven it stays as it was. The hero's own bubble stays in both, and a mute NPC without a bubble gets none. <paramref name="capture"/> (null: none) saves both views.
    /// </summary>
    private async Task RefusedBarkSmokeAsync(GameSessionOwner session, AreaMapRuntime map, string preferred, Action<bool, string> require, Func<string, Task>? capture)
    {
        var talkers = _conversationHost?.Speakers.Where(s => SpeakerPresent(s) && FloaterCell(AreaConversationState.EntityId(s.Row)) is not null).ToArray() ?? [];
        if (talkers.Length == 0) { GD.Print($"native-smoke refused-bark NONE map={_readyMapName} (no dialog NPC stands here)"); return; }
        var speaker = talkers.FirstOrDefault(s => AreaConversationState.EntityId(s.Row) == preferred) ?? talkers[0];
        var entity = AreaConversationState.EntityId(speaker.Row);
        var (layer, rules, hud) = (FloaterLayer(), session.Rules.Mode, _hud!.Visible);
        void Mute(bool on) => require(session.WriteObjectFlag(session.Version, entity, SessionObjectFlagField.Critter, MuteCritterFlag, on, dataHas: false).Disposition == GameSessionDisposition.Changed, $"the mute flag set to {on}");
        AreaSmokePlace(map, AreaSmokeStandable(map, map.Chart.ToChart(new(speaker.WorldX, speaker.WorldY)), 2));
        PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
        Mute(true);
        try
        {
            if (capture is not null) _hud.Visible = false;
            foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
            {
                session.SelectRules(mode);
                layer.Bubbles.Clear();
                AskLine();
                require(layer.Bubbles.Count == 0, $"{mode}: a refused bark of an NPC without a bubble makes none");
                require(Bubble(entity, "The line of the open dialog", dialogLine: true, persistent: true) && Bubble(HeroFloater, "The hero's own line"), "a dialog line over the NPC and a line over the hero");
                var line = layer.Bubbles.Of(entity);
                AskLine();
                require(mode == RuleMode.Original ? layer.Bubbles.Of(entity) is null : line is { Persistent: true } && layer.Bubbles.Of(entity) == line, $"{mode}: the bubble after the refused bark: {layer.Bubbles.Of(entity)?.Text ?? "-"}");
                require(layer.Bubbles.Of(HeroFloater) is not null && layer.LayOutBubbles().Count(b => b.Owner == entity) == (mode == RuleMode.Original ? 0 : 1), $"{mode}: the hero's bubble stays and the NPC's draws only where it stands");
                if (capture is null) continue;
                layer.Redraw();
                await capture($"refused-bark-{mode}");
            }
            GD.Print($"native-smoke refused-bark PASS npc={entity}");
        }
        finally { session.SelectRules(rules); Mute(false); layer.Bubbles.Clear(); layer.Redraw(); _hud.Visible = hud; }

        void AskLine() => SayLine(entity, AreaAiHost.FleeBarkLines, AiSchedulerRules.Pc, refusesFightOrFlee: false);
    }
}
