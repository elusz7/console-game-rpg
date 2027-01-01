using ConsoleGame.Factories;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Helpers.DungeonHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Rules;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using ConsoleGameTests.TestHelpers;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Integration.ConsoleGame.Services.DungeonServiceTests;

[TestClass]
public class SetUpIntegrationTests
{
    private const int MinimumLevel = 10;
    private const string EnteredMessagePrefix = "\nYou have successfully entered the level ";
    private const string ThemePrompt = "Select the dungeon theme";

    private SqliteConnection _connection = null!;
    private GameContext _context = null!;
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IRecipeDao> _recipes = null!;
    private IIoManager _ioManager = null!;
    private PlayerHelper _playerHelper = null!;
    private MonsterScalingProfileService _scaling = null!;
    private IRoomNavigationService _navigationService = null!;
    private IRoomNavigationHelper _navigationHelper = null!;
    private DungeonService _service = null!;
    private Archetype _definition = null!;

    private readonly List<GeneratedDungeon> _generated = [];
    private int _generationAttempts;

    private sealed record GeneratedDungeon(DungeonConfiguration Configuration, MonsterScalingProfile Profile, Dungeon Dungeon);

    [TestInitialize]
public void Initialize()
{
    _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
    _connection.Open();
    _context = NewContext();
    _context.Database.EnsureCreated();

    _input = new Mock<IInputManager>(MockBehavior.Strict);
    _output = new Mock<IOutputManager>();
    _recipes = new Mock<IRecipeDao>(MockBehavior.Strict);

    _ioManager = new IoManager(_input.Object, _output.Object);
    _generated.Clear();
    _generationAttempts = 0;

    var random = CreateRandomProvider();
    var archetypeDao = new ArchetypeDao(_context);

    _playerHelper = new PlayerHelper(_input.Object, _output.Object,
        new PlayerDao(_context), archetypeDao, NullLogger<PlayerHelper>.Instance);

    // Weight zero exercises the shared scaling profile using actual archetype definitions.
    _scaling = new MonsterScalingProfileService(archetypeDao, new(0M));

    var mapFactory = new MapFactory(new RoomDao(_context),
        new MapHelper(random), NullLogger<MapFactory>.Instance);

    var skillAssignment = new MonsterSkillAssignmentService(random,
        NullLogger<MonsterSkillAssignmentService>.Instance);

    var monsterFactory = new MonsterFactory(new MonsterDao(_context), new SkillDao(_context),
        skillAssignment, new MonsterSkillSelector(), random, NullLogger<MonsterFactory>.Instance);

    var itemFactory = new ItemFactory(new ItemDao(_context), random, NullLogger<ItemFactory>.Instance);

    var dungeonFactory = new DungeonFactory(mapFactory, monsterFactory, itemFactory, random,
        NullLogger<DungeonFactory>.Instance);

    var mapManager = new MapManager(_output.Object, _input.Object);

    // Observe the real result of generation without accessing DungeonService._session.
    // Eligibility and generation both delegate to the real factory.
    var observingFactory = ObserveFactory(dungeonFactory);

    var configurationHelper = new DungeonConfigurationHelper(_input.Object, _output.Object,
        observingFactory, NullLogger<DungeonConfigurationHelper>.Instance);

    _navigationService = new RoomNavigationService(NullLogger<RoomNavigationService>.Instance);
    _navigationHelper = new RoomNavigationHelper(_ioManager, mapManager);

    // Merchant interactions are covered separately.
    var merchantHelper = new MerchantHelper(_input.Object, _output.Object, random,
        _recipes.Object, NullLogger<MerchantHelper>.Instance);
    
    var craftingRecipes = new Mock<IRecipeDao>(MockBehavior.Strict);
    var craftingService = new Mock<ICraftingService>(MockBehavior.Strict);

    var recipeMenu = new RecipeMenu(
        craftingRecipes.Object, _input.Object, _output.Object);

    var craftingHelper = new CraftingHelper(
        _output.Object, _input.Object, craftingRecipes.Object,
        craftingService.Object, recipeMenu);
    
    var equipmentHelper = new EquipmentHelper(_input.Object, _output.Object, NullLogger<EquipmentHelper>.Instance);

    var consumableHelper = new CombatConsumableHelper(
        _input.Object, _output.Object, NullLogger<CombatConsumableHelper>.Instance);

    var combatItemHelper = new CombatItemHelper(equipmentHelper, consumableHelper);

    var turnScheduler = new CombatTurnScheduler(
        NullLogger<CombatTurnScheduler>.Instance);

    var roundCoordinator = new CombatRoundCoordinator(
        turnScheduler, NullLogger<CombatRoundCoordinator>.Instance,
        NullLogger<DamageResolver>.Instance);

    var combatDisplayHelper = new CombatDisplayHelper(
        new CombatActionDisplayHelper(_output.Object),
        new CombatMenuDisplayHelper(_output.Object));

    var combatSkillHelper = new CombatSkillHelper(
        NullLogger<CombatSkillHelper>.Instance);

    var combat = new CombatHelper(
        _input.Object, _output.Object, combatItemHelper, roundCoordinator,
        combatDisplayHelper, combatSkillHelper, NullLogger<CombatHelper>.Instance);
    _service = new DungeonService(_ioManager, _playerHelper, _scaling,
        observingFactory, configurationHelper, _navigationService, _navigationHelper,
        merchantHelper, craftingHelper, equipmentHelper, combat, Mock.Of<ILootHelper>(), NullLogger<DungeonService>.Instance);

    SeedArchetype();
    SeedSkills();
    SeedMonsters();
    SeedItems();
    SeedRooms();

    _context.ChangeTracker.Clear();
}

