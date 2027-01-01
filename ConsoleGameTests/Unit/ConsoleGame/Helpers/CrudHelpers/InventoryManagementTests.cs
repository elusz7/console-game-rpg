using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class InventoryManagementTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IPlayerDao> _playerDao = null!;
    private Mock<IInventoryDao> _inventoryDao = null!;
    private InventoryManagement _management = null!;
    private Player _player = null!;
    private Item _item = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _playerDao = new Mock<IPlayerDao>(MockBehavior.Strict);
        _inventoryDao = new Mock<IInventoryDao>(MockBehavior.Strict);
        _management = new InventoryManagement(_input.Object, _output.Object, _playerDao.Object, _inventoryDao.Object);
        _player = NewPlayer(10, 11, "Hero");
        _item = NewItem(20, "Sword");
    }

    #region Constructor Tests

    [TestMethod]
    [DataRow("inputManager")]
    [DataRow("outputManager")]
    [DataRow("playerDao")]
    [DataRow("inventoryDao")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new InventoryManagement(
            parameter == "inputManager" ? null! : _input.Object,
            parameter == "outputManager" ? null! : _output.Object,
            parameter == "playerDao" ? null! : _playerDao.Object,
            parameter == "inventoryDao" ? null! : _inventoryDao.Object));

        Assert.AreEqual(parameter, exception.ParamName);
    }

    #endregion

    #region Player Selection and Navigation

    [TestMethod]
    public void Menu_NoPlayers_DisplaysMessageWithoutPrompting()
    {
        _playerDao.Setup(d => d.GetAllPlayers()).Returns([]);

        _management.Menu();

        VerifyMessage("No players available for inventory management.");
        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);
        _input.VerifyNoOtherCalls();
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_PlayerSelectionCancelled_DoesNotRefreshOrPrompt()
    {
        SetupPlayerSelection(null);

        _management.Menu();

        VerifyMessage("Player selection cancelled. Returning to previous menu.");
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(It.IsAny<int>()), Times.Never);
        VerifyPlayerSelection();
        _input.VerifyNoOtherCalls();
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_PlayerSelected_RefreshesBeforeDisplayingMenu()
    {
        SetupPlayerSelection(_player);
        var current = NewPlayer(_player.Id, _player.Inventory.Id, "Current Hero");
        _playerDao.Setup(d => d.GetPlayerByIdNoTracking(_player.Id)).Returns(current);
        SetupChoices(0);

        _management.Menu();

        VerifyMessage("=== Current Hero's Inventory Management ===");
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Once);
        VerifyPlayerSelection();
        VerifyChoices(1);
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_ProvidedPlayer_SkipsPlayerSelection()
    {
        SetupRefresh(_player);
        SetupChoices(0);

        _management.Menu(_player);

        VerifyMessage("=== Hero's Inventory Management ===");
        _playerDao.Verify(d => d.GetAllPlayers(), Times.Never);
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Once);
        VerifyChoices(1);
        _input.VerifyNoOtherCalls();
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_PlayerNoLongerExists_ReturnsWithoutDisplayingOptions()
    {
        _playerDao.Setup(d => d.GetPlayerByIdNoTracking(_player.Id)).Returns((Player?)null);

        _management.Menu(_player);

        VerifyMessage("Player is no longer available.");
        _input.VerifyNoOtherCalls();
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Once);
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_MultipleInvocations_DoesNotReusePreviousPlayer()
    {
        var second = NewPlayer(30, 31, "Second Hero");
        SetupRefresh(_player);
        SetupRefresh(second);
        SetupChoices(0, 0);

        _management.Menu(_player);
        _management.Menu(second);

        VerifyMessage("=== Hero's Inventory Management ===");
        VerifyMessage("=== Second Hero's Inventory Management ===");
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Once);
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(second.Id), Times.Once);
        VerifyChoices(2);
        VerifyNoWrites();
    }

    #endregion

    #region Item Addition

    [TestMethod]
    public void Menu_AddItem_NoAvailableItems_DoesNotPromptOrWrite()
    {
        SetupRefresh(_player);
        SetupChoices(1, 0);
        _inventoryDao.Setup(d => d.GetAvailableItems(_player)).Returns([]);

        _management.Menu(_player);

        _inventoryDao.Verify(d => d.GetAvailableItems(_player), Times.Once);
        VerifyNoItemSelection();
        VerifyNoConfirmation();
        VerifyNoWrites();
        VerifyChoices(2);
    }

    [TestMethod]
    public void Menu_AddItem_SelectionCancelled_DoesNotWrite()
    {
        SetupAddition(null);
        SetupChoices(1, 0);

        _management.Menu(_player);

        VerifyItemSelection(AddPrompt, _item);
        VerifyNoConfirmation();
        VerifyNoWrites();
        AssertUnowned(_item);
        Assert.AreEqual(0, _player.Inventory.Items.Count);
    }

    [TestMethod]
    public void Menu_AddItem_ConfirmationDeclined_DoesNotMutateOwnership()
    {
        SetupAddition(_item);
        SetupChoices(1, 0);
        Confirm(AddConfirmation(_player, _item), false);

        _management.Menu(_player);

        _input.Verify(i => i.ConfirmAction(AddConfirmation(_player, _item)), Times.Once);
        VerifyNoWrites();
        AssertUnowned(_item);
        Assert.AreEqual(0, _player.Inventory.Items.Count);
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Once);
    }

    [TestMethod]
    public void Menu_AddItem_Confirmed_UsesExplicitOwnershipOperation()
    {
        SetupAddition(_item);
        SetupChoices(1, 0);
        Confirm(AddConfirmation(_player, _item), true);

        _inventoryDao.Setup(d => d.AddItemToInventory(_player.Id, _item.Id)).Callback(() =>
        {
            AssertUnowned(_item);
            Assert.AreEqual(0, _player.Inventory.Items.Count,
                "The menu must not mutate ownership before the DAO call.");
        });

        _management.Menu(_player);

        _inventoryDao.Verify(d => d.AddItemToInventory(_player.Id, _item.Id), Times.Once);
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Exactly(2));
        _inventoryDao.Verify(d => d.RemoveItemFromInventory(It.IsAny<int>(), It.IsAny<int>()), Times.Never);

        VerifyNoLegacyWrite();
        AssertUnowned(_item);

        Assert.AreEqual(0, _player.Inventory.Items.Count,
            "The mocked DAO did not mutate the entity, so the menu must not do so either.");
    }

    [TestMethod]
    public void Menu_AddItem_RefreshesPlayerBeforeNextOperation()
    {
        var refreshed = NewPlayer(_player.Id, _player.Inventory.Id, _player.Name);
        var added = NewItem(_item.Id, _item.Name);
        refreshed.Inventory.AddItem(added);

        _playerDao.SetupSequence(d => d.GetPlayerByIdNoTracking(_player.Id))
            .Returns(_player)
            .Returns(refreshed);

        SetupChoices(1, 1, 0);

        _inventoryDao.Setup(d => d.GetAvailableItems(_player)).Returns([_item]);
        _inventoryDao.Setup(d => d.GetAvailableItems(refreshed)).Returns([]);

        SetupItemSelection(AddPrompt, _item);
        Confirm(AddConfirmation(_player, _item), true);

        _inventoryDao.Setup(d => d.AddItemToInventory(_player.Id, _item.Id));

        _management.Menu(_player);

        _inventoryDao.Verify(d => d.GetAvailableItems(_player), Times.Once);
        _inventoryDao.Verify(d => d.GetAvailableItems(refreshed), Times.Once);
        _inventoryDao.Verify(d => d.AddItemToInventory(_player.Id, _item.Id), Times.Once);
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Exactly(2));

        VerifyChoices(3);
        VerifyNoLegacyWrite();
    }

    #endregion

    #region Item Removal

    [TestMethod]
    public void Menu_RemoveItem_EmptyInventory_DoesNotPromptOrWrite()
    {
        SetupRefresh(_player);
        SetupChoices(2, 0);

        _management.Menu(_player);

        VerifyNoItemSelection();
        VerifyNoConfirmation();
        VerifyNoWrites();
        VerifyChoices(2);
    }

    [TestMethod]
    public void Menu_RemoveItem_SelectionCancelled_PreservesOwnership()
    {
        SetupRemoval(null);
        SetupChoices(2, 0);

        _management.Menu(_player);

        VerifyItemSelection(RemovePrompt, _item);
        VerifyNoConfirmation();
        VerifyNoWrites();
        AssertOwned(_player, _item);
    }

    [TestMethod]
    public void Menu_RemoveItem_ConfirmationDeclined_PreservesOwnership()
    {
        SetupRemoval(_item);
        SetupChoices(2, 0);
        Confirm(RemoveConfirmation(_player, _item), false);

        _management.Menu(_player);

        _input.Verify(i => i.ConfirmAction(RemoveConfirmation(_player, _item)), Times.Once);

        VerifyNoWrites();
        AssertOwned(_player, _item);

        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Once);
    }

    [TestMethod]
    public void Menu_RemoveItem_Confirmed_UsesExplicitOwnershipOperation()
    {
        SetupRemoval(_item);
        SetupChoices(2, 0);
        Confirm(RemoveConfirmation(_player, _item), true);

        _inventoryDao.Setup(d => d.RemoveItemFromInventory(_player.Id, _item.Id))
            .Callback(() => AssertOwned(_player, _item));

        _management.Menu(_player);

        _inventoryDao.Verify(d => d.RemoveItemFromInventory(_player.Id, _item.Id), Times.Once);
        _inventoryDao.Verify(d => d.AddItemToInventory(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Exactly(2));

        VerifyNoLegacyWrite();
        AssertOwned(_player, _item);
    }

    [TestMethod]
    public void Menu_RemoveItem_RefreshesInventoryBeforeNextRemoval()
    {
        _player.Inventory.AddItem(_item);
        var refreshed = NewPlayer(_player.Id, _player.Inventory.Id, _player.Name);

        _playerDao.SetupSequence(d => d.GetPlayerByIdNoTracking(_player.Id))
            .Returns(_player)
            .Returns(refreshed);

        SetupChoices(2, 2, 0);
        SetupItemSelection(RemovePrompt, _item);
        Confirm(RemoveConfirmation(_player, _item), true);

        _inventoryDao.Setup(d => d.RemoveItemFromInventory(_player.Id, _item.Id));

        _management.Menu(_player);

        VerifyItemSelection(RemovePrompt, _item);

        _inventoryDao.Verify(d => d.RemoveItemFromInventory(_player.Id, _item.Id), Times.Once);
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Exactly(2));

        VerifyChoices(3);
        VerifyNoLegacyWrite();
    }

    #endregion

    #region Failures and Refresh Behavior

    [TestMethod]
    [DataRow(1, false)]
    [DataRow(1, true)]
    [DataRow(2, false)]
    [DataRow(2, true)]
    public void Menu_ExpectedOwnershipFailure_DisplaysErrorAndRefreshes(int choice, bool invalidOperation)
    {
        var expected = invalidOperation
            ? (Exception)new InvalidOperationException("Injected ownership failure")
            : new InventoryException("Injected ownership failure");

        if (choice == 1)
        {
            SetupAddition(_item);
            Confirm(AddConfirmation(_player, _item), true);

            _inventoryDao.Setup(d => d.AddItemToInventory(_player.Id, _item.Id))
                .Throws(expected);
        }
        else
        {
            SetupRemoval(_item);
            Confirm(RemoveConfirmation(_player, _item), true);

            _inventoryDao.Setup(d => d.RemoveItemFromInventory(_player.Id, _item.Id))
                .Throws(expected);
        }

        SetupChoices(choice, 0);

        _management.Menu(_player);

        VerifyMessage("Injected ownership failure");

        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Exactly(2));

        VerifyChoices(2);
        VerifyNoLegacyWrite();

        if (choice == 1)
        {
            _inventoryDao.Verify(d => d.AddItemToInventory(_player.Id, _item.Id), Times.Once);

            AssertUnowned(_item);
            Assert.AreEqual(0, _player.Inventory.Items.Count);
        }
        else
        {
            _inventoryDao.Verify(d => d.RemoveItemFromInventory(_player.Id, _item.Id), Times.Once);

            AssertOwned(_player, _item);
        }
    }

    [TestMethod]
    public void Menu_ExpectedAddFailure_UsesRefreshedPlayerOnRetry()
    {
        var refreshed = NewPlayer(_player.Id, _player.Inventory.Id, _player.Name);

        _playerDao.SetupSequence(d => d.GetPlayerByIdNoTracking(_player.Id))
            .Returns(_player)
            .Returns(refreshed);

        SetupChoices(1, 1, 0);

        _inventoryDao.Setup(d => d.GetAvailableItems(_player)).Returns([_item]);
        _inventoryDao.Setup(d => d.GetAvailableItems(refreshed)).Returns([]);

        SetupItemSelection(AddPrompt, _item);
        Confirm(AddConfirmation(_player, _item), true);

        _inventoryDao.Setup(d => d.AddItemToInventory(_player.Id, _item.Id))
            .Throws(new InventoryException("Item no longer available"));

        _management.Menu(_player);

        VerifyMessage("Item no longer available");

        _inventoryDao.Verify(d => d.GetAvailableItems(refreshed), Times.Once);
        _inventoryDao.Verify(d => d.AddItemToInventory(_player.Id, _item.Id), Times.Once);
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Exactly(2));

        VerifyNoLegacyWrite();
    }

    [TestMethod]
    public void Menu_PlayerDisappearsAfterWrite_ReturnsSafely()
    {
        _playerDao.SetupSequence(d => d.GetPlayerByIdNoTracking(_player.Id))
            .Returns(_player)
            .Returns((Player?)null);

        SetupChoices(1);

        _inventoryDao.Setup(d => d.GetAvailableItems(_player)).Returns([_item]);

        SetupItemSelection(AddPrompt, _item);
        Confirm(AddConfirmation(_player, _item), true);

        _inventoryDao.Setup(d => d.AddItemToInventory(_player.Id, _item.Id));

        _management.Menu(_player);

        VerifyMessage("Player is no longer available.");

        _inventoryDao.Verify(d => d.AddItemToInventory(_player.Id, _item.Id), Times.Once);
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Exactly(2));

        VerifyChoices(1);
        VerifyNoLegacyWrite();
    }

    [TestMethod]
    public void Menu_UnexpectedOwnershipFailure_PropagatesException()
    {
        SetupAddition(_item);
        SetupChoices(1);
        Confirm(AddConfirmation(_player, _item), true);

        var expected = new ApplicationException("Unexpected persistence failure");

        _inventoryDao.Setup(d => d.AddItemToInventory(_player.Id, _item.Id))
            .Throws(expected);

        var actual = Assert.ThrowsException<ApplicationException>(() => _management.Menu(_player));

        Assert.AreSame(expected, actual);
        AssertUnowned(_item);
        VerifyNoLegacyWrite();
    }

    #endregion

    #region Capacity Presentation and Stale Selections

    [TestMethod]
    public void Menu_DisplaysEquipmentAndSeparateConsumableCapacity()
    {
        _player.Inventory.AddItem(_item);

        var potion = new Consumable
        {
            Id = 30,
            Name = "Potion",
            ConsumableType = ConsumableType.Health,
            Weight = 100M
        };

        _player.Inventory.AddItem(potion);

        SetupRefresh(_player);
        SetupChoices(0);

        _management.Menu(_player);

        VerifyMessage("Equipment weight: 1 / 10");
        VerifyMessage("Health: 1/3");
        VerifyMessage("Resource: 0/3");
        VerifyMessage("Durability: 0/3");
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_ProvidedUnsavedPlayer_DoesNotQueryOrWrite()
    {
        _player.Id = 0;

        _management.Menu(_player);

        VerifyMessage("Inventory management requires a persisted player.");
        _playerDao.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_RefreshReturnsDifferentPlayer_RejectsSnapshot()
    {
        _playerDao.Setup(d => d.GetPlayerByIdNoTracking(_player.Id))
            .Returns(NewPlayer(99, 100, "Wrong Hero"));

        _management.Menu(_player);

        VerifyMessage("Player is no longer available.");
        _input.VerifyNoOtherCalls();
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_RefreshThrowsExpectedException_ReturnsSafely()
    {
        _playerDao.Setup(d => d.GetPlayerByIdNoTracking(_player.Id))
            .Throws(new InventoryException("Inventory missing"));

        _management.Menu(_player);

        VerifyMessage("Inventory could not be loaded: Inventory missing");
        _input.VerifyNoOtherCalls();
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_AddItem_SelectionOutsideAvailableItems_RejectsWithoutConfirmation()
    {
        SetupAddition(NewItem(999, "Unavailable Sword"));
        SetupChoices(1, 0);

        _management.Menu(_player);

        VerifyMessage("The selected item is not available to add.");
        VerifyNoConfirmation();
        VerifyNoWrites();

        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Exactly(2));
    }

    [TestMethod]
    public void Menu_AddItem_CoreCandidateFromDao_RejectsWithoutConfirmation()
    {
        _item.IsCore = true;

        SetupAddition(_item);
        SetupChoices(1, 0);

        _management.Menu(_player);

        VerifyMessage("The selected item is not available to add.");
        VerifyNoConfirmation();
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_RemoveItem_SelectionOutsideInventory_RejectsWithoutConfirmation()
    {
        SetupRemoval(NewItem(999, "Unavailable Sword"));
        SetupChoices(2, 0);

        _management.Menu(_player);

        VerifyMessage("The selected item is not in this inventory.");
        VerifyNoConfirmation();
        VerifyNoWrites();
        AssertOwned(_player, _item);
    }

    [TestMethod]
    public void Menu_AddItem_AvailabilityQueryFails_RefreshesAndDoesNotWrite()
    {
        SetupRefresh(_player);
        SetupChoices(1, 0);

        _inventoryDao.Setup(d => d.GetAvailableItems(_player))
            .Throws(new InventoryException("Inventory no longer available"));

        _management.Menu(_player);

        VerifyMessage("Available items could not be loaded: Inventory no longer available");

        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(_player.Id), Times.Exactly(2));

        VerifyNoItemSelection();
        VerifyNoConfirmation();
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_AddItem_ConsumablePreview_UsesPerTypeLimit()
    {
        var potion = new Consumable
        {
            Id = 30,
            Name = "Potion",
            ConsumableType = ConsumableType.Health,
            Weight = 100M
        };

        SetupRefresh(_player);
        SetupChoices(1, 0);

        _inventoryDao.Setup(d => d.GetAvailableItems(_player)).Returns([potion]);

        SetupItemSelection(AddPrompt, potion);
        Confirm(AddConfirmation(_player, potion), false);

        _management.Menu(_player);

        VerifyMessage("Projected Health consumables: 1/3");
        VerifyMessage("Consumables do not count toward equipment weight.");
        VerifyNoWrites();
    }

    [TestMethod]
    public void Menu_RemoveItem_EquippedRunedItem_WarnsBeforeConfirmationAndDoesNotMutate()
    {
        var weapon = (Weapon)_item;

        SetupRemoval(weapon);
        SetupChoices(2, 0);

        weapon.Equip();

        var attachment = new EquippedRune
        {
            InventoryRune = new InventoryRune
            {
                Rune = new WeaponRune(),
                Quantity = 1,
                Tier = 1
            },
            Tier = 1
        };

        weapon.EquipRune(attachment);

        Confirm(RemoveConfirmation(_player, weapon), false);

        _management.Menu(_player);

        VerifyMessage("The item will be released, not sold or deleted. Gold is unchanged.");
        VerifyMessage("This equipment will be unequipped.");
        VerifyMessage("Warning: Removing this item will destroy its attached rune copy.");

        VerifyNoWrites();

        Assert.IsTrue(weapon.IsEquipped());
        Assert.AreSame(attachment, weapon.EquippedRune);
        AssertOwned(_player, weapon);
    }

    #endregion

    #region Helpers

    private const string PlayerPrompt = "Select a player to manage their inventory";
    private const string AddPrompt = "Select an item to add to inventory";
    private const string RemovePrompt = "Select an item to remove from inventory";

    private static string AddConfirmation(Player player, Item item) =>
        $"adding [{item.Name}] (ID: {item.Id}) to [{player.Name}]";

    private static string RemoveConfirmation(Player player, Item item) =>
        $"removing [{item.Name}] (ID: {item.Id}) from [{player.Name}]";

    private static Player NewPlayer(int id, int inventoryId, string name)
    {
        var player = CreatePlayer(name, CreateArchetype("Warrior", ArchetypeType.Martial), CreateInventory(100));

        player.Id = id;
        player.MaxHealth = 100;
        player.Inventory.Id = inventoryId;
        player.Inventory.PlayerId = id;
        player.Inventory.Player = player;

        return player;
    }

    private static Item NewItem(int id, string name)
    {
        var item = CreateItem(name, 1, 10, TestItemType.Weapon);

        item.Id = id;
        item.Weight = 1M;

        return item;
    }

    private void SetupChoices(params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(2, true));

        foreach (var choice in choices)
            sequence.Returns(choice);

        sequence.Throws(new InvalidOperationException("Unexpected additional inventory menu input."));
    }

    private void SetupRefresh(Player player) =>
        _playerDao.Setup(d => d.GetPlayerByIdNoTracking(player.Id)).Returns(player);

    private void SetupPlayerSelection(Player? selected)
    {
        _playerDao.Setup(d => d.GetAllPlayers()).Returns([_player]);

        _input.Setup(i => i.Selector(
            It.IsAny<List<Player>>(),
            It.IsAny<Func<Player, string>>(),
            PlayerPrompt,
            It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns(selected);
    }

    private void SetupItemSelection(string prompt, Item? selected) =>
        _input.Setup(i => i.Selector(
            It.IsAny<List<Item>>(),
            It.IsAny<Func<Item, string>>(),
            prompt,
            It.IsAny<Func<Item, ConsoleColor>?>()))
            .Returns(selected);

    private void SetupAddition(Item? selected)
    {
        SetupRefresh(_player);

        _inventoryDao.Setup(d => d.GetAvailableItems(_player)).Returns([_item]);

        SetupItemSelection(AddPrompt, selected);
    }

    private void SetupRemoval(Item? selected)
    {
        _player.Inventory.AddItem(_item);

        SetupRefresh(_player);
        SetupItemSelection(RemovePrompt, selected);
    }

    private void Confirm(string prompt, bool confirmed) =>
        _input.Setup(i => i.ConfirmAction(prompt)).Returns(confirmed);

    private void VerifyPlayerSelection() =>
        _input.Verify(i => i.Selector(
            It.IsAny<List<Player>>(),
            It.IsAny<Func<Player, string>>(),
            PlayerPrompt,
            It.IsAny<Func<Player, ConsoleColor>?>()), Times.Once);

    private void VerifyItemSelection(string prompt, Item expected) =>
        _input.Verify(i => i.Selector(
            It.Is<List<Item>>(items => items.Count == 1 && items[0] == expected),
            It.IsAny<Func<Item, string>>(),
            prompt,
            It.IsAny<Func<Item, ConsoleColor>?>()), Times.Once);

    private void VerifyNoItemSelection() =>
        _input.Verify(i => i.Selector(
            It.IsAny<List<Item>>(),
            It.IsAny<Func<Item, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Item, ConsoleColor>?>()), Times.Never);

    private void VerifyNoConfirmation() =>
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);

    private void VerifyChoices(int count) =>
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Exactly(count));

    private void VerifyMessage(string expected) =>
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains(expected)),
            It.IsAny<ConsoleColor>()), Times.AtLeastOnce);

    private void VerifyNoLegacyWrite()
    {
        _inventoryDao.Verify(d => d.UpdateInventory(It.IsAny<Inventory>()), Times.Never);
        _playerDao.Verify(d => d.UpdatePlayer(It.IsAny<Player>()), Times.Never);
        _playerDao.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never);
    }

    private void VerifyNoWrites()
    {
        VerifyNoLegacyWrite();

        _inventoryDao.Verify(d => d.AddItemToInventory(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
        _inventoryDao.Verify(d => d.RemoveItemFromInventory(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
    }

    private static void AssertUnowned(Item item)
    {
        Assert.IsNull(item.InventoryId);
        Assert.IsNull(item.Inventory);
    }

    private static void AssertOwned(Player player, Item item)
    {
        Assert.AreEqual(player.Inventory.Id, item.InventoryId);
        Assert.AreSame(player.Inventory, item.Inventory);
        Assert.IsTrue(player.Inventory.Items.Contains(item));
    }

    #endregion
}