using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// The ART that times an NPC's attack, skill and throw by its art id (node 0x42BD40, ledger R5754-1, R5754-5 and R5754-7: the file is read whether or not the critter is seen), and an NPC that acts after the map
/// window left it. Invented art ids, files and numbers, no original data.
/// </summary>
[TestClass]
public sealed class AreaCritterArmedArtTests
{
    private const uint Critter = (2u << 28) | (1u << 27), Monster = 12u << 28, Unique = 13u << 28;
    private const int Other = 3;

    private sealed class Files(Dictionary<string, byte[]?> held)
    {
        public List<string> Read { get; } = [];
        public AreaCritterArtFiles Arts => _arts ??= new((role, number) => number == 0 ? role == AreaMappingRole.MonsterNames ? "mon" : "uni" : null, held.ContainsKey, (path, _) => { Read.Add(path); return held[path]; });
        private AreaCritterArtFiles? _arts;
    }

    // The header alone, as the content gives it.
    private static byte[] Header(int frames, int action, int rate) => AreaBodyMoveTests.Art(frames, rate, 1, 0, action: action)[..ArtDecoder.HeaderBytes];

    [TestMethod]
    public void A_body_is_timed_by_the_header_of_the_file_its_art_id_names_which_is_read_once()
    {
        var files = new Files(new() { ["art/critter/HMM/HMMV1XAm.art"] = Header(9, 8, 7), ["art/monster/mon/monUWXAo.art"] = Header(11, 4, 12), ["art/unique_npc/uni/uniXAm.art"] = Header(5, 2, 9) });
        Assert.AreEqual(new AreaAiAttackArt(12, 0, 0, 9, 8, 7), files.Arts.Armed(Critter | (1u << 20), new(12, 0, 0)));
        Assert.AreEqual(new AreaAiAttackArt(14, 0, 0, 11, 4, 12), files.Arts.Armed(Monster, new(14, 0, 0)));
        Assert.AreEqual(new AreaAiAttackArt(12, 0, 0, 5, 2, 9), files.Arts.Armed(Unique, new(12, 0, 0)));
        // Another facing, frame, palette, animation, weapon and shield of the id is the same body, and a skill names no weapon.
        var turned = Critter | (1u << 20) | (5u << 11) | (3u << 14) | (2u << 4) | (1u << 6) | 4u | (1u << 19);
        Assert.AreEqual(new AreaAiAttackArt(12, 0, 0, 9, 8, 7), files.Arts.Armed(turned, new(12, 0, 0)));
        Assert.AreEqual(new AreaAiAttackArt(12, 0, 0, 9, 8, 7), files.Arts.Armed(turned, new(12, 4, 1)));
        Assert.AreEqual(3, files.Read.Count, string.Join(", ", files.Read));
    }

    [TestMethod]
    public void A_body_without_the_file_is_missing_it_and_a_file_that_does_not_read_is_not()
    {
        var files = new Files(new() { ["art/monster/mon/monUWXAm.art"] = null, ["art/unique_npc/uni/uniXAm.art"] = new byte[ArtDecoder.HeaderBytes] });
        Assert.IsTrue(files.Arts.Armed(Critter, new(12, 0, 0)) is { Missing: true }, "no such file");
        Assert.IsTrue(files.Arts.Armed(Monster | (1u << 23), new(12, 0, 0)) is { Missing: true }, "a monster number without a name");
        Assert.IsNull(files.Arts.Armed(Monster, new(12, 0, 0)), "the file does not read");
        Assert.IsNull(files.Arts.Armed(Unique, new(12, 0, 0)), "its header is none");
        Assert.IsNull(files.Arts.Armed(6u << 28, new(12, 0, 0)), "an item's art id is no body");
        Assert.IsNull(files.Arts.Armed(Critter, new(20, 15, 0)), "no ART names weapon part 15");
        files.Arts.Armed(Monster, new(12, 0, 0));
        Assert.AreEqual(2, files.Read.Count, "a failure is kept");
    }

    [TestMethod]
    public void An_attack_takes_the_files_the_drawing_takes_in_its_order()
    {
        var files = new Files(new() { ["art/critter/HMM/HMMUWSDu.art"] = Header(8, 3, 15), ["art/critter/HMM/HMMUWXEu.art"] = Header(7, 3, 15), ["art/critter/HMM/HMMUWXBu.art"] = Header(6, 3, 15), ["art/critter/HMM/HMMUWXBv.art"] = null });
        Assert.AreEqual(new AreaAiAttackArt(20, 3, 1, 8, 3, 15), files.Arts.Armed(Critter, new(20, 3, 1)), "its own weapon and shield");
        Assert.AreEqual(new AreaAiAttackArt(20, 3, 1, 8, 3, 15), files.Arts.Armed(Critter, new(21, 3, 1)), "a missing low attack is the attack");
        Assert.AreEqual(new AreaAiAttackArt(20, 4, 0, 7, 3, 15), files.Arts.Armed(Critter, new(20, 4, 1)), "without the shield");
        Assert.AreEqual(new AreaAiAttackArt(20, 1, 0, 6, 3, 15), files.Arts.Armed(Critter, new(21, 9, 0)), "bare hands; the low attack there does not read, the attack does");
        Assert.AreEqual(4, files.Read.Count, "the files read once each, by whatever request");
    }

