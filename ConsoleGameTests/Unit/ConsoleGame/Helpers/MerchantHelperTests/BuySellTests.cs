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
using ConsoleGameEntities.Models.Runes;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.MerchantHelperTests;

[TestClass]
public class BuySellTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IItemFactory> _itemFactory = null!;
    private MerchantHelper _merchantHelper = null!;
    private Merchant _merchant = null!;
    private Floor _floor = null!;
    private Player _player = null!;
    private List<string> _messages = null!;
    private List<Item> _stock = null!;
    private int _menuCalls;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>();

        _input.Setup(i => i.ReadBoundedInt(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()))
            .Throws(new AssertFailedException("Unexpected legacy merchant menu prompt."));

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()))
            .Throws(new AssertFailedException("Unexpected merchant menu prompt."));

// Existing transaction tests proceed with confirmation by default.
// Cancellation tests explicitly override this behavior.
        _input.Setup(i => i.ConfirmAction(It.IsAny<string>()))
            .Returns(true);

        _output = new Mock<IOutputManager>();
        _itemFactory = new Mock<IItemFactory>();
        var random = new Mock<IRandomProvider>();
        _messages = [];
        _stock = [];
        _menuCalls = 0;

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, _) => _messages.Add(message));

        _player = new Player
        {
            Id = 17,
            Name = "Test Hero",
            Level = 5,
            Archetype = new Archetype { ArchetypeType = ArchetypeType.Martial },
            Inventory = new Inventory
            {
                Id = 9, Gold = 100m, Capacity = 100m, PlayerId = 17
            }
        };
        _player.Inventory.Player = _player;

        _itemFactory.Setup(f => f.CreateMerchantItems(It.IsAny<int>()))
            .Returns(() => [.. _stock]);
        _merchant = new Merchant(_itemFactory.Object)
        {
            HasMetMerchant = true
        };
        _floor = new Floor(random.Object, _merchant)
        {
            Level = 5
        };
        _floor.Merchant.UpdateMerchantItems(_floor.Level);

        _merchantHelper = new MerchantHelper(
            _input.Object, _output.Object, random.Object,
            Mock.Of<IRecipeDao>(), NullLogger<MerchantHelper>.Instance);
    }

    private static Weapon MakeWeapon(string name = "Test Sword", decimal value = 20m, decimal weight = 1m) =>
        new() { Name = name, Value = value, Weight = weight, RequiredLevel = 5, AttackPower = 5, Durability = 10, DamageType = DamageType.Martial };

    private void Stock(Item item)
    {
        _stock.Add(item);
        _floor.Merchant.UpdateMerchantItems(_floor.Level);
    }

    private void ChooseService(int option)
    {
        _menuCalls = 0;

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int max, bool _) =>
            {
                switch (++_menuCalls)
                {
                    case 1:
                        Assert.IsTrue(option >= 1 && option <= max,
                            $"Invalid scripted merchant option: {option}");

                        return option;

                    case 2:
                        return 0;

                    default:
                        throw new AssertFailedException("Unexpected additional merchant menu.");
                }
            });
    }

    private void QueueMenuChoices(params int[] choices)
    {
        var queue = new Queue<int>(choices);

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int max, bool _) =>
            {
                Assert.IsTrue(queue.Count > 0, "Unexpected additional merchant menu.");

                var choice = queue.Dequeue();

                Assert.IsTrue(choice >= 0 && choice <= max,
                    $"Invalid scripted merchant choice: {choice}");

                return choice;
            });
    }

    private void ConfirmTransaction(bool confirmed)
    {
        _input.Setup(i => i.ConfirmAction(It.IsAny<string>()))
            .Returns(confirmed);
    }

    private void Select(Item? item) =>
        _input.Setup(i => i.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(item);

    private void Meet() => _merchantHelper.Meeting(_floor, _player);
    private bool HasMessage(string fragment) =>
        _messages.Any(m => m.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    [TestMethod]
    public void Meeting_Buy_NoMerchantStock_DisplaysMessage()
    {
        ChooseService(1);
        Meet();
        Assert.IsTrue(HasMessage("stock is currently empty"));
        _input.Verify(i => i.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()), Times.Never);
    }

    [TestMethod]
    public void Meeting_Buy_Cancelled_DoesNotPurchaseItem()
    {
        // Arrange
        var item = MakeWeapon();

        Stock(item);
        ChooseService(1);
        Select(null);

        // Act
        Meet();

        // Assert
        Assert.AreEqual(100m, _player.AvailableGold());

        Assert.IsFalse(_player.Inventory.Items.Contains(item));
        Assert.IsTrue(_floor.Merchant.GetMerchantItems().Contains(item));
        Assert.IsNull(item.Inventory);

        _output.Verify(o => o.WriteLine(
            "\nPurchase cancelled.", ConsoleColor.Yellow), Times.Once());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never());

        _itemFactory.Verify(f => f.TargetedStockRefresh(
            It.IsAny<Item>(), It.IsAny<int>()), Times.Never());

        Assert.IsFalse(HasMessage("has been purchased"));
    }

    [TestMethod]
    public void Meeting_Buy_ValidPurchase_AddsItemToInventory()
    {
        var item = MakeWeapon();
        Stock(item);
        ChooseService(1);
        Select(item);
        Meet();
        CollectionAssert.Contains(_player.Inventory.Items, item);
        Assert.AreSame(_player.Inventory, item.Inventory);
        Assert.IsTrue(HasMessage("has been purchased"));
    }

    [TestMethod]
    public void Meeting_Buy_ValidPurchase_DeductsGold()
    {
        // Arrange
        var item = MakeWeapon(value: 23.6m);
        var price = item.GetBuyPrice();

        Stock(item);
        ChooseService(1);
        Select(item);

        _input.Setup(i => i.ConfirmAction(
                $"purchasing {item.Name} for {price:F2} gold"))
            .Returns(() =>
            {
                Assert.AreEqual(100m, _player.AvailableGold());

                Assert.IsFalse(_player.Inventory.Items.Contains(item));
                Assert.IsTrue(_floor.Merchant.GetMerchantItems().Contains(item));

                return true;
            });

        // Act
        Meet();

        // Assert
        Assert.AreEqual(100m - price, _player.AvailableGold());

        _input.Verify(i => i.ConfirmAction(
            $"purchasing {item.Name} for {price:F2} gold"), Times.Once());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once());
    }

    [TestMethod]
    public void Meeting_Buy_ValidPurchase_RemovesItemFromMerchantStock()
    {
        var item = MakeWeapon();
        Stock(item);
        ChooseService(1);
        Select(item);
        Meet();
        Assert.IsFalse(_floor.Merchant.GetMerchantItems().Contains(item));
    }

    [TestMethod]
    public void Meeting_Buy_InsufficientGold_DisplaysError()
    {
        var item = MakeWeapon(value: 150m);
        Stock(item);
        ChooseService(1);
        Select(item);
        Meet();
        Assert.IsTrue(HasMessage("Unable to purchase item:"));
        Assert.IsTrue(HasMessage("short by"));
    }

    [TestMethod]
    public void Meeting_Buy_FailedPurchase_RetainsMerchantStock()
    {
        var item = MakeWeapon(value: 150m);
        Stock(item);
        ChooseService(1);
        Select(item);
        Meet();
        Assert.IsTrue(_floor.Merchant.GetMerchantItems().Contains(item));
        Assert.IsFalse(_player.Inventory.Items.Contains(item));
        Assert.AreEqual(100m, _player.AvailableGold());
    }

    [TestMethod]
    public void Meeting_Buy_InventoryFull_DoesNotCompletePurchase()
    {
        var item = MakeWeapon(weight: 10m);
        Stock(item);
        _player.Inventory.Capacity = 0m;
        ChooseService(1);
        Select(item);
        Meet();
        Assert.IsTrue(HasMessage("Unable to purchase item:"));
        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.IsFalse(_player.Inventory.Items.Contains(item));
        Assert.IsTrue(_floor.Merchant.GetMerchantItems().Contains(item));
    }

    [TestMethod]
    public void Meeting_Sell_EmptyInventory_DisplaysMessage()
    {
        ChooseService(2);
        Meet();
        Assert.IsTrue(HasMessage("no items to sell"));
    }

    [TestMethod]
    public void Meeting_Sell_Cancelled_DoesNotSellItem()
    {
        // Arrange
        var item = MakeWeapon();

        _player.Inventory.AddItem(item);

        ChooseService(2);
        Select(null);

        // Act
        Meet();

        // Assert
        Assert.AreEqual(100m, _player.AvailableGold());

        Assert.IsTrue(_player.Inventory.Items.Contains(item));
        Assert.AreSame(_player.Inventory, item.Inventory);

        _output.Verify(o => o.WriteLine(
            "\nSale cancelled.", ConsoleColor.Yellow), Times.Once());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never());

        Assert.IsFalse(HasMessage("has been sold"));
    }

    [TestMethod]
    public void Meeting_Sell_ValidSale_RemovesItemFromInventory()
    {
        var item = MakeWeapon();
        _player.Inventory.AddItem(item);
        ChooseService(2);
        Select(item);
        Meet();
        Assert.IsFalse(_player.Inventory.Items.Contains(item));
        Assert.IsNull(item.Inventory);
        Assert.IsTrue(HasMessage("has been sold"));
    }

    [TestMethod]
    public void Meeting_Sell_ValidSale_AddsGold()
    {
        // Arrange
        var item = MakeWeapon(value: 22m);

        _player.Inventory.AddItem(item);

        var price = item.GetSellPrice();

        ChooseService(2);
        Select(item);

        _input.Setup(i => i.ConfirmAction(
                $"selling {item.Name} for {price:F2} gold"))
            .Returns(() =>
            {
                Assert.AreEqual(100m, _player.AvailableGold());

                Assert.IsTrue(_player.Inventory.Items.Contains(item));
                Assert.AreSame(_player.Inventory, item.Inventory);

                return true;
            });

        // Act
        Meet();

        // Assert
        Assert.AreEqual(100m + price, _player.AvailableGold());

        _input.Verify(i => i.ConfirmAction(
            $"selling {item.Name} for {price:F2} gold"), Times.Once());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once());
    }

    [TestMethod]
    public void Meeting_Sell_InvalidSale_DisplaysError()
    {
        // Arrange
        var owned = MakeWeapon("Owned Sword");
        var unowned = MakeWeapon("Unowned Sword");

        _player.Inventory.AddItem(owned);

        ChooseService(2);
        Select(unowned);

        // Act
        Meet();

        // Assert
        Assert.IsTrue(HasMessage("selected item is no longer available"));
        Assert.IsFalse(HasMessage("has been sold"));

        _output.Verify(o => o.WriteLine(
            "\nThe selected item is no longer available for this transaction.",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never());

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreSame(owned, _player.Inventory.Items.Single());
        Assert.IsNull(unowned.Inventory);
    }

    [TestMethod]
    public void Meeting_Sell_FailedSale_PreservesItemAndGold()
    {
        var owned = MakeWeapon("Owned Sword");
        var unowned = MakeWeapon("Unowned Sword");
        _player.Inventory.AddItem(owned);
        ChooseService(2);
        Select(unowned);
        Meet();
        Assert.AreEqual(100m, _player.AvailableGold());
        CollectionAssert.AreEqual(new List<Item> { owned }, _player.Inventory.Items);
        Assert.AreSame(_player.Inventory, owned.Inventory);
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Meeting_Buy_FractionalPrice_RequiresFullRoundedPrice(bool exactBalance)
    {
        var item = MakeWeapon(value: 23.675m);
        var price = item.GetBuyPrice();
        Assert.AreEqual(23.68m, price);
        _player.Inventory.Gold = exactBalance ? price : price - 0.01m;
        Stock(item);
        ChooseService(1);
        Select(item);

        Meet();

        Assert.AreEqual(exactBalance ? 0m : 23.67m, _player.AvailableGold());
        Assert.AreEqual(exactBalance, _player.Inventory.Items.Contains(item));
        Assert.AreEqual(!exactBalance, _floor.Merchant.GetMerchantItems().Contains(item));
        _itemFactory.Verify(f => f.TargetedStockRefresh(item, _floor.Level), exactBalance ? Times.Once() : Times.Never());
    }

    [TestMethod]
    public void Meeting_Buy_ConsumableCapacityReached_PreservesGoldAndStock()
    {
        _player.Inventory.Capacity = 10m;
        for (var i = 0; i < 3; i++)
            _player.Inventory.AddItem(new Consumable { Name = $"Health Potion {i}", ConsumableType = ConsumableType.Health, Durability = 1 });
        var potion = new Consumable { Name = "Extra Health Potion", ConsumableType = ConsumableType.Health, Value = 5m, Durability = 1 };
        Stock(potion);
        ChooseService(1);
        Select(potion);

        Meet();

        Assert.AreEqual(3, _player.Inventory.Items.Count);
        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.IsTrue(_floor.Merchant.GetMerchantItems().Contains(potion));
        Assert.IsNull(potion.Inventory);
        Assert.IsTrue(HasMessage("Unable to purchase item:"));
        _itemFactory.Verify(f => f.TargetedStockRefresh(It.IsAny<Item>(), It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void Meeting_Sell_EquippedWeapon_RejectsSaleAndPreservesRune()
    {
        var sword = MakeWeapon();
        _player.Inventory.AddItem(sword);

        // Verify the inventory relationship before attempting to equip.
        Assert.IsTrue(_player.Inventory.Items.Contains(sword));
        Assert.AreSame(_player.Inventory, sword.Inventory);
        Assert.AreEqual(_player.Inventory.Id, sword.InventoryId);
        Assert.AreSame(_player, _player.Inventory.Player);

        _player.Equip(sword);
        var rune = new WeaponRune { Id = 31, Name = "Fire Rune", Power = 2, Element = ElementType.Fire, Rarity = RarityLevel.Common, Duration = 3 };
        _player.AddRune(rune, 1);
        var stack = _player.Inventory.Runes.Single();
        _player.EquipRune(sword, stack);
        var attachment = sword.EquippedRune;
        ChooseService(2);
        Select(sword);

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreSame(sword, _player.Equipment.Single());
        Assert.AreSame(sword, _player.Inventory.Items.Single());
        Assert.AreSame(attachment, sword.EquippedRune);
        Assert.AreEqual(1, stack.Quantity);
        Assert.AreSame(attachment, stack.EquippedRunes.Single());
        Assert.IsTrue(HasMessage("Cannot sell an equipped item"));
    }

    [TestMethod]
    public void Meeting_Sell_RunedWeapon_CreditsRuneInclusivePriceAndConsumesOnlySoldCopy()
    {
        var sold = MakeWeapon("Sold Sword", value: 20m);
        var kept = MakeWeapon("Kept Sword");
        _player.Inventory.AddItem(sold);
        _player.Inventory.AddItem(kept);
        var rune = new WeaponRune { Id = 32, Name = "Fire Rune", Power = 2, Element = ElementType.Fire, Rarity = RarityLevel.Common, Duration = 3 };
        for (var i = 0; i < 3; i++)
            _player.AddRune(rune, 2);
        var stack = _player.Inventory.Runes.Single();
        _player.EquipRune(sold, stack);
        _player.EquipRune(kept, stack);
        var keptAttachment = kept.EquippedRune;
        // Durability 10/50 gives 43% resale; a tier-2 common rune adds 75% of 8 gold.
        Assert.AreEqual(14.60m, sold.GetSellPrice());
        ChooseService(2);
        Select(sold);

        Meet();

        Assert.AreEqual(114.60m, _player.AvailableGold());
        Assert.AreSame(kept, _player.Inventory.Items.Single());
        Assert.IsNull(sold.Inventory);
        Assert.IsNull(sold.EquippedRune);
        Assert.AreEqual(2, stack.Quantity);
        Assert.AreEqual(1, stack.GetNumberOfUnequippedCopies());
        Assert.AreSame(keptAttachment, stack.EquippedRunes.Single());
        Assert.AreSame(keptAttachment, kept.EquippedRune);
        _itemFactory.Verify(f => f.TargetedStockRefresh(It.IsAny<Item>(), It.IsAny<int>()), Times.Never);
        _output.Verify(o => o.WriteLine(
            "\nThe attached Fire Rune (Tier 2) will also be sold.",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(i => i.ConfirmAction(
            $"selling {sold.Name} for {14.60m:F2} gold"), Times.Once());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once());
    }

    [TestMethod]
    public void Meeting_Buy_ConfirmationDeclined_PreservesGoldAndStock()
    {
        // Arrange
        var item = MakeWeapon();
        var price = item.GetBuyPrice();

        Stock(item);
        ChooseService(1);
        Select(item);
        ConfirmTransaction(false);

        // Act
        Meet();

        // Assert
        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(0, _player.Inventory.Items.Count);

        Assert.IsNull(item.Inventory);
        Assert.AreSame(item, _floor.Merchant.GetMerchantItems().Single());

        _input.Verify(i => i.ConfirmAction(
            $"purchasing {item.Name} for {price:F2} gold"), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\nTransaction cancelled.", ConsoleColor.Yellow), Times.Once());

        _itemFactory.Verify(f => f.TargetedStockRefresh(
            It.IsAny<Item>(), It.IsAny<int>()), Times.Never());

        Assert.IsFalse(HasMessage("has been purchased"));
    }

    [TestMethod]
    public void Meeting_Buy_ItemNotInMerchantStock_DoesNotPurchase()
    {
        // Arrange
        var stockedItem = MakeWeapon("Stocked Sword");
        var unavailableItem = MakeWeapon("Unavailable Sword");

        Stock(stockedItem);

        ChooseService(1);
        Select(unavailableItem);

        // Act
        Meet();

        // Assert
        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(0, _player.Inventory.Items.Count);

        Assert.AreSame(stockedItem, _floor.Merchant.GetMerchantItems().Single());

        Assert.IsNull(unavailableItem.Inventory);

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never());

        _output.Verify(o => o.WriteLine(
            "\nThe selected item is no longer available for this transaction.",
            ConsoleColor.Yellow), Times.Once());

        _itemFactory.Verify(f => f.TargetedStockRefresh(
            It.IsAny<Item>(), It.IsAny<int>()), Times.Never());

        Assert.IsFalse(HasMessage("has been purchased"));
    }

    [TestMethod]
    public void Meeting_Buy_ItemRemovedDuringSelection_DoesNotRequestConfirmation()
    {
        // Arrange
        var item = MakeWeapon();

        Stock(item);
        ChooseService(1);

        _input.Setup(i => i.SelectItem(
                "Select an item to purchase",
                It.IsAny<List<Item>>(),
                "buy"))
            .Returns(() =>
            {
                _floor.Merchant.RemoveMerchantItem(item);
                return item;
            });

        // Act
        Meet();

        // Assert
        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(0, _player.Inventory.Items.Count);
        Assert.AreEqual(0, _floor.Merchant.GetMerchantItems().Count);

        Assert.IsNull(item.Inventory);

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never());

        Assert.IsTrue(HasMessage("selected item is no longer available"));

        _itemFactory.Verify(f => f.TargetedStockRefresh(
            It.IsAny<Item>(), It.IsAny<int>()), Times.Never());
    }

    [TestMethod]
    public void Meeting_Buy_ItemRemovedDuringConfirmation_DoesNotPurchase()
    {
        // Arrange
        var item = MakeWeapon();

        Stock(item);
        ChooseService(1);
        Select(item);

        _input.Setup(i => i.ConfirmAction(
                $"purchasing {item.Name} for {item.GetBuyPrice():F2} gold"))
            .Returns(() =>
            {
                Assert.IsTrue(_floor.Merchant.GetMerchantItems().Contains(item));
                Assert.AreEqual(100m, _player.AvailableGold());

                _floor.Merchant.RemoveMerchantItem(item);

                return true;
            });

        // Act
        Meet();

        // Assert
        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(0, _player.Inventory.Items.Count);

        Assert.IsNull(item.Inventory);
        Assert.IsFalse(_floor.Merchant.GetMerchantItems().Contains(item));

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once());

        Assert.IsTrue(HasMessage("selected item is no longer available"));
        Assert.IsFalse(HasMessage("has been purchased"));

        _itemFactory.Verify(f => f.TargetedStockRefresh(
            It.IsAny<Item>(), It.IsAny<int>()), Times.Never());
    }

    [TestMethod]
    public void Meeting_Buy_PriceChangedDuringConfirmation_DoesNotPurchase()
    {
        // Arrange
        var item = MakeWeapon(value: 20m);
        var originalPrice = item.GetBuyPrice();

        Stock(item);
        ChooseService(1);
        Select(item);

        _input.Setup(i => i.ConfirmAction(
                $"purchasing {item.Name} for {originalPrice:F2} gold"))
            .Returns(() =>
            {
                item.Value = 30m;

                return true;
            });

        // Act
        Meet();

        // Assert
        Assert.AreNotEqual(originalPrice, item.GetBuyPrice());

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(0, _player.Inventory.Items.Count);

        Assert.AreSame(item, _floor.Merchant.GetMerchantItems().Single());
        Assert.IsNull(item.Inventory);

        _output.Verify(o => o.WriteLine(
            "\nThe transaction price has changed. Please select the item again.",
            ConsoleColor.Yellow), Times.Once());

        Assert.IsFalse(HasMessage("has been purchased"));

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once());

        _itemFactory.Verify(f => f.TargetedStockRefresh(
            It.IsAny<Item>(), It.IsAny<int>()), Times.Never());
    }

    [TestMethod]
    public void Meeting_Sell_ConfirmationDeclined_PreservesItemAndGold()
    {
        // Arrange
        var item = MakeWeapon();

        _player.Inventory.AddItem(item);

        var price = item.GetSellPrice();

        ChooseService(2);
        Select(item);
        ConfirmTransaction(false);

        // Act
        Meet();

        // Assert
        Assert.AreEqual(100m, _player.AvailableGold());

        Assert.AreSame(item, _player.Inventory.Items.Single());
        Assert.AreSame(_player.Inventory, item.Inventory);

        _input.Verify(i => i.ConfirmAction(
            $"selling {item.Name} for {price:F2} gold"), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\nTransaction cancelled.",
            ConsoleColor.Yellow), Times.Once());

        Assert.IsFalse(HasMessage("has been sold"));
    }

    [TestMethod]
    public void Meeting_Sell_RunedItem_DeclinedConfirmation_PreservesRune()
    {
        // Arrange
        var sword = MakeWeapon();

        _player.Inventory.AddItem(sword);

        var rune = new WeaponRune
        {
            Id = 41,
            Name = "Fire Rune",
            Power = 2,
            Element = ElementType.Fire,
            Rarity = RarityLevel.Common,
            Duration = 3
        };

        _player.AddRune(rune, 2);
        _player.AddRune(rune, 2);

        var stack = _player.Inventory.Runes.Single();

        _player.EquipRune(sword, stack);

        var originalAttachment = sword.EquippedRune;
        var originalPrice = sword.GetSellPrice();

        ChooseService(2);
        Select(sword);
        ConfirmTransaction(false);

        // Act
        Meet();

        // Assert
        Assert.AreEqual(100m, _player.AvailableGold());

        Assert.AreSame(sword, _player.Inventory.Items.Single());
        Assert.AreSame(_player.Inventory, sword.Inventory);

        Assert.AreSame(originalAttachment, sword.EquippedRune);
        Assert.AreSame(originalAttachment, stack.EquippedRunes.Single());

        Assert.AreEqual(2, stack.Quantity);
        Assert.AreEqual(1, stack.GetNumberOfUnequippedCopies());

        Assert.AreEqual(originalPrice, sword.GetSellPrice());

        _output.Verify(o => o.WriteLine(
            "\nThe attached Fire Rune (Tier 2) will also be sold.",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(i => i.ConfirmAction(
            $"selling {sword.Name} for {originalPrice:F2} gold"), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\nTransaction cancelled.",
            ConsoleColor.Yellow), Times.Once());

        Assert.IsFalse(HasMessage("has been sold"));
    }

    [TestMethod]
    public void Meeting_Sell_ItemRemovedDuringConfirmation_DoesNotCompleteSale()
    {
        // Arrange
        var item = MakeWeapon();

        _player.Inventory.AddItem(item);

        var price = item.GetSellPrice();

        ChooseService(2);
        Select(item);

        _input.Setup(i => i.ConfirmAction(
                $"selling {item.Name} for {price:F2} gold"))
            .Returns(() =>
            {
                Assert.IsTrue(_player.Inventory.Items.Contains(item));
                Assert.AreEqual(100m, _player.AvailableGold());

                _player.Inventory.RemoveItem(item);

                return true;
            });

        // Act
        Meet();

        // Assert
        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(0, _player.Inventory.Items.Count);

        Assert.IsNull(item.Inventory);

        Assert.IsTrue(HasMessage("selected item is no longer available"));
        Assert.IsFalse(HasMessage("has been sold"));

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once());

        _itemFactory.Verify(f => f.TargetedStockRefresh(
            It.IsAny<Item>(), It.IsAny<int>()), Times.Never());
    }

    [TestMethod]
    public void Meeting_Sell_PriceChangedDuringConfirmation_DoesNotCompleteSale()
    {
        // Arrange
        var item = MakeWeapon(value: 20m);

        _player.Inventory.AddItem(item);

        var originalPrice = item.GetSellPrice();

        ChooseService(2);
        Select(item);

        _input.Setup(i => i.ConfirmAction(
                $"selling {item.Name} for {originalPrice:F2} gold"))
            .Returns(() =>
            {
                item.Value = 30m;

                return true;
            });

        // Act
        Meet();

        // Assert
        Assert.AreNotEqual(originalPrice, item.GetSellPrice());

        Assert.AreEqual(100m, _player.AvailableGold());

        Assert.AreSame(item, _player.Inventory.Items.Single());
        Assert.AreSame(_player.Inventory, item.Inventory);

        _output.Verify(o => o.WriteLine(
            "\nThe transaction price has changed. Please select the item again.",
            ConsoleColor.Yellow), Times.Once());

        Assert.IsFalse(HasMessage("has been sold"));

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once());
    }

    [TestMethod]
    public void Meeting_Buy_ConfirmationDeclinedThenRetried_PurchasesExactlyOnce()
    {
        // Arrange
        var item = MakeWeapon(value: 25m);
        var price = item.GetBuyPrice();

        Stock(item);

        QueueMenuChoices(1, 1, 0);
        Select(item);

        var confirmations = 0;

        _input.Setup(i => i.ConfirmAction(
                $"purchasing {item.Name} for {price:F2} gold"))
            .Returns(() =>
            {
                // Both attempts must begin with unchanged transaction state.
                Assert.AreEqual(100m, _player.AvailableGold());
                Assert.AreEqual(0, _player.Inventory.Items.Count);

                Assert.AreSame(item, _floor.Merchant.GetMerchantItems().Single());

                _itemFactory.Verify(f => f.TargetedStockRefresh(
                    It.IsAny<Item>(), It.IsAny<int>()), Times.Never());

                return ++confirmations == 2;
            });

        // Act
        Meet();

        // Assert
        Assert.AreEqual(2, confirmations);
        Assert.AreEqual(100m - price, _player.AvailableGold());

        Assert.AreSame(item, _player.Inventory.Items.Single());
        Assert.AreSame(_player.Inventory, item.Inventory);

        Assert.IsFalse(_floor.Merchant.GetMerchantItems().Contains(item));

        _input.Verify(i => i.ConfirmAction(
            $"purchasing {item.Name} for {price:F2} gold"), Times.Exactly(2));

        _output.Verify(o => o.WriteLine(
            "\nTransaction cancelled.",
            ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            $"\n{item.Name} has been purchased!",
            ConsoleColor.Green), Times.Once());

        _itemFactory.Verify(f => f.TargetedStockRefresh(
            item, _floor.Level), Times.Once());

        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), true), Times.Exactly(3));
    }

    [TestMethod]
    public void Meeting_Sell_ConfirmationDeclinedThenRetried_SellsExactlyOnce()
    {
        // Arrange
        var item = MakeWeapon(value: 25m);

        _player.Inventory.AddItem(item);

        var price = item.GetSellPrice();

        QueueMenuChoices(2, 2, 0);
        Select(item);

        var confirmations = 0;

        _input.Setup(i => i.ConfirmAction(
                $"selling {item.Name} for {price:F2} gold"))
            .Returns(() =>
            {
                Assert.AreEqual(100m, _player.AvailableGold());

                Assert.AreSame(item, _player.Inventory.Items.Single());
                Assert.AreSame(_player.Inventory, item.Inventory);

                return ++confirmations == 2;
            });

        // Act
        Meet();

        // Assert
        Assert.AreEqual(2, confirmations);
        Assert.AreEqual(100m + price, _player.AvailableGold());

        Assert.AreEqual(0, _player.Inventory.Items.Count);
        Assert.IsNull(item.Inventory);

        _input.Verify(i => i.ConfirmAction(
            $"selling {item.Name} for {price:F2} gold"), Times.Exactly(2));

        _output.Verify(o => o.WriteLine(
            "\nTransaction cancelled.",
            ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            $"\n{item.Name} has been sold!",
            ConsoleColor.Green), Times.Once());

        _itemFactory.Verify(f => f.TargetedStockRefresh(
            It.IsAny<Item>(), It.IsAny<int>()), Times.Never());

        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), true), Times.Exactly(3));
    }

    [TestMethod]
    public void Meeting_Buy_GoldReducedDuringConfirmation_RejectsPurchaseWithoutAdditionalCharge()
    {
        // Arrange
        var item = MakeWeapon(value: 25m);

        Stock(item);
        ChooseService(1);
        Select(item);

        var price = item.GetBuyPrice();

        _input.Setup(i => i.ConfirmAction(
                $"purchasing {item.Name} for {price:F2} gold"))
            .Returns(() =>
            {
                _player.Inventory.Gold = 10m;

                return true;
            });

        // Act
        Meet();

        // Assert
        Assert.AreEqual(10m, _player.AvailableGold());
        Assert.AreEqual(0, _player.Inventory.Items.Count);

        Assert.AreSame(item, _floor.Merchant.GetMerchantItems().Single());
        Assert.IsNull(item.Inventory);

        Assert.IsTrue(HasMessage("Unable to purchase item:"));
        Assert.IsTrue(HasMessage("short by"));
        Assert.IsFalse(HasMessage("has been purchased"));

        _itemFactory.Verify(f => f.TargetedStockRefresh(
            It.IsAny<Item>(), It.IsAny<int>()), Times.Never());
    }
}