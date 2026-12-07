using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Gameplay;

/// <summary>
/// Real EF Core/SQLite, PlayerDao, CampaignService, FloorProgressionService,
/// and LootService; only floor generation and presentation dependencies are controlled.
/// A session's Floor is runtime state, so a resumed session explicitly reconstructs it.
/// </summary>
[TestClass]
public class CampaignLifecycleIntegrationTests
{
    private SqliteConnection _connection = null!;
    private GameContext _setupContext = null!;
    
    private readonly Mock<IRandomProvider> _randomProviderMock = new();

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _setupContext = NewContext();
        _setupContext.Database.EnsureCreated();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _setupContext.Dispose();
        _connection.Dispose();
    }

    private GameContext NewContext() => new(
        new DbContextOptionsBuilder<GameContext>()
            .UseSqlite(_connection)
            .Options);

    private int SeedPlayer()
    {
        var player = new Player
        {
            Name = "Campaign Lifecycle Player",
            Archetype = CreateArchetype("Lifecycle Warrior", ArchetypeType.Martial)
        };
        player.Initialize();
        player.Inventory.Gold = 100;
        new PlayerDao(_setupContext).SavePlayerState(player);
        _setupContext.ChangeTracker.Clear();
        return player.Id;
    }

    private int SeedIngredient()
    {
        var ingredient = CreateIngredient("Lifecycle Trophy", ComponentType.MonsterPart);
        _setupContext.Ingredients.Add(ingredient);
        _setupContext.SaveChanges();
        _setupContext.ChangeTracker.Clear();
        return ingredient.Id;
    }

    private static Floor CreateFloor(int level, bool metMerchant = false) => new(
        Mock.Of<IItemFactory>(), Mock.Of<IRandomProvider>())
    {
        Level = level,
        HasMetMerchant = metMerchant,
        Rooms = [new Room("Entrance", $"Entrance to floor {level}")]
    };

    private static GameSession StartSession(Player player, Floor floor)
    {
        player.CurrentHealth = player.MaxHealth; // Runtime-only on DAO reload.
        player.CurrentRoom = floor.GetEntrance();
        return new GameSession(player, floor, true);
    }

    private static CampaignService Campaign(PlayerDao dao) => new(
        new PlayerHelper(
            Mock.Of<IInputManager>(),
            Mock.Of<IOutputManager>(),
            dao,
            Mock.Of<IArchetypeDao>(), NullLogger<PlayerHelper>.Instance), NullLogger<CampaignService>.Instance);

    private (FloorProgressionService Service, Mock<IFloorFactory> Factory)
        Progression(GameContext context)
    {
        var factory = new Mock<IFloorFactory>();
        factory.Setup(f => f.CreateFloor(
                It.IsAny<int>(), true, false))
            .Returns((int level, bool _, bool _) => CreateFloor(level));

        _randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(0.0);
        
        var loot = new LootService(new MonsterDropDao(context), _randomProviderMock.Object, NullLogger<LootService>.Instance);
        return (new FloorProgressionService(factory.Object, loot, NullLogger<FloorProgressionService>.Instance), factory);
    }

    [TestMethod]
    public void Campaign_MultipleFloorsCheckpointQuitReloadContinue_PreservesProgress()
    {
        var playerId = SeedPlayer();
        var ingredientId = SeedIngredient();
        int savedLevel;
        decimal savedGold;
        int savedQuantity;

        // First play session: two successful floor transitions, with a checkpoint
        // after the first and a quit-save after the second.
        using (var gameplay = NewContext())
        {
            var dao = new PlayerDao(gameplay);
            var player = dao.GetPlayerByIdNoTracking(playerId)!;
            var ingredient = gameplay.Ingredients.AsNoTracking()
                .Single(i => i.Id == ingredientId);
            var session = StartSession(player, CreateFloor(player.Level, metMerchant: true));
            var (progression, factory) = Progression(gameplay);
            var originalInventory = player.Inventory;

            player.AddIngredient(ingredient, 2);
            progression.AdvanceToNextFloor(session, false);

            Assert.AreEqual(2, player.Level);
            Assert.AreEqual(2, session.CurrentFloor.Level);
            Assert.AreSame(session.CurrentFloor.GetEntrance(), player.CurrentRoom);
            Assert.IsTrue(session.CurrentFloor.HasMetMerchant);
            Assert.AreSame(originalInventory, player.Inventory);

            Campaign(dao).Checkpoint(session);

            progression.AdvanceToNextFloor(session, false);
            Assert.AreEqual(3, player.Level);
            Assert.AreEqual(3, session.CurrentFloor.Level);
            Assert.IsTrue(session.CurrentFloor.HasMetMerchant);

            player.AddIngredient(ingredient, 1);
            savedLevel = player.Level;
            savedGold = player.Inventory.Gold;
            savedQuantity = player.Inventory.Ingredients
                .Single(i => i.IngredientId == ingredientId).Quantity;
            Assert.AreEqual(3, savedQuantity);

            // Quit persists the latest state even without a second checkpoint.
            session.End(AdventureStatus.Quit);
            Campaign(dao).SaveIfCampaign(session);
            Assert.AreEqual(AdventureStatus.Quit, session.Status);
            factory.Verify(f => f.CreateFloor(2, true, false), Times.Once);
            factory.Verify(f => f.CreateFloor(3, true, false), Times.Once);
        }

        // A new EF context represents a restarted process. The floor is
        // reconstructed for the test; only player state comes from SQL.
        using (var restarted = NewContext())
        {
            var dao = new PlayerDao(restarted);
            var loaded = dao.GetPlayerByIdNoTracking(playerId)!;
            Assert.AreEqual(savedLevel, loaded.Level);
            Assert.AreEqual(savedGold, loaded.Inventory.Gold);
            Assert.AreEqual(savedQuantity, loaded.Inventory.Ingredients
                .Single(i => i.IngredientId == ingredientId).Quantity);

            var session = StartSession(loaded, CreateFloor(loaded.Level, metMerchant: true));
            Assert.AreEqual(AdventureStatus.Running, session.Status);
            var originalInventory = loaded.Inventory;
            var (progression, factory) = Progression(restarted);

            progression.AdvanceToNextFloor(session, false);
            Assert.AreEqual(savedLevel + 1, loaded.Level);
            Assert.AreEqual(savedLevel + 1, session.CurrentFloor.Level);
            Assert.AreSame(originalInventory, loaded.Inventory);
            Assert.IsTrue(session.CurrentFloor.HasMetMerchant);
            Assert.AreEqual(savedQuantity, loaded.Inventory.Ingredients
                .Single(i => i.IngredientId == ingredientId).Quantity);

            Campaign(dao).Checkpoint(session);
            savedLevel = loaded.Level;
            savedGold = loaded.Inventory.Gold;
            factory.Verify(f => f.CreateFloor(savedLevel, true, false), Times.Once);
        }

        using var verify = NewContext();
        var final = new PlayerDao(verify).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(4, final.Level);
        Assert.AreEqual(savedLevel, final.Level);
        Assert.AreEqual(savedGold, final.Inventory.Gold);
        Assert.AreEqual(3, final.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredientId).Quantity);
    }

    [TestMethod]
    public void Campaign_SecondFloorWithoutCheckpoint_DatabaseRemainsAtPriorCheckpoint()
    {
        var playerId = SeedPlayer();
        var ingredientId = SeedIngredient();

        using var gameplay = NewContext();
        var dao = new PlayerDao(gameplay);
        var player = dao.GetPlayerByIdNoTracking(playerId)!;
        var ingredient = gameplay.Ingredients.AsNoTracking()
            .Single(i => i.Id == ingredientId);
        var session = StartSession(player, CreateFloor(1));
        var (progression, _) = Progression(gameplay);

        progression.AdvanceToNextFloor(session, false);
        player.AddIngredient(ingredient, 2);
        Campaign(dao).Checkpoint(session);
        var checkpointGold = player.Inventory.Gold;

        progression.AdvanceToNextFloor(session, false);
        player.AddIngredient(ingredient, 3);
        Assert.AreEqual(3, player.Level);
        Assert.AreEqual(5, player.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredientId).Quantity);

        // The independent read must not observe unsaved runtime changes.
        using (var independent = NewContext())
        {
            var stored = new PlayerDao(independent).GetPlayerByIdNoTracking(playerId)!;
            Assert.AreEqual(2, stored.Level);
            Assert.AreEqual(checkpointGold, stored.Inventory.Gold);
            Assert.AreEqual(2, stored.Inventory.Ingredients
                .Single(i => i.IngredientId == ingredientId).Quantity);
        }

        session.End(AdventureStatus.Quit);
        Campaign(dao).SaveIfCampaign(session);

        using var finalContext = NewContext();
        var final = new PlayerDao(finalContext).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(3, final.Level);
        Assert.AreEqual(5, final.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredientId).Quantity);
        Assert.AreEqual(player.Inventory.Gold, final.Inventory.Gold);
    }

    [TestMethod]
    public void Campaign_FloorGenerationFailsThenRetries_DoesNotAwardExtraLevel()
    {
        var playerId = SeedPlayer();
        using var gameplay = NewContext();
        var dao = new PlayerDao(gameplay);
        var player = dao.GetPlayerByIdNoTracking(playerId)!;
        var currentFloor = CreateFloor(player.Level, metMerchant: true);
        var session = StartSession(player, currentFloor);
        var startingLevel = player.Level;
        var startingGold = player.Inventory.Gold;
        var originalRoom = player.CurrentRoom;
        var originalInventory = player.Inventory;

        var factory = new Mock<IFloorFactory>();
        var calls = 0;
        factory.Setup(f => f.CreateFloor(startingLevel + 1, true, false))
            .Returns(() =>
            {
                if (++calls == 1)
                    throw new InvalidOperationException("Simulated next-floor failure");
                return CreateFloor(startingLevel + 1);
            });
        var progression = new FloorProgressionService(
            factory.Object,
            new LootService(new MonsterDropDao(gameplay), _randomProviderMock.Object, NullLogger<LootService>.Instance), NullLogger<FloorProgressionService>.Instance);

        Assert.ThrowsException<InvalidOperationException>(
            () => progression.AdvanceToNextFloor(session, false));

        Assert.AreEqual(startingLevel, player.Level);
        Assert.AreEqual(startingGold, player.AvailableGold());
        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);

        progression.AdvanceToNextFloor(session, false);
        Assert.AreEqual(startingLevel + 1, player.Level);
        Assert.AreEqual(startingLevel + 1, session.CurrentFloor.Level);
        Assert.IsTrue(session.CurrentFloor.HasMetMerchant);
        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreEqual(2, calls);

        Campaign(dao).Checkpoint(session);
        using var independent = NewContext();
        var stored = new PlayerDao(independent).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(startingLevel + 1, stored.Level);
        Assert.AreEqual(player.Inventory.Gold, stored.Inventory.Gold);
    }
}
