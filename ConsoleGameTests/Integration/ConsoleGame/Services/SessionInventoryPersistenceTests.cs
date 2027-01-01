using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Services;

/// <summary>
/// Cross-context regression tests: gameplay operates on the detached Player.Inventory,
/// and only an explicit campaign save changes persisted inventory.
/// </summary>
[TestClass]
public class SessionInventoryPersistenceTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private PlayerDao _playerDao = null!;

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _context = NewContext();
        _context.Database.EnsureCreated();
        _playerDao = new PlayerDao(_context);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    // Independently queries the database: no identity-map results from _context.
    private GameContext NewContext() => new(
        new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options);

    private int SeedPlayer()
    {
        var player = new Player
        {
            Name = "Session Inventory Player",
            Archetype = CreateArchetype("Session Inventory Warrior", ArchetypeType.Martial)
        };
        player.Initialize();
        _playerDao.SavePlayerState(player);
        _context.ChangeTracker.Clear();
        return player.Id;
    }

    private Player RuntimePlayer(int id)
    {
        _context.ChangeTracker.Clear();
        return _playerDao.GetPlayerByIdNoTracking(id)!;
    }

    private WeaponRune SeedRune(ElementType element = ElementType.Fire)
    {
        var rune = new WeaponRune
        {
            Name = $"{element} Session Rune",
            RuneType = "WeaponRune",
            Element = element,
            Rarity = RarityLevel.Common,
            Power = 2,
            Duration = 3
        };
        _context.Runes.Add(rune);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return rune;
    }

    private Ingredient SeedIngredient(string name = "Session Shard")
    {
        var ingredient = CreateIngredient(name, ComponentType.MonsterPart);
        _context.Ingredients.Add(ingredient);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return ingredient;
    }

    private Recipe SeedRecipe(WeaponRune rune, Ingredient ingredient, int requiredQuantity = 3)
    {
        // Use FK values only, so the seeded definitions aren't inserted twice.
        var recipe = new Recipe
        {
            Name = "Session Rune Recipe",
            RuneId = rune.Id,
            Ingredients = [new RecipeIngredient
            {
                IngredientId = ingredient.Id,
                Quantity = requiredQuantity
            }]
        };
        _context.Recipes.Add(recipe);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();
        return recipe;
    }

    private CraftingService Crafting() => new(
        new RuneDao(_context),
        new IngredientDao(_context),
        new RecipeDao(_context), NullLogger<CraftingService>.Instance);

    private static GameSession Session(Player player, bool campaign = true)
    {
        var floor = new Floor(Mock.Of<IRandomProvider>(), new Merchant(Mock.Of<IItemFactory>()))
        {
            Level = 1,
            Monsters = [],
            Rooms = [],
            Loot = []
        };
        return new GameSession(player, floor, campaign);
    }

    private CampaignService Campaign() => new(new PlayerHelper(
        Mock.Of<IInputManager>(),
        Mock.Of<IOutputManager>(),
        _playerDao,
        Mock.Of<IArchetypeDao>(), NullLogger<PlayerHelper>.Instance), NullLogger<CampaignService>.Instance);

    [TestMethod]
    public void CraftRune_DoesNotPersistInventoryUntilCheckpoint()
    {
        int playerId = SeedPlayer();
        var rune = SeedRune();
        var ingredient = SeedIngredient();
        var recipe = SeedRecipe(rune, ingredient);
        var player = RuntimePlayer(playerId);
        player.AddIngredient(ingredient, 5);
        _playerDao.SavePlayerState(player); // Persist the baseline ingredients.
        player = RuntimePlayer(playerId);

        Crafting().CraftRune(player, recipe.Id);

        Assert.AreEqual(2, player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);
        Assert.AreEqual(1, player.Inventory.Runes.Single(r => r.RuneId == rune.Id && r.Tier == 1).Quantity);

        using (var before = NewContext())
        {
            Assert.AreEqual(5, before.InventoryIngredients.AsNoTracking()
                .Single(i => i.InventoryId == player.Inventory.Id && i.IngredientId == ingredient.Id).Quantity);
            Assert.IsFalse(before.InventoryRunes.AsNoTracking()
                .Any(r => r.InventoryId == player.Inventory.Id && r.RuneId == rune.Id));
        }

        Campaign().Checkpoint(Session(player));
        using var after = NewContext();
        Assert.AreEqual(2, after.InventoryIngredients.AsNoTracking()
            .Single(i => i.InventoryId == player.Inventory.Id && i.IngredientId == ingredient.Id).Quantity);
        Assert.AreEqual(1, after.InventoryRunes.AsNoTracking()
            .Single(r => r.InventoryId == player.Inventory.Id && r.RuneId == rune.Id && r.Tier == 1).Quantity);
    }

    [TestMethod]
    public void FuseRune_DoesNotPersistInventoryUntilCheckpoint()
    {
        int playerId = SeedPlayer();
        var rune = SeedRune();
        var player = RuntimePlayer(playerId);
        for (int i = 0; i < 5; i++) player.AddRune(rune, 1);
        _playerDao.SavePlayerState(player);
        player = RuntimePlayer(playerId);

        Crafting().FuseRune(player, rune.Id, 1);

        Assert.AreEqual(2, player.Inventory.Runes.Single(r => r.RuneId == rune.Id && r.Tier == 1).Quantity);
        Assert.AreEqual(1, player.Inventory.Runes.Single(r => r.RuneId == rune.Id && r.Tier == 2).Quantity);
        using (var before = NewContext())
        {
            Assert.AreEqual(5, before.InventoryRunes.AsNoTracking()
                .Single(r => r.InventoryId == player.Inventory.Id && r.RuneId == rune.Id && r.Tier == 1).Quantity);
            Assert.IsFalse(before.InventoryRunes.AsNoTracking()
                .Any(r => r.InventoryId == player.Inventory.Id && r.RuneId == rune.Id && r.Tier == 2));
        }

        Campaign().Checkpoint(Session(player));
        using var after = NewContext();
        Assert.AreEqual(2, after.InventoryRunes.AsNoTracking()
            .Single(r => r.InventoryId == player.Inventory.Id && r.RuneId == rune.Id && r.Tier == 1).Quantity);
        Assert.AreEqual(1, after.InventoryRunes.AsNoTracking()
            .Single(r => r.InventoryId == player.Inventory.Id && r.RuneId == rune.Id && r.Tier == 2).Quantity);
    }

    [TestMethod]
    public void MerchantGift_UpdatesSessionInventoryWithoutSaving()
    {
        int playerId = SeedPlayer();
        var rune = SeedRune();
        var ingredient = SeedIngredient();
        SeedRecipe(rune, ingredient);
        var player = RuntimePlayer(playerId);
        var session = Session(player);

        var itemFactory = new Mock<IItemFactory>();
        itemFactory.Setup(f => f.GetMerchantGifts(It.IsAny<ArchetypeType>(), It.IsAny<int>()))
            .Returns([]);
        var random = new Mock<IRandomProvider>();
        random.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        var floor = new Floor(random.Object, new Merchant(itemFactory.Object))
        {
            Level = 1
        };
        session.SetCurrentFloor(floor);
        var merchant = new MerchantHelper(
            Mock.Of<IInputManager>(), Mock.Of<IOutputManager>(), random.Object,
            new RecipeDao(_context), NullLogger<MerchantHelper>.Instance);

        merchant.Meeting(session.CurrentFloor, session.Player);

        Assert.AreEqual(1, session.Player.Inventory.Runes.Single(r => r.RuneId == rune.Id).Quantity);
        Assert.AreEqual(1, session.Player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);
        using var db = NewContext();
        Assert.IsFalse(db.InventoryRunes.AsNoTracking().Any(r => r.InventoryId == player.Inventory.Id));
        Assert.IsFalse(db.InventoryIngredients.AsNoTracking().Any(i => i.InventoryId == player.Inventory.Id));
    }

    [TestMethod]
    public void LootMonster_UpdatesSessionInventoryWithoutSaving()
    {
        int playerId = SeedPlayer();
        var ingredient = SeedIngredient();
        var player = RuntimePlayer(playerId);
        var drop = new MonsterDrop
        {
            Element = ElementType.Fire,
            ThreatLevel = ThreatLevel.Low,
            IngredientId = ingredient.Id,
            DropRate = 100m
        };
        _context.MonsterDrops.Add(drop);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var monster = new Monster
        {
            Name = "Loot Test Monster",
            Level = 1,
            CurrentHealth = 0,
            Affinity = ElementType.Fire,
            AttackElement = ElementType.Fire,
            ThreatLevel = ThreatLevel.Low,
            Treasure = null
        };
        var session = Session(player);
        session.CurrentFloor.Monsters.Add(monster);
        var randomProviderMock = new Mock<IRandomProvider>();
        randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(0.0);
        var lootService = new LootService(new MonsterDropDao(_context), randomProviderMock.Object, NullLogger<LootService>.Instance);

        lootService.LootMonster(session, monster);

        Assert.AreEqual(1, session.Player.Inventory.Ingredients.Single(i => i.IngredientId == ingredient.Id).Quantity);
        using var db = NewContext();
        Assert.IsFalse(db.InventoryIngredients.AsNoTracking().Any(i => i.InventoryId == player.Inventory.Id));
    }

    [TestMethod]
    public void SavePlayerState_PersistsCurrentRuneAndIngredientQuantities()
    {
        int playerId = SeedPlayer();
        var rune = SeedRune();
        var ingredient = SeedIngredient();
        var player = RuntimePlayer(playerId);
        player.AddRune(rune, 1);
        player.AddIngredient(ingredient, 3);
        _playerDao.SavePlayerState(player);
        player = RuntimePlayer(playerId);

        player.AddRune(rune, 1);
        player.AddIngredient(ingredient, 4);
        _playerDao.SavePlayerState(player);

        using var db = NewContext();
        Assert.AreEqual(2, db.InventoryRunes.AsNoTracking()
            .Single(r => r.InventoryId == player.Inventory.Id && r.RuneId == rune.Id && r.Tier == 1).Quantity);
        Assert.AreEqual(7, db.InventoryIngredients.AsNoTracking()
            .Single(i => i.InventoryId == player.Inventory.Id && i.IngredientId == ingredient.Id).Quantity);
    }

    [TestMethod]
    public void LoadPlayer_RestoresEquippedRunes()
    {
        // This is an intentional regression test: in (9), GetPlayerByIdNoTracking
        // does not include InventoryRune.EquippedRunes and should fail until fixed.
        int playerId = SeedPlayer();
        var rune = SeedRune();
        var player = RuntimePlayer(playerId);
        var weapon = new Weapon
        {
            Name = "Saved Rune Weapon",
            Description = "Persisted test weapon",
            AttackPower = 10,
            DamageType = DamageType.Martial,
            Durability = 10,
            RequiredLevel = 1,
            Inventory = player.Inventory
        };
        player.Inventory.Items.Add(weapon);
        player.AddRune(rune, 1);
        var ownedRune = player.Inventory.Runes.Single(r => r.RuneId == rune.Id);
        player.EquipRune(weapon, ownedRune);
        _playerDao.SavePlayerState(player);

        using var independent = NewContext();
        var loaded = new PlayerDao(independent).GetPlayerByIdNoTracking(playerId)!;
        var loadedWeapon = loaded.Inventory.Items.OfType<Weapon>().Single();
        var loadedStack = loaded.Inventory.Runes.Single(r => r.RuneId == rune.Id);

        Assert.IsNotNull(loadedWeapon.EquippedRune,
            "Loading the session player must restore the equipped rune on the weapon.");
        Assert.AreEqual(rune.Id, loadedWeapon.EquippedRune.RuneId);
        Assert.AreEqual(1, loadedStack.EquippedRunes.Count);
        Assert.AreSame(loadedStack, loadedWeapon.EquippedRune.InventoryRune,
            "EquippedRune.InventoryRune must reference the inventory's loaded rune stack.");
    }

    [TestMethod]
    public void AdventureSession_InventoryChangesDoNotPersist()
    {
        int playerId = SeedPlayer();
        var rune = SeedRune();
        var ingredient = SeedIngredient();
        var player = RuntimePlayer(playerId);
        var session = Session(player, campaign: false);
        player.AddRune(rune, 1);
        player.AddIngredient(ingredient, 4);

        var campaign = Campaign();
        campaign.Checkpoint(session); // Should ignore an adventure checkpoint.
        session.End(ExplorationStatus.Quit);
        campaign.SaveIfCampaign(session); // Should ignore an adventure exit.

        Assert.AreEqual(1, player.Inventory.Runes.Count);
        Assert.AreEqual(1, player.Inventory.Ingredients.Count);
        using var db = NewContext();
        Assert.IsFalse(db.InventoryRunes.AsNoTracking().Any(r => r.InventoryId == player.Inventory.Id));
        Assert.IsFalse(db.InventoryIngredients.AsNoTracking().Any(i => i.InventoryId == player.Inventory.Id));
    }

    [TestMethod]
    public void CampaignCheckpoint_PersistsInventoryChanges()
    {
        int playerId = SeedPlayer();
        var rune = SeedRune();
        var ingredient = SeedIngredient();
        var player = RuntimePlayer(playerId);
        var session = Session(player, campaign: true);
        player.AddRune(rune, 1);
        player.AddIngredient(ingredient, 2);

        using (var before = NewContext())
        {
            Assert.IsFalse(before.InventoryRunes.AsNoTracking().Any(r => r.InventoryId == player.Inventory.Id));
            Assert.IsFalse(before.InventoryIngredients.AsNoTracking().Any(i => i.InventoryId == player.Inventory.Id));
        }

        Campaign().Checkpoint(session);

        using var after = NewContext();
        Assert.AreEqual(1, after.InventoryRunes.AsNoTracking()
            .Single(r => r.InventoryId == player.Inventory.Id && r.RuneId == rune.Id).Quantity);
        Assert.AreEqual(2, after.InventoryIngredients.AsNoTracking()
            .Single(i => i.InventoryId == player.Inventory.Id && i.IngredientId == ingredient.Id).Quantity);
    }
}
