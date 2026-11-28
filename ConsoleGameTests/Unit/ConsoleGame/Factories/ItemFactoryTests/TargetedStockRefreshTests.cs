
using ConsoleGame.Factories;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Items;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Factories.ItemFactoryTests;

[TestClass]
public class TargetedStockRefreshTests
{
    private Mock<IItemDao> _itemDaoMock = null!;
    private Mock<IRandomProvider> _randomProviderMock = null!;
    private ItemFactory _factory = null!;

    [TestInitialize]
    public void Setup()
    {
        _itemDaoMock = new Mock<IItemDao>();
        _randomProviderMock = new Mock<IRandomProvider>();

        _factory = new ItemFactory(
            _itemDaoMock.Object,
            _randomProviderMock.Object);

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
    }

    private static Weapon CreateWeapon(
        int id,
        string name,
        DamageType damageType)
    {
        return new Weapon
        {
            Id = id,
            Name = name,
            Description = "Test weapon",
            ItemType = nameof(ItemType.Weapon),
            RequiredLevel = 1,
            Weight = 1,
            DamageType = damageType
        };
    }

    private void SetupAvailableItems(params Item[] items)
    {
        _itemDaoMock
            .Setup(d => d.GetItemsAvailableAtLevel(It.IsAny<int>()))
            .Returns(items.ToList());
    }

    [TestMethod]
    public void TargetedStockRefresh_Weapon_MatchesDamageType()
    {
        // Arrange
        const int level = 5;

        var purchasedWeapon = CreateWeapon(
            1, "Iron Sword", DamageType.Martial);

        var magicalWeapon = CreateWeapon(
            2, "Magic Staff", DamageType.Magical);

        var martialWeapon = CreateWeapon(
            3, "Steel Axe", DamageType.Martial);

        // Put the magical weapon first to ensure that
        // damage-type filtering happens before random selection.
        SetupAvailableItems(
            magicalWeapon,
            martialWeapon);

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

        Assert.AreEqual("Steel Axe", replacement.Name);
        Assert.AreNotSame(martialWeapon, replacement);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Once);
    }

    [TestMethod]
    public void TargetedStockRefresh_Weapon_NoMatchingDamageType_ReturnsNull()
    {
        // Arrange
        const int level = 5;

        var purchasedWeapon = CreateWeapon(
            1, "Iron Sword", DamageType.Martial);

        var magicalWeapon1 = CreateWeapon(
            2, "Magic Staff", DamageType.Magical);

        var magicalWeapon2 = CreateWeapon(
            3, "Enchanted Wand", DamageType.Magical);

        SetupAvailableItems(
            magicalWeapon1,
            magicalWeapon2);

        // Act
        var result = _factory.TargetedStockRefresh(
            purchasedWeapon, level);

        // Assert
        Assert.IsNull(result);

        // No random selection should occur because the
        // filtered weapon pool is empty.
        _randomProviderMock.Verify(
            r => r.Next(It.IsAny<int>()),
            Times.Never);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Once);
    }

    [TestMethod]
    public void TargetedStockRefresh_Weapon_AlternativeSameDamageType_PrefersDifferentTemplate()
    {
        // Arrange
        const int level = 5;

        var purchasedWeapon = CreateWeapon(
            1, "Iron Sword", DamageType.Martial);

        // Represents the purchased weapon's original template.
        var originalTemplate = CreateWeapon(
            1, "Iron Sword", DamageType.Martial);

        var magicalWeapon = CreateWeapon(
            2, "Magic Staff", DamageType.Magical);

        var alternativeMartialWeapon = CreateWeapon(
            3, "Steel Axe", DamageType.Martial);

        // The original template appears first.
        // Without alternative filtering, Next(0) would
        // select the same weapon again.
        SetupAvailableItems(
            originalTemplate,
            magicalWeapon,
            alternativeMartialWeapon);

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

        // CreateItem should produce a new instance,
        // not return the database template itself.
        Assert.AreNotSame(
            alternativeMartialWeapon,
            replacement);

        Assert.IsTrue(replacement.AttackPower > 0);
        Assert.IsTrue(replacement.Durability > 0);
        Assert.IsTrue(replacement.Value > 0);

        _randomProviderMock.Verify(
            r => r.Next(1),
            Times.Once);

        _itemDaoMock.Verify(
            d => d.GetItemsAvailableAtLevel(level),
            Times.Once);
    }
}
