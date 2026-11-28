
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Models;

[TestClass]
public class FloorMerchantRefreshTests
{
    private Mock<IItemFactory> _itemFactoryMock = null!;
    private Mock<IRandomProvider> _randomProviderMock = null!;
    private Floor _floor = null!;

    [TestInitialize]
    public void Setup()
    {
        _itemFactoryMock = new Mock<IItemFactory>();
        _randomProviderMock = new Mock<IRandomProvider>();

        _floor = new Floor(
            _itemFactoryMock.Object,
            _randomProviderMock.Object)
        {
            Level = 5
        };
    }

    private void SetInitialStock(params Item[] items)
    {
        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns(items.ToList());

        _floor.UpdateMerchantItems();

        _itemFactoryMock.Invocations.Clear();
    }

    [TestMethod]
    public void RestockPurchasedItem_ValidReplacement_AddsToMerchantStock()
    {
        // Arrange
        var purchasedWeapon = new Weapon
        {
            Id = 1,
            Name = "Iron Sword"
        };

        var remainingArmor = new Armor
        {
            Id = 2,
            Name = "Leather Armor"
        };

        var replacementWeapon = new Weapon
        {
            Id = 3,
            Name = "Steel Sword"
        };

        // Simulate the purchased item already being removed.
        SetInitialStock(remainingArmor);

        _itemFactoryMock
            .Setup(f => f.TargetedStockRefresh(
                purchasedWeapon, _floor.Level))
            .Returns(replacementWeapon);

        // Act
        _floor.RestockPurchasedItem(purchasedWeapon);

        // Assert
        var stock = _floor.GetMerchantItems();

        Assert.AreEqual(2, stock.Count);
        CollectionAssert.Contains(stock.ToList(), remainingArmor);
        CollectionAssert.Contains(stock.ToList(), replacementWeapon);
        CollectionAssert.DoesNotContain(stock.ToList(), purchasedWeapon);

        _itemFactoryMock.Verify(
            f => f.TargetedStockRefresh(
                purchasedWeapon, _floor.Level),
            Times.Once);
    }

    [TestMethod]
    public void RestockPurchasedItem_NoReplacement_LeavesStockUnchanged()
    {
        // Arrange
        var purchasedWeapon = new Weapon
        {
            Id = 1,
            Name = "Iron Sword"
        };

        var remainingArmor = new Armor
        {
            Id = 2,
            Name = "Leather Armor"
        };

        SetInitialStock(remainingArmor);

        _itemFactoryMock
            .Setup(f => f.TargetedStockRefresh(
                purchasedWeapon, _floor.Level))
            .Returns((Item?)null);

        var originalStock = _floor.GetMerchantItems().ToList();

        // Act
        _floor.RestockPurchasedItem(purchasedWeapon);

        // Assert
        var stock = _floor.GetMerchantItems();

        Assert.AreEqual(originalStock.Count, stock.Count);
        CollectionAssert.AreEqual(
            originalStock,
            stock.ToList());

        _itemFactoryMock.Verify(
            f => f.TargetedStockRefresh(
                purchasedWeapon, _floor.Level),
            Times.Once);
    }

    [TestMethod]
    public void RestockPurchasedItem_FactoryThrows_LeavesStockUnchanged()
    {
        // Arrange
        var purchasedWeapon = new Weapon
        {
            Id = 1,
            Name = "Iron Sword"
        };

        var existingArmor = new Armor
        {
            Id = 2,
            Name = "Leather Armor"
        };

        var existingWeapon = new Weapon
        {
            Id = 3,
            Name = "Steel Sword"
        };

        SetInitialStock(existingArmor, existingWeapon);

        var originalStock = _floor.GetMerchantItems().ToList();
        var originalPrice = _floor.StockRefreshPrice;

        _itemFactoryMock
            .Setup(f => f.TargetedStockRefresh(
                purchasedWeapon, _floor.Level))
            .Throws(new InvalidOperationException(
                "Targeted restock failed."));

        // Act
        var ex = Assert.ThrowsException<InvalidOperationException>(
            () => _floor.RestockPurchasedItem(purchasedWeapon));

        // Assert
        Assert.AreEqual("Targeted restock failed.", ex.Message);

        CollectionAssert.AreEqual(
            originalStock,
            _floor.GetMerchantItems().ToList());

        Assert.AreEqual(
            originalPrice,
            _floor.StockRefreshPrice);
    }

