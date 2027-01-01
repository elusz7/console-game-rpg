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
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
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
    private static readonly MonsterScalingOptions ScalingOptions = new(ArchetypeWeight: 0.50M);

    private static MonsterScalingProfileService CreateScalingService(GameContext context) =>
        new(new ArchetypeDao(context), ScalingOptions);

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
        var archetype = CreateArchetype("Lifecycle Warrior", ArchetypeType.Martial);
        archetype.IsCore = true;

        var player = new Player
        {
            Name = "Campaign Lifecycle Player",
            Archetype = archetype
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

    private static Floor CreateFloor(int level, bool metMerchant = false)
    {
        var merchant = new Merchant(Mock.Of<IItemFactory>())
        {
            HasMetMerchant = metMerchant
        };
        return new Floor(Mock.Of<IRandomProvider>(), merchant)
        {
            Level = level,
            Rooms = [new Room("Entrance", $"Entrance to floor {level}")]
        };
    }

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

    private (FloorProgressionService Service, Mock<IFloorFactory> Factory, MonsterScalingProfileService ScalingService)
        Progression(GameContext context)
    {
        var factory = new Mock<IFloorFactory>();

        factory.Setup(f => f.CreateFloor(It.IsAny<int>(), true, false, It.IsAny<MonsterScalingProfile>()))
            .Returns((int level, bool _, bool _, MonsterScalingProfile _) => CreateFloor(level));

        _randomProviderMock.Setup(r => r.NextDouble()).Returns(0.0);

        var loot = new LootService(new MonsterDropDao(context), _randomProviderMock.Object,
            NullLogger<LootService>.Instance);
        var scalingService = CreateScalingService(context);

        return (
            new FloorProgressionService(factory.Object, loot, NullLogger<FloorProgressionService>.Instance,
                scalingService), factory, scalingService);
    }

    [TestMethod]
    public void Campaign_MultipleFloorsCheckpointQuitReloadContinue_PreservesProgress()
    {
        var playerId = SeedPlayer();
        var ingredientId = SeedIngredient();
        int savedLevel;
        decimal savedGold;
        int savedQuantity;
        MonsterScalingProfile savedScalingProfile;

        // First play session: two successful floor transitions, with a checkpoint
        // after the first and a quit-save after the second.
        using (var gameplay = NewContext())
        {
            var dao = new PlayerDao(gameplay);
            var player = dao.GetPlayerByIdNoTracking(playerId)!;
            var ingredient = gameplay.Ingredients.AsNoTracking().Single(i => i.Id == ingredientId);
            var session = StartSession(player, CreateFloor(player.Level, metMerchant: true));
            var (progression, factory, scalingService) = Progression(gameplay);
            var originalInventory = player.Inventory;

            player.AddIngredient(ingredient, 2);

            var levelTwoProfile = scalingService.CreateProfileAtLevel(player, 2);
            var rawLevelTwoProfile = MonsterScalingProfileHelper.FromPlayerAtLevel(player, 2);

            progression.AdvanceToNextFloor(session, false);

            Assert.AreEqual(levelTwoProfile, scalingService.CreateProfile(player));
            Assert.AreEqual(rawLevelTwoProfile, MonsterScalingProfileHelper.FromPlayer(player));

            Assert.AreEqual(2, player.Level);
            Assert.AreEqual(2, session.CurrentFloor.Level);
            Assert.AreSame(session.CurrentFloor.GetEntrance(), player.CurrentRoom);
            Assert.IsTrue(session.CurrentFloor.Merchant.HasMetMerchant);
            Assert.AreSame(originalInventory, player.Inventory);

            Campaign(dao).Checkpoint(session);

            var levelThreeProfile = scalingService.CreateProfileAtLevel(player, 3);
            var rawLevelThreeProfile = MonsterScalingProfileHelper.FromPlayerAtLevel(player, 3);

            progression.AdvanceToNextFloor(session, false);

            Assert.AreEqual(levelThreeProfile, scalingService.CreateProfile(player));
            Assert.AreEqual(rawLevelThreeProfile, MonsterScalingProfileHelper.FromPlayer(player));

            Assert.AreEqual(3, player.Level);
            Assert.AreEqual(3, session.CurrentFloor.Level);
            Assert.IsTrue(session.CurrentFloor.Merchant.HasMetMerchant);

            player.AddIngredient(ingredient, 1);

            savedLevel = player.Level;
            savedGold = player.Inventory.Gold;
            savedQuantity = player.Inventory.Ingredients.Single(i => i.IngredientId == ingredientId).Quantity;
            savedScalingProfile = scalingService.CreateProfile(player);

            Assert.AreEqual(3, savedQuantity);

            // Quit persists the latest state even without a second checkpoint.
            session.End(ExplorationStatus.Quit);
            Campaign(dao).SaveIfCampaign(session);

            Assert.AreEqual(ExplorationStatus.Quit, session.Status);

            factory.Verify(f => f.CreateFloor(2, true, false, levelTwoProfile), Times.Once);
            factory.Verify(f => f.CreateFloor(3, true, false, levelThreeProfile), Times.Once);
            factory.VerifyNoOtherCalls();
        }

        // A new EF context represents a restarted process. The floor is
        // reconstructed for the test; only player state comes from SQL.
        using (var restarted = NewContext())
        {
            var dao = new PlayerDao(restarted);
            var loaded = dao.GetPlayerByIdNoTracking(playerId)!;

            Assert.AreEqual(savedLevel, loaded.Level);
            Assert.AreEqual(savedGold, loaded.Inventory.Gold);
            Assert.AreEqual(savedQuantity,
                loaded.Inventory.Ingredients.Single(i => i.IngredientId == ingredientId).Quantity);

            var session = StartSession(loaded, CreateFloor(loaded.Level, metMerchant: true));

            Assert.AreEqual(ExplorationStatus.Running, session.Status);

            var originalInventory = loaded.Inventory;
            var (progression, factory, scalingService) = Progression(restarted);

            Assert.AreEqual(savedScalingProfile, scalingService.CreateProfile(loaded),
                "Reloaded player did not reconstruct the saved normalized scaling profile.");

            var resumedProfile = scalingService.CreateProfileAtLevel(loaded, savedLevel + 1);
            var rawResumedProfile = MonsterScalingProfileHelper.FromPlayerAtLevel(loaded, savedLevel + 1);

            progression.AdvanceToNextFloor(session, false);

            Assert.AreEqual(resumedProfile, scalingService.CreateProfile(loaded));
            Assert.AreEqual(rawResumedProfile, MonsterScalingProfileHelper.FromPlayer(loaded));

            Assert.AreEqual(savedLevel + 1, loaded.Level);
            Assert.AreEqual(savedLevel + 1, session.CurrentFloor.Level);
            Assert.AreSame(originalInventory, loaded.Inventory);
            Assert.IsTrue(session.CurrentFloor.Merchant.HasMetMerchant);
            Assert.AreEqual(savedQuantity,
                loaded.Inventory.Ingredients.Single(i => i.IngredientId == ingredientId).Quantity);

            Campaign(dao).Checkpoint(session);

            savedLevel = loaded.Level;
            savedGold = loaded.Inventory.Gold;
            savedScalingProfile = scalingService.CreateProfile(loaded);

            factory.Verify(f => f.CreateFloor(savedLevel, true, false, resumedProfile), Times.Once);
            factory.VerifyNoOtherCalls();
        }

        using var verify = NewContext();

        var final = new PlayerDao(verify).GetPlayerByIdNoTracking(playerId)!;
        var finalScalingService = CreateScalingService(verify);

        Assert.AreEqual(4, final.Level);
        Assert.AreEqual(savedLevel, final.Level);
        Assert.AreEqual(savedGold, final.Inventory.Gold);
        Assert.AreEqual(3, final.Inventory.Ingredients.Single(i => i.IngredientId == ingredientId).Quantity);

        Assert.AreEqual(savedScalingProfile, finalScalingService.CreateProfile(final),
            "Final checkpoint did not reconstruct the expected normalized scaling profile.");
    }

    [TestMethod]
    public void Campaign_SecondFloorWithoutCheckpoint_DatabaseRemainsAtPriorCheckpoint()
    {
        var playerId = SeedPlayer();
        var ingredientId = SeedIngredient();

        using var gameplay = NewContext();

        var dao = new PlayerDao(gameplay);
        var player = dao.GetPlayerByIdNoTracking(playerId)!;
        var ingredient = gameplay.Ingredients.AsNoTracking().Single(i => i.Id == ingredientId);
        var session = StartSession(player, CreateFloor(1));
        var (progression, _, scalingService) = Progression(gameplay);

        progression.AdvanceToNextFloor(session, false);

        player.AddIngredient(ingredient, 2);

        Campaign(dao).Checkpoint(session);

        var checkpointGold = player.Inventory.Gold;
        var checkpointProfile = scalingService.CreateProfile(player);

        progression.AdvanceToNextFloor(session, false);

        player.AddIngredient(ingredient, 3);

        var currentProfile = scalingService.CreateProfile(player);

        Assert.AreEqual(3, player.Level);
        Assert.AreEqual(5, player.Inventory.Ingredients.Single(i => i.IngredientId == ingredientId).Quantity);

        // The independent read must not observe unsaved runtime changes.
        using (var independent = NewContext())
        {
            var stored = new PlayerDao(independent).GetPlayerByIdNoTracking(playerId)!;
            var independentScalingService = CreateScalingService(independent);

            Assert.AreEqual(2, stored.Level);
            Assert.AreEqual(checkpointGold, stored.Inventory.Gold);
            Assert.AreEqual(2, stored.Inventory.Ingredients.Single(i => i.IngredientId == ingredientId).Quantity);

            Assert.AreEqual(checkpointProfile, independentScalingService.CreateProfile(stored),
                "Unsaved level progression affected the persisted player's scaling profile.");
        }

        session.End(ExplorationStatus.Quit);
        Campaign(dao).SaveIfCampaign(session);

        using var finalContext = NewContext();

        var final = new PlayerDao(finalContext).GetPlayerByIdNoTracking(playerId)!;
        var finalScalingService = CreateScalingService(finalContext);

        Assert.AreEqual(3, final.Level);
        Assert.AreEqual(5, final.Inventory.Ingredients.Single(i => i.IngredientId == ingredientId).Quantity);
        Assert.AreEqual(player.Inventory.Gold, final.Inventory.Gold);

        Assert.AreEqual(currentProfile, finalScalingService.CreateProfile(final),
            "Terminal save did not reconstruct the latest normalized scaling profile.");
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

        var scalingService = CreateScalingService(gameplay);

        var startingLevel = player.Level;
        var startingGold = player.Inventory.Gold;
        var startingMaxHealth = player.MaxHealth;
        var startingHealth = player.CurrentHealth;
        var startingCapacity = player.Inventory.Capacity;

        var originalRoom = player.CurrentRoom;
        var originalInventory = player.Inventory;

        var startingProfile = scalingService.CreateProfile(player);
        var expectedProfile = scalingService.CreateProfileAtLevel(player, startingLevel + 1);

        var startingRawProfile = MonsterScalingProfileHelper.FromPlayer(player);
        var expectedRawProfile = MonsterScalingProfileHelper.FromPlayerAtLevel(player, startingLevel + 1);

        var factory = new Mock<IFloorFactory>();
        var calls = 0;

        var receivedProfiles = new List<MonsterScalingProfile>();

        factory.Setup(f => f.CreateFloor(startingLevel + 1, true, false, It.IsAny<MonsterScalingProfile>()))
            .Returns((int level, bool _, bool _, MonsterScalingProfile profile) =>
            {
                receivedProfiles.Add(profile);

                // Floor generation must receive the next-level reference without
                // advancing the runtime player before generation succeeds.
                Assert.AreEqual(startingLevel, player.Level);
                Assert.AreEqual(startingProfile, scalingService.CreateProfile(player));

                if (++calls == 1)
                    throw new InvalidOperationException("Simulated next-floor failure");

                return CreateFloor(level);
            });

        var progression = new FloorProgressionService(
            factory.Object,
            new LootService(new MonsterDropDao(gameplay), _randomProviderMock.Object, NullLogger<LootService>.Instance),
            NullLogger<FloorProgressionService>.Instance,
            scalingService);

        // First attempt fails during floor generation.
        Assert.ThrowsException<InvalidOperationException>(() => progression.AdvanceToNextFloor(session, false));

        Assert.AreEqual(startingLevel, player.Level);
        Assert.AreEqual(startingGold, player.AvailableGold());
        Assert.AreEqual(startingMaxHealth, player.MaxHealth);
        Assert.AreEqual(startingHealth, player.CurrentHealth);
        Assert.AreEqual(startingCapacity, player.Inventory.Capacity);

        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(originalRoom, player.CurrentRoom);
        Assert.AreSame(originalInventory, player.Inventory);

        Assert.AreEqual(startingProfile, scalingService.CreateProfile(player),
            "Failed floor generation changed the player's normalized scaling profile.");

        Assert.AreEqual(startingRawProfile, MonsterScalingProfileHelper.FromPlayer(player),
            "Failed floor generation changed the player's raw scaling profile.");

        Assert.AreEqual(1, calls);
        Assert.AreEqual(1, receivedProfiles.Count);
        Assert.AreEqual(expectedProfile, receivedProfiles[0]);

        // Retry the same transition successfully.
        progression.AdvanceToNextFloor(session, false);

        Assert.AreEqual(startingLevel + 1, player.Level);
        Assert.AreEqual(startingLevel + 1, session.CurrentFloor.Level);
        Assert.IsTrue(session.CurrentFloor.Merchant.HasMetMerchant);

        Assert.AreSame(originalInventory, player.Inventory);
        Assert.AreSame(session.CurrentFloor.GetEntrance(), player.CurrentRoom);

        Assert.AreEqual(2, calls);
        Assert.AreEqual(2, receivedProfiles.Count);

        Assert.AreEqual(expectedProfile, receivedProfiles[1]);

        Assert.AreEqual(receivedProfiles[0], receivedProfiles[1],
            "Retry generated a different projected normalized scaling profile.");

        Assert.AreEqual(expectedProfile, scalingService.CreateProfile(player),
            "Successful advancement did not produce the projected normalized scaling profile.");

        Assert.AreEqual(expectedRawProfile, MonsterScalingProfileHelper.FromPlayer(player),
            "Successful advancement did not produce the projected raw scaling profile.");

        factory.Verify(f => f.CreateFloor(startingLevel + 1, true, false, expectedProfile), Times.Exactly(2));
        factory.VerifyNoOtherCalls();

        Campaign(dao).Checkpoint(session);

        using var independent = NewContext();

        var stored = new PlayerDao(independent).GetPlayerByIdNoTracking(playerId)!;
        var independentScalingService = CreateScalingService(independent);

        Assert.AreEqual(startingLevel + 1, stored.Level);
        Assert.AreEqual(player.Inventory.Gold, stored.Inventory.Gold);
        Assert.AreEqual(player.MaxHealth, stored.MaxHealth);
        Assert.AreEqual(player.Inventory.Capacity, stored.Inventory.Capacity);

        Assert.AreEqual(expectedProfile, independentScalingService.CreateProfile(stored),
            "Reloaded player did not reconstruct the expected normalized scaling reference.");

        Assert.AreEqual(expectedRawProfile, MonsterScalingProfileHelper.FromPlayer(stored),
            "Reloaded player did not reconstruct the expected raw scaling reference.");
    }
}