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
public class ItemServicesTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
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
        _random = new Mock<IRandomProvider>();
        _messages = [];

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, _) => _messages.Add(message));

        // Item methods use their own injected random provider. Avoid random failures
        // and make reforging/enchantment stat changes reproducible.
        _random.Setup(r => r.NextDouble()).Returns(0.99);
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);

        _player = new Player
        {
            Id = 17,
            Name = "Test Hero",
            Level = 5,
            Archetype = new Archetype { ArchetypeType = ArchetypeType.Martial },
            Inventory = new Inventory
            {
                Id = 9, Gold = 100m, Capacity = 100m
            }
        };
        _player.Inventory.Player = _player;

        _floor = new Floor(Mock.Of<IItemFactory>(), _random.Object)
        {
            Level = 5,
            HasMetMerchant = true
        };

        _merchant = new MerchantHelper(
            _input.Object, _output.Object, _random.Object,
            Mock.Of<IRecipeDao>(), NullLogger<MerchantHelper>.Instance);

        // Exit immediately unless a test explicitly selects a service.
        _input.Setup(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()))
            .Returns((string _, int? max, bool _) => max ?? 1);
    }

    private Weapon AddWeapon(int level = 4, bool cursed = false)
    {
        var weapon = new Weapon(_random.Object)
        {
            Name = "Test Sword", RequiredLevel = level, Weight = 1m,
            Value = 20m, AttackPower = 10, Durability = 10, DamageType = DamageType.Martial
        };
        if (cursed) weapon.Curse();
        _player.Inventory.AddItem(weapon);
        return weapon;
    }

    private Armor AddArmor(int level = 4, bool cursed = false)
    {
        var armor = new Armor(_random.Object)
        {
            Name = "Test Armor", RequiredLevel = level, Weight = 1m,
            Value = 20m, DefensePower = 5, Resistance = 3, Durability = 10
        };
        if (cursed) armor.Curse();
        _player.Inventory.AddItem(armor);
        return armor;
    }

    private void ChooseService(int option)
    {
        _menuCalls = 0;
        _input.Setup(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()))
            .Returns((string _, int? max, bool _) => ++_menuCalls == 1 ? option : max ?? 1);
    }

    private void Select(Item? item) =>
        _input.Setup(i => i.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(item);

    private void Meet() => _merchant.Meeting(_floor, _player);
    private bool HasMessage(string fragment) =>
        _messages.Any(m => m.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    private bool HasOption(string label) =>
        _messages.Any(m => m.Contains($". {label}", StringComparison.Ordinal));

    // Menu order: Buy=1, Sell=2, optional Purify/Reforge/Enchant, Refresh, Exit.

    [TestMethod]
    public void Meeting_Purify_NoCursedItems_HidesService()
    {
        AddWeapon();
        Meet();
        Assert.IsFalse(HasOption("Purify Item"));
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
    }

    [TestMethod]
    public void Meeting_Purify_CursedItem_RemovesCurse()
    {
        var weapon = AddWeapon(cursed: true);
        ChooseService(3);
        Select(weapon);
        Meet();
        Assert.IsFalse(weapon.IsCursed());
        Assert.AreEqual(90m, _player.AvailableGold()); // 20 × 0.50, rounded to cents
        Assert.IsTrue(HasMessage("Test Sword has been purified"));
    }

    [TestMethod]
    public void Meeting_Purify_Failure_DisplaysError()
    {
        var weapon = AddWeapon(cursed: true);
        _player.Inventory.Gold = 0;
        ChooseService(3);
        Select(weapon);
        Meet();
        Assert.IsTrue(weapon.IsCursed());
        Assert.IsTrue(HasMessage("issue with your purification"));
        Assert.IsTrue(HasMessage("short by"));
    }

    [TestMethod]
    public void Meeting_Reforge_NoEligibleArmor_HidesService()
    {
        AddWeapon();
        Meet();
        Assert.IsFalse(HasOption("Reforge Armor"));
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
    }

    [TestMethod]
    public void Meeting_Reforge_ValidArmor_UpdatesStats()
    {
        var armor = AddArmor();
        ChooseService(3);
        Select(armor);
        Meet();
        Assert.AreEqual(0, armor.DefensePower); // Next(0, totalPower + 1) returns 0
        Assert.AreEqual(8, armor.Resistance);
        Assert.AreEqual(93.40m, _player.AvailableGold());
    }

    [TestMethod]
    public void Meeting_Reforge_Success_DisplaysOldAndNewStats()
    {
        var armor = AddArmor();
        ChooseService(3);
        Select(armor);
        Meet();
        Assert.IsTrue(HasMessage("UPDATED [Test Armor]"));
        Assert.IsTrue(HasMessage("DEF: 5 --> 0"));
        Assert.IsTrue(HasMessage("RES: 3 --> 8"));
    }

    [TestMethod]
    public void Meeting_Reforge_Failure_DisplaysError()
    {
        var armor = AddArmor();
        _player.Inventory.Gold = 0;
        ChooseService(3);
        Select(armor);
        Meet();
        Assert.AreEqual(5, armor.DefensePower);
        Assert.AreEqual(3, armor.Resistance);
        Assert.IsTrue(HasMessage("issue with reforging"));
        Assert.IsTrue(HasMessage("short by"));
    }

    [TestMethod]
    public void Meeting_Enchant_NoEligibleItems_HidesService()
    {
        AddWeapon(level: 5);
        AddArmor(level: 5);
        Meet();
        Assert.IsFalse(HasOption("Enchant Item"));
    }

    [TestMethod]
    public void Meeting_Enchant_Cancelled_DoesNotModifyItem()
    {
        var weapon = AddWeapon(level: 4);
        ChooseService(3);
        Select(null);
        Meet();
        Assert.AreEqual(4, weapon.RequiredLevel);
        Assert.AreEqual(10, weapon.AttackPower);
        Assert.AreEqual(100m, _player.AvailableGold());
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
    }

    [TestMethod]
    public void Meeting_Enchant_Armor_IncreasesRequiredLevelAndStats()
    {
        var armor = AddArmor(level: 4);
        // Reforge is option 3, Enchant is option 4.
        ChooseService(4);
        Select(armor);
        Meet();
        Assert.AreEqual(5, armor.RequiredLevel);
        Assert.IsTrue(armor.DefensePower > 5);
        Assert.IsTrue(armor.Resistance > 3);
        Assert.AreEqual(80m, _player.AvailableGold());
    }

    [TestMethod]
    public void Meeting_Enchant_Success_DisplaysOldAndNewStats()
    {
        var weapon = AddWeapon(level: 4);
        ChooseService(3);
        Select(weapon);
        Meet();
        Assert.IsTrue(HasMessage("Test Sword | LVL: 4 --> 5"));
        Assert.IsTrue(HasMessage("ATK: 10 -->"));
    }

    [TestMethod]
    public void Meeting_Enchant_Failure_DisplaysError()
    {
        var weapon = AddWeapon(level: 4);
        _player.Inventory.Gold = 0;
        ChooseService(3);
        Select(weapon);
        Meet();
        Assert.AreEqual(4, weapon.RequiredLevel);
        Assert.AreEqual(10, weapon.AttackPower);
        Assert.IsTrue(HasMessage("issue with the enchantment process"));
        Assert.IsTrue(HasMessage("short by"));
    }

    [TestMethod]
    public void Meeting_Purify_OnlyCursedItemsAreOffered()
    {
        var cursed = AddArmor(cursed: true);
        AddWeapon(cursed: false);
        _player.Inventory.AddItem(new Consumable { Name = "Potion", Durability = 1 });
        ChooseService(3);
        Select(null);

        Meet();

        var selection = _input.Invocations.Single(i => i.Method.Name == nameof(IInputManager.SelectItem));
        Assert.AreEqual("purify", selection.Arguments[2]);
        CollectionAssert.AreEqual(new Item[] { cursed }, (List<Item>)selection.Arguments[1]);
    }

    [TestMethod]
    public void Meeting_Enchant_OnlyEnchantableItemsBelowPlayerLevelAreOffered()
    {
        var eligible = AddWeapon(level: 4);
        AddWeapon(level: 5);
        AddArmor(level: 6);
        _player.Inventory.AddItem(new Consumable { Name = "Potion", RequiredLevel = 1, Durability = 1 });
        // Armor exposes Reforge even when above player level.
        ChooseService(4);
        Select(null);

        Meet();

        var selection = _input.Invocations.Single(i => i.Method.Name == nameof(IInputManager.SelectItem));
        Assert.AreEqual("enchant", selection.Arguments[2]);
        CollectionAssert.AreEqual(new Item[] { eligible }, (List<Item>)selection.Arguments[1]);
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
        Assert.AreEqual(5, armor.DefensePower);
        Assert.AreEqual(3, armor.Resistance);
        Assert.AreEqual(20m, armor.Value);
        Assert.IsTrue(HasMessage("Reforge attempt failed"));
        Assert.IsFalse(HasMessage("UPDATED ["));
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
        Assert.AreEqual(5, armor.DefensePower);
        Assert.AreEqual(3, armor.Resistance);
        Assert.IsTrue(HasMessage("No gold taken"));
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
        Assert.AreEqual(4, item.RequiredLevel);
        Assert.AreEqual(20m, item.Value);
        if (item is Armor a)
        {
            Assert.AreEqual(5, a.DefensePower);
            Assert.AreEqual(3, a.Resistance);
        }
        else
            Assert.AreEqual(10, ((Weapon)item).AttackPower);
        Assert.IsTrue(HasMessage("Enchantment attempt failed"));
        Assert.IsFalse(HasMessage("LVL: 4 --> 5"));
    }

}