    [TestCleanup]
    public void Cleanup()
    {
        _context.Dispose();
        _connection.Dispose();
    }

    #region Successful setup

    [TestMethod]
    public void SetUpDungeon_NewCharacter_StandardConfiguration_CreatesPlayableSession()
    {
        // Arrange
        ArrangeNewCharacter("New Dungeon Hero");
        ArrangeConfiguration(1, confirmed: true, characterChoice: 1);

        // Act
        Assert.IsTrue(_service.SetUpDungeon());

        // Assert: creation is persisted by the real helper and DAO.
        using var db = NewContext();
        var persisted = db.Players.AsNoTracking().Include(p => p.Inventory).Single();

        Assert.AreEqual("New Dungeon Hero", persisted.Name);
        Assert.IsTrue(persisted.Id > 0);
        Assert.AreEqual(_definition.Id, persisted.ArchetypeId);
        Assert.AreEqual(MinimumLevel, persisted.Level);
        Assert.IsTrue(persisted.MaxHealth > 25);
        Assert.IsTrue(persisted.Inventory.Id > 0);
        Assert.AreEqual(persisted.Id, persisted.Inventory.PlayerId);
        Assert.IsTrue(persisted.Inventory.Gold > 0);
        Assert.AreEqual(1, db.Inventories.Count());

        var generation = AssertGenerated(MinimumLevel, DungeonSize.Small, DungeonBalance.Balanced,
            MythosType.Olympian, null);
        persisted.Archetype = _definition.CreateRuntimeArchetype(persisted.Level);
        Assert.AreEqual(_scaling.CreateProfile(persisted), generation.Profile);
        AssertEntryAvailable();
    }

    [TestMethod]
    public void SetUpDungeon_ExistingCharacter_StandardConfiguration_CreatesPlayableSession()
    {
        // Arrange: the higher level must survive reloading and be forwarded to generation.
        var player = CreateSavedPlayer("Returning Dungeon Hero", 15);
        ArrangeExistingCharacter(player.Id);
        ArrangeConfiguration(1, confirmed: true);

        // Act
        Assert.IsTrue(_service.SetUpDungeon());

        // Assert
        var generation = AssertGenerated(player.Level, DungeonSize.Small, DungeonBalance.Balanced,
            MythosType.Olympian, null);
        Assert.AreEqual(_scaling.CreateProfile((Player)player), generation.Profile);

        using var db = NewContext();
        var persisted = db.Players.AsNoTracking().Include(p => p.Inventory).Single();
        Assert.AreEqual(player.Id, persisted.Id);
        Assert.AreEqual(15, persisted.Level);
        Assert.AreEqual(player.Inventory.Id, persisted.Inventory.Id);
        Assert.AreEqual(1, db.Inventories.Count());
        AssertEntryAvailable();
    }

    [TestMethod]
    public void SetUpDungeon_CustomMythos_GeneratesMatchingDungeon()
    {
        var player = CreateSavedPlayer("Sunborn Challenger", 12);
        ArrangeExistingCharacter(player.Id);
        ArrangeCustomConfiguration("Mythos: Sunborn", DungeonSize.Medium, DungeonBalance.Balanced);

        Assert.IsTrue(_service.SetUpDungeon());

        var generation = AssertGenerated(player.Level, DungeonSize.Medium, DungeonBalance.Balanced,
            MythosType.Sunborn, null);
        Assert.IsTrue(generation.Dungeon.Monsters.All(m => m.Mythos == MythosType.Sunborn));
        AssertEntryAvailable();
    }

    [TestMethod]
    public void SetUpDungeon_CustomCreatureFamily_GeneratesMatchingDungeon()
    {
        var player = CreateSavedPlayer("Monstrosity Challenger", 12);
        ArrangeExistingCharacter(player.Id);
        ArrangeCustomConfiguration("Creature Family: Monstrosity", DungeonSize.Large, DungeonBalance.Overrun);

        Assert.IsTrue(_service.SetUpDungeon());

        var generation = AssertGenerated(player.Level, DungeonSize.Large, DungeonBalance.Overrun,
            null, CreatureFamily.Monstrosity);
        Assert.IsTrue(generation.Dungeon.Monsters.All(m => m.CreatureFamily == CreatureFamily.Monstrosity));
        AssertEntryAvailable();
    }

