using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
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
            Inventory = new Inventory { Id = 9, Gold = 100, Capacity = 100m }
        };
        _player.Inventory.Player = _player;

        _floor = new Floor(_factory.Object, _random.Object)
        {
            Level = 5,
            HasMetMerchant = true
        };

        _merchant = new MerchantHelper(
            _input.Object, _output.Object, _random.Object,
            Mock.Of<IRecipeDao>());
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
        ItemType = ItemType.Weapon.ToString()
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
            .Returns(new List<Item> { newItem });

        Meet();

        Assert.AreEqual(95, _player.Inventory.Gold);
        Assert.AreEqual(10, _floor.StockRefreshPrice);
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

        Assert.AreEqual(4, _player.Inventory.Gold);
        Assert.AreEqual(5, _floor.StockRefreshPrice);
        CollectionAssert.AreEqual(new List<Item> { originalItem }, _floor.GetMerchantItems().ToList());
        Assert.IsTrue(HasMessage("don't have enough gold"));
        _factory.Verify(f => f.CreateMerchantItems(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void Meeting_RefreshStock_FactoryThrows_RefundsGold()
    {
        var originalItem = Weapon("Original sword");
        SetStock(originalItem);

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Throws(new InvalidOperationException("Stock generation failed."));

        var ex = Assert.ThrowsException<InvalidOperationException>(Meet);

        Assert.AreEqual("Stock generation failed.", ex.Message);
        Assert.AreEqual(100, _player.Inventory.Gold);
        Assert.AreEqual(5, _floor.StockRefreshPrice);
        CollectionAssert.AreEqual(new List<Item> { originalItem }, _floor.GetMerchantItems().ToList());
        _factory.Verify(f => f.CreateMerchantItems(_floor.Level), Times.Once);
    }

    [TestMethod]
    public void Meeting_RefreshStock_PriceOverflow_RefundsGold()
    {
        var originalItem = Weapon("Original sword");
        SetStock(originalItem);

        // 5 * 2^28 = 1,342,177,280 (valid int).
        // Doubling it for the next price will overflow int.
        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns(() => new List<Item> { Weapon("Generated sword") });
        for (var i = 0; i < 28; i++)
            _floor.RefreshMerchantStock();

        Assert.AreEqual(1_342_177_280, _floor.StockRefreshPrice);
        var previousStock = _floor.GetMerchantItems().ToList();
        _factory.Invocations.Clear();

        _player.Inventory.Gold = int.MaxValue;
        var goldBefore = _player.Inventory.Gold;

        Assert.ThrowsException<OverflowException>(Meet);

        Assert.AreEqual(goldBefore, _player.Inventory.Gold);
        Assert.AreEqual(1_342_177_280, _floor.StockRefreshPrice);
        CollectionAssert.AreEqual(previousStock, _floor.GetMerchantItems().ToList());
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
        Assert.AreEqual(80, _player.Inventory.Gold);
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

        Assert.AreEqual(100, _player.Inventory.Gold);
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
        Assert.AreEqual(80, _player.Inventory.Gold);
        CollectionAssert.AreEqual(new List<Item> { remaining }, _floor.GetMerchantItems().ToList());
        Assert.IsTrue(HasMessage("has been purchased"));
        Assert.IsTrue(HasMessage("couldn't restock"));
        _factory.Verify(f => f.TargetedStockRefresh(purchased, _floor.Level), Times.Once);
    }


    [TestMethod]
    public void Meeting_RefreshStock_MultiplePurchases_DoesNotIncreaseRefreshPrice()
    {
        // Arrange
        var firstWeapon = Weapon("Iron Sword");
        var secondWeapon = Weapon("Steel Sword");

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
            .Returns(() => selectedItems.Dequeue());

        // Buy twice, then exit.
        // Menu: Buy=1, Sell=2, Refresh=3, Exit=4.
        var menuChoices = new Queue<int>([1, 1, 4]);

        _input
            .Setup(i => i.ReadInt(
                It.IsAny<string>(),
                It.IsAny<int?>(),
                It.IsAny<bool>()))
            .Returns((string _, int? max, bool _) =>
                menuChoices.Dequeue());

        var initialGold = _player.Inventory.Gold;

        var firstPrice =
            checked((int)Math.Round(firstWeapon.GetBuyPrice()));

        var secondPrice =
            checked((int)Math.Round(secondWeapon.GetBuyPrice()));

        // Act
        Meet();

        // Assert
        Assert.AreEqual(
            initialGold - firstPrice - secondPrice,
            _player.Inventory.Gold);

        Assert.AreEqual(
            5,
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
            .Returns((string _, int? max, bool _) =>
                menuChoices.Dequeue());

        // Act
        Meet();

        // Assert
        Assert.AreEqual(
            1,
            _player.Inventory.Gold);

        Assert.AreEqual(
            5,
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
}