using System.Buffers.Binary;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-3645 (slice 2o of epic #3523, ledger SS2) over invented slide scripts and an invented map (no original data): a slide run's effects are applied through the shared applier, by the shown map's use host
/// (every family, the outputs waiting for the viewer) or, without a shown map, to the session (the script stores); the slides are queued either way.
/// </summary>
[TestClass]
public sealed class AreaSlideScriptsTests
{
    private const int Map = 1, EndGame = 997, Death = 998, Credits = 999, Ending = 2921, Quest = 1010, Gadget = 15086;
    private const byte Global = 1, Number = 3, PcVar = 5, PcFlagKind = 6;
    private static readonly (byte, int) Hero = ((byte)ScrFocusKind.Player, 0);

    private sealed class OpenMap : IDropMap
    {
        public CellCoord? Step(CellCoord from, int rotation) => rotation == 8 ? from : new(from.X + 1, from.Y);
        public DropPath Path(CellCoord from, CellCoord to, DropOwner who) => new(0, 0, []);
        public bool HasCritter(CellCoord cell) => false;
    }

    // Lines of (action type, operands (kind, value)).
    private static byte[] Script(params (int Type, (byte Kind, int Value)[] Operands)[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
        {
            var slot = bytes.AsSpan(64 + line * 132 + 44, 44);
            BinaryPrimitives.WriteInt32LittleEndian(slot, lines[line].Type);
            for (var i = 0; i < lines[line].Operands.Length; i++)
            {
                slot[4 + i] = lines[line].Operands[i].Kind;
                BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], lines[line].Operands[i].Value);
            }
        }
        return bytes;
    }

    private static (int, (byte, int)[]) Do(int type, params (byte, int)[] operands) => (type, operands);
    private static (int, (byte, int)[]) Queue(int slide) => Do(ScrCatalogue.Action.QueueSlide, (Number, slide));
    private static (int, (byte, int)[]) Done => Do(ScrCatalogue.Action.ReturnRunDefault);

    private static void WithContent(IReadOnlyDictionary<int, byte[]> scripts, Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-3645-");
        try
        {
            void Write(string relative, byte[] bytes)
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            Write("tig.dat", AreaOwnerFixture.Dat());
            Write("modules/Syn.dat", AreaOwnerFixture.Dat());
            foreach (var (number, bytes) in scripts) Write($"scr/{number:D5}slide.scr", bytes);
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static AreaUseScriptHost UseHost(GameSessionOwner session, ScriptContent content, List<ScrTeleport> teleported)
    {
        var world = new AreaScriptWorld(() => new CellCoord(300, 400), _ => false,
            prototype => prototype == Gadget - AreaPrototypeItems.PrototypeOffset ? new AreaPrototypeItem(new(SessionItemType.Generic, Gadget, 7001, Gadget), 0x1234, new(1)) : null,
            () => new OpenMap(), HeroTeleportRefusal: _ => null, RequestHeroTeleport: teleported.Add);
        return new AreaUseScriptHost(session, Map, [], [], content, world);
    }

    private static bool Flag(GameSessionOwner session, int index) =>
        session.Flags.Read(new GlobalFlagReadRequest(new GlobalFlagRequestId(Guid.NewGuid()), session.Flags.Version, new FlagId(index))).Value == true;

    private static byte[] Stores() => Script(Do(ScrCatalogue.Action.Assign, (Global, 7), (Number, 41)), Do(ScrCatalogue.Action.Add, (Global, 7), (Global, 7), (Number, 1)),
        Do(ScrCatalogue.Action.Assign, (PcVar, (int)ScrFocusKind.Player << 16 | 3), (Number, 5)), Do(ScrCatalogue.Action.Assign, (PcFlagKind, (int)ScrFocusKind.Player << 16 | 4), (Number, 1)),
        Queue(11), Done);

    [TestMethod]
    [DataRow(false, DisplayName = "no shown map")]
    [DataRow(true, DisplayName = "the shown map's use host")]
    public void An_assignment_to_the_script_stores_is_kept_with_and_without_a_shown_map(bool shown)
    {
        WithContent(new Dictionary<int, byte[]> { [EndGame] = Stores() }, content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(Map);
            var result = AreaSlideScripts.Run(AreaSlideKind.EndGame, content, session, shown ? UseHost(session, content, []) : null);
            CollectionAssert.AreEqual(new[] { 11 }, result.Slides.ToArray(), result.Detail);
            Assert.AreEqual(42, session.QueryGlobalVariable(7), result.Detail);
            Assert.AreEqual(5, session.QueryPcVariable(3));
            Assert.IsTrue(session.QueryPcFlag(4));
        });
    }

    // ARC-SCRIPT-4374 (IAT21): the narrow run applies its script stores at their line (the arithmetic of line 2 reads line 1's live store), so no store overlay is collected; nothing stays for the finish.
    [TestMethod]
    public void The_narrow_run_applies_its_stores_at_their_line_and_collects_no_overlay()
    {
        WithContent(new Dictionary<int, byte[]> { [EndGame] = Stores() }, content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(Map);
            var result = AreaSlideScripts.RunNarrow(EndGame, content, session, out var failed);
            Assert.IsNull(failed);
            Assert.AreEqual(0, result.Effects.GlobalFlags.Count);
            Assert.AreEqual(0, result.Effects.GlobalVariables.Count);
            Assert.AreEqual(0, result.Effects.PcVariables.Count);
            Assert.AreEqual(0, result.Effects.PcFlags.Count);
            Assert.AreEqual(42, session.QueryGlobalVariable(7));
            Assert.AreEqual(5, session.QueryPcVariable(3));
            Assert.IsTrue(session.QueryPcFlag(4));
        });
    }

    [TestMethod]
    public void A_called_ending_script_s_stores_apply_and_its_slides_follow_the_caller_s()
    {
        WithContent(new Dictionary<int, byte[]>
        {
            [EndGame] = Script(Queue(1), Do(ScrCatalogue.Action.CallScript, (Number, Ending), (Number, 0), (0, 0), (1, 0)), Queue(3), Done),
            [Ending] = Script(Do(ScrCatalogue.Action.Assign, (Global, 9), (Number, 2)), Queue(2), Done),
        }, content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(Map);
            var result = AreaSlideScripts.Run(AreaSlideKind.EndGame, content, session, UseHost(session, content, []));
            CollectionAssert.AreEqual(new[] { 1, 2, 3 }, result.Slides.ToArray(), result.Detail);
            Assert.AreEqual(2, session.QueryGlobalVariable(9));
        });
    }

    [TestMethod]
    public void Global_flags_story_state_quests_and_deferred_calls_apply_through_the_use_host()
    {
        WithContent(new Dictionary<int, byte[]>
        {
            [Death] = Script(Do(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), Do(ScrCatalogue.Action.SetStoryState, (Number, 4)),
                Do(ScrCatalogue.Action.SetPcQuestState, Hero, (Number, Quest), (Number, (int)SessionQuestState.Completed)),
                Do(ScrCatalogue.Action.CallScriptIn, (Number, Ending), (Number, 0), (0, 0), (1, 0), (Number, 30)), Queue(0), Done),
        }, content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(Map);
            var result = AreaSlideScripts.Run(AreaSlideKind.Death, content, session, UseHost(session, content, []));
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, result.Effects!.Outcome, result.Detail);
            Assert.IsTrue(Flag(session, 3));
            Assert.AreEqual(4, session.QueryStoryState());
            Assert.AreEqual(SessionQuestState.Completed, session.QueryQuest(Quest)!.Value.State);
            Assert.AreEqual(Ending, session.QueryScriptCalls().Single().Call.Script);
            CollectionAssert.AreEqual(new[] { 0 }, result.Slides.ToArray());
        });
    }

    [TestMethod]
    public void Sounds_readings_fades_the_end_game_and_the_schematic_window_wait_in_the_use_host_for_the_viewer()
    {
        WithContent(new Dictionary<int, byte[]>
        {
            [Credits] = Script(Do(ScrCatalogue.Action.PlaySound, (Number, 2901)), Do(ScrCatalogue.Action.ShowBook, (Number, 1020), Hero),
                Do(ScrCatalogue.Action.Fade, (Number, 5), (Number, 0), (Number, 3), (Number, 0)), Do(ScrCatalogue.Action.EndGame), Do(ScrCatalogue.Action.StartSchematicUi, Hero),
                Do(ScrCatalogue.Action.UseAmmoUnits, (Number, 1), Hero), Do(ScrCatalogue.Action.SetAutoLevelScheme, Hero, (Number, 3)), Queue(45), Done),
        }, content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(Map);
            var use = UseHost(session, content, []);
            var result = AreaSlideScripts.Run(AreaSlideKind.Credits, content, session, use);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, result.Effects!.Outcome, result.Detail);
            Assert.IsTrue(use.TakeSounds().Any(sound => sound.Id == 2901));
            Assert.AreEqual(1, use.TakeReadings().Count);
            Assert.IsTrue(use.TakeEndGame());
            Assert.AreEqual(1, use.TakeSchematics().Count);
            CollectionAssert.AreEqual(new[] { 45 }, result.Slides.ToArray());
        });
    }

    [TestMethod]
    public void World_changes_creations_object_states_and_the_hero_s_teleport_apply_through_the_use_host()
    {
        WithContent(new Dictionary<int, byte[]>
        {
            [EndGame] = Script(Do(ScrCatalogue.Action.ToggleSectorBlocked, (Number, 2), (Number, 3)), Do(ScrCatalogue.Action.CreateObject, (Number, Gadget - AreaPrototypeItems.PrototypeOffset), Hero),
                Do(ScrCatalogue.Action.ToggleInvulnerability, Hero), Do(ScrCatalogue.Action.Teleport, Hero, (Number, 5000), (Number, 31), (Number, 41)), Queue(1), Done),
        }, content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(Map);
            var teleported = new List<ScrTeleport>();
            var use = UseHost(session, content, teleported);
            var result = AreaSlideScripts.Run(AreaSlideKind.EndGame, content, session, use);
            Assert.AreEqual(AreaScriptedUseOutcome.Teleport, result.Effects!.Outcome, result.Detail);
            Assert.IsTrue(session.QuerySectorBlocked(new(Map), 2, 3));
            Assert.AreEqual(1, use.TakeCreations().Count);
            Assert.AreEqual((31, 41), (teleported.Single().X, teleported.Single().Y));
            CollectionAssert.AreEqual(new[] { 1 }, result.Slides.ToArray());
        });
    }

    [TestMethod]
    public void Effects_the_use_host_refuses_leave_the_slides_queued()
    {
        // A teleport the host cannot take (no seams of the shown map): the run is refused, the show still has its slides; the flag written before the teleport applied at its line (ARC-SCRIPT-4359).
        WithContent(new Dictionary<int, byte[]>
        {
            [EndGame] = Script(Do(ScrCatalogue.Action.SetGlobalFlag, (Number, 3)), Do(ScrCatalogue.Action.Teleport, Hero, (Number, 5000), (Number, 31), (Number, 41)), Queue(4), Done),
        }, content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(Map);
            var result = AreaSlideScripts.Run(AreaSlideKind.EndGame, content, session, new AreaUseScriptHost(session, Map, [], [], content));
            Assert.AreEqual(AreaScriptedUseOutcome.TeleportRefused, result.Effects!.Outcome, result.Detail);
            Assert.IsTrue(Flag(session, 3), "applied at its line, before the refused teleport");
            CollectionAssert.AreEqual(new[] { 4 }, result.Slides.ToArray());
        });
    }

    [TestMethod]
    public void A_use_host_without_script_content_leaves_the_slides_and_the_stores_to_the_slide_content()
    {
        WithContent(new Dictionary<int, byte[]> { [Death] = Stores() }, content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(Map);
            var result = AreaSlideScripts.Run(AreaSlideKind.Death, content, session, new AreaUseScriptHost(session, Map, [], [], null));
            Assert.AreEqual(AreaScriptedUseOutcome.ContentUnavailable, result.Effects!.Outcome, result.Detail);
            CollectionAssert.AreEqual(new[] { 11 }, result.Slides.ToArray(), result.Detail);
            Assert.AreEqual(42, session.QueryGlobalVariable(7));
        });
    }

    [TestMethod]
    public void Without_a_session_a_slide_script_still_queues_its_slides()
    {
        WithContent(new Dictionary<int, byte[]> { [Credits] = Stores() }, content =>
            CollectionAssert.AreEqual(new[] { 11 }, AreaSlideScripts.Run(AreaSlideKind.Credits, content, null).Slides.ToArray()));
    }

    [TestMethod]
    public void The_use_host_set_covers_the_slide_set_and_every_effect_action_but_a_conversation()
    {
        Assert.IsTrue(ScrAdmissionSet.SlideScripts.IsSubsetOf(AreaSlideScripts.Admission));
        foreach (var action in ScrEffectApplier.HostEffectActions) Assert.IsTrue(AreaSlideScripts.Admission.Actions.Contains(action), action.ToString());
        Assert.IsFalse(AreaSlideScripts.Admission.Actions.Contains(ScrCatalogue.Action.Dialog));
    }
}
