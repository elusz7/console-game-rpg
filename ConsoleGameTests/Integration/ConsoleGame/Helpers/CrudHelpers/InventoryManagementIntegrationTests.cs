using ConsoleGame.GameDao;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class InventoryManagementIntegrationTests
{
    private SqliteConnection _connection = null!;
    private DbContextOptions<GameContext> _options = null!;
    private GameContext _context = null!;
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private InventoryManagement _management = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _options = new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options;
        _context = NewContext();
        _context.Database.EnsureCreated();

        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _management = new InventoryManagement(_input.Object, _output.Object,
            new PlayerDao(_context), new InventoryDao(_context));
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context?.Dispose();
        _connection?.Dispose();
    }

    #region Addition Tests

    [TestMethod]
    public void Menu_AddItem_Confirmed_PersistsOwnershipWithoutChangingBalances()
    {
        var player = SeedPlayer("Hero");
        var itemId = SeedItem("Sword");
        var unrelatedId = SeedItem("Spare Sword");
        int itemCount = CountItems();
        SetupChoices(1, 0);
        SetupItemSelection(AddPrompt, itemId);
        Confirm(AddConfirmation("Hero", "Sword", itemId), true);

        _management.Menu(player);

        AssertInventory(player.Id, itemId);
        AssertOwner(itemId, player.Inventory.Id);
        AssertOwner(unrelatedId, null);
        Assert.AreEqual(itemCount, CountItems(), "Administration should transfer, not clone, the item.");
        AssertBalances(player);
    }

    [TestMethod]
    public void Menu_AddItem_ConfirmationDeclined_DoesNotPersistOwnership()
    {
        var player = SeedPlayer("Hero");
        var itemId = SeedItem("Sword");
        SetupChoices(1, 0);
        SetupItemSelection(AddPrompt, itemId);
        Confirm(AddConfirmation("Hero", "Sword", itemId), false);

        _management.Menu(player);

        AssertOwner(itemId, null);
        AssertInventory(player.Id);
        AssertBalances(player);
        AssertNoPendingChanges();
        _input.Verify(i => i.ConfirmAction(AddConfirmation("Hero", "Sword", itemId)), Times.Once);
    }

    [TestMethod]
    public void Menu_AddItem_SelectionCancelled_DoesNotPersistOwnership()
    {
        var player = SeedPlayer("Hero");
        var itemId = SeedItem("Sword");
        SetupChoices(1, 0);
        SetupItemSelection(AddPrompt, null);

        _management.Menu(player);

        FlushUnrelatedWrite();
        AssertOwner(itemId, null);
        AssertInventory(player.Id);
        AssertBalances(player);
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public void Menu_AddItem_Cancelled_SubsequentSaveDoesNotPersistOwnership()
    {
        var player = SeedPlayer("Hero");
        var itemId = SeedItem("Sword");
        SetupChoices(1, 0);
        SetupItemSelection(AddPrompt, itemId);
        Confirm(AddConfirmation("Hero", "Sword", itemId), false);

        _management.Menu(player);

        // Use the same context without clearing tracked entities first.
        FlushUnrelatedWrite();

        AssertOwner(itemId, null);
        AssertInventory(player.Id);
        AssertBalances(player);
    }

    [TestMethod]
    public void Menu_AddItem_SecondAddition_RefreshesAvailableItems()
    {
        var player = SeedPlayer("Hero");
        var firstId = SeedItem("First Sword");
        var secondId = SeedItem("Second Sword");
        SetupChoices(1, 1, 0);

        var selections = new Queue<int>([firstId, secondId]);
        _input.Setup(i => i.Selector(It.IsAny<List<Item>>(), It.IsAny<Func<Item, string>>(), AddPrompt,
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Returns((List<Item> items, Func<Item, string> formatter, string prompt, Func<Item, ConsoleColor>? color) =>
            {
                int selectedId = selections.Dequeue();
                if (selectedId == secondId)
                    Assert.IsFalse(items.Any(i => i.Id == firstId), "The already-owned item must no longer be offered.");
                return items.Single(i => i.Id == selectedId);
            });

        Confirm(AddConfirmation("Hero", "First Sword", firstId), true);
        Confirm(AddConfirmation("Hero", "Second Sword", secondId), true);

        _management.Menu(player);

        AssertInventory(player.Id, firstId, secondId);
        AssertOwner(firstId, player.Inventory.Id);
        AssertOwner(secondId, player.Inventory.Id);
        Assert.AreEqual(0, selections.Count);
        AssertBalances(player);
    }

    [TestMethod]
    public void Menu_AddItem_ExcludesProtectedAndOtherPlayersItems()
    {
        var player = SeedPlayer("Hero");
        var other = SeedPlayer("Other Hero");
        var availableId = SeedItem("Available Sword");
        var protectedId = SeedItem("Protected Sword", isCore: true);
        var ownedId = SeedItem("Owned Sword", ownerInventoryId: other.Inventory.Id);
        SetupChoices(1, 0);

        _input.Setup(i => i.Selector(It.IsAny<List<Item>>(), It.IsAny<Func<Item, string>>(), AddPrompt,
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Returns((List<Item> items, Func<Item, string> formatter, string prompt, Func<Item, ConsoleColor>? color) =>
            {
                Assert.IsTrue(items.Any(i => i.Id == availableId));
                Assert.IsFalse(items.Any(i => i.Id == protectedId));
                Assert.IsFalse(items.Any(i => i.Id == ownedId));
                return items.Single(i => i.Id == availableId);
            });

        Confirm(AddConfirmation("Hero", "Available Sword", availableId), true);

        _management.Menu(player);

        AssertOwner(availableId, player.Inventory.Id);
        AssertOwner(protectedId, null);
        AssertOwner(ownedId, other.Inventory.Id);
        AssertInventory(other.Id, ownedId);
    }

    #endregion

    #region Removal Tests

    [TestMethod]
    public void Menu_RemoveItem_Confirmed_ReleasesItemWithoutDeletingItOrChangingGold()
    {
        var player = SeedPlayer("Hero");
        var itemId = SeedItem("Sword", ownerInventoryId: player.Inventory.Id);
        var keptId = SeedItem("Spare Sword", ownerInventoryId: player.Inventory.Id);
        int itemCount = CountItems();
        SetupChoices(2, 0);
        SetupItemSelection(RemovePrompt, itemId);
        Confirm(RemoveConfirmation("Hero", "Sword", itemId), true);

        _management.Menu(player);

        AssertInventory(player.Id, keptId);
        AssertOwner(itemId, null);
        AssertOwner(keptId, player.Inventory.Id);
        Assert.AreEqual(itemCount, CountItems(), "Administrative removal releases the item, rather than deleting it.");
        AssertBalances(player);
    }

    [TestMethod]
    public void Menu_RemoveItem_ConfirmationDeclined_SubsequentSavePreservesOwnership()
    {
        var player = SeedPlayer("Hero");
        var itemId = SeedItem("Sword", ownerInventoryId: player.Inventory.Id);
        SetupChoices(2, 0);
        SetupItemSelection(RemovePrompt, itemId);
        Confirm(RemoveConfirmation("Hero", "Sword", itemId), false);

        _management.Menu(player);

        FlushUnrelatedWrite();
        AssertOwner(itemId, player.Inventory.Id);
        AssertInventory(player.Id, itemId);
        AssertBalances(player);
        _input.Verify(i => i.ConfirmAction(RemoveConfirmation("Hero", "Sword", itemId)), Times.Once);
    }

    [TestMethod]
    public void Menu_RemoveItem_SelectionCancelled_PreservesOwnership()
    {
        var player = SeedPlayer("Hero");
        var itemId = SeedItem("Sword", ownerInventoryId: player.Inventory.Id);
        SetupChoices(2, 0);
        SetupItemSelection(RemovePrompt, null);

        _management.Menu(player);

        FlushUnrelatedWrite();
        AssertOwner(itemId, player.Inventory.Id);
        AssertInventory(player.Id, itemId);
        AssertBalances(player);
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    [TestMethod]
    public void Menu_AddThenRemoveItem_SameSession_UsesRefreshedInventory()
    {
        var player = SeedPlayer("Hero");
        var itemId = SeedItem("Sword");
        int itemCount = CountItems();
        SetupChoices(1, 2, 0);
        SetupItemSelection(AddPrompt, itemId);
        SetupItemSelection(RemovePrompt, itemId);
        Confirm(AddConfirmation("Hero", "Sword", itemId), true);
        Confirm(RemoveConfirmation("Hero", "Sword", itemId), true);

        _management.Menu(player);

        AssertOwner(itemId, null);
        AssertInventory(player.Id);
        Assert.AreEqual(itemCount, CountItems());
        AssertBalances(player);
        _input.Verify(i => i.ConfirmAction(AddConfirmation("Hero", "Sword", itemId)), Times.Once);
        _input.Verify(i => i.ConfirmAction(RemoveConfirmation("Hero", "Sword", itemId)), Times.Once);
    }

    #endregion

    #region Navigation and Isolation Tests

    [TestMethod]
    public void Menu_PlayerSelectionCancelled_DoesNotChangeInventories()
    {
        var player = SeedPlayer("Hero");
        var itemId = SeedItem("Sword", ownerInventoryId: player.Inventory.Id);
        SetupPlayerSelection(null);

        _management.Menu();

        FlushUnrelatedWrite();
        AssertInventory(player.Id, itemId);
        AssertOwner(itemId, player.Inventory.Id);
        _input.Verify(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()), Times.Never);
    }

    [TestMethod]
    public void Menu_MultiplePlayers_SelectedInventoryIsUsedForEachWrite()
    {
        var first = SeedPlayer("First Hero");
        var second = SeedPlayer("Second Hero");
        var firstId = SeedItem("First Sword");
        var secondId = SeedItem("Second Sword");
        SetupChoices(1, 0, 1, 0);

        var players = new Queue<int>([first.Id, second.Id]);
        _input.Setup(i => i.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(), PlayerPrompt,
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((List<Player> available, Func<Player, string> formatter, string prompt, Func<Player, ConsoleColor>? color) =>
            {
                int id = players.Dequeue();
                return available.Single(p => p.Id == id);
            });

        var items = new Queue<int>([firstId, secondId]);
        _input.Setup(i => i.Selector(It.IsAny<List<Item>>(), It.IsAny<Func<Item, string>>(), AddPrompt,
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Returns((List<Item> available, Func<Item, string> formatter, string prompt, Func<Item, ConsoleColor>? color) =>
            {
                int id = items.Dequeue();
                return available.Single(i => i.Id == id);
            });

        Confirm(AddConfirmation("First Hero", "First Sword", firstId), true);
        Confirm(AddConfirmation("Second Hero", "Second Sword", secondId), true);

        _management.Menu();
        _management.Menu();

        AssertInventory(first.Id, firstId);
        AssertInventory(second.Id, secondId);
        AssertOwner(firstId, first.Inventory.Id);
        AssertOwner(secondId, second.Inventory.Id);
        AssertBalances(first);
        AssertBalances(second);
    }

    [TestMethod]
    public void Menu_ReleasedItem_CanBeAssignedToDifferentPlayer()
    {
        var first = SeedPlayer("First Hero");
        var second = SeedPlayer("Second Hero");
        var itemId = SeedItem("Sword", ownerInventoryId: first.Inventory.Id);
        SetupChoices(2, 0, 1, 0);
        SetupItemSelection(RemovePrompt, itemId);
        SetupItemSelection(AddPrompt, itemId);
        Confirm(RemoveConfirmation("First Hero", "Sword", itemId), true);
        Confirm(AddConfirmation("Second Hero", "Sword", itemId), true);

        _management.Menu(first);
        AssertOwner(itemId, null);

        _management.Menu(second);

        AssertInventory(first.Id);
        AssertInventory(second.Id, itemId);
        AssertOwner(itemId, second.Inventory.Id);
        AssertBalances(first);
        AssertBalances(second);
    }

    #endregion

    #region Failure Recovery Tests

    [TestMethod]
    public void Menu_AddItem_ConsumableCapacityRejected_RefreshesAndAllowsAnotherAddition()
    {
        // Capacity 10 permits three consumables of each type.
        var player = SeedPlayer("Hero");
        var existingIds = new[]
        {
            SeedItem("Potion One", ownerInventoryId: player.Inventory.Id, consumable: true),
            SeedItem("Potion Two", ownerInventoryId: player.Inventory.Id, consumable: true),
            SeedItem("Potion Three", ownerInventoryId: player.Inventory.Id, consumable: true)
        };
        var rejectedId = SeedItem("Extra Potion", consumable: true);
        var acceptedId = SeedItem("Sword");
        SetupChoices(1, 1, 0);
        var selections = new Queue<int>([rejectedId, acceptedId]);
        _input.Setup(i => i.Selector(It.IsAny<List<Item>>(), It.IsAny<Func<Item, string>>(), AddPrompt,
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Returns((List<Item> items, Func<Item, string> formatter, string prompt, Func<Item, ConsoleColor>? color) =>
            {
                int id = selections.Dequeue();
                return items.Single(i => i.Id == id);
            });

        Confirm(AddConfirmation("Hero", "Extra Potion", rejectedId), true);
        Confirm(AddConfirmation("Hero", "Sword", acceptedId), true);

        _management.Menu(player);

        AssertOwner(rejectedId, null);
        AssertOwner(acceptedId, player.Inventory.Id);
        AssertInventory(player.Id, [.. existingIds, acceptedId]);
        AssertBalances(player);
        _output.Verify(o => o.WriteLine(It.Is<string>(message => message.Contains("cannot carry more", StringComparison.OrdinalIgnoreCase)),
            It.IsAny<ConsoleColor>()), Times.AtLeastOnce);
    }

    #endregion

    #region Helpers

    private const string PlayerPrompt = "Select a player to manage their inventory";
    private const string AddPrompt = "Select an item to add to inventory";
    private const string RemovePrompt = "Select an item to remove from inventory";

    private static string AddConfirmation(string player, string item, int id) =>
        $"adding [{item}] (ID: {id}) to [{player}]";

    private static string RemoveConfirmation(string player, string item, int id) =>
        $"removing [{item}] (ID: {id}) from [{player}]";

    private GameContext NewContext() => new(_options);

    private Player SeedPlayer(string name)
    {
        var player = CreatePlayer(name, CreateArchetype(name + " Archetype", ArchetypeType.Martial), CreateInventory(100));
        player.MaxHealth = 100;
        player.Level = 1;
        player.Inventory.Capacity = 10M;
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return player;
    }

    private int SeedItem(string name, int? ownerInventoryId = null, bool isCore = false, bool consumable = false)
    {
        var item = CreateItem(name, 1, 10, consumable ? TestItemType.Consumable : TestItemType.Weapon,
            consumable: ConsumableType.Health);
        item.Weight = 1M;
        item.IsCore = isCore;
        item.InventoryId = ownerInventoryId;
        _context.Items.Add(item);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return item.Id;
    }

    private void SetupChoices(params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(2, true));
        foreach (var choice in choices)
            sequence.Returns(choice);
        sequence.Throws(new InvalidOperationException("Unexpected additional inventory menu input."));
    }

    private void SetupPlayerSelection(int? id) =>
        _input.Setup(i => i.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(), PlayerPrompt,
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((List<Player> players, Func<Player, string> formatter, string prompt, Func<Player, ConsoleColor>? color) =>
                id.HasValue ? players.Single(p => p.Id == id.Value) : null);

    private void SetupItemSelection(string prompt, int? id) =>
        _input.Setup(i => i.Selector(It.IsAny<List<Item>>(), It.IsAny<Func<Item, string>>(), prompt,
                It.IsAny<Func<Item, ConsoleColor>?>()))
            .Returns((List<Item> items, Func<Item, string> formatter, string message, Func<Item, ConsoleColor>? color) =>
                id.HasValue ? items.Single(i => i.Id == id.Value) : null);

    private void Confirm(string prompt, bool confirmed) =>
        _input.Setup(i => i.ConfirmAction(prompt)).Returns(confirmed);

    private int CountItems()
    {
        using var db = NewContext();
        return db.Items.Count();
    }

    private void AssertOwner(int itemId, int? inventoryId)
    {
        using var db = NewContext();
        var item = db.Items.AsNoTracking().Single(i => i.Id == itemId);
        Assert.AreEqual(inventoryId, item.InventoryId);
    }

    private void AssertInventory(int playerId, params int[] expectedIds)
    {
        using var db = NewContext();
        var inventory = db.Inventories.AsNoTracking().Include(i => i.Items).Single(i => i.PlayerId == playerId);
        CollectionAssert.AreEquivalent(expectedIds, inventory.Items.Select(i => i.Id).ToArray());
    }

    private void AssertBalances(Player player)
    {
        using var db = NewContext();
        var inventory = db.Inventories.AsNoTracking().Single(i => i.PlayerId == player.Id);
        // Use the original fixture values rather than properties that might have been mutated.
        Assert.AreEqual(100M, inventory.Gold);
        Assert.AreEqual(10M, inventory.Capacity);
    }

    private void AssertNoPendingChanges()
    {
        _context.ChangeTracker.DetectChanges();
        Assert.IsFalse(_context.ChangeTracker.Entries().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted));
    }

    private void FlushUnrelatedWrite()
    {
        var unrelated = CreateArchetype("Unrelated Integration Archetype", ArchetypeType.Hybrid);
        new ArchetypeDao(_context).AddArchetype(unrelated);

        using var db = NewContext();
        Assert.IsTrue(db.Archetypes.Any(a => a.Id == unrelated.Id), "The unrelated database write must succeed.");
    }

    #endregion
}