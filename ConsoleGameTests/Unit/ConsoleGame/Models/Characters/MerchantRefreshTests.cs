using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Items;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Models.Characters;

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

        _floor = new Floor(_randomProviderMock.Object, new Merchant(_itemFactoryMock.Object))
        {
            Level = 5
        };
    }

    private void SetInitialStock(params Item[] items)
    {
        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([.. items]);

        _floor.Merchant.UpdateMerchantItems(_floor.Level);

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

        var originalPrice = _floor.Merchant.StockRefreshPrice(_floor.Level);

        // Simulate the purchased item already being removed.
        SetInitialStock(remainingArmor);

        _itemFactoryMock
            .Setup(f => f.TargetedStockRefresh(
                purchasedWeapon, _floor.Level))
            .Returns(replacementWeapon);

        // Act
        _floor.Merchant.RestockPurchasedItem(purchasedWeapon, _floor.Level);

        // Assert
        var stock = _floor.Merchant.GetMerchantItems();

        Assert.AreEqual(2, stock.Count);
        CollectionAssert.Contains(stock.ToList(), remainingArmor);
        CollectionAssert.Contains(stock.ToList(), replacementWeapon);
        CollectionAssert.DoesNotContain(stock.ToList(), purchasedWeapon);

        _itemFactoryMock.Verify(
            f => f.TargetedStockRefresh(
                purchasedWeapon, _floor.Level),
            Times.Once);

        Assert.AreEqual(
            originalPrice,
            _floor.Merchant.StockRefreshPrice(_floor.Level));

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(It.IsAny<int>()),
            Times.Never);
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

        var originalPrice = _floor.Merchant.StockRefreshPrice(_floor.Level);

        SetInitialStock(remainingArmor);

        _itemFactoryMock
            .Setup(f => f.TargetedStockRefresh(
                purchasedWeapon, _floor.Level))
            .Returns((Item?)null);

        var originalStock = _floor.Merchant.GetMerchantItems().ToList();

        // Act
        _floor.Merchant.RestockPurchasedItem(purchasedWeapon, _floor.Level);

        // Assert
        var stock = _floor.Merchant.GetMerchantItems();

        Assert.AreEqual(originalStock.Count, stock.Count);
        CollectionAssert.AreEqual(
            originalStock,
            stock.ToList());

        _itemFactoryMock.Verify(
            f => f.TargetedStockRefresh(
                purchasedWeapon, _floor.Level),
            Times.Once);

        Assert.AreEqual(
            originalPrice,
            _floor.Merchant.StockRefreshPrice(_floor.Level));

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(It.IsAny<int>()),
            Times.Never);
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

        var originalStock = _floor.Merchant.GetMerchantItems().ToList();
        var originalPrice = _floor.Merchant.StockRefreshPrice(_floor.Level);

        _itemFactoryMock
            .Setup(f => f.TargetedStockRefresh(
                purchasedWeapon, _floor.Level))
            .Throws(new InvalidOperationException(
                "Targeted restock failed."));

        // Act
        var ex = Assert.ThrowsException<InvalidOperationException>(
            () => _floor.Merchant.RestockPurchasedItem(purchasedWeapon, _floor.Level));

        // Assert
        Assert.AreEqual("Targeted restock failed.", ex.Message);

        CollectionAssert.AreEqual(
            originalStock,
            _floor.Merchant.GetMerchantItems().ToList());

        Assert.AreEqual(
            originalPrice,
            _floor.Merchant.StockRefreshPrice(_floor.Level));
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
        _floor.Merchant.RefreshMerchantStock(_floor.Level);

        // Assert
        var stock = _floor.Merchant.GetMerchantItems();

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
            .Returns(() =>
            [
                new Weapon { Name = "New Sword" }
            ]);

        Assert.AreEqual(15, _floor.Merchant.StockRefreshPrice(_floor.Level));

        // Act - first refresh.
        _floor.Merchant.RefreshMerchantStock(_floor.Level);

        // Assert
        Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

        // Act - second refresh.
        _floor.Merchant.RefreshMerchantStock(_floor.Level);

        // Assert
        Assert.AreEqual(60, _floor.Merchant.StockRefreshPrice(_floor.Level));

        // Act - third refresh.
        _floor.Merchant.RefreshMerchantStock(_floor.Level);

        // Assert
        Assert.AreEqual(120, _floor.Merchant.StockRefreshPrice(_floor.Level));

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

        var originalStock = _floor.Merchant.GetMerchantItems().ToList();
        var originalPrice = _floor.Merchant.StockRefreshPrice(_floor.Level);

        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Throws(new InvalidOperationException(
                "Merchant stock generation failed."));

        // Act
        var ex = Assert.ThrowsException<InvalidOperationException>(
            () => _floor.Merchant.RefreshMerchantStock(_floor.Level));

        // Assert
        Assert.AreEqual(
            "Merchant stock generation failed.",
            ex.Message);

        CollectionAssert.AreEqual(
            originalStock,
            _floor.Merchant.GetMerchantItems().ToList());

        Assert.AreEqual(
            originalPrice,
            _floor.Merchant.StockRefreshPrice(_floor.Level));

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Once);
    }

    [TestMethod]
    public void RefreshMerchantStock_NewFloor_ResetsToLevelBasedPrice()
    {
        // Arrange
        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(It.IsAny<int>()))
            .Returns(() =>
            [
                new Weapon { Name = "Merchant Sword" }
            ]);

        _floor.Merchant.RefreshMerchantStock(_floor.Level);
        _floor.Merchant.RefreshMerchantStock(_floor.Level);
        _floor.Merchant.RefreshMerchantStock(_floor.Level);

        Assert.AreEqual(120, _floor.Merchant.StockRefreshPrice(_floor.Level));

        // Act - create a new floor with an independent merchant.
        var nextFloor = new Floor(_randomProviderMock.Object, new Merchant(_itemFactoryMock.Object))
        {
            Level = 6
        };

        // Assert
        Assert.AreNotSame(_floor.Merchant, nextFloor.Merchant);
        Assert.AreEqual(17, nextFloor.Merchant.StockRefreshPrice(nextFloor.Level));

        // The previous floor retains its refresh price.
        Assert.AreEqual(120, _floor.Merchant.StockRefreshPrice(_floor.Level));

        // The new floor starts its own refresh progression.
        nextFloor.Merchant.RefreshMerchantStock(nextFloor.Level);

        Assert.AreEqual(34, nextFloor.Merchant.StockRefreshPrice(nextFloor.Level));
        Assert.AreEqual(120, _floor.Merchant.StockRefreshPrice(_floor.Level));

        _itemFactoryMock.Verify(f => f.CreateMerchantItems(6), Times.Once);
        _itemFactoryMock.Verify(f => f.CreateMerchantItems(5), Times.Exactly(3));
        _itemFactoryMock.VerifyNoOtherCalls();
    }

    private void AdvanceRefreshPrice(int refreshCount)
    {
        for (int i = 0; i < refreshCount; i++)
        {
            _floor.Merchant.RefreshMerchantStock(_floor.Level);
        }

        _itemFactoryMock.Invocations.Clear();
    }

    [DataTestMethod]
    [DataRow(1, 7)]
    [DataRow(2, 9)]
    [DataRow(5, 15)]
    [DataRow(10, 25)]
    [DataRow(15, 35)]
    [DataRow(20, 45)]
    [DataRow(50, 105)]
    [DataRow(100, 205)]
    [DataRow(497, 999)]
    [DataRow(498, 1000)]
    public void StockRefreshPrice_ScalesWithFloorLevel(int level, int expectedPrice)
    {
        // Arrange
        var floor = new Floor(_randomProviderMock.Object, new Merchant(_itemFactoryMock.Object))
        {
            Level = level
        };

        // Act
        var price = floor.Merchant.StockRefreshPrice(floor.Level);

        // Assert
        Assert.AreEqual(expectedPrice, price);

        _itemFactoryMock.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(499)]
    [DataRow(500)]
    [DataRow(1000)]
    [DataRow(1000000)]
    [DataRow(int.MaxValue)]
    public void StockRefreshPrice_ExtremeLevel_CapsAtMaximum(int level)
    {
        // Arrange
        var floor = new Floor(_randomProviderMock.Object, new Merchant(_itemFactoryMock.Object))
        {
            Level = level
        };

        // Act
        var price = floor.Merchant.StockRefreshPrice(floor.Level);

        // Assert
        Assert.AreEqual(1000, price);

        _itemFactoryMock.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void RefreshMerchantStock_PriceWouldExceedMaximum_CapsAtMaximum()
    {
        // Arrange
        SetInitialStock(
            new Weapon { Name = "Original Sword" });

        AdvanceRefreshPrice(6);

        Assert.AreEqual(960, _floor.Merchant.StockRefreshPrice(_floor.Level));

        var replacement = new Weapon
        {
            Name = "Replacement Sword"
        };

        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        // Act
        _floor.Merchant.RefreshMerchantStock(_floor.Level);

        // Assert
        Assert.AreEqual(1000, _floor.Merchant.StockRefreshPrice(_floor.Level));

        CollectionAssert.AreEqual(
            new List<Item> { replacement },
            _floor.Merchant.GetMerchantItems().ToList());

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Once);
    }

    [TestMethod]
    public void RefreshMerchantStock_RepeatedRefreshesAtMaximum_DoesNotOverflow()
    {
        // Arrange
        SetInitialStock(
            new Weapon { Name = "Original Sword" });

        AdvanceRefreshPrice(7);

        Assert.AreEqual(1000, _floor.Merchant.StockRefreshPrice(_floor.Level));

        const int refreshCount = 100;

        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns(() =>
            [
                new Weapon { Name = "Replacement Sword" }
            ]);

        // Act and Assert
        for (int i = 0; i < refreshCount; i++)
        {
            _floor.Merchant.RefreshMerchantStock(_floor.Level);

            Assert.AreEqual(
                1000,
                _floor.Merchant.StockRefreshPrice(_floor.Level),
                $"Refresh price changed on iteration {i + 1}.");
        }

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Exactly(refreshCount));
    }

    [TestMethod]
    public void RefreshMerchantStock_AlreadyAtMaximum_StillReplacesStock()
    {
        // Arrange
        var originalWeapon = new Weapon
        {
            Name = "Original Sword"
        };

        var originalArmor = new Armor
        {
            Name = "Original Armor"
        };

        SetInitialStock(originalWeapon, originalArmor);
        AdvanceRefreshPrice(7);

        Assert.AreEqual(1000, _floor.Merchant.StockRefreshPrice(_floor.Level));

        var replacementWeapon = new Weapon
        {
            Name = "Replacement Sword"
        };

        var replacementArmor = new Armor
        {
            Name = "Replacement Armor"
        };

        var replacementStock = new List<Item>
        {
            replacementWeapon,
            replacementArmor
        };

        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns(replacementStock);

        // Act
        _floor.Merchant.RefreshMerchantStock(_floor.Level);

        // Assert
        Assert.AreEqual(1000, _floor.Merchant.StockRefreshPrice(_floor.Level));

        var stock = _floor.Merchant.GetMerchantItems().ToList();

        CollectionAssert.AreEqual(
            replacementStock,
            stock);

        CollectionAssert.DoesNotContain(
            stock,
            originalWeapon);

        CollectionAssert.DoesNotContain(
            stock,
            originalArmor);

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Once);
    }

    [TestMethod]
    public void RefreshMerchantStock_AtMaximum_FactoryThrows_PreservesStockAndPrice()
    {
        // Arrange
        SetInitialStock(
            new Weapon { Name = "Original Sword" },
            new Armor { Name = "Original Armor" });

        AdvanceRefreshPrice(7);

        Assert.AreEqual(1000, _floor.Merchant.StockRefreshPrice(_floor.Level));

        var originalStock = _floor.Merchant.GetMerchantItems().ToList();

        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Throws(new InvalidOperationException(
                "Merchant stock generation failed."));

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(
                () => _floor.Merchant.RefreshMerchantStock(_floor.Level));

        // Assert
        Assert.AreEqual(
            "Merchant stock generation failed.",
            exception.Message);

        Assert.AreEqual(1000, _floor.Merchant.StockRefreshPrice(_floor.Level));

        CollectionAssert.AreEqual(
            originalStock,
            _floor.Merchant.GetMerchantItems().ToList());

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Once);
    }

    [DataTestMethod]
    [DataRow(0, 15)]
    [DataRow(1, 30)]
    [DataRow(3, 120)]
    [DataRow(6, 960)]
    [DataRow(7, 1000)]
    public void UpdateMerchantItems_DoesNotIncreaseRefreshPrice(
        int completedRefreshes,
        int expectedPrice)
    {
        // Arrange
        SetInitialStock(
            new Weapon { Name = "Original Sword" });

        AdvanceRefreshPrice(completedRefreshes);

        Assert.AreEqual(
            expectedPrice,
            _floor.Merchant.StockRefreshPrice(_floor.Level));

        var replacement = new Weapon
        {
            Name = "Replacement Sword"
        };

        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        // Act
        _floor.Merchant.UpdateMerchantItems(_floor.Level);

        // Assert
        Assert.AreEqual(
            expectedPrice,
            _floor.Merchant.StockRefreshPrice(_floor.Level));

        CollectionAssert.AreEqual(
            new List<Item> { replacement },
            _floor.Merchant.GetMerchantItems().ToList());

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Once);
    }

    [TestMethod]
    public void RestockPurchasedItem_AtMaximum_DoesNotChangeRefreshPrice()
    {
        // Arrange
        var purchasedWeapon = new Weapon
        {
            Name = "Purchased Sword"
        };

        var remainingArmor = new Armor
        {
            Name = "Remaining Armor"
        };

        var replacementWeapon = new Weapon
        {
            Name = "Replacement Sword"
        };

        SetInitialStock(remainingArmor);
        AdvanceRefreshPrice(7);

        Assert.AreEqual(1000, _floor.Merchant.StockRefreshPrice(_floor.Level));

        _itemFactoryMock
            .Setup(f => f.TargetedStockRefresh(
                purchasedWeapon, _floor.Level))
            .Returns(replacementWeapon);

        // Act
        _floor.Merchant.RestockPurchasedItem(purchasedWeapon, _floor.Level);

        // Assert
        Assert.AreEqual(1000, _floor.Merchant.StockRefreshPrice(_floor.Level));

        CollectionAssert.AreEquivalent(
            new List<Item>
            {
                remainingArmor,
                replacementWeapon
            },
            _floor.Merchant.GetMerchantItems().ToList());

        _itemFactoryMock.Verify(
            f => f.TargetedStockRefresh(
                purchasedWeapon, _floor.Level),
            Times.Once);

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(It.IsAny<int>()),
            Times.Never);
    }
}
