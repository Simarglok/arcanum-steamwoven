using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Steamwoven (<see cref="CombatAnomalyProfile.TurnBasedFightWaitsForBlow"/> off): a turn-based fight begins as soon as a foe the party sees goes over to attack it, before it walks or strikes, and that foe has the first turn.
/// Invented sectors and NPCs (the rebind tests' fixture), no original data: A at (62, 10), B placed by the test, an open field with an optional wall between the west and the east.
/// </summary>
[TestClass]
public sealed class AreaAiHostFoeBeginsTests
{
    private const int Bark = 4711;
    private const int SpeedA = 7, SpeedB = 9;
    private static readonly CellCoord Near = new(58, 12), Far = new(54, 18);

    // A wall on the line between x = 60 and x = 61 while it is closed.
    private sealed class Field(AreaObjectRecord wall) : ILineOfFireMap<AreaObjectRecord>
    {
        private static readonly (int X, int Y)[] Offsets = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];
        public bool Closed { get; set; }
        public bool Contains(CellCoord tile) => tile.X >= 0 && tile.Y >= 0 && tile.X < 200 && tile.Y < 200;
        public CellCoord? Step(CellCoord from, int rotation) => new CellCoord(from.X + Offsets[rotation].X, from.Y + Offsets[rotation].Y) is var next && Contains(next) ? next : null;
        public IEnumerable<LineOfFirePiece<AreaObjectRecord>> Edge(CellCoord tile, int edge) => [];
        public IEnumerable<LineOfFireObject<AreaObjectRecord>> Objects(CellCoord tile) => Closed && tile.X == 60 ? [new(wall, false, 0)] : [];
    }

    private sealed class Stage : IDisposable
    {
        public required AreaAiHostRebindTests.Fixture F { get; init; }
        public required Field Map { get; init; }
        public AreaAiHost Host { get; set; } = null!;
        public AreaCombatWorld World { get; set; } = null!;
        public CellCoord Hero { get; set; } = Near;
        public bool TurnBased { get; set; } = true;
        public bool InWorld { get; set; } = true;
        public bool Travelling { get; set; }
        public int? Facing { get; set; }
        public string? Partner { get; set; }
        public long Ms { get; private set; } = 1000;
        public GameSessionOwner Session => F.Session;
        public string A => F.A;
        public string B => F.B;
        public SessionCombatRound? Round => Session.QueryCombatRound();

        public void Frame(long ms = 16) => Host.Frame(Ms += ms);

        public void Attacks(string npc, string? target = null)
        {
            var request = new SessionDangerRequest
            {
                Entity = npc, State = DangerState.CombatFocus, Target = target is null ? SessionCombatant.Hero : SessionCombatant.Critter(target),
                Reaction = target is null ? new SessionDangerReaction(new(50, CharacterRace.Human, false, false), new(CharacterRace.Human, 0, 0, [], [], [], false), 0) : null,
            };
            Assert.AreEqual(GameSessionFailure.None, Session.SetDangerState(Session.Version, request).Failure);
            Assert.AreEqual(DangerState.CombatFocus, Session.QueryDanger(npc).State, "setup: it means to attack");
        }

        // The script's attack action of the hero on an NPC that does not flee: its reaction goes through the host's setter.
        public void Provoke(string npc)
        {
            Host.ScriptAttack(AiSchedulerRules.Pc, npc);
            Assert.AreEqual(DangerState.CombatFocus, Session.QueryDanger(npc).State, $"{Host.TraceOf(npc)?.Setter} {Host.TraceOf(npc)?.Event} {Host.TraceOf(npc)?.Reaction}");
        }

        public void Dispose() => F.Dispose();
    }

    private static Stage Open(RuleMode mode = RuleMode.Steamwoven, CellCoord? b = null, bool bInScan = true, CellCoord? hero = null)
    {
        var f = AreaAiHostRebindTests.Open();
        f.Session.SelectRules(mode);
        var stage = new Stage { F = f, Map = new Field(f.RowB) };
        if (hero is { } at) stage.Hero = at;
        stage.World = new AreaCombatWorld(AreaAiHostRebindTests.Map,
            () => [.. bInScan ? new[] { Candidate(SessionCombatant.Critter(f.B)) } : [], Candidate(SessionCombatant.Critter(f.A)), Candidate(SessionCombatant.Hero)],
            entity => new SessionCombatantFacts { Speed = entity == f.A ? SpeedA : SpeedB, Life = new LifeFacts() });
        var scene = f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f), new AreaAiNpc(f.B, f.RowB, b ?? new CellCoord(56, 40))]);
        stage.Host = f.Build(scene with
        {
            HeroCell = () => stage.Hero, Shared = scene.Shared with { Parameters = Brave() }, LineOfFire = () => stage.Map, HeroTurnBased = () => stage.TurnBased, FightMayBegin = () => stage.InWorld, ConversationPartner = () => stage.Partner,
            HeroSwitchedOff = () => stage.Travelling, HeroRotation = () => stage.Facing, AlertedSound = _ => Bark,
            HeroCombatMode = () => stage.TurnBased ? new SessionCombatModeContext { TurnBased = true, World = stage.World } : SessionCombatModeContext.RealTime,
        });
        stage.Host.DrainNotices();
        return stage;
    }

    // Rows of an NPC that flees neither the hero's party nor its levels.
    private static Arcanum.Data.Characters.AiParameterTable Brave() => Arcanum.Data.Characters.AiParameterTable.Create(
        Arcanum.Data.Messages.MesFile.Parse("{0}{0 100 100 100 0 0 0 0 0 0 0 5000 5000 0 0 0 0}"u8.ToArray()).File!, null);

    private static AreaScanCritter Candidate(SessionCombatant combatant) => new(combatant, AreaAiHostRebindTests.HeroCell, 0, null);

    private static void Begun(Stage s, string foe, string why)
    {
        Assert.IsNotNull(s.Round, why);
        Assert.AreEqual(SessionCombatant.Critter(foe), s.Round.Actor, why);
        Assert.AreEqual(foe == s.A ? SpeedA : SpeedB, s.Round.ActionPoints, "its full action points");
        Assert.IsTrue(s.Session.QueryCombatMode(SessionCombatant.Hero));
        Assert.IsNull(s.Host.RunOf(foe), "it has not walked or struck");
    }

    [TestMethod]
    public void A_foe_in_sight_that_goes_over_begins_the_round_in_the_same_frame_and_has_the_first_turn()
    {
        using var s = Open();
        s.Frame();
        Assert.IsNull(s.Round, "nobody means to attack");
        s.Attacks(s.A);
        s.Frame(300);
        Begun(s, s.A, "seen by the hero");
        Assert.IsTrue(s.Round!.Participants.Contains(SessionCombatant.Hero));
    }

    [TestMethod]
    public void The_party_notices_a_foe_from_behind()
    {
        using var s = Open();
        s.Facing = 1;
        s.Attacks(s.A);
        Assert.AreNotEqual(0, s.Host.See(AiSchedulerRules.Pc, s.A).Excess, "setup: it is behind the hero");
        s.Frame(300);
        Begun(s, s.A, "from behind");
    }

    [TestMethod]
    public void A_foe_the_host_makes_a_fighter_begins_the_round_in_the_next_frame()
    {
        using var s = Open();
        s.Frame();
        s.Provoke(s.A);
        Assert.IsNull(s.Round);
        s.Frame(1);
        Begun(s, s.A, "the setter's own notice, no look through the bodies");
    }

    [TestMethod]
    public void The_pass_that_would_start_its_attack_begins_the_round_instead_and_the_attack_starts_in_its_own_turn()
    {
        using var s = Open();
        s.Attacks(s.A);
        s.Host.Perform(s.A);
        Begun(s, s.A, "at the perform stage");
        AreaTurnBased.Step(s.Session, s.World, heroIdle: true, s.Host);
        Assert.IsNotNull(s.Host.RunOf(s.A), "its own subturn: " + s.Host.TraceOf(s.A)?.Perform);
        Assert.AreEqual(SessionCombatant.Critter(s.A), s.Round!.Actor);
    }

    [TestMethod]
    public void The_alerted_bark_of_the_pass_that_begins_the_fight_sounds_at_once()
    {
        using var s = Open();
        // The hero hit A (its enemy list holds him), and its state is NONE again: the next pass makes it a fighter.
        s.Host.ScriptAttack(AiSchedulerRules.Pc, s.A);
        s.Session.SetDangerState(s.Session.Version, new() { Entity = s.A, State = DangerState.None });
        s.Host.DrainNotices();
        s.Host.Struck(s.A);
        Assert.AreEqual(SessionCombatant.Critter(s.A), s.Round?.Actor, s.Host.TraceOf(s.A)?.Danger + s.Host.TraceOf(s.A)?.Struck);
        Assert.AreEqual(Bark, s.Host.DrainNotices().Single(n => n.Kind == AreaAiNoticeKind.Sound && n.Npc == s.A).Sound);
    }

    [TestMethod]
    public void In_the_original_it_comes_up_in_real_time_and_its_blow_begins_the_round()
    {
        using var s = Open(RuleMode.Original);
        s.Attacks(s.A);
        s.Frame(300);
        s.Host.Perform(s.A);
        s.Frame(300);
        Assert.IsNull(s.Round);
        Assert.IsNotNull(s.Host.RunOf(s.A), "it attacks at once: " + s.Host.TraceOf(s.A)?.Perform);
        s.Host.SpellAttacked(s.A, AiSchedulerRules.Pc);
        Assert.AreEqual(SessionCombatant.Critter(s.A), s.Round?.Actor, "the blow");
    }

    [TestMethod]
    public void A_foe_behind_a_wall_begins_only_when_it_is_seen()
    {
        using var s = Open();
        s.Map.Closed = true;
        s.Attacks(s.A);
        s.Frame(300);
        s.Host.Perform(s.A);
        Assert.IsNull(s.Round, "nobody sees it");
        Assert.IsNotNull(s.Host.RunOf(s.A), "it comes up in real time");
        s.Map.Closed = false;
        s.Frame(300);
        Assert.AreEqual(SessionCombatant.Critter(s.A), s.Round?.Actor, "the door is open");
    }

    [TestMethod]
    public void A_foe_behind_the_wall_begins_with_its_blow()
    {
        using var s = Open();
        s.Map.Closed = true;
        s.Attacks(s.A);
        s.Frame(300);
        s.Host.SpellAttacked(s.A, AiSchedulerRules.Pc);
        Assert.AreEqual(SessionCombatant.Critter(s.A), s.Round?.Actor);
    }

    [TestMethod]
    [DataRow("real time")]
    [DataRow("talk")]
    [DataRow("rest or map change")]
    [DataRow("travel map")]
    [DataRow("hero unconscious")]
    [DataRow("hero dead")]
    [DataRow("other target")]
    [DataRow("flees")]
    [DataRow("surrendered")]
    [DataRow("own follower")]
    [DataRow("prowls")]
    public void It_does_not_begin(string why)
    {
        using var s = Open();
        s.Attacks(s.A, why == "other target" ? s.B : null);
        switch (why)
        {
            case "real time": s.TurnBased = false; break;
            case "talk": s.Partner = s.B; break;
            case "rest or map change": s.InWorld = false; break;
            case "travel map": s.Travelling = true; break;
            case "hero unconscious": Assert.AreEqual(GameSessionDisposition.Changed, s.Session.ApplyDamage(s.Session.Version, SessionLifeTarget.Hero, new LifeDamage { Fatigue = 1000 }).Disposition); break;
            case "hero dead": Assert.AreEqual(GameSessionDisposition.Changed, s.Session.Kill(s.Session.Version, SessionLifeTarget.Hero).Disposition); break;
            case "flees" or "surrendered":
                s.Session.SetDangerState(s.Session.Version, new() { Entity = s.A, State = why == "flees" ? DangerState.Flee : DangerState.Surrender, Target = SessionCombatant.Hero });
                break;
            case "own follower": Assert.AreEqual(GameSessionDisposition.Changed, s.Session.ForceJoinParty(s.Session.Version, s.A).Disposition); s.Attacks(s.A); break;
            case "prowls": Assert.AreEqual(GameSessionDisposition.Changed, s.Session.WriteObjectFlag(s.Session.Version, s.A, SessionObjectFlagField.Critter, 1, true).Disposition); break;
        }
        s.Frame(300);
        s.Host.Perform(s.A);
        s.Frame(300);
        Assert.IsNull(s.Round);
        Assert.IsFalse(s.Session.QueryCombatMode(SessionCombatant.Hero));
        if (why is not ("talk" or "rest or map change" or "travel map")) return;
        (s.Partner, s.InWorld, s.Travelling) = (null, true, false);
        s.Frame();
        Assert.AreEqual(SessionCombatant.Critter(s.A), s.Round?.Actor, "it begins once the player is back in the world");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_foe_that_attacks_a_follower_outside_the_square_begins_a_round_with_the_hero_and_that_follower_in_it(bool ledOut)
    {
        using var s = Open(b: new(64, 14), bInScan: false, hero: new(5, 60));
        Assert.AreEqual(GameSessionDisposition.Changed, s.Session.ForceJoinParty(s.Session.Version, s.B).Disposition);
        if (ledOut) s.Host.Reroster([], [s.B]);
        s.Attacks(s.A, s.B);
        s.Map.Closed = true;
        Assert.AreNotEqual(0, s.Host.SeeToward(AiSchedulerRules.Pc, s.A).Excess, "setup: only the follower sees it");
        s.Frame(300);
        Begun(s, s.A, "seen");
        Assert.IsTrue(s.Round!.Participants.Contains(SessionCombatant.Critter(s.B)), "the follower outside the scan's square");
        Assert.IsTrue(s.Round.Participants.Contains(SessionCombatant.Hero));
        var turns = Turns(s, 3);
        Assert.AreEqual(SessionCombatant.Critter(s.A), turns[0]);
        CollectionAssert.AreEquivalent(new[] { SessionCombatant.Critter(s.A), SessionCombatant.Critter(s.B), SessionCombatant.Hero }, turns, "each has a turn");
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("far")]
    [DataRow("blinded")]
    [DataRow("sleeping")]
    [DataRow("stunned")]
    public void A_follower_outside_the_companion_group_sees_and_hears_with_its_own_perception_and_conditions(string state)
    {
        using var s = Open(b: state == "far" ? new(64, 50) : new(64, 14), hero: new(5, 60));
        Assert.AreEqual(GameSessionDisposition.Changed, s.Session.ForceJoinParty(s.Session.Version, s.B).Disposition);
        switch (state)
        {
            case "blinded": Assert.AreEqual(GameSessionDisposition.Changed, s.Session.SetBlinded(s.Session.Version, new AreaCombatHost(s.F.Inventory, session: () => s.Session).Critter(s.B)!.Target, true).Disposition); break;
            case "sleeping" or "stunned": Assert.AreEqual(GameSessionDisposition.Changed, s.Session.WriteObjectFlag(s.Session.Version, s.B, SessionObjectFlagField.Critter, state == "sleeping" ? 0x1000 : 0x20, true).Disposition); break;
        }
        var held = (s.Host.SeeToward(s.B, s.A), s.Host.Hear(s.B, s.A, Loudness.Normal));
        s.Host.Reroster([], [s.B]);
        Assert.AreEqual(held, (s.Host.SeeToward(s.B, s.A), s.Host.Hear(s.B, s.A, Loudness.Normal)), "as the host held it");
        Assert.AreEqual(state.Length == 0, held.Item1.Excess == 0);
        Assert.IsNull(s.Host.Find(s.B), "the hostility rules still hold no facts of it");
        s.Attacks(s.A);
        s.Frame(300);
        Assert.AreEqual(state.Length == 0, s.Round is not null, "the fight begins by its sight alone");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_follower_outside_the_companion_group_notices_a_blow_and_a_sneaking_hero_as_the_host_held_it(bool asleep)
    {
        using var s = Open(b: new(64, 14), hero: new(64, 15));
        Assert.AreEqual(GameSessionDisposition.Changed, s.Session.ForceJoinParty(s.Session.Version, s.B).Disposition);
        if (asleep) Assert.AreEqual(GameSessionDisposition.Changed, s.Session.WriteObjectFlag(s.Session.Version, s.B, SessionObjectFlagField.Critter, 0x1000, true).Disposition);
        (int Sneak, bool Hero, bool Npc) Answers() => (s.Host.SneakExcess(s.B), s.Host.BackstabFacts(AiSchedulerRules.Pc, s.B)!.TargetPerceivesAttacker(), s.Host.BackstabFacts(s.A, s.B)!.TargetPerceivesAttacker());
        var held = Answers();
        s.Host.Reroster([], [s.B]);
        Assert.AreEqual(held, Answers());
        Assert.AreEqual(asleep, held.Sneak > 0, "a sleeper beside the hero does not notice the sneaking");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Of_several_the_first_that_went_over_begins(bool bFirst)
    {
        using var s = Open(b: new(62, 14));
        s.Frame();
        s.Provoke(bFirst ? s.B : s.A);
        s.Provoke(bFirst ? s.A : s.B);
        s.Frame(1);
        Begun(s, bFirst ? s.B : s.A, "the first");
        Assert.AreEqual(3, s.Round!.Participants.Count);
        CollectionAssert.AreEqual(new[] { SessionCombatant.Critter(bFirst ? s.B : s.A), SessionCombatant.Critter(bFirst ? s.A : s.B), SessionCombatant.Hero }, Turns(s, 3), "nobody loses its turn in the first round");
    }

    [TestMethod]
    public void The_party_keeps_its_order_of_the_scan()
    {
        using var s = Open();
        Assert.AreEqual(GameSessionDisposition.Changed, s.Session.ForceJoinParty(s.Session.Version, s.B).Disposition);
        s.Attacks(s.A);
        s.Frame(300);
        Begun(s, s.A, "seen");
        CollectionAssert.AreEqual(new[] { SessionCombatant.Critter(s.A), SessionCombatant.Critter(s.B), SessionCombatant.Hero }, Turns(s, 3), "the follower before the hero, as the scan lists them");
    }

    private static SessionCombatant[] Turns(Stage s, int count)
    {
        var turns = new SessionCombatant[count];
        for (var i = 0; i < count; i++)
        {
            turns[i] = s.Round!.Actor;
            Assert.AreEqual(GameSessionDisposition.Changed, s.Session.EndCombatTurn(s.Session.Version, s.Round.Actor, s.World).Disposition);
        }
        return turns;
    }

    private static void LeaveByHand(Stage s)
    {
        Assert.AreEqual(GameSessionDisposition.Changed, s.Session.LeaveHeroCombatMode(s.Session.Version, s.Host.Scene.HeroCombatMode(), new() { Threats = s.Host.CombatThreats() }).Disposition);
        Assert.IsNull(s.Round);
    }

    [TestMethod]
    [DataRow("near")]
    [DataRow("out of sight")]
    [DataRow("blow")]
    public void A_foe_the_hero_walked_away_from_does_not_begin_again_at_once(string then)
    {
        using var s = Open(hero: Far);
        Assert.AreEqual(0, s.Host.CombatThreats().Count, "setup: outside the near area");
        s.Attacks(s.A);
        s.Frame(300);
        Begun(s, s.A, "seen from afar");
        LeaveByHand(s);
        s.Host.Perform(s.A);
        for (var i = 0; i < 5; i++) s.Frame(300);
        Assert.IsNull(s.Round, "left by hand");
        switch (then)
        {
            case "near": s.Hero = Near; s.Frame(); break;
            case "out of sight": s.Map.Closed = true; s.Frame(300); s.Map.Closed = false; s.Frame(300); break;
            default: s.Host.SpellAttacked(s.A, AiSchedulerRules.Pc); break;
        }
        Assert.AreEqual(SessionCombatant.Critter(s.A), s.Round?.Actor, then);
    }

    [TestMethod]
    public void A_save_and_a_load_in_the_first_turn_go_on_with_the_same_actor()
    {
        using var s = Open();
        s.Attacks(s.A);
        s.Frame(300);
        Begun(s, s.A, "before the save");
        using var loaded = s.F.Reload();
        var before = s.Round!;
        loaded.Session.ResumeLoadedCombatRound(loaded.Session.Version, s.World);
        var after = loaded.Session.QueryCombatRound()!;
        Assert.AreEqual((before.Actor, before.ActionPoints, before.Turn), (after.Actor, after.ActionPoints, after.Turn));
        CollectionAssert.AreEqual(before.Participants.ToArray(), after.Participants.ToArray());
    }
}
