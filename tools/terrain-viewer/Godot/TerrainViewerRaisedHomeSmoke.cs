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
            Raise("spell", () => CastByScriptAsHero(entity, ResurrectSpell, free: true, unresistable: true));
            var lay = Follows("spell");
            Require(session.Kill(session.Version, SessionLifeTarget.Critter(entity, new LifeFacts(), LifeState.Unharmed)).Disposition == GameSessionDisposition.Changed, "it was killed again");
            SyncAreaCombatBodies();
            Require(!Held(), "dead again, it left the group");
            died = lay;
            Raise("scroll", () =>
            {
                var made = UseScriptHost(_readyArea!.Snapshot)?.GiveHeroPrototypeItem(ResurrectScroll, _inventoryHost!.InsertCheck);
                var scroll = made is { Disposition: GameSessionDisposition.Changed, Item: { } item } ? item : "";
                Require(scroll.Length > 0, $"the hero got the scroll: {made?.Failure}");
                CastSpell(ResurrectSpell, entity, Arcanum.Simulation.Magic.SpellLocation.None, scroll);
                return "scroll " + scroll + ": " + _spellNotice;
            });
            Follows("scroll");
            GD.Print($"ARC-COMBAT-6497 native-smoke raised-home PASS entity={entity} map={CurrentAreaMap}");
        }
        finally
        {
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; RestoreWorldTestTime(testTime);
        }

        bool Held() => _areaCompanions?.Companions.Any(c => c.Entity == entity) == true;

        void Raise(string by, Func<string> cast)
        {
            Require(session.QueryNpcKilled(entity) && !Held(), by + ": it lies dead outside the group");
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            // The follow and click checks leave runs of the hero behind; a cast is refused over them.
            HeroRunsHost()?.LoseAll("SMOKE_RAISED_HOME");
            // The first tick of the cast smoke's clock jumps ahead; it is taken before the cast.
            for (var i = 0; i < 4; i++) SpellSmokeTick();
            var answer = cast() + ", " + _spellNotice;
            // Only the clock and the callbacks of the eye candy step (one of them heals): no world frame passes before the raise is looked at.
            for (var i = 0; i < 400 && session.QueryNpcKilled(entity); i++) { SpellSmokeTick(); SmokeTickHeroRuns(); ProcessEyeCandyCallbacks(); }
            Require(!session.QueryNpcKilled(entity), $"{by}: the cast raised it: {answer}");
            // What the next drawn frame does.
            SyncAreaCombatBodies();
            Require(Held(), by + ": it is a companion of the group in the next frame");
            var companion = _areaCompanions!.Companions.Single(c => c.Entity == entity);
            var (x, y) = _areaCompanions.WorldCell(companion.Speaker);
            Require((x, y) == (died.X, died.Y), $"{by}: it stands where it lay, {died}: {x},{y}");
            Require(AreaAiHostNow() is { } host && host.RunCompanions.Contains(entity), by + ": the AI host runs it as a companion");
            Require(!_fallenBodies.ContainsKey(companion.Key), by + ": no fallen body of it is drawn");
            Require(AreaMovingCommands()?.Count(c => c.Identity == companion.Key) == 1, by + ": its body is drawn once");
        }

        // The hero stands up to 12 steps away on a cell it can walk to; the companion comes within the follow distance. The cell it ends on is returned.
        CellCoord Follows(string by)
        {
            var companion = _areaCompanions!.Companions.Single(c => c.Entity == entity);
            var grid = (AreaGridSession)_worldActor.Session!;
            var map = new AreaMapRuntime(_readyArea!.Snapshot, grid.Snapshot, grid.Chart);
            var from = companion.Grid.State.CommittedCell;
            var far = SmokeReachable(grid).Order.Where(c => FollowDistanceRules.Distance(c, from) is >= 8 and <= 12).Select(c => (CellCoord?)c).FirstOrDefault();
            Require(far is not null, by + ": a cell away from it is reachable");
            AreaSmokePlace(map, far!.Value);
            companion = _areaCompanions!.Companions.Single(c => c.Entity == entity);
            long Distance() => FollowDistanceRules.Distance(companion.Grid.State.CommittedCell, far.Value);
            for (var frames = 0; frames < 600 && (companion.Grid.State.Phase != MovementPhase.Settled || Distance() > FollowDistanceRules.Range); frames++) AreaSmokeFrame();
            Require(companion.Grid.State.CommittedCell != from && Distance() <= FollowDistanceRules.Range, $"{by}: it followed the hero: {companion.Grid.State.CommittedCell}, hero {far}");
            RequireCompanionAttackClick(companion, (value, why) => Require(value, by + ": " + why));
            var (x, y) = _areaCompanions!.WorldCell(companion.Speaker);
            return new(checked((int)x), checked((int)y));
        }
    }
}
