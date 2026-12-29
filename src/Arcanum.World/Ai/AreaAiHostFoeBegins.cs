// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

// Steamwoven (CombatAnomalyProfile.TurnBasedFightWaitsForBlow off, the owner's wish of 2026-12-29): a turn-based fight begins when a foe the party sees goes over to attack it, and that foe has the first turn.
public sealed partial class AreaAiHost
{
    // How long an answer of the party's sight stands while nobody moves (a door may open, an observer may wake), and how often every body is looked through for a foe the host did not see go over (a load, a script's field write).
    private const long FoeLookMs = 250;
    private const int FoesAskedAgain = 4;

    // The NPCs that went over to the fight, in that order; one that no longer means to attack the party leaves at the next look.
    private readonly List<string> _foes = [];
    // The foes still fighting when the hero left a fight: none begins the next one by itself until it comes near or was out of sight.
    private readonly HashSet<string> _leftFoes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (CellCoord Foe, CellCoord[] Party, long UntilMs, bool Seen)> _foeSight = new(StringComparer.Ordinal);
    private string[] _partyHere = [];
    private bool _heroFought;
    private long _nextFoeLookMs = long.MinValue;

    private void ForgetFoes()
    {
        _foes.Clear(); _leftFoes.Clear(); _foeSight.Clear();
        _partyHere = []; _heroFought = false; _nextFoeLookMs = long.MinValue;
    }

    // The setter made the NPC a fighter.
    private void NoteFoe(string npc)
    {
        if (_foes.Contains(npc)) return;
        _foes.Add(npc);
        if (_partyHere.Length == 0) _partyHere = [.. PartyHere()];
    }

    /// <summary>
    /// The perform stage's question before any goal of the pass starts: whether <paramref name="npc"/> began the fight now. The pass then performs nothing; the round's host gives the foe its whole subturn.
    /// </summary>
    private bool FoeBeginsFight(string npc) => MayFoesBegin() && MeansToAttackParty(npc) && MayBeginAfterLeaving(npc, PartySees(npc)) && BeginFight(npc);

    /// <summary>Whether the fight <paramref name="npc"/>'s pass is about to choose against <paramref name="target"/> would begin the round: an item its pass uses at once then waits for its own subturn, where it plays the pass again.</summary>
    private bool WouldBeginFight(string npc, string target) => MayFoesBegin() && OfParty(target) && PcLeader(npc) != Pc && MayBeginAfterLeaving(npc, PartySees(npc));

    private bool OfParty(string target) => target == Pc || PcLeader(target) == Pc;

    /// <summary>The frame's question for every foe: the ways to the fight that ran no pass of the foe (a witness, an ally's call, a script), and a foe that only now comes into sight.</summary>
    private void LookForFoes()
    {
        if (!MayFoesBegin()) return;
        if (_nowMs >= _nextFoeLookMs)
        {
            _nextFoeLookMs = _nowMs + FoeLookMs;
            foreach (var id in Bodies) if (MeansToAttackParty(id)) NoteFoe(id);
            if (_foes.Count > 0) _partyHere = [.. PartyHere()];
        }
        if (_foes.Count == 0) return;
        CellCoord[] party = [.. _partyHere.Select(member => Tile(member) ?? default)];
        var again = 0;
        for (var i = 0; i < _foes.Count; i++)
        {
            var foe = _foes[i];
            // The answer about a foe stands while neither it nor an observer changes its cell; those that only grew old are asked a few at a time.
            if (_foeSight.TryGetValue(foe, out var kept) && kept.Foe == Tile(foe) && kept.Party.AsSpan().SequenceEqual(party)
                && (_nowMs < kept.UntilMs || again++ >= FoesAskedAgain) && (!kept.Seen || !NearHero(foe))) continue;
            if (!MeansToAttackParty(foe)) { _foes.RemoveAt(i--); _leftFoes.Remove(foe); _foeSight.Remove(foe); continue; }
            var seen = PartySees(foe);
            _foeSight[foe] = (Tile(foe) ?? default, party, _nowMs + FoeLookMs, seen);
            if (MayBeginAfterLeaving(foe, seen) && BeginFight(foe)) return;
        }
    }

