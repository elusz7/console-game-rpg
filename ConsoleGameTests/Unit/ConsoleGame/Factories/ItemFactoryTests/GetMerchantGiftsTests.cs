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
public class GetMerchantGiftsTests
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

    //parameter validation
    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    public void GetMerchantGifts_ZeroLevel_ThrowsArgumentOutOfRangeException(
        ArchetypeType archetypeType)
    {
        // Act
        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.GetMerchantGifts(archetypeType, 0));

        // Assert
        Assert.AreEqual("level", exception.ParamName);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(It.IsAny<int>()),
            Times.Never);

        _randomProviderMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, -1)]
    [DataRow(ArchetypeType.Martial, -5)]
    [DataRow(ArchetypeType.Martial, int.MinValue)]
    [DataRow(ArchetypeType.Magical, -1)]
    [DataRow(ArchetypeType.Magical, -5)]
    [DataRow(ArchetypeType.Magical, int.MinValue)]
    public void GetMerchantGifts_NegativeLevel_ThrowsArgumentOutOfRangeException(
        ArchetypeType archetypeType,
        int level)
    {
        // Act
        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => _factory.GetMerchantGifts(archetypeType, level));

        // Assert
        Assert.AreEqual("level", exception.ParamName);
        Assert.AreEqual(level, exception.ActualValue);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(It.IsAny<int>()),
            Times.Never);

        _randomProviderMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(-1)]
    [DataRow(3)]
    [DataRow(999)]
    [DataRow(int.MinValue)]
    [DataRow(int.MaxValue)]
    public void GetMerchantGifts_InvalidArchetypeType_ThrowsArgumentOutOfRangeException(
        int invalidType)
    {
        // Act
        var exception =
            Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
                _factory.GetMerchantGifts((ArchetypeType)invalidType, 5));

        // Assert
        Assert.AreEqual("type", exception.ParamName);

        StringAssert.Contains(
            exception.Message,
            "Specified argument was out of the range of valid values. (Parameter 'type')");

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(It.IsAny<int>()),
            Times.Never);

        _randomProviderMock.VerifyNoOtherCalls();
    }

    // Martial archetype

    [TestMethod]
    public void GetMerchantGifts_MartialArchetype_ReturnsMartialWeapon()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Magic Staff", DamageType.Magical),
            CreateWeapon("Magic Wand", DamageType.Magical),
            CreateWeapon("Magic Scepter", DamageType.Magical),
            CreateWeapon("Iron Sword"));

        // Act
        var gifts = _factory.GetMerchantGifts(
            ArchetypeType.Martial, 1);

        // Assert
        Assert.AreEqual(1, gifts.Count);

        var weapon = gifts.OfType<Weapon>().Single();

        Assert.AreEqual("Iron Sword", weapon.Name);
        Assert.AreEqual(DamageType.Martial, weapon.DamageType);
    }

    [TestMethod]
    public void GetMerchantGifts_MartialArchetype_DoesNotReturnMagicalWeapon()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Magic Staff", DamageType.Magical),
            CreateWeapon("Magic Wand", DamageType.Magical),
            CreateWeapon("Iron Sword"),
            CreateWeapon("Steel Axe"),
            CreateArmor("Leather Armor"),
            CreateConsumable("Health Potion"));

        // Act
        var gifts = _factory.GetMerchantGifts(
            ArchetypeType.Martial, 1);

        // Assert
        Assert.AreEqual(3, gifts.Count);

        Assert.AreEqual(
            1,
            gifts.OfType<Weapon>().Count());

        Assert.AreEqual(
            1,
            gifts.OfType<Armor>().Count());

        Assert.AreEqual(
            1,
            gifts.OfType<Consumable>().Count());

        Assert.AreEqual(
            DamageType.Martial,
            gifts.OfType<Weapon>().Single().DamageType);
    }

    // Magical archetype
    [TestMethod]
    public void GetMerchantGifts_MagicalArchetype_ReturnsMagicalWeapon()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Iron Sword"),
            CreateWeapon("Steel Axe"),
            CreateWeapon("Iron Spear"),
            CreateWeapon("Magic Staff", DamageType.Magical));

        // Act
        var gifts = _factory.GetMerchantGifts(
            ArchetypeType.Magical, 1);

        // Assert
        Assert.AreEqual(1, gifts.Count);

        var weapon = gifts.OfType<Weapon>().Single();

        Assert.AreEqual("Magic Staff", weapon.Name);
        Assert.AreEqual(DamageType.Magical, weapon.DamageType);
    }

    [TestMethod]
    public void GetMerchantGifts_MagicalArchetype_DoesNotReturnMartialWeapon()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Iron Sword"),
            CreateWeapon("Steel Axe"),
            CreateWeapon("Magic Staff", DamageType.Magical),
            CreateWeapon("Magic Wand", DamageType.Magical),
            CreateArmor("Cloth Robe"),
            CreateConsumable("Mana Potion", ConsumableType.Resource));

        // Act
        var gifts = _factory.GetMerchantGifts(
            ArchetypeType.Magical, 1);

        // Assert
        Assert.AreEqual(3, gifts.Count);

        Assert.AreEqual(
            1,
            gifts.OfType<Weapon>().Count());

        Assert.AreEqual(
            1,
            gifts.OfType<Armor>().Count());

        Assert.AreEqual(
            1,
            gifts.OfType<Consumable>().Count());

        Assert.AreEqual(
            DamageType.Magical,
            gifts.OfType<Weapon>().Single().DamageType);
    }

    // Missing categories
    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    public void GetMerchantGifts_NoAvailableItems_ReturnsEmptyList(
        ArchetypeType archetypeType)
    {
        // Arrange
        SetupAvailableItems();

        // Act
        var gifts = _factory.GetMerchantGifts(archetypeType, 1);

        // Assert
        Assert.IsNotNull(gifts);
        Assert.AreEqual(0, gifts.Count);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(1),
            Times.Once);

        _randomProviderMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Magical)]
    [DataRow(ArchetypeType.Magical, DamageType.Martial)]
    public void GetMerchantGifts_NoMatchingWeapon_ReturnsOtherAvailableGifts(
        ArchetypeType archetypeType,
        DamageType incompatibleDamageType)
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Incompatible Weapon 1", incompatibleDamageType),
            CreateWeapon("Incompatible Weapon 2", incompatibleDamageType),
            CreateWeapon("Incompatible Weapon 3", incompatibleDamageType),
            CreateArmor("Chestplate"),
            CreateConsumable("Health Potion"));

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, 1);

        // Assert
        Assert.AreEqual(2, gifts.Count);

        Assert.AreEqual(
            0,
            gifts.OfType<Weapon>().Count());

        Assert.AreEqual(
            1,
            gifts.OfType<Armor>().Count());

        Assert.AreEqual(
            1,
            gifts.OfType<Consumable>().Count());

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                "Chestplate",
                "Health Potion"
            },
            gifts.Select(item => item.Name).ToList());
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Magical)]
    [DataRow(ArchetypeType.Magical, DamageType.Martial)]
    public void GetMerchantGifts_OnlyIncompatibleWeaponsAvailable_ReturnsEmptyList(
        ArchetypeType archetypeType,
        DamageType incompatibleDamageType)
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Weapon 1", incompatibleDamageType),
            CreateWeapon("Weapon 2", incompatibleDamageType),
            CreateWeapon("Weapon 3", incompatibleDamageType));

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, 1);

        // Assert
        Assert.IsNotNull(gifts);
        Assert.AreEqual(0, gifts.Count);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(1),
            Times.Once);

        _randomProviderMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, 2)]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, 5)]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, 10)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, 2)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, 5)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, 10)]
    public void GetMerchantGifts_MultipleMatchingWeapons_ReturnsOnlyOneWeapon(
        ArchetypeType archetypeType,
        DamageType matchingDamageType,
        int availableCount)
    {
        // Arrange
        var matchingWeapons = Enumerable
            .Range(1, availableCount)
            .Select(i => CreateWeapon(
                $"Matching Weapon {i}",
                matchingDamageType))
            .ToArray();

        var incompatibleDamageType =
            matchingDamageType == DamageType.Martial
                ? DamageType.Magical
                : DamageType.Martial;

        var incompatibleWeapons = new[]
        {
            CreateWeapon(
                "Incompatible Weapon 1",
                incompatibleDamageType),

            CreateWeapon(
                "Incompatible Weapon 2",
                incompatibleDamageType)
        };

        SetupAvailableItems(
        [
            .. incompatibleWeapons,
            .. matchingWeapons
        ]);

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, 1);

        // Assert
        Assert.AreEqual(1, gifts.Count);

        var weapon = gifts.OfType<Weapon>().Single();

        Assert.AreEqual(
            matchingDamageType,
            weapon.DamageType);

        Assert.IsTrue(
            matchingWeapons.Any(template =>
                template.Name == weapon.Name));
    }

    [TestMethod]
    public void GetMerchantGifts_NoArmorAvailable_ReturnsOtherAvailableGifts()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Sword"),
            CreateConsumable("Health Potion"));

        // Act
        var gifts = _factory.GetMerchantGifts(
            ArchetypeType.Martial, 1);

        // Assert
        Assert.AreEqual(2, gifts.Count);
        Assert.AreEqual(1, gifts.OfType<Weapon>().Count());
        Assert.AreEqual(0, gifts.OfType<Armor>().Count());
        Assert.AreEqual(1, gifts.OfType<Consumable>().Count());
    }

    [TestMethod]
    public void GetMerchantGifts_NoConsumablesAvailable_ReturnsOtherAvailableGifts()
    {
        // Arrange
        SetupAvailableItems(
            CreateWeapon("Sword"),
            CreateArmor("Chestplate"));

        // Act
        var gifts = _factory.GetMerchantGifts(
            ArchetypeType.Martial, 1);

        // Assert
        Assert.AreEqual(2, gifts.Count);
        Assert.AreEqual(1, gifts.OfType<Weapon>().Count());
        Assert.AreEqual(1, gifts.OfType<Armor>().Count());
        Assert.AreEqual(0, gifts.OfType<Consumable>().Count());
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical)]
    public void GetMerchantGifts_OnlyMatchingWeaponAvailable_ReturnsOneGift(
        ArchetypeType archetypeType,
        DamageType damageType)
    {
        // Arrange
        var template = CreateWeapon(
            "Matching Weapon",
            damageType);

        SetupAvailableItems(template);

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, 1);

        // Assert
        Assert.AreEqual(1, gifts.Count);
        Assert.IsInstanceOfType<Weapon>(gifts[0]);

        var weapon = (Weapon)gifts[0];

        Assert.AreEqual(template.Name, weapon.Name);
        Assert.AreEqual(damageType, weapon.DamageType);
        Assert.AreNotSame(template, weapon);
    }

    [TestMethod]
    public void GetMerchantGifts_OnlyArmorAvailable_ReturnsOneGift()
    {
        // Arrange
        SetupAvailableItems(
            CreateArmor("Chestplate"));

        // Act
        var gifts = _factory.GetMerchantGifts(
            ArchetypeType.Martial, 1);

        // Assert
        Assert.AreEqual(1, gifts.Count);
        Assert.IsInstanceOfType<Armor>(gifts[0]);
    }

    [TestMethod]
    public void GetMerchantGifts_OnlyConsumablesAvailable_ReturnsOneGift()
    {
        // Arrange
        SetupAvailableItems(
            CreateConsumable("Health Potion"));

        // Act
        var gifts = _factory.GetMerchantGifts(
            ArchetypeType.Martial, 1);

        // Assert
        Assert.AreEqual(1, gifts.Count);
        Assert.IsInstanceOfType<Consumable>(gifts[0]);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, 2)]
    [DataRow(ArchetypeType.Martial, 5)]
    [DataRow(ArchetypeType.Martial, 10)]
    [DataRow(ArchetypeType.Magical, 2)]
    [DataRow(ArchetypeType.Magical, 5)]
    [DataRow(ArchetypeType.Magical, 10)]
    public void GetMerchantGifts_MultipleArmorPieces_ReturnsOnlyOneArmor(
        ArchetypeType archetypeType,
        int availableCount)
    {
        // Arrange
        var templates = Enumerable
            .Range(1, availableCount)
            .Select(i => CreateArmor($"Armor {i}"))
            .ToArray<Item>();

        SetupAvailableItems(templates);

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, 1);

        // Assert
        Assert.AreEqual(1, gifts.Count);

        var armor = gifts.OfType<Armor>().Single();

        Assert.IsTrue(
            templates.Any(template =>
                template.Name == armor.Name));

        Assert.IsFalse(
            templates.Any(template =>
                ReferenceEquals(template, armor)));
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, 2)]
    [DataRow(ArchetypeType.Martial, 5)]
    [DataRow(ArchetypeType.Martial, 10)]
    [DataRow(ArchetypeType.Magical, 2)]
    [DataRow(ArchetypeType.Magical, 5)]
    [DataRow(ArchetypeType.Magical, 10)]
    public void GetMerchantGifts_MultipleConsumables_ReturnsOnlyOneConsumable(
        ArchetypeType archetypeType,
        int availableCount)
    {
        // Arrange
        var templates = Enumerable
            .Range(1, availableCount)
            .Select(i => CreateConsumable($"Consumable {i}"))
            .ToArray<Item>();

        SetupAvailableItems(templates);

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, 1);

        // Assert
        Assert.AreEqual(1, gifts.Count);

        var consumable = gifts.OfType<Consumable>().Single();

        Assert.IsTrue(
            templates.Any(template =>
                template.Name == consumable.Name));

        Assert.IsFalse(
            templates.Any(template =>
                ReferenceEquals(template, consumable)));
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical)]
    public void GetMerchantGifts_AllCategoriesAvailable_ReturnsExactlyThreeGifts(
        ArchetypeType archetypeType,
        DamageType expectedDamageType)
    {
        // Arrange
        SetupAvailableItems(
            // Martial weapons.
            CreateWeapon("Iron Sword"),
            CreateWeapon("Steel Axe"),
            CreateWeapon("Iron Spear"),

            // Magical weapons.
            CreateWeapon("Magic Staff", DamageType.Magical),
            CreateWeapon("Magic Wand", DamageType.Magical),
            CreateWeapon("Magic Scepter", DamageType.Magical),

            // Armor.
            CreateArmor("Helmet", ArmorType.Head),
            CreateArmor("Chestplate"),
            CreateArmor("Gloves", ArmorType.Arms),
            CreateArmor("Boots", ArmorType.Legs),
            CreateArmor("Chainmail"),

            // Consumables.
            CreateConsumable(
                "Health Potion"),
            CreateConsumable(
                "Mana Potion", ConsumableType.Resource),
            CreateConsumable(
                "Repair Kit", ConsumableType.Durability),
            CreateConsumable(
                "Greater Health Potion"));

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, 1);

        // Assert
        Assert.AreEqual(3, gifts.Count);

        Assert.AreEqual(
            1,
            gifts.OfType<Weapon>().Count());

        Assert.AreEqual(
            1,
            gifts.OfType<Armor>().Count());

        Assert.AreEqual(
            1,
            gifts.OfType<Consumable>().Count());

        Assert.AreEqual(
            expectedDamageType,
            gifts.OfType<Weapon>().Single().DamageType);

        Assert.AreEqual(
            0,
            gifts.OfType<Valuable>().Count());
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    public void GetMerchantGifts_OnlyValuablesAvailable_ReturnsEmptyList(
        ArchetypeType archetypeType)
    {
        // Arrange
        SetupAvailableItems(
            CreateValuable("Ruby"),
            CreateValuable("Emerald"),
            CreateValuable("Sapphire"),
            CreateValuable("Diamond"),
            CreateValuable("Amethyst"));

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, 1);

        // Assert
        Assert.IsNotNull(gifts);
        Assert.AreEqual(0, gifts.Count);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(1),
            Times.Once);

        _randomProviderMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, true, true, 3)]
    [DataRow(ArchetypeType.Martial, true, false, 2)]
    [DataRow(ArchetypeType.Martial, false, true, 2)]
    [DataRow(ArchetypeType.Martial, false, false, 1)]
    [DataRow(ArchetypeType.Magical, true, true, 3)]
    [DataRow(ArchetypeType.Magical, true, false, 2)]
    [DataRow(ArchetypeType.Magical, false, true, 2)]
    [DataRow(ArchetypeType.Magical, false, false, 1)]
    public void GetMerchantGifts_MixedCategories_ExcludesValuables(
        ArchetypeType archetypeType,
        bool includeArmor,
        bool includeConsumables,
        int expectedCount)
    {
        // Arrange
        var damageType = archetypeType == ArchetypeType.Martial
            ? DamageType.Martial
            : DamageType.Magical;

        var templates = new List<Item>
        {
            CreateValuable("Ruby"),

            CreateWeapon(
                "Matching Weapon",
                damageType),

            CreateValuable("Emerald"),
            CreateValuable("Sapphire"),
            CreateValuable("Diamond")
        };

        if (includeArmor)
        {
            templates.Add(
                CreateArmor("Chestplate"));
        }

        if (includeConsumables)
        {
            templates.Add(
                CreateConsumable("Health Potion"));
        }

        SetupAvailableItems(templates.ToArray());

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, 1);

        // Assert
        Assert.AreEqual(expectedCount, gifts.Count);

        Assert.AreEqual(
            1,
            gifts.OfType<Weapon>().Count());

        Assert.AreEqual(
            damageType,
            gifts.OfType<Weapon>().Single().DamageType);

        Assert.AreEqual(
            includeArmor ? 1 : 0,
            gifts.OfType<Armor>().Count());

        Assert.AreEqual(
            includeConsumables ? 1 : 0,
            gifts.OfType<Consumable>().Count());

        Assert.AreEqual(
            0,
            gifts.OfType<Valuable>().Count());

        Assert.IsTrue(
            gifts.All(item =>
                item is Weapon or Armor or Consumable));
    }


    // Item creation
    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical)]
    public void GetMerchantGifts_ReturnsCreatedItemsWithGeneratedStatsAndValue(
        ArchetypeType archetypeType,
        DamageType damageType)
    {
        // Arrange
        const int level = 10;

        var weaponTemplate = CreateWeapon(
            "Test Weapon",
            damageType,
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
        var gifts = _factory.GetMerchantGifts(
            archetypeType, level);

        // Assert
        Assert.AreEqual(3, gifts.Count);

        var weapon = gifts.OfType<Weapon>().Single();
        var armor = gifts.OfType<Armor>().Single();
        var consumable = gifts.OfType<Consumable>().Single();

        Assert.AreNotSame(weaponTemplate, weapon);
        Assert.AreNotSame(armorTemplate, armor);
        Assert.AreNotSame(consumableTemplate, consumable);

        foreach (var gift in gifts)
        {
            Assert.IsTrue(
                gift.Value > 0M,
                $"Gift {gift.Name} has an invalid value.");

            Assert.IsTrue(
                gift.Durability > 0,
                $"Gift {gift.Name} has invalid durability.");

            Assert.AreEqual(level, gift.RequiredLevel);
        }

        Assert.IsTrue(weapon.AttackPower > 0);
        Assert.AreEqual(damageType, weapon.DamageType);

        Assert.IsTrue(armor.DefensePower >= 0);
        Assert.IsTrue(armor.Resistance >= 0);

        Assert.IsTrue(
            armor.DefensePower + armor.Resistance > 0);

        Assert.IsTrue(consumable.Power > 0);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical)]
    public void GetMerchantGifts_GeneratedGifts_AreNotCoreItems(
        ArchetypeType archetypeType,
        DamageType damageType)
    {
        // Arrange
        var templates = new List<Item>
        {
            CreateWeapon("Matching Weapon", damageType),
            CreateArmor("Leather Armor"),
            CreateConsumable("Health Potion")
        };

        SetupAvailableItems(templates.ToArray());

        Assert.IsTrue(
            templates.All(item => item.IsCore));

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, 1);

        // Assert
        Assert.AreEqual(3, gifts.Count);

        foreach (var gift in gifts)
        {
            Assert.IsFalse(
                gift.IsCore,
                $"Generated gift {gift.Name} is marked as core.");
        }

        Assert.IsTrue(
            templates.All(item => item.IsCore),
            "Core templates must retain their original core status.");
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical)]
    public void GetMerchantGifts_GeneratedGifts_DoNotRetainTemplateIds(
        ArchetypeType archetypeType,
        DamageType damageType)
    {
        // Arrange
        var templates = new List<Item>
        {
            CreateWeapon(
                "Matching Weapon",
                damageType,
                id: 101),

            CreateArmor(
                "Leather Armor",
                id: 102),

            CreateConsumable(
                "Health Potion",
                id: 103)
        };

        SetupAvailableItems(templates.ToArray());

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, 1);

        // Assert
        Assert.AreEqual(3, gifts.Count);

        foreach (var gift in gifts)
        {
            var template = templates.Single(item => item.Name == gift.Name);

            Assert.AreEqual(
                0,
                gift.Id,
                $"Generated gift {gift.Name} inherited a template ID.");

            Assert.AreNotEqual(template.Id, gift.Id);
            Assert.AreNotSame(template, gift);
        }

        CollectionAssert.AreEqual(
            new List<int> { 101, 102, 103 },
            templates.Select(item => item.Id).ToList());
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical)]
    public void GetMerchantGifts_RepeatedGeneration_CreatesIndependentGifts(
        ArchetypeType archetypeType,
        DamageType damageType)
    {
        // Arrange
        const int level = 5;

        var templates = new List<Item>
        {
            CreateWeapon(
                "Matching Weapon",
                damageType,
                requiredLevel: level,
                id: 101),

            CreateArmor(
                "Leather Armor",
                requiredLevel: level,
                id: 102),

            CreateConsumable(
                "Health Potion",
                requiredLevel: level,
                id: 103)
        };

        SetupAvailableItems(templates.ToArray());

        // Act
        var firstGifts = _factory.GetMerchantGifts(
            archetypeType, level);

        var secondGifts = _factory.GetMerchantGifts(
            archetypeType, level);

        // Assert
        Assert.AreEqual(3, firstGifts.Count);
        Assert.AreEqual(3, secondGifts.Count);

        Assert.AreNotSame(firstGifts, secondGifts);

        foreach (var firstGift in firstGifts)
        {
            var secondGift = secondGifts.Single(item => item.Name == firstGift.Name);

            var template = templates.Single(item => item.Name == firstGift.Name);

            Assert.AreNotSame(firstGift, secondGift);
            Assert.AreNotSame(template, firstGift);
            Assert.AreNotSame(template, secondGift);

            var originalName = firstGift.Name;

            var secondValue = secondGift.Value;
            var secondDurability = secondGift.Durability;

            var templateValue = template.Value;
            var templateDurability = template.Durability;

            // Modify only the first generated gift.
            firstGift.Name = $"Modified {originalName}";
            firstGift.Value = 99999M;
            firstGift.Durability = 0;

            // The second gift remains unchanged.
            Assert.AreEqual(originalName, secondGift.Name);
            Assert.AreEqual(secondValue, secondGift.Value);
            Assert.AreEqual(secondDurability, secondGift.Durability);

            // The original template remains unchanged.
            Assert.AreEqual(originalName, template.Name);
            Assert.AreEqual(templateValue, template.Value);
            Assert.AreEqual(templateDurability, template.Durability);
        }

        Assert.AreEqual(
            firstGifts.Count + secondGifts.Count,
            firstGifts
                .Concat(secondGifts)
                .Distinct(ReferenceEqualityComparer.Instance)
                .Count());

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Exactly(2));
    }

    [DataTestMethod]
    [DataRow(
        ArchetypeType.Martial,
        DamageType.Martial,
        ArmorType.Head,
        ConsumableType.Health)]
    [DataRow(
        ArchetypeType.Martial,
        DamageType.Martial,
        ArmorType.Chest,
        ConsumableType.Resource)]
    [DataRow(
        ArchetypeType.Magical,
        DamageType.Magical,
        ArmorType.Arms,
        ConsumableType.Durability)]
    [DataRow(
        ArchetypeType.Magical,
        DamageType.Magical,
        ArmorType.Legs,
        ConsumableType.Health)]
    public void GetMerchantGifts_GeneratedGifts_PreserveTemplateProperties(
        ArchetypeType archetypeType,
        DamageType damageType,
        ArmorType armorType,
        ConsumableType consumableType)
    {
        // Arrange
        const int level = 10;

        var weaponTemplate = CreateWeapon(
            "Original Weapon",
            damageType,
            requiredLevel: 5,
            id: 101);

        weaponTemplate.Description = "Original weapon description";
        weaponTemplate.Weight = 2.5M;

        var armorTemplate = CreateArmor(
            "Original Armor",
            armorType,
            requiredLevel: 7,
            id: 102);

        armorTemplate.Description = "Original armor description";
        armorTemplate.Weight = 3.75M;

        var consumableTemplate = CreateConsumable(
            "Original Consumable",
            consumableType,
            requiredLevel: 9,
            id: 103);

        consumableTemplate.Description =
            "Original consumable description";

        consumableTemplate.Weight = 0.5M;

        var templates = new List<Item>
        {
            weaponTemplate,
            armorTemplate,
            consumableTemplate
        };

        SetupAvailableItems(templates.ToArray());

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, level);

        // Assert
        Assert.AreEqual(3, gifts.Count);

        foreach (var gift in gifts)
        {
            var template = templates.Single(item => item.Name == gift.Name);

            Assert.AreNotSame(template, gift);

            Assert.AreEqual(template.GetType(), gift.GetType());
            Assert.AreEqual(template.Name, gift.Name);
            Assert.AreEqual(template.Description, gift.Description);
            Assert.AreEqual(template.Weight, gift.Weight);
            Assert.AreEqual(template.RequiredLevel, gift.RequiredLevel);
            Assert.AreEqual(template.ItemType, gift.ItemType);
        }

        var weapon = gifts.OfType<Weapon>().Single();
        var armor = gifts.OfType<Armor>().Single();
        var consumable = gifts.OfType<Consumable>().Single();

        Assert.AreEqual(damageType, weapon.DamageType);
        Assert.AreEqual(armorType, armor.ArmorType);
        Assert.AreEqual(consumableType, consumable.ConsumableType);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical)]
    public void GetMerchantGifts_DoesNotModifyCoreTemplates(
        ArchetypeType archetypeType,
        DamageType damageType)
    {
        // Arrange
        const int level = 10;

        var weaponTemplate = CreateWeapon(
            "Original Weapon",
            damageType,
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
        var gifts = _factory.GetMerchantGifts(
            archetypeType, level);

        // Assert
        Assert.AreEqual(3, gifts.Count);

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

        // Weapon-specific properties remain unchanged.
        Assert.AreEqual(1, weaponTemplate.AttackPower);
        Assert.AreEqual(damageType, weaponTemplate.DamageType);

        // Armor-specific properties remain unchanged.
        Assert.AreEqual(1, armorTemplate.DefensePower);
        Assert.AreEqual(1, armorTemplate.Resistance);
        Assert.AreEqual(ArmorType.Head, armorTemplate.ArmorType);

        // Consumable-specific properties remain unchanged.
        Assert.AreEqual(1, consumableTemplate.Power);

        Assert.AreEqual(
            ConsumableType.Resource,
            consumableTemplate.ConsumableType);

        // Verify independently generated runtime items.
        var generatedWeapon = gifts.OfType<Weapon>().Single();
        var generatedArmor = gifts.OfType<Armor>().Single();
        var generatedConsumable = gifts.OfType<Consumable>().Single();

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

        foreach (var gift in gifts)
        {
            var template = templates.Single(item => item.Name == gift.Name);

            Assert.IsTrue(gift.Value > template.Value);
            Assert.IsTrue(gift.Durability > template.Durability);

            Assert.IsFalse(gift.IsCore);
            Assert.AreEqual(0, gift.Id);
        }
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical)]
    public void GetMerchantGifts_DoesNotModifyAvailableItemsCollection(
        ArchetypeType archetypeType,
        DamageType damageType)
    {
        // Arrange
        const int level = 5;

        var incompatibleDamageType =
            damageType == DamageType.Martial
                ? DamageType.Magical
                : DamageType.Martial;

        var availableItems = new List<Item>
        {
            CreateWeapon(
                "Matching Weapon",
                damageType,
                id: 1),

            CreateWeapon(
                "Matching Weapon",
                damageType,
                id: 2),

            CreateWeapon(
                "Alternative Weapon",
                damageType,
                id: 3),

            CreateWeapon(
                "Incompatible Weapon",
                incompatibleDamageType,
                id: 4),

            CreateArmor("Helmet", ArmorType.Head, id: 5),
            CreateArmor("Helmet", ArmorType.Head, id: 6),
            CreateArmor("Chestplate", id: 7),
            CreateArmor("Boots", ArmorType.Legs, id: 8),

            CreateConsumable(
                "Health Potion",
                id: 9),

            CreateConsumable(
                "Health Potion",
                id: 10),

            CreateConsumable(
                "Mana Potion",
                ConsumableType.Resource,
                id: 11),

            CreateConsumable(
                "Repair Kit",
                ConsumableType.Durability,
                id: 12),

            CreateValuable("Ruby", id: 13),
            CreateValuable("Emerald", id: 14)
        };

        var originalItems = availableItems.ToList();

        // Return the exact DAO collection rather than a copy.
        _itemDaoMock
            .Setup(d => d.GetItemsAvailableAtLevel(level))
            .Returns(availableItems);

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, level);

        // Assert
        Assert.AreEqual(3, gifts.Count);

        Assert.AreEqual(1, gifts.OfType<Weapon>().Count());
        Assert.AreEqual(1, gifts.OfType<Armor>().Count());
        Assert.AreEqual(1, gifts.OfType<Consumable>().Count());
        Assert.AreEqual(0, gifts.OfType<Valuable>().Count());

        Assert.AreEqual(
            damageType,
            gifts.OfType<Weapon>().Single().DamageType);

        // Verify that the original collection remains unchanged.
        Assert.AreEqual(
            originalItems.Count,
            availableItems.Count,
            "Gift generation modified the DAO collection size.");

        CollectionAssert.AreEqual(
            originalItems,
            availableItems,
            "Gift generation modified the DAO collection.");

        // Verify that original references and ordering are preserved.
        for (int i = 0; i < originalItems.Count; i++)
        {
            Assert.AreSame(
                originalItems[i],
                availableItems[i],
                $"Template at index {i} was removed or replaced.");
        }

        Assert.IsTrue(
            availableItems.All(item => item.IsCore));

        foreach (var gift in gifts)
        {
            Assert.IsFalse(
                availableItems.Any(template =>
                    ReferenceEquals(template, gift)));
        }

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, 0)]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, 1)]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, 2)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, 0)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, 1)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, 2)]
    public void GetMerchantGifts_UsesRandomProviderForWeaponSelection(
        ArchetypeType archetypeType,
        DamageType matchingDamageType,
        int selectedIndex)
    {
        // Arrange
        var incompatibleDamageType =
            matchingDamageType == DamageType.Martial
                ? DamageType.Magical
                : DamageType.Martial;

        var matchingWeapons = new[]
        {
            CreateWeapon("Matching Weapon 1", matchingDamageType),
            CreateWeapon("Matching Weapon 2", matchingDamageType),
            CreateWeapon("Matching Weapon 3", matchingDamageType)
        };

        SetupAvailableItems(
            CreateWeapon("Incompatible Weapon 1", incompatibleDamageType),
            matchingWeapons[0],
            CreateWeapon("Incompatible Weapon 2", incompatibleDamageType),
            matchingWeapons[1],
            CreateWeapon("Incompatible Weapon 3", incompatibleDamageType),
            matchingWeapons[2]);

        _randomProviderMock
            .Setup(r => r.Next(3))
            .Returns(selectedIndex);

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, 1);

        // Assert
        Assert.AreEqual(1, gifts.Count);

        var weapon = gifts.OfType<Weapon>().Single();

        Assert.AreEqual(
            matchingWeapons[selectedIndex].Name,
            weapon.Name);

        Assert.AreEqual(
            matchingDamageType,
            weapon.DamageType);

        Assert.AreNotSame(
            matchingWeapons[selectedIndex],
            weapon);

        _randomProviderMock.Verify(
            r => r.Next(3),
            Times.Once);

        // Selection must use the compatible pool,
        // not the entire weapon collection.
        _randomProviderMock.Verify(
            r => r.Next(6),
            Times.Never);

        _randomProviderMock.Verify(
            r => r.Next(0),
            Times.Never);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, 0, ArmorType.Head)]
    [DataRow(ArchetypeType.Martial, 1, ArmorType.Chest)]
    [DataRow(ArchetypeType.Martial, 2, ArmorType.Arms)]
    [DataRow(ArchetypeType.Martial, 3, ArmorType.Legs)]
    [DataRow(ArchetypeType.Magical, 0, ArmorType.Head)]
    [DataRow(ArchetypeType.Magical, 1, ArmorType.Chest)]
    [DataRow(ArchetypeType.Magical, 2, ArmorType.Arms)]
    [DataRow(ArchetypeType.Magical, 3, ArmorType.Legs)]
    public void GetMerchantGifts_UsesRandomProviderForArmorSelection(
        ArchetypeType archetypeType,
        int selectedIndex,
        ArmorType expectedArmorType)
    {
        // Arrange
        Item[] templates =
        [
            CreateArmor("Helmet", ArmorType.Head),
            CreateArmor("Chestplate"),
            CreateArmor("Gloves", ArmorType.Arms),
            CreateArmor("Boots", ArmorType.Legs)
        ];

        SetupAvailableItems(templates);

        _randomProviderMock
            .Setup(r => r.Next(4))
            .Returns(selectedIndex);

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, 1);

        // Assert
        Assert.AreEqual(1, gifts.Count);

        var armor = gifts.OfType<Armor>().Single();

        Assert.AreEqual(
            templates[selectedIndex].Name,
            armor.Name);

        Assert.AreEqual(
            expectedArmorType,
            armor.ArmorType);

        Assert.AreNotSame(
            templates[selectedIndex],
            armor);

        _randomProviderMock.Verify(
            r => r.Next(4),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.Next(0),
            Times.Never);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, 0, ConsumableType.Health)]
    [DataRow(ArchetypeType.Martial, 1, ConsumableType.Resource)]
    [DataRow(ArchetypeType.Martial, 2, ConsumableType.Durability)]
    [DataRow(ArchetypeType.Magical, 0, ConsumableType.Health)]
    [DataRow(ArchetypeType.Magical, 1, ConsumableType.Resource)]
    [DataRow(ArchetypeType.Magical, 2, ConsumableType.Durability)]
    public void GetMerchantGifts_UsesRandomProviderForConsumableSelection(
        ArchetypeType archetypeType,
        int selectedIndex,
        ConsumableType expectedConsumableType)
    {
        // Arrange
        Item[] templates =
        [
            CreateConsumable("Health Potion"),
            CreateConsumable("Mana Potion", ConsumableType.Resource),
            CreateConsumable("Repair Kit", ConsumableType.Durability)
        ];

        SetupAvailableItems(templates);

        _randomProviderMock
            .Setup(r => r.Next(3))
            .Returns(selectedIndex);

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType, 1);

        // Assert
        Assert.AreEqual(1, gifts.Count);

        var consumable = gifts.OfType<Consumable>().Single();

        Assert.AreEqual(
            templates[selectedIndex].Name,
            consumable.Name);

        Assert.AreEqual(
            expectedConsumableType,
            consumable.ConsumableType);

        Assert.AreNotSame(
            templates[selectedIndex],
            consumable);

        _randomProviderMock.Verify(
            r => r.Next(3),
            Times.Once);

        _randomProviderMock.Verify(
            r => r.Next(0),
            Times.Never);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, 1)]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, 5)]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, 10)]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, 15)]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, 20)]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, 25)]
    [DataRow(ArchetypeType.Martial, DamageType.Martial, 100)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, 1)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, 5)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, 10)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, 15)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, 20)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, 25)]
    [DataRow(ArchetypeType.Magical, DamageType.Magical, 100)]
    public void GetMerchantGifts_RequestsItemsAvailableAtRequestedLevel(
        ArchetypeType archetypeType,
        DamageType matchingDamageType,
        int expectedLevel)
    {
        // Arrange
        var weaponTemplate = CreateWeapon(
            "Level Appropriate Weapon",
            matchingDamageType,
            requiredLevel: expectedLevel);

        var armorTemplate = CreateArmor(
            "Level Appropriate Armor",
            requiredLevel: expectedLevel);

        var consumableTemplate = CreateConsumable(
            "Level Appropriate Consumable",
            requiredLevel: expectedLevel);

        // Return templates only for the requested level.
        _itemDaoMock
            .Setup(d => d.GetItemsAvailableAtLevel(expectedLevel))
            .Returns([
                weaponTemplate,
                armorTemplate,
                consumableTemplate
            ]);

        // Act
        var gifts = _factory.GetMerchantGifts(
            archetypeType,
            expectedLevel);

        // Assert
        Assert.AreEqual(3, gifts.Count);

        Assert.AreEqual(
            1,
            gifts.OfType<Weapon>().Count());

        Assert.AreEqual(
            1,
            gifts.OfType<Armor>().Count());

        Assert.AreEqual(
            1,
            gifts.OfType<Consumable>().Count());

        Assert.AreEqual(
            matchingDamageType,
            gifts.OfType<Weapon>().Single().DamageType);

        Assert.IsTrue(
            gifts.All(item =>
                item.RequiredLevel == expectedLevel));

        CollectionAssert.AreEquivalent(
            new List<string>
            {
                weaponTemplate.Name,
                armorTemplate.Name,
                consumableTemplate.Name
            },
            gifts.Select(item => item.Name).ToList());

        // Verify the correct floor level was requested.
        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(expectedLevel),
            Times.Once);

        // Verify that no additional floor levels were requested.
        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(It.IsAny<int>()),
            Times.Once);

        _itemDaoMock.VerifyNoOtherCalls();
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
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void GetMerchantGifts_HybridArchetype_AcceptsEveryCompatibleWeaponType(DamageType damageType)
    {
        var template = CreateWeapon("Compatible weapon", damageType);
        SetupAvailableItems(template, CreateArmor("Armor"), CreateConsumable("Supply"));

        var gifts = _factory.GetMerchantGifts(ArchetypeType.Hybrid, 5);

        Assert.AreEqual(3, gifts.Count);
        var weapon = gifts.OfType<Weapon>().Single();
        Assert.AreEqual(damageType, weapon.DamageType);
        Assert.AreNotSame(template, weapon);
        Assert.IsFalse(weapon.IsCore);
    }

    [TestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    public void GetMerchantGifts_SpecialistArchetype_DoesNotGiftHybridWeapon(ArchetypeType type)
    {
        SetupAvailableItems(CreateWeapon("Hybrid weapon", DamageType.Hybrid), CreateArmor("Armor"), CreateConsumable("Supply"));

        var gifts = _factory.GetMerchantGifts(type, 5);

        Assert.AreEqual(2, gifts.Count);
        Assert.AreEqual(0, gifts.OfType<Weapon>().Count());
    }

    [TestMethod]
    public void GetMerchantGifts_HybridArchetype_UsesRandomSelectionAcrossAllWeaponTypes()
    {
        SetupAvailableItems(CreateWeapon("Sword"), CreateWeapon("Staff", DamageType.Magical), CreateWeapon("Hybrid", DamageType.Hybrid));
        _randomProviderMock.Setup(r => r.Next(It.IsAny<int>())).Returns((int max) => max - 1);

        var gift = _factory.GetMerchantGifts(ArchetypeType.Hybrid, 5).OfType<Weapon>().Single();

        Assert.AreEqual("Hybrid", gift.Name);
        _randomProviderMock.Verify(r => r.Next(3), Times.Once);
    }

    [TestMethod]
    public void GetMerchantGifts_DaoFailure_PropagatesOriginalException()
    {
        var error = new InvalidOperationException("Gift lookup failed.");
        _itemDaoMock.Setup(d => d.GetItemsAvailableAtLevel(5)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _factory.GetMerchantGifts(ArchetypeType.Hybrid, 5)));
        _randomProviderMock.VerifyNoOtherCalls();
    }
}
