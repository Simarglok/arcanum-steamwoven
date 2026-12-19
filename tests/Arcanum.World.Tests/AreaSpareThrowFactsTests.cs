using System.Text;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Data.Technology;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Technology;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-COMBAT-2547 (ledger VCG24): the inventory host names the default-throw weight of a wielded item that is not a kit item, and the script points of a spare that is not a kit item, over invented
/// records (no original data): two made throwing weapons of one prototype, one wielded, the attack click throws the other.</summary>
[TestClass]
public sealed class AreaSpareThrowFactsTests
{
    private const int DaggerPrototype = 2330;
    private static readonly SessionItemKind Part = new(SessionItemType.Generic, 2120, 1, 2);
    private static readonly SessionItemKind Dagger = new(SessionItemType.Generic, DaggerPrototype, 5, 6);

    private static MesFile Mes(string text) => MesFile.Parse(Encoding.Latin1.GetBytes(text)).File!;

    private static CombatFields? DaggerFields(int prototype)
    {
        if (prototype != DaggerPrototype || CombatFieldReader.Read(AreaInventoryWearTests.Torch(1)).Fields is not { Item: { } stored } torch) return null;
        return torch with
        {
            Item = stored with { Weight = 15 },
            Generic = null,
            Weapon = new CombatWeaponFields(CombatWeaponFlags.DefaultThrows, CombatWeaponSkill.Melee, 0, 0, [new(1, 4), new(0, 0), new(0, 0), new(0, 0), new(0, 0)],
                [0, 0, 0, 0, 0], 11, 0, 15, 0, 1, 0, CombatFieldReader.NoAmmo, 0, 0, 0, 0, 0, 0, 0),
        };
    }

    private static readonly SessionItemKind KitDagger = new(SessionItemType.Weapon, DaggerPrototype, 5, 6);

    private static readonly SessionWearableItem Wielded = new(KitDagger, [], false, new EquipmentItem
        { Kind = EquipmentItemKind.Weapon, HitPoints = 10, MaxHitPoints = 10, Weapon = new EquipmentWeapon { Skill = CombatSkill.Melee } });

    // A hero with a kit dagger who assembles one more item of the dagger's prototype (made:1, a generic item as the assembly makes them) from two parts.
    private static GameSessionOwner HeroWithDaggerAndMadeSpare()
    {
        var definition = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [8, 8, 8, 8, 15, 8, 8, 8, 0, 0], 1, 5, 0,
            null, null, 385, [new(KitDagger), new(Part), new(Part)], Advancement: SessionHeroAdvancement.None with { TechDegrees = [2, 0, 0, 0, 0, 0, 0, 0] });
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, definition, 2352, 0, null, "synthetic");
        var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(),
            AreaGridSession.Cell(AreaGridSession.Spawn), 1, load).Owner!;
        var catalog = SchematicCatalog.Create(Mes($"{{2000}}{{4}}{{2001}}{{5}}{{2002}}{{300}}{{2003}}{{2100}}{{2004}}{{2100}}{{2005}}{{{DaggerPrototype - 20}}}{{2006}}{{1}}\n"),
            Mes("{0}{Missing}{1}{Expertise}{2}{Done}{3}{Hover}{4}{Widget}{5}{A widget.}"));
        var texts = TechTexts.Read(Mes(string.Concat(Enumerable.Range(0, TechTexts.Messages).Select(n => $"{{{n}}}{{t{n}}}\n"))));
        var data = new AreaSchematicData(catalog.Catalog!, texts.Texts!, new Dictionary<int, (ComponentFacts, SessionItemKind)>
        {
            [2120] = (new(0, 3), Part),
            [DaggerPrototype] = (new(0, 3), Dagger),
        });
        var made = session.AssembleSchematic(session.Version, data.Catalog.Read(2000).Record!, _ => new SessionCraftFacts(0), data.Facts, data.Kind, AreaInventoryHost.DiagnosticInsertCheck);
        Assert.AreEqual(GameSessionDisposition.Changed, made.Disposition, made.Failure.ToString());
        CollectionAssert.AreEqual(new[] { "made:1" }, made.Made.ToArray());
        var worn = session.Equip(session.Version, "kit:1", EquipmentSlot.Weapon, Wielded, (_, _) => true, AreaInventoryHost.DiagnosticInsertCheck);
        Assert.AreEqual(GameSessionDisposition.Changed, worn.Disposition, worn.Failure.ToString());
        return session;
    }

    [TestMethod]
    public void AWieldedKitDaggerThrowsAMadeSpareOfItsPrototypeWhenTheHostNamesTheScripts()
    {
        using var session = HeroWithDaggerAndMadeSpare();
        var host = new AreaInventoryHost([], prototypeFields: DaggerFields);
        Assert.AreEqual(0, host.SpareScripts(session)("made:1")!.Count, "the made spare reads its script points from its prototype");
        Assert.AreEqual("made:1", session.QueryDefaultThrowItem(new(15) { SpareScripts = host.SpareScripts(session) }), "the spare leaves the pack");
        Assert.IsNull(new AreaInventoryHost([], prototypeFields: DaggerFields).SpareScripts(session)("made:7"), "a spare the session does not hold does not read");
        Assert.AreEqual("kit:1", session.QueryDefaultThrowItem(new(15) { SpareScripts = _ => null }), "a spare whose facts do not read is not judged: the wielded weapon");
        Assert.AreEqual("kit:1", session.QueryDefaultThrowItem(new(15)), "without the host's script points a spare that is not a kit item is not judged");
        Assert.AreEqual("kit:1", session.QueryAttackStartThrowItem(new(15) { SpareScripts = host.SpareScripts(session) }), "the attack starter throws the wielded one");
        Assert.AreEqual(15, AreaInventoryHost.DefaultThrowWeightOf(DaggerFields(DaggerPrototype)));
        Assert.IsNull(AreaInventoryHost.DefaultThrowWeightOf(null));
        Assert.IsNull(host.WieldedThrowWeight(session, [null]), "a wielded kit weapon takes its weight from the hero load's table");
        Assert.AreEqual(15, host.WieldedThrowWeight(session, [15]));
    }

    [TestMethod]
    public void AWeaponWithoutTheDefaultThrowFlagHasNoThrowWeight()
    {
        var plain = DaggerFields(DaggerPrototype)! with { Weapon = DaggerFields(DaggerPrototype)!.Weapon! with { Flags = CombatWeaponFlags.None } };
        Assert.IsNull(AreaInventoryHost.DefaultThrowWeightOf(plain));
    }
}
