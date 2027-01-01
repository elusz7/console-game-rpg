using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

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
            _archetypeDao.Object,
            NullLogger<PlayerHelper>.Instance);
    }

    #region Persistence Tests

    [TestMethod]
    public void SavePlayer_ValidPlayer_CallsSavePlayerState()
    {
        var player = NewInitializedPlayer();

        _helper.SavePlayer(player);

        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once);
    }

    [TestMethod]
    public void SavePlayer_ValidPlayer_DoesNotCallLegacyPersistenceMethods()
    {
        var player = NewInitializedPlayer();

        _helper.SavePlayer(player);

        _playerDao.Verify(d => d.GetPlayerByName(It.IsAny<string>()), Times.Never);
        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Never);
        _playerDao.Verify(d => d.UpdatePlayer(It.IsAny<Player>()), Times.Never);

        _playerDao.Verify(d => d.SavePlayerState(player), Times.Once);
    }

    [TestMethod]
    public void SavePlayer_CalledTwice_CallsSavePlayerStateTwice()
    {
        var player = NewInitializedPlayer();

        _helper.SavePlayer(player);
        _helper.SavePlayer(player);

        _playerDao.Verify(d => d.SavePlayerState(player), Times.Exactly(2));
    }

    [TestMethod]
    public void SavePlayer_NullPlayer_ThrowsBeforeCallingDao()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(
            () => _helper.SavePlayer(null!));

        Assert.AreEqual("player", exception.ParamName);

        _playerDao.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SavePlayer_ValidPlayer_PassesCurrentStateWithoutReinitializing()
    {
        // Arrange
        var player = NewInitializedPlayer();

        player.LevelUp();
        player.CurrentHealth = 3;
        player.UseResource(2);

        var item = new Weapon
        {
            Name = "Sword",
            RequiredLevel = 1,
            Durability = 7,
            AttackPower = 10,
            DamageType = DamageType.Martial
        };

        player.Inventory.AddItem(item);
        player.Equip(item);

        var inventory = player.Inventory;
        var level = player.Level;
        var gold = inventory.Gold;
        var resource = player.Archetype.CurrentResource;
        var maxHealth = player.MaxHealth;

        // Act
        _helper.SavePlayer(player);

        // Assert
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

    #endregion

    #region Archetype Progression Isolation

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void InitializePlayer_SameArchetype_CreatesIndependentRuntimeInstances(ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = NewArchetype("Shared Archetype", archetypeType);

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

        Assert.AreNotSame(archetype, firstPlayer.Archetype);
        Assert.AreNotSame(archetype, secondPlayer.Archetype);

        Assert.AreEqual(archetype.Id, firstPlayer.Archetype.Id);
        Assert.AreEqual(archetype.Id, secondPlayer.Archetype.Id);

        CollectionAssert.AreEqual(
            CaptureArchetypeProgressionStats(archetype),
            CaptureArchetypeProgressionStats(firstPlayer.Archetype));

        CollectionAssert.AreEqual(
            CaptureArchetypeProgressionStats(archetype),
            CaptureArchetypeProgressionStats(secondPlayer.Archetype));
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void InitializePlayer_OneCharacterLevelsUp_DoesNotModifyOtherCharacter(ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = NewArchetype("Shared Archetype", archetypeType);

        ConfigureCharacterCreation(archetype);

        var firstPlayer = CreateCampaignCharacter();
        var secondPlayer = CreateCampaignCharacter();

        var originalFirstStats = CaptureArchetypeProgressionStats(firstPlayer.Archetype);
        var originalSecondStats = CaptureArchetypeProgressionStats(secondPlayer.Archetype);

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
            CaptureArchetypeProgressionStats(firstPlayer.Archetype));

        CollectionAssert.AreEqual(
            originalSecondStats,
            CaptureArchetypeProgressionStats(secondPlayer.Archetype),
            "Leveling one character modified another character's stats.");

        Assert.AreEqual(originalSecondHealth, secondPlayer.MaxHealth);
        Assert.AreEqual(originalSecondGold, secondPlayer.Inventory.Gold);
        Assert.AreEqual(originalSecondCapacity, secondPlayer.Inventory.Capacity);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void InitializePlayer_MultipleLevelUps_DoNotModifyArchetypeDefinition(ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = NewArchetype("Core Archetype", archetypeType);

        var originalStats = CaptureArchetypeProgressionStats(archetype);

        ConfigureCharacterCreation(archetype);

        var player = CreateCampaignCharacter();

        // Act
        for (var level = 2; level <= 10; level++)
            player.LevelUp();

        // Assert
        Assert.AreEqual(10, player.Level);

        CollectionAssert.AreNotEqual(
            originalStats,
            CaptureArchetypeProgressionStats(player.Archetype));

        CollectionAssert.AreEqual(
            originalStats,
            CaptureArchetypeProgressionStats(archetype),
            "Character progression modified the core archetype.");

        Assert.IsTrue(archetype.IsCore);
        Assert.AreEqual("Core Archetype", archetype.Name);
    }

    [DataTestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void InitializePlayer_PreviousCharacterLeveledUp_NewCharacterHasBaseStats(ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = NewArchetype("Shared Archetype", archetypeType);

        var originalStats = CaptureArchetypeProgressionStats(archetype);

        ConfigureCharacterCreation(archetype);

        var experiencedPlayer = CreateCampaignCharacter();

        for (var level = 2; level <= 20; level++)
            experiencedPlayer.LevelUp();

        // Act
        var newPlayer = CreateCampaignCharacter();

        // Assert
        Assert.AreEqual(20, experiencedPlayer.Level);
        Assert.AreEqual(1, newPlayer.Level);

        CollectionAssert.AreEqual(
            originalStats,
            CaptureArchetypeProgressionStats(newPlayer.Archetype),
            "A new character inherited another character's progression.");

        CollectionAssert.AreNotEqual(
            CaptureArchetypeProgressionStats(experiencedPlayer.Archetype),
            CaptureArchetypeProgressionStats(newPlayer.Archetype));

        Assert.AreEqual(
            (int)Math.Round(archetype.HealthBase * 1.5) + 10,
            newPlayer.MaxHealth);

        Assert.AreEqual(newPlayer.MaxHealth, newPlayer.CurrentHealth);

        Assert.AreEqual(
            newPlayer.Archetype.MaxResource,
            newPlayer.Archetype.CurrentResource);
    }

    [TestMethod]
    public void InitializePlayer_ResourceConsumption_DoesNotAffectOtherCharacters()
    {
        // Arrange
        var archetype = NewArchetype("Shared Warrior", ArchetypeType.Martial);

        ConfigureCharacterCreation(archetype);

        var firstPlayer = CreateCampaignCharacter();
        var secondPlayer = CreateCampaignCharacter();

        var originalResource = secondPlayer.Archetype.CurrentResource;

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

    #region Inventory and Character Isolation

    [TestMethod]
    public void InitializePlayer_SameArchetype_CreatesIndependentInventories()
    {
        // Arrange
        var definition = NewArchetype("Shared Warrior", ArchetypeType.Martial);

        ConfigureCharacterCreation(definition);

        var first = CreateCampaignCharacter();
        var second = CreateCampaignCharacter();

        var secondGold = second.Inventory.Gold;

        // Act
        first.Inventory.Gold += 100;

        first.Inventory.AddItem(new Weapon
        {
            Name = "Sword",
            RequiredLevel = 1,
            Durability = 10,
            DamageType = DamageType.Martial
        });

        // Assert
        Assert.AreNotSame(first.Inventory, second.Inventory);
        Assert.AreNotSame(first.Inventory.Items, second.Inventory.Items);

        Assert.AreSame(first, first.Inventory.Player);
        Assert.AreSame(second, second.Inventory.Player);

        Assert.AreEqual(secondGold, second.Inventory.Gold);
        Assert.AreEqual(0, second.Inventory.Items.Count);
        Assert.AreEqual(1, first.Inventory.Items.Count);
    }

    [TestMethod]
    public void InitializePlayer_MultipleCharacters_PreservesIndependentNamesAndPersistenceIdentities()
    {
        // Arrange
        var definition = NewArchetype("Shared Warrior", ArchetypeType.Martial);

        ConfigureCharacterCreation(definition);

        // Act
        var first = CreateCampaignCharacter();
        var second = CreateCampaignCharacter();

        // Assert
        Assert.AreEqual("Test Character 1", first.Name);
        Assert.AreEqual("Test Character 2", second.Name);

        Assert.IsTrue(first.Id > 0);
        Assert.IsTrue(second.Id > 0);
        Assert.AreNotEqual(first.Id, second.Id);

        Assert.IsTrue(first.Inventory.Id > 0);
        Assert.IsTrue(second.Inventory.Id > 0);
        Assert.AreNotEqual(first.Inventory.Id, second.Inventory.Id);

        Assert.AreEqual(definition.Id, first.Archetype.Id);
        Assert.AreEqual(definition.Id, second.Archetype.Id);

        Assert.AreNotSame(first.Archetype, second.Archetype);

        _playerDao.Verify(d => d.AddPlayer((Player)first), Times.Once);
        _playerDao.Verify(d => d.AddPlayer((Player)second), Times.Once);

        _archetypeDao.Verify(d => d.GetAllArchetypes(), Times.Exactly(2));

        _inputManager.Verify(i => i.ReadOptionalString(
            CharacterNamePrompt, null), Times.Exactly(2));

        _inputManager.Verify(i => i.ReadString(
            It.IsAny<string>(),
            It.IsAny<string[]?>()), Times.Never);
    }

    [TestMethod]
    public void InitializePlayer_MultipleCharacters_DoesNotModifySharedDefinition()
    {
        // Arrange
        var definition = NewArchetype("Shared Warrior", ArchetypeType.Martial);

        var originalStats = CaptureArchetypeProgressionStats(definition);
        var originalHealthBase = definition.HealthBase;
        var originalName = definition.Name;
        var originalId = definition.Id;
        var originalCoreFlag = definition.IsCore;

        ConfigureCharacterCreation(definition);

        // Act
        var first = CreateCampaignCharacter();
        var second = CreateCampaignCharacter();

        first.LevelUp();
        first.UseResource(2);

        second.LevelUp();
        second.LevelUp();

        // Assert
        CollectionAssert.AreEqual(
            originalStats,
            CaptureArchetypeProgressionStats(definition));

        Assert.AreEqual(originalHealthBase, definition.HealthBase);
        Assert.AreEqual(originalName, definition.Name);
        Assert.AreEqual(originalId, definition.Id);
        Assert.AreEqual(originalCoreFlag, definition.IsCore);
    }

    #endregion

    #region Initialization Recovery

    [TestMethod]
    public void InitializePlayer_Campaign_NameCancelledThenRetried_CreatesOnlyConfirmedCharacter()
    {
        // Arrange
        var definition = NewArchetype("Warrior", ArchetypeType.Martial);

        ConfigureCharacterCreation(definition);

        _inputManager.SetupSequence(i => i.ReadOptionalString(CharacterNamePrompt, null))
            .Returns((string?)null)
            .Returns("Retry Hero")
            .Throws(new ApplicationException("Unexpected additional character name input."));

        // Act
        var cancelled = _helper.InitializePlayer(true);

        // Assert cancellation
        Assert.IsNull(cancelled);

        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Never);

        _inputManager.Verify(i => i.Selector(
            It.IsAny<List<Archetype>>(),
            It.IsAny<Func<Archetype, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Never);

        // Act again
        var player = CreateCampaignCharacter();

        // Assert successful retry
        Assert.AreEqual("Retry Hero", player.Name);
        Assert.AreEqual(1, player.Level);
        Assert.AreEqual(definition.Id, player.Archetype.Id);

        Assert.IsTrue(player.Id > 0);
        Assert.IsTrue(player.Inventory.Id > 0);

        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Once);

        _archetypeDao.Verify(d => d.GetAllArchetypes(), Times.Exactly(2));

        _outputManager.Verify(o => o.WriteLine(
            "Character creation cancelled. Returning to the main menu.",
            ConsoleColor.Yellow), Times.Once);
    }

    [TestMethod]
    public void InitializePlayer_Campaign_ArchetypeCancelledThenRetried_DoesNotRetainPreviousName()
    {
        // Arrange
        var definition = NewArchetype("Warrior", ArchetypeType.Martial);

        ConfigureCharacterCreation(definition);

        _inputManager.SetupSequence(i => i.ReadOptionalString(CharacterNamePrompt, null))
            .Returns("Cancelled Hero")
            .Returns("Actual Hero");

        _inputManager.SetupSequence(i => i.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns((Archetype?)null)
            .Returns(definition);

        // Act
        var cancelled = _helper.InitializePlayer(true);

        Assert.IsNull(cancelled);

        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Never);

        var player = CreateCampaignCharacter();

        // Assert
        Assert.AreEqual("Actual Hero", player.Name);
        Assert.AreEqual(definition.Id, player.Archetype.Id);

        _playerDao.Verify(d => d.AddPlayer(
            It.Is<Player>(p => p.Name == "Cancelled Hero")), Times.Never);

        _playerDao.Verify(d => d.AddPlayer((Player)player), Times.Once);

        _inputManager.Verify(i => i.Selector(
            It.IsAny<List<Archetype>>(),
            It.IsAny<Func<Archetype, string>>(),
            "Select the archetype of Actual Hero",
            It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Once);
    }

    [TestMethod]
    public void InitializePlayer_Campaign_NoArchetypesThenAvailable_CanCreateCharacter()
    {
        // Arrange
        var definition = NewArchetype("Warrior", ArchetypeType.Martial);

        ConfigureCharacterCreation(definition);

        _archetypeDao.SetupSequence(d => d.GetAllArchetypes())
            .Returns([])
            .Returns([definition]);

        // Act
        var unavailable = _helper.InitializePlayer(true);

        // Assert first attempt
        Assert.IsNull(unavailable);

        _inputManager.Verify(i => i.ReadOptionalString(
            It.IsAny<string>(), It.IsAny<string[]?>()), Times.Never);

        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Never);

        // Act again
        var player = CreateCampaignCharacter();

        // Assert successful retry
        Assert.AreEqual("Test Character 1", player.Name);
        Assert.AreEqual(definition.Id, player.Archetype.Id);
        Assert.AreEqual(1, player.Level);

        _playerDao.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Once);

        _archetypeDao.Verify(d => d.GetAllArchetypes(), Times.Exactly(2));

        _outputManager.Verify(o => o.WriteLine(
            "No archetypes are available. Character creation is currently unavailable.",
            ConsoleColor.Yellow), Times.Once);
    }

    #endregion

    #region Helpers

    private const string CharacterNamePrompt = "\nWhat is the name of your character?";

    private static Archetype NewArchetype(string name, ArchetypeType type)
    {
        var archetype = CreateArchetype(name, type);

        archetype.Id = 1;
        archetype.IsCore = true;

        return archetype;
    }

    private static Player NewInitializedPlayer()
    {
        var archetype = NewArchetype("Warrior", ArchetypeType.Martial);

        var player = new Player
        {
            Id = 21,
            Name = "Test Player",
            ArchetypeId = archetype.Id,
            Archetype = archetype
        };

        player.Initialize();
        player.Inventory.Id = 34;

        return player;
    }

    private void ConfigureCharacterCreation(Archetype archetype)
    {
        var characterNumber = 0;
        var playerId = 0;

        _inputManager.Setup(i => i.ReadOptionalString(
                CharacterNamePrompt, null))
            .Returns(() => $"Test Character {++characterNumber}");

        _archetypeDao.Setup(d => d.GetAllArchetypes())
            .Returns([archetype]);

        _inputManager.Setup(i => i.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns(archetype);

        _playerDao.Setup(d => d.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(player =>
            {
                player.Id = ++playerId;
                player.Inventory.Id = player.Id;
            });
    }

    private IPlayer CreateCampaignCharacter()
    {
        return _helper.InitializePlayer(true)
               ?? throw new AssertFailedException(
                   "Campaign character initialization failed.");
    }

    private static decimal[] CaptureArchetypeProgressionStats(Archetype archetype)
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

    #endregion
}