    [TestMethod]
    public void RefreshMerchantStock_Success_ReplacesAllStock()
    {
        // Arrange
        var originalWeapon = new Weapon
        {
            Id = 1,
            Name = "Iron Sword"
        };

        var originalArmor = new Armor
        {
            Id = 2,
            Name = "Leather Armor"
        };

        SetInitialStock(originalWeapon, originalArmor);

        var newWeapon = new Weapon
        {
            Id = 3,
            Name = "Steel Sword"
        };

        var newArmor = new Armor
        {
            Id = 4,
            Name = "Chainmail"
        };

        var newStock = new List<Item>
        {
            newWeapon,
            newArmor
        };

        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns(newStock);

        // Act
        _floor.RefreshMerchantStock();

        // Assert
        var stock = _floor.GetMerchantItems();

        Assert.AreEqual(2, stock.Count);

        CollectionAssert.AreEqual(
            newStock,
            stock.ToList());

        CollectionAssert.DoesNotContain(
            stock.ToList(),
            originalWeapon);

        CollectionAssert.DoesNotContain(
            stock.ToList(),
            originalArmor);

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Once);
    }

    [TestMethod]
    public void RefreshMerchantStock_Success_DoublesNextPrice()
    {
        // Arrange
        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns(() => new List<Item>
            {
                new Weapon { Name = "New Sword" }
            });

        Assert.AreEqual(5, _floor.StockRefreshPrice);

        // Act - first refresh.
        _floor.RefreshMerchantStock();

        // Assert
        Assert.AreEqual(10, _floor.StockRefreshPrice);

        // Act - second refresh.
        _floor.RefreshMerchantStock();

        // Assert
        Assert.AreEqual(20, _floor.StockRefreshPrice);

        // Act - third refresh.
        _floor.RefreshMerchantStock();

        // Assert
        Assert.AreEqual(40, _floor.StockRefreshPrice);

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Exactly(3));
    }

    [TestMethod]
    public void RefreshMerchantStock_FactoryThrows_PreservesStockAndPrice()
    {
        // Arrange
        var existingWeapon = new Weapon
        {
            Id = 1,
            Name = "Iron Sword"
        };

        var existingArmor = new Armor
        {
            Id = 2,
            Name = "Leather Armor"
        };

        SetInitialStock(existingWeapon, existingArmor);

        var originalStock = _floor.GetMerchantItems().ToList();
        var originalPrice = _floor.StockRefreshPrice;

        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Throws(new InvalidOperationException(
                "Merchant stock generation failed."));

        // Act
        var ex = Assert.ThrowsException<InvalidOperationException>(
            () => _floor.RefreshMerchantStock());

        // Assert
        Assert.AreEqual(
            "Merchant stock generation failed.",
            ex.Message);

        CollectionAssert.AreEqual(
            originalStock,
            _floor.GetMerchantItems().ToList());

        Assert.AreEqual(
            originalPrice,
            _floor.StockRefreshPrice);

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Once);
    }

    [TestMethod]
    public void RefreshMerchantStock_NewFloor_StartsAtFiveGold()
    {
        // Arrange
        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(It.IsAny<int>()))
            .Returns(() => new List<Item>
            {
                new Weapon { Name = "Merchant Sword" }
            });

        // Refresh the first floor several times.
        _floor.RefreshMerchantStock();
        _floor.RefreshMerchantStock();
        _floor.RefreshMerchantStock();

        Assert.AreEqual(40, _floor.StockRefreshPrice);

        // Act - create a new floor.
        var nextFloor = new Floor(
            _itemFactoryMock.Object,
            _randomProviderMock.Object)
        {
            Level = 6
        };

        // Assert
        Assert.AreEqual(5, nextFloor.StockRefreshPrice);

        // The previous floor retains its refresh price.
        Assert.AreEqual(40, _floor.StockRefreshPrice);

        // The new floor starts its own refresh progression.
        nextFloor.RefreshMerchantStock();

        Assert.AreEqual(10, nextFloor.StockRefreshPrice);
        Assert.AreEqual(40, _floor.StockRefreshPrice);

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(6),
            Times.Once);
    }
}
