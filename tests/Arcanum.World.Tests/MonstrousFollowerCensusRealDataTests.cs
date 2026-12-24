using System.Text.RegularExpressions;
using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Data.Scripts;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Sound;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-WORLD-5507 census (DAT_ROOT = the game folder): the placed NPCs of every installed map whose dialog can join them (the reply action <c>jo</c>) or whose own script makes a follower (SCR action 21), and which of them the
/// monstrous test 0x45F730 names; for those, the melee of the character sheet with the flag the old build read (the monster bit alone) and with the whole mask, at the recruit level and one level on. Prints numbers and script file names only.</summary>
[TestClass]
public sealed class MonstrousFollowerCensusRealDataTests
{
    private const int DialogPoint = 9;
    private const uint OldFlag = 0x8000;

    [TestMethod, TestCategory("RealData")]
    public void The_recruitable_npcs_the_monstrous_test_names_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        byte[] Bytes(string key) => stack.Read(stack.Resolve(key).Winner!).Bytes!.ToArray();
        MesFile Table(string path) => MesFile.Parse(Bytes(path)).File!;
        var rules = AreaAdvancement.Rules(Table(AreaAdvancement.GameSchemesPath), Table(AreaAdvancement.UserSchemesPath), Table(AreaAdvancement.SpellsPath), out var detail);
        Assert.IsNotNull(rules, detail);
        var effectTable = Table("rules/effect.mes");
        EffectRule? Effect(int number) => EffectRules.ReadLoaded(effectTable, null, number);