    // Ledger R6478-3: the missing-art repair has no row for animation 5, so a body with the bare crouch alone has none for the sword or shield it shows; bare hands in combat mode are named as none.
    [TestMethod]
    public void A_bare_crouch_is_not_the_crouch_of_a_sword_or_a_shield()
    {
        var files = new Files(new() { ["art/monster/mon/monUWXAf.art"] = Header(5, 0, 10), ["art/unique_npc/uni/uniXAf.art"] = Header(5, 0, 10), ["art/unique_npc/uni/uniXDf.art"] = Header(5, 0, 10) });
        bool Crouches(uint body, int weapon, int shield) { var wanted = new AreaAiAttackArtRequest(5, weapon, shield); return files.Arts.Armed(body, wanted)!.IsCrouchOf(wanted); }
        Assert.IsTrue(Crouches(Monster, 0, 0) && Crouches(Monster, 1, 0), "none, bare hands");
        Assert.IsFalse(Crouches(Monster, 3, 0) || Crouches(Monster, 0, 1), "a sword, a shield");
        Assert.IsTrue(Crouches(Unique, 3, 0), "its own");
        Assert.IsFalse(Crouches(Critter, 0, 0), "no file at all");
    }

    // A walks in the first window, which then moves away from it: the host keeps A, and its next action asks the files by A's own art id.
    private static (AreaAiHostRebindTests.Fixture Fixture, AreaAiHost Host) LeftBehind(Dictionary<string, byte[]?> held)
    {
        var f = AreaAiHostRebindTests.Open(standpointA: (40, 40));
        var row = f.RowA with { EffectiveFields = [.. f.RowA.EffectiveFields.Select(field => field.Slot == 0 ? field with { Number = Monster } : field)] };
        var arts = new Files(held).Arts;
        AreaAiAttackArt? Art(AreaAiNpc npc, AreaAiAttackArtRequest wanted) => AreaNpcWornArt.Now(npc.Row, npc.Entity, f.Session, _ => null) is { } art ? arts.Armed(art, wanted) : null;
        var host = f.Build(f.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(f, row)]) with { AttackArt = Art });
        host.RunStandpoints(f.A);
        host.Rebind(f.Scene(64, AreaStepSnapshot.Union([AreaAiHostRebindTests.Sector(1, 0), AreaAiHostRebindTests.Sector(2, 0)]), [new AreaAiNpc(f.B, f.RowB, new CellCoord(130, 10))]) with { AttackArt = Art });
        Assert.AreEqual(new CellCoord(40, 40), host.Tile(f.A), "setup: the host still runs the NPC the window left");
        return (f, host);
    }

    [TestMethod]
    public void An_npc_the_window_left_acts_and_attacks_by_its_own_art()
    {
        var (f, host) = LeftBehind(new() { ["art/monster/mon/monUWXAm.art"] = Header(6, 4, 10), ["art/monster/mon/monUWXBu.art"] = Header(5, 2, 10) });
        using var fixture = f;
        host.PerformSkill(f.A, f.A, Other, null);
        long? began = null, acted = null;
        for (var step = 0; step < 200 && acted is null; step++)
        {
            host.Frames().AdvanceHost(10);
            if (host.ActionPose(f.A, host.NowMs) is { } pose) { began ??= pose.Play.StartMs; Assert.AreEqual((6, 4, 10), (pose.Play.Art.Frames, pose.Play.Art.ActionFrame, pose.Play.Art.RawFramesPerSecond)); }
            if (host.DrainNotices().Any(n => n.Npc == f.A && n.Kind == AreaAiNoticeKind.Skill)) acted = host.NowMs;
        }
        Assert.AreEqual(300, acted!.Value - began!.Value, 20, "the attempt on the ART's own action frame, not 994 ms after the start");
        Assert.IsFalse(host.BeginAttack(f.A, AiSchedulerRules.Pc).Failed);
        Assert.AreEqual((5, 2), (host.AttackPose(f.A, host.NowMs)!.Value.Play.Art!.Frames, host.AttackPose(f.A, host.NowMs)!.Value.Play.Art!.ActionFrame));
    }

    [TestMethod]
    public void An_npc_the_window_left_without_the_art_makes_no_attempt_and_no_swing()
    {
        var (f, host) = LeftBehind([]);
        using var fixture = f;
        Assert.IsFalse(host.HasSkillArt(f.A));
        host.PerformSkill(f.A, f.A, Other, null);
        for (var step = 0; step < 200; step++)
        {
            host.Frames().AdvanceHost(10);
            Assert.IsFalse(host.DrainNotices().Any(n => n.Npc == f.A && n.Kind == AreaAiNoticeKind.Skill), "goal 34 ends before its effect");
        }
        Assert.IsTrue(host.BeginAttack(f.A, AiSchedulerRules.Pc).Failed);
    }
}