    #endregion

    #region Cancellation and eligibility

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void SetUpDungeon_NoEligibleThemes_DoesNotCreateSession(int configurationChoice)
    {
        var player = CreateSavedPlayer("Hero Without Eligible Themes", MinimumLevel);

        // Every theme lacks a boss for the player's level.
        // Update only fixture rows through the context; no mocked eligibility results.
        var bosses = _context.Monsters.Where(m => m.ThreatLevel == ThreatLevel.Boss).ToList();
        Assert.IsTrue(bosses.Count > 0);
        foreach (var boss in bosses)
            boss.Level = MinimumLevel + 1;
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        ArrangeExistingCharacter(player.Id);
        ArrangeConfiguration(configurationChoice, confirmed: false);

        Assert.IsFalse(_service.SetUpDungeon());

        Assert.AreEqual(0, _generationAttempts);
        Assert.AreEqual(0, _generated.Count);
        _input.Verify(i => i.ReadMenuChoice(1, true), Times.Never);
        _input.Verify(i => i.Selector(It.IsAny<List<DungeonTheme>>(), It.IsAny<Func<DungeonTheme, string>>(),
            It.IsAny<string>(), It.IsAny<Func<DungeonTheme, ConsoleColor>?>()), Times.Never);
        _output.Verify(o => o.WriteLine($"No dungeon themes are currently available at level {MinimumLevel}.",
            ConsoleColor.Yellow), Times.Once);
        AssertEntryUnavailable();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUpDungeon_ConfirmationDeclined_DoesNotCreateSession(bool custom)
    {
        var player = CreateSavedPlayer("Cancelled Dungeon Hero", MinimumLevel);
        ArrangeExistingCharacter(player.Id);

        if (custom)
            ArrangeCustomConfiguration("Creature Family: Monstrosity", DungeonSize.Medium,
                DungeonBalance.Overrun, confirmed: false);
        else
            ArrangeConfiguration(1, confirmed: false);

        Assert.IsFalse(_service.SetUpDungeon());

        Assert.AreEqual(0, _generationAttempts);
        Assert.AreEqual(0, _generated.Count);
        _input.Verify(i => i.ReadMenuChoice(1, true), Times.Once);
        _output.Verify(o => o.WriteLine("\n=== Final Configuration ===", ConsoleColor.Cyan), Times.Once);
        AssertEntryUnavailable();

        using var db = NewContext();
        Assert.AreEqual(1, db.Players.Count());
        Assert.AreEqual(1, db.Inventories.Count());
    }

    #endregion

    #region Persistence and session isolation

    [TestMethod]
    public void SetUpDungeon_ExistingCharacter_DoesNotModifyPersistedProgression()
    {
        // Arrange a saved character with real equipment and non-default progression.
        var player = CreateSavedPlayer("Veteran Dungeon Hero", 12);
        var weapon = new Weapon
        {
            Name = "Veteran Sword", Description = "A saved player weapon.", ItemType = "Weapon",
            RequiredLevel = 1, DamageType = DamageType.Martial, AttackPower = 12,
            Weight = 2m, Value = 25m, Durability = 7
        };
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);
        player.Inventory.Gold = 123.45m;
        player.Inventory.Capacity = 75m;
        _playerHelper.SavePlayer(player);
        _context.ChangeTracker.Clear();

        var before = ReadSavedState(player.Id);
        var definitionBefore = ReadArchetypeState();
        var countsBefore = ReadDatabaseCounts();

        ArrangeExistingCharacter(player.Id);
        ArrangeConfiguration(1, confirmed: true);

        // Act
        Assert.IsTrue(_service.SetUpDungeon());
        AssertGenerated(player.Level, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian, null);
        AssertEntryAvailable();

        // A later legitimate save must not flush runtime dungeon mutations either.
        _context.ChangeTracker.DetectChanges();
        Assert.IsFalse(_context.ChangeTracker.HasChanges(), "Setup must not leave pending persistence changes.");
        _context.SaveChanges();

        // Assert from a separate context reading the actual SQLite database.
        Assert.AreEqual(before, ReadSavedState(player.Id));
        Assert.AreEqual(definitionBefore, ReadArchetypeState());
        var expectedCounts = countsBefore;
        expectedCounts.Rooms++;

        Assert.AreEqual(expectedCounts, ReadDatabaseCounts());

        using var db = NewContext();
        var persisted = db.Players.AsNoTracking().Include(p => p.Inventory).ThenInclude(i => i.Items).Single();
        var persistedWeapon = (Weapon)persisted.Inventory.Items.Single();
        Assert.AreEqual(weapon.Id, persistedWeapon.Id);
        Assert.AreEqual(7, persistedWeapon.Durability);
        Assert.IsTrue(persistedWeapon.IsEquipped());

        var bossRoom = db.Rooms.AsNoTracking()
            .OfType<BossRoom>()
            .Single();

        Assert.AreEqual("Olympian Chamber", bossRoom.Name);
        Assert.AreEqual(MythosType.Olympian, bossRoom.Mythos);
        Assert.IsNull(bossRoom.Family);

        Assert.IsNull(bossRoom.NorthId);
        Assert.IsNull(bossRoom.SouthId);
        Assert.IsNull(bossRoom.EastId);
        Assert.IsNull(bossRoom.WestId);
    }

