using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Exceptions.Inventory;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao.PlayerDaoTests;

[TestClass]
public class PersistenceValidationTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private PlayerDao _dao = null!;
    private Rune _rune = null!;
    private Ingredient _ingredient = null!;

    private GameContext NewContext() => new(new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options);

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        _connection.Open();
        _context = NewContext();
        _context.Database.EnsureCreated();
        _dao = new PlayerDao(_context);
        _rune = CreateRune("Fire Rune", 2, ElementType.Fire, RarityLevel.Common, TestRuneType.Weapon);
        _ingredient = CreateIngredient("Claw", ComponentType.MonsterPart);
        _context.AddRange(_rune, _ingredient);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static Player NewPlayer(string name) => CreatePlayer(name, CreateArchetype(name + " Archetype", ArchetypeType.Martial), CreateInventory(100));

    private static Weapon NewWeapon(string name = "Sword") => new()
    {
        Name = name, Description = "Test sword", Weight = 1M, Value = 10M,
        AttackPower = 10, DamageType = DamageType.Martial, Durability = 50, RequiredLevel = 1
    };

    private Player SeedPlayer(string name = "Hero", bool withWeapon = false)
    {
        var player = NewPlayer(name);
        if (withWeapon)
            player.Inventory.AddItem(NewWeapon());
        _dao.AddPlayer(player);
        return _dao.GetPlayerByIdNoTracking(player.Id)!;
    }

    private Player ReadCommitted(int id)
    {
        using var verification = NewContext();
        return new PlayerDao(verification).GetPlayerByIdNoTracking(id)!;
    }

    private void Reject(Player player, int expectedItems = 0, int expectedRunes = 0, int expectedIngredients = 0)
    {
        player.Inventory.Gold = 73M;
        Assert.ThrowsException<InventoryException>(() => _dao.SavePlayerState(player));
        Assert.AreEqual(0, _context.ChangeTracker.Entries().Count());
        var saved = ReadCommitted(player.Id);
        Assert.AreEqual(100M, saved.Inventory.Gold);
        Assert.AreEqual(expectedItems, saved.Inventory.Items.Count);
        Assert.AreEqual(expectedRunes, saved.Inventory.Runes.Count);
        Assert.AreEqual(expectedIngredients, saved.Inventory.Ingredients.Count);
    }

    [TestMethod]
    public void SavePlayerState_DuplicateNewItemReference_RejectsWithoutAssigningIdentity()
    {
        var player = SeedPlayer();
        var weapon = NewWeapon();
        player.Inventory.AddItem(weapon);
        player.Inventory.Items.Add(weapon);

        Reject(player);
        Assert.AreEqual(0, weapon.Id);

        player.Inventory.Items.RemoveAt(1);
        _dao.SavePlayerState(player);
        Assert.IsTrue(weapon.Id > 0);
        Assert.AreEqual(1, ReadCommitted(player.Id).Inventory.Items.Count);
        Assert.AreEqual(73M, ReadCommitted(player.Id).Inventory.Gold);
    }

    [TestMethod]
    public void SavePlayerState_DuplicatePersistedItemIdentity_RejectsCheckpoint()
    {
        var player = SeedPlayer(withWeapon: true);
        var duplicate = NewWeapon("Duplicate");
        duplicate.Id = player.Inventory.Items.Single().Id;
        player.Inventory.Items.Add(duplicate);

        Reject(player, expectedItems: 1);
    }

    [TestMethod]
    public void SavePlayerState_UnknownPositiveItemId_DoesNotInsertOrDeleteItems()
    {
        var player = SeedPlayer(withWeapon: true);
        var originalId = player.Inventory.Items.Single().Id;
        player.Inventory.Items.Clear();
        var invalid = NewWeapon();
        invalid.Id = int.MaxValue;
        player.Inventory.Items.Add(invalid);

        Reject(player, expectedItems: 1);
        Assert.AreEqual(originalId, ReadCommitted(player.Id).Inventory.Items.Single().Id);
        Assert.AreEqual(int.MaxValue, invalid.Id);
    }

    [TestMethod]
    public void SavePlayerState_ForeignItemIdentity_RejectsEvenWhenNavigationIsAbsent()
    {
        var first = SeedPlayer("First");
        var second = SeedPlayer("Second", withWeapon: true);
        var foreignId = second.Inventory.Items.Single().Id;
        var foreign = NewWeapon();
        foreign.Id = foreignId;
        first.Inventory.Items.Add(foreign);

        Reject(first);
        Assert.AreEqual(foreignId, ReadCommitted(second.Id).Inventory.Items.Single().Id);
    }

    [TestMethod]
    public void SavePlayerState_ItemIdentityWithDifferentSubtype_RejectsCheckpoint()
    {
        var player = SeedPlayer(withWeapon: true);
        var id = player.Inventory.Items.Single().Id;
        player.Inventory.Items.Clear();
        player.Inventory.Items.Add(new Armor { Id = id, Name = "Wrong type", Description = "Test", Weight = 1M });

        Reject(player, expectedItems: 1);
        Assert.IsInstanceOfType<Weapon>(ReadCommitted(player.Id).Inventory.Items.Single());
    }

    [TestMethod]
    public void SavePlayerState_InventoryIdentityMismatch_RejectsCheckpoint()
    {
        var player = SeedPlayer();
        player.Inventory.Id += 1000;

        Reject(player);
    }

    [TestMethod]
    public void SavePlayerState_ItemWithMonsterOwner_RejectsCheckpoint()
    {
        var player = SeedPlayer();
        var weapon = NewWeapon();
        weapon.MonsterId = 9;
        player.Inventory.Items.Add(weapon);

        Reject(player);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SavePlayerState_NegativeBalance_RejectsCheckpoint(bool gold)
    {
        var player = SeedPlayer();
        if (gold)
            player.Inventory.Gold = -1M;
        else
            player.Inventory.Capacity = -1M;

        Assert.ThrowsException<InventoryException>(() => _dao.SavePlayerState(player));
        Assert.AreEqual(100M, ReadCommitted(player.Id).Inventory.Gold);
        Assert.AreEqual(10M, ReadCommitted(player.Id).Inventory.Capacity);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SavePlayerState_NegativeStackQuantity_DoesNotDeletePersistedStack(bool rune)
    {
        var player = SeedPlayer();
        player.AddRune(_rune, 1);
        player.AddIngredient(_ingredient, 1);
        _dao.SavePlayerState(player);

        if (rune)
            player.Inventory.Runes.Single().Quantity = -1;
        else
            player.Inventory.Ingredients.Single().Quantity = -1;

        Reject(player, expectedRunes: 1, expectedIngredients: 1);
        var saved = ReadCommitted(player.Id);
        Assert.AreEqual(1, saved.Inventory.Runes.Single().Quantity);
        Assert.AreEqual(1, saved.Inventory.Ingredients.Single().Quantity);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SavePlayerState_DuplicateStackKey_RejectsCheckpoint(bool rune)
    {
        var player = SeedPlayer();
        if (rune)
        {
            player.AddRune(_rune, 1);
            player.Inventory.Runes.Add(new InventoryRune { RuneId = _rune.Id, Rune = _rune, Tier = 1, Quantity = 1 });
        }
        else
        {
            player.AddIngredient(_ingredient, 1);
            player.Inventory.Ingredients.Add(new InventoryIngredient { IngredientId = _ingredient.Id, Ingredient = _ingredient, Quantity = 1 });
        }

        Reject(player);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(4)]
    public void SavePlayerState_InvalidRuneTier_RejectsCheckpoint(int tier)
    {
        var player = SeedPlayer();
        player.Inventory.Runes.Add(new InventoryRune { RuneId = _rune.Id, Rune = _rune, Tier = tier, Quantity = 1 });

        Reject(player);
    }

    [TestMethod]
    public void SavePlayerState_QuantityBelowAttachedCopies_RejectsCheckpoint()
    {
        var player = SeedPlayer(withWeapon: true);
        player.AddRune(_rune, 1);
        var stack = player.Inventory.Runes.Single();
        player.EquipRune((Weapon)player.Inventory.Items.Single(), stack);
        stack.Quantity = 0;

        Reject(player, expectedItems: 1);
    }

    [TestMethod]
    public void SavePlayerState_EquipmentPointsToRuneMissingFromStack_RejectsCheckpoint()
    {
        var player = SeedPlayer(withWeapon: true);
        player.AddRune(_rune, 1);
        var stack = player.Inventory.Runes.Single();
        player.EquipRune((Weapon)player.Inventory.Items.Single(), stack);
        stack.EquippedRunes.Clear();

        Reject(player, expectedItems: 1);
    }

    [TestMethod]
    public void SavePlayerState_StackPointsToEquipmentOutsideInventory_RejectsCheckpoint()
    {
        var player = SeedPlayer(withWeapon: true);
        player.AddRune(_rune, 1);
        player.EquipRune((Weapon)player.Inventory.Items.Single(), player.Inventory.Runes.Single());
        player.Inventory.Items.Clear();

        Reject(player, expectedItems: 1);
    }

    [TestMethod]
    public void SavePlayerState_ForgedAttachmentIdentity_RejectsCheckpoint()
    {
        var player = SeedPlayer(withWeapon: true);
        player.AddRune(_rune, 1);
        var weapon = (Weapon)player.Inventory.Items.Single();
        player.EquipRune(weapon, player.Inventory.Runes.Single());
        weapon.EquippedRune!.Id = int.MaxValue;

        Reject(player, expectedItems: 1);
    }

    [TestMethod]
    public void SavePlayerState_TwoEquippedWeapons_RejectsCheckpoint()
    {
        var player = SeedPlayer();
        var first = NewWeapon("First");
        var second = NewWeapon("Second");
        first.Equip();
        second.Equip();
        player.Inventory.AddItem(first);
        player.Inventory.AddItem(second);

        Reject(player);
    }

    [TestMethod]
    public void SavePlayerState_ZeroQuantityStacksAreRemovedAndCanBeSavedRepeatedly()
    {
        var player = SeedPlayer();
        player.AddRune(_rune, 1);
        player.AddIngredient(_ingredient, 1);
        _dao.SavePlayerState(player);
        player.Inventory.Runes.Single().Quantity = 0;
        player.Inventory.Ingredients.Single().Quantity = 0;

        _dao.SavePlayerState(player);
        _dao.SavePlayerState(player);

        Assert.AreEqual(0, ReadCommitted(player.Id).Inventory.Runes.Count);
        Assert.AreEqual(0, ReadCommitted(player.Id).Inventory.Ingredients.Count);
    }

    [TestMethod]
    public void AddPlayer_WithExistingDefinitionsAndRunedNewEquipment_DoesNotDuplicateDefinitions()
    {
        var player = NewPlayer("New hero");
        var weapon = NewWeapon();
        player.Inventory.AddItem(weapon);
        player.AddRune(_rune, 1);
        player.AddIngredient(_ingredient, 2);
        player.EquipRune(weapon, player.Inventory.Runes.Single());

        _dao.AddPlayer(player);
        _dao.SavePlayerState(player);

        Assert.IsTrue(player.Id > 0);
        Assert.IsTrue(weapon.Id > 0);
        Assert.IsTrue(weapon.EquippedRune!.Id > 0);
        var saved = ReadCommitted(player.Id);
        Assert.AreEqual(player.Inventory.Id, saved.Inventory.Id);
        Assert.AreEqual(weapon.Id, saved.Inventory.Items.Single().Id);
        Assert.AreEqual(1, saved.Inventory.Runes.Single().EquippedRunes.Count);
        Assert.AreEqual(2, saved.Inventory.Ingredients.Single().Quantity);
        using var verification = NewContext();
        Assert.AreEqual(1, verification.Runes.Count());
        Assert.AreEqual(1, verification.Ingredients.Count());
        Assert.AreEqual(1, verification.EquippedRunes.Count());
    }

    [TestMethod]
    public void AddPlayer_InvalidInitialGraph_LeavesPlayerAndInventoryUnpersisted()
    {
        var player = NewPlayer("Invalid hero");
        player.Inventory.Gold = -1M;

        Assert.ThrowsException<InventoryException>(() => _dao.AddPlayer(player));
        Assert.AreEqual(0, player.Id);
        Assert.AreEqual(0, player.Inventory.Id);
        using var verification = NewContext();
        Assert.AreEqual(0, verification.Players.Count());
        Assert.AreEqual(0, verification.Archetypes.Count());
    }

    [TestMethod]
    public void UpdateInventory_NegativeGold_RejectsAndPreservesPersistedBalance()
    {
        var player = SeedPlayer();
        player.Inventory.Gold = -1M;

        Assert.ThrowsException<InventoryException>(() => new InventoryDao(_context).UpdateInventory(player.Inventory));
        Assert.AreEqual(100M, ReadCommitted(player.Id).Inventory.Gold);
    }

    [TestMethod]
    public void AddPlayer_DatabaseFailure_DoesNotPublishInitialItemOrAttachmentIds()
    {
        var player = NewPlayer("Failed new hero");
        var weapon = NewWeapon();
        player.Inventory.AddItem(weapon);
        player.AddRune(_rune, 1);
        player.EquipRune(weapon, player.Inventory.Runes.Single());
        player.AddIngredient(new Ingredient { Id = int.MaxValue, Name = "Unknown", ComponentType = ComponentType.Core }, 1);

        Assert.ThrowsException<DbUpdateException>(() => _dao.AddPlayer(player));
        Assert.AreEqual(0, player.Id);
        Assert.AreEqual(0, player.Inventory.Id);
        Assert.AreEqual(0, weapon.Id);
        Assert.AreEqual(0, weapon.EquippedRune!.Id);
        using (var verification = NewContext())
        {
            Assert.AreEqual(0, verification.Players.Count());
            Assert.AreEqual(0, verification.Items.Count());
            Assert.AreEqual(0, verification.EquippedRunes.Count());
        }

        player.Inventory.Ingredients.Single().Quantity = 0;
        _dao.AddPlayer(player);
        Assert.IsTrue(player.Id > 0);
        Assert.IsTrue(weapon.Id > 0);
        Assert.IsTrue(weapon.EquippedRune!.Id > 0);
        Assert.AreEqual(1, ReadCommitted(player.Id).Inventory.Runes.Single().EquippedRunes.Count);
    }

    [TestMethod]
    public void SavePlayerState_RuneDefinitionTypeMismatch_RejectsCheckpoint()
    {
        var player = SeedPlayer();
        var wrong = new ArmorRune { Id = _rune.Id, Name = "Wrong CLR type", Power = 2 };
        player.AddRune(wrong, 1);

        Reject(player);
    }

    [TestMethod]
    public void SavePlayerState_DuplicateAttachmentReference_RejectsCheckpoint()
    {
        var player = SeedPlayer(withWeapon: true);
        player.AddRune(_rune, 1);
        var stack = player.Inventory.Runes.Single();
        stack.Quantity = 2;
        player.EquipRune((Weapon)player.Inventory.Items.Single(), stack);
        stack.EquippedRunes.Add(stack.EquippedRunes.Single());

        Reject(player, expectedItems: 1);
    }

    [TestMethod]
    public void SavePlayerState_TwoEquippedArmorInSameSlot_RejectsCheckpoint()
    {
        var player = SeedPlayer();
        for (int i = 0; i < 2; i++)
        {
            var armor = new Armor { Name = "Helmet " + i, Description = "Test", ArmorType = ArmorType.Head, Weight = 1M };
            armor.Equip();
            player.Inventory.AddItem(armor);
        }

        Reject(player);
    }

    [TestMethod]
    public void ItemDao_AddItemWithBothOwners_RejectsBeforePersistence()
    {
        var player = SeedPlayer();
        var weapon = NewWeapon();
        weapon.InventoryId = player.Inventory.Id;
        weapon.MonsterId = 99;

        Assert.ThrowsException<InvalidOperationException>(() => new ItemDao(_context).AddItem(weapon));
        Assert.AreEqual(0, weapon.Id);
        using var verification = NewContext();
        Assert.AreEqual(0, verification.Items.Count());
    }

    [TestMethod]
    public void SaveChanges_ItemWithBothOwnerForeignKeys_RejectsAtDatabase()
    {
        var player = SeedPlayer();
        var monster = CreateMonster("Monster", ThreatLevel.Low, DamageType.Martial, TestMonsterType.Common);
        _context.Monsters.Add(monster);
        _context.SaveChanges();

        var item = NewWeapon();
        item.InventoryId = player.Inventory.Id;
        item.MonsterId = monster.Id;
        _context.Items.Add(item);

        var exception = Assert.ThrowsException<DbUpdateException>(() => _context.SaveChanges());
        Assert.IsInstanceOfType<SqliteException>(exception.InnerException);
        Assert.AreEqual(275, ((SqliteException)exception.InnerException!).SqliteExtendedErrorCode);
        using var verification = NewContext();
        Assert.AreEqual(0, verification.Items.Count());
    }
}
