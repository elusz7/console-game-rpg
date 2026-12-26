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
public class MenuTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IRandomProvider> _random = null!;
    private Mock<IItemFactory> _itemFactory = null!;
    private MerchantHelper _merchant = null!;
    private Floor _floor = null!;
    private Player _player = null!;
    private List<string> _messages = null!;
    private List<int> _menuSizes = null!;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>();
        _output = new Mock<IOutputManager>();
        _random = new Mock<IRandomProvider>();
        _itemFactory = new Mock<IItemFactory>();
        _messages = [];
        _menuSizes = [];

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, _) => _messages.Add(message));

        // Exit is always the final menu option, regardless of available services.
        _input.Setup(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()))
            .Returns((string _, int? max, bool _) =>
            {
                _menuSizes.Add(max ?? 0);
                return max ?? 1;
            });

        _player = new Player
        {
            Id = 17,
            Name = "Test Hero",
            Level = 5,
            Archetype = new Archetype { ArchetypeType = ArchetypeType.Martial },
            Inventory = new Inventory
            {
                Id = 9, Gold = 123, Capacity = 100m
            }
        };
        _player.Inventory.Player = _player;

        _floor = new Floor(_itemFactory.Object, _random.Object)
        {
            Level = 5,
            HasMetMerchant = true
        };

        _merchant = new MerchantHelper(
            _input.Object,
            _output.Object,
            _random.Object,
            Mock.Of<IRecipeDao>(), NullLogger<MerchantHelper>.Instance);
    }

    private void Meet() => _merchant.Meeting(_floor, _player);

    private bool HasMessage(string text) =>
        _messages.Any(m => m.Contains(text, StringComparison.OrdinalIgnoreCase));

    private void AssertOptionAbsent(string label) =>
        Assert.IsFalse(_messages.Any(m => m.Contains($". {label}", StringComparison.Ordinal)),
            $"The menu should not contain '{label}'.");

    private void AssertOptionPresent(string label) =>
        Assert.IsTrue(_messages.Any(m => m.Contains($". {label}", StringComparison.Ordinal)),
            $"The menu should contain '{label}'.");

    private void AddWeapon(int requiredLevel = 5, bool cursed = false)
    {
        var weapon = new Weapon
        {
            Name = "Test Sword",
            RequiredLevel = requiredLevel,
            Weight = 1m,
            Value = 10m,
            AttackPower = 5
        };
        if (cursed) weapon.Curse();
        _player.Inventory.AddItem(weapon);
    }

    private void AddArmor(int requiredLevel = 5)
    {
        var armor = new Armor
        {
            Name = "Test Armor",
            RequiredLevel = requiredLevel,
            Weight = 1m,
            Value = 10m,
            DefensePower = 5,
            Resistance = 3
        };
        _player.Inventory.AddItem(armor);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_DisplaysMerchantMenu()
    {
        Meet();

        AssertOptionPresent("Buy Item");
        Assert.AreEqual(1, _menuSizes.Count);
        Assert.IsTrue(_floor.HasMetMerchant);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_DisplaysAvailableGold()
    {
        Meet();

        Assert.IsTrue(HasMessage("Available Gold: 123"));
    }

    [TestMethod]
    public void Meeting_ReturnVisit_AlwaysOffersBuySellAndExit()
    {
        Meet();

        AssertOptionPresent("Buy Item");
        AssertOptionPresent("Sell Item");
        AssertOptionPresent("Refresh Stock (15 Gold)");
        AssertOptionPresent("Exit");
        Assert.AreEqual(4, _menuSizes.Single());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_NoCursedItems_HidesPurifyOption()
    {
        AddWeapon();
        Meet();

        AssertOptionAbsent("Purify Item");
    }

    [TestMethod]
    public void Meeting_ReturnVisit_CursedItem_ShowsPurifyOption()
    {
        AddWeapon(cursed: true);
        Meet();

        AssertOptionPresent("Purify Item");
    }

    [TestMethod]
    public void Meeting_ReturnVisit_NoReforgableItems_HidesReforgeOption()
    {
        AddWeapon();
        Meet();

        AssertOptionAbsent("Reforge Armor");
    }

    [TestMethod]
    public void Meeting_ReturnVisit_ReforgableItem_ShowsReforgeOption()
    {
        AddArmor();
        Meet();

        AssertOptionPresent("Reforge Armor");
    }

    [TestMethod]
    public void Meeting_ReturnVisit_NoEnchantableItems_HidesEnchantOption()
    {
        Meet();

        AssertOptionAbsent("Enchant Item");
    }

    [TestMethod]
    public void Meeting_ReturnVisit_LowerLevelEnchantableItem_ShowsEnchantOption()
    {
        AddWeapon(requiredLevel: 4);
        Meet();

        AssertOptionPresent("Enchant Item");
    }

    [TestMethod]
    public void Meeting_ReturnVisit_ItemAtPlayerLevel_HidesEnchantOption()
    {
        AddWeapon(requiredLevel: 5);
        Meet();

        AssertOptionAbsent("Enchant Item");
    }

    [TestMethod]
    public void Meeting_ReturnVisit_Exit_EndsMeeting()
    {
        Meet();

        Assert.IsTrue(HasMessage("A pleasure as always, Test Hero"));
        Assert.AreEqual(1, _menuSizes.Count, "Exit should end the menu loop immediately.");
    }

    [TestMethod]
    public void Meeting_ReturnVisit_AfterService_ReturnsToMenu()
    {
        // Select Buy, where empty stock returns immediately, then select Exit.
        var calls = 0;
        _input.Setup(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()))
            .Returns((string _, int? max, bool _) =>
            {
                _menuSizes.Add(max ?? 0);
                return calls++ == 0 ? 1 : max ?? 1;
            });

        Meet();

        Assert.AreEqual(2, _menuSizes.Count, "The menu should appear again after Buy returns.");
        Assert.IsTrue(HasMessage("stock is currently empty"));
        Assert.IsTrue(HasMessage("A pleasure as always"));
    }

    [TestMethod]
    public void Meeting_ReturnVisit_MenuOptionsAreRenumberedCorrectly()
    {
        // With armor only: Buy=1, Sell=2, Reforge=3, Refresh=4, Exit=5.
        // The selected service must be Reforged, not Purify or Enchant.
        AddArmor();
        var calls = 0;
        _input.Setup(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()))
            .Returns((string _, int? max, bool _) =>
            {
                _menuSizes.Add(max ?? 0);
                return calls++ == 0 ? 3 : max ?? 1;
            });
        _input.Setup(i => i.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns((Item?)null);

        Meet();

        Assert.AreEqual(2, _menuSizes.Count);
        Assert.AreEqual(5, _menuSizes[0]);
        AssertOptionPresent("Reforge Armor");
        _input.Verify(i => i.SelectItem(
            It.Is<string>(s => s.Contains("reforge", StringComparison.OrdinalIgnoreCase)),
            It.IsAny<List<Item>>(),
            "reforge"), Times.Once);
        _input.Verify(i => i.SelectItem(
            It.Is<string>(s => s.Contains("purify", StringComparison.OrdinalIgnoreCase)),
            It.IsAny<List<Item>>(),
            "purify"), Times.Never);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_AllServicesAvailable_UsesExpectedMenuOrder()
    {
        AddWeapon(requiredLevel: 4, cursed: true);
        AddArmor(requiredLevel: 5);

        Meet();

        CollectionAssert.AreEqual(new[]
        {
            "1. Buy Item", "2. Sell Item", "3. Purify Item", "4. Reforge Armor",
            "5. Enchant Item", "6. Refresh Stock (15 Gold)", "7. Exit"
        }, _messages.Where(m => m.Length > 2 && char.IsDigit(m[0]) && m[1] == '.').ToArray());
        Assert.AreEqual(7, _menuSizes.Single());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_AfterPurification_RebuildsMenuAndRemovesPurifyOption()
    {
        AddWeapon(cursed: true);
        var weapon = (Weapon)_player.Inventory.Items.Single();
        var calls = 0;
        _input.Setup(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()))
            .Returns((string _, int? max, bool _) =>
            {
                _menuSizes.Add(max!.Value);
                return ++calls == 1 ? 3 : max.Value;
            });
        _input.Setup(i => i.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), "purify")).Returns(weapon);

        Meet();

        Assert.IsFalse(weapon.IsCursed());
        CollectionAssert.AreEqual(new[] { 5, 4 }, _menuSizes);
        Assert.AreEqual(1, _messages.Count(m => m.Contains(". Purify Item")));
        Assert.AreEqual(118m, _player.AvailableGold());
        Assert.IsTrue(HasMessage("Available Gold: 118"));
    }

    [TestMethod]
    public void Meeting_ReturnVisit_ConsumablesAndAboveLevelEquipment_DoNotEnableEnchant()
    {
        AddWeapon(requiredLevel: 6);
        _player.Inventory.AddItem(new Consumable { Name = "Potion", RequiredLevel = 1, Durability = 1 });

        Meet();

        AssertOptionAbsent("Enchant Item");
        Assert.AreEqual(4, _menuSizes.Single());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_AfterRefresh_DisplaysUpdatedPriceAndGold()
    {
        _itemFactory.Setup(f => f.CreateMerchantItems(_floor.Level)).Returns(new List<Item>());
        var calls = 0;
        _input.Setup(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()))
            .Returns((string _, int? max, bool _) =>
            {
                _menuSizes.Add(max!.Value);
                return ++calls == 1 ? max.Value - 1 : max.Value;
            });

        Meet();

        Assert.IsTrue(HasMessage("Refresh Stock (15 Gold)"));
        Assert.IsTrue(HasMessage("Refresh Stock (30 Gold)"));
        Assert.IsTrue(HasMessage("Available Gold: 108"));
        Assert.AreEqual(108m, _player.AvailableGold());
        CollectionAssert.AreEqual(new[] { 4, 4 }, _menuSizes);
    }

}