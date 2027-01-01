using ConsoleGame.GameDao;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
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
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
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

    private Player ReloadRuntimePlayer(int playerId)
    {
        _context.ChangeTracker.Clear();

        return _playerDao.GetPlayerByIdNoTracking(playerId)
               ?? throw new AssertFailedException(
                   $"Failed to reload player {playerId}.");
    }

    private Player SaveAndReloadRuntimePlayer(Player player)
    {
        _playerDao.SavePlayerState(player);

        return ReloadRuntimePlayer(player.Id);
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


    #region Archetype Progression Persistence

    private Archetype SeedCoreArchetype(
        ArchetypeType archetypeType = ArchetypeType.Martial)
    {
        var archetype = CreateArchetype(
            $"Core {archetypeType} Archetype",
            archetypeType);

        archetype.IsCore = true;

        _context.Archetypes.Add(archetype);
        _context.SaveChanges();

        return archetype;
    }

    private IPlayer CreateCharacterUsingArchetype(string name, int archetypeId)
    {
        var input = new Mock<IInputManager>(MockBehavior.Strict);
        var output = new Mock<IOutputManager>();
        var archetypeDao = new ArchetypeDao(_context);

        input.Setup(i => i.ReadOptionalString("\nWhat is the name of your character?", null))
            .Returns(name);

        input.Setup(i => i.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                $"Select the archetype of {name}",
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((List<Archetype> archetypes, Func<Archetype, string> _, string _,
                    Func<Archetype, ConsoleColor>? _) =>
                archetypes.Single(archetype => archetype.Id == archetypeId));

        var helper = new PlayerHelper(input.Object, output.Object, _playerDao,
            archetypeDao, NullLogger<PlayerHelper>.Instance);

        var player = helper.InitializePlayer(true)
                     ?? throw new AssertFailedException("Campaign character creation failed.");

        Assert.IsTrue(player.Id > 0);
        Assert.IsTrue(player.Inventory.Id > 0);
        Assert.AreEqual(name, player.Name);
        Assert.AreEqual(archetypeId, player.Archetype.Id);
        Assert.AreEqual(1, player.Level);
        Assert.AreSame(player, player.Inventory.Player);

        input.Verify(i => i.ReadOptionalString("\nWhat is the name of your character?", null), Times.Once);

        input.Verify(i => i.Selector(
            It.IsAny<List<Archetype>>(),
            It.IsAny<Func<Archetype, string>>(),
            $"Select the archetype of {name}",
            It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Once);

        input.VerifyNoOtherCalls();

        return player;
    }

    private IPlayer LoadAdventureCharacter(int playerId)
    {
        var input = new Mock<IInputManager>(MockBehavior.Strict);
        var output = new Mock<IOutputManager>();

        input.Setup(i => i.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                "Select a character to play with",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((List<Player> players, Func<Player, string> _, string _, Func<Player, ConsoleColor>? _) =>
                players.Single(player => player.Id == playerId));

        var helper = new PlayerHelper(input.Object, output.Object, _playerDao,
            new ArchetypeDao(_context), NullLogger<PlayerHelper>.Instance);

        var player = helper.InitializePlayer(false)
                     ?? throw new AssertFailedException("Adventure character initialization failed.");

        Assert.AreEqual(playerId, player.Id);
        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Assert.AreSame(player, player.Inventory.Player);

        input.Verify(i => i.Selector(
            It.IsAny<List<Player>>(),
            It.IsAny<Func<Player, string>>(),
            "Select a character to play with",
            It.IsAny<Func<Player, ConsoleColor>?>()), Times.Once);

        input.VerifyNoOtherCalls();

        return player;
    }

    private static decimal[] CaptureProgressionStats(
        Archetype archetype)
    {
        return
        [
            archetype.AttackBonus,
            archetype.MagicBonus,
            archetype.DefenseBonus,
            archetype.ResistanceBonus,
            archetype.Speed,
            archetype.MaxResource,
            archetype.RecoveryRate
        ];
    }

    private Archetype ReloadArchetypeDefinition(int archetypeId)
    {
        return _context.Archetypes
            .AsNoTracking()
            .Single(archetype => archetype.Id == archetypeId);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void SavePlayerState_LevelUp_DoesNotModifyCoreArchetype(
        ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = SeedCoreArchetype(archetypeType);
        var archetypeId = archetype.Id;

        var originalStats =
            CaptureProgressionStats(archetype);

        var player = CreateCharacterUsingArchetype(
            "Campaign Character",
            archetypeId);

        // Act
        player.LevelUp();
        player.LevelUp();

        _playerDao.SavePlayerState((Player)player);
        _context.ChangeTracker.Clear();

        var savedDefinition =
            ReloadArchetypeDefinition(archetypeId);

        // Assert
        Assert.AreEqual(3, player.Level);

        Assert.IsTrue(savedDefinition.IsCore);

        CollectionAssert.AreEqual(
            originalStats,
            CaptureProgressionStats(savedDefinition),
            "Saving character progression modified the core archetype.");

        Assert.AreEqual(
            archetypeType,
            savedDefinition.ArchetypeType);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void SavePlayerState_LevelUp_DoesNotModifyOtherSavedCharacter(
        ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = SeedCoreArchetype(archetypeType);
        var archetypeId = archetype.Id;

        var firstPlayer = CreateCharacterUsingArchetype(
            "First Character",
            archetypeId);

        var secondPlayer = CreateCharacterUsingArchetype(
            "Second Character",
            archetypeId);

        var firstPlayerId = firstPlayer.Id;
        var secondPlayerId = secondPlayer.Id;

        var originalSecondStats =
            CaptureProgressionStats(
                secondPlayer.Archetype);

        var originalSecondLevel = secondPlayer.Level;
        var originalSecondHealth = secondPlayer.MaxHealth;
        var originalSecondGold = secondPlayer.Inventory.Gold;
        var originalSecondCapacity = secondPlayer.Inventory.Capacity;

        // Act
        firstPlayer.LevelUp();
        firstPlayer.LevelUp();

        _playerDao.SavePlayerState((Player)firstPlayer);
        _context.ChangeTracker.Clear();

        var savedFirstPlayer = Reload(firstPlayerId);
        var savedSecondPlayer = Reload(secondPlayerId);

        // Assert
        Assert.AreEqual(3, savedFirstPlayer.Level);

        Assert.AreEqual(
            originalSecondLevel,
            savedSecondPlayer.Level);

        Assert.AreEqual(
            originalSecondHealth,
            savedSecondPlayer.MaxHealth);

        Assert.AreEqual(
            originalSecondGold,
            savedSecondPlayer.Inventory.Gold);

        Assert.AreEqual(
            originalSecondCapacity,
            savedSecondPlayer.Inventory.Capacity);

        CollectionAssert.AreEqual(
            originalSecondStats,
            CaptureProgressionStats(
                savedSecondPlayer.Archetype),
            "Saving the first character modified the second character's stats.");
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void AddPlayer_AfterExperiencedCharacterSaved_UsesOriginalBaseStats(
        ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = SeedCoreArchetype(archetypeType);
        var archetypeId = archetype.Id;

        var originalStats =
            CaptureProgressionStats(archetype);

        var experiencedPlayer =
            CreateCharacterUsingArchetype(
                "Experienced Character",
                archetypeId);

        for (var level = 2; level <= 20; level++)
        {
            experiencedPlayer.LevelUp();
        }

        _playerDao.SavePlayerState((Player)experiencedPlayer);
        _context.ChangeTracker.Clear();

        // Act
        var newPlayer = CreateCharacterUsingArchetype(
            "New Character",
            archetypeId);

        var newPlayerId = newPlayer.Id;

        _context.ChangeTracker.Clear();

        var savedNewPlayer = Reload(newPlayerId);

        // Assert
        Assert.AreEqual(1, savedNewPlayer.Level);

        CollectionAssert.AreEqual(
            originalStats,
            CaptureProgressionStats(
                newPlayer.Archetype),
            "New character received inflated starting stats.");

        CollectionAssert.AreEqual(
            originalStats,
            CaptureProgressionStats(
                savedNewPlayer.Archetype),
            "Persisted new character has incorrect starting stats.");

        CollectionAssert.AreEqual(
            originalStats,
            CaptureProgressionStats(
                ReloadArchetypeDefinition(archetypeId)));
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void SavePlayerState_DetachedPlayerLevelUp_PreservesProgressionAfterReload(
        ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = SeedCoreArchetype(archetypeType);
        var archetypeId = archetype.Id;

        var originalStats =
            CaptureProgressionStats(archetype);

        var createdPlayer = CreateCharacterUsingArchetype(
            "Detached Campaign Character",
            archetypeId);

        var playerId = createdPlayer.Id;

        _context.ChangeTracker.Clear();

        var player = ReloadRuntimePlayer(playerId);

        // Act
        player.LevelUp();
        player.LevelUp();

        var expectedStats =
            CaptureProgressionStats(player.Archetype);

        var expectedLevel = player.Level;
        var expectedHealth = player.MaxHealth;
        var expectedGold = player.Inventory.Gold;
        var expectedCapacity = player.Inventory.Capacity;

        CollectionAssert.AreNotEqual(
            originalStats,
            expectedStats,
            "The character must actually gain archetype stats.");

        var savedPlayer = SaveAndReloadRuntimePlayer(player);

        // Assert
        Assert.AreEqual(expectedLevel, savedPlayer.Level);
        Assert.AreEqual(expectedHealth, savedPlayer.MaxHealth);

        Assert.AreEqual(
            expectedGold,
            savedPlayer.Inventory.Gold);

        Assert.AreEqual(
            expectedCapacity,
            savedPlayer.Inventory.Capacity);

        CollectionAssert.AreEqual(
            expectedStats,
            CaptureProgressionStats(
                savedPlayer.Archetype),
            "Individual archetype progression was lost during saving.");

        CollectionAssert.AreEqual(
            originalStats,
            CaptureProgressionStats(
                ReloadArchetypeDefinition(archetypeId)),
            "Saving individual progression changed the archetype definition.");
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void InitializePlayer_RepeatedAdventureLoads_DoNotDuplicateLevelBonuses(
        ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = SeedCoreArchetype(archetypeType);
        var archetypeId = archetype.Id;

        var player = CreateCharacterUsingArchetype(
            "Experienced Character",
            archetypeId);

        for (var level = 2; level <= 5; level++)
        {
            player.LevelUp();
        }

        var expectedStats =
            CaptureProgressionStats(player.Archetype);

        var expectedLevel = player.Level;
        var expectedHealth = player.MaxHealth;
        var expectedGold = player.Inventory.Gold;
        var expectedCapacity = player.Inventory.Capacity;

        _playerDao.SavePlayerState((Player)player);
        _context.ChangeTracker.Clear();

        // Act and Assert
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var loadedPlayer =
                LoadAdventureCharacter(player.Id);

            Assert.AreEqual(
                expectedLevel,
                loadedPlayer.Level);

            Assert.AreEqual(
                expectedHealth,
                loadedPlayer.MaxHealth);

            Assert.AreEqual(
                expectedHealth,
                loadedPlayer.CurrentHealth);

            Assert.AreEqual(
                expectedGold,
                loadedPlayer.Inventory.Gold);

            Assert.AreEqual(
                expectedCapacity,
                loadedPlayer.Inventory.Capacity);

            CollectionAssert.AreEqual(
                expectedStats,
                CaptureProgressionStats(
                    loadedPlayer.Archetype),
                $"Unexpected stat progression on load {attempt + 1}.");

            Assert.AreEqual(
                loadedPlayer.Archetype.MaxResource,
                loadedPlayer.Archetype.CurrentResource);

            _context.ChangeTracker.Clear();
        }
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void InitializePlayer_TemporaryAdventureProgression_DoesNotModifySavedCharacter(
        ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = SeedCoreArchetype(archetypeType);
        var archetypeId = archetype.Id;

        var originalDefinitionStats =
            CaptureProgressionStats(archetype);

        var campaignPlayer =
            CreateCharacterUsingArchetype(
                "Saved Campaign Character",
                archetypeId);

        var playerId = campaignPlayer.Id;

        _context.ChangeTracker.Clear();

        var originalPlayer = Reload(playerId);

        var originalStats =
            CaptureProgressionStats(
                originalPlayer.Archetype);

        var originalLevel = originalPlayer.Level;
        var originalHealth = originalPlayer.MaxHealth;
        var originalGold = originalPlayer.Inventory.Gold;
        var originalCapacity = originalPlayer.Inventory.Capacity;

        var adventurePlayer =
            LoadAdventureCharacter(playerId);

        // Act
        adventurePlayer.LevelUp();
        adventurePlayer.LevelUp();
        adventurePlayer.LevelUp();

        // Do not call SavePlayerState().
        // SaveChanges simulates an unrelated database operation
        // in the same context.
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var savedPlayer = Reload(playerId);

        // Assert
        Assert.AreEqual(
            originalLevel + 3,
            adventurePlayer.Level);

        Assert.AreEqual(
            originalLevel,
            savedPlayer.Level);

        Assert.AreEqual(
            originalHealth,
            savedPlayer.MaxHealth);

        Assert.AreEqual(
            originalGold,
            savedPlayer.Inventory.Gold);

        Assert.AreEqual(
            originalCapacity,
            savedPlayer.Inventory.Capacity);

        CollectionAssert.AreEqual(
            originalStats,
            CaptureProgressionStats(
                savedPlayer.Archetype));

        CollectionAssert.AreEqual(
            originalDefinitionStats,
            CaptureProgressionStats(
                ReloadArchetypeDefinition(archetypeId)));

        CollectionAssert.AreNotEqual(
            originalStats,
            CaptureProgressionStats(
                adventurePlayer.Archetype));
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void InitializePlayer_UnsavedCampaignProgression_DoesNotLeakThroughUnrelatedSave(
        ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = SeedCoreArchetype(archetypeType);
        var archetypeId = archetype.Id;

        var originalStats =
            CaptureProgressionStats(archetype);

        var player = CreateCharacterUsingArchetype(
            "Unsaved Campaign Character",
            archetypeId);

        var playerId = player.Id;

        // Act
        player.LevelUp();

        // An unrelated SaveChanges must not accidentally
        // persist runtime archetype progression.
        _context.SaveChanges();
        _context.ChangeTracker.Clear();

        var savedPlayer = Reload(playerId);

        var savedDefinition =
            ReloadArchetypeDefinition(archetypeId);

        // Assert
        Assert.AreEqual(2, player.Level);
        Assert.AreEqual(1, savedPlayer.Level);

        CollectionAssert.AreEqual(
            originalStats,
            CaptureProgressionStats(
                savedDefinition),
            "Unsaved runtime progression leaked into the database.");

        CollectionAssert.AreEqual(
            originalStats,
            CaptureProgressionStats(
                savedPlayer.Archetype));
    }

    #endregion
}