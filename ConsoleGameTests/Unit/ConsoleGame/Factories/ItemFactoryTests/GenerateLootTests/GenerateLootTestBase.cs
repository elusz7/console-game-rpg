using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.ItemFactoryTests.GenerateLootTests;

[TestClass]
public abstract class GenerateLootTestBase
{
    protected Mock<IItemDao> _itemDaoMock = null!;
    protected Mock<IRandomProvider> _randomProviderMock = null!;
    private readonly Mock<ILogger<ItemFactory>> _loggerMock = new();
    protected ItemFactory _factory = null!;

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
            .Setup(r => r.Next(
                It.IsAny<int>(),
                It.IsAny<int>()))
            .Returns((int min, int _) => min);

        _itemDaoMock
            .Setup(d => d.GetItemsAvailableAtLevel(
                It.IsAny<int>()))
            .Returns([]);
    }

    protected void SetupAvailableItems(params Item[] items)
    {
        _itemDaoMock
            .Setup(d => d.GetItemsAvailableAtLevel(
                It.IsAny<int>()))
            .Returns(items.ToList());
    }

    protected Valuable CreateValuable(
        string name,
        int requiredLevel = 1)
    {
        return new Valuable(_randomProviderMock.Object)
        {
            Name = name,
            Description = "Test valuable",
            Weight = 1,
            RequiredLevel = requiredLevel,
            ItemType = nameof(ItemType.Valuable),
            IsCore = true
        };
    }

    protected Weapon CreateWeapon(
        string name,
        int requiredLevel = 1,
        DamageType damageType = DamageType.Martial)
    {
        return new Weapon(_randomProviderMock.Object)
        {
            Name = name,
            Description = "Test weapon",
            Weight = 1,
            RequiredLevel = requiredLevel,
            ItemType = nameof(ItemType.Weapon),
            DamageType = damageType,
            IsCore = true
        };
    }

    protected Armor CreateArmor(
        string name,
        int requiredLevel = 1,
        ArmorType armorType = ArmorType.Chest)
    {
        return new Armor(_randomProviderMock.Object)
        {
            Name = name,
            Description = "Test armor",
            Weight = 1,
            RequiredLevel = requiredLevel,
            ItemType = nameof(ItemType.Armor),
            ArmorType = armorType,
            IsCore = true
        };
    }

    protected Consumable CreateConsumable(
        string name,
        int requiredLevel = 1,
        ConsumableType consumableType = ConsumableType.Health)
    {
        return new Consumable(_randomProviderMock.Object)
        {
            Name = name,
            Description = "Test consumable",
            Weight = 1,
            RequiredLevel = requiredLevel,
            ItemType = nameof(ItemType.Consumable),
            ConsumableType = consumableType,
            IsCore = true
        };
    }

    protected static decimal CalculateExpectedValuableBudget(
        int level,
        int numMonsters,
        bool campaign,
        double randomValue = 0.5)
    {
        decimal baseGold =
            0.75M * level * level + 14.25M;

        decimal monsterBonus =
            numMonsters * (3M + level * 0.3M);

        decimal targetBudget =
            (baseGold + monsterBonus) * 0.40M;

        targetBudget *=
            0.90M + (decimal)randomValue * 0.20M;

        if (campaign)
            targetBudget *= 1.20M;

        return Math.Max(targetBudget, numMonsters);
    }

    protected void SetupWeaponAndArmorSelection()
    {
        _randomProviderMock
            .SetupSequence(r => r.Next(2))
            .Returns(0)  // Select weapon.
            .Returns(1)  // Select armor.
            .Returns(0); // Shuffle equipment.
    }
}