    [TestMethod]
    public void SetUpDungeon_MultipleSessions_DoNotShareGeneratedRuntimeState()
    {
        var player = CreateSavedPlayer("Repeat Dungeon Hero", MinimumLevel);
        ArrangeExistingCharacter(player.Id);
        ArrangeConfiguration(1, confirmed: true);

        Assert.IsTrue(_service.SetUpDungeon());
        AssertEntryAvailable();

        var first = _generated.Single().Dungeon;
        var firstRooms = first.Rooms.ToArray();
        var firstMonsters = first.Monsters.ToArray();
        var firstStock = first.Merchant.GetMerchantItems().ToArray();

        // Simulate mutation of the first run's runtime monster state.
        foreach (var monster in firstMonsters)
            monster.CurrentHealth = 0;

        // Reuse the same service instance and saved character.
        ArrangeExistingCharacter(player.Id);
        ArrangeConfiguration(1, confirmed: true);

        Assert.IsTrue(_service.SetUpDungeon());
        AssertEntryAvailable();

        Assert.AreEqual(2, _generationAttempts);
        Assert.AreEqual(2, _generated.Count);
        var second = _generated[1].Dungeon;

        Assert.AreNotSame(first, second);
        Assert.AreNotSame(first.Rooms, second.Rooms);
        Assert.AreNotSame(first.Monsters, second.Monsters);
        Assert.AreNotSame(first.Merchant, second.Merchant);

        Assert.AreEqual(firstRooms.Length, second.Rooms.Count);
        Assert.AreEqual(firstMonsters.Length, second.Monsters.Count);
        Assert.IsTrue(firstMonsters.All(m => m.CurrentHealth == 0));
        Assert.IsTrue(second.Monsters.All(m => m.CurrentHealth > 0));
        Assert.IsFalse(second.Rooms.Any(room => firstRooms.Any(old => ReferenceEquals(old, room))));
        Assert.IsFalse(second.Monsters.Any(monster => firstMonsters.Any(old => ReferenceEquals(old, monster))));
        Assert.IsFalse(second.Merchant.GetMerchantItems().Any(item => firstStock.Any(old => ReferenceEquals(old, item))));

        using var db = NewContext();
        Assert.AreEqual(1, db.Players.Count());
        Assert.AreEqual(1, db.Inventories.Count());
    }

    [TestMethod]
    public void SetUpDungeon_SuccessfulSetupThenConfirmationDeclined_ClearsPreviousSession()
    {
        var player = CreateSavedPlayer("Retry Dungeon Hero", MinimumLevel);
        ArrangeExistingCharacter(player.Id);
        ArrangeConfiguration(1, confirmed: true);
        Assert.IsTrue(_service.SetUpDungeon());
        AssertEntryAvailable();

        ArrangeExistingCharacter(player.Id);
        ArrangeConfiguration(1, confirmed: false);

        Assert.IsFalse(_service.SetUpDungeon());

        Assert.AreEqual(1, _generationAttempts);
        Assert.AreEqual(1, _generated.Count);
        AssertEntryUnavailable();
    }

    #endregion

    #region Integration fixtures

    private GameContext NewContext()
    {
        var options = new DbContextOptionsBuilder<GameContext>().UseSqlite(_connection).Options;
        return new GameContext(options);
    }

