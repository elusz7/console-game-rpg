using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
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
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Gameplay;

[TestClass]
public class CombatLootIntegrationTests
{
    private SqliteConnection _connection = null!;
    private GameContext _setupContext = null!;
    private readonly Mock<IRandomProvider> _randomProvider = new();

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

    private static Floor CreateFloor() => new(Mock.Of<IRandomProvider>(), new Merchant(Mock.Of<IItemFactory>()))
    {
        Level = 1,
        Rooms = [new Room("Entrance", "Starting room")]
    };

    private static CampaignService CreateCampaignService(PlayerDao dao) => new(
        new PlayerHelper(
            Mock.Of<IInputManager>(),
            Mock.Of<IOutputManager>(),
            dao,
            Mock.Of<IArchetypeDao>(), NullLogger<PlayerHelper>.Instance), NullLogger<CampaignService>.Instance);

    private static CombatHelper CreateCombatHelper()
    {
        var input = new Mock<IInputManager>(MockBehavior.Strict);

        const int maximumAttackAttempts = 10;
        var attackAttempts = 0;

        input.Setup(i => i.ReadMenuChoice(3, false))
            .Returns(() =>
            {
                attackAttempts++;

                Assert.IsTrue(
                    attackAttempts <= maximumAttackAttempts,
                    "Combat exceeded the expected number of attack attempts.");

                return 1; // Always choose Attack; exactly one target.
            });

        var output = Mock.Of<IOutputManager>();

        var equipmentHelper = new EquipmentHelper(
            input.Object, output, NullLogger<EquipmentHelper>.Instance);

        var consumableHelper = new CombatConsumableHelper(
            input.Object, output, NullLogger<CombatConsumableHelper>.Instance);

        return new CombatHelper(
            input.Object,
            output,
            new CombatItemHelper(equipmentHelper, consumableHelper),
            new CombatRoundCoordinator(
                new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance),
                NullLogger<CombatRoundCoordinator>.Instance,
                NullLogger<DamageResolver>.Instance),
            new CombatDisplayHelper(
                new CombatActionDisplayHelper(output),
                new CombatMenuDisplayHelper(output)),
            new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance),
            NullLogger<CombatHelper>.Instance);
    }

    private (int PlayerId, int IngredientId) SeedPlayerAndGuaranteedDrop()
    {
        var ingredient = CreateIngredient("Combat Reward Claw", ComponentType.MonsterPart);
        _setupContext.Ingredients.Add(ingredient);
        _setupContext.SaveChanges();

        _setupContext.MonsterDrops.Add(CreateMonsterDrop(
            ElementType.Fire, ThreatLevel.Low, ingredient, 100m));
        _setupContext.SaveChanges();

        var player = new Player
        {
            Name = "Combat Loot Workflow Player",
            Archetype = CreateArchetype("Combat Loot Warrior", ArchetypeType.Martial)
        };
        player.Initialize();

        var weapon = new Weapon
        {
            Name = "Combat Test Sword",
            Description = "Weapon used for the combat-loot workflow",
            AttackPower = 100,
            DamageType = DamageType.Martial,
            Durability = 100,
            RequiredLevel = 1,
            Inventory = player.Inventory
        };
        player.Inventory.Items.Add(weapon);
        player.Equip(weapon);

        new PlayerDao(_setupContext).SavePlayerState(player);
        _setupContext.ChangeTracker.Clear();
        return (player.Id, ingredient.Id);
    }

    private static Monster CreateEncounterMonster() => new()
    {
        Name = "Fire Loot Goblin",
        Level = 1,
        CurrentHealth = 1,
        MaxHealth = 1,
        AggressionLevel = 1,
        AttackPower = 1,
        DodgeChance = 0,
        DamageType = DamageType.Martial,
        Affinity = ElementType.Fire,
        AttackElement = ElementType.Fire,
        ThreatLevel = ThreatLevel.Low,

        // Normally assigned by MonsterFactory.
        Strategy = new DefaultStrategy()
    };

    [TestMethod]
    public void Combat_DefeatLootCheckpointReload_PersistsRewardExactlyOnce()
    {
        // Arrange: real SQLite definitions and real DAOs, services, combat logic.
        var (playerId, ingredientId) = SeedPlayerAndGuaranteedDrop();

        using (var gameplay = NewContext())
        {
            var dao = new PlayerDao(gameplay);
            var player = dao.GetPlayerByIdNoTracking(playerId)!;
            Assert.IsNotNull(player);

            // CurrentHealth is runtime-only and is not persisted.
            player.CurrentHealth = player.MaxHealth;

            Assert.IsTrue(player.CurrentHealth > 0);
            Assert.IsTrue(player.Inventory.Items.OfType<Weapon>().Any(w => w.IsEquipped()),
                "Equipped weapon must survive initial save and load.");

            var floor = CreateFloor();
            var entrance = floor.GetEntrance();

            var monster = CreateEncounterMonster();

            monster.Room = entrance;

            floor.Monsters.Add(monster);
            entrance.Monsters.Add(monster);

            player.CurrentRoom = entrance;

            var session = new GameSession(player, floor, true);

            // Act: use real combat rather than setting monster health to zero.
            Assert.IsTrue(player.CurrentHealth > 0, "Player must be alive before combat.");
            Assert.IsTrue(player.GetStat(StatType.Attack) > 0, "Player must have attack power.");
            CreateCombatHelper().CombatRunner(player, [monster]);
            Assert.IsTrue(monster.CurrentHealth <= 0, "Combat must actually defeat the monster.");

            _randomProvider
                .Setup(r => r.NextDouble())
                .Returns(0.0);

            var lootService = new LootService(new MonsterDropDao(gameplay), _randomProvider.Object, NullLogger<LootService>.Instance);
            lootService.LootMonster(session, monster);

            // Assert the runtime result, including removal from both collections.
            Assert.AreEqual(1, player.Inventory.Ingredients
                .Single(i => i.IngredientId == ingredientId).Quantity);
            Assert.IsTrue(monster.IngredientsLooted);
            Assert.IsTrue(monster.TreasureLooted);
            Assert.IsFalse(floor.Monsters.Contains(monster));
            Assert.IsFalse(floor.GetEntrance().Monsters.Contains(monster));

            // No checkpoint yet: a separate context should see no loot reward.
            using (var beforeCheckpoint = NewContext())
            {
                Assert.IsFalse(beforeCheckpoint.InventoryIngredients.AsNoTracking()
                    .Any(i => i.InventoryId == player.Inventory.Id &&
                              i.IngredientId == ingredientId));
            }

            CreateCampaignService(dao).Checkpoint(session);

            // Calling loot again cannot issue another reward.
            lootService.LootMonster(session, monster);
            Assert.AreEqual(1, player.Inventory.Ingredients
                .Single(i => i.IngredientId == ingredientId).Quantity);
        }

        // An independent EF Core context verifies the persisted result.
        using var restarted = NewContext();
        var loaded = new PlayerDao(restarted).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(1, loaded.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredientId).Quantity);
        Assert.IsTrue(loaded.Inventory.Items.OfType<Weapon>().Any(w => w.IsEquipped()));
    }

    [TestMethod]
    public void Combat_TwoEncountersWithSameDrop_CheckpointReload_AddsExactlyTwo()
    {
        var (playerId, ingredientId) = SeedPlayerAndGuaranteedDrop();

        using (var gameplay = NewContext())
        {
            var dao = new PlayerDao(gameplay);
            var player = dao.GetPlayerByIdNoTracking(playerId)!;
            player.CurrentHealth = player.MaxHealth;
            var floor = CreateFloor();
            player.CurrentRoom = floor.GetEntrance();
            var session = new GameSession(player, floor, true);
            var combat = CreateCombatHelper();
            _randomProvider
                .Setup(r => r.NextDouble())
                .Returns(0.0);
            var loot = new LootService(new MonsterDropDao(gameplay), _randomProvider.Object, NullLogger<LootService>.Instance);

            // Two distinct encounters: same drop definition, no duplicate-loot exploit.
            foreach (var index in Enumerable.Range(1, 2))
            {
                var monster = CreateEncounterMonster();

                monster.Name = $"Fire Goblin {index}";
                monster.Room = floor.GetEntrance();

                floor.Monsters.Add(monster);
                monster.Room.Monsters.Add(monster);

                combat.CombatRunner(player, [monster]);

                Assert.IsTrue(monster.CurrentHealth <= 0);

                loot.LootMonster(session, monster);
                loot.LootMonster(session, monster);

                Assert.IsFalse(floor.Monsters.Contains(monster));
                Assert.IsFalse(monster.Room.Monsters.Contains(monster));
            }

            Assert.AreEqual(2, player.Inventory.Ingredients
                .Single(i => i.IngredientId == ingredientId).Quantity);
            Assert.AreEqual(0, floor.Monsters.Count);
            CreateCampaignService(dao).Checkpoint(session);
        }

        using var restarted = NewContext();
        var loaded = new PlayerDao(restarted).GetPlayerByIdNoTracking(playerId)!;
        Assert.AreEqual(2, loaded.Inventory.Ingredients
            .Single(i => i.IngredientId == ingredientId).Quantity);
    }
}
