using Arcanum.Data.Characters;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Reaction;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// A session in which the hero and several NPCs were hurt, blinded, killed, blessed, enchanted, levelled, angered and led: every state that only its own class may
/// change. Its save, written by the build before those classes were closed (commit 1e20c3af7), loads and is written again with the same content, and playing the
/// same steps gives the same save today. All names and numbers are invented (ARC-DEV-6017).
/// </summary>
[TestClass]
public sealed class LifeStateSaveTests
{
    internal const string Wolf = "oid:wolf", Rat = "oid:rat", Guard = "oid:guard", Clerk = "oid:clerk", Dog = "oid:dog", Mage = "oid:mage", Virgil = "oid:virgil", Magnus = "oid:magnus";
    private static readonly SessionEffectDefinition Hardy = new(122, [new(EffectAttributeKind.Special, 0, EffectChangeOperator.Add, 10)]);
    private static readonly SessionEffectDefinition Strong = new(120, [new(EffectAttributeKind.Stat, 0, EffectChangeOperator.Add, 2)]);
    private static readonly SessionEffectDefinition Unruled = new(123, []);
    internal static readonly ReactionNpcFacts Npc60 = new(60, CharacterRace.Human, false, false);
    internal static readonly ReactionPcFacts Pc = new(CharacterRace.HalfElf, 0, 0, [], [], [], false);

    internal static SessionLifeTarget Critter(string entity) => SessionLifeTarget.Critter(entity, new LifeFacts(), LifeState.Unharmed);

    private static SessionNpcAdvancement Sheet(string entity, int fire = 0) => new(entity, new(CharacterRace.Human, false, [.. Enumerable.Repeat(8, 8)], 5, 0, 1, 0, [.. new int[12]],
        [.. new int[4]], [.. new int[16].Select((_, college) => college == 4 ? fire : 0)], [.. new int[8]], 1, 2, 0, 0), 62);

