using System.Buffers.Binary;
using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The greeting of an NPC whose node says <c>g:</c> reads the states of the player from the session (0x419260): each state's line and whether it ends the talk.</summary>
[TestClass]
public sealed class GreetingPlayerStates6903Tests
{
    private const int Summoned = 0x4000, Animal = 0x8, Barbarian = 7, Leather = 2;
    /// <summary>The dialog scripts of the two speakers: a node <c>g:</c> alone, and one with its slots 1 to 8 switched off. Only the first file has the death-speech flag, so a dead one of the second gets the generic greeting.</summary>
    internal const int Greeter = 901, SlotsOff = 902;
    // The reaction line of a neutral NPC, met before (group 13000) or not (group 10000).
    internal const string Neutral = "Hello";

    [TestMethod]
    [DataRow(0x1, "L22000")]
    [DataRow(0x4, "L19000")]
    [DataRow(0x8, "L19000")]
    [DataRow(0x10, "L19000")]
    [DataRow(0x20, "L19000")]
    [DataRow(0x20000, "L20000")]
    public void A_spell_flag_of_the_player_gives_its_line_and_ends_the_talk(int flag, string line) => On(world =>
    {
        Assert.AreEqual((Neutral, false), world.Talk(), "without the flag: the neutral line, and the talk goes on");
        world.Flag(SessionSpellCaster.Hero, SessionObjectFlagField.Spell, flag);
        Assert.AreEqual((line, true), world.Talk());
        Assert.AreEqual((Neutral, false), world.Talk(SlotsOff), "a node that switches the slots off keeps its talk");
        world.Flag(SessionSpellCaster.Hero, SessionObjectFlagField.Spell, flag, on: false);
        Assert.AreEqual((Neutral, false), world.Talk(), "the spell has ended");
    });

    [TestMethod]
    public void An_npc_of_social_class_two_goes_on_talking() => On(world =>
    {
        world.Flag(SessionSpellCaster.Hero, SessionObjectFlagField.Spell, SessionSpellCaster.InvisibleSpellFlag);
        Assert.AreEqual(("L22100", false), world.Talk());
    }, socialClass: 2);

    [TestMethod]
    public void A_shrunk_player_gets_the_race_line_and_the_talk_goes_on() => On(world =>
    {
        world.Flag(SessionSpellCaster.Hero, SessionObjectFlagField.Spell, SessionSpellCaster.ShrunkSpellFlag);
        var (line, ended) = world.Talk();
        StringAssert.StartsWith(line, "R6");
        Assert.IsFalse(ended);
    });

    [TestMethod]
    public void A_summoned_follower_ends_the_talk_and_a_familiar_an_animal_and_a_companion_do_not() => On(world =>
    {
        world.Join(world.Companion);
        Assert.AreEqual((Neutral, false), world.Talk(), "a companion who joined by himself");
        world.Join(world.SummonedAnimal);
        Assert.AreEqual((Neutral, false), world.Talk(), "a summoned animal");
        world.Join(world.Summon);
        Assert.AreEqual(("L18000", true), world.Talk());
        Assert.AreEqual((Neutral, false), world.Talk(SlotsOff));
        world.Flag(AreaConversationState.EntityId(world.Summon), SessionObjectFlagField.Npc, SessionSpellCaster.FamiliarNpcFlag);
        Assert.AreEqual((Neutral, false), world.Talk(), "a familiar is no bad associate");
    });

    [TestMethod]
    public void A_bad_associate_is_named_before_an_invisible_player() => On(world =>
    {
        world.Flag(SessionSpellCaster.Hero, SessionObjectFlagField.Spell, SessionSpellCaster.InvisibleSpellFlag | SessionSpellCaster.PolymorphedSpellFlag);
        Assert.AreEqual("L22000", world.Talk().Line);
        world.Join(world.Summon);
        Assert.AreEqual("L18000", world.Talk().Line);
    });

