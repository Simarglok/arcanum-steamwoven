using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation of a refused raise (ledger R6500-1, R6500-2; stage follow-town, last): the companion dies, others of the town fill the party, and the hero raises it. It stands there free: the group, which
    // moves the free ones that stand off their map data's cell too, holds it as one that does not follow; under the Original rules it says nothing, under Steamwoven the line of the follower limit. ARC_REFUSED_RAISE_CAPTURE (a path prefix) saves both views; they stay local.
    private async Task CheckRefusedRaiseSmokeAsync(string entity)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-COMBAT-6500 refused-raise smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_REFUSED_RAISE_SMOKE_FAILED");
        }
        var (session, capture) = (_areaSession!, System.Environment.GetEnvironmentVariable("ARC_REFUSED_RAISE_CAPTURE"));
        var rules = session.Rules.Mode;
        var speaks = AreaAiHostNow()!.FollowerSpeaks;
        try
        {
            Kill();
            foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
            {
                session.SelectRules(mode);
                if (!session.QueryNpcKilled(entity)) { Require(session.ForceJoinParty(session.Version, entity).Disposition != GameSessionDisposition.Rejected, "it was taken back"); BindAreaCompanions(); Kill(); }
                Fill();
                var said = new List<LoyaltyLines>();
                var host = AreaAiHostNow()!;
                host.FollowerSpeaks = (npc, lines) => { if (npc == entity) said.Add(lines); speaks?.Invoke(npc, lines); };
                FloaterLayer().Bubbles.Clear(); // What it said before it died is not its answer to the raise.
                var raised = session.Heal(session.Version, _combatHost!.Build(session, entity).Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }, healer: SessionSpellCaster.Hero);
                Require(raised.Disposition == GameSessionDisposition.Changed && !session.QueryNpcKilled(entity), $"{mode}: it was raised: {raised.Failure}");
                Require(session.QueryCompanion(entity).Standing == CompanionStanding.Free, $"{mode}: the full party refuses it");
                Require(mode == RuleMode.Original ? said.Count == 0 : said.SequenceEqual([new LoyaltyLines(2700, 2799)]), $"{mode}: what it said: {string.Join(",", said)}");
                SyncAreaCombatBodies();
                Require(session.QueryParty().FollowersWithDead.All(f => f.Entity != entity), $"{mode}: the party order does not hold it");
                Require(AreaAiHostNow() is { } now && now.Tile(entity) is not null && now.Leader(entity) is null, $"{mode}: the AI host has it, without a leader");
                if (capture is not { Length: > 0 }) continue;
                _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                var hudWas = _hud?.Visible ?? false;
                if (_hud is not null) _hud.Visible = false;
                for (var i = 0; i < 6; i++)
                {
                    foreach (var owner in FloaterLayer().Bubbles.Bubbles.Select(b => b.Owner).Where(o => o != entity).ToArray()) FloaterLayer().Bubbles.Remove(owner);
                    FloaterLayer().Redraw();
                    _canvas!.SetAreaMovingBodies(AreaMovingCommands());
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                }
                using var image = GetViewport().GetTexture().GetImage();
                if (_hud is not null) _hud.Visible = hudWas;
                Require(image is not null && image.SavePng($"{capture}-{mode}.png") == Error.Ok, "the view was not saved");
            }
            GD.Print($"ARC-COMBAT-6500 native-smoke refused-raise PASS entity={entity} map={CurrentAreaMap} limit={session.QueryCountedFollowers()}");
        }
        finally { session.SelectRules(rules); if (AreaAiHostNow() is { } host) host.FollowerSpeaks = speaks; }

        // Others of the town up to the limit. One that dislikes the hero leaves again in the frames of a saved view, so the next raise fills the party anew.
        void Fill()
        {
            var limit = session.QueryHeroPartySide()!.MaxFollowers;
            foreach (var template in _companionTemplates.Where(t => t.Entity != entity && t.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(t.Speaker) && !session.QueryCompanion(t.Entity).LedByPc))
            {
                if (session.QueryCountedFollowers() >= limit) break;
                session.JoinParty(session.Version, template.Entity, new(false, PersuasionTraining.None, 8, 0, 1, null, 100, new(-1000, 2001, 2001, 1000), 0, 1, limit), force: false);
            }
            Require(session.QueryCountedFollowers() == limit, $"others fill the party of {limit}: {session.QueryCountedFollowers()}");
            BindAreaCompanions();
        }

        void Kill()
        {
            Require(session.Kill(session.Version, SessionLifeTarget.Critter(entity, new LifeFacts(), LifeState.Unharmed)).Disposition == GameSessionDisposition.Changed, "it was killed");
            SyncAreaCombatBodies();
        }
    }
}
