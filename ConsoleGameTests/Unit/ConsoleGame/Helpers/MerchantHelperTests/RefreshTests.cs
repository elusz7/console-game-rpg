using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.MerchantHelperTests;

[TestClass]
public class RefreshTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IItemFactory> _factory = null!;
    private Mock<IRandomProvider> _random = null!;
    private MerchantHelper _merchantHelper = null!;
    private Merchant _merchant = null!;
    private Floor _floor = null!;
    private Player _player = null!;
    private List<string> _messages = null!;

    private readonly Queue<int> _menuChoices = new();

    private const int BuyOption = 1;
    private const int RefreshOption = 3;
    private const int LeaveOption = 0;

    private const int InitialRefreshPrice = 15;
    private const int MaximumRefreshPrice = 1000;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _factory = new Mock<IItemFactory>();
        _random = new Mock<IRandomProvider>();

        _messages = [];
        _menuChoices.Clear();

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, _) => _messages.Add(message));

        _random.Setup(r => r.NextDouble()).Returns(0.99);
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);

        // These tests do not normally expose contextual item services.
        // Buy=1, Sell=2, Refresh=3, Leave=0.
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int maximum, bool allowBack) =>
            {
                Assert.IsTrue(allowBack);

                Assert.AreEqual(3, maximum,
                    "Unexpected contextual options in the refresh test menu.");

                Assert.IsTrue(_menuChoices.Count > 0,
                    "Unexpected additional merchant menu.");

                var choice = _menuChoices.Dequeue();

                Assert.IsTrue(choice >= 0 && choice <= maximum,
                    $"Invalid scripted merchant menu choice: {choice}.");

                return choice;
            });

        // Confirm transactions unless a test explicitly declines.
        _input.Setup(i => i.ConfirmAction(It.IsAny<string>()))
            .Returns(true);

        _player = new Player
        {
            Id = 17,
            Name = "Merchant Test Hero",
            Level = 5,
            Archetype = new Archetype
            {
                ArchetypeType = ArchetypeType.Martial
            },
            Inventory = new Inventory
            {
                Id = 9,
                Gold = 100m,
                Capacity = 100m,
                Player = _player
            }
        };

        _merchant = new Merchant(_factory.Object)
        {
HasMetMerchant = true
        };
        _floor = new Floor(_random.Object, _merchant)
        {
            Level = 5
        };

        _merchantHelper = new MerchantHelper(
            _input.Object, _output.Object, _random.Object,
            Mock.Of<IRecipeDao>(), NullLogger<MerchantHelper>.Instance);
    }

    #region Fixture Helpers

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
            .Returns(items.ToList);

        _floor.Merchant.UpdateMerchantItems(_floor.Level);

        // Only count stock-generation calls made by the operation under test.
        _factory.Invocations.Clear();
    }

    private void QueueMenuChoices(params int[] choices)
    {
        foreach (var choice in choices)
            _menuChoices.Enqueue(choice);
    }

    private void ChooseBuyThenLeave()
    {
        QueueMenuChoices(BuyOption, LeaveOption);
    }

    private void SelectForPurchase(Item? item)
    {
        _input.Setup(i => i.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), "buy"))
            .Returns(item);
    }

    private void AdvanceRefreshPrice(int refreshCount)
    {
        for (var i = 0; i < refreshCount; i++)
            _floor.Merchant.RefreshMerchantStock(_floor.Level);

        _factory.Invocations.Clear();
    }

    private void Meet()
    {
        // Unless scripted otherwise, attempt one refresh and leave.
        if (_menuChoices.Count == 0)
            QueueMenuChoices(RefreshOption, LeaveOption);

        _merchantHelper.Meeting(_floor, _player);

        Assert.AreEqual(0, _menuChoices.Count,
            "Not all scripted merchant menu choices were used.");
    }

    private bool HasMessage(string fragment) =>
        _messages.Any(message =>
            message.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    private static string RefreshConfirmation(decimal price) =>
        $"refreshing merchant stock for {price:F2} gold";

    private static string PurchaseConfirmation(Item item) =>
        $"purchasing {item.Name} for {item.GetBuyPrice():F2} gold";

    private void AssertStock(params Item[] expectedItems)
    {
        CollectionAssert.AreEqual(
            expectedItems, _floor.Merchant.GetMerchantItems().ToArray());
    }

    private void AssertNoFullRefresh()
    {
        _factory.Verify(f => f.CreateMerchantItems(It.IsAny<int>()),
            Times.Never());
    }

    private void AssertNoTargetedRefresh()
    {
        _factory.Verify(f => f.TargetedStockRefresh(
            It.IsAny<Item>(), It.IsAny<int>()), Times.Never());
    }

    private void AssertNoConfirmation()
    {
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
            Times.Never());
    }

    private void AssertRefreshConfirmation(decimal price)
    {
        _input.Verify(i => i.ConfirmAction(
            RefreshConfirmation(price)), Times.Once());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
            Times.Once());
    }

    private void AssertPurchaseConfirmation(Item item)
    {
        _input.Verify(i => i.ConfirmAction(
            PurchaseConfirmation(item)), Times.Once());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
            Times.Once());
    }

    private void AssertRefreshSuccess(decimal price)
    {
        _output.Verify(o => o.WriteLine(
            $"\nMerchant stock refreshed for {price:F2} gold!",
            ConsoleColor.Green), Times.Once());
    }

    private void AssertNoRefreshSuccess()
    {
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message =>
                message.Contains("Merchant stock refreshed for")),
            ConsoleColor.Green), Times.Never());
    }

    #endregion

    #region Paid Stock Refresh

    [TestMethod]
    public void Meeting_RefreshStock_Success_DeductsGoldAndDoublesPrice()
    {
        var oldItem = Weapon("Old Sword");
        var newItem = Weapon("New Sword");

        SetStock(oldItem);

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([newItem]);

        Meet();

        Assert.AreEqual(85m, _player.AvailableGold());
        Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(newItem);

        AssertRefreshConfirmation(15m);
        AssertRefreshSuccess(15m);

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Once());

        AssertNoTargetedRefresh();
    }

    [TestMethod]
    public void Meeting_RefreshStock_InsufficientGold_DoesNotRefresh()
    {
        var originalItem = Weapon("Original Sword");

        SetStock(originalItem);

        _player.Inventory.Gold = 4m;

        Meet();

        Assert.AreEqual(4m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(originalItem);

        _output.Verify(o => o.WriteLine(
            $"\nYou are short by {11m:F2} gold. Unable to refresh merchant stock.",
            ConsoleColor.Red), Times.Once());

        AssertNoConfirmation();
        AssertNoFullRefresh();
        AssertNoTargetedRefresh();
        AssertNoRefreshSuccess();
    }

    [TestMethod]
    public void Meeting_RefreshStock_MultipleRefreshes_DeductsIncreasingPrices()
    {
        _player.Inventory.Gold = 200m;

        var originalItem = Weapon("Original Sword");
        var firstReplacement = Weapon("First Replacement");
        var secondReplacement = Weapon("Second Replacement");
        var thirdReplacement = Weapon("Third Replacement");

        SetStock(originalItem);

        _factory.SetupSequence(f => f.CreateMerchantItems(_floor.Level))
            .Returns([firstReplacement])
            .Returns([secondReplacement])
            .Returns([thirdReplacement]);

        QueueMenuChoices(
            RefreshOption, RefreshOption, RefreshOption, LeaveOption);

        Meet();

        // Refresh costs: 15 + 30 + 60 = 105.
        Assert.AreEqual(95m, _player.AvailableGold());
        Assert.AreEqual(120, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(thirdReplacement);

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Exactly(3));

        foreach (var price in new[] { 15m, 30m, 60m })
        {
            _input.Verify(i => i.ConfirmAction(
                RefreshConfirmation(price)), Times.Once());

            AssertRefreshSuccess(price);
        }

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
            Times.Exactly(3));

        AssertNoTargetedRefresh();
    }

    [TestMethod]
    public void Meeting_RefreshStock_ExactGoldBalance_RefreshesSuccessfully()
    {
        _player.Inventory.Gold = 15m;

        var originalItem = Weapon("Original Sword");
        var replacement = Weapon("Replacement Sword");

        SetStock(originalItem);

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        Meet();

        Assert.AreEqual(0m, _player.AvailableGold());
        Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(replacement);

        AssertRefreshConfirmation(15m);
        AssertRefreshSuccess(15m);

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Once());
    }

    [TestMethod]
    public void Meeting_RefreshStock_OneCentShort_DoesNotRefresh()
    {
        _player.Inventory.Gold = 14.99m;

        var originalItem = Weapon("Original Sword");

        SetStock(originalItem);

        Meet();

        Assert.AreEqual(14.99m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(originalItem);

        _output.Verify(o => o.WriteLine(
            $"\nYou are short by {0.01m:F2} gold. Unable to refresh merchant stock.",
            ConsoleColor.Red), Times.Once());

        AssertNoConfirmation();
        AssertNoFullRefresh();
        AssertNoRefreshSuccess();
    }

    [TestMethod]
    public void Meeting_RefreshStock_FractionalGold_PreservesFractionalBalance()
    {
        _player.Inventory.Gold = 100.75m;

        var originalItem = Weapon("Original Sword");
        var replacement = Weapon("Replacement Sword");

        SetStock(originalItem);

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        Meet();

        Assert.AreEqual(85.75m, _player.AvailableGold());
        Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(replacement);

        AssertRefreshConfirmation(15m);
        AssertRefreshSuccess(15m);

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Once());
    }

    [TestMethod]
    public void Meeting_RefreshStock_EmptyStock_CanGenerateNewStock()
    {
        var replacement = Weapon("Replacement Sword");

        SetStock();

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        Meet();

        Assert.AreEqual(85m, _player.AvailableGold());
        Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(replacement);

        AssertRefreshSuccess(15m);

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Once());
    }

    [TestMethod]
    public void Meeting_RefreshStock_MultipleAttemptsEventuallyUnaffordable_OnlyChargesSuccessfulRefreshes()
    {
        _player.Inventory.Gold = 50m;

        var original = Weapon("Original Sword");
        var firstReplacement = Weapon("First Replacement");
        var secondReplacement = Weapon("Second Replacement");

        SetStock(original);

        _factory.SetupSequence(f => f.CreateMerchantItems(_floor.Level))
            .Returns([firstReplacement])
            .Returns([secondReplacement]);

        // The third refresh costs 60 gold, but only 5 gold remains.
        QueueMenuChoices(
            RefreshOption, RefreshOption, RefreshOption, LeaveOption);

        Meet();

        Assert.AreEqual(5m, _player.AvailableGold());
        Assert.AreEqual(60, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(secondReplacement);

        _input.Verify(i => i.ConfirmAction(
            RefreshConfirmation(15m)), Times.Once());

        _input.Verify(i => i.ConfirmAction(
            RefreshConfirmation(30m)), Times.Once());

        _input.Verify(i => i.ConfirmAction(
            RefreshConfirmation(60m)), Times.Never());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
            Times.Exactly(2));

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Exactly(2));

        _output.Verify(o => o.WriteLine(
            $"\nYou are short by {55m:F2} gold. Unable to refresh merchant stock.",
            ConsoleColor.Red), Times.Once());
    }

    #endregion

    #region Refresh Confirmation and Cancellation

    [TestMethod]
    public void Meeting_RefreshStock_ConfirmationRequestedBeforePaymentOrGeneration()
    {
        var original = Weapon("Original Sword");
        var replacement = Weapon("Replacement Sword");

        SetStock(original);

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        _input.Setup(i => i.ConfirmAction(RefreshConfirmation(15m)))
            .Returns(() =>
            {
                Assert.AreEqual(100m, _player.AvailableGold());
                Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

                AssertStock(original);

                AssertNoFullRefresh();
                AssertNoTargetedRefresh();
                AssertNoRefreshSuccess();

                return true;
            });

        Meet();

        Assert.AreEqual(85m, _player.AvailableGold());
        Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(replacement);

        AssertRefreshConfirmation(15m);
        AssertRefreshSuccess(15m);
    }

    [TestMethod]
    public void Meeting_RefreshStock_ConfirmationDeclined_PreservesGoldStockAndPrice()
    {
        var original = Weapon("Original Sword");

        SetStock(original);

        _input.Setup(i => i.ConfirmAction(RefreshConfirmation(15m)))
            .Returns(false);

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(original);

        AssertRefreshConfirmation(15m);

        _output.Verify(o => o.WriteLine(
            "\nStock refresh cancelled.",
            ConsoleColor.Yellow), Times.Once());

        AssertNoFullRefresh();
        AssertNoTargetedRefresh();
        AssertNoRefreshSuccess();
    }

    [TestMethod]
    public void Meeting_RefreshStock_ConfirmationDeclinedThenRetried_RefreshesExactlyOnce()
    {
        var original = Weapon("Original Sword");
        var replacement = Weapon("Replacement Sword");

        SetStock(original);

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        var confirmations = 0;

        _input.Setup(i => i.ConfirmAction(RefreshConfirmation(15m)))
            .Returns(() =>
            {
                Assert.AreEqual(100m, _player.AvailableGold());
                Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

                AssertStock(original);

                AssertNoFullRefresh();
                AssertNoRefreshSuccess();

                return ++confirmations == 2;
            });

        QueueMenuChoices(RefreshOption, RefreshOption, LeaveOption);

        Meet();

        Assert.AreEqual(2, confirmations);

        Assert.AreEqual(85m, _player.AvailableGold());
        Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(replacement);

        _input.Verify(i => i.ConfirmAction(
            RefreshConfirmation(15m)), Times.Exactly(2));

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
            Times.Exactly(2));

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Once());

        _output.Verify(o => o.WriteLine(
            "\nStock refresh cancelled.",
            ConsoleColor.Yellow), Times.Once());

        AssertRefreshSuccess(15m);
    }

    [TestMethod]
    public void Meeting_RefreshStock_MultipleCancellations_DoNotIncreasePrice()
    {
        var original = Weapon("Original Sword");

        SetStock(original);

        _input.Setup(i => i.ConfirmAction(RefreshConfirmation(15m)))
            .Returns(false);

        QueueMenuChoices(
            RefreshOption, RefreshOption, RefreshOption, LeaveOption);

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(original);

        _input.Verify(i => i.ConfirmAction(
            RefreshConfirmation(15m)), Times.Exactly(3));

        _output.Verify(o => o.WriteLine(
            "\nStock refresh cancelled.",
            ConsoleColor.Yellow), Times.Exactly(3));

        AssertNoFullRefresh();
        AssertNoTargetedRefresh();
        AssertNoRefreshSuccess();
    }

    [TestMethod]
    public void Meeting_RefreshStock_CancelledAtMaximumPrice_DoesNotConsumeGold()
    {
        _player.Inventory.Gold = 1500m;

        var original = Weapon("Original Sword");

        SetStock(original);
        AdvanceRefreshPrice(7);

        Assert.AreEqual(MaximumRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        _input.Setup(i => i.ConfirmAction(
                RefreshConfirmation(MaximumRefreshPrice)))
            .Returns(false);

        Meet();

        Assert.AreEqual(1500m, _player.AvailableGold());
        Assert.AreEqual(MaximumRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(original);

        AssertRefreshConfirmation(MaximumRefreshPrice);

        AssertNoFullRefresh();
        AssertNoRefreshSuccess();

        _output.Verify(o => o.WriteLine(
            "\nStock refresh cancelled.",
            ConsoleColor.Yellow), Times.Once());
    }

    [TestMethod]
    public void Meeting_RefreshStock_GoldBecomesInsufficientDuringConfirmation_DoesNotRefresh()
    {
        var original = Weapon("Original Sword");

        SetStock(original);

        _input.Setup(i => i.ConfirmAction(RefreshConfirmation(15m)))
            .Returns(() =>
            {
                Assert.AreEqual(100m, _player.AvailableGold());

                // Simulate a change in available gold before execution.
                _player.Inventory.Gold = 14.99m;

                return true;
            });

        Meet();

        Assert.AreEqual(14.99m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(original);

        AssertRefreshConfirmation(15m);

        _output.Verify(o => o.WriteLine(
            $"\nYou are short by {0.01m:F2} gold. Unable to refresh merchant stock.",
            ConsoleColor.Red), Times.Once());

        AssertNoFullRefresh();
        AssertNoRefreshSuccess();
    }

    [TestMethod]
    public void Meeting_RefreshStock_PriceChangesDuringConfirmation_RejectsStaleTransaction()
    {
        var original = Weapon("Original Sword");
        var externallyGeneratedStock = Weapon("External Stock");

        SetStock(original);

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([externallyGeneratedStock]);

        _input.Setup(i => i.ConfirmAction(RefreshConfirmation(15m)))
            .Returns(() =>
            {
                Assert.AreEqual(100m, _player.AvailableGold());
                Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

                // Simulate an external refresh occurring while confirmation
                // is pending. Only this external generation should execute.
                _floor.Merchant.RefreshMerchantStock(_floor.Level);

                Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

                return true;
            });

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(externallyGeneratedStock);

        AssertRefreshConfirmation(15m);

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Once());

        _output.Verify(o => o.WriteLine(
            "\nThe stock refresh price has changed. Please select Refresh Stock again.",
            ConsoleColor.Yellow), Times.Once());

        AssertNoRefreshSuccess();
        AssertNoTargetedRefresh();
    }

    [TestMethod]
    public void Meeting_RefreshStock_PriceChangesThenRetried_ChargesNewPriceOnly()
    {
        var original = Weapon("Original Sword");
        var externalStock = Weapon("External Stock");
        var replacement = Weapon("Replacement Sword");

        SetStock(original);

        _factory.SetupSequence(f => f.CreateMerchantItems(_floor.Level))
            .Returns([externalStock])
            .Returns([replacement]);

        _input.Setup(i => i.ConfirmAction(RefreshConfirmation(15m)))
            .Returns(() =>
            {
                _floor.Merchant.RefreshMerchantStock(_floor.Level);

                return true;
            });

        _input.Setup(i => i.ConfirmAction(RefreshConfirmation(30m)))
            .Returns(() =>
            {
                Assert.AreEqual(100m, _player.AvailableGold());
                Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

                AssertStock(externalStock);

                return true;
            });

        QueueMenuChoices(RefreshOption, RefreshOption, LeaveOption);

        Meet();

        Assert.AreEqual(70m, _player.AvailableGold());
        Assert.AreEqual(60, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(replacement);

        _input.Verify(i => i.ConfirmAction(
            RefreshConfirmation(15m)), Times.Once());

        _input.Verify(i => i.ConfirmAction(
            RefreshConfirmation(30m)), Times.Once());

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Exactly(2));

        _output.Verify(o => o.WriteLine(
            "\nThe stock refresh price has changed. Please select Refresh Stock again.",
            ConsoleColor.Yellow), Times.Once());

        AssertRefreshSuccess(30m);

        _output.Verify(o => o.WriteLine(
            $"\nMerchant stock refreshed for {15m:F2} gold!",
            ConsoleColor.Green), Times.Never());
    }

    #endregion

    #region Maximum Refresh Price

    [TestMethod]
    public void Meeting_RefreshStock_PriceWouldExceedMaximum_CapsAtMaximum()
    {
        _player.Inventory.Gold = 2000m;

        var originalItem = Weapon("Original Sword");
        var replacement = Weapon("Replacement Sword");

        SetStock(originalItem);
        AdvanceRefreshPrice(6);

        Assert.AreEqual(960, _floor.Merchant.StockRefreshPrice(_floor.Level));

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        Meet();

        // Charge the current price of 960, not the next price of 1000.
        Assert.AreEqual(1040m, _player.AvailableGold());
        Assert.AreEqual(MaximumRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(replacement);

        AssertRefreshConfirmation(960m);
        AssertRefreshSuccess(960m);

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Once());
    }

    [TestMethod]
    public void Meeting_RefreshStock_AtMaximumPrice_StillRefreshesStock()
    {
        _player.Inventory.Gold = 1500m;

        var originalItem = Weapon("Original Sword");
        var replacement = Weapon("Replacement Sword");

        SetStock(originalItem);
        AdvanceRefreshPrice(7);

        Assert.AreEqual(MaximumRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        Meet();

        Assert.AreEqual(500m, _player.AvailableGold());
        Assert.AreEqual(MaximumRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(replacement);

        AssertRefreshConfirmation(MaximumRefreshPrice);
        AssertRefreshSuccess(MaximumRefreshPrice);

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Once());
    }

    [TestMethod]
    public void Meeting_RefreshStock_MultipleRefreshesAtMaximum_PriceRemainsCapped()
    {
        _player.Inventory.Gold = 3500m;

        var originalItem = Weapon("Original Sword");
        var firstReplacement = Weapon("First Replacement");
        var secondReplacement = Weapon("Second Replacement");
        var thirdReplacement = Weapon("Third Replacement");

        SetStock(originalItem);
        AdvanceRefreshPrice(7);

        Assert.AreEqual(MaximumRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        _factory.SetupSequence(f => f.CreateMerchantItems(_floor.Level))
            .Returns([firstReplacement])
            .Returns([secondReplacement])
            .Returns([thirdReplacement]);

        QueueMenuChoices(
            RefreshOption, RefreshOption, RefreshOption, LeaveOption);

        Meet();

        Assert.AreEqual(500m, _player.AvailableGold());
        Assert.AreEqual(MaximumRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(thirdReplacement);

        _input.Verify(i => i.ConfirmAction(
            RefreshConfirmation(MaximumRefreshPrice)), Times.Exactly(3));

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Exactly(3));

        _output.Verify(o => o.WriteLine(
            $"\nMerchant stock refreshed for {1000m:F2} gold!",
            ConsoleColor.Green), Times.Exactly(3));
    }

    [TestMethod]
    public void Meeting_RefreshStock_AtMaximumPrice_InsufficientGold_DoesNotRefresh()
    {
        _player.Inventory.Gold = 999.99m;

        var originalItem = Weapon("Original Sword");

        SetStock(originalItem);
        AdvanceRefreshPrice(7);

        Assert.AreEqual(MaximumRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        Meet();

        Assert.AreEqual(999.99m, _player.AvailableGold());
        Assert.AreEqual(MaximumRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(originalItem);

        _output.Verify(o => o.WriteLine(
            $"\nYou are short by {0.01m:F2} gold. Unable to refresh merchant stock.",
            ConsoleColor.Red), Times.Once());

        AssertNoConfirmation();
        AssertNoFullRefresh();
        AssertNoRefreshSuccess();
    }

    [TestMethod]
    public void Meeting_RefreshStock_AtMaximumPrice_ExactGoldBalance_RefreshesSuccessfully()
    {
        _player.Inventory.Gold = 1000m;

        var original = Weapon("Original Sword");
        var replacement = Weapon("Replacement Sword");

        SetStock(original);
        AdvanceRefreshPrice(7);

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([replacement]);

        Meet();

        Assert.AreEqual(0m, _player.AvailableGold());
        Assert.AreEqual(MaximumRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(replacement);

        AssertRefreshConfirmation(MaximumRefreshPrice);
        AssertRefreshSuccess(MaximumRefreshPrice);

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Once());
    }

    #endregion

    #region Automatic Purchase Restocking

    [TestMethod]
    public void Meeting_BuyItem_Success_RestocksPurchasedItem()
    {
        var purchased = Weapon("Iron Sword");
        var remaining = Weapon("Steel Sword");
        var replacement = Weapon("Bronze Sword");

        SetStock(purchased, remaining);

        ChooseBuyThenLeave();
        SelectForPurchase(purchased);

        _factory.Setup(f => f.TargetedStockRefresh(purchased, _floor.Level))
            .Returns(replacement);

        Meet();

        Assert.IsTrue(_player.Inventory.Items.Contains(purchased));
        Assert.AreSame(_player.Inventory, purchased.Inventory);
        Assert.AreEqual(80m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        CollectionAssert.AreEquivalent(
            new Item[] { remaining, replacement },
            _floor.Merchant.GetMerchantItems().ToArray());

        Assert.IsTrue(HasMessage("has been purchased"));

        AssertPurchaseConfirmation(purchased);

        _factory.Verify(f => f.TargetedStockRefresh(purchased, _floor.Level),
            Times.Once());

        AssertNoFullRefresh();
    }

    [TestMethod]
    public void Meeting_BuyItem_Failure_DoesNotRestock()
    {
        var expensive = Weapon("Unaffordable Sword", 150m);

        SetStock(expensive);

        ChooseBuyThenLeave();
        SelectForPurchase(expensive);

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        Assert.IsFalse(_player.Inventory.Items.Contains(expensive));

        AssertStock(expensive);

        Assert.IsTrue(HasMessage("Unable to purchase item"));
        Assert.IsTrue(HasMessage("short by"));

        AssertNoTargetedRefresh();
        AssertNoFullRefresh();

        Assert.IsFalse(HasMessage("has been purchased"));
    }

    [TestMethod]
    public void Meeting_BuyItem_RestockThrows_PurchaseStillSucceeds()
    {
        var purchased = Weapon("Iron Sword");
        var remaining = Weapon("Steel Sword");

        SetStock(purchased, remaining);

        ChooseBuyThenLeave();
        SelectForPurchase(purchased);

        _factory.Setup(f => f.TargetedStockRefresh(purchased, _floor.Level))
            .Throws(new InvalidOperationException("Restock failed."));

        // Restocking remains best-effort. A confirmed purchase must
        // not be rolled back if automatic restocking fails.
        Meet();

        Assert.IsTrue(_player.Inventory.Items.Contains(purchased));
        Assert.AreSame(_player.Inventory, purchased.Inventory);

        Assert.AreEqual(80m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(remaining);

        _output.Verify(o => o.WriteLine(
            "\nIron Sword has been purchased!",
            ConsoleColor.Green), Times.Once());

        _output.Verify(o => o.WriteLine(
            "The merchant couldn't restock that item.",
            ConsoleColor.Yellow), Times.Once());

        _factory.Verify(f => f.TargetedStockRefresh(purchased, _floor.Level),
            Times.Once());

        AssertNoFullRefresh();
    }

    [TestMethod]
    public void Meeting_RefreshStock_MultiplePurchases_DoesNotIncreaseRefreshPrice()
    {
        var firstWeapon = Weapon("Iron Sword", 20.75m);
        var secondWeapon = Weapon("Steel Sword", 30.25m);

        var firstReplacement = Weapon("Bronze Sword");
        var secondReplacement = Weapon("Battle Axe");

        SetStock(firstWeapon, secondWeapon);

        _factory.Setup(f => f.TargetedStockRefresh(firstWeapon, _floor.Level))
            .Returns(firstReplacement);

        _factory.Setup(f => f.TargetedStockRefresh(secondWeapon, _floor.Level))
            .Returns(secondReplacement);

        _input.SetupSequence(i => i.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), "buy"))
            .Returns(firstWeapon)
            .Returns(secondWeapon)
            .Throws(new AssertFailedException(
                "Unexpected additional purchase selection."));

        QueueMenuChoices(BuyOption, BuyOption, LeaveOption);

        var initialGold = _player.AvailableGold();

        var firstPrice = firstWeapon.GetBuyPrice();
        var secondPrice = secondWeapon.GetBuyPrice();

        Meet();

        Assert.AreEqual(
            initialGold - firstPrice - secondPrice,
            _player.AvailableGold());

        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level),
            "Automatic restocking must not increase the paid refresh fee.");

        CollectionAssert.Contains(_player.Inventory.Items, firstWeapon);
        CollectionAssert.Contains(_player.Inventory.Items, secondWeapon);

        CollectionAssert.AreEquivalent(
            new Item[] { firstReplacement, secondReplacement },
            _floor.Merchant.GetMerchantItems().ToArray());

        _input.Verify(i => i.ConfirmAction(
            PurchaseConfirmation(firstWeapon)), Times.Once());

        _input.Verify(i => i.ConfirmAction(
            PurchaseConfirmation(secondWeapon)), Times.Once());

        _factory.Verify(f => f.TargetedStockRefresh(firstWeapon, _floor.Level),
            Times.Once());

        _factory.Verify(f => f.TargetedStockRefresh(secondWeapon, _floor.Level),
            Times.Once());

        AssertNoFullRefresh();
    }

    [TestMethod]
    public void Meeting_BuyItem_NoRestockCandidate_PurchaseStillSucceedsWithoutChargingRefreshFee()
    {
        var purchased = Weapon("Last Sword", 20.25m);

        SetStock(purchased);

        ChooseBuyThenLeave();
        SelectForPurchase(purchased);

        _factory.Setup(f => f.TargetedStockRefresh(purchased, _floor.Level))
            .Returns((Item?)null);

        Meet();

        Assert.AreSame(purchased, _player.Inventory.Items.Single());
        Assert.AreEqual(79.75m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock();

        Assert.IsTrue(HasMessage("has been purchased"));
        Assert.IsFalse(HasMessage("couldn't restock"));

        AssertNoFullRefresh();

        _factory.Verify(f => f.TargetedStockRefresh(purchased, _floor.Level),
            Times.Once());
    }

    [DataTestMethod]
    [DataRow(ConsumableType.Health)]
    [DataRow(ConsumableType.Resource)]
    [DataRow(ConsumableType.Durability)]
    public void Meeting_BuyConsumable_RestocksPurchasedSlotOnly(ConsumableType type)
    {
        var purchased = new Consumable
        {
            Name = "Purchased Supply",
            ConsumableType = type,
            Value = 10.25m,
            Durability = 2,
            RequiredLevel = 5
        };

        var remaining = Weapon("Remaining Sword");

        var replacement = new Consumable
        {
            Name = "Replacement Supply",
            ConsumableType = type,
            Value = 12m,
            Durability = 2,
            RequiredLevel = 5
        };

        SetStock(purchased, remaining);

        ChooseBuyThenLeave();
        SelectForPurchase(purchased);

        _factory.Setup(f => f.TargetedStockRefresh(purchased, _floor.Level))
            .Returns(replacement);

        Meet();

        Assert.AreEqual(89.75m, _player.AvailableGold());
        Assert.AreSame(purchased, _player.Inventory.Items.Single());

        CollectionAssert.AreEquivalent(
            new Item[] { remaining, replacement },
            _floor.Merchant.GetMerchantItems().ToArray());

        Assert.AreEqual(type,
            _floor.Merchant.GetMerchantItems().OfType<Consumable>().Single().ConsumableType);

        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertPurchaseConfirmation(purchased);

        _factory.Verify(f => f.TargetedStockRefresh(purchased, _floor.Level),
            Times.Once());

        AssertNoFullRefresh();
    }

    [TestMethod]
    public void Meeting_BuyItem_SelectionCancelled_DoesNotRestock()
    {
        var item = Weapon("Iron Sword");

        SetStock(item);

        ChooseBuyThenLeave();
        SelectForPurchase(null);

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));
        Assert.AreEqual(0, _player.Inventory.Items.Count);

        AssertStock(item);

        _output.Verify(o => o.WriteLine(
            "\nPurchase cancelled.",
            ConsoleColor.Yellow), Times.Once());

        AssertNoConfirmation();
        AssertNoTargetedRefresh();
        AssertNoFullRefresh();
    }

    [TestMethod]
    public void Meeting_BuyItem_ConfirmationDeclined_DoesNotRestock()
    {
        var item = Weapon("Iron Sword");

        SetStock(item);

        ChooseBuyThenLeave();
        SelectForPurchase(item);

        _input.Setup(i => i.ConfirmAction(PurchaseConfirmation(item)))
            .Returns(false);

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));
        Assert.AreEqual(0, _player.Inventory.Items.Count);

        AssertStock(item);

        AssertPurchaseConfirmation(item);

        _output.Verify(o => o.WriteLine(
            "\nTransaction cancelled.",
            ConsoleColor.Yellow), Times.Once());

        AssertNoTargetedRefresh();
        AssertNoFullRefresh();

        Assert.IsFalse(HasMessage("has been purchased"));
    }

    #endregion

    #region Paid Refresh and Purchase Interaction

    [TestMethod]
    public void Meeting_RefreshStock_InsufficientGold_CanStillPurchaseItem()
    {
        _player.Inventory.Gold = 4m;

        var affordableWeapon = Weapon("Budget Sword", 3m);
        var replacement = Weapon("Replacement Sword");

        SetStock(affordableWeapon);

        _factory.Setup(f => f.TargetedStockRefresh(
                affordableWeapon, _floor.Level))
            .Returns(replacement);

        SelectForPurchase(affordableWeapon);

        QueueMenuChoices(RefreshOption, BuyOption, LeaveOption);

        Meet();

        Assert.AreEqual(1m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        CollectionAssert.Contains(_player.Inventory.Items, affordableWeapon);

        AssertStock(replacement);

        Assert.IsTrue(HasMessage("Unable to refresh merchant stock"));
        Assert.IsTrue(HasMessage("short by"));
        Assert.IsTrue(HasMessage("has been purchased"));

        _input.Verify(i => i.ConfirmAction(
            RefreshConfirmation(15m)), Times.Never());

        AssertPurchaseConfirmation(affordableWeapon);

        AssertNoFullRefresh();

        _factory.Verify(f => f.TargetedStockRefresh(
            affordableWeapon, _floor.Level), Times.Once());
    }

    [TestMethod]
    public void Meeting_RefreshStock_ConfirmationDeclined_CanStillPurchaseOriginalStock()
    {
        var purchased = Weapon("Original Sword");
        var replacement = Weapon("Replacement Sword");

        SetStock(purchased);

        _input.Setup(i => i.ConfirmAction(RefreshConfirmation(15m)))
            .Returns(false);

        SelectForPurchase(purchased);

        _factory.Setup(f => f.TargetedStockRefresh(purchased, _floor.Level))
            .Returns(replacement);

        QueueMenuChoices(RefreshOption, BuyOption, LeaveOption);

        Meet();

        Assert.AreEqual(80m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        Assert.AreSame(purchased, _player.Inventory.Items.Single());

        AssertStock(replacement);

        _input.Verify(i => i.ConfirmAction(
            RefreshConfirmation(15m)), Times.Once());

        _input.Verify(i => i.ConfirmAction(
            PurchaseConfirmation(purchased)), Times.Once());

        _factory.Verify(f => f.TargetedStockRefresh(purchased, _floor.Level),
            Times.Once());

        AssertNoFullRefresh();
        AssertNoRefreshSuccess();
    }

    [TestMethod]
    public void Meeting_RefreshStock_SuccessThenPurchase_UsesNewStockAndPreservesRefreshPrice()
    {
        var original = Weapon("Original Sword");
        var purchased = Weapon("New Stock Sword", 25m);
        var replacement = Weapon("Replacement Sword");

        SetStock(original);

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([purchased]);

        _factory.Setup(f => f.TargetedStockRefresh(purchased, _floor.Level))
            .Returns(replacement);

        _input.Setup(i => i.SelectItem(
                "Select an item to purchase",
                It.IsAny<List<Item>>(),
                "buy"))
            .Returns((string _, List<Item> stock, string? _) =>
            {
                CollectionAssert.AreEqual(
                    new Item[] { purchased }, stock.ToArray());

                Assert.IsFalse(stock.Contains(original));

                Assert.AreEqual(85m, _player.AvailableGold());
                Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

                return purchased;
            });

        QueueMenuChoices(RefreshOption, BuyOption, LeaveOption);

        Meet();

        // 100 - 15 refresh - 25 purchase.
        Assert.AreEqual(60m, _player.AvailableGold());
        Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

        Assert.AreSame(purchased, _player.Inventory.Items.Single());

        AssertStock(replacement);

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Once());

        _factory.Verify(f => f.TargetedStockRefresh(purchased, _floor.Level),
            Times.Once());

        AssertRefreshSuccess(15m);

        Assert.IsTrue(HasMessage("has been purchased"));
    }

    [TestMethod]
    public void Meeting_BuyItem_ThenPaidRefresh_StillChargesInitialRefreshPrice()
    {
        var purchased = Weapon("Purchased Sword");
        var automaticReplacement = Weapon("Automatic Replacement");
        var refreshedStock = Weapon("Refreshed Sword");

        SetStock(purchased);

        _factory.Setup(f => f.TargetedStockRefresh(purchased, _floor.Level))
            .Returns(automaticReplacement);

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns([refreshedStock]);

        SelectForPurchase(purchased);

        _input.Setup(i => i.ConfirmAction(RefreshConfirmation(15m)))
            .Returns(() =>
            {
                Assert.AreEqual(80m, _player.AvailableGold());
                Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

                AssertStock(automaticReplacement);

                return true;
            });

        QueueMenuChoices(BuyOption, RefreshOption, LeaveOption);

        Meet();

        // The automatic restock must not alter the subsequent paid fee.
        Assert.AreEqual(65m, _player.AvailableGold());
        Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

        Assert.AreSame(purchased, _player.Inventory.Items.Single());

        AssertStock(refreshedStock);

        _factory.Verify(f => f.TargetedStockRefresh(purchased, _floor.Level),
            Times.Once());

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Once());

        AssertRefreshSuccess(15m);
    }

    #endregion

    #region Refresh Exception Safety

    [TestMethod]
    public void Meeting_RefreshStock_FactoryThrows_RefundsGold()
    {
        var originalItem = Weapon("Original Sword");

        _player.Inventory.Gold = 100.75m;

        SetStock(originalItem);

        var error = new InvalidOperationException("Stock generation failed.");

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Throws(error);

        QueueMenuChoices(RefreshOption);

        var exception = Assert.ThrowsException<InvalidOperationException>(Meet);

        Assert.AreSame(error, exception);

        Assert.AreEqual(100.75m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(originalItem);

        AssertRefreshConfirmation(15m);

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Once());

        AssertNoRefreshSuccess();

        Assert.AreEqual(0, _menuChoices.Count);
    }

    [TestMethod]
    public void Meeting_RefreshStock_FactoryThrows_PaymentIsCollectedBeforeGenerationAndRefundedAfterFailure()
    {
        var original = Weapon("Original Sword");

        SetStock(original);

        var error = new InvalidOperationException("Stock generation failed.");

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Returns(() =>
            {
                Assert.AreEqual(85m, _player.AvailableGold());

                AssertStock(original);

                AssertNoRefreshSuccess();

                throw error;
            });

        QueueMenuChoices(RefreshOption);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(Meet));

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(original);

        AssertRefreshConfirmation(15m);
        AssertNoRefreshSuccess();

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Once());
    }

    [TestMethod]
    public void Meeting_RefreshStock_AtMaximumPrice_FactoryThrows_RefundsGold()
    {
        _player.Inventory.Gold = 1500.75m;

        var originalItem = Weapon("Original Sword");

        SetStock(originalItem);
        AdvanceRefreshPrice(7);

        Assert.AreEqual(MaximumRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        var error = new InvalidOperationException("Stock generation failed.");

        _factory.Setup(f => f.CreateMerchantItems(_floor.Level))
            .Throws(error);

        QueueMenuChoices(RefreshOption);

        var exception = Assert.ThrowsException<InvalidOperationException>(Meet);

        Assert.AreSame(error, exception);

        Assert.AreEqual(1500.75m, _player.AvailableGold());
        Assert.AreEqual(MaximumRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(originalItem);

        AssertRefreshConfirmation(MaximumRefreshPrice);
        AssertNoRefreshSuccess();

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Once());
    }

    [TestMethod]
    public void Meeting_RefreshStock_FailureThenRetry_ChargesOriginalPriceOnlyOnce()
    {
        var original = Weapon("Original Sword");
        var replacement = Weapon("Replacement Sword");

        SetStock(original);

        var error = new InvalidOperationException("Temporary generation failure.");

        _factory.SetupSequence(f => f.CreateMerchantItems(_floor.Level))
            .Throws(error)
            .Returns([replacement]);

        // The first meeting terminates exceptionally, so do not queue Leave.
        QueueMenuChoices(RefreshOption);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(Meet));

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(original);

        AssertNoRefreshSuccess();

        Assert.AreEqual(0, _menuChoices.Count);

        // Retry with the same merchant and original refresh price.
        QueueMenuChoices(RefreshOption, LeaveOption);

        Meet();

        Assert.AreEqual(85m, _player.AvailableGold());
        Assert.AreEqual(30, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(replacement);

        _factory.Verify(f => f.CreateMerchantItems(_floor.Level),
            Times.Exactly(2));

        _input.Verify(i => i.ConfirmAction(
            RefreshConfirmation(15m)), Times.Exactly(2));

        AssertRefreshSuccess(15m);
    }

    [TestMethod]
    public void Meeting_RefreshStock_ConfirmationThrows_DoesNotChargeOrGenerateStock()
    {
        var original = Weapon("Original Sword");

        SetStock(original);

        var error = new InvalidOperationException("Confirmation failed.");

        _input.Setup(i => i.ConfirmAction(RefreshConfirmation(15m)))
            .Throws(error);

        QueueMenuChoices(RefreshOption);

        Assert.AreSame(error,
            Assert.ThrowsException<InvalidOperationException>(Meet));

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(InitialRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertStock(original);

        AssertRefreshConfirmation(15m);

        AssertNoFullRefresh();
        AssertNoTargetedRefresh();
        AssertNoRefreshSuccess();
    }

    #endregion
}