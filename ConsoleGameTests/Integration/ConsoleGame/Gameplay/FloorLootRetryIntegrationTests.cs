using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Gameplay;

[TestClass]
public class FloorLootRetryIntegrationTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private static readonly MonsterScalingOptions ScalingOptions = new(ArchetypeWeight: 0.50M);

    [TestInitialize]
    public void Initialize()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _context = new GameContext(
            new DbContextOptionsBuilder<GameContext>()
                .UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    private static Floor CreateFloor(int level)
    {
        var floor = new Floor(
            Mock.Of<IRandomProvider>(), new Merchant(Mock.Of<IItemFactory>()))
        {
            Level = level,
            Rooms = [new Room("Entrance", "Entrance room")]
        };
        return floor;
    }

    [TestMethod]
    public void AdvanceFloor_FirstLootSucceedsSecondFails_RetryDoesNotDuplicateLootOrLevel()
    {
        // Two real database drop definitions, each with guaranteed probability.
        var nature = CreateIngredient("Retry Nature Part", ComponentType.MonsterPart);
        var fire = CreateIngredient("Retry Fire Part", ComponentType.MonsterPart);

        _context.Ingredients.AddRange(nature, fire);
        _context.SaveChanges();

        _context.MonsterDrops.AddRange(
            new MonsterDrop
            {
                Element = ElementType.Nature,
                ThreatLevel = ThreatLevel.Low,
                IngredientId = nature.Id,
                DropRate = 100m
            },
            new MonsterDrop
            {
                Element = ElementType.Fire,
                ThreatLevel = ThreatLevel.Low,
                IngredientId = fire.Id,
                DropRate = 100m
            });

        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var archetype = CreateArchetype("Floor Retry Warrior", ArchetypeType.Martial);
        archetype.IsCore = true;

        var referenceArchetype = CreateArchetype("Floor Retry Reference", ArchetypeType.Martial);
        referenceArchetype.IsCore = true;
        referenceArchetype.HealthBase = archetype.HealthBase + 10;
        referenceArchetype.AttackBonus = archetype.AttackBonus + 10;

        _context.Archetypes.AddRange(archetype, referenceArchetype);
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var player = new Player
        {
            Name = "Floor Retry Player",
            ArchetypeId = archetype.Id,
            Archetype = archetype.CreateRuntimeArchetype(1)
        };

        player.Initialize();
        player.AddIngredient(fire, 1);

        var fireStack = player.Inventory.Ingredients.Single(i => i.IngredientId == fire.Id);
        fireStack.Quantity = int.MaxValue;

        var currentFloor = CreateFloor(player.Level);

        var natureMonster = new Monster
        {
            Name = "Nature Monster",
            Level = 1,
            CurrentHealth = 0,
            Affinity = ElementType.Nature,
            AttackElement = ElementType.Nature,
            ThreatLevel = ThreatLevel.Low
        };

        var fireMonster = new Monster
        {
            Name = "Fire Monster",
            Level = 1,
            CurrentHealth = 0,
            Affinity = ElementType.Fire,
            AttackElement = ElementType.Fire,
            ThreatLevel = ThreatLevel.Low
        };

        currentFloor.Monsters.AddRange([natureMonster, fireMonster]);
        currentFloor.GetEntrance().Monsters.AddRange([natureMonster, fireMonster]);

        player.CurrentRoom = currentFloor.GetEntrance();

        var session = new GameSession(player, currentFloor, true);

        var startingLevel = player.Level;
        var startingGold = player.Inventory.Gold;
        var startingMaxHealth = player.MaxHealth;
        var startingHealth = player.CurrentHealth;
        var startingCapacity = player.Inventory.Capacity;
        var startingInventory = player.Inventory;
        var startingRoom = player.CurrentRoom;

        var scalingService = new MonsterScalingProfileService(new ArchetypeDao(_context), ScalingOptions);

        var startingProfile = scalingService.CreateProfile(player);
        var expectedProfile = scalingService.CreateProfileAtLevel(player, startingLevel + 1);

        var startingRawProfile = MonsterScalingProfileHelper.FromPlayer(player);
        var expectedRawProfile = MonsterScalingProfileHelper.FromPlayerAtLevel(player, startingLevel + 1);

// Ensure this fixture exercises meaningful normalization.
        Assert.AreNotEqual(startingRawProfile, startingProfile);
        Assert.AreNotEqual(expectedRawProfile, expectedProfile);

        var generatedFloors = new List<Floor>();
        var receivedProfiles = new List<MonsterScalingProfile>();

        var factory = new Mock<IFloorFactory>();

        factory.Setup(f => f.CreateFloor(startingLevel + 1, true, false, It.IsAny<MonsterScalingProfile>()))
            .Returns((int level, bool _, bool _, MonsterScalingProfile profile) =>
            {
                Assert.AreEqual(startingLevel, player.Level);
                Assert.AreEqual(startingProfile, scalingService.CreateProfile(player),
                    "Failed advancement changed the player's normalized scaling profile.");

                Assert.AreEqual(startingRawProfile, MonsterScalingProfileHelper.FromPlayer(player),
                    "Failed advancement changed the player's raw scaling profile.");

                var floor = CreateFloor(level);

                generatedFloors.Add(floor);
                receivedProfiles.Add(profile);

                return floor;
            });

        var randomProviderMock = new Mock<IRandomProvider>();
        randomProviderMock.Setup(r => r.NextDouble()).Returns(0.0);

        var service = new FloorProgressionService(
            factory.Object,
            new LootService(new MonsterDropDao(_context), randomProviderMock.Object, NullLogger<LootService>.Instance),
            NullLogger<FloorProgressionService>.Instance, scalingService);

        // The first monster's loot is collected, then Fire overflows.
        Assert.ThrowsException<OverflowException>(() => service.AdvanceToNextFloor(session, false));

        // Player progression must remain unchanged.
        Assert.AreEqual(startingLevel, player.Level);
        Assert.AreEqual(startingGold, player.Inventory.Gold);
        Assert.AreEqual(startingMaxHealth, player.MaxHealth);
        Assert.AreEqual(startingHealth, player.CurrentHealth);
        Assert.AreEqual(startingCapacity, player.Inventory.Capacity);

        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(startingInventory, player.Inventory);
        Assert.AreSame(startingRoom, player.CurrentRoom);

        Assert.AreEqual(startingProfile, scalingService.CreateProfile(player),
            "Partially collected loot changed the player's normalized scaling profile.");

        Assert.AreEqual(expectedProfile, scalingService.CreateProfileAtLevel(player, startingLevel + 1),
            "Partially collected loot changed the projected next-floor scaling profile.");

        // The prepared floor must not be committed after loot failure.
        Assert.AreEqual(1, generatedFloors.Count);
        Assert.AreEqual(1, receivedProfiles.Count);
        Assert.AreEqual(expectedProfile, receivedProfiles[0]);

        Assert.AreNotSame(generatedFloors[0], session.CurrentFloor);

        // Successfully collected loot remains committed.
        Assert.AreEqual(1, player.Inventory.Ingredients
            .Single(i => i.IngredientId == nature.Id).Quantity);

        Assert.AreEqual(int.MaxValue, fireStack.Quantity);

        Assert.IsTrue(natureMonster.IngredientsLooted);
        Assert.IsTrue(natureMonster.TreasureLooted);
        Assert.IsFalse(fireMonster.IngredientsLooted);

        Assert.IsFalse(currentFloor.Monsters.Contains(natureMonster));
        Assert.IsTrue(currentFloor.Monsters.Contains(fireMonster));

        // Free up room and retry from the unchanged level.
        fireStack.Quantity = 10;

        Assert.AreEqual(startingProfile, scalingService.CreateProfile(player),
            "Ingredient quantity adjustment changed the player's normalized scaling profile.");

        Assert.AreEqual(expectedProfile, scalingService.CreateProfileAtLevel(player, startingLevel + 1),
            "Ingredient quantity adjustment changed the projected scaling profile.");

        service.AdvanceToNextFloor(session, false);

        Assert.AreEqual(startingLevel + 1, player.Level);
        Assert.AreEqual(startingLevel + 1, session.CurrentFloor.Level);
        Assert.AreSame(startingInventory, player.Inventory);

        // A fresh floor must be generated for the retry.
        Assert.AreEqual(2, generatedFloors.Count);
        Assert.AreEqual(2, receivedProfiles.Count);

        Assert.AreNotSame(generatedFloors[0], generatedFloors[1]);
        Assert.AreSame(generatedFloors[1], session.CurrentFloor);
        Assert.AreSame(generatedFloors[1].GetEntrance(), player.CurrentRoom);

        // Both attempts must use identical projected scaling profiles.
        Assert.AreEqual(expectedProfile, receivedProfiles[1]);
        Assert.AreEqual(receivedProfiles[0], receivedProfiles[1],
            "Retry generated a different monster scaling profile.");

        Assert.AreEqual(expectedProfile, scalingService.CreateProfile(player),
            "Successful advancement did not produce the projected normalized scaling profile.");

        Assert.AreEqual(expectedRawProfile, MonsterScalingProfileHelper.FromPlayer(player),
            "Successful advancement did not produce the projected raw scaling profile.");

        // Previously collected loot must not be duplicated.
        Assert.AreEqual(1, player.Inventory.Ingredients
                .Single(i => i.IngredientId == nature.Id).Quantity,
            "Previously collected Nature loot must not be duplicated.");

        Assert.AreEqual(11, fireStack.Quantity);

        Assert.IsTrue(fireMonster.IngredientsLooted);
        Assert.IsTrue(fireMonster.TreasureLooted);
        Assert.IsFalse(currentFloor.Monsters.Contains(fireMonster));

        factory.Verify(f => f.CreateFloor(startingLevel + 1, true, false, expectedProfile), Times.Exactly(2));
        factory.VerifyNoOtherCalls();
    }
}