    // Whether a foe may begin a fight at all now: Steamwoven, the turn-based setting, a hero that can act out of combat mode, no talk, and the player in the world (no rest, no travel map, no map change).
    private bool MayFoesBegin()
    {
        if (_session.Rules.Combat.TurnBasedFightWaitsForBlow || _session.QueryHero() is null) return false;
        if (_session.QueryCombatMode(SessionCombatant.Hero)) { _heroFought = true; return false; }
        if (_heroFought)
        {
            _heroFought = false;
            _leftFoes.Clear();
            foreach (var id in Bodies) if (MeansToAttackParty(id)) _leftFoes.Add(id);
        }
        return _scene.HeroTurnBased() && _session.QueryCombatRound() is null && Active(Pc) && _scene.ConversationPartner() is null && !_scene.HeroSwitchedOff() && _scene.FightMayBegin();
    }

    // The NPC can act, is not of the party, and its state is the fight with the hero or a critter the hero leads.
    private bool MeansToAttackParty(string npc)
    {
        if (npc == Pc || _session.QueryDanger(npc) is not { State: DangerState.CombatFocus, Focus: { } focus }) return false;
        return OfParty(Id(focus)) && PcLeader(npc) != Pc && !Gone(npc) && Active(npc) && Find(npc) is { DontDraw: false, Asleep: false };
    }

    // A foe the hero walked away from begins again once it was out of sight, or where the exit gate would hold the hero (the near area of CombatThreats).
    private bool MayBeginAfterLeaving(string foe, bool seen)
    {
        if (!seen) { _leftFoes.Remove(foe); return false; }
        return !_leftFoes.Contains(foe) || NearHero(foe);
    }

    /// <summary>
    /// Whether the hero or a living, conscious follower sees the foe: the game's own sight check (<see cref="See"/>). The observer counts as turned toward the foe, so the party notices one from behind too (a project choice: the
    /// original's check refuses what lies behind the observer, for which <see cref="See"/> would stand here). The hero's check has no margin for a prowling target, so the hero does not see a prowler.
    /// </summary>
    private bool PartySees(string foe) => PartyHere().Any(member => (member != Pc || Find(foe) is { } facts && !HeroSeesProwler(foe, facts)) && SeeToward(member, foe).Excess == 0);

    // The hero and the critters it leads on this map, those that are alive and conscious.
    private IEnumerable<string> PartyHere() => Bodies.Concat(_ledOut).Distinct(StringComparer.Ordinal).Where(id => PcLeader(id) == Pc && !Gone(id) && Tile(id) is not null).Prepend(Pc).Where(id => Status(id) is { IsDead: false, IsUnconscious: false });

    // The calls of a blow on the hero (PcResponds): the hero enters combat mode, its entry starts the round, and the foe takes the turn. The round's first scan finds the foe first, so nobody stands before it and
    // loses the turn, and it finds the party's critters outside the square too.
    private bool BeginFight(string foe)
    {
        if (_scene.HeroCombatMode() is not { TurnBased: true, World: { } world } context) return false;
        var first = new FoeFirstWorld(world, SessionCombatant.Critter(foe), [.. PartyHere().Where(member => member != Pc).Select(SessionCombatant.Critter)], _session.QueryActor().Cell);
        if (HeroIntoCombatMode(context with { World = first }) is not { } entry || _session.QueryCombatRound() is null) return false;
        _heroFought = true;
        _leftFoes.Clear(); _foeSight.Clear();
        PassTurnToAttacker(foe, entry);
        Trace(foe).Perform = "begins the fight";
        return true;
    }

    // The world of the round's start: the scan with the beginner before all others and the party whole, each of them on the hero's cell, so within the square. Later rounds scan the world itself.
    private sealed class FoeFirstWorld(ISessionCombatWorld world, SessionCombatant foe, SessionCombatant[] party, CellCoord hero) : ISessionCombatWorld
    {
        public IReadOnlyList<SessionCombatCandidate> ScanCombatants(SessionMapId map)
        {
            var scan = world.ScanCombatants(map);
            // A follower the scan lists keeps its place in the order; one it does not list comes last.
            return [new(foe, hero), .. scan.Where(c => c.Combatant != foe).Select(c => party.Contains(c.Combatant) ? new(c.Combatant, hero) : c),
                .. party.Where(member => scan.All(c => c.Combatant != member)).Select(member => new SessionCombatCandidate(member, hero))];
        }

        public SessionCombatantFacts? CombatantFacts(SessionMapId map, string entity) => world.CombatantFacts(map, entity);
    }
}
