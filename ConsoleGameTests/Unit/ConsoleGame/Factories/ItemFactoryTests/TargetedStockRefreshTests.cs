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
public class TargetedStockRefreshTests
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
            .Returns(0);

        _randomProviderMock
            .Setup(r => r.Next(
                It.IsAny<int>(),
                It.IsAny<int>()))
            .Returns((int min, int _) => min);

        _itemDaoMock
            .Setup(d => d.GetItemsAvailableAtLevel(It.IsAny<int>()))
            .Returns([]);
    }

    private static Weapon CreateWeapon(
        int id,
        string name,
        DamageType damageType,
        int requiredLevel = 1)
    {
        return new Weapon
        {
            Id = id,
            Name = name,
            Description = "Test weapon",
            ItemType = nameof(ItemType.Weapon),
            RequiredLevel = requiredLevel,
            Weight = 1M,
            DamageType = damageType,
            IsCore = true
        };
    }

    private static Armor CreateArmor(
        int id,
        string name,
        ArmorType armorType,
        int requiredLevel = 1)
    {
        return new Armor
        {
            Id = id,
            Name = name,
            Description = "Test armor",
            ItemType = nameof(ItemType.Armor),
            RequiredLevel = requiredLevel,
            Weight = 1M,
            ArmorType = armorType,
            IsCore = true
        };
    }

    private static Consumable CreateConsumable(
        int id,
        string name,
        ConsumableType consumableType,
        int requiredLevel = 1)
    {
        return new Consumable
        {
            Id = id,
            Name = name,
            Description = "Test consumable",
            ItemType = nameof(ItemType.Consumable),
            RequiredLevel = requiredLevel,
            Weight = 1M,
            ConsumableType = consumableType,
            IsCore = true
        };
    }

    private static Valuable CreateValuable(
        int id,
        string name,
        int requiredLevel = 1)
    {
        return new Valuable
        {
            Id = id,
            Name = name,
            Description = "Test valuable",
            ItemType = nameof(ItemType.Valuable),
            RequiredLevel = requiredLevel,
            Weight = 1M,
            IsCore = true
        };
    }

    private void SetupAvailableItems(params Item[] items)
    {
        _itemDaoMock
            .Setup(d => d.GetItemsAvailableAtLevel(It.IsAny<int>()))
            .Returns(items.ToList());
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, DamageType.Magical)]
    [DataRow(DamageType.Magical, DamageType.Martial)]
    public void TargetedStockRefresh_Weapon_MatchesDamageType(
        DamageType expectedDamageType,
        DamageType incompatibleDamageType)
    {
        // Arrange
        const int level = 5;

        var purchasedWeapon = CreateWeapon(
            0, "Purchased Weapon", expectedDamageType);

        purchasedWeapon.IsCore = false;

        var incompatibleWeapon = CreateWeapon(
            1, "Incompatible Weapon", incompatibleDamageType);

        var compatibleWeapon = CreateWeapon(
            2, "Compatible Weapon", expectedDamageType);

        // Incompatible weapon deliberately appears first.
        SetupAvailableItems(
            incompatibleWeapon,
            compatibleWeapon);

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedWeapon, level);

        // Assert
        Assert.IsNotNull(result);
        Assert.IsInstanceOfType<Weapon>(result);

        var replacement = (Weapon)result;

        Assert.AreEqual(
            expectedDamageType,
            replacement.DamageType);

        Assert.AreEqual(
            compatibleWeapon.Name,
            replacement.Name);

        Assert.AreNotSame(
            compatibleWeapon,
            replacement);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.Next(2),
            Times.Never);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, DamageType.Magical)]
    [DataRow(DamageType.Magical, DamageType.Martial)]
    public void TargetedStockRefresh_Weapon_NoMatchingDamageType_ReturnsNull(
        DamageType purchasedDamageType,
        DamageType availableDamageType)
    {
        // Arrange
        const int level = 5;

        var purchasedWeapon = CreateWeapon(
            0, "Purchased Weapon", purchasedDamageType);

        purchasedWeapon.IsCore = false;

        SetupAvailableItems(
            CreateWeapon(
                1, "Incompatible Weapon One", availableDamageType),
            CreateWeapon(
                2, "Incompatible Weapon Two", availableDamageType));

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedWeapon, level);

        // Assert
        Assert.IsNull(result);

        _randomProviderMock.Verify(
            r => r.Next(It.IsAny<int>()),
            Times.Never);

        _randomProviderMock.Verify(
            r => r.NextDouble(),
            Times.Never);

        _randomProviderMock.Verify(
            r => r.Next(It.IsAny<int>(), It.IsAny<int>()),
            Times.Never);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(100)]
    [DataRow(999)]
    public void TargetedStockRefresh_Weapon_AlternativeSameDamageType_PrefersDifferentTemplate(
        int purchasedId)
    {
        // Arrange
        const int level = 5;

        var purchasedWeapon = CreateWeapon(
            purchasedId, "Iron Sword", DamageType.Martial);

        purchasedWeapon.IsCore = false;

        var originalTemplate = CreateWeapon(
            1, "Iron Sword", DamageType.Martial);

        var magicalWeapon = CreateWeapon(
            2, "Magic Staff", DamageType.Magical);

        var alternativeMartialWeapon = CreateWeapon(
            3, "Steel Axe", DamageType.Martial);

        // Original template appears first.
        SetupAvailableItems(
            originalTemplate,
            magicalWeapon,
            alternativeMartialWeapon);

        // Verify test scenario.
        Assert.AreNotEqual(
            purchasedWeapon.Id,
            originalTemplate.Id);

        Assert.AreEqual(
            purchasedWeapon.Name,
            originalTemplate.Name);

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedWeapon, level);

        // Assert
        Assert.IsNotNull(result);
        Assert.IsInstanceOfType<Weapon>(result);

        var replacement = (Weapon)result;

        Assert.AreEqual(
            DamageType.Martial,
            replacement.DamageType);

        Assert.AreEqual(
            alternativeMartialWeapon.Name,
            replacement.Name);

        Assert.AreNotEqual(
            purchasedWeapon.Name,
            replacement.Name);

        Assert.AreNotSame(
            alternativeMartialWeapon,
            replacement);

        Assert.AreEqual(0, replacement.Id);
        Assert.IsFalse(replacement.IsCore);

        Assert.IsTrue(replacement.AttackPower > 0);
        Assert.IsTrue(replacement.Durability > 0);
        Assert.IsTrue(replacement.Value > 0M);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.Next(2),
            Times.Never);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Once);
    }

    [TestMethod]
    public void TargetedStockRefresh_NullItem_ThrowsArgumentNullException()
    {
        // Act
        var exception =
            Assert.ThrowsException<ArgumentNullException>(() => _factory.TargetedStockRefresh(null!, 5));

        // Assert
        Assert.AreEqual("soldItem", exception.ParamName);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(It.IsAny<int>()),
            Times.Never);

        _randomProviderMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-100)]
    [DataRow(int.MinValue)]
    public void TargetedStockRefresh_InvalidLevel_ThrowsArgumentOutOfRangeException(
        int level)
    {
        // Arrange
        var purchasedWeapon = CreateWeapon(
            0, "Purchased Weapon", DamageType.Martial);

        purchasedWeapon.IsCore = false;

        // Act
        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.TargetedStockRefresh(
                purchasedWeapon, level));

        // Assert
        Assert.AreEqual("level", exception.ParamName);
        Assert.AreEqual(level, exception.ActualValue);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(It.IsAny<int>()),
            Times.Never);

        _randomProviderMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TargetedStockRefresh_NoAvailableItems_ReturnsNull()
    {
        // Arrange
        const int level = 5;

        var purchasedWeapon = CreateWeapon(
            0, "Purchased Weapon", DamageType.Martial);

        purchasedWeapon.IsCore = false;

        SetupAvailableItems();

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedWeapon, level);

        // Assert
        Assert.IsNull(result);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Once);

        _randomProviderMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Consumable)]
    public void TargetedStockRefresh_NoMatchingCategory_ReturnsNull(
        ItemType purchasedItemType)
    {
        // Arrange
        const int level = 5;

        Item purchasedItem = purchasedItemType switch
        {
            ItemType.Weapon => CreateWeapon(
                0, "Purchased Weapon", DamageType.Martial),

            ItemType.Armor => CreateArmor(
                0, "Purchased Armor", ArmorType.Chest),

            ItemType.Consumable => CreateConsumable(
                0, "Purchased Consumable", ConsumableType.Health),

            _ => throw new ArgumentOutOfRangeException(
                nameof(purchasedItemType))
        };

        purchasedItem.IsCore = false;

        var templates = new List<Item>
        {
            CreateWeapon(
                1, "Available Weapon", DamageType.Martial),

            CreateArmor(
                2, "Available Armor", ArmorType.Head),

            CreateConsumable(
                3, "Available Consumable", ConsumableType.Resource),

            CreateValuable(
                4, "Available Valuable")
        };

        var incompatibleTemplates = templates
            .Where(item =>
                item.ItemType != purchasedItem.ItemType)
            .ToArray();

        SetupAvailableItems(incompatibleTemplates);

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedItem, level);

        // Assert
        Assert.IsNull(result);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Once);

        _randomProviderMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TargetedStockRefresh_Armor_ReturnsArmor()
    {
        // Arrange
        const int level = 5;

        var purchasedArmor = CreateArmor(
            0, "Purchased Armor", ArmorType.Chest);

        purchasedArmor.IsCore = false;

        var armorTemplate = CreateArmor(
            1, "Available Armor", ArmorType.Chest);

        SetupAvailableItems(
            CreateWeapon(2, "Test Weapon", DamageType.Martial),
            CreateConsumable(3, "Test Consumable", ConsumableType.Health),
            CreateValuable(4, "Test Valuable"),
            armorTemplate);

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedArmor, level);

        // Assert
        Assert.IsNotNull(result);
        Assert.IsInstanceOfType<Armor>(result);

        Assert.AreEqual(
            armorTemplate.Name,
            result.Name);

        Assert.AreNotSame(armorTemplate, result);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(ArmorType.Head, ArmorType.Chest)]
    [DataRow(ArmorType.Chest, ArmorType.Arms)]
    [DataRow(ArmorType.Arms, ArmorType.Legs)]
    [DataRow(ArmorType.Legs, ArmorType.Head)]
    public void TargetedStockRefresh_Armor_CanReturnDifferentArmorType(
        ArmorType purchasedArmorType,
        ArmorType replacementArmorType)
    {
        // Arrange
        const int level = 5;

        var purchasedArmor = CreateArmor(
            0, "Purchased Armor", purchasedArmorType);

        purchasedArmor.IsCore = false;

        var originalTemplate = CreateArmor(
            1, "Purchased Armor", purchasedArmorType);

        var alternativeTemplate = CreateArmor(
            2, "Alternative Armor", replacementArmorType);

        SetupAvailableItems(
            originalTemplate,
            alternativeTemplate);

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedArmor, level);

        // Assert
        Assert.IsNotNull(result);
        Assert.IsInstanceOfType<Armor>(result);

        var replacement = (Armor)result;

        Assert.AreEqual(
            replacementArmorType,
            replacement.ArmorType);

        Assert.AreNotEqual(
            purchasedArmorType,
            replacement.ArmorType);

        Assert.AreEqual(
            alternativeTemplate.Name,
            replacement.Name);

        Assert.AreNotSame(
            alternativeTemplate,
            replacement);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);
    }

    [TestMethod]
    public void TargetedStockRefresh_Consumable_ReturnsConsumable()
    {
        // Arrange
        const int level = 5;

        var purchasedConsumable = CreateConsumable(
            0, "Purchased Consumable", ConsumableType.Health);

        purchasedConsumable.IsCore = false;

        var consumableTemplate = CreateConsumable(
            1, "Available Consumable", ConsumableType.Health);

        SetupAvailableItems(
            CreateWeapon(2, "Test Weapon", DamageType.Martial),
            CreateArmor(3, "Test Armor", ArmorType.Chest),
            CreateValuable(4, "Test Valuable"),
            consumableTemplate);

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedConsumable, level);

        // Assert
        Assert.IsNotNull(result);
        Assert.IsInstanceOfType<Consumable>(result);

        Assert.AreEqual(
            consumableTemplate.Name,
            result.Name);

        Assert.AreNotSame(consumableTemplate, result);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(ConsumableType.Health, ConsumableType.Resource)]
    [DataRow(ConsumableType.Health, ConsumableType.Durability)]
    [DataRow(ConsumableType.Resource, ConsumableType.Health)]
    [DataRow(ConsumableType.Resource, ConsumableType.Durability)]
    [DataRow(ConsumableType.Durability, ConsumableType.Health)]
    [DataRow(ConsumableType.Durability, ConsumableType.Resource)]
    public void TargetedStockRefresh_Consumable_DifferentTypeAlternative_FallsBackToOriginalType(
        ConsumableType purchasedConsumableType,
        ConsumableType replacementConsumableType)
    {
        // Arrange
        const int level = 5;

        var purchasedConsumable = CreateConsumable(
            0, "Purchased Consumable", purchasedConsumableType);

        purchasedConsumable.IsCore = false;

        var originalTemplate = CreateConsumable(
            1, "Purchased Consumable", purchasedConsumableType);

        var alternativeTemplate = CreateConsumable(
            2, "Alternative Consumable", replacementConsumableType);

        SetupAvailableItems(
            originalTemplate,
            alternativeTemplate);

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedConsumable, level);

        // Assert
        Assert.IsNotNull(result);
        Assert.IsInstanceOfType<Consumable>(result);

        var replacement = (Consumable)result;

        Assert.AreEqual(
            purchasedConsumableType,
            replacement.ConsumableType);

        Assert.AreNotEqual(
            replacementConsumableType,
            replacement.ConsumableType);

        Assert.AreEqual(
            originalTemplate.Name,
            replacement.Name);

        Assert.AreNotSame(
            originalTemplate,
            replacement);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Consumable)]
    public void TargetedStockRefresh_DifferentNameAvailable_SelectsAlternative(
        ItemType itemType)
    {
        // Arrange
        const int level = 5;

        Item purchasedItem = itemType switch
        {
            ItemType.Armor => CreateArmor(
                0, "Original Item", ArmorType.Chest),

            ItemType.Consumable => CreateConsumable(
                0, "Original Item", ConsumableType.Health),

            _ => throw new ArgumentOutOfRangeException(
                nameof(itemType))
        };

        purchasedItem.IsCore = false;

        Item originalTemplate = itemType switch
        {
            ItemType.Armor => CreateArmor(
                1, "Original Item", ArmorType.Chest),

            ItemType.Consumable => CreateConsumable(
                1, "Original Item", ConsumableType.Health),

            _ => throw new ArgumentOutOfRangeException(
                nameof(itemType))
        };

        Item duplicateTemplate = itemType switch
        {
            ItemType.Armor => CreateArmor(
                2, "Original Item", ArmorType.Chest),

            ItemType.Consumable => CreateConsumable(
                2, "Original Item", ConsumableType.Health),

            _ => throw new ArgumentOutOfRangeException(
                nameof(itemType))
        };

        Item alternativeTemplate = itemType switch
        {
            ItemType.Armor => CreateArmor(
                3, "Alternative Item", ArmorType.Chest),

            ItemType.Consumable => CreateConsumable(
                3, "Alternative Item", ConsumableType.Health),

            _ => throw new ArgumentOutOfRangeException(
                nameof(itemType))
        };

        SetupAvailableItems(
            originalTemplate,
            duplicateTemplate,
            alternativeTemplate);

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedItem, level);

        // Assert
        Assert.IsNotNull(result);

        Assert.AreEqual(
            purchasedItem.ItemType,
            result.ItemType);

        Assert.AreEqual(
            alternativeTemplate.Name,
            result.Name);

        Assert.AreNotEqual(
            purchasedItem.Name,
            result.Name);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.Next(2),
            Times.Never);

        _randomProviderMock.Verify(
            r => r.Next(3),
            Times.Never);
    }

    [TestMethod]
    public void TargetedStockRefresh_DifferentNameWithSameId_SelectsAlternative()
    {
        // Arrange
        const int level = 5;

        var purchasedWeapon = CreateWeapon(
            100, "Iron Sword", DamageType.Martial);

        purchasedWeapon.IsCore = false;

        var originalTemplate = CreateWeapon(
            1, "Iron Sword", DamageType.Martial);

        var alternativeTemplate = CreateWeapon(
            100, "Steel Axe", DamageType.Martial);

        SetupAvailableItems(
            originalTemplate,
            alternativeTemplate);

        // Verify the test scenario.
        Assert.AreEqual(
            purchasedWeapon.Id,
            alternativeTemplate.Id);

        Assert.AreNotEqual(
            purchasedWeapon.Name,
            alternativeTemplate.Name);

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedWeapon, level);

        // Assert
        Assert.IsNotNull(result);
        Assert.IsInstanceOfType<Weapon>(result);

        Assert.AreEqual(
            alternativeTemplate.Name,
            result.Name);

        Assert.AreNotEqual(
            purchasedWeapon.Name,
            result.Name);

        Assert.AreEqual(0, result.Id);

        Assert.AreNotSame(
            alternativeTemplate,
            result);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Consumable)]
    public void TargetedStockRefresh_OnlySameNameAvailable_ReturnsSameTemplate(
        ItemType itemType)
    {
        // Arrange
        const int level = 5;

        Item purchasedItem = itemType switch
        {
            ItemType.Weapon => CreateWeapon(
                0, "Original Item", DamageType.Martial),

            ItemType.Armor => CreateArmor(
                0, "Original Item", ArmorType.Chest),

            ItemType.Consumable => CreateConsumable(
                0, "Original Item", ConsumableType.Health),

            _ => throw new ArgumentOutOfRangeException(
                nameof(itemType))
        };

        purchasedItem.IsCore = false;

        Item originalTemplate = itemType switch
        {
            ItemType.Weapon => CreateWeapon(
                1, "Original Item", DamageType.Martial),

            ItemType.Armor => CreateArmor(
                1, "Original Item", ArmorType.Chest),

            ItemType.Consumable => CreateConsumable(
                1, "Original Item", ConsumableType.Health),

            _ => throw new ArgumentOutOfRangeException(
                nameof(itemType))
        };

        SetupAvailableItems(originalTemplate);

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedItem, level);

        // Assert
        Assert.IsNotNull(result);

        Assert.AreEqual(
            purchasedItem.Name,
            result.Name);

        Assert.AreEqual(
            purchasedItem.ItemType,
            result.ItemType);

        Assert.AreEqual(
            purchasedItem.GetType(),
            result.GetType());

        Assert.AreNotSame(
            purchasedItem,
            result);

        Assert.AreNotSame(
            originalTemplate,
            result);

        Assert.AreEqual(0, result.Id);
        Assert.IsFalse(result.IsCore);

        Assert.IsTrue(result.Value > 0M);
        Assert.IsTrue(result.Durability > 0);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(0, "Steel Axe")]
    [DataRow(1, "Iron Spear")]
    [DataRow(2, "War Hammer")]
    public void TargetedStockRefresh_MultipleAlternatives_UsesRandomProvider(
        int selectedIndex,
        string expectedName)
    {
        // Arrange
        const int level = 5;

        var purchasedWeapon = CreateWeapon(
            0, "Iron Sword", DamageType.Martial);

        purchasedWeapon.IsCore = false;

        SetupAvailableItems(
            CreateWeapon(
                1, "Iron Sword", DamageType.Martial),
            CreateWeapon(
                2, "Magic Staff", DamageType.Magical),
            CreateWeapon(
                3, "Steel Axe", DamageType.Martial),
            CreateArmor(
                4, "Test Armor", ArmorType.Chest),
            CreateWeapon(
                5, "Iron Spear", DamageType.Martial),
            CreateConsumable(
                6, "Test Consumable", ConsumableType.Health),
            CreateWeapon(
                7, "War Hammer", DamageType.Martial));

        _randomProviderMock
            .Setup(r => r.Next(3))
            .Returns(selectedIndex);

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedWeapon, level);

        // Assert
        Assert.IsNotNull(result);
        Assert.IsInstanceOfType<Weapon>(result);

        var replacement = (Weapon)result;

        Assert.AreEqual(
            expectedName,
            replacement.Name);

        Assert.AreEqual(
            DamageType.Martial,
            replacement.DamageType);

        Assert.AreNotEqual(
            purchasedWeapon.Name,
            replacement.Name);

        _randomProviderMock.Verify(
            r => r.Next(3),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.Next(4),
            Times.Never);

        _randomProviderMock.Verify(
            r => r.Next(7),
            Times.Never);
    }

    [DataTestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Consumable)]
    public void TargetedStockRefresh_GeneratedItem_IsNewInstance(
        ItemType itemType)
    {
        // Arrange
        const int level = 5;

        Item template = itemType switch
        {
            ItemType.Weapon => CreateWeapon(
                101, "Test Weapon", DamageType.Martial, level),

            ItemType.Armor => CreateArmor(
                101, "Test Armor", ArmorType.Chest, level),

            ItemType.Consumable => CreateConsumable(
                101, "Test Consumable", ConsumableType.Health, level),

            _ => throw new ArgumentOutOfRangeException(
                nameof(itemType))
        };

        SetupAvailableItems(template);

        // Act
        var firstReplacement = _factory.TargetedStockRefresh(
            template, level);

        var secondReplacement = _factory.TargetedStockRefresh(
            template, level);

        // Assert
        Assert.IsNotNull(firstReplacement);
        Assert.IsNotNull(secondReplacement);

        Assert.AreNotSame(template, firstReplacement);
        Assert.AreNotSame(template, secondReplacement);
        Assert.AreNotSame(firstReplacement, secondReplacement);

        Assert.AreEqual(0, firstReplacement.Id);
        Assert.AreEqual(0, secondReplacement.Id);

        Assert.AreEqual(template.Name, firstReplacement.Name);
        Assert.AreEqual(template.Name, secondReplacement.Name);

        Assert.AreEqual(template.GetType(), firstReplacement.GetType());
        Assert.AreEqual(template.GetType(), secondReplacement.GetType());

        var originalTemplateValue = template.Value;
        var secondReplacementValue = secondReplacement.Value;

        // Modifying one generated item must not affect
        // the original template or another generated item.
        firstReplacement.Name = "Modified Item";
        firstReplacement.Value = 9999M;
        firstReplacement.Durability = 0;

        Assert.AreNotEqual(
            firstReplacement.Name,
            secondReplacement.Name);

        Assert.AreNotEqual(
            firstReplacement.Name,
            template.Name);

        Assert.AreEqual(
            originalTemplateValue,
            template.Value);

        Assert.AreEqual(
            secondReplacementValue,
            secondReplacement.Value);

        Assert.IsTrue(secondReplacement.Durability > 0);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Exactly(2));
    }

    [DataTestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Consumable)]
    public void TargetedStockRefresh_GeneratedItem_IsNotCore(
        ItemType itemType)
    {
        // Arrange
        const int level = 5;

        Item template = itemType switch
        {
            ItemType.Weapon => CreateWeapon(
                101, "Test Weapon", DamageType.Martial, level),

            ItemType.Armor => CreateArmor(
                101, "Test Armor", ArmorType.Chest, level),

            ItemType.Consumable => CreateConsumable(
                101, "Test Consumable", ConsumableType.Health, level),

            _ => throw new ArgumentOutOfRangeException(
                nameof(itemType))
        };

        SetupAvailableItems(template);

        Assert.IsTrue(template.IsCore);

        // Act
        var result = _factory.TargetedStockRefresh(
            template, level);

        // Assert
        Assert.IsNotNull(result);

        Assert.IsFalse(
            result.IsCore,
            "Generated merchant items must not be core items.");

        Assert.IsTrue(
            template.IsCore,
            "The original template must remain a core item.");

        Assert.AreEqual(101, template.Id);
        Assert.AreEqual(0, result.Id);

        Assert.AreNotSame(template, result);

        Assert.AreEqual(template.ItemType, result.ItemType);
        Assert.AreEqual(template.GetType(), result.GetType());

        Assert.IsTrue(result.Value > 0M);
        Assert.IsTrue(result.Durability > 0);
    }

    [DataTestMethod]
    [DataRow(1, 1)]
    [DataRow(5, 1)]
    [DataRow(10, 5)]
    [DataRow(15, 11)]
    [DataRow(20, 15)]
    [DataRow(20, 19)]
    public void TargetedStockRefresh_RequestsItemsAtCurrentFloorLevel(
        int floorLevel,
        int purchasedItemLevel)
    {
        // Arrange
        var purchasedWeapon = CreateWeapon(
            0,
            "Purchased Weapon",
            DamageType.Martial,
            purchasedItemLevel);

        purchasedWeapon.IsCore = false;

        var replacementTemplate = CreateWeapon(
            101,
            "Replacement Weapon",
            DamageType.Martial,
            floorLevel);

        // Only the requested floor level returns items.
        _itemDaoMock
            .Setup(d => d.GetItemsAvailableAtLevel(floorLevel))
            .Returns(new List<Item>
            {
                replacementTemplate
            });

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedWeapon, floorLevel);

        // Assert
        Assert.IsNotNull(result);

        Assert.AreEqual(
            replacementTemplate.Name,
            result.Name);

        Assert.AreEqual(
            floorLevel,
            result.RequiredLevel);

        Assert.AreEqual(
            purchasedItemLevel,
            purchasedWeapon.RequiredLevel);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(floorLevel),
            Times.Once);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(It.IsAny<int>()),
            Times.Once);

        if (purchasedItemLevel != floorLevel)
        {
            _itemDaoMock.Verify(
                d => d.GetItemsAvailableAtLevel(purchasedItemLevel),
                Times.Never);
        }
    }

    [DataTestMethod]
    [DataRow(ItemType.Weapon)]
    [DataRow(ItemType.Armor)]
    [DataRow(ItemType.Consumable)]
    public void TargetedStockRefresh_DoesNotModifyCoreTemplate(
        ItemType itemType)
    {
        // Arrange
        const int level = 10;

        Item template = itemType switch
        {
            ItemType.Weapon => CreateWeapon(
                101, "Test Weapon", DamageType.Magical, level),

            ItemType.Armor => CreateArmor(
                101, "Test Armor", ArmorType.Head, level),

            ItemType.Consumable => CreateConsumable(
                101, "Test Consumable", ConsumableType.Resource, level),

            _ => throw new ArgumentOutOfRangeException(
                nameof(itemType))
        };

        template.Description = "Original template description.";
        template.Weight = 2.5M;
        template.Value = 1M;
        template.Durability = 1;

        // Set deliberately low stats to distinguish
        // template values from generated runtime values.
        switch (template)
        {
            case Weapon weapon:
                weapon.AttackPower = 1;
                break;

            case Armor armor:
                armor.DefensePower = 1;
                armor.Resistance = 1;
                break;

            case Consumable consumable:
                consumable.Power = 1;
                break;
        }

        var originalId = template.Id;
        var originalName = template.Name;
        var originalDescription = template.Description;
        var originalWeight = template.Weight;
        var originalRequiredLevel = template.RequiredLevel;
        var originalItemType = template.ItemType;
        var originalValue = template.Value;
        var originalDurability = template.Durability;
        var originalIsCore = template.IsCore;

        SetupAvailableItems(template);

        // Act
        var result = _factory.TargetedStockRefresh(
            template, level);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreNotSame(template, result);

        // Original template properties remain unchanged.
        Assert.AreEqual(originalId, template.Id);
        Assert.AreEqual(originalName, template.Name);
        Assert.AreEqual(originalDescription, template.Description);
        Assert.AreEqual(originalWeight, template.Weight);
        Assert.AreEqual(originalRequiredLevel, template.RequiredLevel);
        Assert.AreEqual(originalItemType, template.ItemType);
        Assert.AreEqual(originalValue, template.Value);
        Assert.AreEqual(originalDurability, template.Durability);
        Assert.AreEqual(originalIsCore, template.IsCore);

        // Generated item preserves template identity properties.
        Assert.AreEqual(originalName, result.Name);
        Assert.AreEqual(originalDescription, result.Description);
        Assert.AreEqual(originalWeight, result.Weight);
        Assert.AreEqual(originalRequiredLevel, result.RequiredLevel);
        Assert.AreEqual(originalItemType, result.ItemType);
        Assert.AreEqual(template.GetType(), result.GetType());

        // Generated item receives runtime properties.
        Assert.AreEqual(0, result.Id);
        Assert.IsFalse(result.IsCore);
        Assert.IsTrue(result.Value > originalValue);
        Assert.IsTrue(result.Durability > originalDurability);

        // Verify subtype-specific properties and stats.
        switch (template)
        {
            case Weapon weapon:
            {
                var replacement = (Weapon)result;

                Assert.AreEqual(1, weapon.AttackPower);

                Assert.AreEqual(
                    DamageType.Magical,
                    weapon.DamageType);

                Assert.AreEqual(
                    weapon.DamageType,
                    replacement.DamageType);

                Assert.IsTrue(replacement.AttackPower > 1);

                break;
            }

            case Armor armor:
            {
                var replacement = (Armor)result;

                Assert.AreEqual(1, armor.DefensePower);
                Assert.AreEqual(1, armor.Resistance);

                Assert.AreEqual(
                    ArmorType.Head,
                    armor.ArmorType);

                Assert.AreEqual(
                    armor.ArmorType,
                    replacement.ArmorType);

                Assert.IsTrue(replacement.DefensePower >= 0);
                Assert.IsTrue(replacement.Resistance >= 0);

                Assert.IsTrue(
                    replacement.DefensePower +
                    replacement.Resistance > 2);

                break;
            }

            case Consumable consumable:
            {
                var replacement = (Consumable)result;

                Assert.AreEqual(1, consumable.Power);

                Assert.AreEqual(
                    ConsumableType.Resource,
                    consumable.ConsumableType);

                Assert.AreEqual(
                    consumable.ConsumableType,
                    replacement.ConsumableType);

                Assert.IsTrue(replacement.Power > 1);

                break;
            }
        }

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Once);
    }

    [TestMethod]
    public void TargetedStockRefresh_Valuable_ReturnsNull()
    {
        // Arrange
        const int level = 5;

        var purchasedValuable = CreateValuable(
            0, "Ruby");

        purchasedValuable.IsCore = false;

        SetupAvailableItems(
            CreateValuable(1, "Ruby"),
            CreateValuable(2, "Emerald"),
            CreateWeapon(3, "Iron Sword", DamageType.Martial),
            CreateArmor(4, "Leather Armor", ArmorType.Chest),
            CreateConsumable(5, "Health Potion", ConsumableType.Health));

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedValuable, level);

        // Assert
        Assert.IsNull(result);

        _randomProviderMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TargetedStockRefresh_IncorrectPurchasedItemType_UsesRuntimeType()
    {
        // Arrange
        const int level = 5;

        var purchasedWeapon = CreateWeapon(
            0, "Iron Sword", DamageType.Martial);

        purchasedWeapon.IsCore = false;

        // Deliberately incorrect category metadata.
        purchasedWeapon.ItemType = nameof(ItemType.Armor);

        var replacementWeapon = CreateWeapon(
            1, "Steel Sword", DamageType.Martial);

        var armorTemplate = CreateArmor(
            2, "Leather Armor", ArmorType.Chest);

        SetupAvailableItems(
            armorTemplate,
            replacementWeapon);

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedWeapon, level);

        // Assert
        Assert.IsNotNull(result);
        Assert.IsInstanceOfType<Weapon>(result);

        Assert.AreEqual("Steel Sword", result.Name);

        Assert.AreEqual(
            DamageType.Martial,
            ((Weapon)result).DamageType);
    }

    [TestMethod]
    public void TargetedStockRefresh_IncorrectTemplateItemType_ExcludesIncompatibleItem()
    {
        // Arrange
        const int level = 5;

        var purchasedArmor = CreateArmor(
            0, "Leather Armor", ArmorType.Chest);

        purchasedArmor.IsCore = false;

        var incompatibleWeapon = CreateWeapon(
            1, "Iron Sword", DamageType.Martial);

        // The string claims it is armor, but the object is a weapon.
        incompatibleWeapon.ItemType = nameof(ItemType.Armor);

        var replacementArmor = CreateArmor(
            2, "Steel Helmet", ArmorType.Head);

        SetupAvailableItems(
            incompatibleWeapon,
            replacementArmor);

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedArmor, level);

        // Assert
        Assert.IsNotNull(result);
        Assert.IsInstanceOfType<Armor>(result);

        Assert.AreEqual("Steel Helmet", result.Name);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);
    }

    [TestMethod]
    [DataRow(ConsumableType.Health, ConsumableType.Resource)]
    [DataRow(ConsumableType.Resource, ConsumableType.Durability)]
    [DataRow(ConsumableType.Durability, ConsumableType.Health)]
    public void TargetedStockRefresh_Consumable_NoMatchingType_ReturnsNull(ConsumableType soldType, ConsumableType availableType)
    {
        var sold = CreateConsumable(0, "Sold", soldType);
        SetupAvailableItems(CreateConsumable(1, "Wrong type", availableType));

        Assert.IsNull(_factory.TargetedStockRefresh(sold, 5));
        _randomProviderMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(ConsumableType.Health)]
    [DataRow(ConsumableType.Resource)]
    [DataRow(ConsumableType.Durability)]
    public void TargetedStockRefresh_Consumable_PrefersDifferentNameWithinMatchingType(ConsumableType type)
    {
        var sold = CreateConsumable(0, "Sold", type);
        var alternative = CreateConsumable(2, "Alternative", type, 5);
        SetupAvailableItems(CreateConsumable(1, "Sold", type), alternative);

        var replacement = (Consumable)_factory.TargetedStockRefresh(sold, 5)!;

        Assert.IsNotNull(replacement);
        Assert.AreEqual("Alternative", replacement.Name);
        Assert.AreEqual(type, replacement.ConsumableType);
        Assert.AreNotSame(alternative, replacement);
        Assert.AreEqual(0, replacement.Id);
        Assert.IsFalse(replacement.IsCore);
        Assert.IsTrue(replacement.Power > 0);
    }

    [TestMethod]
    public void TargetedStockRefresh_DaoFailure_PropagatesOriginalExceptionWithoutRandomSelection()
    {
        var sold = CreateWeapon(0, "Sold", DamageType.Martial);
        var error = new InvalidOperationException("Refresh lookup failed.");
        _itemDaoMock.Setup(d => d.GetItemsAvailableAtLevel(5)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.TargetedStockRefresh(sold, 5)));
        _randomProviderMock.VerifyNoOtherCalls();
    }
}
