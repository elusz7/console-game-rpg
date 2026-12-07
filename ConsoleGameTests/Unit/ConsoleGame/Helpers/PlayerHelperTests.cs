using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;
using Moq;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class PlayerHelperTests
{
    private Mock<IInputManager> _inputManager = null!;
    private Mock<IOutputManager> _outputManager = null!;
    private Mock<IPlayerDao> _playerDao = null!;
    private Mock<IArchetypeDao> _archetypeDao = null!;

    private PlayerHelper _helper = null!;

    [TestInitialize]
    public void Initialize()
    {
        _inputManager = new Mock<IInputManager>();
        _outputManager = new Mock<IOutputManager>();
        _playerDao = new Mock<IPlayerDao>();
        _archetypeDao = new Mock<IArchetypeDao>();

        _helper = new PlayerHelper(
            _inputManager.Object,
            _outputManager.Object,
            _playerDao.Object,
            _archetypeDao.Object, NullLogger<PlayerHelper>.Instance);
    }

    [TestMethod]
    public void SavePlayer_ValidPlayer_CallsSavePlayerState()
    {
        // Arrange
        var player = new Player
        {
            Name = "Test Player"
        };

        // Act
        _helper.SavePlayer(player);

        // Assert
        _playerDao.Verify(
            dao => dao.SavePlayerState(player),
            Times.Once);
    }

    [TestMethod]
    public void SavePlayer_ValidPlayer_DoesNotCallLegacyPersistenceMethods()
    {
        // Arrange
        var player = new Player
        {
            Name = "Test Player"
        };

        // Act
        _helper.SavePlayer(player);

        // Assert
        _playerDao.Verify(
            dao => dao.GetPlayerByName(It.IsAny<string>()),
            Times.Never);

        _playerDao.Verify(
            dao => dao.AddPlayer(It.IsAny<Player>()),
            Times.Never);

        _playerDao.Verify(
            dao => dao.UpdatePlayer(It.IsAny<Player>()),
            Times.Never);
    }

    [TestMethod]
    public void SavePlayer_CalledTwice_CallsSavePlayerStateTwice()
    {
        // Arrange
        var player = new Player
        {
            Name = "Test Player"
        };

        // Act
        _helper.SavePlayer(player);
        _helper.SavePlayer(player);

        // Assert
        _playerDao.Verify(
            dao => dao.SavePlayerState(player),
            Times.Exactly(2));
    }


    #region Archetype Progression Isolation

    private void ConfigureCharacterCreation(Archetype archetype)
    {
        var characterNumber = 0;

        _inputManager
            .Setup(i => i.ReadString(
                It.IsAny<string>(),
                It.IsAny<string[]?>()))
            .Returns(() => $"Test Character {++characterNumber}");

        _archetypeDao
            .Setup(d => d.GetAllArchetypes())
            .Returns([archetype]);

        _inputManager
            .Setup(i => i.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Archetype, ConsoleColor>>()))
            .Returns(archetype);

        var playerId = 0;

        _playerDao
            .Setup(d => d.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(player =>
            {
                player.Id = ++playerId;
                player.Inventory.Id = player.Id;
            });
    }

    private Player CreateCampaignCharacter()
    {
        return _helper.InitializePlayer(true)
               ?? throw new AssertFailedException(
                   "Campaign character initialization failed.");
    }

    private static int[] CaptureArchetypeProgressionStats(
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

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    public void InitializePlayer_SameArchetype_CreatesIndependentRuntimeInstances(
        ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = CreateArchetype(
            "Shared Archetype",
            archetypeType);

        archetype.Id = 1;
        archetype.IsCore = true;

        ConfigureCharacterCreation(archetype);

        // Act
        var firstPlayer = CreateCampaignCharacter();
        var secondPlayer = CreateCampaignCharacter();

        // Assert
        Assert.AreNotSame(firstPlayer, secondPlayer);

        Assert.AreEqual(1, firstPlayer.Level);
        Assert.AreEqual(1, secondPlayer.Level);

        Assert.AreNotSame(
            firstPlayer.Archetype,
            secondPlayer.Archetype,
            "Players must not share mutable runtime archetypes.");

        Assert.AreNotSame(
            archetype,
            firstPlayer.Archetype);

        Assert.AreNotSame(
            archetype,
            secondPlayer.Archetype);

        CollectionAssert.AreEqual(
            CaptureArchetypeProgressionStats(archetype),
            CaptureArchetypeProgressionStats(
                firstPlayer.Archetype));

        CollectionAssert.AreEqual(
            CaptureArchetypeProgressionStats(archetype),
            CaptureArchetypeProgressionStats(
                secondPlayer.Archetype));
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    public void InitializePlayer_OneCharacterLevelsUp_DoesNotModifyOtherCharacter(
        ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = CreateArchetype(
            "Shared Archetype",
            archetypeType);

        archetype.Id = 1;
        archetype.IsCore = true;

        ConfigureCharacterCreation(archetype);

        var firstPlayer = CreateCampaignCharacter();
        var secondPlayer = CreateCampaignCharacter();

        var originalFirstStats =
            CaptureArchetypeProgressionStats(
                firstPlayer.Archetype);

        var originalSecondStats =
            CaptureArchetypeProgressionStats(
                secondPlayer.Archetype);

        var originalSecondHealth = secondPlayer.MaxHealth;
        var originalSecondGold = secondPlayer.Inventory.Gold;
        var originalSecondCapacity = secondPlayer.Inventory.Capacity;

        // Act
        firstPlayer.LevelUp();

        // Assert
        Assert.AreEqual(2, firstPlayer.Level);
        Assert.AreEqual(1, secondPlayer.Level);

        CollectionAssert.AreNotEqual(
            originalFirstStats,
            CaptureArchetypeProgressionStats(
                firstPlayer.Archetype));

        CollectionAssert.AreEqual(
            originalSecondStats,
            CaptureArchetypeProgressionStats(
                secondPlayer.Archetype),
            "Leveling one character modified another character's stats.");

        Assert.AreEqual(
            originalSecondHealth,
            secondPlayer.MaxHealth);

        Assert.AreEqual(
            originalSecondGold,
            secondPlayer.Inventory.Gold);

        Assert.AreEqual(
            originalSecondCapacity,
            secondPlayer.Inventory.Capacity);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    public void InitializePlayer_MultipleLevelUps_DoNotModifyArchetypeDefinition(
        ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = CreateArchetype(
            "Core Archetype",
            archetypeType);

        archetype.Id = 1;
        archetype.IsCore = true;

        var originalStats =
            CaptureArchetypeProgressionStats(archetype);

        ConfigureCharacterCreation(archetype);

        var player = CreateCampaignCharacter();

        // Act
        for (var level = 2; level <= 10; level++)
        {
            player.LevelUp();
        }

        // Assert
        Assert.AreEqual(10, player.Level);

        CollectionAssert.AreNotEqual(
            originalStats,
            CaptureArchetypeProgressionStats(
                player.Archetype));

        CollectionAssert.AreEqual(
            originalStats,
            CaptureArchetypeProgressionStats(archetype),
            "Character progression modified the core archetype.");
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    public void InitializePlayer_PreviousCharacterLeveledUp_NewCharacterHasBaseStats(
        ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = CreateArchetype(
            "Shared Archetype",
            archetypeType);

        archetype.Id = 1;
        archetype.IsCore = true;

        var originalStats =
            CaptureArchetypeProgressionStats(archetype);

        ConfigureCharacterCreation(archetype);

        var experiencedPlayer = CreateCampaignCharacter();

        for (var level = 2; level <= 20; level++)
        {
            experiencedPlayer.LevelUp();
        }

        // Act
        var newPlayer = CreateCampaignCharacter();

        // Assert
        Assert.AreEqual(20, experiencedPlayer.Level);
        Assert.AreEqual(1, newPlayer.Level);

        CollectionAssert.AreEqual(
            originalStats,
            CaptureArchetypeProgressionStats(
                newPlayer.Archetype),
            "A new character inherited another character's progression.");

        CollectionAssert.AreNotEqual(
            CaptureArchetypeProgressionStats(
                experiencedPlayer.Archetype),
            CaptureArchetypeProgressionStats(
                newPlayer.Archetype));

        Assert.AreEqual(
            (int)Math.Round(archetype.HealthBase * 1.5),
            newPlayer.MaxHealth);

        Assert.AreEqual(
            newPlayer.Archetype.MaxResource,
            newPlayer.Archetype.CurrentResource);
    }

    [TestMethod]
    public void InitializePlayer_ResourceConsumption_DoesNotAffectOtherCharacters()
    {
        // Arrange
        var archetype = CreateArchetype(
            "Shared Warrior",
            ArchetypeType.Martial);

        archetype.Id = 1;
        archetype.IsCore = true;

        ConfigureCharacterCreation(archetype);

        var firstPlayer = CreateCampaignCharacter();
        var secondPlayer = CreateCampaignCharacter();

        var originalResource =
            secondPlayer.Archetype.CurrentResource;

        Assert.IsTrue(originalResource >= 3);

        // Act
        firstPlayer.UseResource(3);

        // Assert
        Assert.AreEqual(
            originalResource - 3,
            firstPlayer.Archetype.CurrentResource);

        Assert.AreEqual(
            originalResource,
            secondPlayer.Archetype.CurrentResource,
            "Resource consumption affected another character.");
    }

    #endregion
}