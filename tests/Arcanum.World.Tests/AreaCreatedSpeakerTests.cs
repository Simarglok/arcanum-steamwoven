using Arcanum.Data.Area;
using Arcanum.Data.Objects;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Reaction;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-4626: a critter the session created whose row holds a dialog script is a speaker of the shown map's conversation host, talks, and is refused by the
/// can-speak test as any NPC is (0x54ED30, 0x412FD0 and 0x4AD800 never ask where an object came from). Synthetic rows, script and dialog, no original data.
/// </summary>
[TestClass]
public sealed class AreaCreatedSpeakerTests
{
    private const int Prototype = 28359;
    private static readonly CellCoord Spot = new(66, 12);

    private static SessionCreatedObject Make(GameSessionOwner session, int map)
    {
        var made = session.CreateObject(session.Version, SessionCreatedKind.Critter, Prototype, new(map), Spot);
        Assert.AreEqual(GameSessionFailure.None, made.Failure);
        return made.Object!;
    }

    private static AreaObjectKey Key(SessionCreatedObject made) => new(CreatedObjectRows.Source, made.Map.RuntimeMap, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(made.Entity), 0);

    private static AreaObjectRecord WithDialog(AreaObjectRecord row) => row with
    {
        Type = 16, WorldX = Spot.X, WorldY = Spot.Y,
        EffectiveFields = [.. row.EffectiveFields.Where(field => field.Slot != 31),
            new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(ScrPoint.Dialog, [4, 0x0201, 777])], null)],
    };

    [TestMethod]
    public void A_created_critter_with_a_dialog_script_is_listed_and_starts_a_conversation()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(npc: true);
        var made = Make(f.Session, f.Host.Map.RuntimeMap);
        var row = WithDialog(f.Speaker.Row with { Key = Key(made) });

        var speaker = f.Host.AdmitCreated(row, out var refusal)!;

        Assert.IsNull(refusal);
        Assert.AreEqual((made.Entity, 777, 1), (AreaConversationState.EntityId(speaker.Row), speaker.ScriptId, speaker.Index));
        Assert.AreSame(speaker, f.Host.AdmitCreated(row, out _), "admission is idempotent");
        Assert.IsFalse(f.Host.IsCarried(speaker));
        Assert.IsFalse(f.Host.IsCreatedGone(speaker));
        Assert.IsFalse(f.Host.IsCreatedGone(f.Speaker));
        var begin = f.Host.Begin(speaker);
        Assert.AreEqual(AreaConversationStartStatus.Started, begin.Status, begin.Detail);

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, made.Entity).Disposition);
        Assert.IsTrue(f.Host.IsCreatedGone(speaker), "a destroyed critter is no talk target");
    }

    [TestMethod]
    public void A_created_critter_without_a_dialog_script_is_not_listed()
    {
        using var f = AreaReactionConversationTests.Fixture.Create(npc: true);
        var made = Make(f.Session, f.Host.Map.RuntimeMap);
        var row = f.Speaker.Row with { Key = Key(made), EffectiveFields = [.. f.Speaker.Row.EffectiveFields.Where(field => field.Slot != 31)] };

        Assert.IsNull(f.Host.AdmitCreated(row, out var refusal));
        Assert.IsNull(refusal);
        Assert.AreEqual(1, f.Host.Speakers.Count);
    }

    [TestMethod]
    public void The_can_speak_test_refuses_a_created_critter_in_combat_focus_or_destroyed()
    {
        using var f = AreaAiHostRebindTests.Open();
        var made = Make(f.Session, AreaAiHostRebindTests.Map);
        var row = WithDialog(AreaAiHostRebindTests.NpcWith(Key(made), Spot, (1, 1)));
        var created = new AreaCreatedCritters(f.Session, _ => new(CreatedRowFailure.None, row));
        f.Inventory.Resolver.SetCreated(created.Maps(made.Map));
        var steps = Arcanum.Data.Traversal.AreaStepSnapshot.Union([AreaAiHostRebindTests.Sector(0, 0), AreaAiHostRebindTests.Sector(1, 0)]);
        var host = f.Build(f.Scene(0, steps, []));
        Assert.AreEqual(1, host.SyncCreated(created.Npcs(made.Map)));
        var speaker = new AreaSpeaker(0, row, 777, Spot.X, Spot.Y);
        var test = new AreaCanSpeak(() => f.Session, () => f.Combat, () => host, _ => false);
        Assert.AreEqual(CanSpeakRules.Free, test.DialogStart(speaker));

        var focus = f.Session.SetDangerState(f.Session.Version, new SessionDangerRequest
        {
            Entity = made.Entity, State = DangerState.CombatFocus, Target = SessionCombatant.Hero,
            Reaction = new(new(60, Arcanum.Simulation.Character.CharacterRace.Human, false, false), new(Arcanum.Simulation.Character.CharacterRace.HalfElf, 0, 0, [], [], [], false), 30),
        });
        Assert.AreEqual(GameSessionDisposition.Changed, focus.Disposition, focus.Failure.ToString());
        Assert.AreEqual(CanSpeakRules.Fighting, test.DialogStart(speaker));

        Assert.AreEqual(GameSessionDisposition.Changed, f.Session.DestroyCreatedObject(f.Session.Version, made.Entity).Disposition);
        Assert.AreEqual(CanSpeakRules.Unable, test.DialogStart(speaker));
    }
}
