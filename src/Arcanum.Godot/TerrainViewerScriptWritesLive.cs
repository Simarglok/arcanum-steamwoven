using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4751: the viewer's side of a script's writes on a critter (AreaScriptCritterWrites, Arcanum.World): the shown map's combat, cast and AI hosts, the death poses, the hero's stop and the status.
public partial class TerrainViewerApp
{
    private AreaScriptCritterWrites? _scriptWrites;
    private AreaScriptCritterWrites ScriptWrites => _scriptWrites ??= new AreaScriptCritterWrites(new ViewerScriptWritesLive(this));

    private sealed class ViewerScriptWritesLive(TerrainViewerApp app) : IScriptWritesLive
    {
        public GameSessionOwner? Session => app._areaSession;
        public int Map => app.CurrentAreaMap;
        public SessionCritterCombat? NpcCombat(string npc) => Session is { } session && app._combatHost is { } combat ? app.ScriptNpcBuild(combat, session, npc).Combat : null;
        public SessionCritterCombat? FollowerCombat(string id) => Session is { } session ? app._combatHost?.Build(session, id).Combat : null;
        public SessionSpellCaster? Caster => app.SpellCasterNow();

        public string CastIdOf(string victim) =>
            app._spellCastMap is { } castMap && app.ObjectTargets()?.KeyOfEntity(victim) is { } key && castMap.IdOf(key) is { } id ? id : victim;

        public IReadOnlyDictionary<EquipmentSlot, SessionWearItem>? Worn(string id)
        {
            if (Session is not { } session) return null;
            if (id == SessionSpellCaster.Hero) return AreaCombatHost.HeroWorn(session, app._areaKitDurability);
            return app._combatHost is { } combat ? WorldAssembly.ScriptNpcWorn(combat, session, app.CurrentAreaMap, id, app.CompanionRow(id) is not null) : null;
        }

        public AreaAiHost? Ai => app._aiHost;
        public void Died(string id, DeathAnimation death) => app._deathAnimations[(app.CurrentAreaMap, id)] = app.DeathAnimationOf(death);

        public void DamageLogged()
        {
            app.LogObjectHits();
            app.LogItemHits();
        }

        public void HeroDown(GameSessionOwner session)
        {
            if (!app.HeroOnlyHeld(session)) app.StopWorldRoute("HERO_DOWN");
            app.CancelAreaAttack("the hero is down");
        }

        public void LifeChanged() => app.RefreshAreaStatus();
        public void BodiesChanged() => app.SyncAreaCombatBodies();

        public void SyncCreated(GameSessionOwner session)
        {
            if (app.AreaAiHostNow() is { } ai) app.SyncCreatedCritters(session, ai);
        }

        public void Trace(string line) => GD.Print(line);
    }
}
