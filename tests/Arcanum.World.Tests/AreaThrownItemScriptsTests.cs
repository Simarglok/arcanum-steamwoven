using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Objects;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-042 (T-m1, ledger TI4–TI6): the host of a thrown item's hit and miss scripts over invented scripts and an invented map (no original data): the item becomes a created critter on its cell and is gone, a pet joins the PC's
/// party with the follow check skipped, an aggressor's attack events go to everyone in the vicinity, and anything the host cannot take refuses the whole run with nothing applied.
/// </summary>
[TestClass]
public sealed class AreaThrownItemScriptsTests
{
    private const int Map = 1, PetScript = 700, AggressorScript = 701, FlagScript = 702, LedPetScript = 703, FlagOnlyScript = 704, StoryScript = 705, PetPrototype = 28460, AggressorPrototype = 27391;
    private const int EffectsScript = 706, WorldScript = 707, TeleportScript = 708, AfterTransformScript = 709, TwiceScript = 710, GadgetScriptNumber = 15086;
    private const int FlagKeepScript = 711, FlagTransformScript = 712, SelfDestroyScript = 713, DestroyThenTransformScript = 714, GetChangesMissScript = 715;
    private const int MadeEffectsScript = 716, MadeLeftOutScript = 717, MadeVicinityScript = 718;
    private const int MadeLineScript = 719, MadeTeleportScript = 720;
    // ARC-SCRIPT-3658: the callees (721 sets a global flag, 722 a local flag) and the callers.
    private const int CalleeScript = 721, CalleeFlagScript = 722, CallScript = 723, CallExSelfScript = 724, CallExSelfOverwrittenScript = 725, ChangeOtherPointScript = 726;
    private const int MadeCallScript = 727, MadeCallExScript = 728, MadeChangeOtherScript = 729, MadeChangeRunPointScript = 730, MadeCallExEmptyScript = 731, MadeChangeEmptyScript = 732, ChangeDestroyThenDestroyScript = 733;
    private const int MadePoint = ScrPoint.TakingDamage, MadeEmptyPoint = ScrPoint.Dying, MadeToggleScript = 734, ChangeGetScript = 735, ChangeHitScript = 736;
    // ARC-SCRIPT-4373 (ledger IAT20): the thrown run's lines apply at their line.
    private const int KillThenStoryScript = 737, KillThenFlagScript = 738, KillStoryTransformScript = 740, KillThenBadTransformScript = 741, ReadingsScript = 742, DistanceScript = 743;
    private static readonly SessionItemKind Gadget = new(SessionItemType.Generic, 15086, 7001, 15086);
    private static readonly SessionItemKind Plain = new(SessionItemType.Generic, 15087, 7002, 15087);