        // The scripts that can make a follower, by number: a dialog with the join action, a script with the make-follow action.
        var join = new Regex(@"[{,]\s*jo\s*\d", RegexOptions.IgnoreCase);
        static int Number(string key) => int.Parse(Path.GetFileName(key)[..5], System.Globalization.CultureInfo.InvariantCulture);
        static bool Numbered(string key) => Path.GetFileName(key) is { Length: > 5 } name && name[..5].All(char.IsAsciiDigit);
        var dialogs = stack.Keys("dlg/").Where(k => k.EndsWith(".dlg", StringComparison.Ordinal) && Numbered(k) && join.IsMatch(Encoding.Latin1.GetString(Bytes(k))))
            .GroupBy(Number).ToDictionary(g => g.Key, g => Path.GetFileNameWithoutExtension(g.First()));
        var scripts = stack.Keys("scr/").Where(k => k.EndsWith(".scr", StringComparison.Ordinal) && Numbered(k)
                && ScrProgram.Read(Bytes(k)).Program is { } program && program.Lines.Any(l => l.OnTrue.Type == ScrCatalogue.Action.MakeFollow || l.OnFalse.Type == ScrCatalogue.Action.MakeFollow))
            .GroupBy(Number).ToDictionary(g => g.Key, g => Path.GetFileNameWithoutExtension(g.First()));

        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject>();
        foreach (var number in catalog.PrototypeNumbers)
            if (catalog.ReadPrototype(number).Prototype is { } prototype) prototypes[number] = prototype;
        var recruitable = new SortedSet<string>(StringComparer.Ordinal);
        var concerned = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var map in catalog.Maps)
        {
            var mobiles = catalog.ReadMobiles(map).Objects;
            for (var i = 0; i < mobiles.Count; i++)
            {
                if (mobiles[i] is not { Type: CombatFieldReader.NpcType, PrototypeNumber: { } p } o || !prototypes.TryGetValue(p, out var prototype)) continue;
                if (CombatFieldReader.Read(Effective(o, prototype, i)).Fields is not { Critter: { } critter } fields) continue;
                var names = fields.Object.ScriptAttachments.Where(a => a.Script > 0).Select(a => a.Point == DialogPoint && dialogs.TryGetValue(a.Script, out var d) ? "dlg:" + d
                    : scripts.TryGetValue(a.Script, out var s) ? $"scr{a.Point}:" + s : null).OfType<string>().Distinct().ToArray();
                if (names.Length == 0) continue;
                var who = $"{string.Join('+', names)}:{p}";
                recruitable.Add(who);
                if (!SoundCueRules.IsMonstrous(critter.Flags)) continue;
                var line = $"{who} flags=0x{critter.Flags & SoundCueRules.MonstrousCritterFlags:X}";
                if (AreaAdvancement.Npc("npc", fields, Effect) is not { } now) { concerned.Add(line + " no sheet"); continue; }
                Assert.IsTrue(now.Loaded.Sheet.Monstrous, who);
                var old = now.Loaded with { Sheet = now.Loaded.Sheet.WithMonstrous((critter.Flags & OldFlag) != 0) };
                concerned.Add($"{line} scheme={now.Loaded.AutoLevelScheme} level={now.Loaded.Sheet.Level} before={Melee(rules, old, now.Modifiers)} after={Melee(rules, now.Loaded, now.Modifiers)}");
            }
        }
        Console.WriteLine($"ARC-WORLD-5507 recruitable={recruitable.Count} monstrous={concerned.Count}\n{string.Join('\n', concerned)}\nall: {string.Join(' ', recruitable)}");
        Assert.AreEqual(38, recruitable.Count, "script and prototype pairs");
        // The dog (animal 0x8 without the monster bit) is the one whose sheet changes; the other four have the monster bit. No undead-only or mechanical NPC can be recruited.
        CollectionAssert.AreEqual(new[]
        {
            "dlg:01645waromon:28346 flags=0x8000 scheme=99 level=20 before=19/Expert/120%->19/Expert/120% after=19/Expert/120%->19/Expert/120%",
            "dlg:02911dog:28364 flags=0x8 scheme=69 level=12 before=0/None/25%->4/None/45% after=15/Apprentice/100%->19/Apprentice/120%",
            "scr10:02201orcthugcroniesfirsthb:17326 flags=0x8000 scheme=69 level=15 before=19/Apprentice/120%->19/Apprentice/120% after=19/Apprentice/120%->19/Apprentice/120%",
            "scr19:02632warvenhb:27383 flags=0x8000 scheme=0 level=20 before=15/Expert/100%->15/Expert/100% after=15/Expert/100%->15/Expert/100%",
            "scr19:30126black_defiler_follower_hb:28336 flags=0x8004 scheme=0 level=15 before=19/Apprentice/120%->19/Apprentice/120% after=19/Apprentice/120%->19/Apprentice/120%",
        }, concerned.ToArray());
    }

    // The melee level, training and attack effectiveness (AttackRules: 5 x level + 25, +10 for extraordinary intelligence, normal difficulty) as recruited and after one level.
    private static string Melee(SessionAutoLevelRules rules, SessionNpcAdvancement npc, AdvancementModifiers modifiers)
    {
        string Of(AdvancementSheet sheet)
        {
            var melee = SessionSkills.Of(sheet, modifiers)[Skill.Melee];
            var bright = AutoLevelRules.EffectiveStat(sheet, modifiers, CharacterStat.Intelligence) >= CharacterStatRules.ExtraordinaryThreshold;
            return $"{melee.Level}/{melee.Training}/{AttackRules.AttackEffectiveness(CombatSkill.Melee, melee.Level, bright, false, GameDifficulty.Normal, false)}%";
        }
        var up = ExperienceRules.FollowerLevel(npc.Sheet.Level, new(npc.Sheet.Level, npc.Sheet.Level + 1));
        var raised = npc.Sheet with { Level = up.Level, UnspentPoints = npc.Sheet.UnspentPoints + up.PointsGained };
        var levelled = AutoLevelRules.Apply(raised, modifiers, rules.Scheme(npc.AutoLevelScheme), rules.Scheme(AutoLevelRules.StandardNpcScheme), npc: true, rules.SpellWillpower);
        return $"{Of(npc.Sheet)}->{Of(levelled.Sheet)}";
    }

    private static AreaObjectRecord Effective(WorldObject instance, WorldObject prototype, int index)
    {
        static AreaFieldValue Value(int slot, WorldFieldValue v, AreaValueOrigin origin) =>
            new(slot, (AreaPresence)((int)v.Presence + 1), origin, v.Number, v.Elements.Select(e => new AreaSparseElement(e.Key, e.Words)).ToArray(), v.Fingerprint);
        var effective = instance.Fields.Keys.Union(prototype.Fields.Keys).Order()
            .Select(slot => instance.Fields.TryGetValue(slot, out var own) ? Value(slot, own, AreaValueOrigin.Instance) : Value(slot, prototype.Fields[slot], AreaValueOrigin.Prototype))
            .ToArray();
        return new(new("", 0, AreaSourceKind.Mobile, null, index, 0, instance.OwnIdSha256, 0), 119, instance.Type, instance.PrototypeNumber ?? 0,
            "", "", "", "", AreaScope.Unknown, null, null, null, Arcanum.Data.Area.AreaDisposition.ContextOnly, [], effective, true, true, true);
    }
}
