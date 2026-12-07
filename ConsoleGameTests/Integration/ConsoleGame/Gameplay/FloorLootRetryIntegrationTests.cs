using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao;
using ConsoleGame.Models;
using ConsoleGame.Services;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes.Recipes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Gameplay;

[TestClass]
public class FloorLootRetryIntegrationTests
{
    private SqliteConnection _connection = null!;
    private GameContext _context = null!;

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
            Mock.Of<IItemFactory>(),
            Mock.Of<IRandomProvider>())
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

        var player = new Player
        {
            Name = "Floor Retry Player",
            Archetype = CreateArchetype("Floor Retry Warrior", ArchetypeType.Martial)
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

        var nextFloor = CreateFloor(player.Level + 1);
        var factory = new Mock<IFloorFactory>();
        factory.Setup(f => f.CreateFloor(player.Level + 1, true, false))
            .Returns(nextFloor);

        var randomProviderMock = new Mock<IRandomProvider>();
        randomProviderMock
            .Setup(r => r.NextDouble())
            .Returns(0.0);
        
        var service = new FloorProgressionService(
            factory.Object,
            new LootService(new MonsterDropDao(_context), randomProviderMock.Object, NullLogger<LootService>.Instance), NullLogger<FloorProgressionService>.Instance);

        var startingLevel = player.Level;
        var startingInventory = player.Inventory;

        // The first monster's loot is collected, then Fire overflows.
        Assert.ThrowsException<OverflowException>(
            () => service.AdvanceToNextFloor(session, false));

        Assert.AreEqual(startingLevel, player.Level);
        Assert.AreSame(currentFloor, session.CurrentFloor);
        Assert.AreSame(startingInventory, player.Inventory);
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
        service.AdvanceToNextFloor(session, false);

        Assert.AreEqual(startingLevel + 1, player.Level);
        Assert.AreSame(nextFloor, session.CurrentFloor);
        Assert.AreSame(nextFloor.GetEntrance(), player.CurrentRoom);
        Assert.AreSame(startingInventory, player.Inventory);
        Assert.AreEqual(1, player.Inventory.Ingredients
            .Single(i => i.IngredientId == nature.Id).Quantity,
            "Previously collected Nature loot must not be duplicated.");
        Assert.AreEqual(11, fireStack.Quantity);
        Assert.IsTrue(fireMonster.IngredientsLooted);
        Assert.IsTrue(fireMonster.TreasureLooted);
        Assert.IsFalse(currentFloor.Monsters.Contains(fireMonster));
        factory.Verify(f => f.CreateFloor(startingLevel + 1, true, false), Times.Exactly(2));
    }
}