    [TestMethod]
    [DataRow(null, Neutral)]
    [DataRow(0, "L16000")]
    [DataRow(Leather, Neutral)]
    [DataRow(Barbarian, "L17000")]
    public void The_armour_part_of_the_players_art_gives_its_line_and_the_talk_goes_on(int? part, string line) => On(world =>
    {
        world.Host.PcArtCode = () => part;
        Assert.AreEqual((line, false), world.Talk());
        Assert.AreEqual((line, false), world.Talk(host: world.Host.Rebind(world.Session)), "a rebound host asks the same");
        Assert.AreEqual((Neutral, false), world.Talk(SlotsOff));
    });

    [TestMethod]
    public void The_armour_part_is_the_worn_body_armours_and_unknown_while_its_facts_do_not_read()
    {
        const string Suit = "kit:1";
        var facts = new SessionWearableItem(new(SessionItemType.Armor, 8001, 1, 1), [], false, new() { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Torso, Sizes = ArmorSizes.Medium } }) { UseArt = BodyArmorArtRules.ItemArt << 28 | Barbarian << 6 };
        using var bare = ConversationSessionFixture.CreateWithHero(1);
        Assert.AreEqual(0, AreaHeroWearArt.ArmorPart(bare, _ => null), "no body armour: bare");
        using var session = ConversationSessionFixture.CreateWithHero(1, kit: [new(new(SessionItemType.Armor, 8001, 1, 1))]);
        var worn = session.Equip(session.Version, Suit, EquipmentSlot.Armor, facts, (_, _) => true, AreaInventoryHost.DiagnosticInsertCheck);
        Assert.AreEqual(GameSessionDisposition.Changed, worn.Disposition, $"{worn.Failure} {worn.Refusal}");
        Assert.AreEqual(Barbarian, AreaHeroWearArt.ArmorPart(session, item => item == Suit ? facts : null));
        Assert.IsNull(AreaHeroWearArt.ArmorPart(session, _ => null), "an unread armour is no bare hero");
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteTraitArt(session.Version, SessionSpellCaster.Hero, new(5, 0)).Disposition);
        Assert.AreEqual(0, AreaHeroWearArt.ArmorPart(session, _ => facts), "a monster body has no armour part");
        using var nobody = ConversationSessionFixture.Create();
        Assert.IsNull(AreaHeroWearArt.ArmorPart(nobody, _ => facts), "no hero");
    }

    internal sealed class TalkWorld(AreaConversationHost host, GameSessionOwner session, IReadOnlyDictionary<int, AreaSpeaker> speakers, IReadOnlyList<AreaObjectRecord> followers)
    {
        public AreaConversationHost Host => host;
        public GameSessionOwner Session => session;
        public AreaSpeaker Speaker(int script) => speakers[script];
        public AreaObjectRecord Companion => followers[0];
        public AreaObjectRecord SummonedAnimal => followers[1];
        public AreaObjectRecord Summon => followers[2];

        public void Join(AreaObjectRecord row) =>
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, AreaConversationState.EntityId(row)).Disposition);

        public void Flag(string entity, SessionObjectFlagField field, int bits, bool on = true)
        {
            for (var bit = 1; bit != 0; bit <<= 1)
                if ((bits & bit) != 0) Assert.AreEqual(GameSessionDisposition.Changed, session.WriteObjectFlag(session.Version, entity, field, bit, on).Disposition);
        }

        /// <summary>The first line of a new talk and whether it ended the talk.</summary>
        public (string Line, bool Ended) Talk(int script = Greeter, AreaConversationHost? host = null)
        {
            var asked = host ?? Host;
            var start = asked.Begin(speakers[script]);
            Assert.AreEqual(AreaConversationStartStatus.Started, start.Status, start.Detail);
            var talk = start.Conversation!;
            Assert.IsNull(talk.Failure, talk.Failure?.ToString());
            asked.EndReaction();
            return (talk.NpcLine!.Text, talk.Phase == DialogConversationPhase.Ended);
        }
    }

    private static AreaObjectRecord Row(char id, int map, int socialClass = 0, int spell = 0, int critter = 0, int? dialog = null)
    {
        var row = AreaAiHostRebindTests.NpcWith(new AreaObjectKey(new string('c', 64), map, AreaSourceKind.Mobile, null, 0, 0, new string(id, 64), 100 + id), new(66, 12), (1, 1));
        AreaFieldValue Value(int slot, int value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
        var scripts = dialog is { } number ? new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(ScrPoint.Dialog, [0, 0, number])], null)
            : new AreaFieldValue(31, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null);
        return row with
        {
            EffectiveFields = [.. row.EffectiveFields.Where(f => f.Slot is not (19 or 31 or 36 or 84 or 85)), Value(19, spell), scripts, Value(36, critter), Value(84, 50), Value(85, socialClass)],
        };
    }

    internal static void On(Action<TalkWorld> test, int socialClass = 0)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-6903-");
        try
        {
            void Write(string relative, byte[] bytes)
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            static byte[] Lines(string letter, params int[] groups) =>
                Encoding.ASCII.GetBytes(string.Concat(groups.Order().Select(number => $"{{{number}}}{{{letter}{number}}}")));
            Write("tig.dat", AreaOwnerFixture.Dat());
            Write("modules/Syn.dat", AreaOwnerFixture.Dat());
            foreach (var file in new[] { "m2m", "m2f", "f2f", "f2m" })
            {
                Write($"modules/Syn/mes/gd_cls_{file}.mes", [.. Encoding.ASCII.GetBytes($"{{10000}}{{{Neutral}}}{{13000}}{{{Neutral}}}"), .. Lines("L", [.. new[] { 16000, 17000, 18000, 19000, 20000, 22000 }.SelectMany(group => new[] { group, group + 100 })])]);
                Write($"modules/Syn/mes/gd_npc_{file}.mes", Lines("N", 1500));
                Write($"modules/Syn/mes/gd_rce_{file}.mes", Lines("R", [.. Enumerable.Range(0, 10).Select(block => 6000 + 50 * block)]));
            }
            foreach (var (number, text) in new[] { (Greeter, "g:"), (SlotsOff, "g:1 0, 2 0, 3 0, 4 0, 6 0, 7 0, 8 0") })
            {
                var program = AreaScriptTeleportCallTests.Program((ScrCatalogue.Action.Dialog, [(3, 1)]), (ScrCatalogue.Action.ReturnSkipDefault, []));
                if (number == Greeter) BinaryPrimitives.WriteUInt32LittleEndian(program.AsSpan(48), ScrCatalogue.FileFlag.DeathSpeech);
                Write($"modules/Syn/scr/00{number}talk.scr", program);
                Write($"modules/Syn/dlg/00{number}talk.dlg", Encoding.ASCII.GetBytes($"{{1}}{{{text}}}{{}}{{}}{{}}{{}}{{}}{{2}}{{Bye.}}{{}}{{1}}{{}}{{0}}{{}}"));
            }
            Write("modules/Syn/rules/gamerep.mes", Encoding.ASCII.GetBytes("{1000}{0 0 0, 5 0 0}"));
            Write("modules/Syn/mes/gamereplog.mes", Encoding.ASCII.GetBytes("{1000}{Name}"));
            Write("modules/Syn/mes/game_rp_npc_m2m.mes", Encoding.ASCII.GetBytes("{1000}{Hero}"));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            using var source = new AreaOwnerFixture(motionBodies: true);
            var area = source.Owner.LoadStrict();
            var map = area.RuntimeMap;
            AreaObjectRecord[] followers = [Row('d', map), Row('e', map, spell: Summoned, critter: Animal), Row('f', map, spell: Summoned)];
            var speakers = new Dictionary<int, AreaSpeaker>
            {
                [Greeter] = new(0, Row('a', map, socialClass, dialog: Greeter), Greeter, 66, 12),
                [SlotsOff] = new(1, Row('b', map, socialClass, dialog: SlotsOff), SlotsOff, 66, 12),
            };
            using var session = ConversationSessionFixture.CreateWithHero(map);
            var host = new AreaConversationHost(area, [.. speakers.Values], content, session);
            var use = new AreaUseScriptHost(session, map, [.. speakers.Values.Select(speaker => speaker.Row), .. followers], [], content, AreaScriptEmptyWorld.World);
            WorldAssembly.LinkTalkScripts(host, () => use);
            test(new(host, session, speakers, followers));
        }
        finally { root.Delete(true); }
    }
}
