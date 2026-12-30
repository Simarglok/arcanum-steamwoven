using Arcanum.Data.Characters;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private const int DominateWillSpell = 39;

    // Native observation of ARC-AI-6761 (the end of stage follow-town): the hero casts Dominate Will on a dialog NPC of the town. In the next frame it is in the companion group with no dialog opened, it follows the hero who walks away
    // from it, and when the spell ends the AI host runs it. The rules are the headless QuestScenarioSpokenFollowerRealDataTests. ARC_DOMINATED_CAPTURE=PREFIX saves the view the walk ends in.
    private async Task CheckDominatedSpeakerSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-AI-6761 dominated-speaker smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_DOMINATED_SPEAKER_SMOKE_FAILED");
        }
        var session = _areaSession!; var grid = (AreaGridSession)_worldActor.Session!;
        var map = new AreaMapRuntime(_readyArea!.Snapshot, grid.Snapshot, grid.Chart);
        var (simulatedFocus, focused, testTime, aiBefore) = (_worldFocusSimulationForSelfTest, _worldFocused, _worldTestTime, _aiForSmoke);
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        try
        {
            var reachable = SmokeReachable(grid).Order.ToArray();
            // The two NPCs of the issue first, then any other: one the hero can stand beside and walk away from.
            var found = _companionTemplates.Where(t => t.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(t.Speaker) && session.QueryCompanion(t.Entity).Standing == CompanionStanding.Free && !Held(t.Entity))
                .OrderBy(t => t.Speaker.ScriptId is 1039 ? 0 : t.Speaker.ScriptId is 1961 ? 1 : 2).ThenBy(t => t.Entity, StringComparer.Ordinal)
                .Select(t => (Template: t, Beside: Near(t.HomeOrigin, 1, 1), Far: Near(t.HomeOrigin, 7, 9))).FirstOrDefault(p => p.Beside is not null && p.Far is not null);
            Require(found.Template is not null, "the town has a free dialog NPC the hero can stand beside");
            var (template, beside, far) = (found.Template!, found.Beside!.Value, found.Far!.Value);
            var entity = template.Entity;
            CellCoord? Near(CellCoord cell, int least, int most) =>
                reachable.Where(c => FollowDistanceRules.Distance(c, cell) is var d && d >= least && d <= most).Select(c => (CellCoord?)c).FirstOrDefault();

            HeroRunsHost()?.LoseAll("SMOKE_DOMINATED_SPEAKER");
            AreaSmokePlace(map, beside);
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            // The spell asks a willpower the smoke's hero may not have.
            session.AddHeroEffect(session.Version, new(399, [new EffectChange(EffectAttributeKind.Stat, (int)CharacterStat.Willpower, EffectChangeOperator.Add, 12)]), EffectCause.Item);
            // The first tick of the cast smoke's clock jumps ahead; it is taken before the cast.
            for (var i = 0; i < 4; i++) SpellSmokeTick();
            var cast = CastByScriptAsHero(entity, DominateWillSpell, free: true, unresistable: true);
            for (var i = 0; i < 400 && !Follows(entity); i++) { SpellSmokeTick(); SmokeTickHeroRuns(); ProcessEyeCandyCallbacks(); }
            Require(Follows(entity), $"the spell made it the hero's follower: {cast}, {_spellNotice}");
            Require(!ConversationOpen, "no dialog is open");
            AreaSmokeFrame();
            var held = Held(entity);
            // The hero walks: a placement would build the group again by itself.
            HeroRunsHost()?.LoseAll("SMOKE_DOMINATED_SPEAKER");
            Require(HeroRequests.Apply(new WalkRequest(far, Ctrl: false)).Outcome == HeroRequestOutcome.Done, $"the hero walks to {far}");
            for (var frames = 0; frames < 600 && (Hero() is not { Phase: MovementPhase.Settled } pc || pc.CommittedCell != far); frames++) { SpellSmokeTick(); AreaSmokeFrame(); }
            Require(Hero()?.CommittedCell == far, $"the hero walked away to {far}: {Hero()?.CommittedCell}");
            for (var frames = 0; frames < 600 && (Body(entity) is not { } body || body.State.Phase != MovementPhase.Settled || FollowDistanceRules.Distance(body.State.CommittedCell, far) > FollowDistanceRules.Range); frames++) AreaSmokeFrame();
            await Show();
            GD.Print($"ARC-AI-6761 dominated-speaker walk script={template.Speaker.ScriptId} home={template.HomeOrigin.X},{template.HomeOrigin.Y} hero={far.X},{far.Y} body={Body(entity)?.State.CommittedCell} group={held}");
            Require(held, "it has a body in the companion group in the next frame: " + _areaCompanions?.Status());
            _aiForSmoke = true; // off for the walk: the people of the town would turn on the caster and the NPC would fight, not follow
            Require(AreaAiHostNow() is { } host && host.RunCompanions.Contains(entity), "the AI host runs it as a companion");
            var stands = Body(entity)!.State.CommittedCell;
            Require(stands != template.HomeOrigin && FollowDistanceRules.Distance(stands, far) <= FollowDistanceRules.Range, $"it followed the hero: {template.HomeOrigin} -> {stands}, hero {far}");
            var bound = _areaCompanions;
            for (var i = 0; i < 5; i++) AreaSmokeFrame();
            Require(ReferenceEquals(bound, _areaCompanions), "an unchanged party builds no new group");

            SpellCasterNow()!.EndMaintainedSpells(SessionSpellCaster.Hero);
            for (var i = 0; i < 4; i++) SpellSmokeTick();
            AreaSmokeFrame();
            Require(!Follows(entity), "the spell is over");
            Require(AreaAiHostNow() is { } after && (after.RunCompanions.Contains(entity) || after.Scene.Npcs.Any(n => n.Entity == entity)) && !after.Scene.LedOut.Contains(entity), "the AI host runs it after the spell");
            GD.Print($"ARC-AI-6761 native-smoke dominated-speaker PASS script={template.Speaker.ScriptId} from={template.HomeOrigin.X},{template.HomeOrigin.Y} to={stands.X},{stands.Y} map={CurrentAreaMap}");
        }
        finally
        {
            _aiForSmoke = aiBefore; if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
        }

        bool Follows(string entity) => session.QueryParty().Followers.Any(f => f.Entity == entity);
        bool Held(string entity) => Body(entity) is not null;
        MovementState? Hero() => (_worldActor.Session as AreaGridSession)?.State;
        IGridSession? Body(string entity) => _areaCompanions?.Companions.FirstOrDefault(c => c.Entity == entity)?.Grid;

        async Task Show()
        {
            if (System.Environment.GetEnvironmentVariable("ARC_DOMINATED_CAPTURE") is not { Length: > 0 } capture) return;
            var hudWas = _hud?.Visible ?? false;
            if (_hud is not null) _hud.Visible = false;
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            PublishWorldSelection();
            for (var i = 0; i < 3; i++) { _canvas!.SetAreaMovingBodies(AreaMovingCommands()); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudWas;
            Require(image is not null && image.SavePng(capture + ".png") == Error.Ok, "the view was not saved");
        }
    }
}
