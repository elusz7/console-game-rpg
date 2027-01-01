using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao;

/// <summary>Exercise actual relational write failures and retry using the same DAO/context.</summary>
[TestClass]
public class PersistenceMutationRecoveryTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;

    private GameContext NewContext() => new(new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options);

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _context = NewContext();
        _context.Database.EnsureCreated();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private Player SeedPlayer(string name)
    {
        var player = CreatePlayer(name, CreateArchetype(name + " Archetype", ArchetypeType.Martial), CreateInventory(100));
        _context.Players.Add(player);
        _context.SaveChanges();
        return player;
    }

    private void BlockWrite(string table, string operation)
    {
        // SQL identifiers come exclusively from the closed set of test-case constants.
        if (table is not ("InventoryRunes" or "InventoryIngredients" or "Items" or "Inventories") ||
            operation is not ("INSERT" or "UPDATE" or "DELETE"))
            throw new ArgumentException("Unexpected test trigger target.");

        using var command = _connection.CreateCommand();
        command.CommandText = $"CREATE TRIGGER RejectWrite BEFORE {operation} ON {table} BEGIN SELECT RAISE(ABORT, 'Injected write failure'); END;";
        command.ExecuteNonQuery();
    }

    private void AllowWrite() => _context.Database.ExecuteSqlRaw("DROP TRIGGER RejectWrite");

    private void AssertRejected(Action mutation)
    {
        var exception = Assert.ThrowsException<DbUpdateException>(mutation);
        Assert.IsInstanceOfType<SqliteException>(exception.InnerException);
        StringAssert.Contains(exception.InnerException!.Message, "Injected write failure");
        Assert.AreEqual(0, _context.ChangeTracker.Entries().Count(), "Failed mutations must discard their pending tracked state.");
    }

    private static string BlockedOperation(string operation) => operation switch
    {
        "Add" => "INSERT",
        "Increment" or "Update" => "UPDATE",
        "Zero" or "Remove" => "DELETE",
        _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };

    private static int? ExpectedQuantity(string operation) => operation switch
    {
        "Add" => 2,
        "Increment" => 5,
        "Update" => 4,
        "Zero" or "Remove" => null,
        _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };

    private void AssertRuneQuantity(int inventoryId, int runeId, int? expected)
    {
        using var db = NewContext();
        var actual = db.InventoryRunes.AsNoTracking()
            .Where(r => r.InventoryId == inventoryId && r.RuneId == runeId && r.Tier == 1)
            .Select(r => (int?)r.Quantity).SingleOrDefault();
        Assert.AreEqual(expected, actual);
    }

    private void AssertIngredientQuantity(int inventoryId, int ingredientId, int? expected)
    {
        using var db = NewContext();
        var actual = db.InventoryIngredients.AsNoTracking()
            .Where(r => r.InventoryId == inventoryId && r.IngredientId == ingredientId)
            .Select(r => (int?)r.Quantity).SingleOrDefault();
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    [DataRow("Add")]
    [DataRow("Increment")]
    [DataRow("Update")]
    [DataRow("Zero")]
    [DataRow("Remove")]
    public void RuneDao_DatabaseWriteFailure_ClearsFailedMutationAndAllowsRetry(string operation)
    {
        var player = SeedPlayer("Hero");
        var other = SeedPlayer("Other");
        var rune = CreateRune("Fire", 2, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon);
        _context.Runes.Add(rune);
        _context.SaveChanges();

        if (operation != "Add")
            _context.InventoryRunes.Add(new InventoryRune { InventoryId = player.Inventory.Id, RuneId = rune.Id, Tier = 1, Quantity = 3 });
        _context.InventoryRunes.Add(new InventoryRune { InventoryId = other.Inventory.Id, RuneId = rune.Id, Tier = 1, Quantity = 7 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var dao = new RuneDao(_context);
        void Mutate()
        {
            switch (operation)
            {
                case "Add":
                case "Increment":
                    dao.AddRuneToPlayer(rune.Id, player.Id, 1, 2);
                    break;
                case "Update":
                    dao.UpdatePlayerRuneQuantity(rune.Id, player.Id, 1, 4);
                    break;
                case "Zero":
                    dao.UpdatePlayerRuneQuantity(rune.Id, player.Id, 1, 0);
                    break;
                case "Remove":
                    dao.RemoveRuneFromPlayer(rune.Id, player.Id, 1);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        BlockWrite("InventoryRunes", BlockedOperation(operation));
        AssertRejected(Mutate);
        AssertRuneQuantity(player.Inventory.Id, rune.Id, operation == "Add" ? null : 3);
        AssertRuneQuantity(other.Inventory.Id, rune.Id, 7);

        AllowWrite();
        Mutate();

        AssertRuneQuantity(player.Inventory.Id, rune.Id, ExpectedQuantity(operation));
        AssertRuneQuantity(other.Inventory.Id, rune.Id, 7);
        using var verification = NewContext();
        Assert.AreEqual(1, verification.Runes.Count());
    }

    [TestMethod]
    [DataRow("Add")]
    [DataRow("Increment")]
    [DataRow("Update")]
    [DataRow("Zero")]
    [DataRow("Remove")]
    public void IngredientDao_DatabaseWriteFailure_ClearsFailedMutationAndAllowsRetry(string operation)
    {
        var player = SeedPlayer("Hero");
        var other = SeedPlayer("Other");
        var ingredient = CreateIngredient("Claw", ComponentType.MonsterPart);
        _context.Ingredients.Add(ingredient);
        _context.SaveChanges();

        if (operation != "Add")
            _context.InventoryIngredients.Add(new InventoryIngredient { InventoryId = player.Inventory.Id, IngredientId = ingredient.Id, Quantity = 3 });
        _context.InventoryIngredients.Add(new InventoryIngredient { InventoryId = other.Inventory.Id, IngredientId = ingredient.Id, Quantity = 7 });
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var dao = new IngredientDao(_context);
        void Mutate()
        {
            switch (operation)
            {
                case "Add":
                case "Increment":
                    dao.AddIngredientToPlayer(ingredient.Id, player.Id, 2);
                    break;
                case "Update":
                    dao.UpdatePlayerIngredientQuantity(ingredient.Id, player.Id, 4);
                    break;
                case "Zero":
                    dao.UpdatePlayerIngredientQuantity(ingredient.Id, player.Id, 0);
                    break;
                case "Remove":
                    dao.RemoveIngredientFromPlayer(ingredient.Id, player.Id);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(operation));
            }
        }

        BlockWrite("InventoryIngredients", BlockedOperation(operation));
        AssertRejected(Mutate);
        AssertIngredientQuantity(player.Inventory.Id, ingredient.Id, operation == "Add" ? null : 3);
        AssertIngredientQuantity(other.Inventory.Id, ingredient.Id, 7);

        AllowWrite();
        Mutate();

        AssertIngredientQuantity(player.Inventory.Id, ingredient.Id, ExpectedQuantity(operation));
        AssertIngredientQuantity(other.Inventory.Id, ingredient.Id, 7);
        using var verification = NewContext();
        Assert.AreEqual(1, verification.Ingredients.Count());
    }

    [TestMethod]
    public void InventoryDao_AddItemWriteFailure_PreservesUnownedItemAndRetriesOnce()
    {
        var player = SeedPlayer("Hero");
        var weapon = (Weapon)CreateItem("Sword", 1, 10, TestItemType.Weapon);
        weapon.Weight = 1M;
        weapon.Equip();
        _context.Items.Add(weapon);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var dao = new InventoryDao(_context);
        BlockWrite("Items", "UPDATE");
        AssertRejected(() => dao.AddItemToInventory(player.Id, weapon.Id));

        using (var db = NewContext())
        {
            var saved = db.Items.OfType<Weapon>().Single();
            Assert.IsNull(saved.InventoryId);
            Assert.IsTrue(saved.IsEquipped());
            Assert.AreEqual(100M, db.Inventories.Single().Gold);
        }

        AllowWrite();
        dao.AddItemToInventory(player.Id, weapon.Id);

        using var verification = NewContext();
        var persisted = verification.Items.OfType<Weapon>().Single();
        Assert.AreEqual(player.Inventory.Id, persisted.InventoryId);
        Assert.IsFalse(persisted.IsEquipped());
        Assert.AreEqual(100M, verification.Inventories.Single().Gold);
    }

    [TestMethod]
    public void InventoryDao_UpdateBalanceWriteFailure_PreservesBothScalarsAndAllowsRetry()
    {
        var player = SeedPlayer("Hero");
        _context.ChangeTracker.Clear();
        player.Inventory.Gold = 40M;
        player.Inventory.Capacity = 20M;

        var dao = new InventoryDao(_context);
        BlockWrite("Inventories", "UPDATE");
        AssertRejected(() => dao.UpdateInventory(player.Inventory));

        using (var db = NewContext())
        {
            var saved = db.Inventories.Single();
            Assert.AreEqual(100M, saved.Gold);
            Assert.AreEqual(10M, saved.Capacity);
        }

        AllowWrite();
        dao.UpdateInventory(player.Inventory);

        using var verification = NewContext();
        var persisted = verification.Inventories.Single();
        Assert.AreEqual(40M, persisted.Gold);
        Assert.AreEqual(20M, persisted.Capacity);
    }

    [TestMethod]
    public void ItemDao_AddWriteFailure_DoesNotPublishIdentityAndAllowsRetry()
    {
        var weapon = CreateItem("Sword", 1, 10, TestItemType.Weapon);
        var dao = new ItemDao(_context);
        BlockWrite("Items", "INSERT");

        AssertRejected(() => dao.AddItem(weapon));
        Assert.AreEqual(0, weapon.Id);
        using (var db = NewContext())
            Assert.AreEqual(0, db.Items.Count());

        AllowWrite();
        dao.AddItem(weapon);

        Assert.IsTrue(weapon.Id > 0);
        using var verification = NewContext();
        Assert.AreEqual(weapon.Id, verification.Items.Single().Id);
    }

    [TestMethod]
    public void ItemDao_UpdateWriteFailure_PreservesOriginalValuesAndAllowsRetry()
    {
        var weapon = (Weapon)CreateItem("Sword", 1, 10, TestItemType.Weapon);
        var dao = new ItemDao(_context);
        dao.AddItem(weapon);
        var originalPower = weapon.AttackPower;
        _context.ChangeTracker.Clear();
        weapon.Name = "Improved sword";
        weapon.AttackPower += 5;

        BlockWrite("Items", "UPDATE");
        AssertRejected(() => dao.UpdateItem(weapon));

        using (var db = NewContext())
        {
            var saved = db.Items.OfType<Weapon>().Single();
            Assert.AreEqual("Sword", saved.Name);
            Assert.AreEqual(originalPower, saved.AttackPower);
        }

        AllowWrite();
        dao.UpdateItem(weapon);

        using var verification = NewContext();
        var persisted = verification.Items.OfType<Weapon>().Single();
        Assert.AreEqual("Improved sword", persisted.Name);
        Assert.AreEqual(originalPower + 5, persisted.AttackPower);
        Assert.AreEqual(weapon.Id, persisted.Id);
    }
}
