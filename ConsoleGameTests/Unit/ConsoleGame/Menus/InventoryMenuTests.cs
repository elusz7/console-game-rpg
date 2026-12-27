using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Helpers.DisplayHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Menus;

[TestClass]
public class InventoryMenuTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IItemDao> _itemDao = null!;
    private Mock<IPlayerDao> _playerDao = null!;
    private Mock<IInventoryDao> _inventoryDao = null!;

    private ItemManagement _itemManagement = null!;
    private InventoryManagement _inventoryManagement = null!;
    private InventoryMenu _menu = null!;

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _itemDao = new Mock<IItemDao>(MockBehavior.Strict);
        _playerDao = new Mock<IPlayerDao>(MockBehavior.Strict);
        _inventoryDao = new Mock<IInventoryDao>(MockBehavior.Strict);

        _itemManagement = new ItemManagement(_input.Object, _output.Object, _itemDao.Object);
        _inventoryManagement = new InventoryManagement(_input.Object, _output.Object, _playerDao.Object, _inventoryDao.Object);

        _menu = new InventoryMenu(_input.Object, _output.Object, _itemManagement, _inventoryManagement, _itemDao.Object);
    }

    #region Constructor Tests

    [TestMethod]
    public void Constructor_NullInputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new InventoryMenu(null!, _output.Object, _itemManagement, _inventoryManagement, _itemDao.Object));

        Assert.AreEqual("inputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new InventoryMenu(_input.Object, null!, _itemManagement, _inventoryManagement, _itemDao.Object));

        Assert.AreEqual("outputManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullItemManagement_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new InventoryMenu(_input.Object, _output.Object, null!, _inventoryManagement, _itemDao.Object));

        Assert.AreEqual("itemManagement", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullInventoryManagement_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new InventoryMenu(_input.Object, _output.Object, _itemManagement, null!, _itemDao.Object));

        Assert.AreEqual("inventoryManagement", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullItemDao_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new InventoryMenu(_input.Object, _output.Object, _itemManagement, _inventoryManagement, null!));

        Assert.AreEqual("itemDao", exception.ParamName);
    }

    #endregion

    #region Menu Navigation Tests
    
    [TestMethod]
    public void InventoryMainMenu_CreateItem_TypeSelectionCancelled_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(3, 0);

        _input.Setup(i => i.GetOptionalEnumChoice<ItemType>("Select item type to create"))
            .Returns((ItemType?)null);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("Item creation cancelled. No item was created.");

        _input.Verify(i => i.GetOptionalEnumChoice<ItemType>("Select item type to create"), Times.Once);

        _itemDao.Verify(d => d.AddItem(It.IsAny<Item>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }
    
    [TestMethod]
    public void InventoryMainMenu_CreateItem_CreationMethodCancelled_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(3, 0);

        _input.Setup(i => i.GetOptionalEnumChoice<ItemType>("Select item type to create"))
            .Returns(ItemType.Weapon);

        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(0);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("Item creation cancelled. No item was created.");

        _input.Verify(i => i.GetOptionalEnumChoice<ItemType>("Select item type to create"), Times.Once);

        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);

        _itemDao.Verify(d => d.AddItem(It.IsAny<Item>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }
    
    [TestMethod]
    public void InventoryMainMenu_EditItem_NoItems_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(4, 0);

        _itemDao.Setup(d => d.GetAllNonCoreItems()).Returns([]);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("No items available to edit.");

        _itemDao.Verify(d => d.GetAllNonCoreItems(), Times.Once);
        _itemDao.Verify(d => d.UpdateItem(It.IsAny<Item>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }
    
    [TestMethod]
    public void InventoryMainMenu_EditItem_SelectionCancelled_ReturnsToParentMenu()
    {
        // Arrange
        var items = CreateItems();

        SetupChoices(4, 0);

        _itemDao.Setup(d => d.GetAllNonCoreItems()).Returns(items);

        _input.Setup(i => i.Selector(
                items,
                It.IsAny<Func<Item, string>>(),
                "Select item to edit",
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Returns((Item?)null);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("Item selection cancelled.");

        _itemDao.Verify(d => d.GetAllNonCoreItems(), Times.Once);
        _itemDao.Verify(d => d.UpdateItem(It.IsAny<Item>()), Times.Never);

        _input.Verify(i => i.Selector(
            items,
            It.IsAny<Func<Item, string>>(),
            "Select item to edit",
            It.IsAny<Func<Item, ConsoleColor>?>()), Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }
    
    [TestMethod]
    public void InventoryMainMenu_DeleteItem_NoItems_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(5, 0);

        _itemDao.Setup(d => d.GetAllNonCoreItems()).Returns([]);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("No items available to delete.");

        _itemDao.Verify(d => d.GetAllNonCoreItems(), Times.Once);
        _itemDao.Verify(d => d.DeleteItem(It.IsAny<Item>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }
    
    [TestMethod]
    public void InventoryMainMenu_DeleteItem_SelectionCancelled_ReturnsToParentMenu()
    {
        // Arrange
        var items = CreateItems();

        SetupChoices(5, 0);

        _itemDao.Setup(d => d.GetAllNonCoreItems()).Returns(items);

        _input.Setup(i => i.Selector(
                items,
                It.IsAny<Func<Item, string>>(),
                "Select item to delete",
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Returns((Item?)null);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("Item selection cancelled.");

        _itemDao.Verify(d => d.GetAllNonCoreItems(), Times.Once);
        _itemDao.Verify(d => d.DeleteItem(It.IsAny<Item>()), Times.Never);

        _input.Verify(i => i.Selector(
            items,
            It.IsAny<Func<Item, string>>(),
            "Select item to delete",
            It.IsAny<Func<Item, ConsoleColor>?>()), Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }
    
    [TestMethod]
    public void InventoryMainMenu_MultipleManagementActions_ReturnToParentMenu()
    {
        // Arrange
        SetupChoices(3, 4, 5, 6, 0);

        _input.Setup(i => i.GetOptionalEnumChoice<ItemType>("Select item type to create"))
            .Returns((ItemType?)null);

        _itemDao.Setup(d => d.GetAllNonCoreItems()).Returns([]);
        _playerDao.Setup(d => d.GetAllPlayers()).Returns([]);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("Item creation cancelled. No item was created.");
        VerifyMessage("No items available to edit.");
        VerifyMessage("No items available to delete.");
        VerifyMessage("No players available for inventory management.");

        _input.Verify(i => i.GetOptionalEnumChoice<ItemType>("Select item type to create"), Times.Once);

        _itemDao.Verify(d => d.GetAllNonCoreItems(), Times.Exactly(2));
        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);

        VerifyChoices(5);
        VerifyMenuHeading(5);

        VerifyNoUnexpectedCalls();
    }
    
    [TestMethod]
    public void InventoryMainMenu_DoesNotDisplayRemovedItemManagementSubmenu()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains("Manage Items")),
            It.IsAny<ConsoleColor>()), Times.Never);

        _input.Verify(i => i.ReadMenuKey(It.IsAny<int>()), Times.Never);

        VerifyChoices(1);
        VerifyMenuHeading(1);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_Back_ReturnsImmediately()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyChoices(1);
        VerifyMenuHeading(1);

        _output.Verify(o => o.Clear(), Times.Exactly(2));

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_DisplaysAvailableOptions()
    {
        // Arrange
        SetupChoices(0);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("1. Browse Items");
        VerifyMessage("2. Search by Name");
        VerifyMessage("3. Create Item");
        VerifyMessage("4. Edit Item");
        VerifyMessage("5. Delete Item");
        VerifyMessage("6. Manage Player Inventory");
        VerifyMessage("0. Back");

        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_ManagePlayerInventory_NoPlayers_ReturnsToParentMenu()
    {
        // Arrange
        SetupChoices(6, 0);

        _playerDao.Setup(d => d.GetAllPlayers()).Returns([]);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("No players available for inventory management.");

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_ManagePlayerInventory_SelectionCancelled_ReturnsToParentMenu()
    {
        // Arrange
        var players = new List<Player>
        {
            CreatePlayer(1, "Test Player")
        };

        SetupChoices(6, 0);

        _playerDao.Setup(d => d.GetAllPlayers()).Returns(players);

        _input.Setup(i => i.Selector(
                players,
                It.IsAny<Func<Player, string>>(),
                "Select a player to manage their inventory",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((Player?)null);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("Player selection cancelled. Returning to previous menu.");

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);

        _input.Verify(i => i.Selector(
            players,
            It.IsAny<Func<Player, string>>(),
            "Select a player to manage their inventory",
            It.IsAny<Func<Player, ConsoleColor>?>()), Times.Once);

        _playerDao.Verify(d => d.GetPlayerById(It.IsAny<int>()), Times.Never);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_ManagePlayerInventory_SelectedPlayer_ReturnsToParentMenu()
    {
        // Arrange
        var player = CreatePlayer(1, "Test Player");
        player.Inventory.Id = 101;

        var players = new List<Player> { player };

        SetupChoices(6, 0);

        _playerDao.Setup(d => d.GetAllPlayers()).Returns(players);
        _playerDao.Setup(d => d.GetPlayerByIdNoTracking(player.Id)).Returns(player);

        _input.Setup(i => i.Selector(
                players,
                It.IsAny<Func<Player, string>>(),
                "Select a player to manage their inventory",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns(player);

        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(0);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("=== Test Player's Inventory Management ===");

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);
        _playerDao.Verify(d => d.GetPlayerByIdNoTracking(player.Id), Times.Once);
        _playerDao.Verify(d => d.GetPlayerById(It.IsAny<int>()), Times.Never);

        _input.Verify(i => i.Selector(
            players,
            It.IsAny<Func<Player, string>>(),
            "Select a player to manage their inventory",
            It.IsAny<Func<Player, ConsoleColor>?>()), Times.Once);

        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);

        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Browsing Tests

    [TestMethod]
    public void InventoryMainMenu_BrowseEmptyCollection_DisplaysMessage()
    {
        // Arrange
        SetupChoices(1, 0);

        _itemDao.Setup(d => d.GetAllItems()).Returns([]);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("=== All Items ===");

        _output.Verify(o => o.WriteLine("No items found.", ConsoleColor.Yellow), Times.Once);

        _itemDao.Verify(d => d.GetAllItems(), Times.Once);

        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_BrowseExistingItems_DisplaysCollection()
    {
        // Arrange
        var items = CreateItems();

        SetupChoices(1, 0);
        SetupViewer(items);

        _itemDao.Setup(d => d.GetAllItems()).Returns(items);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("=== All Items ===");
        VerifyMessage($"Items found: {items.Count}");

        _itemDao.Verify(d => d.GetAllItems(), Times.Once);

        VerifyViewer(items);
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_BrowseExistingItems_UsesExpectedFormatting()
    {
        // Arrange
        var items = CreateItems();

        SetupChoices(1, 0);

        _itemDao.Setup(d => d.GetAllItems()).Returns(items);

        Func<Item, string>? displayFormatter = null;
        Func<Item, ConsoleColor>? colorFormatter = null;

        _input.Setup(i => i.Viewer(
                items,
                It.IsAny<Func<Item, string>>(),
                "",
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Callback<List<Item>, Func<Item, string>, string, Func<Item, ConsoleColor>?>(
                (_, formatter, _, color) =>
                {
                    displayFormatter = formatter;
                    colorFormatter = color;
                })
            .Returns((Item?)null);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        Assert.IsNotNull(displayFormatter);
        Assert.IsNotNull(colorFormatter);

        Assert.AreEqual(
            (Func<Item, string>)ColorfulToStringHelper.ItemToString,
            displayFormatter);

        Assert.AreEqual(
            (Func<Item, ConsoleColor>)ColorfulToStringHelper.GetItemColor,
            colorFormatter);

        _itemDao.Verify(d => d.GetAllItems(), Times.Once);

        VerifyViewer(items);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_BrowseMultipleTimes_RetrievesCurrentCollection()
    {
        // Arrange
        var firstCollection = new List<Item>
        {
            new Weapon { Id = 1, Name = "Iron Sword" }
        };

        var secondCollection = new List<Item>
        {
            new Weapon { Id = 1, Name = "Iron Sword" },
            new Armor { Id = 2, Name = "Iron Helmet" }
        };

        SetupChoices(1, 1, 0);

        SetupViewer(firstCollection);
        SetupViewer(secondCollection);

        _itemDao.SetupSequence(d => d.GetAllItems())
            .Returns(firstCollection)
            .Returns(secondCollection)
            .Throws(new InvalidOperationException("Unexpected additional DAO query."));

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("Items found: 1");
        VerifyMessage("Items found: 2");

        _itemDao.Verify(d => d.GetAllItems(), Times.Exactly(2));

        VerifyViewer(firstCollection);
        VerifyViewer(secondCollection);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_BrowseExistingItems_DoesNotClearResultsBeforeNextMenu()
    {
        // Arrange
        var items = CreateItems();
        var operations = new List<string>();
        var choices = new Queue<int>([1, 0]);

        _itemDao.Setup(d => d.GetAllItems()).Returns(items);

        _output.Setup(o => o.Clear())
            .Callback(() => operations.Add("Clear"));

        _input.Setup(i => i.ReadMenuChoice(6, true))
            .Returns(() =>
            {
                operations.Add("ReadMenuChoice");

                if (choices.Count == 0)
                    throw new InvalidOperationException("Unexpected additional menu input.");

                return choices.Dequeue();
            });

        _input.Setup(i => i.Viewer(
                items,
                It.IsAny<Func<Item, string>>(),
                "",
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Callback(() => operations.Add("Viewer"))
            .Returns((Item?)null);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        CollectionAssert.AreEqual(
            new[]
            {
                "Clear",
                "ReadMenuChoice",
                "Viewer",
                "ReadMenuChoice",
                "Clear"
            },
            operations.ToArray(),
            "Browsing results should not be cleared before the next menu selection.");

        _itemDao.Verify(d => d.GetAllItems(), Times.Once);

        VerifyViewer(items);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Search Tests

    [TestMethod]
    public void InventoryMainMenu_SearchMatchingName_DisplaysResults()
    {
        // Arrange
        var items = new List<Item>
        {
            new Weapon { Id = 1, Name = "Iron Sword" },
            new Weapon { Id = 2, Name = "Steel Sword" }
        };

        SetupChoices(2, 0);
        SetupSearch("Sword");
        SetupViewer(items);

        _itemDao.Setup(d => d.GetItemsByName("Sword")).Returns(items);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("=== Items Matching [Sword] ===");
        VerifyMessage("Items found: 2");

        _itemDao.Verify(d => d.GetItemsByName("Sword"), Times.Once);

        VerifySearch();
        VerifyViewer(items);
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_SearchNoMatches_DisplaysMessage()
    {
        // Arrange
        SetupChoices(2, 0);
        SetupSearch("Missing");

        _itemDao.Setup(d => d.GetItemsByName("Missing")).Returns([]);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("=== Items Matching [Missing] ===");

        _output.Verify(o => o.WriteLine("No items found.", ConsoleColor.Yellow), Times.Once);

        _itemDao.Verify(d => d.GetItemsByName("Missing"), Times.Once);

        VerifySearch();
        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_SearchCancelled_DoesNotQueryDao()
    {
        // Arrange
        SetupChoices(2, 0);
        SetupSearch(null);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("Item search cancelled.");

        VerifySearch();
        VerifyViewerNotCalled();
        VerifyChoices(2);
        VerifyMenuHeading(2);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_SearchMultipleTimes_UsesCurrentSearchCriteria()
    {
        // Arrange
        var swords = new List<Item>
        {
            new Weapon { Id = 1, Name = "Iron Sword" }
        };

        var helmets = new List<Item>
        {
            new Armor { Id = 2, Name = "Iron Helmet" }
        };

        SetupChoices(2, 2, 0);

        _input.SetupSequence(i => i.ReadOptionalString("Enter item name to find", null))
            .Returns("Sword")
            .Returns("Helmet")
            .Throws(new InvalidOperationException("Unexpected additional search input."));

        _itemDao.Setup(d => d.GetItemsByName("Sword")).Returns(swords);
        _itemDao.Setup(d => d.GetItemsByName("Helmet")).Returns(helmets);

        SetupViewer(swords);
        SetupViewer(helmets);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("=== Items Matching [Sword] ===");
        VerifyMessage("=== Items Matching [Helmet] ===");
        VerifyMessage("Items found: 1", 2);

        _itemDao.Verify(d => d.GetItemsByName("Sword"), Times.Once);
        _itemDao.Verify(d => d.GetItemsByName("Helmet"), Times.Once);

        VerifySearch(2);
        VerifyViewer(swords);
        VerifyViewer(helmets);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_SearchCancelledThenBrowse_DisplaysCollection()
    {
        // Arrange
        var items = CreateItems();

        SetupChoices(2, 1, 0);
        SetupSearch(null);
        SetupViewer(items);

        _itemDao.Setup(d => d.GetAllItems()).Returns(items);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("Item search cancelled.");
        VerifyMessage("=== All Items ===");
        VerifyMessage($"Items found: {items.Count}");

        _itemDao.Verify(d => d.GetAllItems(), Times.Once);

        VerifySearch();
        VerifyViewer(items);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_BrowseThenSearch_DisplaysCorrectCollections()
    {
        // Arrange
        var allItems = CreateItems();

        var matchingItems = new List<Item>
        {
            allItems[0]
        };

        SetupChoices(1, 2, 0);
        SetupSearch("Sword");

        _itemDao.Setup(d => d.GetAllItems()).Returns(allItems);
        _itemDao.Setup(d => d.GetItemsByName("Sword")).Returns(matchingItems);

        SetupViewer(allItems);
        SetupViewer(matchingItems);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("=== All Items ===");
        VerifyMessage("=== Items Matching [Sword] ===");
        VerifyMessage($"Items found: {allItems.Count}");
        VerifyMessage("Items found: 1");

        _itemDao.Verify(d => d.GetAllItems(), Times.Once);
        _itemDao.Verify(d => d.GetItemsByName("Sword"), Times.Once);

        VerifySearch();
        VerifyViewer(allItems);
        VerifyViewer(matchingItems);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_SearchResults_DoesNotClearResultsBeforeNextMenu()
    {
        // Arrange
        var items = new List<Item>
        {
            new Weapon { Id = 1, Name = "Iron Sword" }
        };

        var operations = new List<string>();
        var choices = new Queue<int>([2, 0]);

        _itemDao.Setup(d => d.GetItemsByName("Sword")).Returns(items);

        _output.Setup(o => o.Clear())
            .Callback(() => operations.Add("Clear"));

        _input.Setup(i => i.ReadMenuChoice(6, true))
            .Returns(() =>
            {
                operations.Add("ReadMenuChoice");

                if (choices.Count == 0)
                    throw new InvalidOperationException("Unexpected additional menu input.");

                return choices.Dequeue();
            });

        _input.Setup(i => i.ReadOptionalString("Enter item name to find", null))
            .Returns(() =>
            {
                operations.Add("Search");
                return "Sword";
            });

        _input.Setup(i => i.Viewer(
                items,
                It.IsAny<Func<Item, string>>(),
                "",
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Callback(() => operations.Add("Viewer"))
            .Returns((Item?)null);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        CollectionAssert.AreEqual(
            new[]
            {
                "Clear",
                "ReadMenuChoice",
                "Search",
                "Viewer",
                "ReadMenuChoice",
                "Clear"
            },
            operations.ToArray(),
            "Search results should not be cleared before the next menu selection.");

        _itemDao.Verify(d => d.GetItemsByName("Sword"), Times.Once);

        VerifySearch();
        VerifyViewer(items);
        VerifyChoices(2);

        VerifyNoUnexpectedCalls();
    }

    #endregion

    #region Exception Handling Tests

    [TestMethod]
    public void InventoryMainMenu_BrowseDaoFailure_PropagatesException()
    {
        // Arrange
        SetupChoices(1);

        var expectedException = new InvalidOperationException("Database unavailable.");

        _itemDao.Setup(d => d.GetAllItems()).Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _menu.InventoryMainMenu());

        // Assert
        Assert.AreSame(expectedException, exception);

        _itemDao.Verify(d => d.GetAllItems(), Times.Once);

        VerifyViewerNotCalled();
        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
    public void InventoryMainMenu_SearchDaoFailure_PropagatesException()
    {
        // Arrange
        SetupChoices(2);
        SetupSearch("Sword");

        var expectedException = new InvalidOperationException("Database unavailable.");

        _itemDao.Setup(d => d.GetItemsByName("Sword")).Throws(expectedException);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() =>
            _menu.InventoryMainMenu());

        // Assert
        Assert.AreSame(expectedException, exception);

        _itemDao.Verify(d => d.GetItemsByName("Sword"), Times.Once);

        VerifySearch();
        VerifyViewerNotCalled();
        VerifyChoices(1);

        VerifyNoUnexpectedCalls();
    }

    #endregion
    
    [TestMethod]
    public void InventoryMainMenu_ManagePlayerInventory_CancelledThenBrowse_DisplaysItems()
    {
        // Arrange
        var players = new List<Player>
        {
            new() { Id = 1, Name = "Test Player" }
        };

        var items = CreateItems();

        SetupChoices(6, 1, 0);
        SetupViewer(items);

        _playerDao.Setup(d => d.GetAllPlayers()).Returns(players);
        _itemDao.Setup(d => d.GetAllItems()).Returns(items);

        _input.Setup(i => i.Selector(
                players,
                It.IsAny<Func<Player, string>>(),
                "Select a player to manage their inventory",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((Player?)null);

        // Act
        _menu.InventoryMainMenu();

        // Assert
        VerifyMessage("Player selection cancelled. Returning to previous menu.");
        VerifyMessage("=== All Items ===");
        VerifyMessage($"Items found: {items.Count}");

        _playerDao.Verify(d => d.GetAllPlayers(), Times.Once);
        _itemDao.Verify(d => d.GetAllItems(), Times.Once);

        _input.Verify(i => i.Selector(
            players,
            It.IsAny<Func<Player, string>>(),
            "Select a player to manage their inventory",
            It.IsAny<Func<Player, ConsoleColor>?>()), Times.Once);

        VerifyViewer(items);
        VerifyChoices(3);
        VerifyMenuHeading(3);

        VerifyNoUnexpectedCalls();
    }

    [TestMethod]
public void InventoryMainMenu_ManagePlayerInventory_MultiplePlayers_UsesCurrentSelection()
{
    // Arrange
    var firstPlayer = CreatePlayer(1, "First Player");
    var secondPlayer = CreatePlayer(2, "Second Player");

    firstPlayer.Inventory.Id = 101;
    secondPlayer.Inventory.Id = 102;

    var players = new List<Player> { firstPlayer, secondPlayer };

    SetupChoices(6, 6, 0);

    _playerDao.Setup(d => d.GetAllPlayers()).Returns(players);
    _playerDao.Setup(d => d.GetPlayerByIdNoTracking(firstPlayer.Id)).Returns(firstPlayer);
    _playerDao.Setup(d => d.GetPlayerByIdNoTracking(secondPlayer.Id)).Returns(secondPlayer);

    _input.SetupSequence(i => i.Selector(
            players,
            It.IsAny<Func<Player, string>>(),
            "Select a player to manage their inventory",
            It.IsAny<Func<Player, ConsoleColor>?>()))
        .Returns(firstPlayer)
        .Returns(secondPlayer)
        .Throws(new InvalidOperationException("Unexpected additional player selection."));

    _input.SetupSequence(i => i.ReadMenuChoice(2, true))
        .Returns(0)
        .Returns(0)
        .Throws(new InvalidOperationException("Unexpected additional inventory menu input."));

    // Act
    _menu.InventoryMainMenu();

    // Assert
    VerifyMessage("=== First Player's Inventory Management ===");
    VerifyMessage("=== Second Player's Inventory Management ===");

    _playerDao.Verify(d => d.GetAllPlayers(), Times.Exactly(2));
    _playerDao.Verify(d => d.GetPlayerByIdNoTracking(firstPlayer.Id), Times.Once);
    _playerDao.Verify(d => d.GetPlayerByIdNoTracking(secondPlayer.Id), Times.Once);
    _playerDao.Verify(d => d.GetPlayerById(It.IsAny<int>()), Times.Never);

    _input.Verify(i => i.Selector(
        players,
        It.IsAny<Func<Player, string>>(),
        "Select a player to manage their inventory",
        It.IsAny<Func<Player, ConsoleColor>?>()), Times.Exactly(2));

    _input.Verify(i => i.ReadMenuChoice(2, true), Times.Exactly(2));

    VerifyChoices(3);
    VerifyMenuHeading(3);

    VerifyNoUnexpectedCalls();
}

    #region Helpers

    private void SetupChoices(params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(6, true));

        foreach (var choice in choices)
            sequence.Returns(choice);

        sequence.Throws(new InvalidOperationException("Unexpected additional menu input."));
    }

    private void VerifyChoices(int count)
    {
        _input.Verify(i => i.ReadMenuChoice(6, true), Times.Exactly(count));
    }

    private void SetupSearch(string? name)
    {
        _input.Setup(i => i.ReadOptionalString("Enter item name to find", null))
            .Returns(name);
    }

    private void VerifySearch(int count = 1)
    {
        _input.Verify(i => i.ReadOptionalString("Enter item name to find", null), Times.Exactly(count));
    }

    private void SetupViewer(List<Item> items)
    {
        _input.Setup(i => i.Viewer(
                items,
                It.IsAny<Func<Item, string>>(),
                "",
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Returns((Item?)null);
    }

    private void VerifyViewer(List<Item> items)
    {
        _input.Verify(i => i.Viewer(
                items,
                It.IsAny<Func<Item, string>>(),
                "",
                It.IsAny<Func<Item, ConsoleColor>?>()), Times.Once);
    }

    private void VerifyViewerNotCalled()
    {
        _input.Verify(i => i.Viewer(
                It.IsAny<List<Item>>(),
                It.IsAny<Func<Item, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Item, ConsoleColor>?>()), Times.Never);
    }

    private void VerifyMenuHeading(int count)
    {
        _output.Verify(o => o.WriteLine(
            "\n=== Inventory Management ===",
            ConsoleColor.Cyan), Times.Exactly(count));
    }

    private void VerifyMessage(string expected, int count = 1)
    {
        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => message.Contains(expected)),
            It.IsAny<ConsoleColor>()), Times.Exactly(count));
    }

    private void VerifyNoUnexpectedCalls()
    {
        _input.VerifyNoOtherCalls();
        _itemDao.VerifyNoOtherCalls();
        _playerDao.VerifyNoOtherCalls();
        _inventoryDao.VerifyNoOtherCalls();
    }

    private static List<Item> CreateItems()
    {
        return
        [
            new Weapon { Id = 1, Name = "Iron Sword" },
            new Armor { Id = 2, Name = "Iron Helmet" },
            new Consumable { Id = 3, Name = "Health Potion" },
            new Valuable { Id = 4, Name = "Ruby" }
        ];
    }
    
    private static Player CreatePlayer(int id, string name)
    {
        return new Player
        {
            Id = id,
            Name = name,
            Level = 1,
            MaxHealth = 100,
            ArchetypeId = 1,
            Archetype = new Archetype
            {
                Id = 1,
                Name = "Warrior",
                ArchetypeType = ArchetypeType.Martial
            },
            Inventory = new Inventory
            {
                Id = id,
                PlayerId = id,
                Gold = 100M,
                Capacity = 100M,
                Items = [],
                Runes = [],
                Ingredients = []
            }
        };
    }

    #endregion
}