using System.Security.Cryptography;
using System.Text;
using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-WORLD-015: an original pre-made hero becomes the session's player character and decides which of Virgil's original
/// DLG replies are offered. This checks the Data → Session → Scripting seam on real data; since ARC-WORLD-027 the viewer's
/// conversation host takes the hero's facts from the session and the viewer starts a hero with <c>--hero</c>. Opt-in: ARC_AREA_CONVERSATION_GAME_ROOT names the
/// user-owned installation (read-only). Structural identifiers only; no original text is asserted or printed.
/// </summary>
[TestClass]
public sealed class StartingHeroTests
{
    [TestMethod, TestCategory("RealData")]
    public void Original_pre_made_heroes_start_the_session_and_gate_virgils_replies()
    {
        var root = Environment.GetEnvironmentVariable("ARC_AREA_CONVERSATION_GAME_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("ARC_AREA_CONVERSATION_GAME_ROOT is required.");
        string P(string relative) => Path.Combine(root, relative);
        var sources = Sources(root);
        using var data = AreaOriginalValidator.OpenFiles(P("modules/Arcanum.dat"), P("arcanum1.dat"), P("arcanum2.dat"), P("modules/Arcanum/maps/qrmvs-420-1zjcnpgn"), P("data/proto"));
        var snapshot = data.LoadStrict();
        var document = VirgilDialog(P("arcanum3.dat"));

        // 16069, the half-elf man: race effect 67 raises DX, BE and magick points, lowers CN; its four tech-skill changes are the
        // hero's innate skill changes since ARC-SKILLS-002, and only age is outside the session. Set 20: 385 gold, a weapon and
        // two armours.
        using var halfElf = Start(sources, 16069, snapshot.RuntimeMap, out var dropped);
        Assert.AreEqual(1, dropped, "age");
        Assert.AreEqual(4, halfElf.QueryHero()!.InnateSkills.Count(c => c.Cause == EffectCause.Race && SkillRules.IsTech(c.Skill)), "four tech skills");
        var stats = halfElf.QueryHeroStats(new(0))!.Value.Snapshot!;
        Assert.AreEqual((9, 9, 7, 8, 1), (stats.GetEffective(CharacterStat.Dexterity), stats.GetEffective(CharacterStat.Beauty),
            stats.GetEffective(CharacterStat.Constitution), stats.GetEffective(CharacterStat.Intelligence), stats.GetEffective(CharacterStat.MagickPoints)));
        Assert.AreEqual((16089, 1, 5, 0), (halfElf.QueryHero()!.Prototype, halfElf.QueryHero()!.Level, halfElf.QueryHero()!.UnspentPoints,
            halfElf.QueryHero()!.Alignment));
        Assert.AreEqual(385, halfElf.QueryGold());
        CollectionAssert.AreEqual(new[] { ("kit:1", SessionItemType.Weapon, 6049), ("kit:2", SessionItemType.Armor, 8188), ("kit:3", SessionItemType.Armor, 8069) },
            halfElf.QueryHeroKit().Select(item => (item.Entity, item.Kind.Type, item.Kind.Prototype)).ToArray());
        Assert.IsTrue(halfElf.QueryHeroKit().All(item => item.Kind.Name > 0));
        Assert.AreEqual(0, halfElf.QueryPcInventory().Count, "nothing taken from the world");
        Assert.AreEqual(new DialogPcFacts(DialogPcGender.Male, 8, false, 3), halfElf.QueryHeroDialogFacts());

        // 16070, the half-ogre man: intelligence 8 − 4 = 4 is at the low-intelligence threshold.
        using var halfOgre = Start(sources, 16070, snapshot.RuntimeMap, out _);
        Assert.AreEqual(new DialogPcFacts(DialogPcGender.Male, 4, false, 7), halfOgre.QueryHeroDialogFacts());
        Assert.AreEqual(12, halfOgre.QueryHeroStats(new(0))!.Value.Snapshot!.GetEffective(CharacterStat.Strength));

        // 16075, the human woman: no race change, female effect 330 (ST −1, CN +1), set 23 with 300 gold.
        using var woman = Start(sources, 16075, snapshot.RuntimeMap, out _);
        Assert.IsNull(woman.QueryHero()!.RaceEffect);
        Assert.AreEqual(330, woman.QueryHero()!.GenderEffect!.EffectId);
        Assert.AreEqual((7, 9), (woman.QueryHeroStats(new(0))!.Value.Snapshot!.GetEffective(CharacterStat.Strength),
            woman.QueryHeroStats(new(0))!.Value.Snapshot!.GetEffective(CharacterStat.Constitution)));
        Assert.AreEqual((300, 3), (woman.QueryGold(), woman.QueryHeroKit().Count));

        // Virgil's first talk (SCR line 4 → DLG node 1) walked with each hero's facts, choosing as the viewer test does. His own base reaction is 60 (ARC-AI-5567; the talk read 50 for
        // every NPC before, which gave this hero replies 4 and 7): the half-elf man stands at 62, past the gate re62 of replies 2 and 6. Replies 4 and 7 say the same and raise him to 61.
        CollectionAssert.AreEqual(new[] { "1:2,6", "9:10,11", "15:16,17", "19:20,21,22,23", "24:25", "30:31", "32:33", "35:36,40,48,53",
            "57:58,59,63", "71:72,73", "120:121,122", "210:211,212", "74:75,76" }, Walk(document, snapshot, halfElf));
        CollectionAssert.AreEqual(new[] { "1:5", "9:12,13", "220:221", "222:223", "225:226,227", "228:229,230", "74:77" },
            Walk(document, snapshot, halfOgre), "the low-intelligence replies");
        var womanWalk = Walk(document, snapshot, woman);
        CollectionAssert.Contains(womanWalk, "24:26", "a reply for women");
        CollectionAssert.Contains(womanWalk, "35:36,37,45,53", "replies for a human woman");

        // The hero survives a save and load with its stats, gold and kit.
        using var loaded = ConversationSessionFixture.SaveAndLoad(halfElf);
        Assert.AreEqual(halfElf.QueryHeroDialogFacts(), loaded.QueryHeroDialogFacts());
        Assert.AreEqual(9, loaded.QueryHeroStats(new(0))!.Value.Snapshot!.GetEffective(CharacterStat.Dexterity));
        Assert.AreEqual(385, loaded.QueryGold());
        CollectionAssert.AreEqual(halfElf.QueryHeroKit().ToArray(), loaded.QueryHeroKit().ToArray());
    }

    [TestMethod, TestCategory("RealData")]
    public void The_viewer_loads_every_pre_made_hero_with_its_main_menu_flag()
    {
        var root = Environment.GetEnvironmentVariable("ARC_AREA_CONVERSATION_GAME_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("ARC_AREA_CONVERSATION_GAME_ROOT is required.");
        var module = Path.Combine(root, "modules", "Arcanum.dat");
        var names = AreaHover.LoadNames(module);
        Assert.AreEqual(AreaNamesStatus.Ready, names.Status, names.Detail);
        // ARC-RES-027 table: gold and kit size per hero; CC-07: MainMenu.mes 551..562 are flags 2350..2361 in order.
        int[] gold = [385, 385, 385, 385, 385, 370, 385, 385, 300, 370, 385, 385];
        int[] kit = [4, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3, 3];
        foreach (var premade in AreaStartingHero.Premade)
        {
            var load = AreaStartingHero.Load(module, premade);
            Assert.AreEqual(AreaHeroStatus.Ready, load.Status, $"{premade.Name} {load.Detail}");
            Assert.AreEqual(2350 + premade.Index, load.Flag, premade.Name);
            Assert.IsTrue(load.Experience is { } experience && experience.Levels.Threshold(2) > 0, "ARC-UI-007: the experience data comes with the hero");
            Assert.AreEqual(premade.BasicPrototype + 20, load.Definition!.Prototype);
            Assert.AreEqual((gold[premade.Index], kit[premade.Index]), (load.Definition.Gold, load.Definition.Kit.Count), premade.Name);
            Assert.AreEqual(premade.Name.EndsWith("-female", StringComparison.Ordinal) ? CharacterGender.Female : CharacterGender.Male, load.Definition.Gender);
            // The inventory window names every kit item from its description number (no bracketed fallback label).
            Assert.IsTrue(load.Definition.Kit.Select((item, index) => AreaInventoryHost.KitName(new($"kit:{index + 1}", item.Kind), names.Catalog))
                .All(name => !name.StartsWith('[')), premade.Name);
        }
        var halfOgre = AreaStartingHero.Load(module, AreaStartingHero.Find("half-ogre-male")!);
        using var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(),
            AreaGridSession.Cell(AreaGridSession.Spawn), 1, halfOgre).Owner!;
        Assert.AreEqual(new DialogPcFacts(DialogPcGender.Male, 4, false, 7), session.QueryHeroDialogFacts());
        var flags = session.Flags;
        Assert.AreEqual(true, flags.Read(new(new(Guid.NewGuid()), flags.Version, new FlagId(2353))).Value);
        Assert.AreEqual(AreaHeroStatus.ModuleOutsideGameRoot, AreaStartingHero.Load(Path.Combine(root, "arcanum1.dat"), halfOgre.Hero).Status);
    }

    /// <summary>ARC-WORLD-085: every pre-made hero's kit keeps its prototypes' weight facts, and the hero starts with its carried weight,
    /// carry weight and encumbrance level (prints them per hero; no original text).</summary>
    [TestMethod, TestCategory("RealData")]
    public void Every_premade_hero_carries_its_kits_weight()
    {
        var root = Environment.GetEnvironmentVariable("ARC_AREA_CONVERSATION_GAME_ROOT");
        if (string.IsNullOrEmpty(root)) Assert.Inconclusive("ARC_AREA_CONVERSATION_GAME_ROOT is required.");
        var module = Path.Combine(root, "modules", "Arcanum.dat");
        var carried = new List<string>();
        foreach (var premade in AreaStartingHero.Premade)
        {
            var load = AreaStartingHero.Load(module, premade);
            Assert.AreEqual(AreaHeroStatus.Ready, load.Status, $"{premade.Name} {load.Detail}");
            Assert.IsTrue(load.Definition!.Kit.All(item => item.Weight.Weight > 0), premade.Name + ": every kit item weighs something");
            var created = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(),
                AreaGridSession.Cell(AreaGridSession.Spawn), 1, load);
            Assert.AreEqual(GameSessionFailure.None, created.Failure, premade.Name);
            using var session = created.Owner!;
            var carry = session.QueryHeroCarry()!;
            Assert.AreEqual(load.Definition.Kit.Sum(item => item.Weight.Weight + (item.Weight.Complexity == 0 ? item.Weight.MagicWeight : 0)), carry.Weight,
                premade.Name + ": the kit's weights (no adjusted magickal item)");
            carried.Add($"{premade.Name}: {carry.Weight}/{carry.CarryWeight} level {carry.Level}");
        }
        Console.WriteLine(string.Join(Environment.NewLine, carried));
        // First observation 2026-10-28: every kit is light (level 0); the carry weight is 500 × the effective strength.
        CollectionAssert.AreEqual(new[]
        {
            "halfling-male: 80/2500 level 0", "gnome-male: 70/4000 level 0", "half-elf-male: 70/4000 level 0", "half-ogre-male: 70/6500 level 0",
            "elf-male: 70/3500 level 0", "human-male: 140/4000 level 0", "half-orc-male: 70/5000 level 0", "dwarf-male: 70/4500 level 0",
            "human-female: 80/3500 level 0", "elf-female: 140/3500 level 0", "half-orc-female: 70/4000 level 0", "half-elf-female: 70/3500 level 0",
        }, carried);
    }

