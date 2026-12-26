using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class ProductionPersistenceMenuTests
{
    [TestMethod]
    [DataRow(ThreatLevel.Elite, "EliteMonster")]
    [DataRow(ThreatLevel.Boss, "BossMonster")]
    public void MonsterMenu_AddSpecializedDefinition_UsesCorrectTypeAndPersistedFields(ThreatLevel threat,
        string expectedType)
    {
        var input = new Mock<IInputManager>();
        var output = new Mock<IOutputManager>();
        var dao = new Mock<IMonsterDao>();
        Monster? created = null;

        input.SetupSequence(m => m.ReadMenuKey(4)).Returns(1).Returns(4);
        input.SetupSequence(m => m.ReadString(It.IsAny<string>(), null)).Returns("Test Monster")
            .Returns("Test description");
        input.Setup(m => m.ReadInt(It.IsAny<string>(), null, false)).Returns(5);
        input.Setup(m => m.GetEnumChoice<ThreatLevel>(It.IsAny<string>())).Returns(threat);
        input.Setup(m => m.GetEnumChoice<DamageType>(It.IsAny<string>())).Returns(DamageType.Hybrid);
        input.Setup(m => m.GetEnumChoice<MythosType>(It.IsAny<string>())).Returns(MythosType.Primordial);
        input.Setup(m => m.GetEnumChoice<CreatureFamily>(It.IsAny<string>())).Returns(CreatureFamily.Beast);
        dao.Setup(d => d.AddMonster(It.IsAny<Monster>())).Callback<Monster>(m => created = m);

        new MonsterManagement(output.Object, input.Object, dao.Object).Menu();

        Assert.IsNotNull(created);
        Assert.AreEqual(expectedType, created.GetType().Name);
        Assert.AreEqual(expectedType, created.MonsterType);
        Assert.AreEqual(threat, created.ThreatLevel);
        Assert.AreEqual(5, created.Level);
        Assert.AreEqual(CreatureFamily.Beast, created.CreatureFamily);
        input.Verify(m => m.ReadInt(It.IsAny<string>(), null, false), Times.Once);
    }

    [TestMethod]
    public void MonsterMenu_EditNormalMonsterToBoss_RejectsTypeChange()
    {
        var input = new Mock<IInputManager>();
        var output = new Mock<IOutputManager>();
        var dao = new Mock<IMonsterDao>();
        var monster = MonsterDefinitionRules.Create(ThreatLevel.Low);
        monster.Name = "Test";
        monster.Description = "Definition";

        input.SetupSequence(m => m.ReadMenuKey(4)).Returns(2).Returns(4);
        dao.Setup(d => d.GetAllNonCoreMonsters()).Returns(new List<Monster> { monster });
        input.Setup(m => m.Selector(It.IsAny<List<Monster>>(), It.IsAny<Func<Monster, string>>(), It.IsAny<string>(),
            It.IsAny<Func<Monster, ConsoleColor>>())).Returns(monster);
        input.SetupSequence(m => m.DisplayEditMenu(It.IsAny<List<string>>())).Returns(4).Returns(8);
        input.Setup(m => m.GetEnumChoice<ThreatLevel>(It.IsAny<string>())).Returns(ThreatLevel.Boss);

        new MonsterManagement(output.Object, input.Object, dao.Object).Menu();

        Assert.AreEqual(ThreatLevel.Low, monster.ThreatLevel);
        Assert.AreEqual("Monster", monster.MonsterType);
        dao.Verify(d => d.UpdateMonster(monster), Times.Once);
    }

    [TestMethod]
    public void InventoryMenu_CancelAddition_DoesNotMutateOwnership()
    {
        // Arrange
        var input = new Mock<IInputManager>(MockBehavior.Strict);
        var output = new Mock<IOutputManager>();
        var playerDao = new Mock<IPlayerDao>(MockBehavior.Strict);
        var inventoryDao = new Mock<IInventoryDao>(MockBehavior.Strict);

        var player = CreatePlayer("Hero", CreateArchetype("Warrior", ArchetypeType.Martial), CreateInventory(100));
        player.Id = 10;

        var item = CreateItem("Sword", 1, 10, TestItemType.Weapon);
        item.Id = 20;

        var confirmation = $"adding [{item.Name}] (ID: {item.Id}) to [{player.Name}]";

        playerDao.Setup(d => d.GetPlayerById(player.Id)).Returns(player);
        inventoryDao.Setup(d => d.GetAvailableItems(player)).Returns([item]);

        input.SetupSequence(m => m.ReadMenuChoice(2, true))
            .Returns(1)
            .Returns(0)
            .Throws(new InvalidOperationException("Unexpected additional menu input."));

        input.Setup(m => m.Selector(
                It.IsAny<List<Item>>(),
                It.IsAny<Func<Item, string>>(),
                "Select an item to add to inventory",
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Returns(item);

        input.Setup(m => m.ConfirmAction(confirmation)).Returns(false);

        // Act
        new InventoryManagement(input.Object, output.Object, playerDao.Object, inventoryDao.Object).Menu(player);

        // Assert
        inventoryDao.Verify(d => d.AddItemToInventory(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        inventoryDao.Verify(d => d.UpdateInventory(It.IsAny<Inventory>()), Times.Never);

        inventoryDao.Verify(d => d.GetAvailableItems(player), Times.Once);
        playerDao.Verify(d => d.GetPlayerById(player.Id), Times.Once);

        input.Verify(m => m.ConfirmAction(confirmation), Times.Once);
        input.Verify(m => m.ReadMenuChoice(2, true), Times.Exactly(2));

        input.Verify(m => m.Selector(
            It.IsAny<List<Item>>(),
            It.IsAny<Func<Item, string>>(),
            "Select an item to add to inventory",
            It.IsAny<Func<Item, ConsoleColor>?>()), Times.Once);

        Assert.AreEqual(0, player.Inventory.Items.Count);
        Assert.IsNull(item.InventoryId);

        input.VerifyNoOtherCalls();
        playerDao.VerifyNoOtherCalls();
        inventoryDao.VerifyNoOtherCalls();
    }
}