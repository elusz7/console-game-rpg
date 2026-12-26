using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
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

    private static Player NewInitializedPlayer()
    {
        var player = new Player { Id = 21, Name = "Test Player", Archetype = CreateArchetype("Warrior", ArchetypeType.Martial) };
        player.Initialize();
        player.Inventory.Id = 34;
        return player;
    }

    [TestMethod]
    public void SavePlayer_ValidPlayer_CallsSavePlayerState()
    {
        // Arrange
        var player = NewInitializedPlayer();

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
        var player = NewInitializedPlayer();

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
        var player = NewInitializedPlayer();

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

    private static decimal[] CaptureArchetypeProgressionStats(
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
    [DataRow(ArchetypeType.Hybrid)]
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
    [DataRow(ArchetypeType.Hybrid)]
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
    [DataRow(ArchetypeType.Hybrid)]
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
    [DataRow(ArchetypeType.Hybrid)]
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
            (int)Math.Round(archetype.HealthBase * 1.5) + 10,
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

    [TestMethod]
    public void SavePlayer_NullPlayer_ThrowsBeforeCallingDao()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _helper.SavePlayer(null!));

        Assert.AreEqual("player", exception.ParamName);
        _playerDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SavePlayer_ValidPlayer_PassesCurrentStateWithoutReinitializing()
    {
        var player = NewInitializedPlayer();
        player.LevelUp();
        player.CurrentHealth = 3;
        player.UseResource(2);
        var item = new Weapon { Name = "Sword", RequiredLevel = 1, Durability = 7, AttackPower = 10, DamageType = DamageType.Martial };
        player.Inventory.AddItem(item);
        player.Equip(item);
        var inventory = player.Inventory;
        var level = player.Level;
        var gold = inventory.Gold;
        var resource = player.Archetype.CurrentResource;
        var maxHealth = player.MaxHealth;

        _helper.SavePlayer(player);

        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once);
        Assert.AreSame(inventory, player.Inventory);
        Assert.AreSame(item, player.Equipment.Single());
        Assert.AreEqual(level, player.Level);
        Assert.AreEqual(3, player.CurrentHealth);
        Assert.AreEqual(maxHealth, player.MaxHealth);
        Assert.AreEqual(resource, player.Archetype.CurrentResource);
        Assert.AreEqual(gold, inventory.Gold);
        Assert.AreEqual(7, item.Durability);
        _inputManager.VerifyNoOtherCalls();
        _archetypeDao.VerifyNoOtherCalls();
        _playerDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_SameArchetype_CreatesIndependentInventories()
    {
        var definition = CreateArchetype("Shared Warrior", ArchetypeType.Martial);
        ConfigureCharacterCreation(definition);
        var first = CreateCampaignCharacter();
        var second = CreateCampaignCharacter();
        var secondGold = second.Inventory.Gold;

        first.Inventory.Gold += 100;
        first.Inventory.AddItem(new Weapon { Name = "Sword", RequiredLevel = 1, Durability = 10, DamageType = DamageType.Martial });

        Assert.AreNotSame(first.Inventory, second.Inventory);
        Assert.AreNotSame(first.Inventory.Items, second.Inventory.Items);
        Assert.AreSame(first, first.Inventory.Player);
        Assert.AreSame(second, second.Inventory.Player);
        Assert.AreEqual(secondGold, second.Inventory.Gold);
        Assert.AreEqual(0, second.Inventory.Items.Count);
    }
}