using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao.PlayerDaoTests;

[TestClass]
public class CheckpointBoundaryRegressionTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private PlayerDao _dao = null!;

    private GameContext NewContext() => new(new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options);

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _context = NewContext();
        _context.Database.EnsureCreated();
        _dao = new PlayerDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private Player SeedPlayer(string name = "Hero", bool withWeapon = false)
    {
        var player = CreatePlayer(name, CreateArchetype(name + " Archetype", ArchetypeType.Martial), CreateInventory(100));
        if (withWeapon)
            player.Inventory.Items.Add(CreateItem(name + " sword", 1, 10, TestItemType.Weapon));

        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return _dao.GetPlayerByIdNoTracking(player.Id)!;
    }

    private Rune SeedRune()
    {
        var rune = CreateRune("Fire", 2, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon);
        _context.Runes.Add(rune);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return rune;
    }

    private decimal ReadGold(int playerId)
    {
        using var db = NewContext();
        return db.Inventories.AsNoTracking().Single(i => i.PlayerId == playerId).Gold;
    }

    [TestMethod]
    public void SavePlayerState_DirtyContext_DoesNotCommitEitherPlayerChangesAndAllowsRetry()
    {
        var player = SeedPlayer("Hero");
        var other = SeedPlayer("Other");
        var otherInventory = _context.Inventories.Single(i => i.PlayerId == other.Id);
        otherInventory.Gold = 55M;
        player.Inventory.Gold = 77M;

        Assert.ThrowsException<InvalidOperationException>(() => _dao.SavePlayerState(player));
        Assert.AreEqual(0, _context.ChangeTracker.Entries().Count());
        Assert.AreEqual(100M, ReadGold(player.Id));
        Assert.AreEqual(100M, ReadGold(other.Id));

        _dao.SavePlayerState(player);

        Assert.AreEqual(77M, ReadGold(player.Id));
        Assert.AreEqual(100M, ReadGold(other.Id));
    }

    [TestMethod]
    public void SavePlayerState_TrackedGameplayGraph_RejectsWithoutCommittingChanges()
    {
        var saved = SeedPlayer();
        var tracked = _dao.GetPlayerById(saved.Id)!;
        tracked.Inventory.Gold = 61M;

        Assert.ThrowsException<InvalidOperationException>(() => _dao.SavePlayerState(tracked));

        Assert.AreEqual(0, _context.ChangeTracker.Entries().Count());
        Assert.AreEqual(100M, ReadGold(saved.Id));

        var detached = _dao.GetPlayerByIdNoTracking(saved.Id)!;
        detached.Inventory.Gold = 61M;
        _dao.SavePlayerState(detached);
        Assert.AreEqual(61M, ReadGold(saved.Id));
    }

    [TestMethod]
    public void GetPlayerByIdNoTracking_WithoutPersistedInventory_ReportsInvalidGraph()
    {
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial);
        var player = new Player { Name = "Invalid hero", Archetype = archetype, Level = 1, MaxHealth = 25 };
        _context.Players.Add(player);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        Assert.ThrowsException<InventoryException>(() => _dao.GetPlayerByIdNoTracking(player.Id));
    }

    [TestMethod]
    public void SavePlayerState_MissingRuntimeInventory_RejectsWithoutChangingPlayer()
    {
        var player = SeedPlayer();
        player.Level = 5;
        player.Inventory = null!;

        Assert.ThrowsException<InventoryException>(() => _dao.SavePlayerState(player));

        using var db = NewContext();
        Assert.AreEqual(1, db.Players.Single().Level);
        Assert.AreEqual(100M, db.Inventories.Single().Gold);
    }

    [TestMethod]
    public void SavePlayerState_ExistingEquipmentOverReducedCapacity_RemainsPersistable()
    {
        var player = SeedPlayer(withWeapon: true);
        player.Inventory.Items.Single().Weight = 2M;
        player.Inventory.Capacity = 0M;
        player.Inventory.Gold = 0M;

        _dao.SavePlayerState(player);

        using var db = NewContext();
        Assert.AreEqual(0M, db.Inventories.Single().Gold);
        Assert.AreEqual(0M, db.Inventories.Single().Capacity);
        Assert.AreEqual(2M, db.Items.Single().Weight);
        Assert.AreEqual(player.Inventory.Id, db.Items.Single().InventoryId);
    }

    [TestMethod]
    public void SavePlayerState_ExistingCrossInventoryAttachment_RejectsCheckpointWithoutRepair()
    {
        var owner = SeedPlayer("Owner", withWeapon: true);
        var other = SeedPlayer("Other");
        var rune = SeedRune();
        var itemId = owner.Inventory.Items.Single().Id;

        // Simulate a pre-existing inconsistent row that is possible through raw SQL:
        // the attachment references a valid stack and a valid item, but different owners.
        _context.InventoryRunes.Add(new InventoryRune { InventoryId = other.Inventory.Id, RuneId = rune.Id, Tier = 1, Quantity = 1 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        _context.Database.ExecuteSqlInterpolated($"INSERT INTO EquippedRunes (InventoryId, RuneId, Tier, WeaponId) VALUES ({other.Inventory.Id}, {rune.Id}, {1}, {itemId})");

        // The detached snapshot was taken before the invalid relationship was inserted.
        owner.Inventory.Gold = 60M;
        Assert.ThrowsException<InventoryException>(() => _dao.SavePlayerState(owner));

        Assert.AreEqual(0, _context.ChangeTracker.Entries().Count());
        Assert.AreEqual(100M, ReadGold(owner.Id));
        using var db = NewContext();
        var attachment = db.EquippedRunes.AsNoTracking().Single();
        Assert.AreEqual(other.Inventory.Id, attachment.InventoryId);
        Assert.AreEqual(itemId, attachment.WeaponId);
        Assert.AreEqual(owner.Inventory.Id, db.Items.Single().InventoryId);
    }

    [TestMethod]
    public void SavePlayerState_ForeignPersistedAttachmentIdentity_RejectsEvenWithValidLocalStack()
    {
        var first = SeedPlayer("First", withWeapon: true);
        var second = SeedPlayer("Second", withWeapon: true);
        var rune = SeedRune();

        first.AddRune(rune, 1);
        second.AddRune(rune, 1);
        var firstWeapon = (Weapon)first.Inventory.Items.Single();
        var secondWeapon = (Weapon)second.Inventory.Items.Single();
        first.EquipRune(firstWeapon, first.Inventory.Runes.Single());
        second.EquipRune(secondWeapon, second.Inventory.Runes.Single());
        _dao.SavePlayerState(first);
        _dao.SavePlayerState(second);

        var originalAttachmentId = firstWeapon.EquippedRune!.Id;
        var foreignId = secondWeapon.EquippedRune!.Id;
        firstWeapon.EquippedRune!.Id = foreignId;
        first.Inventory.Gold = 43M;

        Assert.ThrowsException<InventoryException>(() => _dao.SavePlayerState(first));

        Assert.AreEqual(100M, ReadGold(first.Id));
        using var db = NewContext();
        Assert.AreEqual(2, db.EquippedRunes.Count());
        Assert.AreEqual(firstWeapon.Id, db.EquippedRunes.Single(e => e.Id == originalAttachmentId).WeaponId);
        Assert.AreEqual(secondWeapon.Id, db.EquippedRunes.Single(e => e.Id == foreignId).WeaponId);
    }

    [TestMethod]
    public void DeletePlayer_WithSharedIngredientDefinition_RemovesOnlyDeletedPlayersInventoryStack()
    {
        var first = SeedPlayer("First");
        var second = SeedPlayer("Second");
        var ingredient = CreateIngredient("Shared claw", ComponentType.MonsterPart);
        _context.Ingredients.Add(ingredient);
        _context.SaveChanges();
        _context.InventoryIngredients.AddRange(
            new InventoryIngredient { InventoryId = first.Inventory.Id, IngredientId = ingredient.Id, Quantity = 3 },
            new InventoryIngredient { InventoryId = second.Inventory.Id, IngredientId = ingredient.Id, Quantity = 5 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        _dao.DeletePlayer(first);

        using var db = NewContext();
        Assert.IsFalse(db.Players.Any(p => p.Id == first.Id));
        Assert.IsFalse(db.Inventories.Any(i => i.Id == first.Inventory.Id));
        Assert.IsFalse(db.InventoryIngredients.Any(i => i.InventoryId == first.Inventory.Id));
        Assert.IsTrue(db.Ingredients.Any(i => i.Id == ingredient.Id));
        Assert.IsTrue(db.Players.Any(p => p.Id == second.Id));
        Assert.AreEqual(5, db.InventoryIngredients.Single(i => i.InventoryId == second.Inventory.Id).Quantity);
    }

    [TestMethod]
    [DataRow("DeleteItemOwner")]
    [DataRow("DeleteStackOwner")]
    [DataRow("DeleteItem")]
    [DataRow("RemoveItem")]
    public void DeletionOperations_CrossInventoryAttachment_RejectWithoutChangingEitherOwner(string operation)
    {
        var owner = SeedPlayer("Owner", withWeapon: true);
        var other = SeedPlayer("Other");
        var rune = SeedRune();
        var weapon = owner.Inventory.Items.Single();

        _context.InventoryRunes.Add(new InventoryRune { InventoryId = other.Inventory.Id, RuneId = rune.Id, Tier = 1, Quantity = 1 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        _context.Database.ExecuteSqlInterpolated($"INSERT INTO EquippedRunes (InventoryId, RuneId, Tier, WeaponId) VALUES ({other.Inventory.Id}, {rune.Id}, {1}, {weapon.Id})");

        switch (operation)
        {
            case "DeleteItemOwner":
                Assert.ThrowsException<InvalidOperationException>(() => _dao.DeletePlayer(owner));
                break;
            case "DeleteStackOwner":
                Assert.ThrowsException<InvalidOperationException>(() => _dao.DeletePlayer(other));
                break;
            case "DeleteItem":
                Assert.ThrowsException<InvalidOperationException>(() => new ItemDao(_context).DeleteItem(weapon));
                break;
            case "RemoveItem":
                Assert.ThrowsException<InventoryException>(() => new InventoryDao(_context).RemoveItemFromInventory(owner.Id, weapon.Id));
                break;
            default:
                Assert.Fail("Unsupported fixture.");
                break;
        }

        Assert.AreEqual(0, _context.ChangeTracker.Entries().Count());
        using var db = NewContext();
        Assert.AreEqual(2, db.Players.Count());
        Assert.AreEqual(2, db.Inventories.Count());
        Assert.AreEqual(owner.Inventory.Id, db.Items.Single().InventoryId);
        Assert.AreEqual(1, db.InventoryRunes.Single().Quantity);
        var attachment = db.EquippedRunes.Single();
        Assert.AreEqual(other.Inventory.Id, attachment.InventoryId);
        Assert.AreEqual(weapon.Id, attachment.WeaponId);
        Assert.AreEqual(1, db.Runes.Count());
    }

    [TestMethod]
    public void SqlServerModel_GeneratesOwnershipCheckAndFilteredEquipmentIndexes()
    {
        // Model-only SQL generation: no live SQL Server connection is opened.
        using var db = new GameContext(new DbContextOptionsBuilder<GameContext>()
            .UseSqlServer("Server=localhost;Database=Step15EModelOnly;Integrated Security=True;TrustServerCertificate=True").Options);
        var ddl = db.Database.GenerateCreateScript();

        StringAssert.Contains(ddl, "CK_Item_AtMostOneOwner");
        StringAssert.Contains(ddl, "CK_EquippedRune_OneOwner");
        StringAssert.Contains(ddl, "IX_EquippedRunes_WeaponId");
        StringAssert.Contains(ddl, "IX_EquippedRunes_ArmorId");
        StringAssert.Contains(ddl, "WHERE [WeaponId] IS NOT NULL");
        StringAssert.Contains(ddl, "WHERE [ArmorId] IS NOT NULL");
    }
}