    /// <summary>ARC-WORLD-034: every pre-made hero starts with its best kit items worn (prints slot and prototype per hero; no
    /// original text).</summary>
    [TestMethod, TestCategory("RealData")]
    public void Every_premade_hero_starts_wearing_its_best_kit_items()
    {
        var root = Environment.GetEnvironmentVariable("ARC_AREA_CONVERSATION_GAME_ROOT");
        if (string.IsNullOrEmpty(root)) Assert.Inconclusive("ARC_AREA_CONVERSATION_GAME_ROOT is required.");
        var module = Path.Combine(root, "modules", "Arcanum.dat");
        var worn = new List<string>();
        foreach (var premade in AreaStartingHero.Premade)
        {
            var load = AreaStartingHero.Load(module, premade);
            Assert.AreEqual(AreaHeroStatus.Ready, load.Status, $"{premade.Name} {load.Detail}");
            Assert.AreEqual(load.Definition!.Kit.Count, load.KitWear!.Count);
            var created = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(),
                AreaGridSession.Cell(AreaGridSession.Spawn), 1, load);
            Assert.AreEqual(GameSessionFailure.None, created.Failure, premade.Name + " " + created.Failure + " " + string.Join(",", load.KitWear!.Select(w => w is null ? "-" : $"{w.Kind.Prototype}:{w.Item.Kind}:spells={w.HasItemSpells}:scripts={string.Join("+", w.ScriptPoints)}")));
            using var session = created.Owner!;
            var kinds = session.QueryHeroKit().ToDictionary(item => item.Entity, item => item.Kind.Prototype);
            worn.Add(premade.Name + ": " + string.Join(" ", session.QueryEquipment().Worn.Select(w => $"{w.Slot}={kinds[w.Entity]}")));
        }
        Console.WriteLine(string.Join(Environment.NewLine, worn));
        // First observation 2026-10-18. The human woman's body armour 8220 carries wield-on and wield-off scripts, which the session
        // does not run, so she starts without it (the original would wear it and run them).
        CollectionAssert.AreEqual(new[]
        {
            "halfling-male: Weapon=6049 Armor=8085 Boots=8188", "gnome-male: Weapon=6049 Armor=8085 Boots=8188",
            "half-elf-male: Weapon=6049 Armor=8069 Boots=8188", "half-ogre-male: Weapon=6049 Armor=8089 Boots=8188",
            "elf-male: Weapon=6049 Armor=8069 Boots=8188", "human-male: Weapon=6131 Armor=8114 Boots=8190",
            "half-orc-male: Weapon=6049 Armor=8069 Boots=8188", "dwarf-male: Weapon=6049 Armor=8085 Boots=8188",
            "human-female: Weapon=6071 Boots=8191", "elf-female: Weapon=6131 Armor=8114 Boots=8190",
            "half-orc-female: Weapon=6049 Armor=8162 Boots=8188", "half-elf-female: Weapon=6049 Armor=8162 Boots=8188",
        }, worn.ToArray());
        var woman = AreaStartingHero.Load(module, AreaStartingHero.Find("human-female")!);
        var dress = woman.KitWear!.Single(item => item?.Kind.Prototype == 8220)!;
        CollectionAssert.AreEqual(new[] { SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff }, dress.ScriptPoints.ToArray());
    }

    /// <summary>A new session at the area spawn with the pre-made hero <paramref name="basic"/> (fresh identities, the
    /// viewer's synthetic clock, the original 3,200 new-game flags).</summary>
    /// <summary>ARC-DATA-027: a game-start table never comes from a module source; a module-load table is the stack winner.</summary>
    [TestMethod]
    public void Rule_tables_come_from_the_sources_of_their_load_phase()
    {
        var root = Path.Combine(Path.GetTempPath(), "arc-hero-phase-" + Guid.NewGuid().ToString("N"));
        try
        {
            void Write(string relative, string text)
            {
                var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, Encoding.ASCII.GetBytes(text));
            }
            Directory.CreateDirectory(Path.Combine(root, "modules", "Arcanum"));
            File.WriteAllBytes(Path.Combine(root, "tig.dat"), AreaOwnerFixture.Dat());
            Write("data/rules/effect.mes", "{50}{base}");
            Write("modules/Arcanum/rules/effect.mes", "{50}{module}");
            Write("modules/Arcanum/rules/xp_quest.mes", "{1}{module}");
            Write("data/rules/gamequest.mes", "{1000}{base}");
            Write("modules/Arcanum/rules/gamequest.mes", "{1000}{module}");
            var discovery = ContentMountPlan.Discover(root);
            Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
            using var stack = ContentStack.Open(discovery.Plan!).Stack!;
            string Text(MesFile? file, int number) => Encoding.ASCII.GetString(file!.Find(number)!.Bytes.Span);

            Assert.AreEqual("base", Text(AreaStartingHero.Table(stack, AreaStartingHero.EffectsPath, ContentLoadPhase.GameStart, true, out var detail), 50));
            Assert.IsNull(detail);
            Assert.IsNull(AreaStartingHero.Table(stack, AreaStartingHero.QuestExperiencePath, ContentLoadPhase.GameStart, true, out detail));
            Assert.AreEqual("rules/xp_quest.mes NotInPhase", detail);
            Assert.IsNull(AreaStartingHero.Table(stack, AreaStartingHero.LevelsPath, ContentLoadPhase.GameStart, true, out detail));
            Assert.AreEqual("rules/xp_level.mes NotFound", detail);
            Assert.IsNull(AreaStartingHero.Table(stack, AreaStartingHero.SourcesBuyPath, ContentLoadPhase.GameStart, false, out detail));
            Assert.IsNull(detail, "an optional table may be absent");
            Assert.AreEqual("module", Text(AreaStartingHero.Table(stack, AreaStartingHero.QuestLevelsPath, ContentLoadPhase.ModuleLoaded, true, out detail), 1000));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static GameSessionOwner Start(PremadeHeroSources sources, int basic, int runtimeMap, out int dropped)
    {
        var read = PremadeHeroReader.Read(sources, basic);
        Assert.AreEqual(PremadeHeroFailure.None, read.Failure, $"{basic} {read.Detail}");
        var identity = new GlobalFlagIdentity(new WorldId(Guid.NewGuid()), new ModuleId(Guid.NewGuid()));
        var spawn = AreaGridSession.Cell(AreaGridSession.Spawn);
        var created = GameSessionOwner.Create(new(ConversationSessionFixture.Clock, OriginalGlobalFlags.NewGame(identity, new OwnerEpoch(Guid.NewGuid())),
            new(new(runtimeMap), new(checked((int)spawn.X), checked((int)spawn.Y)), NeighborDirection.XPlus), Hero: AreaStartingHero.Definition(read.Hero!, out dropped)));
        Assert.AreEqual(GameSessionFailure.None, created.Failure);
        return created.Owner!;
    }

    // Each node with its offered replies; the first unblocked Direct reply is chosen, else the first unblocked one.
    private static string[] Walk(DlgDocument document, AreaSnapshot snapshot, GameSessionOwner session)
    {
        // ARC-WORLD-027: the host takes the PC facts from the session's hero itself.
        var host = new AreaConversationHost(snapshot, null, session);
        Assert.AreEqual(session.QueryHeroDialogFacts(), host.Profile.Pc);
        var talk = DialogConversation.Start(document,
            new DialogConversationRequest(new DialogNodeId(1),
                new DialogParticipants(new DialogId(1324), AreaConversationState.PcParticipant, AreaConversationState.Npc(0)),
                new DialogScriptLine(4), host.Profile.Pc, host.Profile.Names),
            new DialogConversationPorts(host.State, host.State, session.Flags, host.State));
        var nodes = new List<string>();
        while (talk.Phase == DialogConversationPhase.AwaitingSelection && nodes.Count < 64)
        {
            nodes.Add($"{talk.CurrentNode.Value}:{string.Join(",", talk.Options.Select(option => option.ResponseId.Value))}");
            var option = talk.Options.FirstOrDefault(o => o.Block is null && o.Transition == DialogOptionTransition.Direct)
                ?? talk.Options.First(o => o.Block is null);
            talk.Select(option.Token);
        }
        Assert.AreEqual(DialogConversationPhase.Ended, talk.Phase);
        return nodes.ToArray();
    }

    private static PremadeHeroSources Sources(string root)
    {
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        using var stack = opened.Stack!;
        MesFile? Table(string path)
        {
            var resolution = stack.Resolve(path);
            if (resolution.Status != ContentResolutionStatus.Resolved) return null;
            var parsed = MesFile.Parse(stack.Read(resolution.Candidates[0]).Bytes);
            Assert.AreEqual(MesParseStatus.Parsed, parsed.Status, path);
            return parsed.File;
        }
        return new(PrototypeDirectoryFixture.Lookup(Path.Combine(root, "data", "proto")), Table("rules/effect.mes")!,
            Table("rules/InvenSource.mes")!, Table("rules/InvenSourceBuy.mes"));
    }

    // Virgil's DLG (script 1324) from the pinned dialog archive; ARC-RES-026 records its payload hash 34a49a2c…5e53a.
    private static DlgDocument VirgilDialog(string archivePath)
    {
        using var archive = DatArchive.Open(archivePath, new DatReaderOptions { MaxArchiveBytes = 536870912, MaxStoredEntryBytes = 1048576, MaxDecodedEntryBytes = 1048576 });
        var member = archive.Entries.Single(entry =>
            Encoding.Latin1.GetString(entry.RawNameBytes.ToArray()).Contains("01324", StringComparison.Ordinal));
        var bytes = archive.ReadEntry(member);
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        Assert.IsTrue(hash.StartsWith("34a49a2c", StringComparison.Ordinal) && hash.EndsWith("5e53a", StringComparison.Ordinal), "pinned Virgil DLG");
        return DlgReader.Read(bytes);
    }
}
