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
public class ItemServicesTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IRandomProvider> _random = null!;
    private MerchantHelper _merchantHelper = null!;
    private Merchant _merchant = null!;
    private Floor _floor = null!;
    private Player _player = null!;
    private List<string> _messages = null!;

    private readonly Queue<int> _menuChoices = new();

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _random = new Mock<IRandomProvider>();
        _messages = [];

        _menuChoices.Clear();

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, _) => _messages.Add(message));

        // Item methods use their own injected random provider.
        // Avoid random failures and make stat changes reproducible.
        _random.Setup(r => r.NextDouble()).Returns(0.99);
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);

        _player = new Player
        {
            Id = 17,
            Name = "Test Hero",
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

        _merchant = new Merchant(Mock.Of<IItemFactory>())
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

        // All merchant transactions are confirmed by default.
        // Individual tests override this when testing cancellation.
        _input.Setup(i => i.ConfirmAction(It.IsAny<string>()))
            .Returns(true);

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int maximum, bool allowBack) =>
            {
                Assert.IsTrue(allowBack);

                Assert.IsTrue(_menuChoices.Count > 0,
                    "Unexpected additional merchant menu.");

                var choice = _menuChoices.Dequeue();

                Assert.IsTrue(choice >= 0 && choice <= maximum,
                    $"Invalid scripted merchant menu choice: {choice}.");

                return choice;
            });
    }

    #region Fixture Helpers

    private Weapon AddWeapon(int level = 4, bool cursed = false)
    {
        var weapon = new Weapon(_random.Object)
        {
            Name = "Test Sword",
            RequiredLevel = level,
            Weight = 1m,
            Value = 20m,
            AttackPower = 10,
            Durability = 10,
            DamageType = DamageType.Martial
        };

        if (cursed)
            weapon.Curse();

        _player.Inventory.AddItem(weapon);

        return weapon;
    }

    private Armor AddArmor(int level = 4, bool cursed = false)
    {
        var armor = new Armor(_random.Object)
        {
            Name = "Test Armor",
            RequiredLevel = level,
            Weight = 1m,
            Value = 20m,
            DefensePower = 5,
            Resistance = 3,
            Durability = 10
        };

        if (cursed)
            armor.Curse();

        _player.Inventory.AddItem(armor);

        return armor;
    }

    private void QueueMenuChoices(params int[] choices)
    {
        foreach (var choice in choices)
            _menuChoices.Enqueue(choice);
    }

    private void ChooseService(int option)
    {
        QueueMenuChoices(option, 0);
    }

    private void Select(Item? item)
    {
        _input.Setup(i => i.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(item);
    }

    private void Meet()
    {
        _merchantHelper.Meeting(_floor, _player);

        Assert.AreEqual(0, _menuChoices.Count,
            "Not all scripted merchant menu choices were used.");
    }

    private bool HasMessage(string fragment) =>
        _messages.Any(m => m.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    private bool HasOption(string label) =>
        _messages.Any(m => m.EndsWith($". {label}", StringComparison.Ordinal));

    private void AssertNoConfirmation()
    {
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never());
    }

    private void AssertNoSelection()
    {
        _input.Verify(i => i.SelectItem(
            It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()),
            Times.Never());
    }

    private void AssertConfirmation(string action, Item item, decimal price)
    {
        _input.Verify(i => i.ConfirmAction(
            $"{action} {item.Name} for {price:F2} gold"),
            Times.Once());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Once());
    }

    private void AssertSelection(string prompt, string purpose, params Item[] expectedItems)
    {
        var selection = _input.Invocations.Single(
            i => i.Method.Name == nameof(IInputManager.SelectItem));

        Assert.AreEqual(prompt, selection.Arguments[0]);
        Assert.AreEqual(purpose, selection.Arguments[2]);

        CollectionAssert.AreEqual(expectedItems, (List<Item>)selection.Arguments[1]);
    }

    private (Item Item, int Option, string Action, decimal Price) CreateServiceItem(string service)
    {
        return service switch
        {
            "purify" => (AddWeapon(cursed: true), 3, "purifying", 10m),
            "reforge" => (AddArmor(), 3, "reforging", 6.60m),
            "enchant" => (AddWeapon(), 3, "enchanting", 20m),
            _ => throw new ArgumentOutOfRangeException(nameof(service))
        };
    }

    private static void AssertEquipmentUnchanged(Item item)
    {
        Assert.AreEqual(4, item.RequiredLevel);
        Assert.AreEqual(20m, item.Value);
        Assert.AreEqual(10, item.Durability);

        switch (item)
        {
            case Weapon weapon:
                Assert.AreEqual(10, weapon.AttackPower);
                break;

            case Armor armor:
                Assert.AreEqual(5, armor.DefensePower);
                Assert.AreEqual(3, armor.Resistance);
                break;
        }
    }

    private void AssertServiceNotCompleted()
    {
        Assert.IsFalse(HasMessage("has been purified"));
        Assert.IsFalse(HasMessage("has been reforged"));
        Assert.IsFalse(HasMessage("has been enchanted"));
    }

    #endregion

    // Merchant menu order:
    // 1. Buy Items
    // 2. Sell Items
    // Optional Purify Items
    // Optional Reforge Armor
    // Optional Enchant Items
    // Refresh Stock
    // 0. Leave Merchant

    #region Purification

    [TestMethod]
    public void Meeting_Purify_NoCursedItems_HidesService()
    {
        AddWeapon();

        QueueMenuChoices(0);

        Meet();

        Assert.IsFalse(HasOption("Purify Items"));

        AssertNoSelection();
        AssertNoConfirmation();
    }

    [TestMethod]
    public void Meeting_Purify_Cancelled_DoesNotModifyItem()
    {
        var weapon = AddWeapon(cursed: true);

        ChooseService(3);
        Select(null);

        Meet();

        Assert.IsTrue(weapon.IsCursed());
        Assert.AreEqual(100m, _player.AvailableGold());

        _output.Verify(o => o.WriteLine(
            "\nPurification cancelled.",
            ConsoleColor.Yellow), Times.Once());

        AssertNoConfirmation();
        AssertServiceNotCompleted();
    }

    [TestMethod]
    public void Meeting_Purify_CursedItem_RemovesCurse()
    {
        var weapon = AddWeapon(cursed: true);

        ChooseService(3);
        Select(weapon);

        Meet();

        Assert.IsFalse(weapon.IsCursed());

        // Existing purification price: 20 × 0.50.
        Assert.AreEqual(90m, _player.AvailableGold());

        AssertConfirmation("purifying", weapon, 10m);

        _output.Verify(o => o.WriteLine(
            "\nTest Sword has been purified!",
            ConsoleColor.Green), Times.Once());
    }

    [TestMethod]
    public void Meeting_Purify_CursedArmor_RemovesCurse()
    {
        var armor = AddArmor(cursed: true);

        ChooseService(3);
        Select(armor);

        Meet();

        Assert.IsFalse(armor.IsCursed());
        Assert.AreEqual(90m, _player.AvailableGold());

        Assert.AreEqual(5, armor.DefensePower);
        Assert.AreEqual(3, armor.Resistance);
        Assert.AreEqual(4, armor.RequiredLevel);

        AssertConfirmation("purifying", armor, 10m);

        _output.Verify(o => o.WriteLine(
            "\nTest Armor has been purified!",
            ConsoleColor.Green), Times.Once());
    }

    [TestMethod]
    public void Meeting_Purify_Failure_DisplaysError()
    {
        var weapon = AddWeapon(cursed: true);

        _player.Inventory.Gold = 0m;

        ChooseService(3);
        Select(weapon);

        Meet();

        Assert.IsTrue(weapon.IsCursed());
        Assert.AreEqual(0m, _player.AvailableGold());

        Assert.IsTrue(HasMessage("Unable to purify item"));
        Assert.IsTrue(HasMessage("short by"));

        AssertServiceNotCompleted();

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message =>
                message.Contains("Unable to purify item") &&
                message.Contains("short by")),
            ConsoleColor.Red), Times.Once());
    }

    [TestMethod]
    public void Meeting_Purify_OnlyCursedItemsAreOffered()
    {
        var cursed = AddArmor(cursed: true);

        AddWeapon(cursed: false);

        _player.Inventory.AddItem(new Consumable
        {
            Name = "Potion",
            Durability = 1
        });

        ChooseService(3);
        Select(null);

        Meet();

        AssertSelection("Select an item to purify", "purify", cursed);

        AssertNoConfirmation();
    }

    [TestMethod]
    public void Meeting_Purify_ConfirmedTransaction_RemovesServiceWhenNoCursedItemsRemain()
    {
        var weapon = AddWeapon(cursed: true);

        ChooseService(3);
        Select(weapon);

        Meet();

        Assert.IsFalse(weapon.IsCursed());

        Assert.AreEqual(1, _messages.Count(message =>
            message.EndsWith(". Purify Items", StringComparison.Ordinal)));

        Assert.IsTrue(HasOption("Enchant Items"));

        Assert.AreEqual(90m, _player.AvailableGold());

        // The second merchant menu must be rebuilt after purification.
        _input.Verify(i => i.ReadMenuChoice(5, true), Times.Once());
        _input.Verify(i => i.ReadMenuChoice(4, true), Times.Once());
    }

    #endregion

    #region Reforging

    [TestMethod]
    public void Meeting_Reforge_NoEligibleArmor_HidesService()
    {
        AddWeapon();

        QueueMenuChoices(0);

        Meet();

        Assert.IsFalse(HasOption("Reforge Armor"));

        AssertNoSelection();
        AssertNoConfirmation();
    }

    [TestMethod]
    public void Meeting_Reforge_Cancelled_DoesNotModifyArmor()
    {
        var armor = AddArmor();

        ChooseService(3);
        Select(null);

        Meet();

        Assert.AreEqual(5, armor.DefensePower);
        Assert.AreEqual(3, armor.Resistance);
        Assert.AreEqual(100m, _player.AvailableGold());

        _output.Verify(o => o.WriteLine(
            "\nReforging cancelled.",
            ConsoleColor.Yellow), Times.Once());

        AssertNoConfirmation();
        AssertServiceNotCompleted();
    }

    [TestMethod]
    public void Meeting_Reforge_ValidArmor_UpdatesStats()
    {
        var armor = AddArmor();

        var price = armor.GetReforgePrice();

        ChooseService(3);
        Select(armor);

        Meet();

        // Next(0, totalPower + 1) returns 0.
        Assert.AreEqual(0, armor.DefensePower);
        Assert.AreEqual(8, armor.Resistance);

        Assert.AreEqual(6.60m, price);
        Assert.AreEqual(93.40m, _player.AvailableGold());

        AssertConfirmation("reforging", armor, price);
    }

    [TestMethod]
    public void Meeting_Reforge_Success_DisplaysOldAndNewStats()
    {
        var armor = AddArmor();

        ChooseService(3);
        Select(armor);

        Meet();

        _output.Verify(o => o.WriteLine(
            "\nTest Armor has been reforged!",
            ConsoleColor.Green), Times.Once());

        _output.Verify(o => o.WriteLine(
            "LVL: 4 | DEF: 5 --> 0 | RES: 3 --> 8",
            ConsoleColor.Green), Times.Once());

        Assert.IsFalse(HasMessage("No gold was charged"));
        Assert.IsFalse(HasMessage("The unsuccessful attempt cost"));
    }

    [TestMethod]
    public void Meeting_Reforge_Failure_DisplaysError()
    {
        var armor = AddArmor();

        _player.Inventory.Gold = 0m;

        ChooseService(3);
        Select(armor);

        Meet();

        Assert.AreEqual(5, armor.DefensePower);
        Assert.AreEqual(3, armor.Resistance);
        Assert.AreEqual(0m, _player.AvailableGold());

        Assert.IsTrue(HasMessage("Unable to reforge armor"));
        Assert.IsTrue(HasMessage("short by"));

        _output.Verify(o => o.WriteLine(
            "No gold was charged.",
            ConsoleColor.Yellow), Times.Once());

        AssertServiceNotCompleted();
    }

    [TestMethod]
    public void Meeting_Reforge_OnlyArmorIsOffered()
    {
        var armor = AddArmor();

        AddWeapon();

        _player.Inventory.AddItem(new Consumable
        {
            Name = "Potion",
            Durability = 1
        });

        _player.Inventory.AddItem(new Valuable
        {
            Name = "Ruby",
            Value = 25m
        });

        ChooseService(3);
        Select(null);

        Meet();

        AssertSelection("Select armor to reforge", "reforge", armor);

        AssertNoConfirmation();
    }

    [TestMethod]
    public void Meeting_Reforge_ArmorAbovePlayerLevel_RemainsAvailable()
    {
        var armor = AddArmor(level: 6);

        ChooseService(3);
        Select(null);

        Meet();

        AssertSelection("Select armor to reforge", "reforge", armor);

        Assert.IsTrue(HasOption("Reforge Armor"));
        Assert.IsFalse(HasOption("Enchant Items"));

        AssertNoConfirmation();
    }

    [TestMethod]
    public void Meeting_Reforge_RandomFailure_ChargesFeeWithoutChangingStats()
    {
        var armor = AddArmor();

        _random.Setup(r => r.NextDouble()).Returns(0d);

        var cost = armor.GetReforgePrice();

        ChooseService(3);
        Select(armor);

        Meet();

        Assert.AreEqual(100m - cost, _player.AvailableGold());

        AssertEquipmentUnchanged(armor);

        Assert.IsTrue(HasMessage("Unable to reforge armor"));
        Assert.IsTrue(HasMessage("Reforge attempt failed"));

        _output.Verify(o => o.WriteLine(
            $"The unsuccessful attempt cost {cost:F2} gold.",
            ConsoleColor.Yellow), Times.Once());

        Assert.IsFalse(HasMessage("No gold was charged"));

        AssertConfirmation("reforging", armor, cost);
        AssertServiceNotCompleted();
    }

    [TestMethod]
    public void Meeting_Reforge_NoStatChange_DoesNotChargeFee()
    {
        var armor = AddArmor();

        _random.Setup(r => r.Next(0, 9)).Returns(5);

        ChooseService(3);
        Select(armor);

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());

        AssertEquipmentUnchanged(armor);

        Assert.IsTrue(HasMessage("No gold taken"));

        _output.Verify(o => o.WriteLine(
            "No gold was charged.",
            ConsoleColor.Yellow), Times.Once());

        Assert.IsFalse(HasMessage("The unsuccessful attempt cost"));

        AssertServiceNotCompleted();
    }

    [TestMethod]
    public void Meeting_Reforge_ExactGoldBalance_CompletesTransaction()
    {
        var armor = AddArmor();

        var price = armor.GetReforgePrice();

        _player.Inventory.Gold = price;

        ChooseService(3);
        Select(armor);

        Meet();

        Assert.AreEqual(0m, _player.AvailableGold());
        Assert.AreEqual(0, armor.DefensePower);
        Assert.AreEqual(8, armor.Resistance);

        AssertConfirmation("reforging", armor, price);
    }

    #endregion

    #region Enchantment

    [TestMethod]
    public void Meeting_Enchant_NoEligibleItems_HidesService()
    {
        AddWeapon(level: 5);
        AddArmor(level: 5);

        QueueMenuChoices(0);

        Meet();

        Assert.IsFalse(HasOption("Enchant Items"));

        AssertNoSelection();
        AssertNoConfirmation();
    }

    [TestMethod]
    public void Meeting_Enchant_Cancelled_DoesNotModifyItem()
    {
        var weapon = AddWeapon(level: 4);

        ChooseService(3);
        Select(null);

        Meet();

        AssertEquipmentUnchanged(weapon);

        Assert.AreEqual(100m, _player.AvailableGold());

        _output.Verify(o => o.WriteLine(
            "\nEnchantment cancelled.",
            ConsoleColor.Yellow), Times.Once());

        AssertNoConfirmation();
        AssertServiceNotCompleted();
    }

    [TestMethod]
    public void Meeting_Enchant_Weapon_IncreasesRequiredLevelAndAttack()
    {
        var weapon = AddWeapon(level: 4);

        ChooseService(3);
        Select(weapon);

        Meet();

        Assert.AreEqual(5, weapon.RequiredLevel);
        Assert.IsTrue(weapon.AttackPower > 10);
        Assert.AreEqual(80m, _player.AvailableGold());

        AssertConfirmation("enchanting", weapon, 20m);

        _output.Verify(o => o.WriteLine(
            "\nTest Sword has been enchanted!",
            ConsoleColor.Green), Times.Once());
    }

    [TestMethod]
    public void Meeting_Enchant_Armor_IncreasesRequiredLevelAndStats()
    {
        var armor = AddArmor(level: 4);

        // Reforge is option 3; Enchant is option 4.
        ChooseService(4);
        Select(armor);

        Meet();

        Assert.AreEqual(5, armor.RequiredLevel);
        Assert.IsTrue(armor.DefensePower > 5);
        Assert.IsTrue(armor.Resistance > 3);
        Assert.AreEqual(80m, _player.AvailableGold());

        AssertConfirmation("enchanting", armor, 20m);

        _output.Verify(o => o.WriteLine(
            "\nTest Armor has been enchanted!",
            ConsoleColor.Green), Times.Once());
    }

    [TestMethod]
    public void Meeting_Enchant_Success_DisplaysOldAndNewStats()
    {
        var weapon = AddWeapon(level: 4);

        ChooseService(3);
        Select(weapon);

        Meet();

        _output.Verify(o => o.WriteLine(
            "\nTest Sword has been enchanted!",
            ConsoleColor.Green), Times.Once());

        _output.Verify(o => o.WriteLine(
            $"LVL: 4 --> 5 | ATK: 10 --> {weapon.AttackPower}",
            ConsoleColor.Green), Times.Once());
    }

    [TestMethod]
    public void Meeting_Enchant_ArmorSuccess_DisplaysOldAndNewStats()
    {
        var armor = AddArmor(level: 4);

        ChooseService(4);
        Select(armor);

        Meet();

        _output.Verify(o => o.WriteLine(
            "\nTest Armor has been enchanted!",
            ConsoleColor.Green), Times.Once());

        _output.Verify(o => o.WriteLine(
            $"LVL: 4 --> 5 | DEF: 5 --> {armor.DefensePower} | RES: 3 --> {armor.Resistance}",
            ConsoleColor.Green), Times.Once());
    }

    [TestMethod]
    public void Meeting_Enchant_Failure_DisplaysError()
    {
        var weapon = AddWeapon(level: 4);

        _player.Inventory.Gold = 0m;

        ChooseService(3);
        Select(weapon);

        Meet();

        AssertEquipmentUnchanged(weapon);

        Assert.AreEqual(0m, _player.AvailableGold());

        Assert.IsTrue(HasMessage("Unable to enchant item"));
        Assert.IsTrue(HasMessage("short by"));

        _output.Verify(o => o.WriteLine(
            "No gold was charged.",
            ConsoleColor.Yellow), Times.Once());

        AssertServiceNotCompleted();
    }

    [TestMethod]
    public void Meeting_Enchant_OnlyEnchantableItemsBelowPlayerLevelAreOffered()
    {
        var eligible = AddWeapon(level: 4);

        AddWeapon(level: 5);
        AddArmor(level: 6);

        _player.Inventory.AddItem(new Consumable
        {
            Name = "Potion",
            RequiredLevel = 1,
            Durability = 1
        });

        // Armor exposes Reforge even when above the player's level.
        ChooseService(4);
        Select(null);

        Meet();

        AssertSelection("Select an item to enchant", "enchant", eligible);

        AssertNoConfirmation();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Meeting_Enchant_RandomFailure_ChargesFeeWithoutChangingEquipment(bool armor)
    {
        Item item = armor ? AddArmor() : AddWeapon();

        _random.Setup(r => r.NextDouble()).Returns(0d);

        ChooseService(armor ? 4 : 3);
        Select(item);

        Meet();

        Assert.AreEqual(80m, _player.AvailableGold());

        AssertEquipmentUnchanged(item);

        Assert.IsTrue(HasMessage("Unable to enchant item"));
        Assert.IsTrue(HasMessage("Enchantment attempt failed"));

        _output.Verify(o => o.WriteLine(
            $"The unsuccessful attempt cost {20m:F2} gold.",
            ConsoleColor.Yellow), Times.Once());

        Assert.IsFalse(HasMessage("LVL: 4 --> 5"));
        Assert.IsFalse(HasMessage("No gold was charged"));

        AssertConfirmation("enchanting", item, 20m);
        AssertServiceNotCompleted();
    }

    [TestMethod]
    public void Meeting_Enchant_ReachingPlayerLevel_RemovesService()
    {
        var weapon = AddWeapon(level: 4);

        ChooseService(3);
        Select(weapon);

        Meet();

        Assert.AreEqual(_player.Level, weapon.RequiredLevel);

        Assert.AreEqual(1, _messages.Count(message =>
            message.EndsWith(". Enchant Items", StringComparison.Ordinal)));

        _input.Verify(i => i.ReadMenuChoice(4, true), Times.Once());
        _input.Verify(i => i.ReadMenuChoice(3, true), Times.Once());
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Meeting_Enchant_ExactGoldBalance_CompletesTransaction(bool armor)
    {
        Item item = armor ? AddArmor() : AddWeapon();

        _player.Inventory.Gold = 20m;

        ChooseService(armor ? 4 : 3);
        Select(item);

        Meet();

        Assert.AreEqual(0m, _player.AvailableGold());
        Assert.AreEqual(5, item.RequiredLevel);

        AssertConfirmation("enchanting", item, 20m);
    }

    #endregion

    #region Transaction Confirmation

    [DataTestMethod]
    [DataRow("purify")]
    [DataRow("reforge")]
    [DataRow("enchant")]
    public void Meeting_ItemService_ConfirmationDeclined_DoesNotChargeOrModifyItem(string service)
    {
        var (item, option, action, price) = CreateServiceItem(service);

        ChooseService(option);
        Select(item);

        _input.Setup(i => i.ConfirmAction(
                $"{action} {item.Name} for {price:F2} gold"))
            .Returns(false);

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());

        AssertEquipmentUnchanged(item);

        if (service == "purify")
            Assert.IsTrue(((Weapon)item).IsCursed());

        Assert.AreSame(item, _player.Inventory.Items.Single());
        Assert.AreSame(_player.Inventory, item.Inventory);

        AssertConfirmation(action, item, price);

        _output.Verify(o => o.WriteLine(
            "\nTransaction cancelled.",
            ConsoleColor.Yellow), Times.Once());

        AssertServiceNotCompleted();

        _random.Verify(r => r.NextDouble(), Times.Never());
    }

    [DataTestMethod]
    [DataRow("purify")]
    [DataRow("reforge")]
    [DataRow("enchant")]
    public void Meeting_ItemService_ConfirmationRequestedBeforeMutation(string service)
    {
        var (item, option, action, price) = CreateServiceItem(service);

        ChooseService(option);
        Select(item);

        _input.Setup(i => i.ConfirmAction(
                $"{action} {item.Name} for {price:F2} gold"))
            .Returns(() =>
            {
                Assert.AreEqual(100m, _player.AvailableGold());

                AssertEquipmentUnchanged(item);

                if (service == "purify")
                    Assert.IsTrue(((Weapon)item).IsCursed());

                AssertServiceNotCompleted();

                return true;
            });

        Meet();

        Assert.AreEqual(100m - price, _player.AvailableGold());

        AssertConfirmation(action, item, price);
    }

    [DataTestMethod]
    [DataRow("reforge")]
    [DataRow("enchant")]
    public void Meeting_RiskyItemService_DisplaysFailureCostWarningBeforeConfirmation(string service)
    {
        var (item, option, action, price) = CreateServiceItem(service);

        ChooseService(option);
        Select(item);

        _input.Setup(i => i.ConfirmAction(
                $"{action} {item.Name} for {price:F2} gold"))
            .Returns(() =>
            {
                _output.Verify(o => o.WriteLine(
                    "\nThis service may fail and still consume gold.",
                    ConsoleColor.Yellow), Times.Once());

                Assert.AreEqual(100m, _player.AvailableGold());

                return false;
            });

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());

        AssertEquipmentUnchanged(item);

        AssertConfirmation(action, item, price);
        AssertServiceNotCompleted();
    }

    [TestMethod]
    public void Meeting_Purify_DoesNotDisplayRiskyServiceWarning()
    {
        var weapon = AddWeapon(cursed: true);

        ChooseService(3);
        Select(weapon);

        Meet();

        _output.Verify(o => o.WriteLine(
            "\nThis service may fail and still consume gold.",
            ConsoleColor.Yellow), Times.Never());

        Assert.IsFalse(weapon.IsCursed());
    }

    [DataTestMethod]
    [DataRow("purify")]
    [DataRow("reforge")]
    [DataRow("enchant")]
    public void Meeting_ItemService_ConfirmationDeclinedThenRetried_ChargesExactlyOnce(string service)
    {
        var (item, option, action, price) = CreateServiceItem(service);

        QueueMenuChoices(option, option, 0);

        Select(item);

        var confirmationCount = 0;

        _input.Setup(i => i.ConfirmAction(
                $"{action} {item.Name} for {price:F2} gold"))
            .Returns(() =>
            {
                confirmationCount++;

                Assert.AreEqual(100m, _player.AvailableGold());

                AssertEquipmentUnchanged(item);
                AssertServiceNotCompleted();

                if (service == "purify")
                    Assert.IsTrue(((Weapon)item).IsCursed());

                return confirmationCount == 2;
            });

        Meet();

        Assert.AreEqual(2, confirmationCount);
        Assert.AreEqual(100m - price, _player.AvailableGold());

        _input.Verify(i => i.ConfirmAction(
            $"{action} {item.Name} for {price:F2} gold"),
            Times.Exactly(2));

        _input.Verify(i => i.SelectItem(
            It.IsAny<string>(), It.IsAny<List<Item>>(), service),
            Times.Exactly(2));

        _output.Verify(o => o.WriteLine(
            "\nTransaction cancelled.",
            ConsoleColor.Yellow), Times.Once());

        var successMessage = service switch
        {
            "purify" => $"\n{item.Name} has been purified!",
            "reforge" => $"\n{item.Name} has been reforged!",
            "enchant" => $"\n{item.Name} has been enchanted!",
            _ => throw new ArgumentOutOfRangeException(nameof(service))
        };

        _output.Verify(o => o.WriteLine(successMessage, ConsoleColor.Green),
            Times.Once());

        switch (service)
        {
            case "purify":
                Assert.IsFalse(((Weapon)item).IsCursed());
                break;

            case "reforge":
                Assert.AreEqual(0, ((Armor)item).DefensePower);
                Assert.AreEqual(8, ((Armor)item).Resistance);
                break;

            case "enchant":
                Assert.AreEqual(5, item.RequiredLevel);
                Assert.IsTrue(((Weapon)item).AttackPower > 10);
                break;
        }
    }

    #endregion

    #region Stale Item Selections

    [DataTestMethod]
    [DataRow("purify")]
    [DataRow("reforge")]
    [DataRow("enchant")]
    public void Meeting_ItemService_UnownedSelection_RejectsTransaction(string service)
    {
        var (ownedItem, option, _, _) = CreateServiceItem(service);

        Item unownedItem = service == "reforge"
            ? new Armor(_random.Object)
            {
                Name = "Unowned Armor",
                RequiredLevel = 4,
                Value = 20m,
                Durability = 10,
                DefensePower = 5,
                Resistance = 3
            }
            : new Weapon(_random.Object)
            {
                Name = "Unowned Sword",
                RequiredLevel = 4,
                Value = 20m,
                Durability = 10,
                AttackPower = 10,
                DamageType = DamageType.Martial
            };

        if (service == "purify")
            ((Weapon)unownedItem).Curse();

        ChooseService(option);
        Select(unownedItem);

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());

        Assert.AreSame(ownedItem, _player.Inventory.Items.Single());

        AssertEquipmentUnchanged(ownedItem);
        AssertEquipmentUnchanged(unownedItem);

        if (service == "purify")
        {
            Assert.IsTrue(((Weapon)ownedItem).IsCursed());
            Assert.IsTrue(((Weapon)unownedItem).IsCursed());
        }

        Assert.IsNull(unownedItem.Inventory);

        _output.Verify(o => o.WriteLine(
            "\nThe selected item is no longer available for this transaction.",
            ConsoleColor.Yellow), Times.Once());

        AssertNoConfirmation();
        AssertServiceNotCompleted();
    }

    [DataTestMethod]
    [DataRow("purify")]
    [DataRow("reforge")]
    [DataRow("enchant")]
    public void Meeting_ItemService_ItemRemovedDuringSelection_RejectsTransaction(string service)
    {
        var (item, option, _, _) = CreateServiceItem(service);

        ChooseService(option);

        _input.Setup(i => i.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), service))
            .Returns(() =>
            {
                // Simulate an inventory change while the selector is open.
                Assert.IsTrue(_player.Inventory.Items.Remove(item));

                return item;
            });

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());

        Assert.IsFalse(_player.Inventory.Items.Contains(item));

        AssertEquipmentUnchanged(item);

        if (service == "purify")
            Assert.IsTrue(((Weapon)item).IsCursed());

        _output.Verify(o => o.WriteLine(
            "\nThe selected item is no longer available for this transaction.",
            ConsoleColor.Yellow), Times.Once());

        AssertNoConfirmation();
        AssertServiceNotCompleted();
    }

    [DataTestMethod]
    [DataRow("purify")]
    [DataRow("reforge")]
    [DataRow("enchant")]
    public void Meeting_ItemService_ItemRemovedDuringConfirmation_RejectsTransaction(string service)
    {
        var (item, option, action, price) = CreateServiceItem(service);

        ChooseService(option);
        Select(item);

        _input.Setup(i => i.ConfirmAction(
                $"{action} {item.Name} for {price:F2} gold"))
            .Returns(() =>
            {
                Assert.AreEqual(100m, _player.AvailableGold());

                Assert.IsTrue(_player.Inventory.Items.Remove(item));

                return true;
            });

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());

        Assert.IsFalse(_player.Inventory.Items.Contains(item));

        AssertEquipmentUnchanged(item);

        if (service == "purify")
            Assert.IsTrue(((Weapon)item).IsCursed());

        AssertConfirmation(action, item, price);

        _output.Verify(o => o.WriteLine(
            "\nThe selected item is no longer available for this transaction.",
            ConsoleColor.Yellow), Times.Once());

        AssertServiceNotCompleted();
    }

    [TestMethod]
    public void Meeting_Enchant_ItemBecomesIneligibleDuringSelection_RejectsTransaction()
    {
        var weapon = AddWeapon(level: 4);

        ChooseService(3);

        _input.Setup(i => i.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), "enchant"))
            .Returns(() =>
            {
                weapon.RequiredLevel = _player.Level;

                return weapon;
            });

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(5, weapon.RequiredLevel);
        Assert.AreEqual(10, weapon.AttackPower);
        Assert.AreEqual(20m, weapon.Value);

        _output.Verify(o => o.WriteLine(
            "\nThe selected item is no longer available for this transaction.",
            ConsoleColor.Yellow), Times.Once());

        AssertNoConfirmation();
        AssertServiceNotCompleted();
    }

    [TestMethod]
    public void Meeting_Enchant_ItemBecomesIneligibleDuringConfirmation_RejectsTransaction()
    {
        var weapon = AddWeapon(level: 4);

        ChooseService(3);
        Select(weapon);

        _input.Setup(i => i.ConfirmAction(
                $"enchanting {weapon.Name} for {20m:F2} gold"))
            .Returns(() =>
            {
                // Simulate the item reaching the player's level before execution.
                weapon.RequiredLevel = _player.Level;

                return true;
            });

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(5, weapon.RequiredLevel);
        Assert.AreEqual(10, weapon.AttackPower);
        Assert.AreEqual(20m, weapon.Value);

        AssertConfirmation("enchanting", weapon, 20m);

        _output.Verify(o => o.WriteLine(
            "\nThe selected item is no longer available for this transaction.",
            ConsoleColor.Yellow), Times.Once());

        AssertServiceNotCompleted();
    }

    [TestMethod]
    public void Meeting_Enchant_SelectorReturnsIneligibleOwnedItem_RejectsTransaction()
    {
        var eligible = AddWeapon(level: 4);
        var ineligible = AddWeapon(level: 5);

        ChooseService(3);
        Select(ineligible);

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());
        Assert.AreEqual(4, eligible.RequiredLevel);
        Assert.AreEqual(5, ineligible.RequiredLevel);

        Assert.AreEqual(10, eligible.AttackPower);
        Assert.AreEqual(10, ineligible.AttackPower);

        AssertSelection("Select an item to enchant", "enchant", eligible);

        AssertNoConfirmation();
        AssertServiceNotCompleted();

        _output.Verify(o => o.WriteLine(
            "\nThe selected item is no longer available for this transaction.",
            ConsoleColor.Yellow), Times.Once());
    }

    [TestMethod]
    public void Meeting_Purify_SelectorReturnsUncursedOwnedItem_RejectsTransaction()
    {
        var cursed = AddWeapon(cursed: true);
        var uncursed = AddWeapon(cursed: false);

        ChooseService(3);
        Select(uncursed);

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());

        Assert.IsTrue(cursed.IsCursed());
        Assert.IsFalse(uncursed.IsCursed());

        AssertSelection("Select an item to purify", "purify", cursed);

        AssertNoConfirmation();
        AssertServiceNotCompleted();

        _output.Verify(o => o.WriteLine(
            "\nThe selected item is no longer available for this transaction.",
            ConsoleColor.Yellow), Times.Once());
    }

    [TestMethod]
    public void Meeting_Reforge_SelectorReturnsWeapon_RejectsTransaction()
    {
        var armor = AddArmor();
        var weapon = AddWeapon();

        ChooseService(3);
        Select(weapon);

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());

        AssertEquipmentUnchanged(armor);
        AssertEquipmentUnchanged(weapon);

        AssertSelection("Select armor to reforge", "reforge", armor);

        AssertNoConfirmation();
        AssertServiceNotCompleted();

        _output.Verify(o => o.WriteLine(
            "\nThe selected item is no longer available for this transaction.",
            ConsoleColor.Yellow), Times.Once());
    }

    #endregion

    #region Transaction Price and Balance Changes

    [DataTestMethod]
    [DataRow("purify")]
    [DataRow("reforge")]
    [DataRow("enchant")]
    public void Meeting_ItemService_PriceChangesDuringConfirmation_RejectsTransaction(string service)
    {
        var (item, option, action, price) = CreateServiceItem(service);

        ChooseService(option);
        Select(item);

        _input.Setup(i => i.ConfirmAction(
                $"{action} {item.Name} for {price:F2} gold"))
            .Returns(() =>
            {
                Assert.AreEqual(100m, _player.AvailableGold());

                item.Value = 40m;

                return true;
            });

        Meet();

        Assert.AreEqual(100m, _player.AvailableGold());

        // Preserve the simulated external price change without applying
        // the merchant service.
        Assert.AreEqual(40m, item.Value);
        Assert.AreEqual(4, item.RequiredLevel);
        Assert.AreEqual(10, item.Durability);

        if (item is Weapon weapon)
        {
            Assert.AreEqual(10, weapon.AttackPower);

            if (service == "purify")
                Assert.IsTrue(weapon.IsCursed());
        }

        if (item is Armor armor)
        {
            Assert.AreEqual(5, armor.DefensePower);
            Assert.AreEqual(3, armor.Resistance);
        }

        AssertConfirmation(action, item, price);

        _output.Verify(o => o.WriteLine(
            "\nThe transaction price has changed. Please select the item again.",
            ConsoleColor.Yellow), Times.Once());

        AssertServiceNotCompleted();
    }

    [DataTestMethod]
    [DataRow("purify")]
    [DataRow("reforge")]
    [DataRow("enchant")]
    public void Meeting_ItemService_GoldBecomesInsufficientDuringConfirmation_DoesNotModifyItem(string service)
    {
        var (item, option, action, price) = CreateServiceItem(service);

        ChooseService(option);
        Select(item);

        var remainingGold = price - 0.01m;

        _input.Setup(i => i.ConfirmAction(
                $"{action} {item.Name} for {price:F2} gold"))
            .Returns(() =>
            {
                _player.Inventory.Gold = remainingGold;

                return true;
            });

        Meet();

        Assert.AreEqual(remainingGold, _player.AvailableGold());

        AssertEquipmentUnchanged(item);

        if (service == "purify")
            Assert.IsTrue(((Weapon)item).IsCursed());

        AssertConfirmation(action, item, price);

        Assert.IsTrue(HasMessage("short by"));

        AssertServiceNotCompleted();
    }

    [DataTestMethod]
    [DataRow("purify")]
    [DataRow("reforge")]
    [DataRow("enchant")]
    public void Meeting_ItemService_OneCentBelowRequiredPrice_RejectsTransaction(string service)
    {
        var (item, option, action, price) = CreateServiceItem(service);

        _player.Inventory.Gold = price - 0.01m;

        ChooseService(option);
        Select(item);

        Meet();

        Assert.AreEqual(price - 0.01m, _player.AvailableGold());

        AssertEquipmentUnchanged(item);

        if (service == "purify")
            Assert.IsTrue(((Weapon)item).IsCursed());

        AssertConfirmation(action, item, price);

        Assert.IsTrue(HasMessage("short by"));

        AssertServiceNotCompleted();
    }

    [TestMethod]
    public void Meeting_Purify_ExactGoldBalance_CompletesTransaction()
    {
        var weapon = AddWeapon(cursed: true);

        _player.Inventory.Gold = 10m;

        ChooseService(3);
        Select(weapon);

        Meet();

        Assert.AreEqual(0m, _player.AvailableGold());
        Assert.IsFalse(weapon.IsCursed());

        AssertConfirmation("purifying", weapon, 10m);
    }

    #endregion

    #region Cancellation and Retry Navigation

    [DataTestMethod]
    [DataRow("purify")]
    [DataRow("reforge")]
    [DataRow("enchant")]
    public void Meeting_ItemService_SelectionCancelledThenRetried_CompletesExactlyOnce(string service)
    {
        var (item, option, action, price) = CreateServiceItem(service);

        QueueMenuChoices(option, option, 0);

        _input.SetupSequence(i => i.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), service))
            .Returns((Item?)null)
            .Returns(item)
            .Throws(new AssertFailedException(
                "Unexpected additional item selection."));

        _input.Setup(i => i.ConfirmAction(
                $"{action} {item.Name} for {price:F2} gold"))
            .Returns(() =>
            {
                Assert.AreEqual(100m, _player.AvailableGold());

                AssertEquipmentUnchanged(item);

                if (service == "purify")
                    Assert.IsTrue(((Weapon)item).IsCursed());

                AssertServiceNotCompleted();

                return true;
            });

        Meet();

        Assert.AreEqual(100m - price, _player.AvailableGold());

        AssertConfirmation(action, item, price);

        _input.Verify(i => i.SelectItem(
            It.IsAny<string>(), It.IsAny<List<Item>>(), service),
            Times.Exactly(2));

        var cancellationMessage = service switch
        {
            "purify" => "\nPurification cancelled.",
            "reforge" => "\nReforging cancelled.",
            "enchant" => "\nEnchantment cancelled.",
            _ => throw new ArgumentOutOfRangeException(nameof(service))
        };

        var successMessage = service switch
        {
            "purify" => $"\n{item.Name} has been purified!",
            "reforge" => $"\n{item.Name} has been reforged!",
            "enchant" => $"\n{item.Name} has been enchanted!",
            _ => throw new ArgumentOutOfRangeException(nameof(service))
        };

        _output.Verify(o => o.WriteLine(
            cancellationMessage, ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            successMessage, ConsoleColor.Green), Times.Once());
    }

    [TestMethod]
    public void Meeting_Reforge_FailedPaidAttemptThenRetry_ChargesEachAttemptExactlyOnce()
    {
        var armor = AddArmor();

        var price = armor.GetReforgePrice();

        _random.SetupSequence(r => r.NextDouble())
            .Returns(0d)
            .Returns(0.99);

        QueueMenuChoices(3, 3, 0);

        Select(armor);

        var confirmations = 0;

        _input.Setup(i => i.ConfirmAction(
                $"reforging {armor.Name} for {price:F2} gold"))
            .Returns(() =>
            {
                Assert.AreEqual(100m - confirmations * price,
                    _player.AvailableGold());

                Assert.AreEqual(5, armor.DefensePower);
                Assert.AreEqual(3, armor.Resistance);

                confirmations++;

                return true;
            });

        Meet();

        Assert.AreEqual(2, confirmations);

        Assert.AreEqual(100m - 2 * price, _player.AvailableGold());
        Assert.AreEqual(0, armor.DefensePower);
        Assert.AreEqual(8, armor.Resistance);

        _output.Verify(o => o.WriteLine(
            $"The unsuccessful attempt cost {price:F2} gold.",
            ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            "\nTest Armor has been reforged!",
            ConsoleColor.Green), Times.Once());

        _input.Verify(i => i.ConfirmAction(
            $"reforging {armor.Name} for {price:F2} gold"),
            Times.Exactly(2));
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Meeting_Enchant_FailedPaidAttemptThenRetry_ChargesEachAttemptExactlyOnce(bool armor)
    {
        Item item = armor ? AddArmor() : AddWeapon();

        var option = armor ? 4 : 3;

        _random.SetupSequence(r => r.NextDouble())
            .Returns(0d)
            .Returns(0.99);

        QueueMenuChoices(option, option, 0);

        Select(item);

        var confirmations = 0;

        _input.Setup(i => i.ConfirmAction(
                $"enchanting {item.Name} for {20m:F2} gold"))
            .Returns(() =>
            {
                Assert.AreEqual(100m - confirmations * 20m,
                    _player.AvailableGold());

                AssertEquipmentUnchanged(item);

                confirmations++;

                return true;
            });

        Meet();

        Assert.AreEqual(2, confirmations);

        Assert.AreEqual(60m, _player.AvailableGold());
        Assert.AreEqual(5, item.RequiredLevel);

        if (item is Weapon weapon)
        {
            Assert.IsTrue(weapon.AttackPower > 10);
        }
        else if (item is Armor enchantedArmor)
        {
            Assert.IsTrue(enchantedArmor.DefensePower > 5);
            Assert.IsTrue(enchantedArmor.Resistance > 3);
        }

        _output.Verify(o => o.WriteLine(
            $"The unsuccessful attempt cost {20m:F2} gold.",
            ConsoleColor.Yellow), Times.Once());

        _output.Verify(o => o.WriteLine(
            $"\n{item.Name} has been enchanted!",
            ConsoleColor.Green), Times.Once());

        _input.Verify(i => i.ConfirmAction(
            $"enchanting {item.Name} for {20m:F2} gold"),
            Times.Exactly(2));
    }

    #endregion

    #region Exception Propagation

    [DataTestMethod]
    [DataRow("purify")]
    [DataRow("reforge")]
    [DataRow("enchant")]
    public void Meeting_ItemService_SelectionThrows_PropagatesWithoutChargingGold(string service)
    {
        var (item, option, _, _) = CreateServiceItem(service);

        var exception = new InvalidOperationException("Item selection failed.");

        QueueMenuChoices(option);

        _input.Setup(i => i.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), service))
            .Throws(exception);

        Assert.AreSame(exception,
            Assert.ThrowsException<InvalidOperationException>(() =>
                _merchantHelper.Meeting(_floor, _player)));

        Assert.AreEqual(100m, _player.AvailableGold());

        AssertEquipmentUnchanged(item);

        if (service == "purify")
            Assert.IsTrue(((Weapon)item).IsCursed());

        Assert.AreEqual(0, _menuChoices.Count);

        AssertNoConfirmation();
        AssertServiceNotCompleted();
    }

    [DataTestMethod]
    [DataRow("purify")]
    [DataRow("reforge")]
    [DataRow("enchant")]
    public void Meeting_ItemService_ConfirmationThrows_PropagatesWithoutChargingGold(string service)
    {
        var (item, option, action, price) = CreateServiceItem(service);

        var exception = new InvalidOperationException("Confirmation failed.");

        QueueMenuChoices(option);
        Select(item);

        _input.Setup(i => i.ConfirmAction(
                $"{action} {item.Name} for {price:F2} gold"))
            .Throws(exception);

        Assert.AreSame(exception,
            Assert.ThrowsException<InvalidOperationException>(() =>
                _merchantHelper.Meeting(_floor, _player)));

        Assert.AreEqual(100m, _player.AvailableGold());

        AssertEquipmentUnchanged(item);

        if (service == "purify")
            Assert.IsTrue(((Weapon)item).IsCursed());

        Assert.AreEqual(0, _menuChoices.Count);

        AssertConfirmation(action, item, price);
        AssertServiceNotCompleted();
    }

    #endregion
}