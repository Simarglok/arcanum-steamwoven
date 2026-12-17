using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    // ARC-DEV-4421: the viewer's side of the shared casting goal (AreaHeroCastGoals): the eye candy overlay, the missile, the hero's turn, the cast log and the status line.
    private sealed class ViewerHeroCastLive(TerrainViewerApp app) : IHeroCastLive
    {
        public GameSessionOwner? Session => app._areaSession;
        public AreaHeroRunsHost? Runs => app.HeroRunsHost();
        public ISessionCombatWorld CombatWorld => app.CombatWorldOrNull() ?? NoSpellCombat.Instance;
        public long NowMs => app.WorldMilliseconds();

        public SessionSpellCaster? CasterNow(bool wait)
        {
            var caster = app.SpellCasterNow();
            if (caster is null && wait && app._spellData is null && app._spellDataTask is { } loading)
            {
                try { loading.Wait(TimeSpan.FromSeconds(30)); }
                catch (AggregateException) { /* AdoptSpellData records the failure */ }
                caster = app.SpellCasterNow();
            }
            return caster;
        }

        public uint? MissileArt(int spell) => app.SpellMissileArt(spell);

        public (CastEyeCandyAnimation Shown, CastEyeCandyAnimation Probe) StartEyeCandy(int run, int spell, long now)
        {
            var shown = app.StartCastEyeCandy(run, spell, now, out var probe);
            return (shown, probe);
        }

        public bool LaunchMissile(SessionSpellCaster caster, HeroCastGoal goal, uint art, long now) => app.LaunchSpellMissile(caster, goal, art, now);
        public void PlaySecondaryEyeCandy(int spell, int run) =>
            app.PlayEyeCandy(SessionSpellCaster.Hero, SpellEyeCandyRules.EntryIndex(spell, SpellEyeCandyRules.SecondaryCast), run);
        public void RemoveCastEyeCandy(int run) => app._eyeCandies.RemoveAll(e => e.Run == run);

        public bool StartGoalRun(int run, string? target) => app.HeroRequests.Apply(new CastRequest(run, target)).Outcome == HeroRequestOutcome.Done;

        public void BeforeCastGoal()
        {
            app.ResumeLoadedRound();
            app.StopWorldRoute("ROUTE_REPLACED_BY_CAST");
            app.CancelAreaAttack("a cast replaced it");
        }

        public void Turn(SpellFacing? facing) => app.TurnHeroForCast(facing);
        public void FlushLog(string? lead) => app.FlushSpellLog(lead);
        public string SpellName(int spell) => AreaSpellsPage.SpellName(app._spellData?.Data, spell);
        public void Notice(string text) => app._spellNotice = text;
        public void Refresh() => app.RefreshAreaStatus();
        public void Trace(string line) => GD.Print(line);

        public void Popped(HeroCastGoal goal)
        {
            app._castTimingsForSelfTest.Add((SpellEyeCandyRules.EntryIndex(goal.Spell, SpellEyeCandyRules.Cast), goal.PlannedReleaseMs, goal.PlannedEndMs, goal.Animation!.Immediate));
            if (app._castTimingsForSelfTest.Count > 16) app._castTimingsForSelfTest.RemoveAt(0);
        }
    }
}
