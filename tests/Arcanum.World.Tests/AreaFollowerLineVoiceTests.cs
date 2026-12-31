using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Simulation.Party;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-2555 (FR-DIALOG-003, FR-AUDIO-003; tail of ARC-AI-1640): the conversation host's follower lines carry the voice of the speaker's override record and the gender of their listener (stat 26 of the listener
/// object, 0x5688D0 picks the voice file by it): the hero's for the hero, the NPC's own for an NPC listener (a dialog speaker of the host or any other object row of the map), none without a listener.
/// Synthetic content: one override dialog with the taunt record 12023 and the race-group-1000 record 11000, empty generated line files.
/// </summary>
[TestClass]
public sealed class AreaFollowerLineVoiceTests
{
    private const int Script = 777;
    private static readonly LoyaltyLines Taunt = new(2400, 2499);

    [TestMethod]
    public void A_follower_line_carries_the_voice_of_the_override_record_and_the_gender_of_its_listener()
    {
        using var f = Fixture.Create();
        var voice = (Script << 16) | 42;
        var hero = f.Host.Profile.Pc.Gender;
        var said = f.Host.SayFollowerLine(f.Speaker, Taunt)!;
        Assert.AreEqual(new AreaSaidLine("Ha", voice, hero), said, "the hero listener: the hero's gender");
        Assert.AreEqual(new AreaSaidLine("Ha", voice, DialogPcGender.Female), f.Host.SayFollowerLine(f.Speaker, Taunt, f.FemaleEntity), "a dialog speaker as listener: its own gender");
        Assert.AreEqual(new AreaSaidLine("Ha", voice, DialogPcGender.Male), f.Host.SayFollowerLine(f.Speaker, Taunt, f.MaleEntity), "a male NPC listener");
        Assert.AreEqual(new AreaSaidLine("Ha", voice, null), f.Host.SayFollowerLine(f.Speaker, Taunt, null), "no listener: no gender");
        Assert.IsNull(f.Host.SayFollowerLine(f.Speaker, new LoyaltyLines(5000, 5099)), "no override record of that range and empty generated files: nothing said");
    }

    [TestMethod]
    public void A_race_line_carries_the_voice_and_the_listener_gender_the_same_way()
    {
        using var f = Fixture.Create();
        var voice = (Script << 16) | 7;
        Assert.AreEqual(new AreaSaidLine("Bah", voice, f.Host.Profile.Pc.Gender), f.Host.SayRaceLine(f.Speaker, 1000));
        Assert.AreEqual(new AreaSaidLine("Bah", voice, DialogPcGender.Female), f.Host.SayRaceLine(f.Speaker, 1000, f.FemaleEntity));
        Assert.AreEqual(new AreaSaidLine("Bah", voice, null), f.Host.SayRaceLine(f.Speaker, 1000, null));
    }

    [TestMethod]
    public void The_listener_gender_is_read_for_an_object_row_the_host_holds_no_speaker_for_and_falls_back_to_the_hero_for_an_unknown_one()
    {
        using var f = Fixture.Create();
        Assert.AreEqual(DialogPcGender.Female, f.Host.SayFollowerLine(f.Speaker, Taunt, f.FemaleLeaderEntity)!.ListenerGender, "a map NPC that is no dialog speaker (the leader of the near-death line)");
        Assert.AreEqual(f.Host.Profile.Pc.Gender, f.Host.SayFollowerLine(f.Speaker, Taunt, "oid:critter:9")!.ListenerGender, "an object the map does not hold: the hero's gender");
        Assert.AreEqual(DialogPcGender.Female, f.Host.SayFollowerLine(f.Speaker, Taunt, f.CarriedEntity)!.ListenerGender, "ARC-WORLD-5877: a companion carried from another map: its own");
    }

    // The refusal line 0x413A90 through 0x418780 and 0x416B00: the gd_npc file by the gender pair, the override record's raw text by the listener's gender, a generated line's @pcname@ the listener's name without an observer.
    [TestMethod]
    public void A_line_to_an_npc_listener_takes_its_file_override_text_and_name_from_that_listener()
    {
        using var f = Fixture.Create();
        LoyaltyLines generated = new(1800, 1899), overridden = new(1600, 1699);
        var hero = f.Host.NamesFor(f.Speaker).PcName;
        var (heroFile, heroTitle) = f.Host.Profile.Pc.Gender == DialogPcGender.Female ? ("m2f", "Madam") : ("m2m", "Sir");
        Assert.AreEqual($"m2f {hero}", f.Host.SayFollowerLine(f.Speaker, generated, f.FemaleLeaderEntity)!.Text, "no name source: the hero's name stays");

        using var session = ConversationSessionFixture.Create();
        var uses = new AreaUseScriptHost(session, 1, [], [], null, null) { ObjectName = (row, recognition, _) => $"{AreaConversationState.EntityId(row)}/{recognition}" };
        f.Host.Scripts.QueryHost = () => uses;
        string Name(string entity) => $"{entity}/{CritterRecognition.NotRecognized}";
        Assert.AreEqual($"m2f {Name(f.FemaleLeaderEntity)}", f.Host.SayFollowerLine(f.Speaker, generated, f.FemaleLeaderEntity)!.Text);
        Assert.AreEqual($"m2m {Name(f.MaleEntity)}", f.Host.SayFollowerLine(f.Speaker, generated, f.MaleEntity)!.Text);
        Assert.AreEqual("Madam", f.Host.SayFollowerLine(f.Speaker, overridden, f.FemaleLeaderEntity)!.Text);
        Assert.AreEqual("Sir", f.Host.SayFollowerLine(f.Speaker, overridden, f.MaleEntity)!.Text);
        Assert.AreEqual($"{heroFile} {hero}", f.Host.SayFollowerLine(f.Speaker, generated)!.Text, "the hero as listener: as before");
        Assert.AreEqual(heroTitle, f.Host.SayFollowerLine(f.Speaker, overridden)!.Text);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly DirectoryInfo _root;
        private readonly ScriptContent _content;
        private Fixture(DirectoryInfo root, ScriptContent content) { _root = root; _content = content; }
        public AreaConversationHost Host { get; private set; } = null!;
        public AreaSpeaker Speaker { get; private set; } = null!;
        public string MaleEntity { get; private set; } = "";
        public string FemaleEntity { get; private set; } = "";
        public string FemaleLeaderEntity { get; private set; } = "";
        public string CarriedEntity { get; private set; } = "";
        private Arcanum.Session.GameSessionOwner? _session;

        public static Fixture Create()
        {
            var root = Directory.CreateTempSubdirectory("arc-ai-2555-");
            void Write(string relative, byte[] bytes)
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            // The taunt record 12023 (11999 + 2400 / 100) and the race record 11000 (10999 + 1000 / 1000); the condition field " 42" / " 7" is the voice number.
            var dlg = Encoding.Latin1.GetBytes("{12023}{Ha}{Ha}{}{ 42}{}{}{11000}{Bah}{Bah}{}{ 7}{}{}{12015}{Sir}{Madam}{}{}{}{}");
            Write("tig.dat", AreaOwnerFixture.Dat());
            Write("modules/Syn.dat", AreaOwnerFixture.Dat(("dlg\\00777talk.dlg", dlg), ("scr\\00777talk.scr", new byte[64])));
            foreach (var file in new[] { "m2m", "m2f", "f2f", "f2m" }) Write($"modules/Syn/mes/gd_npc_{file}.mes", Encoding.ASCII.GetBytes($"{{1800}}{{{file} @pcname@}}"));
            Write("modules/Syn/rules/gamerep.mes", Encoding.ASCII.GetBytes("{1000}{0 0 0, 5 0 0}"));
            Write("modules/Syn/mes/gamereplog.mes", Encoding.ASCII.GetBytes("{1000}{Name}"));
            Write("modules/Syn/mes/game_rp_npc_m2m.mes", Encoding.ASCII.GetBytes("{1000}{Hero}"));
            var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            var loaded = AreaGreetingTexts.Load(content.Plan);
            Assert.AreEqual(AreaGreetingTextsStatus.Ready, loaded.Status, loaded.Detail);
            var fixture = new Fixture(root, content);
            using var source = new AreaOwnerFixture(motionBodies: true);
            var area = source.Owner.LoadStrict();
            var template = area.Objects.First(o => o.WorldX is not null && o.WorldY is not null);
            AreaObjectRecord Npc(int index, int gender, bool dialog) => template with
            {
                Type = 16,
                Key = template.Key with { ObjectIdSha256 = new string((char)('a' + index), 64), SourceIndex = 100 + index },
                EffectiveFields = [.. Fields(gender), dialog ? OverrideScripts() : Empty(31)],
            };
            var speakerRow = Npc(0, 1, true);
            var male = Npc(1, 1, true);
            var female = Npc(2, 0, true);
            var leader = Npc(3, 0, false);
            AreaSpeaker Of(int index, AreaObjectRecord row) => new(index, row, Script, row.WorldX!.Value, row.WorldY!.Value);
            fixture.Speaker = Of(0, speakerRow);
            fixture.MaleEntity = AreaConversationState.EntityId(male);
            fixture.FemaleEntity = AreaConversationState.EntityId(female);
            fixture.FemaleLeaderEntity = AreaConversationState.EntityId(leader);
            var carried = Npc(4, 0, false);
            fixture.CarriedEntity = AreaConversationState.EntityId(carried);
            var elsewhere = new AreaInventoryMap(area.RuntimeMap + 1, new([new(fixture.CarriedEntity, SessionHolderKind.Npc, false, false, [], [])], []), new Dictionary<string, AreaObjectRecord> { [fixture.CarriedEntity] = carried });
            var plan = new AreaSourcePlan(area.CatalogueMap, area.RuntimeMap, new(1452, 1290), 2, "maps/test", area.Inputs, []);
            var snapshot = new AreaSnapshot(new object(), 1, plan, area.Sectors, area.Terrain, [speakerRow, male, female, leader], area.Visuals, area.Reconciliation, area.Endpoints);
            fixture._session = ConversationSessionFixture.Create(area.RuntimeMap);
            fixture.Host = new AreaConversationHost(snapshot, new(area.RuntimeMap), [fixture.Speaker, Of(1, male), Of(2, female)], content, fixture._session, false, inventory: new AreaInventoryHost([elsewhere]));
            return fixture;
        }

        private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
        private static AreaFieldValue Array(int slot, params long[] values) =>
            new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. values.Select((value, key) => new AreaSparseElement(key, [value]))], null);
        private static AreaFieldValue Empty(int slot) => new(slot, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null);
        private static AreaFieldValue OverrideScripts() => new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(AreaGreeting.OverrideScriptPoint, [0, 0, Script])], null);

        // A human NPC's critter and NPC blocks (as AreaAiShotTests builds one) with the gender stat 26 (1 male, 0 female).
        private static AreaFieldValue[] Fields(int gender)
        {
            var stats = new long[28];
            System.Array.Fill(stats, 10L);
            stats[26] = gender;
            stats[27] = 0;
            return
            [
                Field(0, 0x20000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 20), Field(27, 0), Field(28, 0), Field(29, 4), Array(30),
                Field(36, 0), Field(37, 0), Array(38, stats), Array(39, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8), Array(40), Array(41), Field(42, 10), Field(43, 0), Field(44, 0), Field(45, 0), Empty(46), Empty(47),
                Field(57, 0), Field(63, 0), Field(69, 0), Field(71, 0), Field(74, 10), Field(75, 10), Field(81, 0), Field(82, 0), Field(84, 0), Field(85, 0), Field(89, 0), Array(92),
            ];
        }

        public void Dispose() { _session?.Dispose(); _content.Dispose(); _root.Delete(true); }
    }
}