    private static IRandomProvider CreateRandomProvider()
    {
        var random = new Random(12345);
        var provider = new Mock<IRandomProvider>();
        provider.Setup(r => r.Next(It.IsAny<int>())).Returns((int max) => random.Next(max));
        provider.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int max) => random.Next(min, max));
        provider.Setup(r => r.NextDouble()).Returns(random.NextDouble);
        provider.Setup(r => r.Next()).Returns(random.Next);
        return provider.Object;
    }

    private IDungeonFactory ObserveFactory(IDungeonFactory realFactory)
    {
        var observer = new Mock<IDungeonFactory>(MockBehavior.Strict);
        observer.Setup(f => f.GetEligibleDungeonMythos(It.IsAny<int>()))
            .Returns((int level) => realFactory.GetEligibleDungeonMythos(level));
        observer.Setup(f => f.GetEligibleDungeonFamilies(It.IsAny<int>()))
            .Returns((int level) => realFactory.GetEligibleDungeonFamilies(level));
        observer.Setup(f => f.CreateDungeon(It.IsAny<int>(), It.IsAny<DungeonSize>(), It.IsAny<DungeonBalance>(),
            It.IsAny<MonsterScalingProfile>(), It.IsAny<ArchetypeType>(), It.IsAny<MythosType?>(), It.IsAny<CreatureFamily?>()))
            .Returns((int level, DungeonSize size, DungeonBalance balance, MonsterScalingProfile profile, ArchetypeType type,
                MythosType? mythos, CreatureFamily? family) =>
            {
                _generationAttempts++;
                var dungeon = realFactory.CreateDungeon(level, size, balance, profile, type, mythos, family);
                _generated.Add(new GeneratedDungeon(new DungeonConfiguration(level, mythos, family, size, balance),
                    profile, dungeon));
                return dungeon;
            });
        return observer.Object;
    }

    private void SeedArchetype()
    {
        _definition = CreateArchetype("Integration Warrior", ArchetypeType.Martial, 30);
        _definition.IsCore = true;
        _definition.AttackBonus = 10m;
        _definition.DefenseBonus = 5m;
        _definition.ResistanceBonus = 4m;
        _definition.Speed = 3m;
        _definition.Skills.Add(ModelCreationHelper.CreateSkill("Warrior Strike", TestSkillType.Martial));
        var ultimate = ModelCreationHelper.CreateSkill("Warrior Ultimate", TestSkillType.Ultimate);
        ultimate.RequiredLevel = 3;
        _definition.Skills.Add(ultimate);

        _context.Archetypes.Add(_definition);
        _context.SaveChanges();
    }

    private void SeedMonsters()
    {
        // Two eligible Mythos and two eligible families, with lower levels available
        // for ordinary templates. Boss templates first become available at level 10.
        foreach (var (mythos, family) in new[]
        {
            (MythosType.Olympian, CreatureFamily.Beast),
            (MythosType.Sunborn, CreatureFamily.Monstrosity)
        })
        {
            foreach (var threat in new[] { ThreatLevel.Low, ThreatLevel.Medium, ThreatLevel.High, ThreatLevel.Elite, ThreatLevel.Boss })
            {
                var levels = threat == ThreatLevel.Boss ? new[] { 10, 15 } : new[] { 1, 3, 5, 7, 9, 10, 15 };
                foreach (var level in levels)
                {
                    foreach (var damage in new[] { DamageType.Martial, DamageType.Magical, DamageType.Hybrid })
                    {
                        var monster = MonsterDefinitionRules.Create(threat);
                        monster.Name = $"{mythos} {family} {threat} {damage} {level}";
                        monster.Description = $"Test template for {monster.Name}.";
                        monster.Level = level;
                        monster.Mythos = mythos;
                        monster.CreatureFamily = family;
                        monster.DamageType = damage;
                        // Non-core fixtures allow the eligibility regression to change boss levels.
                        monster.IsCore = false;
                        _context.Monsters.Add(monster);
                    }
                }
            }
        }
        _context.SaveChanges();
    }

    private void ArrangeNewCharacter(string name)
    {
        _input.Reset();
        ArrangeNameAndArchetype(name);
    }

    private void ArrangeNameAndArchetype(string name)
    {
        _input.Setup(i => i.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns(name);
        _input.Setup(i => i.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((List<Archetype> choices, Func<Archetype, string> _, string _,
                Func<Archetype, ConsoleColor>? _) => choices.Single(a => a.Id == _definition.Id));
    }

    private IPlayer CreateSavedPlayer(string name, int level)
    {
        _input.Reset();
        ArrangeNameAndArchetype(name);

        var player = _playerHelper.InitializePlayer(true)
            ?? throw new AssertFailedException("Unable to create a campaign character for the fixture.");

        while (player.Level < level)
            player.LevelUp();

        _playerHelper.SavePlayer(player);
        _context.ChangeTracker.Clear();
        return player;
    }

    private void ArrangeExistingCharacter(int playerId)
    {
        _input.Reset();
        _input.Setup(i => i.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((List<Player> choices, Func<Player, string> _, string _,
                Func<Player, ConsoleColor>? _) => choices.Single(p => p.Id == playerId));
    }

    private void ArrangeConfiguration(int choice, bool confirmed, int characterChoice = 2)
    {
        _input.SetupSequence(i => i.ReadMenuChoice(2, true))
            .Returns(characterChoice)
            .Returns(choice)
            .Throws(new AssertFailedException("Unexpected additional configuration menu."));
        _input.Setup(i => i.ReadMenuChoice(1, true)).Returns(confirmed ? 1 : 0);
    }

    private void ArrangeCustomConfiguration(string theme, DungeonSize size, DungeonBalance balance, bool confirmed = true)
    {
        ArrangeConfiguration(2, confirmed);
        _input.Setup(i => i.Selector(It.IsAny<List<DungeonTheme>>(), It.IsAny<Func<DungeonTheme, string>>(),
            ThemePrompt, It.IsAny<Func<DungeonTheme, ConsoleColor>?>()))
            .Returns((List<DungeonTheme> themes, Func<DungeonTheme, string> display, string _,
                Func<DungeonTheme, ConsoleColor>? _) => themes.Single(t => display(t) == theme));
        _input.Setup(i => i.GetEnumChoice<DungeonSize>("What size dungeon would you like to challenge?")).Returns(size);
        _input.Setup(i => i.GetEnumChoice<DungeonBalance>("How would you like your dungeon balanced?")).Returns(balance);
    }

    #endregion

    #region Assertions and persistence snapshots

    private GeneratedDungeon AssertGenerated(int level, DungeonSize size, DungeonBalance balance,
        MythosType? mythos, CreatureFamily? family)
    {
        Assert.AreEqual(1, _generationAttempts);
        Assert.AreEqual(1, _generated.Count);
        var generation = _generated.Single();
        Assert.AreEqual(new DungeonConfiguration(level, mythos, family, size, balance), generation.Configuration);

        var dungeon = generation.Dungeon;
        Assert.AreEqual(level, dungeon.Level);
        Assert.AreEqual((int)size + 1, dungeon.Rooms.Count);
        Assert.IsTrue(dungeon.Monsters.Count > 0);
        Assert.AreEqual(1, dungeon.Monsters.Count(m => m.ThreatLevel == ThreatLevel.Boss));
        Assert.AreEqual(dungeon.Monsters.Count, dungeon.Rooms.Sum(r => r.Monsters.Count));
        
        Assert.IsTrue(dungeon.Monsters.All(m => m.Level == level));
        Assert.AreEqual(0, dungeon.Rooms.Single(r => r.Name == "Entrance").Monsters.Count);
        var bossRoom = dungeon.Rooms.OfType<BossRoom>().Single();
        var boss = dungeon.Monsters.OfType<BossMonster>().Single();

        Assert.AreEqual(mythos, bossRoom.Mythos);
        Assert.AreEqual(family, bossRoom.Family);

        Assert.AreSame(bossRoom, boss.Room);
        Assert.AreEqual(1, bossRoom.Monsters.Count);
        Assert.AreSame(boss, bossRoom.Monsters.Single());
        Assert.IsTrue(bossRoom.Id > 0);
        
        Assert.IsTrue(dungeon.Merchant.GetMerchantItems().Any());
        Assert.IsFalse(dungeon.Merchant.HasMetMerchant);
        Assert.IsFalse(dungeon.Merchant.HasReceivedStarterPack);

        if (mythos.HasValue)
            Assert.IsTrue(dungeon.Monsters.All(m => m.Mythos == mythos.Value));
        if (family.HasValue)
            Assert.IsTrue(dungeon.Monsters.All(m => m.CreatureFamily == family.Value));

        return generation;
    }

    private static bool IsEntryMessage(string message)
    {
        return message.StartsWith(EnteredMessagePrefix, StringComparison.Ordinal)
               && message.EndsWith(" dungeon!", StringComparison.Ordinal);
    }

    private int EntryCount() => _output.Invocations.Count(i =>
        i.Method.Name == nameof(IOutputManager.WriteLine)
        && i.Arguments.Count > 0
        && i.Arguments[0] is string message
        && IsEntryMessage(message));

    private int DisplayCount() => _output.Invocations.Count(i =>
        i.Method.Name == nameof(IOutputManager.Display));

    private void AssertEntryAvailable()
    {
        var dungeon = _generated[^1].Dungeon;

        var theme = dungeon.Mythos?.ToString()
                    ?? dungeon.Family?.ToString()
                    ?? "Unthemed";

        var expectedMessage = $"\nYou have successfully entered the level {dungeon.Level} {theme} dungeon!";

        var entries = EntryCount();
        var displays = DisplayCount();

        var matchingEntries = _output.Invocations.Count(i =>
            i.Method.Name == nameof(IOutputManager.WriteLine)
            && i.Arguments.Count > 0
            && Equals(i.Arguments[0], expectedMessage));

        // Exit immediately after entering the dungeon without overriding
        // the character initialization or configuration confirmation menus.
        _input.Setup(i => i.ReadMenuChoice(It.Is<int>(count => count > 2), true))
            .Returns(0);

        _service.EnterDungeon();

        Assert.AreEqual(entries + 1, EntryCount());

        _output.Verify(o => o.WriteLine(expectedMessage, ConsoleColor.Green),
            Times.Exactly(matchingEntries + 1));

        Assert.IsTrue(DisplayCount() > displays,
            "Entering the dungeon should display console output.");
        
        Assert.IsFalse(dungeon.Merchant.HasMetMerchant);
        Assert.IsFalse(dungeon.Merchant.HasReceivedStarterPack);
        _recipes.VerifyNoOtherCalls();
    }

    private void AssertEntryUnavailable()
    {
        var entries = EntryCount();
        var displays = DisplayCount();
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon());
        Assert.AreEqual("A dungeon session must be initialized before entering the dungeon.", exception.Message);
        Assert.AreEqual(entries, EntryCount());
        Assert.AreEqual(displays, DisplayCount());
        
        _recipes.VerifyNoOtherCalls();
    }

    private (int Id, string Name, int Level, int MaxHealth, int ArchetypeId, int InventoryId, decimal Gold,
        decimal Capacity, int ItemCount, int ItemId, decimal Durability) ReadSavedState(int id)
    {
        using var db = NewContext();
        var player = db.Players.AsNoTracking().Include(p => p.Inventory).ThenInclude(i => i.Items).Single(p => p.Id == id);
        var weapon = player.Inventory.Items.OfType<Weapon>().Single();
        return (player.Id, player.Name, player.Level, player.MaxHealth, player.ArchetypeId, player.Inventory.Id,
            player.Inventory.Gold, player.Inventory.Capacity, player.Inventory.Items.Count, weapon.Id, weapon.Durability);
    }

    private (int Id, decimal Attack, decimal Magic, decimal Defense, decimal Resistance, decimal Speed, int SkillCount)
        ReadArchetypeState()
    {
        using var db = NewContext();
        var definition = db.Archetypes.AsNoTracking().Include(a => a.Skills).Single(a => a.Id == _definition.Id);
        return (definition.Id, definition.AttackBonus, definition.MagicBonus, definition.DefenseBonus,
            definition.ResistanceBonus, definition.Speed, definition.Skills.Count);
    }

    private (int Players, int Inventories, int Items, int Skills, int Archetypes, int Rooms, int Monsters) ReadDatabaseCounts()
    {
        using var db = NewContext();
        return (db.Players.Count(), db.Inventories.Count(), db.Items.Count(), db.Skills.Count(),
            db.Archetypes.Count(), db.Rooms.Count(), db.Monsters.Count());
    }

    #endregion

    #region Seed content (same fixture pattern as FloorFactoryIntegrationTests)

    private void SeedSkills()
    {
        var skills = new List<Skill>();

        for (int i = 1; i <= 19; i += 2)
        {
            for (int k = 1; k < 10; k += 2)
            {
                skills.Add(CreateSkill(TestSkillType.Martial, $"Martial Skill #{i}-{k}", 100 + k * 5, i));
                skills.Add(CreateSkill(TestSkillType.Magical, $"Magical Skill #{i}-{k}", 100 + k * 5, i));
                skills.Add(CreateSkill(TestSkillType.Ultimate, $"Ultimate Skill #{i}-{k}", 200 + k * 5, i));
                skills.Add(CreateSkill(TestSkillType.Boss, $"Boss Skill #{i}-{k}", 200 + k * 5, i));

                skills.Add(CreateSkill(TestSkillType.Support, $"Support Skill #{i}-{k}-Health", 10 + k,
                    i, StatType.Health, TargetType.Self));
                foreach (var stat in new[]
                             { StatType.Attack, StatType.Magic, StatType.Defense, StatType.Resistance, StatType.Speed })
                {
                    skills.Add(CreateSkill(
                        TestSkillType.Support,
                        $"Support Buff #{i}-{k}-{stat}",
                        10 + k, i, stat, TargetType.Self));

                    skills.Add(CreateSkill(
                        TestSkillType.Support,
                        $"Support Debuff #{i}-{k}-{stat}",
                        10 + k, i, stat, TargetType.SingleEnemy, SupportEffectType.Reduce));
                }
            }
        }

        _context.Skills.AddRange(skills);
        _context.SaveChanges();
    }

    private void SeedItems()
    {
        var items = new List<Item>();
        for (int i = 1; i <= 19; i += 2)
        {
            items.Add(CreateItem(TestItemType.Weapon, $"MartialWeapon[{i}]", i, i + 1, i * 2.0M,
                damage: DamageType.Martial));
            items.Add(CreateItem(TestItemType.Weapon, $"MagicalWeapon[{i}]", i, i + 1, i * 2.0M,
                damage: DamageType.Magical));

            foreach (var armorType in Enum.GetValues<ArmorType>())
            {
                items.Add(CreateItem(
                    TestItemType.Armor,
                    $"Armor[{i}-{armorType}]",
                    i,
                    i + 1,
                    i * 2.0M,
                    armor: armorType));
            }

            foreach (var consumableType in Enum.GetValues<ConsumableType>())
            {
                items.Add(CreateItem(
                    TestItemType.Consumable,
                    $"Consumable[{i}-{consumableType}]",
                    i,
                    i + 1,
                    i * 2.0M,
                    consumable: consumableType));
            }

            for (int x = 0; x < 5; x++)
            {
                items.Add(CreateItem(TestItemType.Valuable, $"Valuable[{i}-{x}]", i, i + 1,
                    i * x * 1.0M));
            }
        }

        foreach (var item in items)
        {
            item.IsCore = true;
        }

        _context.Items.AddRange(items);
        _context.SaveChanges();
    }

    private void SeedRooms()
    {
        var rooms = new List<Room>
        {
            new Room
            {
                Name = "Entrance",
                Description = "A test entrance"
            }
        };

        for (int i = 1; i < 65; i++)
        {
            rooms.Add(new Room
            {
                Name = $"Test Room[{i}]",
                Description = $"Test description for room #{i}"
            });
        }

        // First save: insert rooms without connections.
        _context.Rooms.AddRange(rooms);
        _context.SaveChanges();

        // Second step: establish bidirectional connections.
        for (int i = 0; i < rooms.Count - 1; i++)
        {
            rooms[i].East = rooms[i + 1];
            rooms[i + 1].West = rooms[i];
        }

        // Second save: update existing rooms with connections.
        _context.SaveChanges();
    }

    private static Skill CreateSkill(TestSkillType type, string name, int power, int level,
        StatType stat = StatType.Attack, TargetType target = TargetType.SingleEnemy,
        SupportEffectType effectType = SupportEffectType.Boost)
    {
        return type switch
        {
            TestSkillType.Martial =>
                new MartialSkill
                {
                    Name = name,
                    Description = $"Test description for {name}",
                    RequiredLevel = level,
                    Cooldown = 3,
                    ElapsedTime = 10,
                    Power = power,
                    Cost = 2,
                    TargetType = TargetType.SingleEnemy,
                    DamageType = DamageType.Martial,
                    SkillCategory = SkillCategory.Basic
                },
            TestSkillType.Magical =>
                new MagicSkill
                {
                    Name = name,
                    Description = $"Test description for {name}",
                    RequiredLevel = level,
                    Cooldown = 3,
                    ElapsedTime = 10,
                    Power = power,
                    Cost = 2,
                    TargetType = TargetType.SingleEnemy,
                    DamageType = DamageType.Magical,
                    SkillCategory = SkillCategory.Basic
                },
            TestSkillType.Ultimate => new UltimateSkill
            {
                Name = name,
                Description = $"Test description for {name}",
                RequiredLevel = level,
                Cooldown = 3,
                ElapsedTime = 10,
                Power = power,
                Cost = 2,
                TargetType = TargetType.SingleEnemy,
                DamageType = DamageType.Hybrid,
                SkillCategory = SkillCategory.Ultimate
            },
            TestSkillType.Boss => new BossSkill
            {
                Name = name,
                Description = $"Test description for {name}",
                RequiredLevel = level,
                Cost = 10,
                Power = power,
                Cooldown = 8,
                TargetType = TargetType.SingleEnemy,
                DamageType = DamageType.Hybrid,
                SkillCategory = SkillCategory.Ultimate
            },
            _ => new SupportSkill
            {
                Name = name,
                Description = $"Test description for {name}",
                RequiredLevel = level,
                Cooldown = 4,
                ElapsedTime = 10,
                Power = power,
                Cost = 2,
                TargetType = target,
                SkillCategory = SkillCategory.Support,
                Duration = stat == StatType.Health ? 0 : 2,
                StatAffected = stat,
                SupportEffect = effectType
            }
        };
    }

    private static Item CreateItem(TestItemType type, string name, int level, int power, decimal value, DamageType damage = 0, ArmorType armor = 0, ConsumableType consumable = 0)
    {
        return type switch
        {
            TestItemType.Weapon => new Weapon
            {
                Name = name,
                Description = "A test weapon.",
                Value = value,
                RequiredLevel = level,
                DamageType = damage,
                AttackPower = power,
                Durability = 3
            },
            TestItemType.Armor => new Armor
            {
                Name = name,
                Description = "A test armor.",
                Value = value,
                RequiredLevel = level,
                DefensePower = power,
                Resistance = power / 2,
                ArmorType = armor,
                Durability = 3
            },
            TestItemType.Consumable => new Consumable()
            {
                Name = name,
                Description = "A test consumable.",
                Value = value,
                RequiredLevel = level,
                ConsumableType = consumable,
                Power = power,
                Durability = 3
            },
            _ => new Valuable()
            {
                Name = name,
                Description = "A test valuable.",
                Value = value,
                RequiredLevel = level,
                Durability = 3
            }
        };
    }

    #endregion
}