    internal static GameSessionOwner Played()
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf(), Experience = ExperienceStateTests.Rules(), AutoLevel = AdvancementStateTests.Rules() }).Owner!;
        void Did(GameSessionDisposition disposition, GameSessionFailure failure) => Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (disposition, failure));
        void Hurt(SessionLifeTarget target, LifeDamage damage) { var hurt = owner.ApplyDamage(owner.Version, target, damage); Did(hurt.Disposition, hurt.Failure); }
        void Blind(SessionLifeTarget target) { var blind = owner.SetBlinded(owner.Version, target, true); Did(blind.Disposition, blind.Failure); }
        void Effect(SessionEffectResult result) => Did(result.Disposition, result.Failure);

        Hurt(SessionLifeTarget.Hero, new() { HitPoints = 7, Fatigue = 3, Poison = 20 });
        Blind(SessionLifeTarget.Hero);
        Hurt(Critter(Wolf), new() { HitPoints = 5, Fatigue = 2 });
        Blind(Critter(Guard));
        Hurt(Critter(Rat), new() { HitPoints = 5000 });

        Effect(owner.AddHeroEffect(owner.Version, Hardy, EffectCause.Item, 2));
        Effect(owner.AddHeroBlessing(owner.Version, SessionBlessingKind.Blessing, 60, Strong));
        Effect(owner.AddHeroBlessing(owner.Version, SessionBlessingKind.Blessing, 61, Hardy));
        Effect(owner.AddHeroBlessing(owner.Version, SessionBlessingKind.Curse, 70, Unruled));
        Effect(owner.RemoveHeroBlessing(owner.Version, SessionBlessingKind.Blessing, 60));
        Effect(owner.RemoveHeroEffect(owner.Version, Hardy.Number));
        Effect(owner.AddNpcEffect(owner.Version, Critter(Wolf), Hardy, EffectCause.Spell));
        Effect(owner.AddNpcEffect(owner.Version, Critter(Guard), Unruled, EffectCause.Spell, 2));

        foreach (var follower in new[] { Virgil, Magnus })
            Assert.AreEqual(GameSessionDisposition.Changed, owner.JoinParty(owner.Version, follower, PartyStateTests.Facts(), false).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, Virgil).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DeferFollowerLevel(owner.Version, Virgil, new(1, 3)).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DeferFollowerLevel(owner.Version, Virgil, new(3, 4)).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.LevelFollower(owner.Version, Sheet(Magnus), AdvancementModifiers.None, new(1, 3)).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetAutoLevelScheme(owner.Version, SessionSchemeTarget.ForNpc(Sheet(Clerk)), 60).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.MasterNpcCollege(owner.Version, Sheet(Mage, fire: 5) with { Sheet = Sheet(Mage, fire: 5).Sheet with { Level = 15 } }, 4).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.RecordNpcDamage(owner.Version, new(Wolf, 100, 100), 10, 30, true).Disposition);

        Assert.AreEqual(GameSessionDisposition.Changed, owner.AdjustReaction(owner.Version, Guard, Npc60, Pc, -15).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.BeginReactionConversation(owner.Version, Clerk, Npc60).Disposition);
        var focus = owner.SetDangerState(owner.Version, new() { Entity = Wolf, State = DangerState.CombatFocus, Target = SessionCombatant.Critter(Magnus), Reaction = new(Npc60, Pc, 30) });
        Did(focus.Disposition, focus.Failure);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinLeader(owner.Version, Dog, Wolf).Disposition);
        return owner;
    }

    [TestMethod]
    public void A_save_written_before_loads_and_is_written_again_with_the_same_content()
    {
        using var restored = Restore(Decode(WrittenBefore), RestoreOptions() with { Experience = ExperienceStateTests.Rules(), AutoLevel = AdvancementStateTests.Rules() });
        // A load queues the step of a running goal anew, so only the events' counter moves on, as it always did.
        Assert.AreEqual(Unsequenced(WrittenBefore), Unsequenced(GameSessionSnapshotCodec.Encode(restored.Capture())));
    }

    [TestMethod]
    public void The_same_steps_give_the_same_save_as_before()
    {
        using var owner = Played();
        Assert.AreEqual(WrittenBefore, GameSessionSnapshotCodec.Encode(owner.Capture()));
    }

    [TestMethod]
    public void A_dead_critter_that_is_blinded_or_enchanted_keeps_the_time_of_its_death()
    {
        using var owner = Played();
        var died = owner.QueryLifeRecord(Rat)!.Value.DeathTimeMs;
        Assert.IsNotNull(died);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SetBlinded(owner.Version, Critter(Rat), true).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ClearRecordedBlinded(owner.Version, Rat).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AddNpcEffect(owner.Version, Critter(Rat), Hardy, EffectCause.Spell).Disposition);
        Assert.AreEqual(died, owner.QueryLifeRecord(Rat)!.Value.DeathTimeMs);
    }

    // What the session reads every frame and every heartbeat: the view of the list itself, not a copy, and nothing is allocated for it.
    [TestMethod]
    public void Reading_the_closed_state_copies_and_allocates_nothing()
    {
        var target = SessionLifeTarget.Critter(Wolf, new LifeFacts(), LifeState.Unharmed);
        var life = new LifeDomain();
        life.ChangeHealth(target, LifeState.Unharmed);
        var effects = new EffectDomain();
        effects.ReceiveBlessing(SessionBlessingKind.Blessing, new(60, 120, 0));
        effects.ChangeCritterEffects(Wolf, [new(Hardy.Number, EffectCause.Spell)], new Dictionary<int, SessionEffectDefinition> { [Hardy.Number] = Hardy });
        var advancement = new AdvancementDomain(null);
        advancement.Advance(Sheet(Wolf));
        var experience = new ExperienceDomain(null);
        experience.ChangeWorth(new(Wolf, 100, 90));
        var reactions = new ReactionDomain();
        reactions.Remember(new(Wolf, 40, null));
        var danger = new DangerDomain(() => Exterior);
        danger.Put(SessionDanger.Baseline(Wolf) with { Focus = SessionCombatant.Hero });
        var party = new PartyDomain();
        party.Put(party.Get(Virgil) with { Standing = CompanionStanding.Following }, true);
        party.PutNpcLed(new(Dog, Wolf, false));

        var found = 0;
        void Read()
        {
            if (life.Critters.TryGetValue(Wolf, out _) && life.Critters.Count == 1) found++;
            if (effects.Critters.TryGetValue(Wolf, out var list) && list.Entries[0].Number == Hardy.Number && list.Definitions.ContainsKey(Hardy.Number)) found++;
            if (effects.List(SessionBlessingKind.Blessing)[0].Number == 60 && effects.Entries.Count == 0 && effects.Definitions.Count == 0) found++;
            if (advancement.Npcs.TryGetValue(Wolf, out _) && advancement.Missed.Count == 0) found++;
            if (experience.Npcs.TryGetValue(Wolf, out _)) found++;
            if (reactions.Records.ContainsKey(Wolf) && reactions.Get(Wolf).Remembered == 40) found++;
            if (danger.Get(Wolf).Focus is not null && danger.Records.Count == 1 && danger.LinkMaps.ContainsKey(Wolf)) found++;
            if (party.OrderWithDead[0] == Virgil && party.Records.ContainsKey(Virgil) && party.NpcFollowersOf(Wolf) is { Count: 1 } && party.NpcLed.ContainsKey(Dog)) found++;
        }

        // Read once before, so nothing is made for the first time in the measured run; a collection first, so a background one cannot end inside it.
        Read();
        GC.Collect();
        var before = GC.GetAllocatedBytesForCurrentThread();
        Read();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(16, found, "everything was there both times");
    }

    // The bars read the stamp every frame: a blessing in the hero's list costs it nothing.
    [TestMethod]
    public void The_interface_stamp_allocates_the_same_with_and_without_a_blessing()
    {
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        long Bytes()
        {
            owner.QueryHeroInterfaceStamp();
            GC.Collect();
            var before = GC.GetAllocatedBytesForCurrentThread();
            owner.QueryHeroInterfaceStamp();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        var without = Bytes();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AddHeroBlessing(owner.Version, SessionBlessingKind.Blessing, 60, Hardy).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AddHeroBlessing(owner.Version, SessionBlessingKind.Curse, 70, Unruled).Disposition);
        Assert.AreEqual(without, Bytes());
    }

    // The save of Played() by commit 1e20c3af7, the last build in which other code wrote into these classes. Never made anew by a later build, that would prove nothing; a new save schema edits it by hand, as it does the golden saves.
    private const string WrittenBefore = """
{"format":"arcanum-steamwoven-session","schemaVersion":117,"world":"11111111-1111-1111-1111-111111111111","module":"22222222-2222-2222-2222-222222222222","revision":26,"clock":{"schemaVersion":1,"policyId":"steamwoven-normalized-clock-v1","sourceRevision":"9bd80511f8663a41a25a20a701959e394e0065e4ffc68a8dc69fe19c23678d52","sourceDataSha256":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa","startupResourceSha256":"cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc","startYear":1885,"startHour":15,"timestampMs":54000000,"paused":false,"pauseReason":"None","revision":0,"realMs":1,"animationMs":54000000},"flags":{"revision":0,"entries":[{"flag":3,"value":false},{"flag":7,"value":true},{"flag":9,"value":null}]},"actor":{"map":79,"x":100,"y":200,"facing":"XPlus"},"maps":[],"story":{"quests":[],"globalQuests":[],"rumors":[],"quelledRumors":[],"knownAreas":[],"lastArea":0,"reputations":[],"storyState":0,"revealedTownMaps":[],"townMapCells":[],"killLog":{"total":0,"records":[[0,0],[0,0],[0,0],[0,0],[0,0],[0,0]],"injuries":[]},"townNotes":[],"mapNotes":[]},"party":{"followers":[{"entity":"oid:magnus","forced":false,"spreadOut":false,"loyalty":0,"waitFlag":false}],"others":[{"entity":"oid:virgil","standing":"Waiting","spreadOut":false,"jilted":false,"loyalty":0,"waitFlag":false}],"npcLed":[{"entity":"oid:dog","leader":"oid:wolf","forced":true}]},"hero":{"prototype":16089,"race":"HalfElf","gender":"Male","stats":{"strength":8,"dexterity":8,"constitution":8,"beauty":8,"intelligence":8,"perception":8,"willpower":8,"charisma":8,"magickPoints":0,"techPoints":0},"level":1,"experience":33,"unspentPoints":5,"alignment":0,"advancement":{"basicSkills":[0,0,0,0,0,0,0,0,0,0,0,0],"techSkills":[0,0,0,0],"colleges":[0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0],"mastery":-1,"techDegrees":[0,0,0,0,0,0,0,0],"hitPointPoints":0,"fatiguePoints":0,"scheme":0},"raceEffect":{"effect":67,"modifiers":[{"stat":"Dexterity","operator":"Add","value":1},{"stat":"Beauty","operator":"Add","value":1},{"stat":"Constitution","operator":"Add","value":-1},{"stat":"MagickPoints","operator":"Add","value":1}]},"genderEffect":null,"innateSkills":[],"fatePoints":0,"armedFates":0,"background":0,"backgroundDescription":0,"playerName":"","portrait":0,"scripts":{"flags":[],"variables":[]},"resistances":[0,0,0,0,0],"age":null,"itemStolen":false},"inventory":{"gold":385,"kit":[{"entity":"kit:1","type":"Weapon","prototype":6049,"name":4021,"description":6029},{"entity":"kit:2","type":"Armor","prototype":8188,"name":2850,"description":8168},{"entity":"kit:3","type":"Armor","prototype":8069,"name":2851,"description":8049}],"pc":[],"made":[],"npcs":[],"placed":[],"ammo":[],"given":[],"piles":[],"scriptSlots":[],"weights":[],"identified":[],"lastDiscardedMade":0,"grid":[{"entity":"kit:1","slot":0,"width":1,"height":1},{"entity":"kit:2","slot":1,"width":1,"height":1},{"entity":"kit:3","slot":2,"width":1,"height":1},{"entity":"gold:pc","slot":3,"width":1,"height":1}],"generated":[],"npcWorn":[],"itemFields":[],"holderSlots":[],"lastDrops":[],"npcBodyArt":[],"npcWornLight":[],"keyRings":[]},"objects":{"junkPiles":[],"bloodPools":[],"lastJunkNumber":0,"lastPoolNumber":0,"state":[],"links":[{"entity":"oid:wolf","property":"link.focus","map":79,"targets":["oid:magnus"]}],"created":[],"lastCreatedNumber":0},"equipment":[],"durability":{"items":[],"destroyed":[],"uses":[],"charges":[],"manaStores":[]},"schematics":{"found":[]},"effects":{"hero":[{"effect":122,"cause":"Item"},{"effect":122,"cause":"Bless"},{"effect":123,"cause":"Curse"}],"definitions":[{"effect":122,"changes":[{"kind":"Special","attribute":0,"operator":"Add","value":10}]},{"effect":123,"changes":[]}],"blessings":[{"number":61,"effect":122,"timeMs":54000000}],"curses":[{"number":70,"effect":123,"timeMs":54000000}],"critters":[{"entity":"oid:guard","entries":[{"effect":123,"cause":"Spell"},{"effect":123,"cause":"Spell"}],"definitions":[{"effect":123,"changes":[]}]},{"entity":"oid:wolf","entries":[{"effect":122,"cause":"Spell"}],"definitions":[{"effect":122,"changes":[{"kind":"Special","attribute":0,"operator":"Add","value":10}]}]}]},"experience":{"npcs":[{"entity":"oid:wolf","worth":100,"pool":67}]},"advancement":{"npcs":[{"entity":"oid:clerk","race":"Human","monstrous":false,"stats":[8,8,8,8,8,8,8,8],"magickPoints":5,"techPoints":0,"level":1,"unspentPoints":0,"basicSkills":[0,0,0,0,0,0,0,0,0,0,0,0],"techSkills":[0,0,0,0],"colleges":[0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0],"mastery":-1,"techDegrees":[0,0,0,0,0,0,0,0],"hitPointPoints":1,"hitPointAdjustment":2,"fatiguePoints":0,"fatigueAdjustment":0,"scheme":60},{"entity":"oid:mage","race":"Human","monstrous":false,"stats":[8,8,8,8,8,8,8,8],"magickPoints":5,"techPoints":0,"level":15,"unspentPoints":0,"basicSkills":[0,0,0,0,0,0,0,0,0,0,0,0],"techSkills":[0,0,0,0],"colleges":[0,0,0,0,5,0,0,0,0,0,0,0,0,0,0,0],"mastery":4,"techDegrees":[0,0,0,0,0,0,0,0],"hitPointPoints":1,"hitPointAdjustment":2,"fatiguePoints":0,"fatigueAdjustment":0,"scheme":62},{"entity":"oid:magnus","race":"Human","monstrous":false,"stats":[8,10,8,8,8,8,8,8],"magickPoints":5,"techPoints":0,"level":3,"unspentPoints":0,"basicSkills":[0,0,0,0,0,0,0,0,0,0,0,0],"techSkills":[0,0,0,0],"colleges":[0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0],"mastery":-1,"techDegrees":[0,0,0,0,0,0,0,0],"hitPointPoints":1,"hitPointAdjustment":2,"fatiguePoints":0,"fatigueAdjustment":0,"scheme":62}],"missed":[{"entity":"oid:virgil","steps":[{"oldPcLevel":1,"newPcLevel":3,"times":1},{"oldPcLevel":3,"newPcLevel":4,"times":1}]}]},"random":{"seed":"0000000000000000","draws":0},"life":{"hero":{"hpDamage":27,"fatigueDamage":3,"poison":20,"conditions":["Blinded"],"scars":0,"deathTimeMs":null},"critters":[{"entity":"oid:guard","hpDamage":0,"fatigueDamage":0,"poison":0,"conditions":["Blinded"],"scars":0,"deathTimeMs":null},{"entity":"oid:rat","hpDamage":32000,"fatigueDamage":0,"poison":0,"conditions":[],"scars":0,"deathTimeMs":54000000},{"entity":"oid:wolf","hpDamage":15,"fatigueDamage":2,"poison":0,"conditions":[],"scars":0,"deathTimeMs":null}]},"reactions":{"records":[{"entity":"oid:clerk","remembered":null,"conversation":60},{"entity":"oid:guard","remembered":45,"conversation":null}]},"combat":null,"combatMode":{"hero":false,"critters":[]},"concealment":{"hero":false,"npcs":[]},"danger":{"records":[{"entity":"oid:wolf","flags":["Fighting","CheckWield","CheckGrenade"]}]},"sound":{"slots":[0,0],"restorePending":false,"restore":[0,0],"combatMusic":false,"preCombat":[0,0]},"events":{"registry":1,"nextSequence":10,"pending":[{"sequence":2,"kind":"life.hero.poison-damage","deadlineMs":54015000,"entities":[],"values":[54000000]},{"sequence":1,"kind":"life.hero.fatigue","deadlineMs":54080000,"entities":[],"values":[54000000]},{"sequence":4,"kind":"life.npc.fatigue","deadlineMs":54080000,"entities":[{"map":79,"entity":"oid:wolf"}],"values":[54000000]},{"sequence":3,"kind":"life.hero.poison-recovery","deadlineMs":54120000,"entities":[],"values":[54000000,1]},{"sequence":7,"kind":"combat.focus.wipe","deadlineMs":54600000,"entities":[{"map":79,"entity":"oid:rat"}],"values":[54000000,600000]},{"sequence":5,"kind":"life.npc.resting","deadlineMs":57600000,"entities":[{"map":79,"entity":"oid:wolf"}],"values":[54000000]},{"sequence":6,"kind":"life.npc.resting","deadlineMs":57600000,"entities":[{"map":79,"entity":"oid:rat"}],"values":[54000000]},{"sequence":8,"kind":"body.decay","deadlineMs":140400000,"entities":[{"map":79,"entity":"oid:rat"}],"values":[54000000,86400000]}]},"hotkeys":{"entries":[{"kind":0,"item":null,"index":-1},{"kind":0,"item":null,"index":-1},{"kind":0,"item":null,"index":-1},{"kind":0,"item":null,"index":-1},{"kind":0,"item":null,"index":-1},{"kind":0,"item":null,"index":-1},{"kind":0,"item":null,"index":-1},{"kind":0,"item":null,"index":-1},{"kind":0,"item":null,"index":-1},{"kind":0,"item":null,"index":-1}],"recent":[{"kind":0,"item":null,"index":-1},{"kind":0,"item":null,"index":-1}]},"scripts":{"globalVariables":[]},"residency":{"map":null,"history":[]},"goals":{"nextRunId":2,"runs":[{"slot":0,"id":1,"owner":"oid:rat","flags":0,"pathFlags":0,"dueMs":54000005,"paceMs":100,"frames":[{"goal":31,"node":1,"target":null,"item":null,"tile":null,"range":0,"sound":null,"skill":null,"spellRun":null,"path":[],"pathIndex":0,"plannedTarget":null,"restMs":0,"flags":0,"animation":18,"frameIndex":0,"count":0,"pathPending":false,"near":false,"eyeCandy":null,"fireRound":0,"rotation":0}]}]},"spells":{"runs":[],"bar":[{"run":-1,"state":0},{"run":-1,"state":0},{"run":-1,"state":0},{"run":-1,"state":0},{"run":-1,"state":0}],"lastCost":0,"objectFlags":[],"traitArt":[]},"newspaper":{"entries":[-1,-1,-1,-1,5000,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0],"count":5},"generators":{"slots":[],"made":[],"copies":[]},"flights":{"lastProjectile":0,"projectiles":[],"nextShot":0,"heroShots":[],"npcThrows":[],"npcArrows":[],"lastMissile":0,"missiles":[],"trapShots":[]},"encounters":{"uses":[]},"barLights":null,"gamblingRoll":null,"spellCollege":null,"heroOffset":null,"lighting":null}
""";
}
