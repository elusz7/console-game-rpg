using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Models.Sessions;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class PlayerHelperDungeonTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IPlayerDao> _players = null!;
    private Mock<IArchetypeDao> _archetypes = null!;

    private PlayerHelper _helper = null!;

    private const int MinimumDungeonLevel = 10;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _players = new Mock<IPlayerDao>();
        _archetypes = new Mock<IArchetypeDao>();

        _helper = new PlayerHelper(
            _input.Object,
            _output.Object,
            _players.Object,
            _archetypes.Object,
            NullLogger<PlayerHelper>.Instance);
    }

    #region Test Fixtures

    private static DungeonSession NewCompletionSession(
        Player player, ExplorationStatus status = ExplorationStatus.Running)
    {
        var entrance = new Room("Entrance", "Dungeon entrance.");

        var dungeon = new Dungeon(Mock.Of<IRandomProvider>());

        dungeon.SetParameters(
            player.Level, DungeonSize.Small, DungeonBalance.Balanced,
            MythosType.Olympian);

        dungeon.Rooms = [entrance];
        dungeon.Monsters = [];
        dungeon.Merchant = new Merchant(Mock.Of<IItemFactory>());

        entrance.Visit();
        player.CurrentRoom = entrance;

        var session = new DungeonSession(player, dungeon);
        session.Initialize();

        if (status != ExplorationStatus.Running)
            session.End(status);

        return session;
    }

    private static Archetype NewArchetype(ArchetypeType archetypeType = ArchetypeType.Martial)
    {
        var archetype = CreateArchetype("Dungeon Test Archetype", archetypeType, 30);

        archetype.Id = 7;
        archetype.ResistanceBonus = 10M;

        return archetype;
    }

    private static Player NewPlayer(int level = MinimumDungeonLevel, int id = 21, string name = "Dungeon Hero")
    {
        var archetype = NewArchetype();

        var player = new Player
        {
            Id = id,
            Name = name,
            ArchetypeId = archetype.Id,
            Archetype = archetype.CreateRuntimeArchetype(1)
        };

        player.Initialize();

        while (player.Level < level)
        {
            player.LevelUp();
        }

        player.Inventory.Id = id + 100;

        return player;
    }

    private void ChooseMenuOption(int choice)
    {
        _input.Setup(i => i.ReadMenuChoice(2, true))
            .Returns(choice);
    }

    private void SelectArchetype(Archetype? archetype)
    {
        _input.Setup(i => i.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns(archetype);
    }

    private void SelectPlayer(Player? player)
    {
        _input.Setup(i => i.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns(player);
    }

    private void ArrangeCharacterCreation(Archetype archetype, string name = "New Dungeon Hero")
    {
        ChooseMenuOption(1);

        _archetypes.Setup(a => a.GetAllArchetypes())
            .Returns([archetype]);

        _input.Setup(i => i.ReadOptionalString(
                It.IsAny<string>(), It.IsAny<string[]?>()))
            .Returns(name);

        SelectArchetype(archetype);

        _players.Setup(p => p.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(player =>
            {
                player.Id = 21;
                player.Inventory.Id = 34;
            });
    }

    private void ArrangeExistingCharacter(Player selected, Player? loaded)
    {
        ChooseMenuOption(2);

        _players.Setup(p => p.GetAllPlayers())
            .Returns([selected]);

        SelectPlayer(selected);

        _players.Setup(p => p.GetPlayerByIdNoTracking(selected.Id))
            .Returns(loaded);
    }

    private void VerifyMessage(string message)
    {
        _output.Verify(o => o.WriteLine(
            message, ConsoleColor.Yellow), Times.Once);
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

    private void VerifyNoPlayerPersistence()
    {
        _players.Verify(p => p.AddPlayer(It.IsAny<Player>()), Times.Never);
        _players.Verify(p => p.SavePlayerState(It.IsAny<Player>()), Times.Never);
        _players.Verify(p => p.UpdatePlayer(It.IsAny<Player>()), Times.Never);
    }

    #endregion

    #region New Dungeon Character Creation

    [TestMethod]
    public void InitializeDungeonPlayer_CreateCharacter_StartsAtLevelTen()
    {
        // Arrange
        var archetype = NewArchetype();

        ArrangeCharacterCreation(archetype);

        // Act
        var player = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNotNull(player);

        Assert.AreEqual("New Dungeon Hero", player.Name);
        Assert.AreEqual(MinimumDungeonLevel, player.Level);

        Assert.AreEqual(21, player.Id);
        Assert.AreEqual(34, player.Inventory.Id);

        Assert.AreEqual(archetype.Id, player.Archetype.Id);
        Assert.AreEqual(archetype.Id, player.Archetype.Id);

        Assert.AreSame(player, player.Inventory.Player);

        _players.Verify(p => p.AddPlayer((Player)player), Times.Once);
        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_CreateCharacter_PersistsAfterLeveling()
    {
        // Arrange
        var archetype = NewArchetype();

        ArrangeCharacterCreation(archetype);

        Player? persistedPlayer = null;
        var persistedLevel = 0;
        var persistedHealth = 0;

        _players.Setup(p => p.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(player =>
            {
                persistedPlayer = player;

                // Capture values at the actual persistence boundary.
                persistedLevel = player.Level;
                persistedHealth = player.MaxHealth;

                player.Id = 21;
                player.Inventory.Id = 34;
            });

        // Act
        var result = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNotNull(result);
        Assert.AreSame(persistedPlayer, result);

        Assert.AreEqual(MinimumDungeonLevel, persistedLevel,
            "A dungeon character must reach level teh before its first save.");

        Assert.AreEqual(result.MaxHealth, persistedHealth);
        Assert.AreEqual(MinimumDungeonLevel, result.Level);

        _players.Verify(p => p.AddPlayer((Player)result), Times.Once);

        _players.Verify(p => p.SavePlayerState(It.IsAny<Player>()), Times.Never,
            "Creating a dungeon character should not require a separate progression save.");
    }

    [TestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void InitializeDungeonPlayer_CreateCharacter_AppliesArchetypeProgression(ArchetypeType archetypeType)
    {
        // Arrange
        var archetype = NewArchetype(archetypeType);

        var originalStats = CaptureArchetypeProgressionStats(archetype);

        var expectedArchetype = archetype.CreateRuntimeArchetype(MinimumDungeonLevel);

        ArrangeCharacterCreation(archetype);

        // Act
        var player = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNotNull(player);
        Assert.AreEqual(MinimumDungeonLevel, player.Level);

        Assert.AreNotSame(archetype, player.Archetype);
        Assert.AreNotSame(expectedArchetype, player.Archetype);

        CollectionAssert.AreEqual(
            CaptureArchetypeProgressionStats(expectedArchetype),
            CaptureArchetypeProgressionStats(player.Archetype),
            "Starting progression must be applied exactly once.");

        CollectionAssert.AreEqual(
            originalStats,
            CaptureArchetypeProgressionStats(archetype),
            "Dungeon character creation must not modify the archetype definition.");
    }

    [TestMethod]
    public void InitializeDungeonPlayer_CreateCharacter_ReceivesNormalLevelUpBenefits()
    {
        // Arrange
        var archetype = NewArchetype();

        var levelOnePlayer = new Player
        {
            Name = "Level One Character",
            ArchetypeId = archetype.Id,
            Archetype = archetype.CreateRuntimeArchetype(1)
        };

        levelOnePlayer.Initialize();

        ArrangeCharacterCreation(archetype);

        // Act
        var dungeonPlayer = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNotNull(dungeonPlayer);

        Assert.AreEqual(1, levelOnePlayer.Level);
        Assert.AreEqual(MinimumDungeonLevel, dungeonPlayer.Level);

        Assert.IsTrue(dungeonPlayer.MaxHealth > levelOnePlayer.MaxHealth);
        Assert.IsTrue(dungeonPlayer.Inventory.Gold > levelOnePlayer.Inventory.Gold);
        Assert.IsTrue(dungeonPlayer.Inventory.Capacity > levelOnePlayer.Inventory.Capacity);

        Assert.IsTrue(
            dungeonPlayer.Archetype.MaxResource >= levelOnePlayer.Archetype.MaxResource);
    }

    [TestMethod]
    public void InitializeDungeonPlayer_CreateCharacter_InitializesSkillsAtLevelTen()
    {
        // Arrange
        var archetype = NewArchetype();

        var basic = CreateSkill("Basic Strike", TestSkillType.Martial);
        basic.RequiredLevel = 1;
        basic.ElapsedTime = 0;

        var advancedSkill = CreateSkill("Advanced Strike", TestSkillType.Martial);
        advancedSkill.RequiredLevel = MinimumDungeonLevel;
        advancedSkill.ElapsedTime = 0;

        var futureSkill = CreateSkill("Future Strike", TestSkillType.Martial);
        futureSkill.RequiredLevel = MinimumDungeonLevel + 1;
        futureSkill.ElapsedTime = 0;

        var ultimate = (UltimateSkill)CreateSkill("Ultimate Strike", TestSkillType.Ultimate);
        ultimate.RequiredLevel = MinimumDungeonLevel;
        ultimate.ElapsedTime = ultimate.Cooldown + 1;

        archetype.Skills =
        [
            basic,
            advancedSkill,
            futureSkill,
            ultimate
        ];

        ArrangeCharacterCreation(archetype);

        // Act
        var player = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNotNull(player);
        Assert.AreEqual(MinimumDungeonLevel, player.Level);

        Assert.AreEqual(4, player.Archetype.Skills.Count);
        Assert.AreNotSame(archetype.Skills, player.Archetype.Skills);

        var runtimeBasic = player.Archetype.Skills.Single(s => s.Name == basic.Name);
        var runtimeAdvanced = player.Archetype.Skills.Single(s => s.Name == advancedSkill.Name);
        var runtimeFuture = player.Archetype.Skills.Single(s => s.Name == futureSkill.Name);
        var runtimeUltimate = player.Archetype.Skills.OfType<UltimateSkill>().Single();

        Assert.AreNotSame(basic, runtimeBasic);
        Assert.AreNotSame(advancedSkill, runtimeAdvanced);
        Assert.AreNotSame(futureSkill, runtimeFuture);
        Assert.AreNotSame(ultimate, runtimeUltimate);

        Assert.AreEqual(runtimeBasic.Cooldown + 1, runtimeBasic.ElapsedTime);
        Assert.IsFalse(runtimeBasic.IsOnCooldown);

        Assert.AreEqual(MinimumDungeonLevel, runtimeAdvanced.RequiredLevel);
        Assert.IsTrue(runtimeAdvanced.RequiredLevel <= player.Level);
        Assert.AreEqual(runtimeAdvanced.Cooldown + 1, runtimeAdvanced.ElapsedTime);
        Assert.IsFalse(runtimeAdvanced.IsOnCooldown);

        // Required-level eligibility and runtime cooldown state are separate.
        Assert.AreEqual(MinimumDungeonLevel + 1, runtimeFuture.RequiredLevel);
        Assert.IsTrue(runtimeFuture.RequiredLevel > player.Level);

        Assert.AreEqual(0, runtimeUltimate.ElapsedTime);
        Assert.IsFalse(runtimeUltimate.IsReady);
        Assert.IsTrue(runtimeUltimate.RequiredLevel <= player.Level);

        // Original definitions must remain unchanged.
        Assert.AreEqual(0, basic.ElapsedTime);
        Assert.AreEqual(0, advancedSkill.ElapsedTime);
        Assert.AreEqual(0, futureSkill.ElapsedTime);
        Assert.AreEqual(ultimate.Cooldown + 1, ultimate.ElapsedTime);
    }

    [TestMethod]
    public void InitializeDungeonPlayer_CreateCharacter_RestoresHealthAndResources()
    {
        // Arrange
        var archetype = NewArchetype();

        ArrangeCharacterCreation(archetype);

        // Act
        var player = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNotNull(player);

        Assert.AreEqual(MinimumDungeonLevel, player.Level);

        Assert.IsTrue(player.MaxHealth > 0);
        Assert.IsTrue(player.Archetype.MaxResource > 0);

        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void InitializeDungeonPlayer_CreateCharacter_TrimsCharacterName()
    {
        // Arrange
        ArrangeCharacterCreation(NewArchetype(), "   Dungeon Hero   ");

        // Act
        var player = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNotNull(player);
        Assert.AreEqual("Dungeon Hero", player.Name);

        _players.Verify(p => p.AddPlayer((Player)player), Times.Once);
    }

    [TestMethod]
    public void InitializeDungeonPlayer_CreateCharacter_NoArchetypes_ReturnsNull()
    {
        // Arrange
        ChooseMenuOption(1);

        _archetypes.Setup(a => a.GetAllArchetypes())
            .Returns([]);

        // Act
        var player = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNull(player);

        VerifyMessage(
            "No archetypes are available. Character creation is currently unavailable.");

        _archetypes.Verify(a => a.GetAllArchetypes(), Times.Once);

        VerifyNoPlayerPersistence();

        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();

        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_CreateCharacter_NameCancelled_DoesNotPersist()
    {
        // Arrange
        ChooseMenuOption(1);

        _archetypes.Setup(a => a.GetAllArchetypes())
            .Returns([NewArchetype()]);

        _input.Setup(i => i.ReadOptionalString(
                It.IsAny<string>(), It.IsAny<string[]?>()))
            .Returns((string?)null);

        // Act
        var player = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNull(player);

        VerifyMessage(
            "Character creation cancelled. Returning to the main menu.");

        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);

        _input.Verify(i => i.ReadOptionalString(
            It.IsAny<string>(), It.IsAny<string[]?>()), Times.Once);

        _input.VerifyNoOtherCalls();

        VerifyNoPlayerPersistence();

        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_CreateCharacter_ArchetypeCancelled_DoesNotPersist()
    {
        // Arrange
        ChooseMenuOption(1);

        _archetypes.Setup(a => a.GetAllArchetypes())
            .Returns([NewArchetype()]);

        _input.Setup(i => i.ReadOptionalString(
                It.IsAny<string>(), It.IsAny<string[]?>()))
            .Returns("Cancelled Dungeon Hero");

        SelectArchetype(null);

        // Act
        var player = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNull(player);

        VerifyMessage(
            "Character creation cancelled. Returning to the main menu.");

        VerifyNoPlayerPersistence();

        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(0, 34)]
    [DataRow(21, 0)]
    [DataRow(-1, 34)]
    [DataRow(21, -1)]
    public void InitializeDungeonPlayer_CreateCharacter_InvalidPersistenceIds_Throws(
        int playerId, int inventoryId)
    {
        // Arrange
        ArrangeCharacterCreation(NewArchetype());

        _players.Setup(p => p.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(player =>
            {
                player.Id = playerId;
                player.Inventory.Id = inventoryId;
            });

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _helper.InitializeDungeonPlayer());

        // Assert
        Assert.AreEqual(
            "Failed to persist the new dungeon player and inventory.",
            exception.Message);

        _players.Verify(p => p.AddPlayer(It.IsAny<Player>()), Times.Once);
        _players.Verify(p => p.SavePlayerState(It.IsAny<Player>()), Times.Never);
    }

    [TestMethod]
    public void InitializeDungeonPlayer_CreateCharacter_PersistenceException_Propagates()
    {
        // Arrange
        ArrangeCharacterCreation(NewArchetype());

        var expectedException = new InvalidOperationException("Database unavailable.");

        _players.Setup(p => p.AddPlayer(It.IsAny<Player>()))
            .Throws(expectedException);

        // Act
        var actualException =
            Assert.ThrowsException<InvalidOperationException>(() => _helper.InitializeDungeonPlayer());

        // Assert
        Assert.AreSame(expectedException, actualException);

        _players.Verify(p => p.AddPlayer(It.IsAny<Player>()), Times.Once);
        _players.Verify(p => p.SavePlayerState(It.IsAny<Player>()), Times.Never);
    }

    #endregion

    #region Existing Dungeon Character Selection

    [TestMethod]
    public void InitializeDungeonPlayer_ExistingCharacter_LoadsWithoutTracking()
    {
        // Arrange
        var selected = NewPlayer();
        var loaded = NewPlayer(id: selected.Id);

        ArrangeExistingCharacter(selected, loaded);

        // Act
        var result = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNotNull(result);

        Assert.AreSame(loaded, result);
        Assert.AreNotSame(selected, result);
        Assert.AreEqual(selected.Id, result.Id);

        _players.Verify(p => p.GetAllPlayers(), Times.Once);
        _players.Verify(p => p.GetPlayerByIdNoTracking(selected.Id), Times.Once);

        VerifyNoPlayerPersistence();

        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(10)]
    [DataRow(15)]
    [DataRow(20)]
    public void InitializeDungeonPlayer_ExistingCharacter_PreservesLevelAndProgression(int level)
    {
        // Arrange
        var selected = NewPlayer(level);
        var loaded = NewPlayer(level, selected.Id);

        var originalStats = CaptureArchetypeProgressionStats(loaded.Archetype);
        var originalHealth = loaded.MaxHealth;
        var originalGold = loaded.Inventory.Gold;
        var originalCapacity = loaded.Inventory.Capacity;
        var originalInventoryId = loaded.Inventory.Id;

        ArrangeExistingCharacter(selected, loaded);

        // Act
        var result = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNotNull(result);

        Assert.AreSame(loaded, result);
        Assert.AreEqual(level, result.Level);

        Assert.AreEqual(originalHealth, result.MaxHealth);
        Assert.AreEqual(originalGold, result.Inventory.Gold);
        Assert.AreEqual(originalCapacity, result.Inventory.Capacity);
        Assert.AreEqual(originalInventoryId, result.Inventory.Id);

        CollectionAssert.AreEqual(
            originalStats,
            CaptureArchetypeProgressionStats(result.Archetype),
            "Loading a dungeon character must not apply additional progression.");

        VerifyNoPlayerPersistence();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_ExistingCharacter_RestoresHealthAndResources()
    {
        // Arrange
        var selected = NewPlayer();
        var loaded = NewPlayer(id: selected.Id);

        loaded.CurrentHealth = 1;
        loaded.Archetype.UseResource(5);

        Assert.IsTrue(loaded.CurrentHealth < loaded.MaxHealth);
        Assert.IsTrue(loaded.Archetype.CurrentResource < loaded.Archetype.MaxResource);

        ArrangeExistingCharacter(selected, loaded);

        // Act
        var result = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNotNull(result);

        Assert.AreSame(loaded, result);

        Assert.AreEqual(result.MaxHealth, result.CurrentHealth);
        Assert.AreEqual(result.Archetype.MaxResource, result.Archetype.CurrentResource);

        Assert.AreEqual(MinimumDungeonLevel, result.Level);

        VerifyNoPlayerPersistence();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_ExistingCharacter_ReinitializesSkillCooldowns()
    {
        // Arrange
        var selected = NewPlayer();
        var loaded = NewPlayer(id: selected.Id);

        var basic = CreateSkill("Basic Strike", TestSkillType.Martial);
        basic.RequiredLevel = 1;
        basic.ElapsedTime = 0;

        var ultimate = (UltimateSkill)CreateSkill("Ultimate Strike", TestSkillType.Ultimate);
        ultimate.RequiredLevel = 5;
        ultimate.ElapsedTime = ultimate.Cooldown + 1;

        loaded.Archetype.Skills = [basic, ultimate];

        ArrangeExistingCharacter(selected, loaded);

        // Act
        var result = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNotNull(result);

        Assert.AreEqual(MinimumDungeonLevel, result.Level);

        Assert.AreEqual(basic.Cooldown + 1, basic.ElapsedTime);
        Assert.IsFalse(basic.IsOnCooldown);

        Assert.AreEqual(0, ultimate.ElapsedTime);
        Assert.IsFalse(ultimate.IsReady);

        VerifyNoPlayerPersistence();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_ExistingCharacter_ExcludesCharactersBelowLevelTen()
    {
        // Arrange
        ChooseMenuOption(2);

        var levelOne = NewPlayer(1, 1, "Level One");
        var levelNine = NewPlayer(MinimumDungeonLevel - 1, 2, "Level Nine");
        var levelTen = NewPlayer(MinimumDungeonLevel, 3, "Level Ten");
        var levelTwenty = NewPlayer(20, 4, "Level Twenty");

        var availableCharacters = new List<Player>
        {
            levelOne,
            levelNine,
            levelTen,
            levelTwenty
        };

        _players.Setup(p => p.GetAllPlayers())
            .Returns(availableCharacters);

        List<Player>? displayedCharacters = null;

        _input.Setup(i => i.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Callback<List<Player>, Func<Player, string>, string, Func<Player, ConsoleColor>?>((characters, _, _, _) =>
                displayedCharacters = characters.ToList())
            .Returns(levelTen);

        var loaded = NewPlayer(MinimumDungeonLevel, levelTen.Id);

        _players.Setup(p => p.GetPlayerByIdNoTracking(levelTen.Id))
            .Returns(loaded);

        // Act
        var result = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNotNull(result);
        Assert.IsNotNull(displayedCharacters);

        Assert.AreSame(loaded, result);
        Assert.AreEqual(2, displayedCharacters.Count);

        CollectionAssert.AreEquivalent(
            new[] { levelTen.Id, levelTwenty.Id },
            displayedCharacters.Select(p => p.Id).ToArray());

        Assert.IsTrue(displayedCharacters.All(p => p.Level >= MinimumDungeonLevel));

        // Filtering must not mutate the original DAO collection.
        Assert.AreEqual(4, availableCharacters.Count);

        _players.Verify(p => p.GetPlayerByIdNoTracking(levelTen.Id), Times.Once);
        _players.Verify(p => p.GetPlayerByIdNoTracking(levelOne.Id), Times.Never);
        _players.Verify(p => p.GetPlayerByIdNoTracking(levelNine.Id), Times.Never);
        _players.Verify(p => p.GetPlayerByIdNoTracking(levelTwenty.Id), Times.Never);

        VerifyNoPlayerPersistence();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_ExistingCharacter_LevelTen_IsEligible()
    {
        // Arrange
        var selected = NewPlayer();
        var loaded = NewPlayer(MinimumDungeonLevel, selected.Id);

        ArrangeExistingCharacter(selected, loaded);

        // Act
        var result = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNotNull(result);

        Assert.AreSame(loaded, result);
        Assert.AreEqual(MinimumDungeonLevel, result.Level);

        _players.Verify(p => p.GetPlayerByIdNoTracking(selected.Id), Times.Once);

        VerifyNoPlayerPersistence();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_ExistingCharacter_LevelNine_IsIneligible()
    {
        // Arrange
        ChooseMenuOption(2);

        var player = NewPlayer(MinimumDungeonLevel - 1);

        _players.Setup(p => p.GetAllPlayers())
            .Returns([player]);

        // Act
        var result = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNull(result);

        VerifyMessage(
            $"No saved characters are at least level {MinimumDungeonLevel}. Create a new dungeon character or continue an existing campaign.");

        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();

        _players.Verify(p => p.GetAllPlayers(), Times.Once);
        _players.Verify(p => p.GetPlayerByIdNoTracking(It.IsAny<int>()), Times.Never);

        VerifyNoPlayerPersistence();
        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_NoSavedCharacters_ReturnsNull()
    {
        // Arrange
        ChooseMenuOption(2);

        _players.Setup(p => p.GetAllPlayers())
            .Returns([]);

        // Act
        var result = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNull(result);

        VerifyMessage(
            "No saved characters are available. Create a new dungeon character or start a Campaign.");

        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();

        _players.Verify(p => p.GetAllPlayers(), Times.Once);
        _players.VerifyNoOtherCalls();

        _archetypes.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_NoEligibleCharacters_ReturnsNull()
    {
        // Arrange
        ChooseMenuOption(2);

        var levelOne = NewPlayer(1, 1);
        var levelFive = NewPlayer(5, 2);
        var levelNine = NewPlayer(MinimumDungeonLevel - 1, 3);

        _players.Setup(p => p.GetAllPlayers())
            .Returns([levelOne, levelFive, levelNine]);

        // Act
        var result = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNull(result);

        VerifyMessage(
            $"No saved characters are at least level {MinimumDungeonLevel}. Create a new dungeon character or continue an existing campaign.");

        // The selector must not be opened with an empty eligible list.
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();

        _players.Verify(p => p.GetAllPlayers(), Times.Once);
        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_CharacterNoLongerAvailable_ReturnsNull()
    {
        // Arrange
        var selected = NewPlayer();

        ArrangeExistingCharacter(selected, null);

        // Act
        var result = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNull(result);

        VerifyMessage(
            $"Character [{selected.Name}] is no longer available. Select Dungeon again to choose another character.");

        _players.Verify(p => p.GetAllPlayers(), Times.Once);
        _players.Verify(p => p.GetPlayerByIdNoTracking(selected.Id), Times.Once);

        VerifyNoPlayerPersistence();
        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_CharacterLevelChanged_RejectsIneligibleCharacter()
    {
        // Arrange
        var selected = NewPlayer();
        var loaded = NewPlayer(MinimumDungeonLevel - 1, selected.Id);

        loaded.CurrentHealth = 1;
        loaded.Archetype.UseResource(5);

        var originalResource = loaded.Archetype.CurrentResource;

        ArrangeExistingCharacter(selected, loaded);

        // Act
        var result = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNull(result);
        Assert.AreEqual(MinimumDungeonLevel - 1, loaded.Level);

        // Rejection must occur before runtime initialization.
        Assert.AreEqual(1, loaded.CurrentHealth);
        Assert.AreEqual(originalResource, loaded.Archetype.CurrentResource);

        VerifyMessage(
            $"Character [{loaded.Name}] must be at least level {MinimumDungeonLevel} to enter a dungeon.");

        _players.Verify(p => p.GetPlayerByIdNoTracking(selected.Id), Times.Once);

        VerifyNoPlayerPersistence();
    }

    #endregion

    #region Cancellation

    [TestMethod]
    public void InitializeDungeonPlayer_ReturnToMainMenu_ReturnsNull()
    {
        // Arrange
        ChooseMenuOption(0);

        // Act
        var result = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNull(result);

        VerifyMessage(
            "Dungeon character initialization cancelled. Returning to the main menu.");

        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();

        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_CharacterSelectionCancelled_ReturnsNull()
    {
        // Arrange
        ChooseMenuOption(2);

        _players.Setup(p => p.GetAllPlayers())
            .Returns([
                NewPlayer(),
                NewPlayer(MinimumDungeonLevel + 1, 22)
            ]);

        SelectPlayer(null);

        // Act
        var result = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNull(result);

        VerifyMessage(
            "Character selection cancelled. Returning to the main menu.");

        _players.Verify(p => p.GetAllPlayers(), Times.Once);

        _players.Verify(
            p => p.GetPlayerByIdNoTracking(It.IsAny<int>()),
            Times.Never);

        VerifyNoPlayerPersistence();

        _players.VerifyNoOtherCalls();
    }

    #endregion

    #region Runtime Isolation and Mode Regression

    [TestMethod]
    public void InitializeDungeonPlayer_MultipleNewCharacters_CreateIndependentRuntimeInstances()
    {
        // Arrange
        var archetype = NewArchetype();

        var skill = CreateSkill("Dungeon Strike", TestSkillType.Martial);

        archetype.Skills = [skill];

        var originalArchetypeStats = CaptureArchetypeProgressionStats(archetype);

        ArrangeCharacterCreation(archetype);

        var nextId = 20;

        _players.Setup(p => p.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(player =>
            {
                player.Id = ++nextId;
                player.Inventory.Id = nextId + 100;
            });

        // Act
        var first = _helper.InitializeDungeonPlayer();
        var second = _helper.InitializeDungeonPlayer();

        // Assert
        Assert.IsNotNull(first);
        Assert.IsNotNull(second);

        Assert.AreNotSame(first, second);
        Assert.AreNotEqual(first.Id, second.Id);

        Assert.AreEqual(MinimumDungeonLevel, first.Level);
        Assert.AreEqual(MinimumDungeonLevel, second.Level);

        Assert.AreNotSame(first.Inventory, second.Inventory);
        Assert.AreNotSame(first.Archetype, second.Archetype);
        Assert.AreNotSame(first.Archetype.Skills, second.Archetype.Skills);

        var firstSkill = first.Archetype.Skills.Single();
        var secondSkill = second.Archetype.Skills.Single();

        Assert.AreNotSame(firstSkill, secondSkill);
        Assert.AreNotSame(skill, firstSkill);
        Assert.AreNotSame(skill, secondSkill);

        firstSkill.ElapsedTime = 0;
        first.CurrentHealth = 1;
        first.Archetype.UseResource(5);

        Assert.AreEqual(secondSkill.Cooldown + 1, secondSkill.ElapsedTime);
        Assert.AreEqual(second.MaxHealth, second.CurrentHealth);
        Assert.AreEqual(second.Archetype.MaxResource, second.Archetype.CurrentResource);

        CollectionAssert.AreEqual(
            originalArchetypeStats,
            CaptureArchetypeProgressionStats(archetype));

        _players.Verify(p => p.AddPlayer(It.IsAny<Player>()), Times.Exactly(2));
    }

    [TestMethod]
    public void InitializeDungeonPlayer_NewCharacter_DoesNotChangeCampaignStartingLevel()
    {
        // Arrange
        var archetype = NewArchetype();

        ArrangeCharacterCreation(archetype);

        var nextId = 20;

        _players.Setup(p => p.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(player =>
            {
                player.Id = ++nextId;
                player.Inventory.Id = nextId + 100;
            });

        // Act
        var dungeonPlayer = _helper.InitializeDungeonPlayer();
        var campaignPlayer = _helper.InitializePlayer(campaign: true);

        // Assert
        Assert.IsNotNull(dungeonPlayer);
        Assert.IsNotNull(campaignPlayer);

        Assert.AreEqual(MinimumDungeonLevel, dungeonPlayer.Level);
        Assert.AreEqual(1, campaignPlayer.Level);

        Assert.AreNotSame(dungeonPlayer.Archetype, campaignPlayer.Archetype);

        CollectionAssert.AreEqual(
            CaptureArchetypeProgressionStats(archetype),
            CaptureArchetypeProgressionStats(campaignPlayer.Archetype),
            "Dungeon initialization must not inflate subsequent campaign starting stats.");

        _players.Verify(p => p.AddPlayer(It.IsAny<Player>()), Times.Exactly(2));
    }

    [TestMethod]
    public void InitializePlayer_Adventure_StillAllowsCharacterBelowMinimumDungeonLevel()
    {
        // Arrange
        var selected = NewPlayer(3);
        var loaded = NewPlayer(3, selected.Id);

        _players.Setup(p => p.GetAllPlayers())
            .Returns([selected]);

        SelectPlayer(selected);

        _players.Setup(p => p.GetPlayerByIdNoTracking(selected.Id))
            .Returns(loaded);

        // Act
        var result = _helper.InitializePlayer(campaign: false);

        // Assert
        Assert.IsNotNull(result);

        Assert.AreSame(loaded, result);
        Assert.AreEqual(3, result.Level);

        _players.Verify(p => p.GetPlayerByIdNoTracking(selected.Id), Times.Once);

        VerifyNoPlayerPersistence();
    }

    [TestMethod]
    public void InitializeDungeonPlayer_ExistingCharacter_CanBeExplicitlySaved()
    {
        // Arrange
        var selected = NewPlayer();
        var loaded = NewPlayer(MinimumDungeonLevel, selected.Id);

        ArrangeExistingCharacter(selected, loaded);

        var player = _helper.InitializeDungeonPlayer();

        Assert.IsNotNull(player);

        player.LevelUp();

        var expectedLevel = player.Level;
        var expectedGold = player.Inventory.Gold;

        // Act
        _helper.SavePlayer(player);

        // Assert
        Assert.AreEqual(MinimumDungeonLevel + 1, expectedLevel);
        Assert.AreEqual(expectedLevel, player.Level);
        Assert.AreEqual(expectedGold, player.Inventory.Gold);

        _players.Verify(p => p.SavePlayerState((Player)player), Times.Once);
        _players.Verify(p => p.AddPlayer(It.IsAny<Player>()), Times.Never);
        _players.Verify(p => p.UpdatePlayer(It.IsAny<Player>()), Times.Never);
    }

    #endregion

    #region Dungeon Completion Persistence

    [TestMethod]
    public void SaveDungeonCompletion_NullSession_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _helper.SaveDungeonCompletion(null!));

        Assert.AreEqual("session", exception.ParamName);

        VerifyNoPlayerPersistence();

        _players.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(ExplorationStatus.Running)]
    [DataRow(ExplorationStatus.Quit)]
    [DataRow(ExplorationStatus.PlayerDead)]
    public void SaveDungeonCompletion_NonCompletedSession_DoesNotLevelUpOrSave(
        ExplorationStatus status)
    {
        // Arrange
        var player = NewPlayer();

        if (status == ExplorationStatus.PlayerDead)
            player.CurrentHealth = 0;

        var session = NewCompletionSession(player, status);

        var originalLevel = player.Level;
        var originalMaxHealth = player.MaxHealth;
        var originalCurrentHealth = player.CurrentHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;
        var originalStats = CaptureArchetypeProgressionStats(player.Archetype);

        // Act
        _helper.SaveDungeonCompletion(session);

        // Assert
        Assert.AreEqual(status, session.Status);
        Assert.AreEqual(originalLevel, player.Level);
        Assert.AreEqual(originalMaxHealth, player.MaxHealth);
        Assert.AreEqual(originalCurrentHealth, player.CurrentHealth);
        Assert.AreEqual(originalGold, player.Inventory.Gold);
        Assert.AreEqual(originalCapacity, player.Inventory.Capacity);

        CollectionAssert.AreEqual(
            originalStats,
            CaptureArchetypeProgressionStats(player.Archetype));

        VerifyNoPlayerPersistence();

        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow(10)]
    [DataRow(15)]
    [DataRow(25)]
    public void SaveDungeonCompletion_CompletedSession_AdvancesExactlyOneLevel(int level)
    {
        // Arrange
        var player = NewPlayer(level);
        var session = NewCompletionSession(player, ExplorationStatus.Completed);

        var originalLevel = player.Level;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;

        var expectedArchetype = NewArchetype().CreateRuntimeArchetype(level + 1);

        // Act
        _helper.SaveDungeonCompletion(session);

        // Assert
        Assert.AreEqual(originalLevel + 1, player.Level);

        Assert.IsTrue(player.MaxHealth > originalMaxHealth,
            "Dungeon completion should apply normal health progression.");

        Assert.IsTrue(player.Inventory.Gold > originalGold,
            "Dungeon completion should award normal level-up gold.");

        Assert.IsTrue(player.Inventory.Capacity >= originalCapacity,
            "Leveling up must not reduce inventory capacity.");

        CollectionAssert.AreEqual(
            CaptureArchetypeProgressionStats(expectedArchetype),
            CaptureArchetypeProgressionStats(player.Archetype),
            "Archetype progression must correspond to exactly one additional level.");

        Assert.AreEqual(ExplorationStatus.Completed, session.Status);

        _players.Verify(p => p.SavePlayerState(player), Times.Once);
        _players.VerifyNoOtherCalls();

        _archetypes.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SaveDungeonCompletion_CompletedSession_LevelsUpBeforePersistence()
    {
        // Arrange
        var player = NewPlayer();
        var session = NewCompletionSession(player, ExplorationStatus.Completed);

        var originalLevel = player.Level;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;

        var expectedArchetype = NewArchetype().CreateRuntimeArchetype(originalLevel + 1);

        var saveInvocations = 0;
        var savedLevel = 0;
        var savedMaxHealth = 0;
        var savedGold = 0M;
        var savedCapacity = 0M;

        _players.Setup(p => p.SavePlayerState(It.IsAny<Player>()))
            .Callback<Player>(saved =>
            {
                saveInvocations++;

                Assert.AreSame(player, saved);
                Assert.AreEqual(ExplorationStatus.Completed, session.Status);

                Assert.AreEqual(originalLevel + 1, saved.Level);
                Assert.IsTrue(saved.MaxHealth > originalMaxHealth);
                Assert.IsTrue(saved.Inventory.Gold > originalGold);
                Assert.IsTrue(saved.Inventory.Capacity >= originalCapacity);

                CollectionAssert.AreEqual(
                    CaptureArchetypeProgressionStats(expectedArchetype),
                    CaptureArchetypeProgressionStats(saved.Archetype));

                // Capture progression at the actual persistence boundary.
                savedLevel = saved.Level;
                savedMaxHealth = saved.MaxHealth;
                savedGold = saved.Inventory.Gold;
                savedCapacity = saved.Inventory.Capacity;
            });

        // Act
        _helper.SaveDungeonCompletion(session);

        // Assert
        Assert.AreEqual(1, saveInvocations);

        Assert.AreEqual(originalLevel + 1, savedLevel);

        // Progression must not change again after persistence.
        Assert.AreEqual(savedLevel, player.Level);
        Assert.AreEqual(savedMaxHealth, player.MaxHealth);
        Assert.AreEqual(savedGold, player.Inventory.Gold);
        Assert.AreEqual(savedCapacity, player.Inventory.Capacity);

        _players.Verify(p => p.SavePlayerState(player), Times.Once);
        _players.VerifyNoOtherCalls();

        _archetypes.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SaveDungeonCompletion_CompletedSession_PreservesRuntimeInventoryAndEquipment()
    {
        // Arrange
        var player = NewPlayer();

        var weapon = new Weapon
        {
            Name = "Dungeon Reward Sword",
            RequiredLevel = 1,
            DamageType = DamageType.Martial,
            AttackPower = 15,
            Durability = 20,
            Weight = 2m,
            Value = 50m
        };

        player.Inventory.AddItem(weapon);
        player.Equip(weapon);

        var inventory = player.Inventory;
        var inventoryId = inventory.Id;

        var session = NewCompletionSession(
            player, ExplorationStatus.Completed);

        _players.Setup(p => p.SavePlayerState(It.IsAny<Player>()))
            .Callback<Player>(saved =>
            {
                Assert.AreSame(player, saved);
                Assert.AreSame(inventory, saved.Inventory);
                Assert.AreSame(weapon, saved.Inventory.Items.Single());
                Assert.AreSame(weapon, saved.Equipment.Single());
                Assert.IsTrue(weapon.IsEquipped());
            });

        // Act
        _helper.SaveDungeonCompletion(session);

        // Assert
        Assert.AreSame(inventory, player.Inventory);
        Assert.AreEqual(inventoryId, player.Inventory.Id);
        Assert.AreSame(weapon, player.Inventory.Items.Single());
        Assert.AreSame(weapon, player.Equipment.Single());
        Assert.IsTrue(weapon.IsEquipped());

        _players.Verify(p => p.SavePlayerState(player), Times.Once);
        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SaveDungeonCompletion_PersistenceFailure_PropagatesOriginalException()
    {
        // Arrange
        var player = NewPlayer();

        var session = NewCompletionSession(
            player, ExplorationStatus.Completed);

        var originalLevel = player.Level;
        var error = new InvalidOperationException("Dungeon persistence failed.");

        _players.Setup(p => p.SavePlayerState(player))
            .Throws(error);

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _helper.SaveDungeonCompletion(session));

        // Assert
        Assert.AreSame(error, exception);

        // The current implementation applies progression before attempting
        // persistence and does not roll back runtime progression on failure.
        Assert.AreEqual(originalLevel + 1, player.Level);
        Assert.AreEqual(ExplorationStatus.Completed, session.Status);

        _players.Verify(p => p.SavePlayerState(player), Times.Once);
        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SaveDungeonCompletion_DistinctCompletedSessions_EachAdvanceProgression()
    {
        // Arrange
        var player = NewPlayer();

        var originalLevel = player.Level;
        var originalMaxHealth = player.MaxHealth;
        var originalGold = player.Inventory.Gold;
        var originalCapacity = player.Inventory.Capacity;

        var inventory = player.Inventory;

        var first = NewCompletionSession(player, ExplorationStatus.Completed);

        var expectedFirstArchetype = NewArchetype().CreateRuntimeArchetype(originalLevel + 1);
        var expectedSecondArchetype = NewArchetype().CreateRuntimeArchetype(originalLevel + 2);

        var persistedLevels = new List<int>();

        _players.Setup(p => p.SavePlayerState(It.IsAny<Player>()))
            .Callback<Player>(saved =>
            {
                Assert.AreSame(player, saved);
                persistedLevels.Add(saved.Level);
            });

        // Act - first completed expedition.
        _helper.SaveDungeonCompletion(first);

        // Assert first completion.
        Assert.AreEqual(originalLevel + 1, player.Level);
        Assert.IsTrue(player.MaxHealth > originalMaxHealth);
        Assert.IsTrue(player.Inventory.Gold > originalGold);
        Assert.IsTrue(player.Inventory.Capacity >= originalCapacity);

        CollectionAssert.AreEqual(
            CaptureArchetypeProgressionStats(expectedFirstArchetype),
            CaptureArchetypeProgressionStats(player.Archetype));

        var firstMaxHealth = player.MaxHealth;
        var firstGold = player.Inventory.Gold;
        var firstCapacity = player.Inventory.Capacity;

        _players.Verify(p => p.SavePlayerState(player), Times.Once);

        // Arrange a separate expedition at the player's new level.
        var second = NewCompletionSession(player, ExplorationStatus.Completed);

        // Act - second completed expedition.
        _helper.SaveDungeonCompletion(second);

        // Assert
        Assert.AreNotSame(first, second);
        Assert.AreNotSame(first.Dungeon, second.Dungeon);

        Assert.AreEqual(ExplorationStatus.Completed, first.Status);
        Assert.AreEqual(ExplorationStatus.Completed, second.Status);

        Assert.AreEqual(originalLevel + 2, player.Level);

        Assert.IsTrue(player.MaxHealth > firstMaxHealth);
        Assert.IsTrue(player.Inventory.Gold > firstGold);
        Assert.IsTrue(player.Inventory.Capacity >= firstCapacity);

        Assert.AreSame(inventory, player.Inventory);

        CollectionAssert.AreEqual(
            CaptureArchetypeProgressionStats(expectedSecondArchetype),
            CaptureArchetypeProgressionStats(player.Archetype));

        CollectionAssert.AreEqual(
            new[] { originalLevel + 1, originalLevel + 2 },
            persistedLevels,
            "Each completed expedition must persist exactly one additional level.");

        _players.Verify(p => p.SavePlayerState(player), Times.Exactly(2));
        _players.VerifyNoOtherCalls();

        _archetypes.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
    }

    #endregion
}