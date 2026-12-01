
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
        
        var originalPrice = _floor.StockRefreshPrice;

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
        
        Assert.AreEqual(
            originalPrice,
            _floor.StockRefreshPrice);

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
        
        var originalPrice = _floor.StockRefreshPrice;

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
        
        Assert.AreEqual(
            originalPrice,
            _floor.StockRefreshPrice);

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
            .Returns(() =>
            [
                new Weapon { Name = "New Sword" }
            ]);

        Assert.AreEqual(15, _floor.StockRefreshPrice);

        // Act - first refresh.
        _floor.RefreshMerchantStock();

        // Assert
        Assert.AreEqual(30, _floor.StockRefreshPrice);

        // Act - second refresh.
        _floor.RefreshMerchantStock();

        // Assert
        Assert.AreEqual(60, _floor.StockRefreshPrice);

        // Act - third refresh.
        _floor.RefreshMerchantStock();

        // Assert
        Assert.AreEqual(120, _floor.StockRefreshPrice);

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
    public void RefreshMerchantStock_NewFloor_ResetsToLevelBasedPrice()
    {
        // Arrange
        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(It.IsAny<int>()))
            .Returns(() =>
            [
                new Weapon { Name = "Merchant Sword" }
            ]);

        _floor.RefreshMerchantStock();
        _floor.RefreshMerchantStock();
        _floor.RefreshMerchantStock();

        Assert.AreEqual(120, _floor.StockRefreshPrice);

        // Act - create a new floor.
        var nextFloor = new Floor(
            _itemFactoryMock.Object,
            _randomProviderMock.Object)
        {
            Level = 6
        };

        // Assert
        Assert.AreEqual(17, nextFloor.StockRefreshPrice);

        // The previous floor retains its refresh price.
        Assert.AreEqual(120, _floor.StockRefreshPrice);

        // The new floor starts its own refresh progression.
        nextFloor.RefreshMerchantStock();

        Assert.AreEqual(34, nextFloor.StockRefreshPrice);
        Assert.AreEqual(120, _floor.StockRefreshPrice);

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(6),
            Times.Once);

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(5),
            Times.Exactly(3));
    }
    
    private void AdvanceRefreshPrice(int refreshCount)
    {
        for (int i = 0; i < refreshCount; i++)
        {
            _floor.RefreshMerchantStock();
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
    public void StockRefreshPrice_ScalesWithFloorLevel(
        int level,
        int expectedPrice)
    {
        // Arrange
        var floor = new Floor(
            _itemFactoryMock.Object,
            _randomProviderMock.Object)
        {
            Level = level
        };

        // Act
        var price = floor.StockRefreshPrice;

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
    public void StockRefreshPrice_ExtremeLevel_CapsAtMaximum(
        int level)
    {
        // Arrange
        var floor = new Floor(
            _itemFactoryMock.Object,
            _randomProviderMock.Object)
        {
            Level = level
        };

        // Act
        var price = floor.StockRefreshPrice;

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

        Assert.AreEqual(960, _floor.StockRefreshPrice);

        var replacement = new Weapon
        {
            Name = "Replacement Sword"
        };

        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        // Act
        _floor.RefreshMerchantStock();

        // Assert
        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        CollectionAssert.AreEqual(
            new List<Item> { replacement },
            _floor.GetMerchantItems().ToList());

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

        Assert.AreEqual(1000, _floor.StockRefreshPrice);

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
            _floor.RefreshMerchantStock();

            Assert.AreEqual(
                1000,
                _floor.StockRefreshPrice,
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

        Assert.AreEqual(1000, _floor.StockRefreshPrice);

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
        _floor.RefreshMerchantStock();

        // Assert
        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        var stock = _floor.GetMerchantItems().ToList();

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

        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        var originalStock = _floor.GetMerchantItems().ToList();

        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Throws(new InvalidOperationException(
                "Merchant stock generation failed."));

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(
                () => _floor.RefreshMerchantStock());

        // Assert
        Assert.AreEqual(
            "Merchant stock generation failed.",
            exception.Message);

        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        CollectionAssert.AreEqual(
            originalStock,
            _floor.GetMerchantItems().ToList());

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
            _floor.StockRefreshPrice);

        var replacement = new Weapon
        {
            Name = "Replacement Sword"
        };

        _itemFactoryMock
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        // Act
        _floor.UpdateMerchantItems();

        // Assert
        Assert.AreEqual(
            expectedPrice,
            _floor.StockRefreshPrice);

        CollectionAssert.AreEqual(
            new List<Item> { replacement },
            _floor.GetMerchantItems().ToList());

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

        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        _itemFactoryMock
            .Setup(f => f.TargetedStockRefresh(
                purchasedWeapon, _floor.Level))
            .Returns(replacementWeapon);

        // Act
        _floor.RestockPurchasedItem(purchasedWeapon);

        // Assert
        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        CollectionAssert.AreEquivalent(
            new List<Item>
            {
                remainingArmor,
                replacementWeapon
            },
            _floor.GetMerchantItems().ToList());

        _itemFactoryMock.Verify(
            f => f.TargetedStockRefresh(
                purchasedWeapon, _floor.Level),
            Times.Once);

        _itemFactoryMock.Verify(
            f => f.CreateMerchantItems(It.IsAny<int>()),
            Times.Never);
    }
}
