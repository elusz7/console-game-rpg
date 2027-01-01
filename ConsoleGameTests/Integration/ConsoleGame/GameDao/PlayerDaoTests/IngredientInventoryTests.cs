using ConsoleGame.GameDao;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.GameDao.PlayerDaoTests;

[TestClass]
public class IngredientInventoryTests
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

    private int SeedPlayer()
    {
        var archetype = CreateArchetype("Ingredient Inventory Warrior", ArchetypeType.Martial);
        var player = new Player
        {
            Name = "Ingredient Inventory Test Player",
            Archetype = archetype
        };
        player.Initialize();

        _playerDao.SavePlayerState(player);
        var playerId = player.Id;
        _context.ChangeTracker.Clear();
        return playerId;
    }

    private int SeedIngredient(string name, ComponentType type = ComponentType.MonsterPart)
    {
        var ingredient = CreateIngredient(name, type);
        _context.Ingredients.Add(ingredient);
        _context.SaveChanges();
        var ingredientId = ingredient.Id;
        _context.ChangeTracker.Clear();
        return ingredientId;
    }

    private Player Reload(int playerId)
    {
        return _context.Players
            .AsNoTrackingWithIdentityResolution()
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

    private InventoryIngredient AddStack(Player player, int ingredientId, int quantity)
    {
        // Gameplay references a detached definition; the DAO resolves ownership
        // against the tracked database graph instead of attaching this object.
        var definition = _context.Ingredients.AsNoTracking()
            .Single(i => i.Id == ingredientId);

        var stack = new InventoryIngredient
        {
            Inventory = player.Inventory,
            InventoryId = player.Inventory.Id,
            IngredientId = ingredientId,
            Ingredient = definition,
            Quantity = quantity
        };

        player.Inventory.Ingredients.Add(stack);
        return stack;
    }

    [TestMethod]
    public void SavePlayerState_NewIngredient_PersistsAfterReload()
    {
        var playerId = SeedPlayer();
        var ingredientId = SeedIngredient("Monster Claw");
        var player = Reload(playerId);
        AddStack(player, ingredientId, quantity: 5);

        var saved = SaveAndReload(player);
        var owned = saved.Inventory.Ingredients.Single();

        Assert.AreEqual(ingredientId, owned.IngredientId);
        Assert.AreEqual(5, owned.Quantity);
        Assert.AreEqual("Monster Claw", owned.Ingredient.Name);
        Assert.AreEqual(ComponentType.MonsterPart, owned.Ingredient.ComponentType);
        Assert.AreEqual(1, _context.InventoryIngredients.AsNoTracking()
            .Count(i => i.InventoryId == saved.Inventory.Id));
    }

    [TestMethod]
    public void SavePlayerState_ExistingIngredient_UpdatesQuantity()
    {
        var playerId = SeedPlayer();
        var ingredientId = SeedIngredient("Monster Claw");
        var player = Reload(playerId);
        AddStack(player, ingredientId, quantity: 8);
        player = SaveAndReload(player);

        player.Inventory.Ingredients.Single().Quantity = 3;
        var saved = SaveAndReload(player);

        Assert.AreEqual(3, saved.Inventory.Ingredients.Single().Quantity);
        Assert.AreEqual(1, _context.InventoryIngredients.AsNoTracking()
            .Count(i => i.InventoryId == saved.Inventory.Id && i.IngredientId == ingredientId));
    }

    [TestMethod]
    public void SavePlayerState_IngredientQuantityZero_RemovesOwnershipRecord()
    {
        var playerId = SeedPlayer();
        var ingredientId = SeedIngredient("Monster Claw");
        var player = Reload(playerId);
        AddStack(player, ingredientId, quantity: 1);
        player = SaveAndReload(player);

        // Gameplay currently retains an owned stack when its quantity reaches zero.
        player.Inventory.Ingredients.Single().Quantity = 0;
        var saved = SaveAndReload(player);

        Assert.IsFalse(saved.Inventory.Ingredients.Any(i => i.IngredientId == ingredientId));
        Assert.AreEqual(0, _context.InventoryIngredients.AsNoTracking()
            .Count(i => i.InventoryId == saved.Inventory.Id && i.IngredientId == ingredientId));
        // Removing ownership must not delete the shared ingredient definition.
        Assert.IsTrue(_context.Ingredients.AsNoTracking().Any(i => i.Id == ingredientId));
    }

    [TestMethod]
    public void SavePlayerState_MultipleIngredients_PreservesIndividualQuantities()
    {
        var playerId = SeedPlayer();
        var clawId = SeedIngredient("Monster Claw", ComponentType.MonsterPart);
        var coreId = SeedIngredient("Monster Core", ComponentType.Core);
        var shardId = SeedIngredient("Monster Scale", ComponentType.MonsterPart);
        var player = Reload(playerId);
        AddStack(player, clawId, quantity: 2);
        AddStack(player, coreId, quantity: 7);
        AddStack(player, shardId, quantity: 4);

        var saved = SaveAndReload(player);
        var ingredients = saved.Inventory.Ingredients;

        Assert.AreEqual(3, ingredients.Count);
        Assert.AreEqual(2, ingredients.Single(i => i.IngredientId == clawId).Quantity);
        Assert.AreEqual(7, ingredients.Single(i => i.IngredientId == coreId).Quantity);
        Assert.AreEqual(4, ingredients.Single(i => i.IngredientId == shardId).Quantity);
        Assert.AreEqual("Monster Core", ingredients.Single(i => i.IngredientId == coreId).Ingredient.Name);
        Assert.AreEqual(3, _context.InventoryIngredients.AsNoTracking()
            .Count(i => i.InventoryId == saved.Inventory.Id));
    }

    [TestMethod]
    public void SavePlayerState_RepeatedSave_DoesNotDuplicateIngredients()
    {
        var playerId = SeedPlayer();
        var ingredientId = SeedIngredient("Monster Claw");
        var player = Reload(playerId);
        AddStack(player, ingredientId, quantity: 6);

        player = SaveAndReload(player);
        player = SaveAndReload(player);
        player = SaveAndReload(player);

        var rows = _context.InventoryIngredients.AsNoTracking()
            .Where(i => i.InventoryId == player.Inventory.Id && i.IngredientId == ingredientId)
            .ToList();

        Assert.AreEqual(1, rows.Count);
        Assert.AreEqual(6, rows.Single().Quantity);
        Assert.AreEqual(1, player.Inventory.Ingredients.Count);
    }
}
