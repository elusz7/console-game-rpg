using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.MerchantHelperTests;

[TestClass]
public class RefreshTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IItemFactory> _factory = null!;
    private Mock<IRandomProvider> _random = null!;
    private MerchantHelper _merchant = null!;
    private Floor _floor = null!;
    private Player _player = null!;
    private List<string> _messages = null!;
    private int _menuCalls;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>();
        _output = new Mock<IOutputManager>();
        _factory = new Mock<IItemFactory>();
        _random = new Mock<IRandomProvider>();
        _messages = [];
        _menuCalls = 0;

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, _) => _messages.Add(message));

        // For these tests, there are no eligible purification, reforging, or
        // enchanting services. Menu: Buy=1, Sell=2, Refresh=3, Exit=4.
        _input.Setup(i => i.ReadInt(
                It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()))
            .Returns((string _, int? max, bool _) =>
                _menuCalls++ == 0 ? 3 : max ?? 1);

        _player = new Player
        {
            Id = 17,
            Name = "Merchant Test Hero",
            Level = 5,
            Archetype = new Archetype { ArchetypeType = ArchetypeType.Martial },
            Inventory = new Inventory
            {
                Id = 9, Gold = 100m, Capacity = 100m
            }
        };
        _player.Inventory.Player = _player;

        _floor = new Floor(_factory.Object, _random.Object)
        {
            Level = 5,
            HasMetMerchant = true
        };

        _merchant = new MerchantHelper(
            _input.Object, _output.Object, _random.Object,
            Mock.Of<IRecipeDao>(), NullLogger<MerchantHelper>.Instance);
    }

    private static Weapon Weapon(string name, decimal value = 20m) => new()
    {
        Name = name,
        Value = value,
        Weight = 1m,
        RequiredLevel = 5,
        AttackPower = 5,
        Durability = 10,
        DamageType = DamageType.Martial,
        ItemType = nameof(ItemType.Weapon)
    };

    private void SetStock(params Item[] items)
    {
        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns(items.ToList());
        _floor.UpdateMerchantItems();
        _factory.Invocations.Clear();
    }

    private void ChooseBuyThenExit()
    {
        _menuCalls = 0;
        _input.Setup(i => i.ReadInt(
                It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()))
            .Returns((string _, int? max, bool _) =>
                _menuCalls++ == 0 ? 1 : max ?? 1);
    }

    private void SelectForPurchase(Item item) =>
        _input.Setup(i => i.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), "buy"))
            .Returns(item);

    private void Meet() => _merchant.Meeting(_floor, _player);

    private bool HasMessage(string fragment) =>
        _messages.Any(message => message.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    [TestMethod]
    public void Meeting_RefreshStock_Success_DeductsGoldAndDoublesPrice()
    {
        var oldItem = Weapon("Old sword");
        var newItem = Weapon("New sword");
        SetStock(oldItem);

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([newItem]);

        Meet();

        Assert.AreEqual(85M, _player.AvailableGold());
        Assert.AreEqual(30, _floor.StockRefreshPrice);
        CollectionAssert.AreEqual(new List<Item> { newItem }, _floor.GetMerchantItems().ToList());
        Assert.IsTrue(HasMessage("refreshed"));
        _factory.Verify(f => f.CreateMerchantItems(_floor.Level), Times.Once);
    }

    [TestMethod]
    public void Meeting_RefreshStock_InsufficientGold_DoesNotRefresh()
    {
        var originalItem = Weapon("Original sword");
        SetStock(originalItem);
        _player.Inventory.Gold = 4;

        Meet();

        Assert.AreEqual(4m, _player.AvailableGold());
        Assert.AreEqual(15, _floor.StockRefreshPrice);
        CollectionAssert.AreEqual(new List<Item> { originalItem }, _floor.GetMerchantItems().ToList());
        Assert.IsTrue(HasMessage("don't have enough gold"));
        _factory.Verify(f => f.CreateMerchantItems(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void Meeting_RefreshStock_FactoryThrows_RefundsGold()
    {
        var originalItem = Weapon("Original sword");
        _player.Inventory.Gold = 100.75M;
        SetStock(originalItem);

        var error = new InvalidOperationException("Stock generation failed.");
        _factory.Setup(f => f.CreateMerchantItems(_floor.Level)).Throws(error);

        var ex = Assert.ThrowsException<InvalidOperationException>(Meet);

        Assert.AreSame(error, ex);
        Assert.AreEqual(100.75M, _player.AvailableGold());
        Assert.AreEqual(15, _floor.StockRefreshPrice);
        CollectionAssert.AreEqual(new List<Item> { originalItem }, _floor.GetMerchantItems().ToList());
        _factory.Verify(f => f.CreateMerchantItems(_floor.Level), Times.Once);
    }

    [TestMethod]
    public void Meeting_BuyItem_Success_RestocksPurchasedItem()
    {
        var purchased = Weapon("Iron sword");
        var remaining = Weapon("Steel sword");
        var replacement = Weapon("Bronze sword");
        SetStock(purchased, remaining);
        ChooseBuyThenExit();
        SelectForPurchase(purchased);

        _factory.Setup(f => f.TargetedStockRefresh(purchased, _floor.Level))
            .Returns(replacement);

        Meet();

        Assert.IsTrue(_player.Inventory.Items.Contains(purchased));
        Assert.AreSame(_player.Inventory, purchased.Inventory);
        Assert.AreEqual(80m, _player.AvailableGold());
        CollectionAssert.AreEquivalent(new List<Item> { remaining, replacement },
            _floor.GetMerchantItems().ToList());
        Assert.IsTrue(HasMessage("has been purchased"));
        _factory.Verify(f => f.TargetedStockRefresh(purchased, _floor.Level), Times.Once);
    }

    [TestMethod]
    public void Meeting_BuyItem_Failure_DoesNotRestock()
    {
        var expensive = Weapon("Unaffordable sword", 150m);
        SetStock(expensive);
        ChooseBuyThenExit();
        SelectForPurchase(expensive);

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.IsFalse(_player.Inventory.Items.Contains(expensive));
        CollectionAssert.AreEqual(new List<Item> { expensive }, _floor.GetMerchantItems().ToList());
        Assert.IsTrue(HasMessage("issue with your purchase"));
        _factory.Verify(f => f.TargetedStockRefresh(It.IsAny<Item>(), It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void Meeting_BuyItem_RestockThrows_PurchaseStillSucceeds()
    {
        var purchased = Weapon("Iron sword");
        var remaining = Weapon("Steel sword");
        SetStock(purchased, remaining);
        ChooseBuyThenExit();
        SelectForPurchase(purchased);

        _factory.Setup(f => f.TargetedStockRefresh(purchased, _floor.Level))
            .Throws(new InvalidOperationException("Restock failed."));

        // Restocking is best-effort: the purchase must not be rolled back.
        Meet();

        Assert.IsTrue(_player.Inventory.Items.Contains(purchased));
        Assert.AreSame(_player.Inventory, purchased.Inventory);
        Assert.AreEqual(80m, _player.AvailableGold());
        CollectionAssert.AreEqual(new List<Item> { remaining }, _floor.GetMerchantItems().ToList());
        Assert.IsTrue(HasMessage("has been purchased"));
        Assert.IsTrue(HasMessage("couldn't restock"));
        _factory.Verify(f => f.TargetedStockRefresh(purchased, _floor.Level), Times.Once);
    }


    [TestMethod]
    public void Meeting_RefreshStock_MultiplePurchases_DoesNotIncreaseRefreshPrice()
    {
        // Arrange
        var firstWeapon = Weapon("Iron Sword", 20.75M);
        var secondWeapon = Weapon("Steel Sword", 30.25M);
        
        var firstReplacement = Weapon("Bronze Sword");
        var secondReplacement = Weapon("Battle Axe");

        SetStock(firstWeapon, secondWeapon);

        _factory
            .Setup(f => f.TargetedStockRefresh(
                firstWeapon, _floor.Level))
            .Returns(firstReplacement);

        _factory
            .Setup(f => f.TargetedStockRefresh(
                secondWeapon, _floor.Level))
            .Returns(secondReplacement);

        var selectedItems = new Queue<Item>(
            [firstWeapon, secondWeapon]);

        _input
            .Setup(i => i.SelectItem(
                It.IsAny<string>(),
                It.IsAny<List<Item>>(),
                "buy"))
            .Returns(selectedItems.Dequeue);

        // Buy twice, then exit.
        // Menu: Buy=1, Sell=2, Refresh=3, Exit=4.
        var menuChoices = new Queue<int>([1, 1, 4]);

        _input
            .Setup(i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()))
            .Returns((string _, int? _, bool _) =>
                menuChoices.Dequeue());

        var initialGold = _player.Inventory.Gold;

        var firstPrice = firstWeapon.GetBuyPrice();
        var secondPrice = secondWeapon.GetBuyPrice();

        // Act
        Meet();

        // Assert
        Assert.AreEqual(
            initialGold - firstPrice - secondPrice,
            _player.AvailableGold());

        Assert.AreEqual(
            15,
            _floor.StockRefreshPrice,
            "Automatic restocking must not increase the paid refresh fee.");

        CollectionAssert.Contains(
            _player.Inventory.Items,
            firstWeapon);

        CollectionAssert.Contains(
            _player.Inventory.Items,
            secondWeapon);

        CollectionAssert.AreEquivalent(
            new List<Item>
            {
                firstReplacement,
                secondReplacement
            },
            _floor.GetMerchantItems().ToList());

        _factory.Verify(
            f => f.TargetedStockRefresh(
                firstWeapon, _floor.Level),
            Times.Once);

        _factory.Verify(
            f => f.TargetedStockRefresh(
                secondWeapon, _floor.Level),
            Times.Once);

        // Buying items must not regenerate the entire shop.
        _factory.Verify(
            f => f.CreateMerchantItems(It.IsAny<int>()),
            Times.Never);
    }


    [TestMethod]
    public void Meeting_RefreshStock_InsufficientGold_CanStillPurchaseItem()
    {
        // Arrange
        _player.Inventory.Gold = 4;

        var affordableWeapon = Weapon("Budget Sword", 3m);
        var replacement = Weapon("Replacement Sword");

        SetStock(affordableWeapon);

        _factory
            .Setup(f => f.TargetedStockRefresh(
                affordableWeapon, _floor.Level))
            .Returns(replacement);

        SelectForPurchase(affordableWeapon);

        // Attempt refresh, buy the sword, then exit.
        // Menu: Buy=1, Sell=2, Refresh=3, Exit=4.
        var menuChoices = new Queue<int>([3, 1, 4]);

        _input
            .Setup(i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()))
            .Returns((string _, int? _, bool _) =>
                menuChoices.Dequeue());

        // Act
        Meet();

        // Assert
        Assert.AreEqual(1m,
            _player.AvailableGold());

        Assert.AreEqual(
            15,
            _floor.StockRefreshPrice);

        CollectionAssert.Contains(
            _player.Inventory.Items,
            affordableWeapon);

        CollectionAssert.AreEqual(
            new List<Item> { replacement },
            _floor.GetMerchantItems().ToList());

        Assert.IsTrue(
            HasMessage("don't have enough gold"));

        Assert.IsTrue(
            HasMessage("has been purchased"));

        // The unaffordable refresh must not regenerate the shop.
        _factory.Verify(
            f => f.CreateMerchantItems(It.IsAny<int>()),
            Times.Never);

        // The successful purchase must still trigger restocking.
        _factory.Verify(
            f => f.TargetedStockRefresh(
                affordableWeapon, _floor.Level),
            Times.Once);
    }
    
    private void ChooseMenuOptions(params int[] choices)
    {
        var menuChoices = new Queue<int>(choices);

        _input
            .Setup(i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()))
            .Returns((string _, int? max, bool _) =>
                menuChoices.Count > 0
                    ? menuChoices.Dequeue()
                    : max ?? 1);
    }
    
    private void AdvanceRefreshPrice(int refreshCount)
    {
        for (int i = 0; i < refreshCount; i++)
        {
            _floor.RefreshMerchantStock();
        }

        _factory.Invocations.Clear();
    }
    
    [TestMethod]
    public void Meeting_RefreshStock_MultipleRefreshes_DeductsIncreasingPrices()
    {
        // Arrange
        _player.Inventory.Gold = 200M;

        var originalItem = Weapon("Original Sword");
        var firstReplacement = Weapon("First Replacement");
        var secondReplacement = Weapon("Second Replacement");
        var thirdReplacement = Weapon("Third Replacement");

        SetStock(originalItem);

        _factory
            .SetupSequence(f => f.CreateMerchantItems(_floor.Level))
            .Returns([firstReplacement])
            .Returns([secondReplacement])
            .Returns([thirdReplacement]);

        ChooseMenuOptions(3, 3, 3, 4);

        // Act
        Meet();

        // Assert
        // Refresh costs: 15 + 30 + 60 = 105.
        Assert.AreEqual(95M, _player.AvailableGold());

        Assert.AreEqual(120, _floor.StockRefreshPrice);

        CollectionAssert.AreEqual(
            new List<Item> { thirdReplacement },
            _floor.GetMerchantItems().ToList());

        _factory.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Exactly(3));
    }
    
    [TestMethod]
    public void Meeting_RefreshStock_ExactGoldBalance_RefreshesSuccessfully()
    {
        // Arrange
        _player.Inventory.Gold = 15M;

        var originalItem = Weapon("Original Sword");
        var replacement = Weapon("Replacement Sword");

        SetStock(originalItem);

        _factory
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        // Act
        Meet();

        // Assert
        Assert.AreEqual(0M, _player.AvailableGold());
        Assert.AreEqual(30, _floor.StockRefreshPrice);

        CollectionAssert.AreEqual(
            new List<Item> { replacement },
            _floor.GetMerchantItems().ToList());

        Assert.IsTrue(HasMessage("refreshed"));

        _factory.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Once);
    }
    
    [TestMethod]
    public void Meeting_RefreshStock_OneCentShort_DoesNotRefresh()
    {
        // Arrange
        _player.Inventory.Gold = 14.99M;

        var originalItem = Weapon("Original Sword");

        SetStock(originalItem);

        // Act
        Meet();

        // Assert
        Assert.AreEqual(14.99M, _player.AvailableGold());
        Assert.AreEqual(15, _floor.StockRefreshPrice);

        CollectionAssert.AreEqual(
            new List<Item> { originalItem },
            _floor.GetMerchantItems().ToList());

        Assert.IsTrue(HasMessage("don't have enough gold"));

        _factory.Verify(
            f => f.CreateMerchantItems(It.IsAny<int>()),
            Times.Never);
    }
    
    [TestMethod]
    public void Meeting_RefreshStock_FractionalGold_PreservesFractionalBalance()
    {
        // Arrange
        _player.Inventory.Gold = 100.75M;

        var originalItem = Weapon("Original Sword");
        var replacement = Weapon("Replacement Sword");

        SetStock(originalItem);

        _factory
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        // Act
        Meet();

        // Assert
        Assert.AreEqual(85.75M, _player.AvailableGold());
        Assert.AreEqual(30, _floor.StockRefreshPrice);

        CollectionAssert.AreEqual(
            new List<Item> { replacement },
            _floor.GetMerchantItems().ToList());

        _factory.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Once);
    }
    
    [TestMethod]
    public void Meeting_RefreshStock_PriceWouldExceedMaximum_CapsAtMaximum()
    {
        // Arrange
        _player.Inventory.Gold = 2000M;

        var originalItem = Weapon("Original Sword");
        var replacement = Weapon("Replacement Sword");

        SetStock(originalItem);
        AdvanceRefreshPrice(6);

        // Verify the test precondition.
        Assert.AreEqual(960, _floor.StockRefreshPrice);

        _factory
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        // Act
        Meet();

        // Assert
        // Charge the current price of 960, not the new price.
        Assert.AreEqual(1040M, _player.AvailableGold());

        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        CollectionAssert.AreEqual(
            new List<Item> { replacement },
            _floor.GetMerchantItems().ToList());

        Assert.IsTrue(HasMessage("refreshed"));

        _factory.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Once);
    }
    
    [TestMethod]
    public void Meeting_RefreshStock_AtMaximumPrice_StillRefreshesStock()
    {
        // Arrange
        _player.Inventory.Gold = 1500M;

        var originalItem = Weapon("Original Sword");
        var replacement = Weapon("Replacement Sword");

        SetStock(originalItem);
        AdvanceRefreshPrice(7);

        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        _factory
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        // Act
        Meet();

        // Assert
        Assert.AreEqual(500M, _player.AvailableGold());
        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        CollectionAssert.AreEqual(
            new List<Item> { replacement },
            _floor.GetMerchantItems().ToList());

        Assert.IsTrue(HasMessage("refreshed"));

        _factory.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Once);
    }

    [TestMethod]
    public void Meeting_RefreshStock_MultipleRefreshesAtMaximum_PriceRemainsCapped()
    {
        // Arrange
        _player.Inventory.Gold = 3500M;

        var originalItem = Weapon("Original Sword");
        var firstReplacement = Weapon("First Replacement");
        var secondReplacement = Weapon("Second Replacement");
        var thirdReplacement = Weapon("Third Replacement");

        SetStock(originalItem);
        AdvanceRefreshPrice(7);

        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        _factory
            .SetupSequence(f => f.CreateMerchantItems(_floor.Level))
            .Returns([firstReplacement])
            .Returns([secondReplacement])
            .Returns([thirdReplacement]);

        ChooseMenuOptions(3, 3, 3, 4);

        // Act
        Meet();

        // Assert
        Assert.AreEqual(500M, _player.AvailableGold());
        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        CollectionAssert.AreEqual(
            new List<Item> { thirdReplacement },
            _floor.GetMerchantItems().ToList());

        _factory.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Exactly(3));
    }
    
    [TestMethod]
    public void Meeting_RefreshStock_AtMaximumPrice_InsufficientGold_DoesNotRefresh()
    {
        // Arrange
        _player.Inventory.Gold = 999.99M;

        var originalItem = Weapon("Original Sword");

        SetStock(originalItem);
        AdvanceRefreshPrice(7);

        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        // Act
        Meet();

        // Assert
        Assert.AreEqual(999.99M, _player.AvailableGold());
        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        CollectionAssert.AreEqual(
            new List<Item> { originalItem },
            _floor.GetMerchantItems().ToList());

        Assert.IsTrue(HasMessage("don't have enough gold"));

        _factory.Verify(
            f => f.CreateMerchantItems(It.IsAny<int>()),
            Times.Never);
    }
    
    [TestMethod]
    public void Meeting_RefreshStock_AtMaximumPrice_FactoryThrows_RefundsGold()
    {
        // Arrange
        _player.Inventory.Gold = 1500.75M;

        var originalItem = Weapon("Original Sword");

        SetStock(originalItem);
        AdvanceRefreshPrice(7);

        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        _factory
            .Setup(f => f.CreateMerchantItems(_floor.Level))
            .Throws(new InvalidOperationException(
                "Stock generation failed."));

        // Act
        var exception =
            Assert.ThrowsException<InvalidOperationException>(Meet);

        // Assert
        Assert.AreEqual(
            "Stock generation failed.",
            exception.Message);

        Assert.AreEqual(1500.75M, _player.AvailableGold());
        Assert.AreEqual(1000, _floor.StockRefreshPrice);

        CollectionAssert.AreEqual(
            new List<Item> { originalItem },
            _floor.GetMerchantItems().ToList());

        _factory.Verify(
            f => f.CreateMerchantItems(_floor.Level),
            Times.Once);
    }

    [TestMethod]
    public void Meeting_BuyItem_NoRestockCandidate_PurchaseStillSucceedsWithoutChargingRefreshFee()
    {
        var purchased = Weapon("Last Sword", 20.25m);
        SetStock(purchased);
        ChooseBuyThenExit();
        SelectForPurchase(purchased);
        _factory.Setup(f => f.TargetedStockRefresh(purchased, _floor.Level)).Returns((Item?)null);

        Meet();

        Assert.AreSame(purchased, _player.Inventory.Items.Single());
        Assert.AreEqual(79.75m, _player.AvailableGold());
        Assert.AreEqual(0, _floor.GetMerchantItems().Count);
        Assert.AreEqual(15, _floor.StockRefreshPrice);
        Assert.IsTrue(HasMessage("has been purchased"));
        Assert.IsFalse(HasMessage("couldn't restock"));
        _factory.Verify(f => f.CreateMerchantItems(It.IsAny<int>()), Times.Never);
        _factory.Verify(f => f.TargetedStockRefresh(purchased, _floor.Level), Times.Once);
    }

    [DataTestMethod]
    [DataRow(ConsumableType.Health)]
    [DataRow(ConsumableType.Resource)]
    [DataRow(ConsumableType.Durability)]
    public void Meeting_BuyConsumable_RestocksPurchasedSlotOnly(ConsumableType type)
    {
        var purchased = new Consumable { Name = "Purchased Supply", ConsumableType = type, Value = 10.25m, Durability = 2, RequiredLevel = 5 };
        var remaining = Weapon("Remaining Sword");
        var replacement = new Consumable { Name = "Replacement Supply", ConsumableType = type, Value = 12m, Durability = 2, RequiredLevel = 5 };
        SetStock(purchased, remaining);
        ChooseBuyThenExit();
        SelectForPurchase(purchased);
        _factory.Setup(f => f.TargetedStockRefresh(purchased, _floor.Level)).Returns(replacement);

        Meet();

        Assert.AreEqual(89.75m, _player.AvailableGold());
        Assert.AreSame(purchased, _player.Inventory.Items.Single());
        CollectionAssert.AreEquivalent(new Item[] { remaining, replacement }, _floor.GetMerchantItems().ToArray());
        Assert.AreEqual(type, _floor.GetMerchantItems().OfType<Consumable>().Single().ConsumableType);
        Assert.AreEqual(15, _floor.StockRefreshPrice);
        _factory.Verify(f => f.TargetedStockRefresh(purchased, _floor.Level), Times.Once);
        _factory.Verify(f => f.CreateMerchantItems(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void Meeting_RefreshStock_FailureThenRetry_ChargesOriginalPriceOnlyOnce()
    {
        var original = Weapon("Original Sword");
        var replacement = Weapon("Replacement Sword");
        SetStock(original);
        var error = new InvalidOperationException("Temporary generation failure");
        _factory.SetupSequence(f => f.CreateMerchantItems(_floor.Level)).Throws(error).Returns([replacement]);
        ChooseMenuOptions(3, 4);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(Meet));
        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(15, _floor.StockRefreshPrice);
        Assert.AreSame(original, _floor.GetMerchantItems().Single());

        ChooseMenuOptions(3, 4);
        Meet();

        Assert.AreEqual(85m, _player.AvailableGold());
        Assert.AreEqual(30, _floor.StockRefreshPrice);
        Assert.AreSame(replacement, _floor.GetMerchantItems().Single());
        _factory.Verify(f => f.CreateMerchantItems(_floor.Level), Times.Exactly(2));
    }

}