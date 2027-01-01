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
public class MenuTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IRandomProvider> _random = null!;
    private Mock<IItemFactory> _itemFactory = null!;
    private MerchantHelper _merchantHelper = null!;
    private Merchant _merchant = null!;
    private Floor _floor = null!;
    private Player _player = null!;
    private List<string> _messages = null!;
    private List<int> _menuSizes = null!;

    private readonly Queue<int> _menuChoices = new();

    private const string MenuHeading = "\n=== Merchant ===";
    private const string BuyOption = "Buy Items";
    private const string SellOption = "Sell Items";
    private const string PurifyOption = "Purify Items";
    private const string ReforgeOption = "Reforge Armor";
    private const string EnchantOption = "Enchant Items";
    private const string LeaveOption = "Leave Merchant";

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _random = new Mock<IRandomProvider>();
        _itemFactory = new Mock<IItemFactory>();

        _messages = [];
        _menuSizes = [];

        _menuChoices.Clear();

        _output.Setup(o => o.WriteLine(It.IsAny<string>(), It.IsAny<ConsoleColor>()))
            .Callback<string, ConsoleColor>((message, _) => _messages.Add(message));

        _random.Setup(r => r.NextDouble()).Returns(0.99);
        _random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _random.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Returns((int min, int _) => min);

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Returns((int maximum, bool allowBack) =>
            {
                Assert.IsTrue(allowBack,
                    "Merchant navigation must allow returning with option 0.");

                _menuSizes.Add(maximum);

                Assert.IsTrue(_menuChoices.Count > 0,
                    "Unexpected additional merchant menu.");

                var choice = _menuChoices.Dequeue();

                Assert.IsTrue(choice >= 0 && choice <= maximum,
                    $"Invalid scripted merchant selection {choice}. Maximum: {maximum}.");

                return choice;
            });

        // Transactions are confirmed by default. Individual tests may
        // override this behavior when testing cancellation.
        _input.Setup(i => i.ConfirmAction(It.IsAny<string>()))
            .Returns(true);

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
                Gold = 123m,
                Capacity = 100m,
                Player = _player
            }
        };

        _itemFactory.Setup(f => f.CreateMerchantItems(It.IsAny<int>()))
            .Returns(() => []);

        _merchant = new Merchant(_itemFactory.Object)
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

    private void QueueMenuChoices(params int[] choices)
    {
        foreach (var choice in choices)
            _menuChoices.Enqueue(choice);
    }

    private void Meet()
    {
        // Tests that only inspect the menu leave immediately.
        if (_menuChoices.Count == 0)
            QueueMenuChoices(0);

        _merchantHelper.Meeting(_floor, _player);

        Assert.AreEqual(0, _menuChoices.Count,
            "Not all scripted merchant menu choices were used.");
    }

    private bool HasMessage(string text) =>
        _messages.Any(m => m.Contains(text, StringComparison.OrdinalIgnoreCase));

    private static string RefreshOption(decimal price) =>
        $"Refresh Stock ({price:F2} Gold)";

    private void AssertOptionAbsent(string label)
    {
        Assert.IsFalse(_messages.Any(m =>
                m.EndsWith($". {label}", StringComparison.Ordinal)),
            $"The menu should not contain '{label}'.");
    }

    private void AssertOptionPresent(string label)
    {
        Assert.IsTrue(_messages.Any(m =>
                m.EndsWith($". {label}", StringComparison.Ordinal)),
            $"The menu should contain '{label}'.");
    }

    private List<string> GetMenuRows()
    {
        return _messages
            .Where(message =>
            {
                var separator = message.IndexOf(". ", StringComparison.Ordinal);

                return separator > 0 &&
                       int.TryParse(message[..separator], out _);
            })
            .ToList();
    }

    private List<List<string>> GetDisplayedMenus()
    {
        var menus = new List<List<string>>();
        List<string>? currentMenu = null;

        foreach (var message in _messages)
        {
            if (message == MenuHeading)
            {
                currentMenu = [];
                menus.Add(currentMenu);

                continue;
            }

            if (currentMenu == null)
                continue;

            var separator = message.IndexOf(". ", StringComparison.Ordinal);

            if (separator > 0 &&
                int.TryParse(message[..separator], out _))
            {
                currentMenu.Add(message);
            }
        }

        return menus;
    }

    private void AssertMenuOrder(params string[] expectedRows)
    {
        CollectionAssert.AreEqual(expectedRows, GetMenuRows().ToArray());
    }

    private void AssertMenuSizes(params int[] expectedSizes)
    {
        CollectionAssert.AreEqual(expectedSizes, _menuSizes.ToArray());
    }

    private void AssertNoTransactionInput()
    {
        _input.Verify(i => i.SelectItem(
            It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()),
            Times.Never());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
            Times.Never());
    }

    private Weapon AddWeapon(int requiredLevel = 5, bool cursed = false)
    {
        var weapon = new Weapon(_random.Object)
        {
            Name = "Test Sword",
            RequiredLevel = requiredLevel,
            Weight = 1m,
            Value = 10m,
            AttackPower = 5,
            Durability = 10,
            DamageType = DamageType.Martial
        };

        if (cursed)
            weapon.Curse();

        _player.Inventory.AddItem(weapon);

        return weapon;
    }

    private Armor AddArmor(int requiredLevel = 5, bool cursed = false)
    {
        var armor = new Armor(_random.Object)
        {
            Name = "Test Armor",
            RequiredLevel = requiredLevel,
            Weight = 1m,
            Value = 10m,
            DefensePower = 5,
            Resistance = 3,
            Durability = 10
        };

        if (cursed)
            armor.Curse();

        _player.Inventory.AddItem(armor);

        return armor;
    }

    private void SelectItem(Item? item)
    {
        _input.Setup(i => i.SelectItem(
                It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(item);
    }

    #endregion

    #region Merchant Menu Presentation

    [TestMethod]
    public void Meeting_ReturnVisit_DisplaysMerchantMenu()
    {
        Meet();

        _output.Verify(o => o.WriteLine(
            MenuHeading, ConsoleColor.Cyan), Times.Once());

        AssertOptionPresent(BuyOption);

        Assert.AreEqual(1, _menuSizes.Count);
        Assert.IsTrue(_floor.Merchant.HasMetMerchant);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_DisplaysMerchantName()
    {
        var merchantName = _floor.Merchant.GetMerchantName();

        Meet();

        _output.Verify(o => o.WriteLine(
            merchantName, ConsoleColor.Yellow), Times.Once());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_DisplaysAvailableGold()
    {
        Meet();

        _output.Verify(o => o.WriteLine(
            $"\nAvailable Gold: {123m:F2}\n",
            ConsoleColor.DarkYellow), Times.Once());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_FractionalGold_DisplaysTwoDecimalPlaces()
    {
        _player.Inventory.Gold = 123.45m;

        Meet();

        _output.Verify(o => o.WriteLine(
            $"\nAvailable Gold: {123.45m:F2}\n",
            ConsoleColor.DarkYellow), Times.Once());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_AlwaysOffersBuySellRefreshAndLeave()
    {
        Meet();

        AssertOptionPresent(BuyOption);
        AssertOptionPresent(SellOption);
        AssertOptionPresent(RefreshOption(15m));
        AssertOptionPresent(LeaveOption);

        AssertMenuSizes(3);

        AssertMenuOrder(
            "1. Buy Items",
            "2. Sell Items",
            $"3. {RefreshOption(15m)}",
            "0. Leave Merchant");
    }

    [TestMethod]
    public void Meeting_ReturnVisit_MenuOptionsUseStandardColor()
    {
        Meet();

        foreach (var row in GetMenuRows())
        {
            _output.Verify(o => o.WriteLine(
                row, ConsoleColor.Yellow), Times.Once());
        }
    }

    [TestMethod]
    public void Meeting_ReturnVisit_LeaveIsAlwaysOptionZero()
    {
        AddWeapon(requiredLevel: 4, cursed: true);
        AddArmor();

        Meet();

        var rows = GetMenuRows();

        Assert.AreEqual("0. Leave Merchant", rows[^1]);

        Assert.AreEqual(1, rows.Count(row =>
            row.EndsWith($". {LeaveOption}", StringComparison.Ordinal)));

        AssertOptionAbsent("Exit");

        AssertMenuSizes(6);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_ReadMenuChoice_AllowsBack()
    {
        Meet();

        _input.Verify(i => i.ReadMenuChoice(3, true), Times.Once());

        _input.Verify(i => i.ReadMenuChoice(
            It.IsAny<int>(), false), Times.Never());

        _input.Verify(i => i.ReadBoundedInt(
            It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>()),
            Times.Never());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_ZeroGold_StillDisplaysMerchantMenu()
    {
        _player.Inventory.Gold = 0m;

        Meet();

        AssertMenuSizes(3);

        AssertOptionPresent(BuyOption);
        AssertOptionPresent(SellOption);
        AssertOptionPresent(RefreshOption(15m));
        AssertOptionPresent(LeaveOption);

        _output.Verify(o => o.WriteLine(
            $"\nAvailable Gold: {0m:F2}\n",
            ConsoleColor.DarkYellow), Times.Once());

        AssertNoTransactionInput();
    }

    #endregion

    #region Contextual Purification Menu

    [TestMethod]
    public void Meeting_ReturnVisit_NoCursedItems_HidesPurifyOption()
    {
        AddWeapon();

        Meet();

        AssertOptionAbsent(PurifyOption);
        AssertMenuSizes(3);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_CursedWeapon_ShowsPurifyOption()
    {
        AddWeapon(cursed: true);

        Meet();

        AssertOptionPresent(PurifyOption);

        AssertMenuOrder(
            "1. Buy Items",
            "2. Sell Items",
            "3. Purify Items",
            $"4. {RefreshOption(15m)}",
            "0. Leave Merchant");

        AssertMenuSizes(4);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_CursedArmor_ShowsPurifyAndReforgeOptions()
    {
        AddArmor(cursed: true);

        Meet();

        AssertOptionPresent(PurifyOption);
        AssertOptionPresent(ReforgeOption);
        AssertOptionAbsent(EnchantOption);

        AssertMenuOrder(
            "1. Buy Items",
            "2. Sell Items",
            "3. Purify Items",
            "4. Reforge Armor",
            $"5. {RefreshOption(15m)}",
            "0. Leave Merchant");

        AssertMenuSizes(5);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_MultipleCursedItems_OnlyDisplaysOnePurifyOption()
    {
        AddWeapon(cursed: true);
        AddArmor(cursed: true);

        Meet();

        Assert.AreEqual(1, GetMenuRows().Count(row =>
            row.EndsWith($". {PurifyOption}", StringComparison.Ordinal)));

        AssertMenuSizes(5);
    }

    #endregion

    #region Contextual Reforge Menu

    [TestMethod]
    public void Meeting_ReturnVisit_NoReforgableItems_HidesReforgeOption()
    {
        AddWeapon();

        Meet();

        AssertOptionAbsent(ReforgeOption);
        AssertMenuSizes(3);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_ReforgableItem_ShowsReforgeOption()
    {
        AddArmor();

        Meet();

        AssertOptionPresent(ReforgeOption);

        AssertMenuOrder(
            "1. Buy Items",
            "2. Sell Items",
            "3. Reforge Armor",
            $"4. {RefreshOption(15m)}",
            "0. Leave Merchant");

        AssertMenuSizes(4);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_ArmorAbovePlayerLevel_StillShowsReforgeOption()
    {
        AddArmor(requiredLevel: 6);

        Meet();

        AssertOptionPresent(ReforgeOption);
        AssertOptionAbsent(EnchantOption);

        AssertMenuSizes(4);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_MultipleArmorItems_OnlyDisplaysOneReforgeOption()
    {
        AddArmor();
        AddArmor();

        Meet();

        Assert.AreEqual(1, GetMenuRows().Count(row =>
            row.EndsWith($". {ReforgeOption}", StringComparison.Ordinal)));

        AssertMenuSizes(4);
    }

    #endregion

    #region Contextual Enchantment Menu

    [TestMethod]
    public void Meeting_ReturnVisit_NoEnchantableItems_HidesEnchantOption()
    {
        Meet();

        AssertOptionAbsent(EnchantOption);
        AssertMenuSizes(3);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_LowerLevelWeapon_ShowsEnchantOption()
    {
        AddWeapon(requiredLevel: 4);

        Meet();

        AssertOptionPresent(EnchantOption);

        AssertMenuOrder(
            "1. Buy Items",
            "2. Sell Items",
            "3. Enchant Items",
            $"4. {RefreshOption(15m)}",
            "0. Leave Merchant");

        AssertMenuSizes(4);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_LowerLevelArmor_ShowsReforgeAndEnchantOptions()
    {
        AddArmor(requiredLevel: 4);

        Meet();

        AssertOptionPresent(ReforgeOption);
        AssertOptionPresent(EnchantOption);

        AssertMenuOrder(
            "1. Buy Items",
            "2. Sell Items",
            "3. Reforge Armor",
            "4. Enchant Items",
            $"5. {RefreshOption(15m)}",
            "0. Leave Merchant");

        AssertMenuSizes(5);
    }

    [DataTestMethod]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(10)]
    public void Meeting_ReturnVisit_WeaponAtOrAbovePlayerLevel_HidesEnchantOption(
        int requiredLevel)
    {
        AddWeapon(requiredLevel);

        Meet();

        AssertOptionAbsent(EnchantOption);
        AssertMenuSizes(3);
    }

    [DataTestMethod]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(10)]
    public void Meeting_ReturnVisit_ArmorAtOrAbovePlayerLevel_HidesEnchantOption(
        int requiredLevel)
    {
        AddArmor(requiredLevel);

        Meet();

        AssertOptionPresent(ReforgeOption);
        AssertOptionAbsent(EnchantOption);
        AssertMenuSizes(4);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_ConsumablesAndAboveLevelEquipment_DoNotEnableEnchant()
    {
        AddWeapon(requiredLevel: 6);

        _player.Inventory.AddItem(new Consumable
        {
            Name = "Potion",
            RequiredLevel = 1,
            Durability = 1
        });

        _player.Inventory.AddItem(new Valuable
        {
            Name = "Ruby",
            RequiredLevel = 1,
            Value = 25m
        });

        Meet();

        AssertOptionAbsent(PurifyOption);
        AssertOptionAbsent(ReforgeOption);
        AssertOptionAbsent(EnchantOption);

        AssertMenuSizes(3);
    }

    [TestMethod]
    public void Meeting_ReturnVisit_MultipleEnchantableItems_OnlyDisplaysOneEnchantOption()
    {
        AddWeapon(requiredLevel: 3);
        AddWeapon(requiredLevel: 4);
        AddArmor(requiredLevel: 4);

        Meet();

        Assert.AreEqual(1, GetMenuRows().Count(row =>
            row.EndsWith($". {EnchantOption}", StringComparison.Ordinal)));

        AssertMenuSizes(5);
    }

    #endregion

    #region Menu Ordering and Contextual Combinations

    [TestMethod]
    public void Meeting_ReturnVisit_AllServicesAvailable_UsesExpectedMenuOrder()
    {
        AddWeapon(requiredLevel: 4, cursed: true);
        AddArmor();

        Meet();

        AssertMenuOrder(
            "1. Buy Items",
            "2. Sell Items",
            "3. Purify Items",
            "4. Reforge Armor",
            "5. Enchant Items",
            $"6. {RefreshOption(15m)}",
            "0. Leave Merchant");

        AssertMenuSizes(6);
    }

    [DataTestMethod]
    [DataRow(false, false, false)]
    [DataRow(true, false, false)]
    [DataRow(false, true, false)]
    [DataRow(false, false, true)]
    [DataRow(true, true, false)]
    [DataRow(true, false, true)]
    [DataRow(false, true, true)]
    [DataRow(true, true, true)]
    public void Meeting_ReturnVisit_ContextualServiceCombinations_UseContiguousMenuNumbering(
        bool canPurify,
        bool canReforge,
        bool canEnchant)
    {
        if (canPurify || canEnchant)
        {
            AddWeapon(
                requiredLevel: canEnchant ? 4 : 5,
                cursed: canPurify);
        }

        if (canReforge)
            AddArmor();

        Meet();

        var expectedLabels = new List<string>
        {
            BuyOption,
            SellOption
        };

        if (canPurify)
            expectedLabels.Add(PurifyOption);

        if (canReforge)
            expectedLabels.Add(ReforgeOption);

        if (canEnchant)
            expectedLabels.Add(EnchantOption);

        expectedLabels.Add(RefreshOption(15m));

        var expectedRows = expectedLabels
            .Select((label, index) => $"{index + 1}. {label}")
            .ToList();

        expectedRows.Add("0. Leave Merchant");

        AssertMenuOrder(expectedRows.ToArray());

        AssertMenuSizes(expectedLabels.Count);

        // Option 0 is displayed but is not included in the maximum.
        Assert.AreEqual(expectedRows.Count - 1, _menuSizes.Single());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_MenuOptionsAreRenumberedCorrectly()
    {
        var armor = AddArmor();

        // Buy=1, Sell=2, Reforge=3, Refresh=4, Leave=0.
        QueueMenuChoices(3, 0);

        SelectItem(null);

        Meet();

        AssertMenuSizes(4, 4);

        AssertOptionPresent(ReforgeOption);
        AssertOptionAbsent(PurifyOption);
        AssertOptionAbsent(EnchantOption);

        _input.Verify(i => i.SelectItem(
            "Select armor to reforge",
            It.Is<List<Item>>(items =>
                items.Count == 1 && items.Contains(armor)),
            "reforge"), Times.Once());

        _input.Verify(i => i.SelectItem(
            It.IsAny<string>(), It.IsAny<List<Item>>(), "purify"),
            Times.Never());

        _input.Verify(i => i.SelectItem(
            It.IsAny<string>(), It.IsAny<List<Item>>(), "enchant"),
            Times.Never());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
            Times.Never());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_EnchantRenumberedWithoutPurifyOrReforge_SelectsEnchant()
    {
        var weapon = AddWeapon(requiredLevel: 4);

        // Buy=1, Sell=2, Enchant=3, Refresh=4, Leave=0.
        QueueMenuChoices(3, 0);

        SelectItem(null);

        Meet();

        AssertMenuSizes(4, 4);

        _input.Verify(i => i.SelectItem(
            "Select an item to enchant",
            It.Is<List<Item>>(items =>
                items.Count == 1 && items.Contains(weapon)),
            "enchant"), Times.Once());

        _input.Verify(i => i.SelectItem(
            It.IsAny<string>(), It.IsAny<List<Item>>(), "purify"),
            Times.Never());

        _input.Verify(i => i.SelectItem(
            It.IsAny<string>(), It.IsAny<List<Item>>(), "reforge"),
            Times.Never());
    }

    #endregion

    #region Merchant Navigation

    [TestMethod]
    public void Meeting_ReturnVisit_Leave_EndsMeeting()
    {
        QueueMenuChoices(0);

        Meet();

        Assert.IsTrue(HasMessage("A pleasure as always, Test Hero"));

        Assert.AreEqual(1, _menuSizes.Count,
            "Leaving should end the menu loop immediately.");

        _output.Verify(o => o.WriteLine(
            MenuHeading, ConsoleColor.Cyan), Times.Once());

        AssertNoTransactionInput();
    }

    [TestMethod]
    public void Meeting_ReturnVisit_Leave_DoesNotModifyInventoryGoldOrStock()
    {
        var weapon = AddWeapon(requiredLevel: 4, cursed: true);
        var armor = AddArmor();

        var originalInventory = _player.Inventory;
        var originalItems = _player.Inventory.Items.ToArray();
        var originalRefreshPrice = _floor.Merchant.StockRefreshPrice(_floor.Level);

        QueueMenuChoices(0);

        Meet();

        Assert.AreSame(originalInventory, _player.Inventory);

        CollectionAssert.AreEqual(
            originalItems, _player.Inventory.Items.ToArray());

        Assert.AreEqual(123m, _player.AvailableGold());
        Assert.AreEqual(originalRefreshPrice, _floor.Merchant.StockRefreshPrice(_floor.Level));

        Assert.IsTrue(weapon.IsCursed());
        Assert.AreEqual(4, weapon.RequiredLevel);
        Assert.AreEqual(5, weapon.AttackPower);

        Assert.AreEqual(5, armor.DefensePower);
        Assert.AreEqual(3, armor.Resistance);

        AssertNoTransactionInput();

        _itemFactory.Verify(f => f.CreateMerchantItems(
            It.IsAny<int>()), Times.Never());

        _itemFactory.Verify(f => f.TargetedStockRefresh(
            It.IsAny<Item>(), It.IsAny<int>()), Times.Never());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_AfterService_ReturnsToMenu()
    {
        // Select Buy with empty stock, then leave.
        QueueMenuChoices(1, 0);

        Meet();

        AssertMenuSizes(3, 3);

        Assert.IsTrue(HasMessage("stock is currently empty"));
        Assert.IsTrue(HasMessage("A pleasure as always"));

        _output.Verify(o => o.WriteLine(
            MenuHeading, ConsoleColor.Cyan), Times.Exactly(2));

        AssertNoTransactionInput();
    }

    [TestMethod]
    public void Meeting_ReturnVisit_EmptyBuyAndSell_ReturnToMenu()
    {
        QueueMenuChoices(1, 2, 0);

        Meet();

        AssertMenuSizes(3, 3, 3);

        Assert.IsTrue(HasMessage("stock is currently empty"));
        Assert.IsTrue(HasMessage("no items to sell"));

        Assert.AreEqual(123m, _player.AvailableGold());
        Assert.AreEqual(0, _player.Inventory.Items.Count);

        AssertNoTransactionInput();

        _output.Verify(o => o.WriteLine(
            MenuHeading, ConsoleColor.Cyan), Times.Exactly(3));
    }

    [TestMethod]
    public void Meeting_ReturnVisit_ServiceSelectionCancelled_ReturnsToMenuWithoutRenumbering()
    {
        var weapon = AddWeapon(requiredLevel: 4, cursed: true);

        QueueMenuChoices(3, 0);

        SelectItem(null);

        Meet();

        AssertMenuSizes(5, 5);

        var menus = GetDisplayedMenus();

        Assert.AreEqual(2, menus.Count);

        CollectionAssert.AreEqual(
            menus[0].ToArray(), menus[1].ToArray());

        Assert.IsTrue(weapon.IsCursed());
        Assert.AreEqual(4, weapon.RequiredLevel);
        Assert.AreEqual(123m, _player.AvailableGold());

        _output.Verify(o => o.WriteLine(
            "\nPurification cancelled.",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
            Times.Never());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_TransactionDeclined_ReturnsToUnchangedMenu()
    {
        var weapon = AddWeapon(cursed: true);

        QueueMenuChoices(3, 0);

        SelectItem(weapon);

        _input.Setup(i => i.ConfirmAction(
                $"purifying {weapon.Name} for {5m:F2} gold"))
            .Returns(false);

        Meet();

        AssertMenuSizes(4, 4);

        var menus = GetDisplayedMenus();

        Assert.AreEqual(2, menus.Count);

        CollectionAssert.AreEqual(
            menus[0].ToArray(), menus[1].ToArray());

        Assert.IsTrue(weapon.IsCursed());
        Assert.AreEqual(123m, _player.AvailableGold());

        _output.Verify(o => o.WriteLine(
            "\nTransaction cancelled.",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(i => i.ConfirmAction(
            $"purifying {weapon.Name} for {5m:F2} gold"), Times.Once());
    }

    #endregion

    #region Menu Rebuilding After Transactions

    [TestMethod]
    public void Meeting_ReturnVisit_AfterPurification_RebuildsMenuAndRemovesPurifyOption()
    {
        var weapon = AddWeapon(cursed: true);

        QueueMenuChoices(3, 0);

        SelectItem(weapon);

        Meet();

        Assert.IsFalse(weapon.IsCursed());

        AssertMenuSizes(4, 3);

        var menus = GetDisplayedMenus();

        Assert.AreEqual(2, menus.Count);

        CollectionAssert.AreEqual(new[]
        {
            "1. Buy Items",
            "2. Sell Items",
            "3. Purify Items",
            $"4. {RefreshOption(15m)}",
            "0. Leave Merchant"
        }, menus[0].ToArray());

        CollectionAssert.AreEqual(new[]
        {
            "1. Buy Items",
            "2. Sell Items",
            $"3. {RefreshOption(15m)}",
            "0. Leave Merchant"
        }, menus[1].ToArray());

        Assert.AreEqual(1, GetMenuRows().Count(row =>
            row.EndsWith($". {PurifyOption}", StringComparison.Ordinal)));

        Assert.AreEqual(118m, _player.AvailableGold());

        _output.Verify(o => o.WriteLine(
            $"\nAvailable Gold: {118m:F2}\n",
            ConsoleColor.DarkYellow), Times.Once());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_AfterPurification_RemainingCursedItemKeepsServiceAvailable()
    {
        var weapon = AddWeapon(cursed: true);
        var armor = AddArmor(cursed: true);

        QueueMenuChoices(3, 0);

        SelectItem(weapon);

        Meet();

        Assert.IsFalse(weapon.IsCursed());
        Assert.IsTrue(armor.IsCursed());

        AssertMenuSizes(5, 5);

        var menus = GetDisplayedMenus();

        CollectionAssert.AreEqual(
            menus[0].ToArray(), menus[1].ToArray());

        Assert.AreEqual(118m, _player.AvailableGold());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_AfterEnchantment_RebuildsMenuAndRemovesEnchantOption()
    {
        var weapon = AddWeapon(requiredLevel: 4);

        QueueMenuChoices(3, 0);

        SelectItem(weapon);

        Meet();

        Assert.AreEqual(5, weapon.RequiredLevel);

        AssertMenuSizes(4, 3);

        var menus = GetDisplayedMenus();

        Assert.AreEqual(2, menus.Count);

        CollectionAssert.AreEqual(new[]
        {
            "1. Buy Items",
            "2. Sell Items",
            "3. Enchant Items",
            $"4. {RefreshOption(15m)}",
            "0. Leave Merchant"
        }, menus[0].ToArray());

        CollectionAssert.AreEqual(new[]
        {
            "1. Buy Items",
            "2. Sell Items",
            $"3. {RefreshOption(15m)}",
            "0. Leave Merchant"
        }, menus[1].ToArray());

        Assert.AreEqual(113m, _player.AvailableGold());

        _output.Verify(o => o.WriteLine(
            $"\nAvailable Gold: {113m:F2}\n",
            ConsoleColor.DarkYellow), Times.Once());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_AfterEnchantment_RemainingEligibleItemKeepsServiceAvailable()
    {
        var first = AddWeapon(requiredLevel: 4);
        var second = AddWeapon(requiredLevel: 3);

        QueueMenuChoices(3, 0);

        SelectItem(first);

        Meet();

        Assert.AreEqual(5, first.RequiredLevel);
        Assert.AreEqual(3, second.RequiredLevel);

        AssertMenuSizes(4, 4);

        var menus = GetDisplayedMenus();

        CollectionAssert.AreEqual(
            menus[0].ToArray(), menus[1].ToArray());

        Assert.AreEqual(113m, _player.AvailableGold());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_AfterReforge_ServiceRemainsAvailable()
    {
        var armor = AddArmor();

        var cost = armor.GetReforgePrice();

        QueueMenuChoices(3, 0);

        SelectItem(armor);

        Meet();

        Assert.AreEqual(0, armor.DefensePower);
        Assert.AreEqual(8, armor.Resistance);

        Assert.AreEqual(123m - cost, _player.AvailableGold());

        AssertMenuSizes(4, 4);

        var menus = GetDisplayedMenus();

        CollectionAssert.AreEqual(
            menus[0].ToArray(), menus[1].ToArray());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_AfterFailedPurification_MenuRemainsUnchanged()
    {
        var weapon = AddWeapon(cursed: true);

        _player.Inventory.Gold = 0m;

        QueueMenuChoices(3, 0);

        SelectItem(weapon);

        Meet();

        Assert.IsTrue(weapon.IsCursed());
        Assert.AreEqual(0m, _player.AvailableGold());

        AssertMenuSizes(4, 4);

        var menus = GetDisplayedMenus();

        CollectionAssert.AreEqual(
            menus[0].ToArray(), menus[1].ToArray());

        Assert.IsTrue(HasMessage("Unable to purify item"));
    }

    [TestMethod]
    public void Meeting_ReturnVisit_MultipleServices_RebuildsAndDispatchesRenumberedOptions()
    {
        var weapon = AddWeapon(requiredLevel: 4, cursed: true);
        var armor = AddArmor();

        // Initial menu:
        // Buy=1, Sell=2, Purify=3, Reforge=4, Enchant=5, Refresh=6.
        //
        // After purification:
        // Buy=1, Sell=2, Reforge=3, Enchant=4, Refresh=5.
        //
        // After enchantment:
        // Buy=1, Sell=2, Reforge=3, Refresh=4.
        //
        // Finally, leave with option 0.

        QueueMenuChoices(3, 4, 0);

        _input.Setup(i => i.SelectItem(
                "Select an item to purify",
                It.IsAny<List<Item>>(),
                "purify"))
            .Returns(weapon);

        _input.Setup(i => i.SelectItem(
                "Select an item to enchant",
                It.IsAny<List<Item>>(),
                "enchant"))
            .Returns(weapon);

        Meet();

        Assert.IsFalse(weapon.IsCursed());
        Assert.AreEqual(5, weapon.RequiredLevel);
        Assert.IsTrue(weapon.AttackPower > 5);

        Assert.AreEqual(5, armor.DefensePower);
        Assert.AreEqual(3, armor.Resistance);

        AssertMenuSizes(6, 5, 4);

        var menus = GetDisplayedMenus();

        Assert.AreEqual(3, menus.Count);

        CollectionAssert.AreEqual(new[]
        {
            "1. Buy Items",
            "2. Sell Items",
            "3. Purify Items",
            "4. Reforge Armor",
            "5. Enchant Items",
            $"6. {RefreshOption(15m)}",
            "0. Leave Merchant"
        }, menus[0].ToArray());

        CollectionAssert.AreEqual(new[]
        {
            "1. Buy Items",
            "2. Sell Items",
            "3. Reforge Armor",
            "4. Enchant Items",
            $"5. {RefreshOption(15m)}",
            "0. Leave Merchant"
        }, menus[1].ToArray());

        CollectionAssert.AreEqual(new[]
        {
            "1. Buy Items",
            "2. Sell Items",
            "3. Reforge Armor",
            $"4. {RefreshOption(15m)}",
            "0. Leave Merchant"
        }, menus[2].ToArray());

        _input.Verify(i => i.SelectItem(
            "Select an item to purify",
            It.IsAny<List<Item>>(),
            "purify"), Times.Once());

        _input.Verify(i => i.SelectItem(
            "Select an item to enchant",
            It.IsAny<List<Item>>(),
            "enchant"), Times.Once());

        _input.Verify(i => i.SelectItem(
            It.IsAny<string>(), It.IsAny<List<Item>>(), "reforge"),
            Times.Never());

        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()),
            Times.Exactly(2));
    }

    #endregion

    #region Stock Refresh Menu

    [TestMethod]
    public void Meeting_ReturnVisit_AfterRefresh_DisplaysUpdatedPriceAndGold()
    {
        // Buy=1, Sell=2, Refresh=3, Leave=0.
        QueueMenuChoices(3, 0);

        Meet();

        Assert.IsTrue(HasMessage(RefreshOption(15m)));
        Assert.IsTrue(HasMessage(RefreshOption(30m)));

        Assert.AreEqual(108m, _player.AvailableGold());
        Assert.AreEqual(30m, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertMenuSizes(3, 3);

        var menus = GetDisplayedMenus();

        Assert.AreEqual(2, menus.Count);

        CollectionAssert.AreEqual(new[]
        {
            "1. Buy Items",
            "2. Sell Items",
            $"3. {RefreshOption(15m)}",
            "0. Leave Merchant"
        }, menus[0].ToArray());

        CollectionAssert.AreEqual(new[]
        {
            "1. Buy Items",
            "2. Sell Items",
            $"3. {RefreshOption(30m)}",
            "0. Leave Merchant"
        }, menus[1].ToArray());

        _output.Verify(o => o.WriteLine(
            $"\nAvailable Gold: {108m:F2}\n",
            ConsoleColor.DarkYellow), Times.Once());

        _input.Verify(i => i.ConfirmAction(
            $"refreshing merchant stock for {15m:F2} gold"),
            Times.Once());

        _itemFactory.Verify(f => f.CreateMerchantItems(
            _floor.Level), Times.Once());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_RefreshCancelled_PreservesDisplayedGoldAndPrice()
    {
        QueueMenuChoices(3, 0);

        _input.Setup(i => i.ConfirmAction(
                $"refreshing merchant stock for {15m:F2} gold"))
            .Returns(false);

        Meet();

        Assert.AreEqual(123m, _player.AvailableGold());
        Assert.AreEqual(15m, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertMenuSizes(3, 3);

        var menus = GetDisplayedMenus();

        Assert.AreEqual(2, menus.Count);

        CollectionAssert.AreEqual(
            menus[0].ToArray(), menus[1].ToArray());

        _output.Verify(o => o.WriteLine(
            $"\nAvailable Gold: {123m:F2}\n",
            ConsoleColor.DarkYellow), Times.Exactly(2));

        _output.Verify(o => o.WriteLine(
            "\nStock refresh cancelled.",
            ConsoleColor.Yellow), Times.Once());

        _input.Verify(i => i.ConfirmAction(
            $"refreshing merchant stock for {15m:F2} gold"),
            Times.Once());

        _itemFactory.Verify(f => f.CreateMerchantItems(
            It.IsAny<int>()), Times.Never());
    }

    [TestMethod]
    public void Meeting_ReturnVisit_RefreshUnaffordable_PreservesMenuAndDoesNotRequestConfirmation()
    {
        _player.Inventory.Gold = 14m;

        QueueMenuChoices(3, 0);

        Meet();

        Assert.AreEqual(14m, _player.AvailableGold());
        Assert.AreEqual(15m, _floor.Merchant.StockRefreshPrice(_floor.Level));

        AssertMenuSizes(3, 3);

        var menus = GetDisplayedMenus();

        CollectionAssert.AreEqual(
            menus[0].ToArray(), menus[1].ToArray());

        Assert.IsTrue(HasMessage("short by"));
        Assert.IsTrue(HasMessage("Unable to refresh merchant stock"));

        AssertNoTransactionInput();

        _itemFactory.Verify(f => f.CreateMerchantItems(
            It.IsAny<int>()), Times.Never());
    }

    [DataTestMethod]
    [DataRow(false, false, false)]
    [DataRow(true, false, false)]
    [DataRow(false, true, false)]
    [DataRow(false, false, true)]
    [DataRow(true, true, true)]
    public void Meeting_ReturnVisit_RefreshRemainsLastPositiveOption(
        bool canPurify,
        bool canReforge,
        bool canEnchant)
    {
        if (canPurify || canEnchant)
        {
            AddWeapon(
                requiredLevel: canEnchant ? 4 : 5,
                cursed: canPurify);
        }

        if (canReforge)
            AddArmor();

        var maximum = 3;

        if (canPurify)
            maximum++;

        if (canReforge)
            maximum++;

        if (canEnchant)
            maximum++;

        QueueMenuChoices(maximum, 0);

        Meet();

        AssertMenuSizes(maximum, maximum);

        Assert.AreEqual(108m, _player.AvailableGold());
        Assert.AreEqual(30m, _floor.Merchant.StockRefreshPrice(_floor.Level));

        _input.Verify(i => i.ConfirmAction(
            $"refreshing merchant stock for {15m:F2} gold"),
            Times.Once());

        _input.Verify(i => i.SelectItem(
            It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()),
            Times.Never());

        _itemFactory.Verify(f => f.CreateMerchantItems(
            _floor.Level), Times.Once());

        var menus = GetDisplayedMenus();

        Assert.AreEqual(
            $"{maximum}. {RefreshOption(15m)}",
            menus[0][^2]);

        Assert.AreEqual(
            $"{maximum}. {RefreshOption(30m)}",
            menus[1][^2]);

        Assert.AreEqual("0. Leave Merchant", menus[0][^1]);
        Assert.AreEqual("0. Leave Merchant", menus[1][^1]);
    }

    #endregion

    #region Exception Propagation

    [TestMethod]
    public void Meeting_ReturnVisit_MenuInputThrows_DoesNotPerformTransaction()
    {
        var weapon = AddWeapon(requiredLevel: 4, cursed: true);

        var exception = new InvalidOperationException("Merchant menu input failed.");

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true))
            .Throws(exception);

        Assert.AreSame(exception,
            Assert.ThrowsException<InvalidOperationException>(() =>
                _merchantHelper.Meeting(_floor, _player)));

        Assert.AreEqual(123m, _player.AvailableGold());
        Assert.AreEqual(15m, _floor.Merchant.StockRefreshPrice(_floor.Level));

        Assert.IsTrue(weapon.IsCursed());
        Assert.AreEqual(4, weapon.RequiredLevel);
        Assert.AreEqual(5, weapon.AttackPower);

        AssertNoTransactionInput();

        Assert.IsFalse(HasMessage("A pleasure as always"));

        _itemFactory.Verify(f => f.CreateMerchantItems(
            It.IsAny<int>()), Times.Never());
    }

    #endregion
}