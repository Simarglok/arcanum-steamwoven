using Arcanum.Data.Area;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// The line of a spell at a target beside the caster (ledger R6294-1, R6294-2; 0x4AE720, 0x456BC0, 0x43FE00): a thing on a side tile of the corner stops it in neither rule mode, neither in the AI's cast check nor in the
/// check of the cast itself. A longer line keeps the rule of its mode. Invented map, no original data.
/// </summary>
[TestClass]
public sealed class SpellLineBesideTargetTests
{
    // The caster is the invented NPC on (62, 10), the target diagonally beside it on one corner step; the thing stands on a side tile of that corner.
    private static readonly CellCoord Caster = new(62, 10), Beside = new(61, 9), Side = new(61, 10);

    // Whether something other than the target stops the line: in the AI's cast check, and in the check of the cast itself.
    private static (bool Ai, bool Cast) Stopped(RuleMode mode, CellCoord target, CellCoord crate)
    {
        using var f = AreaAiHostRebindTests.Open();
        Assert.AreNotEqual(GameSessionDisposition.Rejected, f.Session.SelectRules(mode));
        var steps = AreaAiHostRebindTests.Sector(0, 0);
        // A living critter (the second invented row) is the thing.
        var lines = new AreaLineOfFire(steps, [f.RowA, f.RowB], new HashSet<AreaObjectKey>(), new Dictionary<CellCoord, AreaObjectRecord> { [crate] = f.RowB }, _ => false, _ => false, _ => null);
        var host = f.Build(f.Scene(0, steps, [AreaAiHostRebindTests.NpcA(f, f.RowA)]) with { HeroCell = () => target, LineOfFire = () => lines });
        var cast = new AreaSpellCastMap(f.Session, 1, steps, [f.RowA, f.RowB], f.Combat, () => target, () => lines);
        var line = cast.LineOfFire(new SpellObjectFacts(f.A, 16, new((uint)Caster.X, (uint)Caster.Y), 0, 0), new((uint)target.X, (uint)target.Y));
        return (host.LineOfFire(f.A, Arcanum.Simulation.Ai.AiSchedulerRules.Pc).Blocker is not null, line.Blocker is not null);
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_thing_on_a_side_tile_does_not_stop_a_spell_at_a_target_beside_the_caster(RuleMode mode) =>
        Assert.AreEqual((false, false), Stopped(mode, Beside, Side));

    // Two diagonal steps: the thing stands beside the last one.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Original, false)]
    public void A_longer_line_keeps_the_rule_of_its_mode(RuleMode mode, bool stopped) =>
        Assert.AreEqual((stopped, stopped), Stopped(mode, new(60, 8), new(60, 9)));
}
