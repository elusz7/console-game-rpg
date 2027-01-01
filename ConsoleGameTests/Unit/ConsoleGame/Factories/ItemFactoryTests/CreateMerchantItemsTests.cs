using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.ItemFactoryTests;

[TestClass]
public class CreateMerchantItemsTests
{
    private Mock<IItemDao> _itemDaoMock = null!;
    private Mock<IRandomProvider> _randomProviderMock = null!;
    private readonly Mock<ILogger<ItemFactory>> _loggerMock = new();
    private ItemFactory _factory = null!;

    [TestInitialize]
    public void Setup()
    {
        _itemDaoMock = new Mock<IItemDao>();
        _randomProviderMock = new Mock<IRandomProvider>();

        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Debug)).Returns(true);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(false);

        _factory = new ItemFactory(_itemDaoMock.Object, _randomProviderMock.Object, _loggerMock.Object);

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(0.5);

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int _) => 0);

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);

        SetupAvailableItems();
    }

    //validate level

    [TestMethod]
    public void CreateMerchantItems_ZeroLevel_ThrowsArgumentOutOfRangeException()
    {
        // Act
        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.CreateMerchantItems(0));

        // Assert
        Assert.AreEqual("level", exception.ParamName);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(It.IsAny<int>()),
            Times.Never);

        _randomProviderMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(-5)]
    [DataRow(-100)]
    [DataRow(int.MinValue)]
    public void CreateMerchantItems_NegativeLevel_ThrowsArgumentOutOfRangeException(
        int level)
    {
        // Act
        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.CreateMerchantItems(level));

        // Assert
        Assert.AreEqual("level", exception.ParamName);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(It.IsAny<int>()),
            Times.Never);

        _randomProviderMock.VerifyNoOtherCalls();
    }

    // Available item categories

    [TestMethod]
    public void CreateMerchantItems_NoAvailableItems_ReturnsEmptyList()
    {
        // Arrange
        SetupAvailableItems();

        // Act
        var items = _factory.CreateMerchantItems(1);

        // Assert
        Assert.IsNotNull(items);
        Assert.AreEqual(0, items.Count);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(1),
            Times.Once);

        _randomProviderMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateMerchantItems_OnlyValuablesAvailable_ReturnsEmptyList()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Ruby"),
            CreateValuable("Emerald"),
            CreateValuable("Sapphire"),
            CreateValuable("Diamond"));

        // Act
        var items = _factory.CreateMerchantItems(1);

        // Assert
        Assert.IsNotNull(items);
        Assert.AreEqual(0, items.Count);

        _randomProviderMock.VerifyNoOtherCalls();

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(1),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(1, 1)]
    [DataRow(2, 2)]
    [DataRow(3, 3)]
    [DataRow(4, 3)]
    [DataRow(10, 3)]
    public void CreateMerchantItems_OnlyConsumablesAvailable_ReturnsUpToThreeConsumables(
        int availableCount,
        int expectedCount)
    {
        // Arrange
        var templates = Enumerable
            .Range(1, availableCount)
            .Select(i => CreateConsumable($"Potion {i}", (ConsumableType)((i - 1) % 3)))
            .ToArray<Item>();

        SetupAvailableItems(templates);

        // Act
        var items = _factory.CreateMerchantItems(1);

        // Assert
        Assert.AreEqual(expectedCount, items.Count);

        Assert.IsTrue(
            items.All(item => item is Consumable));

        Assert.AreEqual(
            items.Count,
            items.Select(item => item.Name).Distinct().Count());
    }

    [DataTestMethod]
    [DataRow(1, 1)]
    [DataRow(2, 2)]
    [DataRow(3, 3)]
    [DataRow(4, 3)]
    [DataRow(10, 3)]
    public void CreateMerchantItems_OnlyWeaponsAvailable_ReturnsUpToThreeWeapons(
        int availableCount,
        int expectedCount)
    {
        // Arrange
        var templates = Enumerable
            .Range(1, availableCount)
            .Select(i => CreateWeapon($"Weapon {i}"))
            .ToArray<Item>();

        SetupAvailableItems(templates);

        // Act
        var items = _factory.CreateMerchantItems(1);

        // Assert
        Assert.AreEqual(expectedCount, items.Count);

        Assert.IsTrue(
            items.All(item => item is Weapon));

        Assert.AreEqual(
            items.Count,
            items.Select(item => item.Name).Distinct().Count());
    }

    [DataTestMethod]
    [DataRow(1, 1)]
    [DataRow(2, 2)]
    [DataRow(3, 3)]
    [DataRow(4, 4)]
    [DataRow(5, 4)]
    [DataRow(10, 4)]
    public void CreateMerchantItems_OnlyArmorAvailable_ReturnsUpToFourArmorPieces(
        int availableCount,
        int expectedCount)
    {
        // Arrange
        var templates = Enumerable
            .Range(1, availableCount)
            .Select(i => CreateArmor($"Armor {i}"))
            .ToArray<Item>();

        SetupAvailableItems(templates);

        // Act
        var items = _factory.CreateMerchantItems(1);

        // Assert
        Assert.AreEqual(expectedCount, items.Count);

        Assert.IsTrue(
            items.All(item => item is Armor));

        Assert.AreEqual(
            items.Count,
            items.Select(item => item.Name).Distinct().Count());
    }

    [TestMethod]
    public void CreateMerchantItems_AllCategoriesAvailable_ReturnsMerchantStock()
    {
        // Arrange
        SetupAvailableItems(
            CreateConsumable("Health Potion"),
            CreateConsumable("Mana Potion", ConsumableType.Resource),
            CreateConsumable("Repair Kit", ConsumableType.Durability),
            CreateConsumable("Greater Health Potion"),
            CreateWeapon("Sword"),
            CreateWeapon("Staff", DamageType.Magical),
            CreateWeapon("Dagger"),
            CreateWeapon("Wand", DamageType.Magical),
            CreateArmor("Helmet", ArmorType.Head),
            CreateArmor("Chestplate"),
            CreateArmor("Gloves", ArmorType.Arms),
            CreateArmor("Boots", ArmorType.Legs),
            CreateArmor("Leather Armor"));

        // Act
        var items = _factory.CreateMerchantItems(1);

        // Assert
        Assert.AreEqual(10, items.Count);

        Assert.AreEqual(3, items.OfType<Consumable>().Count());
        Assert.AreEqual(3, items.OfType<Weapon>().Count());
        Assert.AreEqual(4, items.OfType<Armor>().Count());

        Assert.IsTrue(items.OfType<Weapon>().Any(w => w.DamageType == DamageType.Martial));
        Assert.IsTrue(items.OfType<Weapon>().Any(w => w.DamageType == DamageType.Magical));
        Assert.AreEqual(0, items.OfType<Valuable>().Count());
    }

    [TestMethod]
    public void CreateMerchantItems_MixedCategories_ExcludesValuables()
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Ruby"),
            CreateWeapon("Iron Sword"),
            CreateValuable("Emerald"),
            CreateArmor("Leather Armor"),
            CreateValuable("Sapphire"),
            CreateConsumable("Health Potion"),
            CreateValuable("Diamond"));

        // Act
        var items = _factory.CreateMerchantItems(1);

        // Assert
        Assert.AreEqual(3, items.Count);

        Assert.AreEqual(
            1,
            items.OfType<Weapon>().Count());

        Assert.AreEqual(
            1,
            items.OfType<Armor>().Count());

        Assert.AreEqual(
            1,
            items.OfType<Consumable>().Count());

        Assert.AreEqual(
            0,
            items.OfType<Valuable>().Count());

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Iron Sword",
                "Leather Armor",
                "Health Potion"
            },
            items.Select(item => item.Name).ToList());
    }

    // Weapon selection

    [TestMethod]
    public void CreateMerchantItems_IncludesMartialWeaponWhenAvailable()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Staff", DamageType.Magical),
            CreateWeapon("Wand", DamageType.Magical),
            CreateWeapon("Scepter", DamageType.Magical),
            CreateWeapon("Magic Orb", DamageType.Magical),
            CreateWeapon("Iron Sword"));

        // Act
        var weapons = _factory.CreateMerchantItems(1)
            .OfType<Weapon>()
            .ToList();

        // Assert
        Assert.AreEqual(3, weapons.Count);

        Assert.AreEqual(
            1,
            weapons.Count(w => w.DamageType == DamageType.Martial));

        Assert.AreEqual(
            2,
            weapons.Count(w => w.DamageType == DamageType.Magical));

        Assert.IsTrue(
            weapons.Any(w => w.Name == "Iron Sword"));
    }

    [TestMethod]
    public void CreateMerchantItems_IncludesMagicalWeaponWhenAvailable()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Sword"),
            CreateWeapon("Axe"),
            CreateWeapon("Dagger"),
            CreateWeapon("Spear"),
            CreateWeapon("Magic Staff", DamageType.Magical));

        // Act
        var weapons = _factory.CreateMerchantItems(1)
            .OfType<Weapon>()
            .ToList();

        // Assert
        Assert.AreEqual(3, weapons.Count);

        Assert.AreEqual(
            1,
            weapons.Count(w => w.DamageType == DamageType.Magical));

        Assert.AreEqual(
            2,
            weapons.Count(w => w.DamageType == DamageType.Martial));

        Assert.IsTrue(
            weapons.Any(w => w.Name == "Magic Staff"));
    }

    [TestMethod]
    public void CreateMerchantItems_SelectsUpToThreeWeapons()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Sword"),
            CreateWeapon("Axe"),
            CreateWeapon("Dagger"),
            CreateWeapon("Spear"),
            CreateWeapon("Staff", DamageType.Magical),
            CreateWeapon("Wand", DamageType.Magical),
            CreateWeapon("Scepter", DamageType.Magical),
            CreateWeapon("Magic Orb", DamageType.Magical));

        // Act
        var items = _factory.CreateMerchantItems(1);

        var weapons = items
            .OfType<Weapon>()
            .ToList();

        // Assert
        Assert.AreEqual(3, items.Count);
        Assert.AreEqual(3, weapons.Count);

        Assert.IsTrue(
            weapons.Any(w => w.DamageType == DamageType.Martial));

        Assert.IsTrue(
            weapons.Any(w => w.DamageType == DamageType.Magical));

        Assert.AreEqual(
            3,
            weapons.Select(w => w.Name).Distinct().Count());
    }

    [TestMethod]
    public void CreateMerchantItems_DoesNotDuplicateWeapons()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Iron Sword", id: 1),
            CreateWeapon("Iron Sword", id: 2),
            CreateWeapon("Magic Staff", DamageType.Magical, id: 3),
            CreateWeapon("Magic Staff", DamageType.Magical, id: 4),
            CreateWeapon("Steel Axe", id: 5),
            CreateWeapon("Steel Axe", id: 6));

        // Act
        var weapons = _factory.CreateMerchantItems(1)
            .OfType<Weapon>()
            .ToList();

        // Assert
        Assert.AreEqual(3, weapons.Count);
        Assert.AreEqual(weapons.Count, weapons.Select(w => w.Name).Distinct().Count());

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Iron Sword",
                "Magic Staff",
                "Steel Axe"
            },
            weapons.Select(w => w.Name).ToList());

        Assert.IsTrue(weapons.Any(w => w.DamageType == DamageType.Martial));
        Assert.IsTrue(weapons.Any(w => w.DamageType == DamageType.Magical));
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    public void CreateMerchantItems_FillsRemainingWeaponSlotsWhenPossible(DamageType remainingDamageType)
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Iron Sword"),
            CreateWeapon("Magic Staff", DamageType.Magical),
            CreateWeapon("Additional Weapon", remainingDamageType));

        // Act
        var weapons = _factory.CreateMerchantItems(1)
            .OfType<Weapon>()
            .ToList();

        // Assert
        Assert.AreEqual(3, weapons.Count);

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Iron Sword",
                "Magic Staff",
                "Additional Weapon"
            },
            weapons.Select(w => w.Name).ToList());

        Assert.AreEqual(
            2,
            weapons.Count(w =>
                w.DamageType == remainingDamageType));

        Assert.AreEqual(
            1,
            weapons.Count(w =>
                w.DamageType != remainingDamageType));

        Assert.AreEqual(
            3,
            weapons.Select(w => w.Name).Distinct().Count());
    }

    [DataTestMethod]
    [DataRow(1, 1)]
    [DataRow(2, 2)]
    [DataRow(3, 3)]
    [DataRow(5, 3)]
    public void CreateMerchantItems_OnlyMartialWeaponsAvailable_FillsWeaponSlots(int availableCount, int expectedCount)
    {
        // Arrange
        var templates = Enumerable
            .Range(1, availableCount)
            .Select(i => CreateWeapon(
                $"Martial Weapon {i}"))
            .ToArray<Item>();

        SetupAvailableItems(templates);

        // Act
        var items = _factory.CreateMerchantItems(1);

        var weapons = items
            .OfType<Weapon>()
            .ToList();

        // Assert
        Assert.AreEqual(expectedCount, items.Count);
        Assert.AreEqual(expectedCount, weapons.Count);

        Assert.IsTrue(
            weapons.All(w =>
                w.DamageType == DamageType.Martial));

        Assert.AreEqual(
            expectedCount,
            weapons.Select(w => w.Name).Distinct().Count());

        Assert.IsTrue(
            weapons.All(w =>
                templates.Any(t => t.Name == w.Name)));
    }

    [DataTestMethod]
    [DataRow(1, 1)]
    [DataRow(2, 2)]
    [DataRow(3, 3)]
    [DataRow(5, 3)]
    public void CreateMerchantItems_OnlyMagicalWeaponsAvailable_FillsWeaponSlots(
        int availableCount,
        int expectedCount)
    {
        // Arrange
        var templates = Enumerable
            .Range(1, availableCount)
            .Select(i => CreateWeapon(
                $"Magical Weapon {i}",
                DamageType.Magical))
            .ToArray<Item>();

        SetupAvailableItems(templates);

        // Act
        var items = _factory.CreateMerchantItems(1);

        var weapons = items
            .OfType<Weapon>()
            .ToList();

        // Assert
        Assert.AreEqual(expectedCount, items.Count);
        Assert.AreEqual(expectedCount, weapons.Count);

        Assert.IsTrue(
            weapons.All(w =>
                w.DamageType == DamageType.Magical));

        Assert.AreEqual(
            expectedCount,
            weapons.Select(w => w.Name).Distinct().Count());

        Assert.IsTrue(
            weapons.All(w =>
                templates.Any(t => t.Name == w.Name)));
    }

    [DataTestMethod]
    [DataRow(1, 1, 2)]
    [DataRow(1, 2, 3)]
    [DataRow(2, 1, 3)]
    [DataRow(2, 2, 3)]
    [DataRow(1, 10, 3)]
    [DataRow(10, 1, 3)]
    [DataRow(5, 5, 3)]
    [DataRow(10, 10, 3)]
    public void CreateMerchantItems_BothWeaponDamageTypesAvailable_GuaranteesBothTypes(
        int martialCount,
        int magicalCount,
        int expectedCount)
    {
        // Arrange
        var martialWeapons = Enumerable
            .Range(1, martialCount)
            .Select(i => CreateWeapon($"Martial Weapon {i}"));

        var magicalWeapons = Enumerable
            .Range(1, magicalCount)
            .Select(i => CreateWeapon(
                $"Magical Weapon {i}",
                DamageType.Magical));

        var templates = martialWeapons
            .Concat(magicalWeapons)
            .ToArray<Item>();

        SetupAvailableItems(templates);

        // Act
        var items = _factory.CreateMerchantItems(1);

        var weapons = items
            .OfType<Weapon>()
            .ToList();

        // Assert
        Assert.AreEqual(expectedCount, items.Count);
        Assert.AreEqual(expectedCount, weapons.Count);

        var selectedMartialCount = weapons.Count(w =>
            w.DamageType == DamageType.Martial);

        var selectedMagicalCount = weapons.Count(w =>
            w.DamageType == DamageType.Magical);

        Assert.IsTrue(
            selectedMartialCount >= 1,
            "Merchant must include at least one Martial weapon.");

        Assert.IsTrue(
            selectedMagicalCount >= 1,
            "Merchant must include at least one Magical weapon.");

        Assert.IsTrue(selectedMartialCount <= martialCount);
        Assert.IsTrue(selectedMagicalCount <= magicalCount);

        Assert.AreEqual(
            expectedCount,
            selectedMartialCount + selectedMagicalCount);

        Assert.AreEqual(
            expectedCount,
            weapons.Select(w => w.Name).Distinct().Count());

        Assert.IsTrue(
            weapons.All(w =>
                templates.Any(t =>
                    t.Name == w.Name && t is Weapon tW &&
                    tW.DamageType == w.DamageType)));
    }

    // Armor and consumables

    [TestMethod]
    public void CreateMerchantItems_SelectsUpToFourArmorPieces()
    {
        // Arrange
        SetupAvailableItems(
            CreateArmor("Armor 1"),
            CreateArmor("Armor 2"),
            CreateArmor("Armor 3"),
            CreateArmor("Armor 4"),
            CreateArmor("Armor 5"));

        // Act
        var items = _factory.CreateMerchantItems(1);

        // Assert
        Assert.AreEqual(4, items.OfType<Armor>().Count());
        Assert.AreEqual(4, items.Count);
    }

    [TestMethod]
    public void CreateMerchantItems_DoesNotDuplicateArmor()
    {
        // Arrange
        SetupAvailableItems(
            CreateArmor("Helmet", ArmorType.Head, id: 1),
            CreateArmor("Helmet", ArmorType.Head, id: 2),
            CreateArmor("Chestplate", id: 3),
            CreateArmor("Chestplate", id: 4),
            CreateArmor("Gloves", ArmorType.Arms, id: 5),
            CreateArmor("Gloves", ArmorType.Arms, id: 6),
            CreateArmor("Boots", ArmorType.Legs, id: 7),
            CreateArmor("Boots", ArmorType.Legs, id: 8));

        // Act
        var armor = _factory.CreateMerchantItems(1)
            .OfType<Armor>()
            .ToList();

        // Assert
        Assert.AreEqual(4, armor.Count);

        Assert.AreEqual(
            armor.Count,
            armor.Select(a => a.Name).Distinct().Count());

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Helmet",
                "Chestplate",
                "Gloves",
                "Boots"
            },
            armor.Select(a => a.Name).ToList());
    }

    [TestMethod]
    public void CreateMerchantItems_DoesNotDuplicateConsumables()
    {
        // Arrange
        SetupAvailableItems(
            CreateConsumable(
                "Health Potion", id: 1),
            CreateConsumable(
                "Health Potion", id: 2),
            CreateConsumable(
                "Mana Potion", ConsumableType.Resource, id: 3),
            CreateConsumable(
                "Mana Potion", ConsumableType.Resource, id: 4),
            CreateConsumable(
                "Repair Kit", ConsumableType.Durability, id: 5),
            CreateConsumable(
                "Repair Kit", ConsumableType.Durability, id: 6));

        // Act
        var consumables = _factory.CreateMerchantItems(1)
            .OfType<Consumable>()
            .ToList();

        // Assert
        Assert.AreEqual(3, consumables.Count);

        Assert.AreEqual(
            consumables.Count,
            consumables.Select(c => c.Name).Distinct().Count());

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Health Potion",
                "Mana Potion",
                "Repair Kit"
            },
            consumables.Select(c => c.Name).ToList());
    }

    [TestMethod]
    public void CreateMerchantItems_AllTemplatesHaveSameName_ReturnsOnePerCategory()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Iron Sword", id: 1),
            CreateWeapon("Iron Sword", id: 2),
            CreateWeapon("Iron Sword", id: 3),
            CreateWeapon("Iron Sword", id: 4),
            CreateArmor("Leather Armor", id: 5),
            CreateArmor("Leather Armor", id: 6),
            CreateArmor("Leather Armor", id: 7),
            CreateArmor("Leather Armor", id: 8),
            CreateArmor("Leather Armor", id: 9),
            CreateConsumable("Health Potion", id: 10),
            CreateConsumable("Health Potion", id: 11),
            CreateConsumable("Health Potion", id: 12),
            CreateConsumable("Health Potion", id: 13));

        // Act
        var items = _factory.CreateMerchantItems(1);

        // Assert
        Assert.AreEqual(3, items.Count);

        Assert.AreEqual(
            1,
            items.OfType<Weapon>().Count());

        Assert.AreEqual(
            1,
            items.OfType<Armor>().Count());

        Assert.AreEqual(
            1,
            items.OfType<Consumable>().Count());

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Iron Sword",
                "Leather Armor",
                "Health Potion"
            },
            items.Select(item => item.Name).ToList());

        _randomProviderMock.Verify(
            r => r.Next(0),
            Times.Never);
    }

    [DataTestMethod]
    [DataRow(ArmorType.Head)]
    [DataRow(ArmorType.Chest)]
    [DataRow(ArmorType.Arms)]
    [DataRow(ArmorType.Legs)]
    public void CreateMerchantItems_Armor_CanContainMultipleItemsOfSameArmorType(
        ArmorType armorType)
    {
        // Arrange
        SetupAvailableItems(
            CreateArmor("Armor 1", armorType),
            CreateArmor("Armor 2", armorType),
            CreateArmor("Armor 3", armorType),
            CreateArmor("Armor 4", armorType),
            CreateArmor("Armor 5", armorType));

        // Act
        var items = _factory.CreateMerchantItems(1);

        var armor = items
            .OfType<Armor>()
            .ToList();

        // Assert
        Assert.AreEqual(4, items.Count);
        Assert.AreEqual(4, armor.Count);

        Assert.IsTrue(
            armor.All(a => a.ArmorType == armorType));

        Assert.AreEqual(
            4,
            armor.Select(a => a.Name).Distinct().Count());
    }

    [TestMethod]
    public void CreateMerchantItems_SelectsUpToThreeConsumables()
    {
        // Arrange
        SetupAvailableItems(
            CreateConsumable("Potion 1"),
            CreateConsumable("Potion 2", ConsumableType.Resource),
            CreateConsumable("Potion 3", ConsumableType.Durability),
            CreateConsumable("Potion 4"),
            CreateConsumable("Potion 5"));

        // Act
        var items = _factory.CreateMerchantItems(1);

        // Assert
        Assert.AreEqual(3, items.OfType<Consumable>().Count());
        Assert.AreEqual(3, items.Count);
    }

    [DataTestMethod]
    [DataRow(ConsumableType.Health)]
    [DataRow(ConsumableType.Resource)]
    [DataRow(ConsumableType.Durability)]
    public void CreateMerchantItems_Consumables_SelectsOnlyOneItemPerConsumableType(
        ConsumableType consumableType)
    {
        // Arrange
        SetupAvailableItems(
            CreateConsumable("Consumable 1", consumableType),
            CreateConsumable("Consumable 2", consumableType),
            CreateConsumable("Consumable 3", consumableType),
            CreateConsumable("Consumable 4", consumableType),
            CreateConsumable("Consumable 5", consumableType));

        // Act
        var items = _factory.CreateMerchantItems(1);

        var consumables = items
            .OfType<Consumable>()
            .ToList();

        // Assert
        Assert.AreEqual(1, items.Count);
        Assert.AreEqual(1, consumables.Count);

        Assert.IsTrue(
            consumables.All(c =>
                c.ConsumableType == consumableType));

        Assert.AreEqual(
            1,
            consumables.Select(c => c.Name).Distinct().Count());
    }

    // Item creation

    [TestMethod]
    public void CreateMerchantItems_InsufficientTemplates_ReturnsAllAvailableTemplates()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Iron Sword"),
            CreateWeapon("Wooden Staff", DamageType.Magical),
            CreateArmor("Leather Helmet", ArmorType.Head),
            CreateArmor("Leather Chestplate"),
            CreateConsumable("Health Potion"),
            CreateConsumable("Mana Potion", ConsumableType.Resource));

        // Act
        var items = _factory.CreateMerchantItems(1);

        // Assert
        Assert.AreEqual(6, items.Count);

        Assert.AreEqual(
            2,
            items.OfType<Weapon>().Count());

        Assert.AreEqual(
            2,
            items.OfType<Armor>().Count());

        Assert.AreEqual(
            2,
            items.OfType<Consumable>().Count());

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Iron Sword",
                "Wooden Staff",
                "Leather Helmet",
                "Leather Chestplate",
                "Health Potion",
                "Mana Potion"
            },
            items.Select(item => item.Name).ToList());
    }

    [TestMethod]
    public void CreateMerchantItems_ReturnsCreatedItemsWithGeneratedStatsAndValue()
    {
        // Arrange
        const int level = 10;

        var weaponTemplate = CreateWeapon(
            "Test Weapon",
            requiredLevel: level);

        var armorTemplate = CreateArmor(
            "Test Armor",
            requiredLevel: level);

        var consumableTemplate = CreateConsumable(
            "Test Consumable",
            requiredLevel: level);

        SetupAvailableItems(
            weaponTemplate,
            armorTemplate,
            consumableTemplate);

        // Act
        var items = _factory.CreateMerchantItems(level);

        // Assert
        Assert.AreEqual(3, items.Count);

        var weapon = items.OfType<Weapon>().Single();
        var armor = items.OfType<Armor>().Single();
        var consumable = items.OfType<Consumable>().Single();

        Assert.AreNotSame(weaponTemplate, weapon);
        Assert.AreNotSame(armorTemplate, armor);
        Assert.AreNotSame(consumableTemplate, consumable);

        foreach (var item in items)
        {
            Assert.IsTrue(
                item.Value > 0M,
                $"Item {item.Name} has an invalid value.");

            Assert.IsTrue(
                item.Durability > 0,
                $"Item {item.Name} has invalid durability.");

            Assert.AreEqual(level, item.RequiredLevel);
        }

        Assert.IsTrue(weapon.AttackPower > 0);

        Assert.IsTrue(armor.DefensePower >= 0);
        Assert.IsTrue(armor.Resistance >= 0);

        Assert.IsTrue(
            armor.DefensePower + armor.Resistance > 0);

        Assert.IsTrue(consumable.Power > 0);
    }

    [TestMethod]
    public void CreateMerchantItems_GeneratedItems_AreNotCoreItems()
    {
        // Arrange
        var templates = new List<Item>
        {
            CreateWeapon("Iron Sword"),
            CreateWeapon("Magic Staff", DamageType.Magical),
            CreateArmor("Leather Armor"),
            CreateConsumable("Health Potion")
        };

        SetupAvailableItems(templates.ToArray());

        Assert.IsTrue(
            templates.All(item => item.IsCore));

        // Act
        var items = _factory.CreateMerchantItems(1);

        // Assert
        Assert.AreEqual(4, items.Count);

        foreach (var item in items)
        {
            Assert.IsFalse(
                item.IsCore,
                $"Generated merchant item {item.Name} is marked as core.");
        }

        Assert.IsTrue(
            templates.All(item => item.IsCore),
            "Core templates must retain their original core status.");
    }

    [TestMethod]
    public void CreateMerchantItems_GeneratedItems_DoNotRetainTemplateIds()
    {
        // Arrange
        var templates = new List<Item>
        {
            CreateWeapon(
                "Iron Sword",
                id: 101),

            CreateWeapon(
                "Magic Staff",
                DamageType.Magical,
                id: 102),

            CreateArmor(
                "Leather Armor",
                id: 103),

            CreateConsumable(
                "Health Potion",
                id: 104)
        };

        SetupAvailableItems(templates.ToArray());

        // Act
        var items = _factory.CreateMerchantItems(1);

        // Assert
        Assert.AreEqual(4, items.Count);

        foreach (var item in items)
        {
            var template = templates.Single(t => t.Name == item.Name);

            Assert.AreEqual(
                0,
                item.Id,
                $"Generated item {item.Name} inherited a template ID.");

            Assert.AreNotEqual(
                template.Id,
                item.Id);

            Assert.AreNotSame(template, item);
        }

        CollectionAssert.AreEqual(
            new List<int> { 101, 102, 103, 104 },
            templates.Select(item => item.Id).ToList());
    }

    [TestMethod]
    public void CreateMerchantItems_RepeatedGeneration_CreatesIndependentItems()
    {
        // Arrange
        const int level = 5;

        var templates = new List<Item>
        {
            CreateWeapon(
                "Iron Sword",
                requiredLevel: level),

            CreateWeapon(
                "Magic Staff",
                DamageType.Magical,
                requiredLevel: level),

            CreateArmor(
                "Leather Armor",
                requiredLevel: level),

            CreateConsumable(
                "Health Potion",
                requiredLevel: level)
        };

        SetupAvailableItems(templates.ToArray());

        // Act
        var firstStock = _factory.CreateMerchantItems(level);
        var secondStock = _factory.CreateMerchantItems(level);

        // Assert
        Assert.AreEqual(4, firstStock.Count);
        Assert.AreEqual(4, secondStock.Count);

        Assert.AreNotSame(firstStock, secondStock);

        foreach (var firstItem in firstStock)
        {
            var secondItem = secondStock.Single(item => item.Name == firstItem.Name);

            var template = templates.Single(item => item.Name == firstItem.Name);

            Assert.AreNotSame(template, firstItem);
            Assert.AreNotSame(template, secondItem);
            Assert.AreNotSame(firstItem, secondItem);

            // Capture the original state.
            var originalName = firstItem.Name;

            var secondValue = secondItem.Value;
            var secondDurability = secondItem.Durability;

            var templateValue = template.Value;
            var templateDurability = template.Durability;

            // Modify only the first generated item.
            firstItem.Name = $"Modified {originalName}";
            firstItem.Value = 99999M;
            firstItem.Durability = 0;

            // The second generated item remains unchanged.
            Assert.AreEqual(originalName, secondItem.Name);
            Assert.AreEqual(secondValue, secondItem.Value);
            Assert.AreEqual(secondDurability, secondItem.Durability);

            // The original template also remains unchanged.
            Assert.AreEqual(originalName, template.Name);
            Assert.AreEqual(templateValue, template.Value);
            Assert.AreEqual(templateDurability, template.Durability);
        }

        Assert.AreEqual(
            firstStock.Count + secondStock.Count,
            firstStock
                .Concat(secondStock)
                .Distinct(ReferenceEqualityComparer.Instance)
                .Count());

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Exactly(2));
    }

    [TestMethod]
    public void CreateMerchantItems_GeneratedItems_PreserveTemplateProperties()
    {
        // Arrange
        const int level = 10;

        var templates = new List<Item>
        {
            CreateWeapon(
                "Iron Sword",
                requiredLevel: 5,
                id: 101),

            CreateWeapon(
                "Magic Staff",
                DamageType.Magical,
                requiredLevel: 7,
                id: 102),

            CreateArmor(
                "Steel Helmet",
                ArmorType.Head,
                requiredLevel: 9,
                id: 103),

            CreateArmor(
                "Chainmail",
                requiredLevel: 7,
                id: 104),

            CreateConsumable(
                "Health Potion",
                requiredLevel: 5,
                id: 105),

            CreateConsumable(
                "Mana Potion",
                ConsumableType.Resource,
                requiredLevel: 9,
                id: 106),

            CreateConsumable(
                "Repair Kit",
                ConsumableType.Durability,
                requiredLevel: 7,
                id: 107)
        };

        // Give each template distinct base properties.
        for (int i = 0; i < templates.Count; i++)
        {
            templates[i].Description =
                $"Original description {i + 1}";

            templates[i].Weight =
                1M + i * 0.25M;
        }

        SetupAvailableItems(templates.ToArray());

        // Act
        var items = _factory.CreateMerchantItems(level);

        // Assert
        Assert.AreEqual(templates.Count, items.Count);

        foreach (var item in items)
        {
            var template = templates.Single(t => t.Name == item.Name);

            Assert.AreNotSame(template, item);

            Assert.AreEqual(template.GetType(), item.GetType());
            Assert.AreEqual(template.Name, item.Name);
            Assert.AreEqual(template.Description, item.Description);
            Assert.AreEqual(template.Weight, item.Weight);
            Assert.AreEqual(template.RequiredLevel, item.RequiredLevel);
            Assert.AreEqual(template.ItemType, item.ItemType);

            switch (template)
            {
                case Weapon weapon:
                {
                    Assert.IsInstanceOfType<Weapon>(item);

                    var generatedWeapon = (Weapon)item;

                    Assert.AreEqual(
                        weapon.DamageType,
                        generatedWeapon.DamageType);

                    break;
                }

                case Armor armor:
                {
                    Assert.IsInstanceOfType<Armor>(item);

                    var generatedArmor = (Armor)item;

                    Assert.AreEqual(
                        armor.ArmorType,
                        generatedArmor.ArmorType);

                    break;
                }

                case Consumable consumable:
                {
                    Assert.IsInstanceOfType<Consumable>(item);

                    var generatedConsumable = (Consumable)item;

                    Assert.AreEqual(
                        consumable.ConsumableType,
                        generatedConsumable.ConsumableType);

                    break;
                }
            }
        }
    }

    [TestMethod]
    public void CreateMerchantItems_DoesNotModifyCoreTemplates()
    {
        // Arrange
        const int level = 10;

        var weaponTemplate = CreateWeapon(
            "Original Weapon",
            DamageType.Magical,
            requiredLevel: level,
            id: 101);

        weaponTemplate.Description = "Original weapon description";
        weaponTemplate.Weight = 2.5M;
        weaponTemplate.AttackPower = 1;
        weaponTemplate.Durability = 1;
        weaponTemplate.Value = 1.25M;

        var armorTemplate = CreateArmor(
            "Original Armor",
            ArmorType.Head,
            requiredLevel: level,
            id: 102);

        armorTemplate.Description = "Original armor description";
        armorTemplate.Weight = 3.5M;
        armorTemplate.DefensePower = 1;
        armorTemplate.Resistance = 1;
        armorTemplate.Durability = 1;
        armorTemplate.Value = 1.50M;

        var consumableTemplate = CreateConsumable(
            "Original Consumable",
            ConsumableType.Resource,
            requiredLevel: level,
            id: 103);

        consumableTemplate.Description =
            "Original consumable description";

        consumableTemplate.Weight = 0.5M;
        consumableTemplate.Power = 1;
        consumableTemplate.Durability = 1;
        consumableTemplate.Value = 1.75M;

        var templates = new List<Item>
        {
            weaponTemplate,
            armorTemplate,
            consumableTemplate
        };

        // Capture common template properties before generation.
        var originalProperties = templates
            .Select(item => new
            {
                Template = item,
                item.Id,
                item.Name,
                item.Description,
                item.Weight,
                item.RequiredLevel,
                item.ItemType,
                item.Value,
                item.Durability,
                item.IsCore
            })
            .ToList();

        SetupAvailableItems(templates.ToArray());

        // Act
        var items = _factory.CreateMerchantItems(level);

        // Assert
        Assert.AreEqual(3, items.Count);

        // Verify that common template properties remain unchanged.
        foreach (var original in originalProperties)
        {
            var template = original.Template;

            Assert.AreEqual(original.Id, template.Id);
            Assert.AreEqual(original.Name, template.Name);
            Assert.AreEqual(original.Description, template.Description);
            Assert.AreEqual(original.Weight, template.Weight);
            Assert.AreEqual(original.RequiredLevel, template.RequiredLevel);
            Assert.AreEqual(original.ItemType, template.ItemType);
            Assert.AreEqual(original.Value, template.Value);
            Assert.AreEqual(original.Durability, template.Durability);
            Assert.AreEqual(original.IsCore, template.IsCore);
        }

        // Verify that weapon-specific properties remain unchanged.
        Assert.AreEqual(1, weaponTemplate.AttackPower);
        Assert.AreEqual(DamageType.Magical, weaponTemplate.DamageType);

        // Verify that armor-specific properties remain unchanged.
        Assert.AreEqual(1, armorTemplate.DefensePower);
        Assert.AreEqual(1, armorTemplate.Resistance);
        Assert.AreEqual(ArmorType.Head, armorTemplate.ArmorType);

        // Verify that consumable-specific properties remain unchanged.
        Assert.AreEqual(1, consumableTemplate.Power);

        Assert.AreEqual(
            ConsumableType.Resource,
            consumableTemplate.ConsumableType);

        // Verify that runtime stats were generated independently.
        var generatedWeapon = items.OfType<Weapon>().Single();
        var generatedArmor = items.OfType<Armor>().Single();
        var generatedConsumable = items.OfType<Consumable>().Single();

        Assert.AreNotSame(weaponTemplate, generatedWeapon);
        Assert.AreNotSame(armorTemplate, generatedArmor);
        Assert.AreNotSame(consumableTemplate, generatedConsumable);

        Assert.IsTrue(
            generatedWeapon.AttackPower > weaponTemplate.AttackPower);

        Assert.IsTrue(
            generatedArmor.DefensePower +
            generatedArmor.Resistance >
            armorTemplate.DefensePower +
            armorTemplate.Resistance);

        Assert.IsTrue(
            generatedConsumable.Power > consumableTemplate.Power);

        foreach (var item in items)
        {
            var template = templates.Single(t => t.Name == item.Name);

            Assert.IsTrue(item.Value > template.Value);
            Assert.IsTrue(item.Durability > template.Durability);

            Assert.IsFalse(item.IsCore);
            Assert.AreEqual(0, item.Id);
        }
    }

    [TestMethod]
    public void CreateMerchantItems_DoesNotModifyAvailableItemsCollection()
    {
        // Arrange
        const int level = 5;

        var availableItems = new List<Item>
        {
            CreateWeapon("Iron Sword", id: 1),
            CreateWeapon("Iron Sword", id: 2),

            CreateWeapon(
                "Magic Staff",
                DamageType.Magical,
                id: 3),

            CreateWeapon("Steel Axe", id: 4),
            CreateWeapon("Iron Spear", id: 5),

            CreateArmor("Helmet", id: 6),
            CreateArmor("Helmet", id: 7),
            CreateArmor("Chestplate", id: 8),
            CreateArmor("Gloves", id: 9),
            CreateArmor("Boots", id: 10),
            CreateArmor("Chainmail", id: 11),

            CreateConsumable("Health Potion", id: 12),
            CreateConsumable("Health Potion", id: 13),
            CreateConsumable("Mana Potion", ConsumableType.Resource, id: 14),
            CreateConsumable("Repair Kit", ConsumableType.Durability, id: 15),
            CreateConsumable("Greater Health Potion", id: 16),

            CreateValuable("Ruby", id: 17)
        };

        var originalItems = availableItems.ToList();

        // Return the exact collection instead of creating a copy.
        _itemDaoMock
            .Setup(d => d.GetItemsAvailableAtLevel(level))
            .Returns(availableItems);

        // Act
        var items = _factory.CreateMerchantItems(level);

        // Assert
        Assert.AreEqual(10, items.Count);

        Assert.AreEqual(
            3,
            items.OfType<Weapon>().Count());

        Assert.AreEqual(
            4,
            items.OfType<Armor>().Count());

        Assert.AreEqual(
            3,
            items.OfType<Consumable>().Count());

        Assert.AreEqual(
            originalItems.Count,
            availableItems.Count,
            "Merchant generation modified the DAO collection size.");

        CollectionAssert.AreEqual(
            originalItems,
            availableItems,
            "Merchant generation modified the DAO collection.");

        // Verify that the same references remain in the same order.
        for (int i = 0; i < originalItems.Count; i++)
        {
            Assert.AreSame(
                originalItems[i],
                availableItems[i],
                $"Template at index {i} was removed or replaced.");
        }

        Assert.IsTrue(
            availableItems.All(item => item.IsCore));

        // Generated merchant items must not reference core templates.
        foreach (var item in items)
        {
            Assert.IsFalse(
                availableItems.Any(template =>
                    ReferenceEquals(template, item)));
        }

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(15)]
    [DataRow(20)]
    [DataRow(25)]
    [DataRow(100)]
    public void CreateMerchantItems_RequestsItemsAvailableAtRequestedLevel(
        int expectedLevel)
    {
        // Arrange
        var weaponTemplate = CreateWeapon(
            "Level Appropriate Weapon",
            requiredLevel: expectedLevel);

        var armorTemplate = CreateArmor(
            "Level Appropriate Armor",
            requiredLevel: expectedLevel);

        var consumableTemplate = CreateConsumable(
            "Level Appropriate Consumable",
            requiredLevel: expectedLevel);

        // Only the expected floor level returns available items.
        _itemDaoMock
            .Setup(d => d.GetItemsAvailableAtLevel(expectedLevel))
            .Returns([
                weaponTemplate,
                armorTemplate,
                consumableTemplate
            ]);

        // Act
        var items = _factory.CreateMerchantItems(expectedLevel);

        // Assert
        Assert.AreEqual(3, items.Count);

        Assert.AreEqual(
            1,
            items.OfType<Weapon>().Count());

        Assert.AreEqual(
            1,
            items.OfType<Armor>().Count());

        Assert.AreEqual(
            1,
            items.OfType<Consumable>().Count());

        Assert.IsTrue(
            items.All(item =>
                item.RequiredLevel == expectedLevel));

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                weaponTemplate.Name,
                armorTemplate.Name,
                consumableTemplate.Name
            },
            items.Select(item => item.Name).ToList());

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(expectedLevel),
            Times.Once);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(It.IsAny<int>()),
            Times.Once);

        _itemDaoMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CreateMerchantItems_UsesRandomProviderForWeaponSelection()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Sword"),
            CreateWeapon("Axe"),
            CreateWeapon("Dagger"),
            CreateWeapon("Staff", DamageType.Magical),
            CreateWeapon("Wand", DamageType.Magical),
            CreateWeapon("Scepter", DamageType.Magical));

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int max) => max - 1);

        // Act
        var weapons = _factory.CreateMerchantItems(1)
            .OfType<Weapon>()
            .ToList();

        // Assert
        Assert.AreEqual(3, weapons.Count);

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Dagger",
                "Scepter",
                "Wand"
            },
            weapons.Select(w => w.Name).ToList());

        Assert.AreEqual(
            1,
            weapons.Count(w =>
                w.DamageType == DamageType.Martial));

        Assert.AreEqual(
            2,
            weapons.Count(w =>
                w.DamageType == DamageType.Magical));

        _randomProviderMock.Verify(
            r => r.Next(3),
            Times.Exactly(2));

        _randomProviderMock.Verify(
            r => r.Next(4),
            Times.Once);
    }

    [TestMethod]
    public void CreateMerchantItems_UsesRandomProviderForArmorSelection()
    {
        // Arrange
        SetupAvailableItems(
            CreateArmor("Armor 1", ArmorType.Head),
            CreateArmor("Armor 2"),
            CreateArmor("Armor 3", ArmorType.Arms),
            CreateArmor("Armor 4", ArmorType.Legs),
            CreateArmor("Armor 5", ArmorType.Head),
            CreateArmor("Armor 6"));

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int max) => max - 1);

        // Act
        var armor = _factory.CreateMerchantItems(1)
            .OfType<Armor>()
            .ToList();

        // Assert
        Assert.AreEqual(4, armor.Count);

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Armor 6",
                "Armor 5",
                "Armor 4",
                "Armor 3"
            },
            armor.Select(a => a.Name).ToList());

        Assert.IsFalse(
            armor.Any(a => a.Name == "Armor 1"));

        Assert.IsFalse(
            armor.Any(a => a.Name == "Armor 2"));

        _randomProviderMock.Verify(
            r => r.Next(6),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.Next(5),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.Next(4),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.Next(3),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.Next(0),
            Times.Never);
    }

    [TestMethod]
    public void CreateMerchantItems_UsesRandomProviderForConsumableSelection()
    {
        // Arrange
        SetupAvailableItems(
            CreateConsumable(
                "Health Potion"),
            CreateConsumable(
                "Mana Potion", ConsumableType.Resource),
            CreateConsumable(
                "Repair Kit", ConsumableType.Durability),
            CreateConsumable(
                "Greater Health Potion"),
            CreateConsumable(
                "Greater Mana Potion", ConsumableType.Resource));

        _randomProviderMock
            .Setup(r => r.Next(It.IsAny<int>()))
            .Returns((int max) => max - 1);

        // Act
        var consumables = _factory.CreateMerchantItems(1)
            .OfType<Consumable>()
            .ToList();

        // Assert
        Assert.AreEqual(3, consumables.Count);

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Greater Mana Potion",
                "Greater Health Potion",
                "Repair Kit"
            },
            consumables.Select(c => c.Name).ToList());

        Assert.IsFalse(
            consumables.Any(c =>
                c.Name == "Health Potion"));

        Assert.IsFalse(
            consumables.Any(c =>
                c.Name == "Mana Potion"));

        _randomProviderMock.Verify(
            r => r.Next(2),
            Times.Exactly(2));

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.Next(3),
            Times.Never);

        _randomProviderMock.Verify(
            r => r.Next(0),
            Times.Never);
    }


    // Test helpers

    private void SetupAvailableItems(params Item[] items)
    {
        _itemDaoMock
            .Setup(d => d.GetItemsAvailableAtLevel(It.IsAny<int>()))
            .Returns(items.ToList());
    }

    private Weapon CreateWeapon(
        string name,
        DamageType damageType = DamageType.Martial,
        int requiredLevel = 1,
        int id = 0)
    {
        return new Weapon(_randomProviderMock.Object)
        {
            Id = id,
            Name = name,
            Description = "Test weapon",
            Weight = 1M,
            RequiredLevel = requiredLevel,
            DamageType = damageType,
            ItemType = nameof(ItemType.Weapon),
            IsCore = true
        };
    }

    private Armor CreateArmor(
        string name,
        ArmorType armorType = ArmorType.Chest,
        int requiredLevel = 1,
        int id = 0)
    {
        return new Armor(_randomProviderMock.Object)
        {
            Id = id,
            Name = name,
            Description = "Test armor",
            Weight = 1M,
            RequiredLevel = requiredLevel,
            ArmorType = armorType,
            ItemType = nameof(ItemType.Armor),
            IsCore = true
        };
    }

    private Consumable CreateConsumable(
        string name,
        ConsumableType consumableType = ConsumableType.Health,
        int requiredLevel = 1,
        int id = 0)
    {
        return new Consumable(_randomProviderMock.Object)
        {
            Id = id,
            Name = name,
            Description = "Test consumable",
            Weight = 1M,
            RequiredLevel = requiredLevel,
            ConsumableType = consumableType,
            ItemType = nameof(ItemType.Consumable),
            IsCore = true
        };
    }

    private Valuable CreateValuable(
        string name,
        int requiredLevel = 1,
        int id = 0)
    {
        return new Valuable(_randomProviderMock.Object)
        {
            Id = id,
            Name = name,
            Description = "Test valuable",
            Weight = 1M,
            RequiredLevel = requiredLevel,
            ItemType = nameof(ItemType.Valuable),
            IsCore = true
        };
    }

    [TestMethod]
    [DataRow(ConsumableType.Health)]
    [DataRow(ConsumableType.Resource)]
    [DataRow(ConsumableType.Durability)]
    public void CreateMerchantItems_ConsumableSlotCreatesFreshRuntimeItemOnEveryRefresh(ConsumableType type)
    {
        var template = CreateConsumable("Supply", type, requiredLevel: 5, id: 101);
        template.Power = 1;
        template.Value = 1m;
        template.Durability = 1;
        SetupAvailableItems(template);

        var first = _factory.CreateMerchantItems(5).OfType<Consumable>().Single();
        var second = _factory.CreateMerchantItems(5).OfType<Consumable>().Single();

        Assert.AreNotSame(template, first);
        Assert.AreNotSame(template, second);
        Assert.AreNotSame(first, second);
        Assert.AreEqual(type, first.ConsumableType);
        Assert.AreEqual(type, second.ConsumableType);
        Assert.AreEqual(0, first.Id);
        Assert.AreEqual(0, second.Id);
        Assert.IsFalse(first.IsCore);
        Assert.IsFalse(second.IsCore);
        Assert.IsTrue(first.Power > 1);
        Assert.IsTrue(first.Value > 1m);
        Assert.IsTrue(first.Durability > 1);

        first.Power = 0;
        first.Durability = 0;
        Assert.IsTrue(second.Power > 1);
        Assert.IsTrue(second.Durability > 1);
        Assert.AreEqual(1, template.Power);
        Assert.AreEqual(1, template.Durability);
        Assert.AreEqual(101, template.Id);
        Assert.IsTrue(template.IsCore);
    }

    [TestMethod]
    public void CreateMerchantItems_OnlyHybridWeapons_FillsRemainingWeaponSlots()
    {
        SetupAvailableItems(CreateWeapon("Hybrid One", DamageType.Hybrid), CreateWeapon("Hybrid Two", DamageType.Hybrid), CreateWeapon("Hybrid Three", DamageType.Hybrid), CreateWeapon("Hybrid Four", DamageType.Hybrid));

        var weapons = _factory.CreateMerchantItems(5).OfType<Weapon>().ToList();

        Assert.AreEqual(3, weapons.Count);
        Assert.IsTrue(weapons.All(w => w.DamageType == DamageType.Hybrid));
        Assert.AreEqual(3, weapons.Select(w => w.Name).Distinct().Count());
    }

    [TestMethod]
    public void CreateMerchantItems_DaoFailure_PropagatesOriginalException()
    {
        var error = new InvalidOperationException("Stock lookup failed.");
        _itemDaoMock.Setup(d => d.GetItemsAvailableAtLevel(5)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.CreateMerchantItems(5)));
        _randomProviderMock.VerifyNoOtherCalls();
    }
}
