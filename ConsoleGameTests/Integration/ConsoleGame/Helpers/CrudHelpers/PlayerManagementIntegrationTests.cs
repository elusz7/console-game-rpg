using ConsoleGame.GameDao;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rules;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class PlayerManagementIntegrationTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private PlayerDao _players = null!;
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private PlayerManagement _management = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _context = new GameContext(new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _players = new PlayerDao(_context);
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        var inventory = new InventoryManagement(_input.Object, _output.Object, _players, new InventoryDao(_context));
        _management = new PlayerManagement(_input.Object, _output.Object, _players, new ArchetypeDao(_context), inventory);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    [TestMethod]
    public void CreatePlayer_Confirmed_PersistsExistingArchetypeAndInventory()
    {
        var archetype = AddArchetype("Warrior", ArchetypeType.Martial);
        SelectArchetype(archetype.Id, "Select archetype for new player");
        Text("Enter player name", "New Hero");
        Text("Enter player's health", "30");
        Text("Enter player's gold", "12");
        Text("Enter player's weight carrying capacity", "20");
        Confirm("creation of player [New Hero]", true);
        Confirm("assigning starting items to [New Hero]", false);

        _management.CreatePlayer();

        _context.ChangeTracker.Clear();
        var player = _context.Players.Include(p => p.Inventory).Single(p => p.Name == "New Hero");
        Assert.AreEqual(archetype.Id, player.ArchetypeId);
        Assert.AreEqual(1, player.Level);
        Assert.AreEqual(30, player.MaxHealth);
        Assert.AreEqual(12M, player.Inventory.Gold);
        Assert.AreEqual(20M, player.Inventory.Capacity);
        Assert.AreEqual(player.Id, player.Inventory.PlayerId);
    }

    [TestMethod]
    public void EditPlayer_Confirmed_PersistsOnlySelectedDefinitionFields()
    {
        var player = SeedPlayer();
        var original = Snapshot(player.Id);
        int itemId = player.Inventory.Items.Single().Id;
        var newArchetype = AddArchetype("Mage", ArchetypeType.Magical);
        SelectPlayer(player.Id, "edit");
        SelectArchetype(newArchetype.Id, "Select a new archetype");
        Choices(1, 2, 3, 4, 5, 6, 7);
        Text("Enter new player name", "Renamed");
        Text("Enter new health", "50");
        Text("Enter new level", "5");
        Text("Enter new gold", "60");
        Text("Enter new inventory capacity", "70");
        Confirm($"saving changes to player [Hero] (ID: {player.Id})", true);

        _management.EditPlayer();

        var saved = Snapshot(player.Id);
        Assert.AreEqual(new PlayerDefinitionValues("Renamed", 50, 5, newArchetype.Id, 60M, 70M), PlayerDefinitionValues.From(saved));
        Assert.AreEqual(original.Inventory.Id, saved.Inventory.Id);
        Assert.AreEqual(original.RoomId, saved.RoomId);
        Assert.AreEqual(itemId, saved.Inventory.Items.Single().Id);
        Assert.AreEqual(original.Inventory.Items.Single().Name, saved.Inventory.Items.Single().Name);
        Assert.AreEqual(newArchetype.Id, saved.Archetype.Id);
        Assert.AreEqual(newArchetype.MagicBonus + 4 * newArchetype.MagicMultiplier, saved.Archetype.MagicBonus);
        Assert.AreEqual(newArchetype.MagicBonus, _context.Archetypes.AsNoTracking().Single(a => a.Id == newArchetype.Id).MagicBonus);
    }

    [TestMethod]
    public void EditPlayer_DiscardedChanges_DatabaseRemainsUnchanged()
    {
        var player = SeedPlayer();
        var original = PlayerDefinitionValues.From(Snapshot(player.Id));
        SelectPlayer(player.Id, "edit");
        Choices(1, 0);
        Text("Enter new player name", "Unsaved");
        Confirm("discarding unsaved changes to [Hero]", true);

        _management.EditPlayer();

        Assert.AreEqual(original, PlayerDefinitionValues.From(Snapshot(player.Id)));
    }

    [TestMethod]
    public void EditPlayer_CapacityBelowEquipmentWeight_DatabaseRemainsUnchanged()
    {
        var player = SeedPlayer();
        SelectPlayer(player.Id, "edit");
        Choices(6, 7);
        Text("Enter new inventory capacity", "5");

        _management.EditPlayer();

        Assert.AreEqual(50M, Snapshot(player.Id).Inventory.Capacity);
        _output.Verify(o => o.WriteLine(It.Is<string>(s => s.Contains("below the inventory's carrying weight")),
            ConsoleColor.Yellow), Times.Once);
    }

    [TestMethod]
    public void UpdatePlayerDefinition_NewEquipmentMakesCapacityInvalid_RejectsPersistedChange()
    {
        var player = SeedPlayer();
        var original = PlayerDefinitionValues.From(Snapshot(player.Id));

        // An item arrived after the menu captured its baseline.
        var inventory = _context.Inventories.Single(i => i.PlayerId == player.Id);
        var heavy = CreateItem("Heavy Weapon", 1, 5, TestItemType.Weapon);
        heavy.Weight = 20M;
        heavy.InventoryId = inventory.Id;
        _context.Items.Add(heavy);
        _context.SaveChanges();

        Assert.ThrowsException<OverweightException>(() =>
            _players.UpdatePlayerDefinition(player.Id, original, original with { Capacity = 25M }));

        var saved = Snapshot(player.Id);
        Assert.AreEqual(original, PlayerDefinitionValues.From(saved));
        Assert.AreEqual(2, saved.Inventory.Items.Count);
    }

    [TestMethod]
    public void UpdatePlayerDefinition_ConsumableLimitReduction_RejectsUpdate()
    {
        var player = SeedPlayer();
        var inventory = _context.Inventories.Single(i => i.PlayerId == player.Id);
        for (int i = 0; i < 5; i++)
        {
            var consumable = CreateItem($"Potion {i}", 1, 5, TestItemType.Consumable,
                consumable: Enum.GetValues<ConsumableType>()[0]);
            consumable.InventoryId = inventory.Id;
            _context.Items.Add(consumable);
        }

        _context.SaveChanges();
        var original = PlayerDefinitionValues.From(Snapshot(player.Id));

        Assert.ThrowsException<ConsumableCapacityException>(() =>
            _players.UpdatePlayerDefinition(player.Id, original, original with { Capacity = 30M }));

        Assert.AreEqual(original, PlayerDefinitionValues.From(Snapshot(player.Id)));
        Assert.AreEqual(6, Snapshot(player.Id).Inventory.Items.Count);
    }

    [TestMethod]
    public void UpdatePlayerDefinition_StaleScalarBaseline_RejectsUpdate()
    {
        var player = SeedPlayer();
        var original = PlayerDefinitionValues.From(Snapshot(player.Id));
        var tracked = _context.Players.Single(p => p.Id == player.Id);
        tracked.Name = "Changed Elsewhere";
        _context.SaveChanges();

        Assert.ThrowsException<InvalidOperationException>(() =>
            _players.UpdatePlayerDefinition(player.Id, original, original with { MaxHealth = 99 }));

        var saved = Snapshot(player.Id);
        Assert.AreEqual("Changed Elsewhere", saved.Name);
        Assert.AreEqual(original.MaxHealth, saved.MaxHealth);
    }

    [TestMethod]
    public void UpdatePlayerDefinition_MissingArchetype_RejectsUpdate()
    {
        var player = SeedPlayer();
        var original = PlayerDefinitionValues.From(Snapshot(player.Id));

        Assert.ThrowsException<InvalidOperationException>(() =>
            _players.UpdatePlayerDefinition(player.Id, original, original with { ArchetypeId = int.MaxValue }));

        Assert.AreEqual(original, PlayerDefinitionValues.From(Snapshot(player.Id)));
    }

    [TestMethod]
    public void UpdatePlayerDefinition_UnrelatedPendingChanges_DoesNotCommitOrDiscardThem()
    {
        var player = SeedPlayer();
        var original = PlayerDefinitionValues.From(Snapshot(player.Id));
        var pending = _context.Archetypes.Single(a => a.Id == original.ArchetypeId);
        pending.Name = "Pending archetype change";

        Assert.ThrowsException<InvalidOperationException>(() =>
            _players.UpdatePlayerDefinition(player.Id, original, original with { MaxHealth = 99 }));

        Assert.IsTrue(_context.ChangeTracker.HasChanges());
        Assert.AreEqual("Pending archetype change", pending.Name);
        _context.ChangeTracker.Clear();
        Assert.AreEqual(original, PlayerDefinitionValues.From(Snapshot(player.Id)));
    }

    [TestMethod]
    public void DeletePlayer_Confirmed_ReleasesPhysicalItems()
    {
        var player = SeedPlayer();
        int itemId = player.Inventory.Items.Single().Id;
        SelectPlayer(player.Id, "delete");
        Confirm($"deletion of player [Hero] (ID: {player.Id})", true);

        _management.DeletePlayer();

        _context.ChangeTracker.Clear();
        Assert.IsFalse(_context.Players.Any(p => p.Id == player.Id));
        Assert.IsFalse(_context.Inventories.Any(i => i.PlayerId == player.Id));
        Assert.IsNull(_context.Items.Single(i => i.Id == itemId).InventoryId);
    }

    private Archetype AddArchetype(string name, ArchetypeType type)
    {
        var archetype = CreateArchetype(name, type);
        _context.Archetypes.Add(archetype);
        _context.SaveChanges();
        return archetype;
    }

    private Player SeedPlayer()
    {
        var archetype = AddArchetype("Warrior", ArchetypeType.Martial);
        var item = CreateItem("Sword", 1, 5, TestItemType.Weapon);
        item.Weight = 10M;

        var player = new Player
        {
            Name = "Hero", Level = 1, MaxHealth = 25, ArchetypeId = archetype.Id,
            Inventory = new Inventory { Gold = 10M, Capacity = 50M, Items = [item] }
        };

        _players.AddPlayer(player);
        return player;
    }

    private Player Snapshot(int playerId)
    {
        _context.ChangeTracker.Clear();
        return _players.GetPlayerByIdNoTracking(playerId) ?? throw new InvalidOperationException("Expected persisted player.");
    }

    private void SelectPlayer(int id, string action) =>
        _input.Setup(i => i.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(),
            $"Select a player to {action}", It.IsAny<Func<Player, ConsoleColor>>()))
            .Returns((List<Player> candidates, Func<Player, string> _, string _, Func<Player, ConsoleColor>? _) =>
                candidates.Single(p => p.Id == id));

    private void SelectArchetype(int id, string prompt) =>
        _input.Setup(i => i.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(),
            prompt, It.IsAny<Func<Archetype, ConsoleColor>>()))
            .Returns((List<Archetype> candidates, Func<Archetype, string> _, string _, Func<Archetype, ConsoleColor>? _) =>
                candidates.Single(a => a.Id == id));

    private void Choices(params int[] choices)
    {
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(7, true));
        foreach (int choice in choices)
            sequence.Returns(choice);
        sequence.Throws(new InvalidOperationException("Unexpected additional menu input."));
    }

    private void Text(string prompt, string value) =>
        _input.Setup(i => i.ReadOptionalString(prompt, null)).Returns(value);

    private void Confirm(string action, bool result) =>
        _input.Setup(i => i.ConfirmAction(action)).Returns(result);
}