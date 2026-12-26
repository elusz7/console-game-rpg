using ConsoleGameEntities.Models.Items;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.ItemFactoryTests.GenerateLootTests;

[TestClass]
public class AllocationTests : GenerateLootTestBase
{
    [DataTestMethod]
    [DataRow(1, 0)]
    [DataRow(2, 1)]
    [DataRow(4, 1)]
    [DataRow(5, 1)]
    [DataRow(6, 1)]
    [DataRow(7, 2)]
    [DataRow(9, 2)]
    [DataRow(10, 2)]
    [DataRow(14, 3)]
    [DataRow(18, 3)]
    [DataRow(20, 4)]
    [DataRow(30, 5)]
    [DataRow(50, 9)]
    public void EquipmentAllocation_ReturnsExpectedCount(
        int numMonsters,
        int expectedEquipmentCount)
    {
        // Arrange
        SetupAvailableItems(CreateWeapon("Test Weapon"));

        // Act
        var loot = _factory.GenerateLoot(
            1,
            numMonsters,
            false);

        // Assert
        Assert.AreEqual(expectedEquipmentCount, loot.Count);
        Assert.IsTrue(loot.All(item => item is Weapon));
    }

    [DataTestMethod]
    [DataRow(1, 0)]
    [DataRow(2, 0)]
    [DataRow(4, 0)]
    [DataRow(5, 0)]
    [DataRow(6, 0)]
    [DataRow(7, 1)]
    [DataRow(9, 1)]
    [DataRow(10, 1)]
    [DataRow(14, 1)]
    [DataRow(18, 1)]
    [DataRow(20, 1)]
    [DataRow(30, 2)]
    [DataRow(50, 3)]
    public void ConsumableAllocation_ReturnsExpectedCount(
        int numMonsters,
        int expectedConsumableCount)
    {
        // Arrange
        SetupAvailableItems(
            CreateConsumable("Test Consumable"));

        // Act
        var loot = _factory.GenerateLoot(
            1,
            numMonsters,
            false);

        // Assert
        Assert.AreEqual(expectedConsumableCount, loot.Count);
        Assert.IsTrue(loot.All(item => item is Consumable));
    }

    [DataTestMethod]
    [DataRow(2, 1, 0)]
    [DataRow(7, 2, 1)]
    [DataRow(10, 2, 1)]
    [DataRow(14, 3, 1)]
    [DataRow(18, 3, 1)]
    [DataRow(20, 4, 1)]
    [DataRow(30, 5, 2)]
    [DataRow(50, 9, 3)]
    public void AllCategoriesAvailable_ReturnsExpectedFunctionalLootCounts(
        int numMonsters,
        int expectedEquipmentCount,
        int expectedConsumableCount)
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon"),
            CreateArmor("Test Armor"),
            CreateConsumable("Test Consumable"),
            CreateValuable("Test Valuable"));

        // Act
        var loot = _factory.GenerateLoot(
            10,
            numMonsters,
            false);

        // Assert
        Assert.AreEqual(
            expectedEquipmentCount,
            loot.Count(item => item is Weapon or Armor));

        Assert.AreEqual(
            expectedConsumableCount,
            loot.OfType<Consumable>().Count());

        Assert.IsTrue(loot.OfType<Valuable>().Any());

        Assert.IsTrue(loot.Count <= numMonsters);
    }

    [TestMethod]
    public void OneMonster_DoesNotAllocateEquipmentOrConsumables()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon"),
            CreateArmor("Test Armor"),
            CreateConsumable("Test Consumable"),
            CreateValuable("Test Valuable"));

        // Act
        var loot = _factory.GenerateLoot(10, 1, false);

        // Assert
        Assert.AreEqual(1, loot.Count);

        Assert.AreEqual(
            0,
            loot.Count(item => item is Weapon or Armor));

        Assert.AreEqual(
            0,
            loot.OfType<Consumable>().Count());

        Assert.AreEqual(
            1,
            loot.OfType<Valuable>().Count());
    }
    
    [TestMethod]
    public void OnlyWeaponsAvailable_GeneratesWeapons()
    {
        // Arrange
        SetupAvailableItems(CreateWeapon("Test Weapon"));

        // Act
        var loot = _factory.GenerateLoot(1, 10, false);

        // Assert
        Assert.AreEqual(2, loot.Count);
        Assert.IsTrue(loot.All(item => item is Weapon));
    }

    [TestMethod]
    public void OnlyArmorAvailable_GeneratesArmor()
    {
        // Arrange
        SetupAvailableItems(CreateArmor("Test Armor"));

        // Act
        var loot = _factory.GenerateLoot(1, 10, false);

        // Assert
        Assert.AreEqual(2, loot.Count);
        Assert.IsTrue(loot.All(item => item is Armor));
    }

    [TestMethod]
    public void OnlyConsumablesAvailable_GeneratesConsumables()
    {
        // Arrange
        SetupAvailableItems(CreateConsumable("Test Consumable"));

        // Act
        var loot = _factory.GenerateLoot(1, 10, false);

        // Assert
        Assert.AreEqual(1, loot.Count);
        Assert.IsTrue(loot.All(item => item is Consumable));
    }
    
    [TestMethod]
    public void OnlyValuablesAvailable_GeneratesValuables()
    {
        // Arrange
        SetupAvailableItems(CreateValuable("Test Valuable"));

        // Act
        var loot = _factory.GenerateLoot(20, 10, false);

        // Assert
        Assert.AreEqual(10, loot.Count);
        Assert.IsTrue(loot.All(item => item is Valuable));
    }
    
    [TestMethod]
    public void EquipmentSelectionRollZero_SelectsWeapon()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon"),
            CreateArmor("Test Armor"));

        _randomProviderMock
            .Setup(r => r.Next(2))
            .Returns(0);

        // Act
        var loot = _factory.GenerateLoot(1, 10, false);

        // Assert
        Assert.AreEqual(2, loot.Count);

        Assert.AreEqual(
            2,
            loot.OfType<Weapon>().Count());

        Assert.AreEqual(
            0,
            loot.OfType<Armor>().Count());
    }

    [TestMethod]
    public void EquipmentSelectionRollOne_SelectsArmor()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon"),
            CreateArmor("Test Armor"));

        _randomProviderMock
            .Setup(r => r.Next(2))
            .Returns(1);

        // Act
        var loot = _factory.GenerateLoot(1, 10, false);

        // Assert
        Assert.AreEqual(2, loot.Count);

        Assert.AreEqual(
            0,
            loot.OfType<Weapon>().Count());

        Assert.AreEqual(
            2,
            loot.OfType<Armor>().Count());
    }
    
    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void NoValuablesAvailable_StillGeneratesFunctionalLoot(
        bool campaign)
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon"),
            CreateArmor("Test Armor"),
            CreateConsumable("Test Consumable"));

        // Act
        var loot = _factory.GenerateLoot(1, 10, campaign);

        // Assert
        Assert.AreEqual(3, loot.Count);

        Assert.AreEqual(
            2,
            loot.Count(item => item is Weapon or Armor));

        Assert.AreEqual(
            1,
            loot.OfType<Consumable>().Count());

        Assert.AreEqual(
            0,
            loot.OfType<Valuable>().Count());
    }
    
    [TestMethod]
    public void WeaponAndArmorAvailable_ReturnsOnlyAvailableCategories()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Test Weapon"),
            CreateArmor("Test Armor"));

        // Act
        var loot = _factory.GenerateLoot(1, 10, false);

        // Assert
        Assert.AreEqual(2, loot.Count);
        Assert.IsTrue(loot.All(item => item is Weapon or Armor));
    }
}