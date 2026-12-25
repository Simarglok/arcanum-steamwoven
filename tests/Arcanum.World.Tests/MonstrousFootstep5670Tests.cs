using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Sound;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-UI-5670: the footstep of a critter that is monstrous now (0x45F730, mask 0x2000800C) is left out. Invented rows; the census reads the player's installation.</summary>
[TestClass]
public sealed class MonstrousFootstep5670Tests
{
    private const int Npc = 16, Undead = 0x4, Animal = 0x8, Monster = 0x8000, Mechanical = 0x20000000;

    private static AreaObjectRecord Row(int type, long flags, AreaValueOrigin origin = AreaValueOrigin.Instance, int slot = 36) =>
        new(new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, 1, 100L, new string('b', 64), 100), 0, type, 1000, "p", "p", "r", "s", AreaScope.Core, null, 10, 20,
            Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [new AreaFieldValue(slot, AreaPresence.Value, origin, flags, [], null)], true, true, true);

    [TestMethod]
    public void An_undead_animal_monster_or_mechanical_npc_sounds_no_footstep_and_a_human_does()
    {
        foreach (var flag in new[] { Undead, Animal, Monster, Mechanical })
            foreach (var origin in new[] { AreaValueOrigin.Instance, AreaValueOrigin.Prototype })
            {
                var row = Row(Npc, flag, origin);
                Assert.AreEqual((uint)flag, AreaCritterFlags.Of(null, row));
                foreach (var frame in new[] { 3, 8 }) Assert.IsFalse(AreaCritterFlags.FootstepSounds(null, row, frame), $"0x{flag:X} frame {frame}");
            }
        var human = Row(Npc, 0x10000000);
        Assert.IsTrue(AreaCritterFlags.FootstepSounds(null, human, 3));
        Assert.IsTrue(AreaCritterFlags.FootstepSounds(null, human, 8));
        Assert.IsFalse(AreaCritterFlags.FootstepSounds(null, human, 4), "another frame of the cycle");
    }

    [TestMethod]
    public void Slot_36_is_the_critter_flags_of_a_critter_only()
    {
        Assert.AreEqual(0u, AreaCritterFlags.Of(null, Row(Npc, Undead, slot: 218)), "0xDA is the original's number, no slot of a row");
        Assert.AreEqual(0u, AreaCritterFlags.Of(null, Row(3, Undead)), "scenery holds its scenery flags there");
    }

    [TestMethod]
    public void The_flags_the_session_wrote_count_over_the_stored_ones()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var human = Row(Npc, 0);
        void Write(int flag, bool on) => Assert.AreEqual(GameSessionDisposition.Changed,
            session.WriteObjectFlag(session.Version, AreaConversationState.EntityId(human), SessionObjectFlagField.Critter, flag, on).Disposition);
        Assert.IsTrue(AreaCritterFlags.FootstepSounds(session, human, 3));
        Write(Undead, true);
        Assert.IsFalse(AreaCritterFlags.FootstepSounds(session, human, 3), "Create Undead's bit");
        Write(Undead, false);
        Assert.IsTrue(AreaCritterFlags.FootstepSounds(session, human, 3), "and its end");
        Write(Animal, false);
        Assert.IsTrue(AreaCritterFlags.FootstepSounds(session, Row(Npc, Animal), 3), "a stored bit the session cleared");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_installed_npcs_without_a_footstep_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var names = MesFile.Parse(stack.Read(stack.Resolve("mes/description.mes").Winner!).Bytes!.ToArray()).File!;
        var catalog = WorldCatalog.Open(stack);
        var prototypes = catalog.PrototypeNumbers.Select(n => (n, p: catalog.ReadPrototype(n).Prototype)).Where(x => x.p is not null).ToDictionary(x => x.n, x => x.p!);
        var all = 0;
        var silent = new List<(string Map, int Prototype, string Name, uint Flags)>();
        foreach (var map in catalog.Maps)
            foreach (var npc in catalog.ReadMobiles(map).Objects)
            {
                if (npc is not { Type: Npc, PrototypeNumber: { } number } || !prototypes.TryGetValue(number, out var prototype)) continue;
                long Field(int slot) => (npc.Fields.GetValueOrDefault(slot) ?? prototype.Fields.GetValueOrDefault(slot))?.Number ?? 0;
                all++;
                var row = Row(Npc, Field(36));
                if (AreaCritterFlags.FootstepSounds(null, row, 3)) continue;
                var name = names.Find((int)Field(22));
                silent.Add((map.Name, number, name is null ? "?" : Encoding.Latin1.GetString(name.Bytes.Span), AreaCritterFlags.Of(null, row) & SoundCueRules.MonstrousCritterFlags));
            }
        int With(int flag) => silent.Count(s => (s.Flags & (uint)flag) != 0);
        Console.WriteLine($"ARC-UI-5670 npcs={all} silent={silent.Count} undead={With(Undead)} animal={With(Animal)} monster={With(Monster)} mechanical={With(Mechanical)} prototypes={silent.Select(s => s.Prototype).Distinct().Count()}");
        foreach (var kind in silent.GroupBy(s => s.Name).OrderByDescending(g => g.Count()))
            Console.WriteLine($"  {kind.Count()} {kind.Key}: {string.Join("; ", kind.GroupBy(s => s.Map).OrderByDescending(g => g.Count()).Take(3).Select(g => $"{g.Key} {g.Count()}"))}");
        Assert.AreEqual((3792, 2581, 550, 946, 1550, 47), (all, silent.Count, With(Undead), With(Animal), With(Monster), With(Mechanical)));
    }
}
