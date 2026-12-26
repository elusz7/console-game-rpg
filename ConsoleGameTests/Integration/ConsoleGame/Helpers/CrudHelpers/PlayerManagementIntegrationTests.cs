using ConsoleGame.GameDao;
using ConsoleGame.Helpers.CrudHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Helpers.CrudHelpers;

[TestClass]
public class PlayerManagementIntegrationTests
{
    private SqliteConnection _connection = null!;
    private DbContextOptions<GameContext> _options = null!;
    private GameContext _context = null!;
    private Mock<IInputManager> _input = null!;
    private PlayerManagement _management = null!;
    private int _archetypeId;
    private int _alternateArchetypeId;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _options = new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options;
        _context = new GameContext(_options);
        _context.Database.EnsureCreated();

        var archetype = CreateArchetype("Integration Warrior", ArchetypeType.Martial);
        var alternate = CreateArchetype("Integration Mage", ArchetypeType.Magical);
        _context.Archetypes.AddRange(archetype, alternate);
        _context.SaveChanges();
        _archetypeId = archetype.Id;
        _alternateArchetypeId = alternate.Id;
        _context.ChangeTracker.Clear();

        _input = new Mock<IInputManager>(MockBehavior.Strict);
        var output = new Mock<IOutputManager>();
        var playerDao = new PlayerDao(_context);
        var archetypeDao = new ArchetypeDao(_context);
        var inventoryDao = new InventoryDao(_context);
        var inventoryManagement = new InventoryManagement(_input.Object, output.Object, playerDao, inventoryDao);
        _management = new PlayerManagement(_input.Object, output.Object, playerDao, archetypeDao, inventoryManagement);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context?.Dispose();
        _connection?.Dispose();
    }

    #region Creation Tests

    [TestMethod]
    public void CreatePlayer_Confirmed_PersistsPlayerAndInventory()
    {
        var before = CountRows();
        SetupCreation();
        Confirm("creation of player [Integration Hero]", true);
        Confirm("assigning starting items to [Integration Hero]", false);

        _management.CreatePlayer();

        using var db = NewContext();
        var player = db.Players.AsNoTracking().Include(p => p.Inventory).Include(p => p.Archetype)
            .Single(p => p.Name == "Integration Hero");

        Assert.IsTrue(player.Id > 0);
        Assert.IsNotNull(player.Inventory);
        Assert.AreEqual("Integration Hero", player.Name);
        Assert.AreEqual(120, player.MaxHealth);
        Assert.AreEqual(1, player.Level);
        Assert.AreEqual(_archetypeId, player.ArchetypeId);
        Assert.AreEqual(_archetypeId, player.Archetype.Id);
        Assert.AreEqual(25M, player.Inventory.Gold);
        Assert.AreEqual(30M, player.Inventory.Capacity);
        Assert.AreEqual(player.Id, player.Inventory.PlayerId);
        Assert.AreEqual(before.Players + 1, db.Players.Count());
        Assert.AreEqual(before.Inventories + 1, db.Inventories.Count());
        Assert.AreEqual(before.Archetypes, db.Archetypes.Count());
    }

    [TestMethod]
    public void CreatePlayer_ConfirmationDeclined_DoesNotPersistPlayerOrInventory()
    {
        var before = CountRows();
        SetupCreation();
        Confirm("creation of player [Integration Hero]", false);

        _management.CreatePlayer();

        // Also flush the original context to detect any accidentally staged inserts.
        _context.SaveChanges();
        using var db = NewContext();
        Assert.IsFalse(db.Players.Any(p => p.Name == "Integration Hero"));
        Assert.AreEqual(before, CountRows());
        _input.Verify(i => i.ConfirmAction("creation of player [Integration Hero]"), Times.Once);
    }

    [TestMethod]
    public void CreatePlayer_NumericInputCancelled_DoesNotPersistPlayerOrInventory()
    {
        var before = CountRows();
        SetupText("Enter player name", "Integration Hero");
        SetupArchetypeSelection("Select archetype for new player", _archetypeId);
        SetupText("Enter player's health", "120");
        SetupText("Enter player's gold", null);

        _management.CreatePlayer();

        _context.SaveChanges();
        Assert.AreEqual(before, CountRows());
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    #endregion

    #region Editing Tests

    [TestMethod]
    public void EditPlayer_Confirmed_PersistsUpdatedPlayerAndInventoryProperties()
    {
        var id = SeedPlayer();
        SetupEditChoices(id, 1, 2, 3, 5, 6, 7);
        SetupScalarEdits();
        Confirm(SavePrompt(id), true);

        _management.EditPlayer();

        // Read from a fresh context without flushing the original one.
        var actual = LoadPlayer(id);
        Assert.AreEqual("Modified Hero", actual.Name);
        Assert.AreEqual(250, actual.MaxHealth);
        Assert.AreEqual(5, actual.Level);
        Assert.AreEqual(500M, actual.Inventory.Gold);
        Assert.AreEqual(75M, actual.Inventory.Capacity);
        Assert.AreEqual(_archetypeId, actual.ArchetypeId);
        Assert.AreEqual(id, actual.Inventory.PlayerId);
    }

    [TestMethod]
    public void EditPlayer_ChangeArchetype_PersistsExistingRelationship()
    {
        var id = SeedPlayer();
        var before = CountRows();
        SetupEditChoices(id, 4, 7);
        SetupArchetypeSelection("Select a new archetype", _alternateArchetypeId);
        Confirm(SavePrompt(id), true);

        _management.EditPlayer();

        var actual = LoadPlayer(id);
        Assert.AreEqual(_alternateArchetypeId, actual.ArchetypeId);
        Assert.AreEqual(_alternateArchetypeId, actual.Archetype.Id);
        Assert.AreEqual("Integration Mage", actual.Archetype.Name);
        Assert.AreEqual(before, CountRows(), "Reassigning an archetype must not create a duplicate.");
    }

    [TestMethod]
    public void EditPlayer_Cancelled_DoesNotPersistChanges()
    {
        var id = SeedPlayer();
        var original = Snapshot(LoadPlayer(id));
        SetupEditChoices(id, 1, 2, 3, 4, 5, 6, 0);
        SetupScalarEdits();
        SetupArchetypeSelection("Select a new archetype", _alternateArchetypeId);
        Confirm(DiscardPrompt, true);

        _management.EditPlayer();

        Assert.AreEqual(original, Snapshot(LoadPlayer(id)));
        AssertNoPendingChanges();
    }

    [TestMethod]
    public void EditPlayer_Cancelled_SubsequentUnrelatedSaveDoesNotPersistChanges()
    {
        var id = SeedPlayer();
        var original = Snapshot(LoadPlayer(id));
        SetupEditChoices(id, 1, 2, 3, 4, 5, 6, 0);
        SetupScalarEdits();
        SetupArchetypeSelection("Select a new archetype", _alternateArchetypeId);
        Confirm(DiscardPrompt, true);

        _management.EditPlayer();

        // Simulate a later administrative write on the same context.
        // Do not clear the tracker or reload the player before this operation.
        var unrelated = CreateArchetype("Unrelated Integration Archetype", ArchetypeType.Hybrid);
        new ArchetypeDao(_context).AddArchetype(unrelated);

        using var db = NewContext();
        Assert.IsTrue(db.Archetypes.Any(a => a.Id == unrelated.Id), "The unrelated write must actually succeed.");
        Assert.AreEqual(original, Snapshot(LoadPlayer(id)),
            "An abandoned edit must never be persisted by a subsequent SaveChanges call.");
    }

    [TestMethod]
    public void EditPlayer_SaveDeclined_ThenDiscarded_DoesNotPersistChanges()
    {
        var id = SeedPlayer();
        var original = Snapshot(LoadPlayer(id));
        SetupEditChoices(id, 1, 5, 7, 0);
        SetupText("Enter new player name", "Modified Hero");
        SetupText("Enter new gold", "500");
        Confirm(SavePrompt(id), false);
        Confirm(DiscardPrompt, true);

        _management.EditPlayer();

        _context.SaveChanges();
        Assert.AreEqual(original, Snapshot(LoadPlayer(id)));
        _input.Verify(i => i.ConfirmAction(SavePrompt(id)), Times.Once);
        _input.Verify(i => i.ConfirmAction(DiscardPrompt), Times.Once);
    }

    [TestMethod]
    public void EditPlayer_DiscardDeclined_ThenSaved_PersistsStagedChanges()
    {
        var id = SeedPlayer();
        SetupEditChoices(id, 1, 0, 7);
        SetupText("Enter new player name", "Modified Hero");
        Confirm(DiscardPrompt, false);
        Confirm(SavePrompt(id), true);

        _management.EditPlayer();

        Assert.AreEqual("Modified Hero", LoadPlayer(id).Name);
    }

    [TestMethod]
    public void EditPlayer_FieldCancelled_PreservesPreviouslyStagedValue()
    {
        var id = SeedPlayer();
        SetupEditChoices(id, 1, 1, 7);
        _input.SetupSequence(i => i.ReadOptionalString("Enter new player name", null))
            .Returns("Modified Hero").Returns((string?)null);
        Confirm(SavePrompt(id), true);

        _management.EditPlayer();

        Assert.AreEqual("Modified Hero", LoadPlayer(id).Name);
    }

    [TestMethod]
    public void EditPlayer_ConfirmedZeroGold_PersistsZero()
    {
        var id = SeedPlayer();
        SetupEditChoices(id, 5, 7);
        SetupText("Enter new gold", "0");
        Confirm(SavePrompt(id), true);

        _management.EditPlayer();

        Assert.AreEqual(0M, LoadPlayer(id).Inventory.Gold);
    }

    #endregion

    #region Deletion Tests

    [TestMethod]
    public void DeletePlayer_Confirmed_RemovesPlayerAndInventoryButPreservesArchetype()
    {
        var id = SeedPlayer();
        var inventoryId = LoadPlayer(id).Inventory.Id;
        var before = CountRows();
        SetupPlayerSelection("Select a player to delete", id);
        Confirm(DeletePrompt(id), true);

        _management.DeletePlayer();

        using var db = NewContext();
        Assert.IsFalse(db.Players.Any(p => p.Id == id));
        Assert.IsFalse(db.Inventories.Any(i => i.Id == inventoryId));
        Assert.IsTrue(db.Archetypes.Any(a => a.Id == _archetypeId));
        Assert.AreEqual(before.Players - 1, db.Players.Count());
        Assert.AreEqual(before.Inventories - 1, db.Inventories.Count());
        Assert.AreEqual(before.Archetypes, db.Archetypes.Count());
    }

    [TestMethod]
    public void DeletePlayer_ConfirmationDeclined_PreservesPlayerAndInventory()
    {
        var id = SeedPlayer();
        var original = Snapshot(LoadPlayer(id));
        var before = CountRows();
        SetupPlayerSelection("Select a player to delete", id);
        Confirm(DeletePrompt(id), false);

        _management.DeletePlayer();

        _context.SaveChanges();
        Assert.AreEqual(original, Snapshot(LoadPlayer(id)));
        Assert.AreEqual(before, CountRows());
    }

    [TestMethod]
    public void DeletePlayer_SelectionCancelled_PreservesPlayerAndInventory()
    {
        var id = SeedPlayer();
        var original = Snapshot(LoadPlayer(id));
        SetupPlayerSelection("Select a player to delete", null);

        _management.DeletePlayer();

        _context.SaveChanges();
        Assert.AreEqual(original, Snapshot(LoadPlayer(id)));
        _input.Verify(i => i.ConfirmAction(It.IsAny<string>()), Times.Never);
    }

    #endregion

    #region Helpers

    private const string DiscardPrompt = "discarding unsaved changes to [Hero]";
    private static string SavePrompt(int id) => $"saving changes to player [Hero] (ID: {id})";
    private static string DeletePrompt(int id) => $"deletion of player [Hero] (ID: {id})";

    private GameContext NewContext() => new(_options);

    private int SeedPlayer()
    {
        var archetype = _context.Archetypes.Single(a => a.Id == _archetypeId);
        var player = CreatePlayer("Hero", archetype, CreateInventory(100));
        player.ArchetypeId = archetype.Id;
        player.MaxHealth = 100;
        player.Level = 1;
        _context.Players.Add(player);
        _context.SaveChanges();
        int id = player.Id;
        _context.ChangeTracker.Clear();
        return id;
    }

    private Player LoadPlayer(int id)
    {
        using var db = NewContext();
        return db.Players.AsNoTracking().Include(p => p.Archetype).Include(p => p.Inventory).Single(p => p.Id == id);
    }

    private (int Players, int Inventories, int Archetypes) CountRows()
    {
        using var db = NewContext();
        return (db.Players.Count(), db.Inventories.Count(), db.Archetypes.Count());
    }

    private static (string Name, int Health, int Level, int ArchetypeId, int InventoryId, decimal Gold, decimal Capacity) Snapshot(Player player) =>
        (player.Name, player.MaxHealth, player.Level, player.ArchetypeId, player.Inventory.Id, player.Inventory.Gold, player.Inventory.Capacity);

    private void AssertNoPendingChanges()
    {
        _context.ChangeTracker.DetectChanges();
        Assert.IsFalse(_context.ChangeTracker.Entries().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted),
            "Cancelling an edit must not leave pending entity changes in the shared context.");
    }

    private void SetupText(string prompt, string? value) =>
        _input.Setup(i => i.ReadOptionalString(prompt, null)).Returns(value);

    private void Confirm(string prompt, bool confirmed) =>
        _input.Setup(i => i.ConfirmAction(prompt)).Returns(confirmed);

    private void SetupPlayerSelection(string prompt, int? id) =>
        _input.Setup(i => i.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(), prompt,
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((List<Player> players, Func<Player, string> formatter, string message, Func<Player, ConsoleColor>? color) =>
                id.HasValue ? players.Single(p => p.Id == id.Value) : null);

    private void SetupArchetypeSelection(string prompt, int id) =>
        _input.Setup(i => i.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(), prompt,
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((List<Archetype> archetypes, Func<Archetype, string> formatter, string message, Func<Archetype, ConsoleColor>? color) =>
                archetypes.Single(a => a.Id == id));

    private void SetupCreation()
    {
        SetupText("Enter player name", "Integration Hero");
        SetupArchetypeSelection("Select archetype for new player", _archetypeId);
        SetupText("Enter player's health", "120");
        SetupText("Enter player's gold", "25");
        SetupText("Enter player's weight carrying capacity", "30");
    }

    private void SetupEditChoices(int id, params int[] choices)
    {
        SetupPlayerSelection("Select a player to edit", id);
        var sequence = _input.SetupSequence(i => i.ReadMenuChoice(7, true));
        foreach (var choice in choices)
            sequence.Returns(choice);
        sequence.Throws(new InvalidOperationException("Unexpected additional edit menu input."));
    }

    private void SetupScalarEdits()
    {
        SetupText("Enter new player name", "Modified Hero");
        SetupText("Enter new health", "250");
        SetupText("Enter new level", "5");
        SetupText("Enter new gold", "500");
        SetupText("Enter new inventory capacity", "75");
    }

    #endregion
}