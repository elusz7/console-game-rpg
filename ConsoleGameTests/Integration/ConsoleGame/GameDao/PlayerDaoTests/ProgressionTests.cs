using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Entities.Inventories;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao.PlayerDaoTests;

[TestClass]
public class PlayerProgressionTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private PlayerDao _playerDao = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options;

        _context = new GameContext(options);
        _context.Database.EnsureCreated();
        _playerDao = new PlayerDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static Player NewPlayer(string name = "Progression Test Player")
    {
        var archetype = CreateArchetype("Progression Test Warrior", ArchetypeType.Martial);
        var player = new Player { Name = name, Archetype = archetype };
        player.Initialize();
        return player;
    }

    private int SeedPlayer()
    {
        var player = NewPlayer();
        _playerDao.SavePlayerState(player);
        var id = player.Id;
        _context.ChangeTracker.Clear();
        return id;
    }

    private Player Reload(int playerId)
    {
        return _context.Players
            .AsNoTrackingWithIdentityResolution()
            .Include(p => p.Archetype)
            .Include(p => p.Inventory)
                .ThenInclude(i => i.Items)
            .Include(p => p.Inventory)
                .ThenInclude(i => i.Runes)
                    .ThenInclude(ir => ir.Rune)
            .Include(p => p.Inventory)
                .ThenInclude(i => i.Ingredients)
                    .ThenInclude(ii => ii.Ingredient)
            .Single(p => p.Id == playerId);
    }

    private Player SaveAndReload(Player player)
    {
        _playerDao.SavePlayerState(player);
        _context.ChangeTracker.Clear();
        return Reload(player.Id);
    }

    [TestMethod]
    public void SavePlayerState_NewPlayer_PersistsCompletePlayerGraph()
    {
        var player = NewPlayer("New Progression Player");
        player.Inventory.Gold = 125;
        player.Inventory.Capacity = 30M;

        _playerDao.SavePlayerState(player);
        var id = player.Id;
        _context.ChangeTracker.Clear();

        var saved = Reload(id);
        Assert.IsTrue(saved.Id > 0);
        Assert.AreEqual("New Progression Player", saved.Name);
        Assert.IsNotNull(saved.Archetype);
        Assert.AreEqual("Progression Test Warrior", saved.Archetype.Name);
        Assert.IsNotNull(saved.Inventory);
        Assert.IsTrue(saved.Inventory.Id > 0);
        Assert.AreEqual(saved.Id, saved.Inventory.PlayerId);
        Assert.AreEqual(player.Level, saved.Level);
        Assert.AreEqual(player.MaxHealth, saved.MaxHealth);
        Assert.AreEqual(125, saved.Inventory.Gold);
        Assert.AreEqual(30M, saved.Inventory.Capacity);
        Assert.AreEqual(1, _context.Players.AsNoTracking().Count(p => p.Id == id));
        Assert.AreEqual(1, _context.Inventories.AsNoTracking().Count(i => i.PlayerId == id));
    }

    [TestMethod]
    public void SavePlayerState_ExistingPlayer_UpdatesLevelAndMaxHealth()
    {
        var id = SeedPlayer();
        var player = Reload(id);
        player.Level = 7;
        player.MaxHealth = 180;

        var saved = SaveAndReload(player);

        Assert.AreEqual(7, saved.Level);
        Assert.AreEqual(180, saved.MaxHealth);
        Assert.AreEqual(1, _context.Players.AsNoTracking().Count(p => p.Id == id));
    }

    [TestMethod]
    public void SavePlayerState_GoldChanged_PersistsNewBalance()
    {
        var id = SeedPlayer();
        var player = Reload(id);
        player.Inventory.Gold = 475;
        player = SaveAndReload(player);
        Assert.AreEqual(475, player.AvailableGold());

        player.Inventory.Gold = 90;
        var saved = SaveAndReload(player);
        Assert.AreEqual(90, saved.Inventory.Gold);
        Assert.AreEqual(90, _context.Inventories.AsNoTracking()
            .Single(i => i.PlayerId == id).Gold);
    }

    [TestMethod]
    public void SavePlayerState_InventoryCapacityChanged_PersistsNewCapacity()
    {
        var id = SeedPlayer();
        var player = Reload(id);
        player.Inventory.Capacity = 45M;

        var saved = SaveAndReload(player);

        Assert.AreEqual(45M, saved.Inventory.Capacity);
        Assert.AreEqual(45M, _context.Inventories.AsNoTracking()
            .Single(i => i.PlayerId == id).Capacity);
    }

    [TestMethod]
    public void SavePlayerState_RepeatedSave_DoesNotDuplicatePlayer()
    {
        var id = SeedPlayer();
        var player = Reload(id);
        player.Level = 4;
        player.Inventory.Gold = 260;

        player = SaveAndReload(player);
        player = SaveAndReload(player);
        player = SaveAndReload(player);

        Assert.AreEqual(1, _context.Players.AsNoTracking().Count());
        Assert.AreEqual(1, _context.Inventories.AsNoTracking().Count());
        Assert.AreEqual(id, player.Id);
        Assert.AreEqual(4, player.Level);
        Assert.AreEqual(260, player.AvailableGold());
    }

    [TestMethod]
    public void SavePlayerState_SharedDefinitions_AreNotDuplicated()
    {
        var id = SeedPlayer();
        var rune = new WeaponRune
        {
            Name = "Shared Fire Rune",
            RuneType = "WeaponRune",
            Element = ElementType.Fire,
            Rarity = RarityLevel.Common,
            Power = 2,
            Duration = 3
        };
        var ingredient = CreateIngredient("Shared Monster Claw", ComponentType.MonsterPart);
        _context.Runes.Add(rune);
        _context.Ingredients.Add(ingredient);
        _context.SaveChanges();
        var runeId = rune.Id;
        var ingredientId = ingredient.Id;
        _context.ChangeTracker.Clear();

        var player = Reload(id);
        player.Inventory.Runes.Add(new InventoryRune
        {
            Inventory = player.Inventory,
            InventoryId = player.Inventory.Id,
            RuneId = runeId,
            Rune = _context.Runes.AsNoTracking().Single(r => r.Id == runeId),
            Tier = 1,
            Quantity = 3
        });
        player.Inventory.Ingredients.Add(new InventoryIngredient
        {
            Inventory = player.Inventory,
            InventoryId = player.Inventory.Id,
            IngredientId = ingredientId,
            Ingredient = _context.Ingredients.AsNoTracking().Single(i => i.Id == ingredientId),
            Quantity = 5
        });

        player = SaveAndReload(player);
        player = SaveAndReload(player);

        Assert.AreEqual(1, _context.Runes.AsNoTracking().Count(r => r.Id == runeId));
        Assert.AreEqual(1, _context.Ingredients.AsNoTracking().Count(i => i.Id == ingredientId));
        Assert.AreEqual(1, _context.InventoryRunes.AsNoTracking()
            .Count(r => r.InventoryId == player.Inventory.Id && r.RuneId == runeId && r.Tier == 1));
        Assert.AreEqual(1, _context.InventoryIngredients.AsNoTracking()
            .Count(i => i.InventoryId == player.Inventory.Id && i.IngredientId == ingredientId));
        Assert.AreEqual(3, player.Inventory.Runes.Single().Quantity);
        Assert.AreEqual(5, player.Inventory.Ingredients.Single().Quantity);
    }
}