    internal sealed class OpenMap : IDropMap
    {
        private static readonly (int X, int Y)[] Offsets = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];
        public CellCoord? Step(CellCoord from, int rotation) => rotation == 8 ? from : new(from.X + Offsets[rotation].X, from.Y + Offsets[rotation].Y);
        public DropPath Path(CellCoord from, CellCoord to, DropOwner who)
        {
            var steps = new List<int>();
            for (var at = from; at != to;)
            {
                var rotation = Array.IndexOf(Offsets, (Math.Sign(to.X - at.X), Math.Sign(to.Y - at.Y)));
                steps.Add(rotation);
                at = Step(at, rotation)!.Value;
            }
            return new(steps.Count, 0, steps);
        }
        public bool HasCritter(CellCoord cell) => false;
    }

    // Lines of (action type, operands (kind, value)): focus kind 0 triggerer, 1 attachee, 8 everyone in the vicinity; value kind 3 a number.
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

    private static T WithContent<T>(Func<ScriptContent, T> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-magic-042-");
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
            Write($"scr/{PetScript:D5}pet.scr", Script((ScrCatalogue.Action.TransformObject, [(3, PetPrototype)]),
                (ScrCatalogue.Action.MakeFollow, [(1, 0), (0, 0)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{AggressorScript:D5}aggressor.scr", Script((ScrCatalogue.Action.TransformObject, [(3, AggressorPrototype)]),
                (ScrCatalogue.Action.Attack, [(8, 0), (1, 0)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{FlagScript:D5}flag.scr", Script((ScrCatalogue.Action.TransformObject, [(3, PetPrototype)]),
                (ScrCatalogue.Action.SetGlobalFlag, [(3, 3)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            // ARC-SCRIPT-3564: a flag write alone and a story-state write alone (no object request).
            Write($"scr/{FlagOnlyScript:D5}flagonly.scr", Script((ScrCatalogue.Action.SetGlobalFlag, [(3, 3)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{StoryScript:D5}story.scr", Script((ScrCatalogue.Action.SetStoryState, [(3, 4)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            // ARC-SCRIPT-1842: the pet follows the throw's target (the extra object), an NPC.
            Write($"scr/{LedPetScript:D5}ledpet.scr", Script((ScrCatalogue.Action.TransformObject, [(3, PetPrototype)]),
                (ScrCatalogue.Action.MakeFollow, [(1, 0), (12, 0)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            // ARC-SCRIPT-3587: the use host's effect families from a thrown item's run.
            const byte Number = 3;
            (byte, int) Hero = ((byte)ScrFocusKind.Player, 0), Self = ((byte)ScrFocusKind.Attachee, 0);
            Write($"scr/{EffectsScript:D5}effects.scr", Script((ScrCatalogue.Action.PlaySound, [(Number, 2901)]), (ScrCatalogue.Action.ShowBook, [(Number, 1020), Hero]),
                (ScrCatalogue.Action.Fade, [(Number, 5), (Number, 0), (Number, 3), (Number, 0)]), (ScrCatalogue.Action.EndGame, []), (ScrCatalogue.Action.StartSchematicUi, [Hero]),
                (ScrCatalogue.Action.UseAmmoUnits, [(Number, 1), Hero]), (ScrCatalogue.Action.SetAutoLevelScheme, [Hero, (Number, 3)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{WorldScript:D5}world.scr", Script((ScrCatalogue.Action.ToggleSectorBlocked, [(Number, 2), (Number, 3)]), (ScrCatalogue.Action.CreateObject, [(Number, GadgetScriptNumber - AreaPrototypeItems.PrototypeOffset), Self]),
                (ScrCatalogue.Action.ToggleInvulnerability, [Hero]), (ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{TeleportScript:D5}teleport.scr", Script((ScrCatalogue.Action.Teleport, [Hero, (Number, 5000), (Number, 31), (Number, 41)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{AfterTransformScript:D5}after.scr", Script((ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.ToggleInvulnerability, [Self]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{TwiceScript:D5}other.scr", Script((ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{GetChangesMissScript:D5}getchange.scr", Script((ScrCatalogue.Action.ChangeScript, [((byte)ScrFocusKind.Attachee, 0), (3, ScrPoint.Miss), (3, FlagKeepScript)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            // ARC-SCRIPT-3646: the item's own local flag, a self-destroy after a sound and an eye candy on it, and a transform after the destroy.
            Write($"scr/{FlagKeepScript:D5}keep.scr", Script((ScrCatalogue.Action.SetLocalFlag, [(Number, 2)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{FlagTransformScript:D5}keeptransform.scr", Script((ScrCatalogue.Action.SetLocalFlag, [(Number, 2)]), (ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{SelfDestroyScript:D5}destroy.scr", Script((ScrCatalogue.Action.SetLocalFlag, [(Number, 2)]), (ScrCatalogue.Action.PlaySoundOn, [(Number, 2902), Self]),
                (ScrCatalogue.Action.PlayScriptEyeCandy, [(Number, 4), Self]), (ScrCatalogue.Action.Destroy, [Self]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{DestroyThenTransformScript:D5}destroytransform.scr", Script((ScrCatalogue.Action.Destroy, [Self]), (ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            // ARC-SCRIPT-3657: later actions that name the attachee after the transform: effects and a kill; a follow, then the follower's destroy (ARC-SCRIPT-4119), a toggle the use host cannot apply to the destroyed critter; a toggle of everyone in the vicinity.
            Write($"scr/{MadeEffectsScript:D5}made.scr", Script((ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.PlaySoundOn, [(Number, 2903), Self]),
                (ScrCatalogue.Action.PlayScriptEyeCandy, [(Number, 4), Self]), (ScrCatalogue.Action.Kill, [Self]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{MadeLeftOutScript:D5}leftout.scr", Script((ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.MakeFollow, [Self, Hero]),
                (ScrCatalogue.Action.Destroy, [Self]), (ScrCatalogue.Action.ToggleInvulnerability, [Self]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{MadeVicinityScript:D5}vicinity.scr", Script((ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]),
                (ScrCatalogue.Action.ToggleInvulnerability, [((byte)ScrFocusKind.EveryoneInVicinity, 0)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{MadeLineScript:D5}madeline.scr", Script((ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.PrintLine, [(Number, 1), (Number, 4)]),
                (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"dlg/{MadeLineScript:D5}madeline.dlg", System.Text.Encoding.Latin1.GetBytes("{1}{It stirs.}{It stirs.}{}{}{}{}"));
            Write($"scr/{MadeTeleportScript:D5}madeteleport.scr", Script((ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.PlaySoundOn, [(Number, 2904), Self]),
                (ScrCatalogue.Action.Teleport, [Self, (Number, 5000), (Number, 31), (Number, 41)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            // ARC-SCRIPT-3658: call script, call script ex and change script, on the item and on the made critter.
            const byte Local = 3;
            Write($"scr/{CalleeScript:D5}callee.scr", Script((ScrCatalogue.Action.SetGlobalFlag, [(Local, 7)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{CalleeFlagScript:D5}calleeflag.scr", Script((ScrCatalogue.Action.SetLocalFlag, [(Number, 4)]), (ScrCatalogue.Action.SetGlobalFlag, [(Local, 7)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{CallScript:D5}call.scr", Script((ScrCatalogue.Action.CallScript, [(Number, CalleeScript), (Number, 0), Hero, Self]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{CallExSelfScript:D5}callexself.scr", Script((ScrCatalogue.Action.ChangeScript, [Self, (Number, ScrPoint.Miss), (Number, CalleeFlagScript)]),
                (ScrCatalogue.Action.CallScriptEx, [Self, (Number, ScrPoint.Miss), (Number, 0), Hero]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            // The run changes its own flags after the call: its copy of the run's own point overwrites what the callee wrote there.
            Write($"scr/{CallExSelfOverwrittenScript:D5}overwrite.scr", Script((ScrCatalogue.Action.CallScriptEx, [Self, (Number, ScrPoint.Hit), (Number, 3), Hero]),
                (ScrCatalogue.Action.SetLocalFlag, [(Number, 2)]), (ScrCatalogue.Action.ReturnRunDefault, []), (ScrCatalogue.Action.SetLocalFlag, [(Number, 4)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{ChangeOtherPointScript:D5}change.scr", Script((ScrCatalogue.Action.ChangeScript, [Self, (Number, ScrPoint.Miss), (Number, CalleeScript)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{MadeCallScript:D5}madecall.scr", Script((ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.CallScript, [(Number, MadeToggleScript), (Number, 0), Hero, Self]),
                (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{MadeToggleScript:D5}madetoggle.scr", Script((ScrCatalogue.Action.ToggleInvulnerability, [Self]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{MadeCallExScript:D5}madecallex.scr", Script((ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.CallScriptEx, [Self, (Number, MadePoint), (Number, 0), Hero]),
                (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{MadeChangeOtherScript:D5}madechange.scr", Script((ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.ChangeScript, [Self, (Number, MadePoint), (Number, CalleeScript)]),
                (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{MadeChangeRunPointScript:D5}maderun.scr", Script((ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.ChangeScript, [Self, (Number, ScrPoint.Hit), (Number, CalleeScript)]),
                (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{MadeCallExEmptyScript:D5}madeempty.scr", Script((ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.CallScriptEx, [Self, (Number, MadeEmptyPoint), (Number, 0), Hero]),
                (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{MadeChangeEmptyScript:D5}madenoelement.scr", Script((ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.ChangeScript, [Self, (Number, MadeEmptyPoint), (Number, CalleeScript)]),
                (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{ChangeDestroyThenDestroyScript:D5}changedestroy.scr", Script((ScrCatalogue.Action.ChangeScript, [Self, (Number, ScrPoint.Destroy), (Number, CalleeScript)]),
                (ScrCatalogue.Action.Destroy, [Self]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            (byte, int) Extra = ((byte)ScrFocusKind.ExtraObject, 0);
            // ARC-SCRIPT-2835: the readings of a weapon's hit script (get stat of the triggerer into a local, random, magick/tech adjustment of the item for the triggerer into a local) run, then a flag is set.
            Write($"scr/{ReadingsScript:D5}readings.scr", Script((ScrCatalogue.Action.GetStat, [(3, 4), (0, 0), (2, 0)]), (ScrCatalogue.Action.Random, [(3, 1), (3, 1), (2, 1)]),
                (ScrCatalogue.Action.MagickTechAdjustment, [(3, 100), (1, 0), (0, 0), (2, 2)]), (ScrCatalogue.Action.SetGlobalFlag, [(3, 3)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            // ARC-SCRIPT-2835: the distance from the item to the throw's target (an NPC of the shown map) into a local, then a flag.
            Write($"scr/{DistanceScript:D5}distance.scr", Script((ScrCatalogue.Action.DistanceBetween, [(1, 0), Extra, (2, 0)]), (ScrCatalogue.Action.SetGlobalFlag, [(3, 3)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{KillThenStoryScript:D5}killstory.scr", Script((ScrCatalogue.Action.Kill, [Extra]), (ScrCatalogue.Action.SetStoryState, [(Number, 5)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{KillThenFlagScript:D5}killflag.scr", Script((ScrCatalogue.Action.Kill, [Extra]), (ScrCatalogue.Action.SetGlobalFlag, [(Number, 3)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{KillStoryTransformScript:D5}killstorytransform.scr", Script((ScrCatalogue.Action.Kill, [Extra]), (ScrCatalogue.Action.SetStoryState, [(Number, 5)]), (ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]),
                (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{KillThenBadTransformScript:D5}killbadtransform.scr", Script((ScrCatalogue.Action.Kill, [Extra]), (ScrCatalogue.Action.TransformObject, [(Number, PetPrototype)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{ChangeGetScript:D5}changeget.scr", Script((ScrCatalogue.Action.ChangeScript, [Self, (Number, SessionScriptPoint.Get), (Number, CalleeScript)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            Write($"scr/{ChangeHitScript:D5}changehit.scr", Script((ScrCatalogue.Action.ChangeScript, [Self, (Number, ScrPoint.Hit), (Number, CalleeScript)]), (ScrCatalogue.Action.ReturnRunDefault, [])));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            return test(content);
        }
        finally { root.Delete(true); }
    }

    // A session with the item on the ground at (300, 400), the script at both points; the world of the run records what it was told.
    private sealed class Rig(GameSessionOwner session, ScriptContent content, string item, CellCoord cell)
    {
        public List<string> Made { get; } = [];
        public List<(string Attacker, string Victim)> Attacks { get; } = [];
        public bool CritterPrototypes { get; set; } = true;
        public IReadOnlyList<string> Near { get; set; } = [];
        public CellCoord? PcCell { get; set; }
        public Func<string, CellCoord?>? Tile { get; set; }
        public List<ScrTeleport> Teleported { get; } = [];
        public List<ScrObjectRef> Killed { get; } = [];
        public Action<ScrObjectRef>? OnKill { get; set; }
        public List<AreaObjectRecord> Npcs { get; } = [];
        public AreaUseScriptHost? Use { get; private set; }
        /// <summary>ARC-SCRIPT-3658: the script a new critter's prototype holds at <see cref="MadePoint"/> (0: no element); null: the world answers no critter record.</summary>
        public int? CritterScript { get; set; }
        /// <summary>The hit points of the gadget's prototype; null: none are known.</summary>
        public ItemCondition? Condition { get; set; }
        public Func<string, int, int, bool>? Carry { get; set; }
        public AreaThrownItemRun Run(int point = ScrPoint.Hit, string? target = null)
        {
            AreaObjectRecord Critter(string entity, CellCoord at)
            {
                var row = AreaAiHostRebindTests.NpcWith(new("created", Map, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(entity), 0), at, (1, 1));
                return CritterScript is not { } script || script == 0 ? row : row with
                {
                    EffectiveFields = [.. row.EffectiveFields.Where(f => f.Slot != 31), new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(MadePoint, [0, 0, script])], null)],
                };
            }
            var world = new AreaThrownItemWorld(_ => CritterPrototypes, (_, _) => Near, () => PcCell, entity => Made.Add(entity), (attacker, victim) => { Attacks.Add((attacker, victim)); return "None"; },
                CritterScript is null ? null : _ => Critter("oid:critter:1", cell), Tile);
            var items = AreaScriptEmptyWorld.World with { PcCell = () => PcCell ?? new(cell.X + 1, cell.Y),
                Item = prototype => prototype == GadgetScriptNumber - AreaPrototypeItems.PrototypeOffset ? new AreaPrototypeItem(Gadget, 0x1234, new(1)) { Condition = Condition } : null, CarryVitals = Carry, DropMap = () => new OpenMap(),
                HeroTeleportRefusal = _ => null, RequestHeroTeleport = Teleported.Add, Critter = _ => CritterPrototypes, Vitals = _ => new AreaScriptVitals(40, 40, 20, 20, 0), Kill = obj => { Killed.Add(obj); OnKill?.Invoke(obj); return true; },
                CreatedRow = entity => session.QueryCreatedObject(entity) is { } made ? Critter(entity, made.Cell) : null };
            Use ??= new AreaUseScriptHost(session, Map, Npcs, [], content, items) { PrototypeComplexity = _ => 0 };
            return new AreaThrownItemScripts(session, new AreaItemScriptHost(session, [], content), world, Use).Run(point, item, cell, target);
        }
    }

    private static T WithRig<T>(int script, Func<GameSessionOwner, Rig, T> test, SessionItemKind? kind = null, int destroyScript = 0, GameSessionLimits? limits = null) =>
        WithContent(content =>
        {
            using var session = script is WorldScript or ReadingsScript ? ConversationSessionFixture.CreateWithHero(Map) : limits is not null ? ConversationSessionFixture.Create(Map, limits) : ConversationSessionFixture.Create(Map);
            session.AttachItemScripts(prototype => prototype != Gadget.Prototype ? null
                : destroyScript == 0 ? [new(ScrPoint.Hit, script, 0, 0), new(ScrPoint.Miss, script, 0, 0)] : [new(ScrPoint.Destroy, destroyScript, 0, 0), new(ScrPoint.Hit, script, 0, 0)]);
            var created = session.CreateGroundItem(session.Version, kind ?? Gadget, new(Map), new(300, 400), new OpenMap());
            Assert.AreEqual(GameSessionDisposition.Changed, created.Disposition, created.Failure.ToString());
            return test(session, new Rig(session, content, created.Item!, session.QueryPlacedItems().Single().Cell));
        });

    // The share of the item's hit points goes to the creature at full fatigue (0x4AB400, 0x43D530); a whole item asks for nothing.
    [TestMethod]
    [DataRow(0, null), DataRow(5, 75), DataRow(19, 5)]
    public void The_critter_has_the_items_share_of_hit_points(int damage, int? percent)
    {
        WithRig(PetScript, (session, rig) =>
        {
            var carried = new List<(string, int, int)>();
            rig.Condition = new(20, 0, 0, false);
            rig.Carry = (entity, hitPoints, fatigue) => { carried.Add((entity, hitPoints, fatigue)); return true; };
            if (damage > 0) Assert.AreEqual(GameSessionDisposition.Changed, session.DamageItem(session.Version, session.QueryPlacedItems().Single().Entity, rig.Condition.Value, damage).Disposition);
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            CollectionAssert.AreEqual(percent is { } share ? new[] { (ran.Critter!, share, 100) } : [], carried);
            return 0;
        });
    }

    [TestMethod]
    public void A_pet_item_becomes_a_critter_on_its_cell_that_follows_the_PC_with_no_follow_check()
    {
        WithRig(PetScript, (session, rig) =>
        {
            var cell = session.QueryPlacedItems().Single().Cell;
            var ran = rig.Run(ScrPoint.Hit, "npc.9");
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual("oid:critter:1", ran.Critter);
            Assert.IsTrue(ran.Followed);
            CollectionAssert.AreEqual(new[] { "oid:critter:1" }, rig.Made, "the host is told the critter at once");
            Assert.AreEqual((SessionCreatedKind.Critter, PetPrototype + AreaPrototypeItems.PrototypeOffset, cell), (session.QueryCreatedObject("oid:critter:1")!.Kind,
                session.QueryCreatedObject("oid:critter:1")!.Prototype, session.QueryCreatedObject("oid:critter:1")!.Cell), "the prototype file is the script's number + 20");
            Assert.AreEqual(0, session.QueryPlacedItems().Count, "the item is gone");
            Assert.IsTrue(session.QueryCompanion("oid:critter:1").LedByPc, "the follow joined the party");
            Assert.AreEqual(0, ran.Attacks.Count);
            return 0;
        });
    }

    [TestMethod]
    public void A_pet_item_that_follows_the_throw_s_target_npc_joins_under_that_npc_and_not_the_party()
    {
        WithRig(LedPetScript, (session, rig) =>
        {
            // ARC-SCRIPT-1842 (#1322): the original's join (0x45DE90) takes any leader; the session holds the NPC leader beside the hero's party. The leader is a critter the world names near the landing tile.
            rig.Near = ["npc.9"];
            var ran = rig.Run(ScrPoint.Hit, "npc.9");
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsTrue(ran.Followed);
            Assert.AreEqual("npc.9", session.QueryLeader("oid:critter:1"));
            CollectionAssert.AreEqual(new[] { "oid:critter:1" }, session.QueryFollowers("npc.9").ToArray());
            Assert.IsFalse(session.QueryCompanion("oid:critter:1").LedByPc);
            return 0;
        });
        // A target the world does not name as a critter near the tile (an object that is no critter) is refused whole: nothing is made.
        WithRig(LedPetScript, (session, rig) =>
        {
            var ran = rig.Run(ScrPoint.Hit, "obj.7");
            Assert.AreEqual(AreaThrownItemOutcome.Refused, ran.Outcome);
            StringAssert.Contains(ran.Detail, "a critter near the landing tile");
            Assert.AreEqual(0, rig.Made.Count);
            Assert.AreEqual(1, session.QueryPlacedItems().Count, "the item still lies there");
            return 0;
        });
        // With no target the follow names no leader: nothing joins, the transform stays.
        WithRig(LedPetScript, (session, rig) =>
        {
            var ran = rig.Run(ScrPoint.Miss);
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsFalse(ran.Followed);
            Assert.IsNull(session.QueryLeader("oid:critter:1"));
            return 0;
        });
    }

    [TestMethod]
    public void The_miss_point_runs_the_same_script_and_a_flight_that_ended_short_has_no_target()
    {
        WithRig(PetScript, (session, rig) =>
        {
            var ran = rig.Run(ScrPoint.Miss);
            Assert.AreEqual((AreaThrownItemOutcome.Applied, ScrPoint.Miss, "oid:critter:1"), (ran.Outcome, ran.Point, ran.Critter));
            return 0;
        });
    }

    [TestMethod]
    public void An_aggressor_item_attacks_everyone_in_the_vicinity_the_PC_included_and_does_not_follow()
    {
        WithRig(AggressorScript, (session, rig) =>
        {
            var cell = session.QueryPlacedItems().Single().Cell;
            rig.Near = ["npc.2", "npc.3"];
            rig.PcCell = new(cell.X + 3, cell.Y - 2);
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsFalse(ran.Followed);
            Assert.IsFalse(session.QueryCompanion("oid:critter:1").LedByPc);
            CollectionAssert.AreEqual(new[] { ("oid:critter:1", "npc.2"), ("oid:critter:1", "npc.3"), ("oid:critter:1", "pc") }, rig.Attacks, "the NPCs in list order, then the PC");
            return 0;
        });
    }

    // ARC-SCRIPT-2975 (ledger VL2-VL4): with the tiles of the listed critters the vicinity is in the original's order: sector rows from the low y, sectors from the low x, the hero newest of its sector, then the list newest first.
    [TestMethod]
    public void The_vicinity_of_a_thrown_item_lists_the_sectors_in_order_and_each_newest_first()
    {
        WithRig(AggressorScript, (session, rig) =>
        {
            var cell = session.QueryPlacedItems().Single().Cell;
            var sectorX = cell.X >> 6 << 6;
            rig.Near = ["npc.2", "npc.3", "npc.4"];
            rig.PcCell = new(cell.X, cell.Y);
            // npc.4's tile lies in the next sector to the east (the stubbed near list is not checked against the reach).
            rig.Tile = entity => entity == "npc.4" ? new(sectorX + 64, cell.Y) : new(cell.X + 1, cell.Y);
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            CollectionAssert.AreEqual(new[] { "pc", "npc.3", "npc.2", "npc.4" }, rig.Attacks.Select(a => a.Victim).ToArray(), "sector of the item: the hero, then newest first; then the eastern sector");
            return 0;
        });
    }

    [TestMethod]
    public void A_PC_beyond_the_vicinity_is_not_attacked()
    {
        WithRig(AggressorScript, (session, rig) =>
        {
            var cell = session.QueryPlacedItems().Single().Cell;
            rig.PcCell = new(cell.X + ScrWorld.VicinityReach + 1, cell.Y);
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual(0, rig.Attacks.Count);
            return 0;
        });
    }

    [TestMethod]
    public void An_item_with_no_script_at_the_point_does_nothing()
    {
        WithRig(PetScript, (session, rig) =>
        {
            Assert.AreEqual(AreaThrownItemOutcome.NoScript, rig.Run().Outcome);
            Assert.AreEqual(1, session.QueryPlacedItems().Count);
            Assert.AreEqual(0, rig.Made.Count);
            return 0;
        }, kind: Plain);
    }

    [TestMethod]
    public void A_prototype_that_is_no_critter_refuses_the_whole_run_and_changes_nothing()
    {
        WithRig(PetScript, (session, rig) =>
        {
            rig.CritterPrototypes = false;
            var revision = session.Version.Revision;
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Refused, ran.Outcome);
            StringAssert.Contains(ran.Detail, "no critter prototype");
            Assert.AreEqual(revision, session.Version.Revision);
            Assert.AreEqual(1, session.QueryPlacedItems().Count, "the item still lies there");
            Assert.IsNull(session.QueryCreatedObject("oid:critter:1"));
            return 0;
        });
    }

    [TestMethod]
    public void A_script_that_writes_a_global_flag_applies_it_through_the_shared_applier_with_its_object_requests()
    {
        // ARC-SCRIPT-3564: the flag write no longer refuses the run; it is applied by ScrEffectApplier, then the transform follows.
        WithRig(FlagScript, (session, rig) =>
        {
            var flags = session.Flags;
            Assert.AreNotEqual(true, flags.Read(new(new(Guid.NewGuid()), flags.Version, new(3))).Value);
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsNotNull(ran.Critter);
            flags = session.Flags;
            Assert.AreEqual(true, flags.Read(new(new(Guid.NewGuid()), flags.Version, new(3))).Value);
            return 0;
        });
    }

    [TestMethod]
    public void A_run_with_only_global_state_applies_it_and_makes_nothing()
    {
        WithRig(FlagOnlyScript, (session, rig) =>
        {
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsNull(ran.Critter);
            var flags = session.Flags;
            Assert.AreEqual(true, flags.Read(new(new(Guid.NewGuid()), flags.Version, new(3))).Value);
            return 0;
        });
    }

    [TestMethod]
    public void A_run_that_sets_the_story_state_raises_it_through_the_shared_applier()
    {
        WithRig(StoryScript, (session, rig) =>
        {
            var before = session.QueryStoryState();
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual(Math.Max(before, 4), session.QueryStoryState());
            return 0;
        });
    }

    [TestMethod]
    public void A_run_s_sounds_readings_fade_end_game_schematic_ammunition_and_scheme_go_through_the_use_host()
    {
        // ARC-SCRIPT-3587: every one reaches the use host's outputs, where the viewer takes them with a use run's.
        WithRig(EffectsScript, (_, rig) =>
        {
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            var use = rig.Use!;
            CollectionAssert.AreEqual(new[] { 2901 }, use.TakeSounds().Select(sound => sound.Id).Where(id => id == 2901).ToArray());
            Assert.AreEqual(1, use.TakeReadings().Count);
            Assert.IsTrue(use.TakeEndGame());
            Assert.AreEqual(1, use.TakeSchematics().Count);
            return 0;
        });
    }

    [TestMethod]
    public void A_run_s_sector_toggle_creation_and_object_state_apply_before_its_transform()
    {
        WithRig(WorldScript, (session, rig) =>
        {
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsNotNull(ran.Critter);
            Assert.IsTrue(session.QuerySectorBlocked(new(Map), 2, 3));
            Assert.AreEqual(1, rig.Use!.TakeCreations().Count, "the item made next to the thrown one, on its landing tile");
            Assert.AreEqual(1, session.QueryPlacedItems().Count, "the made item; the thrown one is a critter now");
            return 0;
        });
    }

    [TestMethod]
    public void A_run_s_teleport_of_the_hero_is_recorded_after_it_applied()
    {
        WithRig(TeleportScript, (_, rig) =>
        {
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual((31, 41), (rig.Teleported.Single().X, rig.Teleported.Single().Y));
            return 0;
        });
    }

    [TestMethod]
    public void A_request_on_the_item_after_its_transform_acts_on_the_made_critter()
    {
        // ARC-SCRIPT-3657 (ledger TZ2).
        WithRig(AfterTransformScript, (session, rig) =>
        {
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual(true, rig.Use!.IsInvulnerable(new(Map, ran.Critter!)));
            return 0;
        });
    }

    [TestMethod]
    public void A_sound_an_eye_candy_and_a_kill_after_the_transform_name_the_made_critter()
    {
        WithRig(MadeEffectsScript, (session, rig) =>
        {
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            var made = new ScrObjectRef(Map, ran.Critter!);
            Assert.AreEqual(made, rig.Killed.Single());
            Assert.AreEqual(made, rig.Use!.TakeSounds().Single(s => s.Kind == ScrSoundKind.OnObject).Object);
            Assert.AreEqual(made, rig.Use.TakeEyeCandies().Single().Object);
            return 0;
        });
    }

    [TestMethod]
    public void A_line_printed_after_the_transform_comes_out_with_the_run_s_result()
    {
        WithRig(MadeLineScript, (_, rig) =>
        {
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual("It stirs.", ran.Effects!.Printed.Single().Text);
            return 0;
        });
    }

    [TestMethod]
    public void Other_effects_on_the_made_critter_the_use_host_refuses_stop_the_run_after_the_transform_and_are_noted_once()
    {
        // The rig has no seam for an NPC's teleport.
        WithRig(MadeTeleportScript, (_, rig) =>
        {
            var before = Noted();
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Stopped, ran.Outcome, ran.Detail);
            Assert.IsNotNull(ran.Critter);
            StringAssert.Contains(ran.Detail, "teleport");
            Assert.AreEqual(0, rig.Use!.TakeSounds().Count, "the other effects on the critter are refused together");
            Assert.AreEqual(before + 1, Noted());
            return 0;

            static long Noted() => ScrRefusalRecord.Shared.Entries().Where(e => e.Script == MadeTeleportScript).Sum(e => (long)e.Count);
        });
    }

    [TestMethod]
    public void A_request_the_use_host_cannot_apply_to_the_made_critter_is_left_out_and_the_others_apply()
    {
        WithRig(MadeLeftOutScript, (session, rig) =>
        {
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Stopped, ran.Outcome, ran.Detail);
            StringAssert.Contains(ran.Detail, "toggle invulnerability of");
            Assert.IsTrue(ran.Followed);
            Assert.IsNull(session.QueryCreatedObject(ran.Critter!), "the follower's destroy took it (0x43CCA0, 0x45E180)");
            Assert.AreEqual(0, session.QueryFollowers(SessionEventKinds.PlayerEntity).Count);
            return 0;
        });
    }

    [TestMethod]
    public void The_vicinity_around_the_made_critter_holds_the_critter_itself()
    {
        // TZ8.
        WithRig(MadeVicinityScript, (session, rig) =>
        {
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual(true, rig.Use!.IsInvulnerable(new(Map, ran.Critter!)));
            return 0;
        });
    }

    [TestMethod]
    public void A_second_transform_refuses_the_whole_run()
    {
        WithRig(TwiceScript, (session, rig) =>
        {
            var revision = session.Version.Revision;
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Refused, ran.Outcome, ran.Detail);
            StringAssert.Contains(ran.Detail, "or a second one");
            Assert.AreEqual(revision, session.Version.Revision);
            return 0;
        });
    }

    [TestMethod]
    public void The_thrown_set_admits_every_effect_action_the_use_host_applies()
    {
        foreach (var action in new[] { ScrCatalogue.Action.PlaySound, ScrCatalogue.Action.ShowBook, ScrCatalogue.Action.Fade, ScrCatalogue.Action.EndGame, ScrCatalogue.Action.CreateObject, ScrCatalogue.Action.ToggleSectorBlocked,
            ScrCatalogue.Action.UseAmmoUnits, ScrCatalogue.Action.SetAutoLevelScheme, ScrCatalogue.Action.StartSchematicUi, ScrCatalogue.Action.UseItemWithSkill, ScrCatalogue.Action.Teleport, ScrCatalogue.Action.Destroy })
            Assert.IsTrue(AreaThrownItemScripts.Admission.Actions.Contains(action), action.ToString());
    }

    [TestMethod]
    public void The_thrown_set_admits_the_readings_of_the_weapons_hit_and_miss_scripts()
    {
        foreach (var action in new[] { ScrCatalogue.Action.GetStat, ScrCatalogue.Action.Random, ScrCatalogue.Action.LoopFor, ScrCatalogue.Action.MagickTechAdjustment, ScrCatalogue.Action.GetMagickTechAdjustment, ScrCatalogue.Action.GetObjectType,
            ScrCatalogue.Action.AssignObject, ScrCatalogue.Action.DistanceBetween, ScrCatalogue.Action.RemoveThisScript, ScrCatalogue.Action.AddEffect, ScrCatalogue.Action.AdjustStat, ScrCatalogue.Action.CallScriptIn })
            Assert.IsTrue(AreaThrownItemScripts.Admission.Actions.Contains(action), action.ToString());
        foreach (var condition in new[] { ScrCatalogue.Condition.IsNamed, ScrCatalogue.Condition.IsUndead, ScrCatalogue.Condition.IsAnimal, ScrCatalogue.Condition.IsDead, ScrCatalogue.Condition.IsInCombat,
            ScrCatalogue.Condition.InfluencedBySpell, ScrCatalogue.Condition.FollowingPc })
            Assert.IsTrue(AreaThrownItemScripts.Admission.Conditions.Contains(condition), condition.ToString());
    }

    [TestMethod]
    public void A_run_of_the_readings_reads_through_the_use_host_and_goes_on_to_its_flag()
    {
        WithRig(ReadingsScript, (session, rig) =>
        {
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            var flags = session.Flags;
            Assert.AreEqual(true, flags.Read(new(new(Guid.NewGuid()), flags.Version, new(3))).Value, $"{ran.Detail} / {ran.Run?.Outcome} / {ran.Run?.Stop} line {ran.Run?.StopLine}");
            Assert.AreEqual(0, ran.Run!.LineFailures.Count, "every reading answered");
            return 0;
        });
    }

    [TestMethod]
    public void The_distance_to_the_target_npc_is_answered_by_the_use_host()
    {
        WithRig(DistanceScript, (session, rig) =>
        {
            var ran = rig.Run(target: AddTarget(rig, session.QueryPlacedItems().Single().Cell));
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            var flags = session.Flags;
            Assert.AreEqual(true, flags.Read(new(new(Guid.NewGuid()), flags.Version, new(3))).Value, $"{ran.Detail} / {ran.Run?.Outcome} / {ran.Run?.Stop} line {ran.Run?.StopLine}");
            return 0;
        });
    }

    [TestMethod]
    public void The_thrown_set_admits_call_script_call_script_ex_and_change_script()
    {
        foreach (var action in new[] { ScrCatalogue.Action.CallScript, ScrCatalogue.Action.CallScriptEx, ScrCatalogue.Action.ChangeScript })
            Assert.IsTrue(AreaThrownItemScripts.Admission.Actions.Contains(action), action.ToString());
    }

    [TestMethod]
    public void A_thrown_item_calls_another_script()
    {
        WithRig(CallScript, (session, rig) =>
        {
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsTrue(Flag(session, 7));
            return 0;
        });
    }

    [TestMethod]
    public void A_change_script_on_another_point_of_the_item_keeps_the_new_number_with_the_slot_s_flags()
    {
        // ARC-SCRIPT-3658 (ledger TZ11): only the script word is replaced.
        WithRig(ChangeOtherPointScript, (session, rig) =>
        {
            var item = session.QueryPlacedItems().Single().Entity;
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual((CalleeScript, 0u), (session.QueryItemScriptSlot(item, ScrPoint.Miss)!.Script, session.QueryItemScriptSlot(item, ScrPoint.Miss)!.LocalFlags));
            Assert.AreEqual(ChangeOtherPointScript, session.QueryItemScriptSlot(item, ScrPoint.Hit)!.Script);
            return 0;
        });
    }

    [TestMethod]
    public void A_call_script_ex_on_the_item_reads_the_changed_slot_and_keeps_the_callee_s_flags()
    {
        WithRig(CallExSelfScript, (session, rig) =>
        {
            var item = session.QueryPlacedItems().Single().Entity;
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsTrue(Flag(session, 7));
            var kept = session.QueryItemScriptSlot(item, ScrPoint.Miss)!;
            Assert.AreEqual((CalleeFlagScript, 1u << 4), (kept.Script, kept.LocalFlags));
            return 0;
        });
    }

    [TestMethod]
    public void A_run_that_changes_its_own_flags_overwrites_what_a_call_script_ex_wrote_at_its_point()
    {
        // ARC-SCRIPT-3658 (ledger TZ15): the nested run writes the slot first, the outer run's changed copy after.
        WithRig(CallExSelfOverwrittenScript, (session, rig) =>
        {
            var item = session.QueryPlacedItems().Single().Entity;
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual(1u << 2, session.QueryItemScriptSlot(item, ScrPoint.Hit)!.LocalFlags);
            return 0;
        });
    }

    [TestMethod]
    public void A_map_item_s_changed_slot_at_another_point_is_kept_over_its_loaded_element_and_refused_without_one()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(Map);
            var (map, entity) = DroppedMapItem(session, content, ChangeHitScript, hit: FlagOnlyScript);
            var thrown = Thrown(session, map, content);
            var ran = thrown.Run(ScrPoint.Miss, entity, session.QueryPlacedItems().Single().Cell);
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual(CalleeScript, thrown.Slot(entity, ScrPoint.Hit)!.Value.Script);
            return 0;
        });
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(Map);
            var (map, entity) = DroppedMapItem(session, content, ChangeHitScript);
            var ran = Thrown(session, map, content).Run(ScrPoint.Miss, entity, session.QueryPlacedItems().Single().Cell);
            Assert.AreEqual(AreaThrownItemOutcome.Refused, ran.Outcome, ran.Detail);
            return 0;
        });
        // A point the use host does not keep as a map change (the get point) is refused even with a loaded element.
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(Map);
            var (map, entity) = DroppedMapItem(session, content, ChangeGetScript, FlagOnlyScript);
            var ran = Thrown(session, map, content).Run(ScrPoint.Miss, entity, session.QueryPlacedItems().Single().Cell);
            Assert.AreEqual(AreaThrownItemOutcome.Refused, ran.Outcome, ran.Detail);
            return 0;
        });
    }

    [TestMethod]
    public void A_change_script_of_the_made_critter_without_its_prototype_s_record_refuses_the_run()
    {
        WithRig(MadeChangeOtherScript, (session, rig) =>
        {
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Refused, ran.Outcome, ran.Detail);
            Assert.AreEqual(0, rig.Made.Count);
            return 0;
        });
    }

    [TestMethod]
    public void A_destroy_script_the_run_writes_on_the_item_refuses_a_later_destroy()
    {
        WithRig(ChangeDestroyThenDestroyScript, (session, rig) =>
        {
            var ran = rig.Run();
            // ARC-SCRIPT-4373 (IAD4): the change script applied at its line (the item keeps the destroy script it wrote); the destroy after it is refused, so the run is Stopped, not Refused.
            Assert.AreEqual(AreaThrownItemOutcome.Stopped, ran.Outcome, ran.Detail);
            Assert.AreEqual(1, session.QueryPlacedItems().Count);
            Assert.AreEqual(CalleeScript, session.QueryItemScriptSlot(session.QueryPlacedItems().Single().Entity, ScrPoint.Destroy)?.Script ?? 0);
            return 0;
        });
    }

    [TestMethod]
    public void A_script_called_after_the_transform_names_the_made_critter_as_its_attachee()
    {
        // ARC-SCRIPT-3658 (ledger TZ14).
        WithRig(MadeCallScript, (session, rig) =>
        {
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual(true, rig.Use!.IsInvulnerable(new(Map, ran.Critter!)));
            return 0;
        });
    }

    [TestMethod]
    public void A_call_script_ex_on_the_made_critter_runs_its_prototype_s_script_and_keeps_what_it_changed()
    {
        // ARC-SCRIPT-3658 (ledger TZ13).
        WithRig(MadeCallExScript, (session, rig) =>
        {
            rig.CritterScript = CalleeFlagScript;
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsTrue(Flag(session, 7));
            Assert.AreEqual(1u << 4, rig.Use!.Slot(new(Map, ran.Critter!), MadePoint)!.Value.LocalFlags);
            return 0;
        });
    }

    [TestMethod]
    public void A_call_script_ex_on_the_made_critter_at_a_point_with_no_script_runs_nothing()
    {
        WithRig(MadeCallExEmptyScript, (session, rig) =>
        {
            rig.CritterScript = CalleeFlagScript;
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsFalse(Flag(session, 7));
            return 0;
        });
    }

    [TestMethod]
    public void A_call_script_ex_on_the_made_critter_without_its_prototype_s_record_fails_its_line()
    {
        WithRig(MadeCallExScript, (session, rig) =>
        {
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsTrue(ran.Run!.Unanswered());
            Assert.AreEqual(1, rig.Made.Count, "the transform of the line before applies");
            return 0;
        });
    }

    [TestMethod]
    public void A_change_script_on_another_point_of_the_made_critter_is_kept_on_it()
    {
        WithRig(MadeChangeOtherScript, (session, rig) =>
        {
            rig.CritterScript = CalleeFlagScript;
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual(CalleeScript, rig.Use!.Slot(new(Map, ran.Critter!), MadePoint)!.Value.Script);
            return 0;
        });
    }

    [TestMethod]
    public void A_change_script_of_the_made_critter_at_the_run_s_point_is_lost_with_the_item()
    {
        // ARC-SCRIPT-3658 (ledger TZ12): the run's own pending result, written back to the destroyed item.
        WithRig(MadeChangeRunPointScript, (session, rig) =>
        {
            rig.CritterScript = CalleeFlagScript;
            var item = session.QueryPlacedItems().Single().Entity;
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsNull(rig.Use!.Slot(new(Map, ran.Critter!), ScrPoint.Hit));
            Assert.AreNotEqual(CalleeScript, session.QueryItemScriptSlot(item, ScrPoint.Hit)?.Script);
            return 0;
        });
    }

    [TestMethod]
    public void A_change_script_of_the_made_critter_at_a_point_it_has_no_element_for_makes_the_element()
    {
        WithRig(MadeChangeEmptyScript, (session, rig) =>
        {
            rig.CritterScript = CalleeFlagScript;
            var ran = rig.Run();
            // ARC-SCRIPT-3626 (TZ97): the write makes the missing element of the made critter (an NPC).
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsNotNull(ran.Critter);
            return 0;
        });
    }

    [TestMethod]
    public void An_item_that_does_not_lie_on_the_ground_is_refused()
    {
        WithRig(PetScript, (session, rig) =>
        {
            var item = session.QueryPlacedItems().Single().Entity;
            session.TransformPlacedItem(session.Version, item, PetPrototype + AreaPrototypeItems.PrototypeOffset);
            var ran = rig.Run();
            Assert.AreNotEqual(AreaThrownItemOutcome.Applied, ran.Outcome);
            return 0;
        });
    }

    [TestMethod]
    public void The_item_s_own_local_flag_is_written_back_and_read_by_its_next_run()
    {
        // ARC-SCRIPT-3646 (ledger TZ1).
        WithRig(FlagKeepScript, (session, rig) =>
        {
            var item = session.QueryPlacedItems().Single().Entity;
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual(1u << 2, session.QueryItemScriptSlot(item, ScrPoint.Hit)!.LocalFlags);
            Assert.AreEqual(0u, session.QueryItemScriptSlot(item, ScrPoint.Miss)!.LocalFlags, "only the point that ran");
            return 0;
        });
    }

    [TestMethod]
    public void A_transformed_item_keeps_no_write_back()
    {
        WithRig(FlagTransformScript, (session, rig) =>
        {
            var item = session.QueryPlacedItems().Single().Entity;
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsNotNull(ran.Critter);
            Assert.AreNotEqual(1u << 2, session.QueryItemScriptSlot(item, ScrPoint.Hit)?.LocalFlags, "the original writes it onto the destroyed object");
            return 0;
        });
    }

    // A map item (generic) of the shown map with a slot at the miss point (and, optionally, a get script), taken by the hero and dropped again.
    private static (AreaInventoryMap Map, string Entity) DroppedMapItem(GameSessionOwner session, ScriptContent content, int miss, int get = 0, int hit = 0)
    {
        var key = new AreaObjectKey(new string('a', 64), 1, AreaSourceKind.Mobile, 1, 0, 0, new string('b', 64), 100);
        var elements = get == 0 ? [new AreaSparseElement(ScrPoint.Miss, [1, 0, miss])]
            : new[] { new AreaSparseElement(SessionScriptPoint.Get, [0, 0, get]), new AreaSparseElement(ScrPoint.Miss, [1, 0, miss]) };
        if (hit != 0) elements = [.. elements.Where(e => e.Key < ScrPoint.Hit), new AreaSparseElement(ScrPoint.Hit, [0, 0, hit]), .. elements.Where(e => e.Key > ScrPoint.Hit)];
        var row = new AreaObjectRecord(key, 0, 7, 0, "p", "p", "r", "s", AreaScope.Core, null, 10, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally,
            [], [new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null, elements, null)], true, true, true);
        var entity = AreaUseScriptHost.EntityId(row);
        int[] points = [.. elements.Select(e => e.Key)];
        var map = new AreaInventoryMap(Map, new([], [new SessionSeedItem(entity, new(Gadget, 5, 0, 0, null, points), new CellCoord(10, 20))]),
            new Dictionary<string, AreaObjectRecord> { [entity] = row });
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(new(Map), map.Seed).Failure);
        var picked = session.PickUpItem(session.Version, entity, _ => SessionInsertVerdict.Accepted, scripts: get == 0 ? null : new AreaItemScriptHost(session, [map], content));
        Assert.AreEqual(GameSessionDisposition.Changed, picked.Disposition, picked.Failure.ToString());
        var dropped = session.DropHeroItem(session.Version, entity, new(Gadget, false, points));
        Assert.AreEqual(GameSessionDisposition.Changed, dropped.Disposition, dropped.Failure.ToString());
        return (map, entity);
    }

    private static bool Flag(GameSessionOwner session, int number)
    {
        var flags = session.Flags;
        return flags.Read(new(new(Guid.NewGuid()), flags.Version, new(number))).Value == true;
    }

    private static AreaThrownItemScripts Thrown(GameSessionOwner session, AreaInventoryMap map, ScriptContent content) =>
        new(session, new AreaItemScriptHost(session, [map], content), new(null, null, () => null), new AreaUseScriptHost(session, Map, [], [map], content));

    [TestMethod]
    public void A_map_item_s_local_flag_is_kept_as_map_changes_over_its_loaded_slot_and_saved()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(Map);
            var (map, entity) = DroppedMapItem(session, content, FlagKeepScript);
            var thrown = Thrown(session, map, content);
            var ran = thrown.Run(ScrPoint.Miss, entity, session.QueryPlacedItems().Single().Cell);
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            var written = new ScrSlot(FlagKeepScript, 1u | 1u << 2, 0);
            Assert.AreEqual(written, thrown.Slot(entity, ScrPoint.Miss));
            Assert.IsNull(session.QueryItemScriptSlot(entity, ScrPoint.Miss), "a map item's slot is a map change, as a use run keeps it");
            using var loaded = ConversationSessionFixture.SaveAndLoad(session);
            Assert.AreEqual(written, Thrown(loaded, map, content).Slot(entity, ScrPoint.Miss));
            return 0;
        });
    }

    [TestMethod]
    public void A_map_item_whose_slot_an_item_run_already_keeps_takes_the_write_there()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero(Map);
            // The get script replaces the miss point's script, which the session keeps in its item slots.
            var (map, entity) = DroppedMapItem(session, content, FlagOnlyScript, GetChangesMissScript);
            Assert.AreEqual(FlagKeepScript, session.QueryItemScriptSlot(entity, ScrPoint.Miss)!.Script);
            var thrown = Thrown(session, map, content);
            var ran = thrown.Run(ScrPoint.Miss, entity, session.QueryPlacedItems().Single().Cell);
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual(1u | 1u << 2, session.QueryItemScriptSlot(entity, ScrPoint.Miss)!.LocalFlags);
            return 0;
        });
    }

    [TestMethod]
    public void An_item_that_destroys_itself_leaves_the_ground_and_is_still_heard_where_it_landed()
    {
        // ARC-SCRIPT-3646 (ledger TZ4, TZ5).
        WithRig(SelfDestroyScript, (session, rig) =>
        {
            var placed = session.QueryPlacedItems().Single();
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsTrue(session.IsItemDestroyed(placed.Entity));
            Assert.AreEqual(0, session.QueryPlacedItems().Count);
            var sound = rig.Use!.TakeSounds().Single(s => s.Kind == ScrSoundKind.OnObject);
            Assert.AreEqual(placed.Cell, rig.Use.CellOf(sound.Object!.Value));
            Assert.AreEqual(new ScrObjectRef(Map, placed.Entity), rig.Use.TakeEyeCandies().Single().Object);
            return 0;
        });
    }

    [TestMethod]
    public void An_item_that_destroys_itself_with_a_full_durability_budget_refuses_the_run_before_any_effect_applies()
    {
        // ARC-SCRIPT-4077: one durability record is the whole budget, and another item's destroy has taken it.
        WithRig(SelfDestroyScript, (session, rig) =>
        {
            var placed = session.QueryPlacedItems().Single();
            var other = session.CreateGroundItem(session.Version, Gadget, new(Map), new(301, 400), new OpenMap()).Item!;
            Assert.AreEqual(GameSessionDisposition.Changed, session.DestroyLyingItem(session.Version, other).Disposition);
            Assert.AreEqual(GameSessionFailure.BudgetExceeded, session.LyingItemDestructionRefusal(placed.Entity));
            var before = session.Version;
            var ran = rig.Run();
            Assert.AreNotEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.AreEqual(before, session.Version, "nothing the run did was written");
            Assert.IsFalse(session.IsItemDestroyed(placed.Entity));
            Assert.AreEqual(1, session.QueryPlacedItems().Count, "the item still lies where it landed");
            return 0;
        }, limits: new GameSessionLimits(maxDurabilityRecords: 1));
    }

    [TestMethod]
    public void A_lying_item_s_sound_is_placed_on_its_cell()
    {
        WithRig(SelfDestroyScript, (session, rig) =>
        {
            var placed = session.QueryPlacedItems().Single();
            rig.Run(ScrPoint.Hit);
            var use = rig.Use!;
            var made = session.CreateGroundItem(session.Version, Plain, new(Map), new(310, 410), new OpenMap());
            Assert.AreEqual(session.QueryPlacedItems().Single(p => p.Entity == made.Item).Cell, use.CellOf(new(Map, made.Item!)));
            return 0;
        });
    }

    [TestMethod]
    public void A_self_destroy_of_an_item_with_a_destroy_script_refuses_the_whole_run()
    {
        WithRig(SelfDestroyScript, (session, rig) =>
        {
            var revision = session.Version.Revision;
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Refused, ran.Outcome, ran.Detail);
            StringAssert.Contains(ran.Detail, "destroy script");
            Assert.AreEqual(revision, session.Version.Revision);
            return 0;
        }, destroyScript: FlagOnlyScript);
    }

    [TestMethod]
    public void A_transform_after_the_item_destroyed_itself_still_makes_the_critter_where_it_landed()
    {
        // ARC-SCRIPT-3657 (ledger TZ7).
        WithRig(DestroyThenTransformScript, (session, rig) =>
        {
            var placed = session.QueryPlacedItems().Single();
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsTrue(session.IsItemDestroyed(placed.Entity));
            var made = session.QueryCreatedObject(ran.Critter!)!;
            Assert.AreEqual((placed.Cell, PetPrototype + AreaPrototypeItems.PrototypeOffset), (made.Cell, made.Prototype));
            CollectionAssert.AreEqual(new[] { ran.Critter }, rig.Made);
            return 0;
        });
    }

    [TestMethod]
    public void A_transform_of_an_item_with_a_destroy_script_refuses_the_whole_run()
    {
        WithRig(AfterTransformScript, (session, rig) =>
        {
            var revision = session.Version.Revision;
            var ran = rig.Run();
            Assert.AreEqual(AreaThrownItemOutcome.Refused, ran.Outcome, ran.Detail);
            StringAssert.Contains(ran.Detail, "destroy script");
            Assert.AreEqual(revision, session.Version.Revision);
            return 0;
        }, destroyScript: FlagOnlyScript);
    }

    [TestMethod, TestCategory("RealData")]
    public void No_installed_creature_item_has_a_destroy_script_its_transform_would_run()
    {
        // ARC-SCRIPT-3657: a transform of an item with a destroy script (point 2) is refused (#3659); the six creature items (ledger TI4-TI6) must not meet that refusal.
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in creature item check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        using var items = new AreaPrototypeItems(opened.Stack!);
        foreach (var prototype in new[] { 15086, 15112, 15136, 15153, 15192, 15232 })
        {
            var scripts = items.Item(prototype)!.Scripts;
            Assert.IsTrue(scripts.Any(s => s.Point == ScrPoint.Hit && s.Script > 0), prototype.ToString());
            Assert.IsFalse(scripts.Any(s => s.Point == ScrPoint.Destroy && s.Script > 0), prototype.ToString());
        }
    }

    // ARC-SCRIPT-4373 (ledger IAT20): a thrown item's run is an immediate run of the use host. On main its effects were applied together at the finish, the state groups before the object states, and the interpreter's overlays were written.
    // An NPC of the shown map for the extra object of a throw (the target a kill names).
    private static string AddTarget(Rig rig, CellCoord near, int dyingScript = 0)
    {
        var npc = AreaAiHostRebindTests.NpcWith(new("npc", Map, AreaSourceKind.Mobile, null, 0, 0, "5001", 0), new(near.X + 2, near.Y), (1, 1));
        if (dyingScript != 0)
            npc = npc with { EffectiveFields = [.. npc.EffectiveFields.Where(f => f.Slot != 31), new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(ScrPoint.Dying, [0, 0, dyingScript])], null)] };
        rig.Npcs.Add(npc);
        return AreaUseScriptHost.EntityId(npc);
    }

    [TestMethod]
    public void A_kill_before_a_story_write_applies_at_its_line_before_the_story_is_raised()
    {
        WithRig(KillThenStoryScript, (session, rig) =>
        {
            var before = session.QueryStoryState();
            var storyAtKill = new List<int>();
            rig.OnKill = _ => storyAtKill.Add(session.QueryStoryState());
            var ran = rig.Run(target: AddTarget(rig, session.QueryPlacedItems().Single().Cell));
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            CollectionAssert.AreEqual(new[] { before }, storyAtKill, "the kill ran before the story write, in action order");
            Assert.AreEqual(Math.Max(before, 5), session.QueryStoryState());
            Assert.AreEqual(0, ran.Run!.Effects.ObjectStates.Count, "the kill applied at its line, not collected");
            Assert.AreEqual(0, ran.Run.Effects.States.Count, "the story write applied at its line, not collected");
            return 0;
        });
    }

    [TestMethod]
    public void A_kill_before_a_global_flag_write_sees_the_flag_unset()
    {
        WithRig(KillThenFlagScript, (session, rig) =>
        {
            var flagAtKill = new List<bool>();
            rig.OnKill = _ => flagAtKill.Add(Flag(session, 3));
            var ran = rig.Run(target: AddTarget(rig, session.QueryPlacedItems().Single().Cell));
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            CollectionAssert.AreEqual(new[] { false }, flagAtKill, "the kill ran before the flag write, in action order");
            Assert.IsTrue(Flag(session, 3));
            Assert.AreEqual(0, ran.Run!.Effects.ObjectStates.Count + ran.Run.Effects.GlobalFlags.Count, "both applied at their line, none collected");
            return 0;
        });
    }

    [TestMethod]
    public void The_lines_before_a_transform_apply_at_their_line_and_the_transform_after_them()
    {
        WithRig(KillStoryTransformScript, (session, rig) =>
        {
            var before = session.QueryStoryState();
            var (storyAtKill, madeAtKill) = (new List<int>(), new List<int>());
            rig.OnKill = _ => { storyAtKill.Add(session.QueryStoryState()); madeAtKill.Add(rig.Made.Count); };
            var ran = rig.Run(target: AddTarget(rig, session.QueryPlacedItems().Single().Cell));
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            CollectionAssert.AreEqual(new[] { before }, storyAtKill);
            CollectionAssert.AreEqual(new[] { 0 }, madeAtKill, "the critter is made after the kill");
            Assert.IsNotNull(ran.Critter);
            Assert.AreEqual(Math.Max(before, 5), session.QueryStoryState());
            return 0;
        });
    }

    [TestMethod]
    public void A_transform_the_host_refuses_leaves_the_lines_before_it_applied_and_the_run_stopped()
    {
        WithRig(KillThenBadTransformScript, (session, rig) =>
        {
            rig.CritterPrototypes = false;
            var ran = rig.Run(target: AddTarget(rig, session.QueryPlacedItems().Single().Cell));
            Assert.AreEqual(AreaThrownItemOutcome.Stopped, ran.Outcome, ran.Detail);
            Assert.AreEqual(1, rig.Killed.Count, "the kill applied at its line before the refused transform (IAD4)");
            Assert.IsNull(ran.Critter);
            return 0;
        });
    }

    // The item kills its target, whose dying script transforms it (and has the new critter follow the hero); then the item transforms itself. Each transform is its own host's.
    [TestMethod]
    public void A_target_whose_dying_script_transforms_it_becomes_its_critter_and_the_item_its_own()
    {
        WithRig(KillStoryTransformScript, (session, rig) =>
        {
            var target = AddTarget(rig, session.QueryPlacedItems().Single().Cell, PetScript);
            string? nested = null;
            rig.OnKill = obj =>
            {
                var dying = rig.Use!.RunDying(obj.Code, rig.Use.Pc, session.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, dying.Outcome, dying.Detail);
                nested = rig.Use.LastTransformed?.Entity;
            };
            var ran = rig.Run(target: target);
            Assert.AreEqual(AreaThrownItemOutcome.Applied, ran.Outcome, ran.Detail);
            Assert.IsNotNull(nested, "the target's own transform was made");
            Assert.IsNotNull(ran.Critter);
            Assert.AreNotEqual(nested, ran.Critter);
            Assert.IsTrue(AreaUseScriptHost.Destroyed(session, Map, target));
            Assert.IsNull(session.QueryMapChange(new(Map), MapChangeKey.ForEntity(target, AreaUseScriptHost.OffProperty)), "the target is not switched off");
            CollectionAssert.AreEqual(new[] { ran.Critter }, rig.Made, "the thrown item host made only the item's critter");
            return 0;
        });
    }
}
