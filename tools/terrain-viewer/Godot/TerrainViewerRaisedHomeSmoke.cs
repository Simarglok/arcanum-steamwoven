using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation of ARC-COMBAT-6497 (stage follow-town, after the fallen-home check whose companion lies dead on its home map): the hero raises it there by the spell, and once more by the scroll. In the frame of the raise it is
    // in the companion group on the cell it lay on and the AI host runs it as a companion; then it follows the hero and is attacked by a click as before.
    private const int ResurrectSpell = 64, ResurrectScroll = 11123; // The number a script gives: the item kind holds it plus 20 (11143).

    private void CheckRaisedCompanionHomeSmoke(string entity, CellCoord died)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-COMBAT-6497 raised-home smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_RAISED_HOME_SMOKE_FAILED");
        }
        var session = _areaSession!;
        var (simulatedFocus, focused, testTime) = (_worldFocusSimulationForSelfTest, _worldFocused, _worldTestTime);
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; SelectSimulatedPadForSelfTest();
        try
        {
            var other = JoinOther();
            // The raise asks the companion's follow check, which refuses a hero far below its level.
            for (var i = 0; i < 40 && session.QueryHeroExperience() is { Level: < 12 } now; i++) session.AwardHeroExperience(session.Version, Math.Max(2000, (now.ToNextLevel ?? 0) * 4 / 3 + 1));
            Require(session.QueryHeroExperience() is { Level: >= 12 }, $"the hero is of level 12: {session.QueryHeroExperience()?.Level}");
            Raise("spell", () => CastByScriptAsHero(entity, ResurrectSpell, free: true, unresistable: true));
            var lay = Follows("spell", other);
            // The other companion walked since its cell was last recorded: the group built again at the death leaves it where it stands.
            for (var i = 0; i < 600 && CellOf(other) == RecordedCell(other); i++) AreaSmokeFrame();
            var stood = CellOf(other);
            Require(stood != RecordedCell(other), $"the other companion walked off its recorded cell {stood}");
            Require(session.Kill(session.Version, SessionLifeTarget.Critter(entity, new LifeFacts(), LifeState.Unharmed)).Disposition == GameSessionDisposition.Changed, "it was killed again");
            SyncAreaCombatBodies();
            Require(!Held(), "dead again, it left the group");
            Require(CellOf(other) == stood, $"the other companion stays where it walked to, {stood}: {CellOf(other)}");
            died = lay;
            Raise("scroll", () =>
            {
                var made = UseScriptHost(_readyArea!.Snapshot)?.GiveHeroPrototypeItem(ResurrectScroll, _inventoryHost!.InsertCheck);
                var scroll = made is { Disposition: GameSessionDisposition.Changed, Item: { } item } ? item : "";
                Require(scroll.Length > 0, $"the hero got the scroll: {made?.Failure}");
                CastSpell(ResurrectSpell, entity, Arcanum.Simulation.Magic.SpellLocation.None, scroll);
                return "scroll " + scroll + ": " + _spellNotice;
            });
            Follows("scroll", other);
            GD.Print($"ARC-COMBAT-6497 native-smoke raised-home PASS entity={entity} map={CurrentAreaMap}");
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
        }

        // The nearest living free speaker of the map joins as a second companion.
        string JoinOther()
        {
            var template = _companionTemplates.Where(t => t.Entity != entity && t.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(t.Speaker) && session.QueryCompanion(t.Entity).Standing == CompanionStanding.Free)
                .OrderBy(t => FollowDistanceRules.Distance(t.HomeWorld, died)).FirstOrDefault();
            Require(template is not null, "the map has a second NPC to join");
            Require(session.ForceJoinParty(session.Version, template!.Entity).Disposition != GameSessionDisposition.Rejected, "it joined");
            BindAreaCompanions();
            Require(_areaCompanions!.Companions.Any(c => c.Entity == template.Entity), "it is in the group");
            return template.Entity;
        }

        CellCoord CellOf(string who)
        {
            var (x, y) = _areaCompanions!.WorldCell(_areaCompanions.Companions.Single(c => c.Entity == who).Speaker);
            return new(checked((int)x), checked((int)y));
        }

        CellCoord RecordedCell(string who)
        {
            var template = _companionTemplates.Single(t => t.Entity == who);
            return AreaCompanionPlacement.Where(session, template.Home, who).Placement?.World ?? template.HomeWorld;
        }

        bool Held() => _areaCompanions?.Companions.Any(c => c.Entity == entity) == true;

        void Raise(string by, Func<string> cast)
        {
            Require(session.QueryNpcKilled(entity) && !Held(), by + ": it lies dead outside the group");
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            // The first tick of the cast smoke's clock jumps ahead; it is taken before the cast.
            for (var i = 0; i < 4; i++) SpellSmokeTick();
            // The dead companion may resist the scroll (a roll): another one is read then.
            var answer = "";
            for (var casts = 0; casts < 12 && session.QueryNpcKilled(entity); casts++)
            {
                // The follow and click checks, and a cast before, leave runs of the hero behind; a cast is refused over them.
                HeroRunsHost()?.LoseAll("SMOKE_RAISED_HOME");
                answer = $"cast {casts + 1}: {cast()}, {_spellNotice}";
                // Only the clock and the callbacks of the eye candy step (one of them heals): no world frame passes before the raise is looked at.
                for (var i = 0; i < 400 && session.QueryNpcKilled(entity) && (_spellGoal is not null || i < 200); i++) { SpellSmokeTick(); SmokeTickHeroRuns(); ProcessEyeCandyCallbacks(); }
            }
            Require(!session.QueryNpcKilled(entity), $"{by}: the cast raised it: {answer}");
            // What the next drawn frame does.
            SyncAreaCombatBodies();
            Require(session.QueryParty().Followers.LastOrDefault().Entity == entity, $"{by}: it follows the hero again as the last of the party: {string.Join(",", session.QueryParty().Followers.Select(f => f.Entity))}");
            Require(Held(), by + ": it is a companion of the group in the next frame");
            var companion = _areaCompanions!.Companions.Single(c => c.Entity == entity);
            var (x, y) = _areaCompanions.WorldCell(companion.Speaker);
            Require((x, y) == (died.X, died.Y), $"{by}: it stands where it lay, {died}: {x},{y}");
            Require(AreaAiHostNow() is { } host && host.RunCompanions.Contains(entity), by + ": the AI host runs it as a companion");
            Require(!_fallenBodies.ContainsKey(companion.Key), by + ": no fallen body of it is drawn");
            Require(AreaMovingCommands()?.Count(c => c.Identity == companion.Key) == 1, by + ": its body is drawn once");
        }

        // The hero stands up to 12 steps away, on a cell it can walk to and away from the other companion too; the companion comes within the follow distance. The cell it ends on is returned.
        CellCoord Follows(string by, string other)
        {
            var companion = _areaCompanions!.Companions.Single(c => c.Entity == entity);
            var grid = (AreaGridSession)_worldActor.Session!;
            var map = new AreaMapRuntime(_readyArea!.Snapshot, grid.Snapshot, grid.Chart);
            var from = companion.Grid.State.CommittedCell;
            var beside = _areaCompanions.Companions.Single(c => c.Entity == other).Grid.State.CommittedCell;
            var far = SmokeReachable(grid).Order.Where(c => FollowDistanceRules.Distance(c, from) is >= 8 and <= 12 && FollowDistanceRules.Distance(c, beside) >= 6).Select(c => (CellCoord?)c).FirstOrDefault();
            Require(far is not null, by + ": a cell away from it is reachable");
            AreaSmokePlace(map, far!.Value);
            companion = _areaCompanions!.Companions.Single(c => c.Entity == entity);
            long Distance() => FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, far.Value);
            for (var frames = 0; frames < 600 && (companion.Grid.State.Phase != MovementPhase.Settled || Distance() > FollowDistanceRules.Range); frames++) AreaSmokeFrame();
            Require(companion.Grid.State.CommittedCell != from && Distance() <= FollowDistanceRules.Range, $"{by}: it followed the hero: {companion.Grid.State.CommittedCell}, hero {far}");
            RequireCompanionAttackClick(companion, (value, why) => Require(value, by + ": " + why));
            return CellOf(entity);
        }
    }
}
