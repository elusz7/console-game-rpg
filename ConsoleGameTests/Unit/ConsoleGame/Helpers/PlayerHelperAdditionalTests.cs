using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class PlayerHelperAdditionalTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IPlayerDao> _players = null!;
    private Mock<IArchetypeDao> _archetypes = null!;
    private PlayerHelper _sut = null!;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>();
        _output = new Mock<IOutputManager>();
        _players = new Mock<IPlayerDao>();
        _archetypes = new Mock<IArchetypeDao>();
        _sut = new PlayerHelper(_input.Object, _output.Object, _players.Object, _archetypes.Object,
            NullLogger<PlayerHelper>.Instance);
    }

    private static Archetype NewArchetype()
    {
        var archetype = CreateArchetype("Test Martial", ArchetypeType.Martial, 30);

        archetype.Id = 7;

        // Percentage-based resistance boosts need a positive underlying stat.
        archetype.ResistanceBonus = 10M;

        return archetype;
    }

    private static Player NewInitializedPlayer(int id = 21)
    {
        var archetype = NewArchetype();
        archetype.Id = 7;
        var player = new Player
        {
            Id = id,
            Name = "Existing Hero",
            ArchetypeId = archetype.Id,
            Archetype = archetype
        };
        player.Initialize();
        player.Inventory.Capacity = 1000m;
        return player;
    }

    private void SelectArchetype(Archetype? selected)
    {
        _input.Setup(x => x.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Archetype, ConsoleColor>>()))
            .Returns(selected);
    }

    private void SelectPlayer(Player? selected)
    {
        _input.Setup(x => x.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Player, ConsoleColor>>()))
            .Returns(selected);
    }

    private void ArrangeExistingCharacter(Player selected, Player? loaded)
    {
        _players.Setup(x => x.GetAllPlayers()).Returns([selected]);
        SelectPlayer(selected);
        _players.Setup(x => x.GetPlayerByIdNoTracking(selected.Id)).Returns(loaded);
    }

    [TestMethod]
    public void InitializePlayer_Campaign_CreatesAndPersistsCharacter()
    {
        // Arrange
        var archetype = NewArchetype();
        archetype.Id = 7;

        _input.Setup(x => x.ReadOptionalString(
                It.IsAny<string>(),
                It.IsAny<string[]?>()))
            .Returns("New Hero");

        _archetypes.Setup(x => x.GetAllArchetypes())
            .Returns([archetype]);

        SelectArchetype(archetype);

        Player? inserted = null;

        _players.Setup(x => x.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(player =>
            {
                inserted = player;
                player.Id = 21;
                player.Inventory.Id = 34;
            });

        // Act
        var result = _sut.InitializePlayer(campaign: true);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreSame(inserted, result);

        Assert.AreEqual("New Hero", result.Name);
        Assert.AreEqual(1, result.Level);

        // The runtime archetype must be independent.
        Assert.AreNotSame(archetype, result.Archetype);

        // The original archetype identity must be preserved.
        Assert.AreEqual(archetype.Id, result.Archetype.Id);

        // Starting archetype stats must be preserved.
        Assert.AreEqual(archetype.ArchetypeType, result.Archetype.ArchetypeType);
        Assert.AreEqual(archetype.HealthBase, result.Archetype.HealthBase);
        Assert.AreEqual(archetype.AttackBonus, result.Archetype.AttackBonus);
        Assert.AreEqual(archetype.MagicBonus, result.Archetype.MagicBonus);
        Assert.AreEqual(archetype.DefenseBonus, result.Archetype.DefenseBonus);
        Assert.AreEqual(archetype.ResistanceBonus, result.Archetype.ResistanceBonus);
        Assert.AreEqual(archetype.Speed, result.Archetype.Speed);
        Assert.AreEqual(archetype.MaxResource, result.Archetype.MaxResource);
        Assert.AreEqual(archetype.RecoveryRate, result.Archetype.RecoveryRate);

        // Skill collections must also be independent.
        Assert.AreNotSame(archetype.Skills, result.Archetype.Skills);
        Assert.AreEqual(archetype.Skills.Count, result.Archetype.Skills.Count);

        // Verify player initialization.
        Assert.AreSame(result, result.Inventory.Player);
        Assert.AreEqual(result.MaxHealth, result.CurrentHealth);
        Assert.AreEqual(result.Archetype.MaxResource, result.Archetype.CurrentResource);

        // Verify persistence IDs.
        Assert.AreEqual(21, result.Id);
        Assert.AreEqual(34, result.Inventory.Id);

        _players.Verify(
            x => x.AddPlayer((Player)result),
            Times.Once);
    }

    [TestMethod]
    public void InitializePlayer_Campaign_ArchetypeCancelled_DoesNotPersist()
    {
        // Arrange
        var archetype = NewArchetype();

        _input.Setup(x => x.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>()))
            .Returns("Uncreated Hero");

        _archetypes.Setup(x => x.GetAllArchetypes()).Returns([archetype]);

        SelectArchetype(null);

        // Act
        var result = _sut.InitializePlayer(campaign: true);

        // Assert
        Assert.IsNull(result);

        VerifyMessage("Character creation cancelled. Returning to the main menu.");

        _archetypes.Verify(x => x.GetAllArchetypes(), Times.Once);

        _input.Verify(x => x.Selector(
            It.IsAny<List<Archetype>>(),
            It.IsAny<Func<Archetype, string>>(),
            "Select the archetype of Uncreated Hero",
            It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Once);

        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Adventure_RestoresSavedMaxHealthWithoutIncreasingIt()
    {
        var player = NewInitializedPlayer();
        player.LevelUp();
        player.LevelUp();
        var persistedMaxHealth = player.MaxHealth;
        player.CurrentHealth = 0; // Runtime-only value after EF reload.
        ArrangeExistingCharacter(player, player);

        var loaded = _sut.InitializePlayer(campaign: false);

        Assert.AreSame(player, loaded);
        Assert.AreEqual(3, loaded!.Level);
        Assert.AreEqual(persistedMaxHealth, loaded.MaxHealth,
            "Loading cannot grant additional level-up health.");
        Assert.AreEqual(persistedMaxHealth, loaded.CurrentHealth);
    }

    [TestMethod]
    public void InitializePlayer_Adventure_PreservesReconstructedArchetypeStats()
    {
        var player = NewInitializedPlayer();
        player.LevelUp();
        player.LevelUp();
        var attack = player.Archetype.AttackBonus;
        var defense = player.Archetype.DefenseBonus;
        var resistance = player.Archetype.ResistanceBonus;
        var speed = player.Archetype.Speed;
        var maxResource = player.Archetype.MaxResource;
        var recovery = player.Archetype.RecoveryRate;
        player.Archetype.UseResource(5); // Runtime-only resource must refill on resume.
        ArrangeExistingCharacter(player, player);

        var loaded = _sut.InitializePlayer(campaign: false);

        Assert.IsNotNull(loaded);
        Assert.AreEqual(attack, loaded.Archetype.AttackBonus, "Do not replay saved attack gains.");
        Assert.AreEqual(defense, loaded.Archetype.DefenseBonus, "Do not replay saved defense gains.");
        Assert.AreEqual(resistance, loaded.Archetype.ResistanceBonus);
        Assert.AreEqual(speed, loaded.Archetype.Speed);
        Assert.AreEqual(maxResource, loaded.Archetype.MaxResource, "Do not replay saved resource gains.");
        Assert.AreEqual(recovery, loaded.Archetype.RecoveryRate);
        Assert.AreEqual(maxResource, loaded.Archetype.CurrentResource,
            "Runtime resources should initialize to the saved maximum.");
    }

    [TestMethod]
    public void InitializePlayer_Adventure_PreservesEquipmentReconstructedByDao()
    {
        var player = NewInitializedPlayer();
        var sword = new Weapon
        {
            Name = "Persisted Sword", RequiredLevel = 1, Durability = 20,
            AttackPower = 18, DamageType = DamageType.Martial
        };
        player.Inventory.AddItem(sword);
        player.Equip(sword);
        player.Equipment.Clear(); // The DAO reconstructs this runtime collection before returning the player.
        Assert.IsTrue(sword.IsEquipped());
        ArrangeExistingCharacter(player, player);

        _players
            .Setup(x => x.GetPlayerByIdNoTracking(player.Id))
            .Returns(() =>
            {
                player.RebuildEquipment();
                return player;
            });

        var loaded = _sut.InitializePlayer(campaign: false);

        Assert.IsNotNull(loaded);
        Assert.IsTrue(sword.IsEquipped());
        Assert.IsTrue(loaded.Equipment.Contains(sword));
        Assert.AreSame(loaded.Inventory, sword.Inventory);
        Assert.IsTrue(loaded.GetStat(StatType.Attack) >= sword.AttackPower);
    }

    [TestMethod]
    public void InitializePlayer_Adventure_SelectionCancelled_DoesNotLoadPlayer()
    {
        // Arrange
        var listed = NewInitializedPlayer();

        _players.Setup(x => x.GetAllPlayers()).Returns([listed]);

        SelectPlayer(null);

        // Act
        var result = _sut.InitializePlayer(campaign: false);

        // Assert
        Assert.IsNull(result);

        VerifyMessage("Character selection cancelled. Returning to the main menu.");

        _players.Verify(x => x.GetAllPlayers(), Times.Once);

        _input.Verify(x => x.Selector(
            It.IsAny<List<Player>>(),
            It.IsAny<Func<Player, string>>(),
            "Select a character to play with",
            It.IsAny<Func<Player, ConsoleColor>?>()), Times.Once);

        _players.Verify(x => x.GetPlayerByIdNoTracking(It.IsAny<int>()), Times.Never);

        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Adventure_PlayerMissingAfterSelection_ReturnsNull()
    {
        // Arrange
        var selected = NewInitializedPlayer();

        var originalHealth = selected.CurrentHealth;
        var originalLevel = selected.Level;
        var originalResource = selected.Archetype.CurrentResource;

        ArrangeExistingCharacter(selected, loaded: null);

        // Act
        var result = _sut.InitializePlayer(campaign: false);

        // Assert
        Assert.IsNull(result);

        VerifyMessage(
            $"Character [{selected.Name}] is no longer available. Select Adventure again to choose another character.");

        Assert.AreEqual(originalHealth, selected.CurrentHealth);
        Assert.AreEqual(originalLevel, selected.Level);
        Assert.AreEqual(originalResource, selected.Archetype.CurrentResource);

        _players.Verify(x => x.GetAllPlayers(), Times.Once);
        _players.Verify(x => x.GetPlayerByIdNoTracking(selected.Id), Times.Once);

        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Campaign_AddPlayerThrows_PropagatesException()
    {
        var archetype = NewArchetype();
        archetype.Id = 7;
        _input.Setup(x => x.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>()))
            .Returns("New Hero");
        _archetypes.Setup(x => x.GetAllArchetypes()).Returns([archetype]);
        SelectArchetype(archetype);
        var failure = new InvalidOperationException("Database insert failed");
        _players.Setup(x => x.AddPlayer(It.IsAny<Player>()))
            .Throws(failure);

        var ex = Assert.ThrowsException<InvalidOperationException>(() => _sut.InitializePlayer(campaign: true));

        Assert.AreSame(failure, ex);
        _players.Verify(x => x.AddPlayer(It.IsAny<Player>()), Times.Once);
        _players.Verify(x => x.SavePlayerState(It.IsAny<Player>()), Times.Never);
    }

    [TestMethod]
    public void SavePlayer_DaoThrows_PropagatesException()
    {
        var player = NewInitializedPlayer();
        var failure = new InvalidOperationException("Database save failed");
        _players.Setup(x => x.SavePlayerState(player))
            .Throws(failure);

        var ex = Assert.ThrowsException<InvalidOperationException>(() => _sut.SavePlayer(player));

        Assert.AreSame(failure, ex);
        _players.Verify(x => x.SavePlayerState(player), Times.Once);
    }


    [TestMethod]
    public void InitializePlayer_Campaign_InvalidPlayerId_ThrowsInvalidOperationException()
    {
        var archetype = NewArchetype();
        archetype.Id = 7;

        _input.Setup(x => x.ReadOptionalString(
                It.IsAny<string>(),
                It.IsAny<string[]?>()))
            .Returns("New Hero");

        _archetypes.Setup(x => x.GetAllArchetypes())
            .Returns([archetype]);

        SelectArchetype(archetype);

        // Simulate persistence assigning an inventory ID,
        // but failing to assign the player ID.
        _players.Setup(x => x.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(player =>
            {
                player.Id = 0;
                player.Inventory.Id = 34;
            });

        var ex = Assert.ThrowsException<InvalidOperationException>(() => _sut.InitializePlayer(campaign: true));

        StringAssert.Contains(
            ex.Message,
            "Failed to persist the new campaign player and inventory.");

        _players.Verify(
            x => x.AddPlayer(It.IsAny<Player>()),
            Times.Once);

        _players.Verify(
            x => x.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
    }

    [TestMethod]
    public void InitializePlayer_Campaign_InvalidInventoryId_ThrowsInvalidOperationException()
    {
        var archetype = NewArchetype();
        archetype.Id = 7;

        _input.Setup(x => x.ReadOptionalString(
                It.IsAny<string>(),
                It.IsAny<string[]?>()))
            .Returns("New Hero");

        _archetypes.Setup(x => x.GetAllArchetypes())
            .Returns([archetype]);

        SelectArchetype(archetype);

        // Simulate persistence assigning a player ID,
        // but failing to assign the inventory ID.
        _players.Setup(x => x.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(player =>
            {
                player.Id = 21;
                player.Inventory.Id = 0;
            });

        var ex = Assert.ThrowsException<InvalidOperationException>(() => _sut.InitializePlayer(campaign: true));

        StringAssert.Contains(
            ex.Message,
            "Failed to persist the new campaign player and inventory.");

        _players.Verify(
            x => x.AddPlayer(It.IsAny<Player>()),
            Times.Once);

        _players.Verify(
            x => x.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
    }

    [TestMethod]
    public void InitializePlayer_Adventure_LoadThrows_PropagatesException()
    {
        var selected = NewInitializedPlayer();

        _players.Setup(x => x.GetAllPlayers())
            .Returns([selected]);

        SelectPlayer(selected);

        var failure = new InvalidOperationException("Database load failed");
        _players.Setup(x => x.GetPlayerByIdNoTracking(selected.Id))
            .Throws(failure);

        var originalLevel = selected.Level;
        var originalMaxHealth = selected.MaxHealth;
        var originalAttack = selected.Archetype.AttackBonus;

        var ex = Assert.ThrowsException<InvalidOperationException>(() => _sut.InitializePlayer(campaign: false));

        Assert.AreSame(failure, ex);

        // The failed load must not modify the selected character.
        Assert.AreEqual(originalLevel, selected.Level);
        Assert.AreEqual(originalMaxHealth, selected.MaxHealth);
        Assert.AreEqual(originalAttack, selected.Archetype.AttackBonus);

        _players.Verify(
            x => x.GetAllPlayers(),
            Times.Once);

        _players.Verify(
            x => x.GetPlayerByIdNoTracking(selected.Id),
            Times.Once);

        _players.Verify(
            x => x.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
    }

    [TestMethod]
    public void InitializePlayer_Adventure_ReinitializesSkillsWithoutChangingLevel()
    {
        var player = NewInitializedPlayer();

        var skill = new SupportSkill
        {
            Name = "Battle Focus",
            Description = "Temporarily increases attack.",
            RequiredLevel = 1,
            Cost = 5,
            Power = 3,
            Cooldown = 4,
            Duration = 2,
            TargetType = TargetType.Self,
            SkillCategory = SkillCategory.Support,
            SupportEffect = SupportEffectType.Boost,
            StatAffected = StatType.Attack
        };

        player.Archetype.Skills.Add(skill);

        // Simulate a character who has progressed during gameplay.
        player.LevelUp();
        player.LevelUp();

        Assert.AreEqual(3, player.Level);

        // Simulate runtime-only state before loading.
        skill.Reset();
        player.CurrentHealth = 0;
        player.Archetype.UseResource(5);

        Assert.IsTrue(skill.IsOnCooldown);

        var savedLevel = player.Level;
        var savedMaxHealth = player.MaxHealth;
        var savedAttack = player.Archetype.AttackBonus;
        var savedMaxResource = player.Archetype.MaxResource;
        var savedRecovery = player.Archetype.RecoveryRate;

        ArrangeExistingCharacter(player, player);

        var loaded = _sut.InitializePlayer(campaign: false);

        Assert.IsNotNull(loaded);
        Assert.AreSame(player, loaded);

        // Persisted progression must not be replayed.
        Assert.AreEqual(savedLevel, loaded.Level);
        Assert.AreEqual(savedMaxHealth, loaded.MaxHealth);
        Assert.AreEqual(savedAttack, loaded.Archetype.AttackBonus);
        Assert.AreEqual(savedMaxResource, loaded.Archetype.MaxResource);
        Assert.AreEqual(savedRecovery, loaded.Archetype.RecoveryRate);

        // Runtime health and resources are restored.
        Assert.AreEqual(savedMaxHealth, loaded.CurrentHealth);
        Assert.AreEqual(
            savedMaxResource,
            loaded.Archetype.CurrentResource);

        // Runtime skill cooldown state is reconstructed.
        Assert.IsFalse(skill.IsOnCooldown);
        Assert.AreEqual(skill.Cooldown + 1, skill.ElapsedTime);

        // Skill definitions must remain unchanged.
        Assert.AreEqual(4, skill.Cooldown);
        Assert.AreEqual(2, skill.Duration);
        Assert.AreEqual(5, skill.Cost);
        Assert.AreEqual(3, skill.Power);

        _players.Verify(
            x => x.GetPlayerByIdNoTracking(player.Id),
            Times.Once);

        _players.Verify(
            x => x.SavePlayerState(It.IsAny<Player>()),
            Times.Never);
    }

    private (Archetype Definition, IPlayer First, IPlayer Second)
        CreateCharactersWithSharedSkillDefinition(TestSkillType skillType)
    {
        var archetype = NewArchetype();
        archetype.Id = 7;

        archetype.Skills.Add(
            CreateSkill("Shared Test Skill", skillType));

        _input.Setup(x => x.ReadOptionalString(
                It.IsAny<string>(),
                It.IsAny<string[]?>()))
            .Returns("Test Hero");

        _archetypes.Setup(x => x.GetAllArchetypes())
            .Returns([archetype]);

        SelectArchetype(archetype);

        var nextId = 0;

        _players.Setup(x => x.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(player =>
            {
                player.Id = ++nextId;
                player.Inventory.Id = player.Id;
            });

        var first = _sut.InitializePlayer(campaign: true);
        var second = _sut.InitializePlayer(campaign: true);

        Assert.IsNotNull(first);
        Assert.IsNotNull(second);

        return (archetype, (Player)first, second);
    }

    [DataTestMethod]
    [DataRow(TestSkillType.Martial)]
    [DataRow(TestSkillType.Magical)]
    [DataRow(TestSkillType.Support)]
    [DataRow(TestSkillType.Ultimate)]
    [DataRow(TestSkillType.Boss)]
    public void InitializePlayer_SharedArchetype_SkillsAreIndependentInstances(
        TestSkillType skillType)
    {
        // Arrange and Act
        var (definition, first, second) =
            CreateCharactersWithSharedSkillDefinition(skillType);

        var originalSkill = definition.Skills.Single();
        var firstSkill = first.Archetype.Skills.Single();
        var secondSkill = second.Archetype.Skills.Single();

        // Assert
        Assert.AreNotSame(
            first.Archetype.Skills,
            second.Archetype.Skills);

        Assert.AreNotSame(originalSkill, firstSkill);
        Assert.AreNotSame(originalSkill, secondSkill);
        Assert.AreNotSame(firstSkill, secondSkill);

        Assert.AreEqual(
            originalSkill.GetType(),
            firstSkill.GetType());

        Assert.AreEqual(
            originalSkill.GetType(),
            secondSkill.GetType());

        Assert.AreEqual(originalSkill.Name, firstSkill.Name);
        Assert.AreEqual(originalSkill.Name, secondSkill.Name);

        Assert.AreEqual(
            originalSkill.RequiredLevel,
            firstSkill.RequiredLevel);

        Assert.AreEqual(originalSkill.Cost, firstSkill.Cost);

        Assert.AreEqual(
            originalSkill.TargetType,
            firstSkill.TargetType);

        Assert.AreEqual(
            originalSkill.SkillCategory,
            firstSkill.SkillCategory);
    }

    [DataTestMethod]
    [DataRow(TestSkillType.Martial)]
    [DataRow(TestSkillType.Magical)]
    [DataRow(TestSkillType.Support)]
    [DataRow(TestSkillType.Ultimate)]
    public void InitializePlayer_SharedArchetype_ResetDoesNotAffectOtherPlayer(
        TestSkillType skillType)
    {
        // Arrange
        var (definition, first, second) =
            CreateCharactersWithSharedSkillDefinition(skillType);

        var originalSkill = definition.Skills.Single();
        var firstSkill = first.Archetype.Skills.Single();
        var secondSkill = second.Archetype.Skills.Single();

        // Make both runtime skills ready, including ultimates.
        firstSkill.ElapsedTime = firstSkill.Cooldown + 1;
        secondSkill.ElapsedTime = secondSkill.Cooldown + 1;

        var originalDefinitionElapsedTime =
            originalSkill.ElapsedTime;

        var secondElapsedTime = secondSkill.ElapsedTime;

        Assert.IsFalse(firstSkill.IsOnCooldown);
        Assert.IsFalse(secondSkill.IsOnCooldown);

        // Act
        firstSkill.Reset();

        // Assert
        Assert.AreEqual(0, firstSkill.ElapsedTime);
        Assert.IsTrue(firstSkill.IsOnCooldown);

        Assert.AreEqual(
            secondElapsedTime,
            secondSkill.ElapsedTime);

        Assert.IsFalse(secondSkill.IsOnCooldown);

        Assert.AreEqual(
            originalDefinitionElapsedTime,
            originalSkill.ElapsedTime);
    }

    [DataTestMethod]
    [DataRow(TestSkillType.Martial)]
    [DataRow(TestSkillType.Magical)]
    [DataRow(TestSkillType.Support)]
    [DataRow(TestSkillType.Ultimate)]
    public void InitializePlayer_SharedArchetype_ElapsedTimeUpdatesAreIndependent(
        TestSkillType skillType)
    {
        // Arrange
        var (definition, first, second) =
            CreateCharactersWithSharedSkillDefinition(skillType);

        var originalSkill = definition.Skills.Single();
        var firstSkill = first.Archetype.Skills.Single();
        var secondSkill = second.Archetype.Skills.Single();

        firstSkill.Reset();
        secondSkill.Reset();

        var originalElapsedTime = originalSkill.ElapsedTime;

        // Act
        for (var turn = 0; turn < firstSkill.Cooldown; turn++)
        {
            firstSkill.UpdateElapsedTime();
        }

        // Assert
        Assert.AreEqual(
            firstSkill.Cooldown,
            firstSkill.ElapsedTime);

        Assert.IsFalse(firstSkill.IsOnCooldown);

        Assert.AreEqual(0, secondSkill.ElapsedTime);
        Assert.IsTrue(secondSkill.IsOnCooldown);

        Assert.AreEqual(
            originalElapsedTime,
            originalSkill.ElapsedTime);
    }

    [TestMethod]
    public void InitializePlayer_SharedArchetype_ActivatingSkillDoesNotAffectOtherPlayer()
    {
        // Arrange
        var (definition, first, second) =
            CreateCharactersWithSharedSkillDefinition(
                TestSkillType.Support);

        var originalSkill = definition.Skills.Single();

        var firstSkill =
            (SupportSkill)first.Archetype.Skills.Single();

        var secondSkill =
            (SupportSkill)second.Archetype.Skills.Single();

        var firstResource = first.Archetype.CurrentResource;
        var secondResource = second.Archetype.CurrentResource;
        var definitionResource = definition.CurrentResource;

        var secondElapsedTime = secondSkill.ElapsedTime;
        var definitionElapsedTime = originalSkill.ElapsedTime;

        Assert.IsFalse(firstSkill.IsOnCooldown);
        Assert.IsFalse(secondSkill.IsOnCooldown);

        var firstResistance = first.GetStat(StatType.Resistance);
        var secondResistance = second.GetStat(StatType.Resistance);

        // Act
        firstSkill.Activate(first);

        // Assert
        Assert.IsTrue(first.GetStat(StatType.Resistance) > firstResistance);
        Assert.AreEqual(secondResistance, second.GetStat(StatType.Resistance));
        Assert.AreEqual(0, firstSkill.ElapsedTime);
        Assert.IsTrue(firstSkill.IsOnCooldown);

        Assert.AreEqual(
            firstResource - firstSkill.Cost,
            first.Archetype.CurrentResource);

        // The other player's cooldown and resources are unchanged.
        Assert.AreEqual(
            secondElapsedTime,
            secondSkill.ElapsedTime);

        Assert.IsFalse(secondSkill.IsOnCooldown);

        Assert.AreEqual(
            secondResource,
            second.Archetype.CurrentResource);

        // The original definition remains unchanged.
        Assert.AreEqual(
            definitionElapsedTime,
            originalSkill.ElapsedTime);

        Assert.AreEqual(
            definitionResource,
            definition.CurrentResource);
    }

    [DataTestMethod]
    [DataRow(TestSkillType.Martial)]
    [DataRow(TestSkillType.Magical)]
    [DataRow(TestSkillType.Support)]
    [DataRow(TestSkillType.Ultimate)]
    public void InitializePlayer_PreviousCharacterUsedSkill_NewCharacterHasFreshCooldown(
        TestSkillType skillType)
    {
        // Arrange
        var (definition, first, _) =
            CreateCharactersWithSharedSkillDefinition(skillType);

        var firstSkill = first.Archetype.Skills.Single();

        // Create runtime state that should not carry over.
        firstSkill.Power += 100;
        firstSkill.Cooldown += 10;
        firstSkill.Reset();

        // Act
        var newPlayer = _sut.InitializePlayer(campaign: true);

        // Assert
        Assert.IsNotNull(newPlayer);

        var newSkill = newPlayer.Archetype.Skills.Single();
        var originalSkill = definition.Skills.Single();

        Assert.AreNotSame(firstSkill, newSkill);
        Assert.AreNotSame(originalSkill, newSkill);

        Assert.AreNotEqual(firstSkill.Power, newSkill.Power);
        Assert.AreNotEqual(firstSkill.Cooldown, newSkill.Cooldown);

        if (newSkill is UltimateSkill ultimate)
        {
            // Ultimates must charge before their first use.
            Assert.AreEqual(0, ultimate.ElapsedTime);
            Assert.IsFalse(ultimate.IsReady);
        }
        else
        {
            // Ordinary skills begin ready.
            Assert.AreEqual(
                newSkill.Cooldown + 1,
                newSkill.ElapsedTime);

            Assert.IsFalse(newSkill.IsOnCooldown);

            Assert.AreEqual(originalSkill.Power, newSkill.Power);
            Assert.AreEqual(
                originalSkill.Cooldown,
                newSkill.Cooldown);
        }
    }

    [TestMethod]
    public void InitializePlayer_Campaign_NoArchetypes_ReturnsNullWithoutPersistence()
    {
        // Arrange
        _archetypes.Setup(x => x.GetAllArchetypes()).Returns([]);

        // Act
        var result = _sut.InitializePlayer(true);

        // Assert
        Assert.IsNull(result);

        VerifyMessage(
            "No archetypes are available. Character creation is currently unavailable.");

        _archetypes.Verify(x => x.GetAllArchetypes(), Times.Once);

        // Character creation is impossible, so no input should be requested.
        _input.VerifyNoOtherCalls();
        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Adventure_NoCharacters_ReturnsNullWithoutLoading()
    {
        // Arrange
        _players.Setup(x => x.GetAllPlayers()).Returns([]);

        // Act
        var result = _sut.InitializePlayer(false);

        // Assert
        Assert.IsNull(result);

        VerifyMessage(
            "No saved characters are available. Start a Campaign to create your first character.");

        _players.Verify(x => x.GetAllPlayers(), Times.Once);

        // An empty selector must never be displayed.
        _input.VerifyNoOtherCalls();
        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Campaign_InvalidHealthBase_DoesNotPersist()
    {
        var definition = NewArchetype();
        definition.HealthBase = 1;
        _input.Setup(x => x.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns("Hero");
        _archetypes.Setup(x => x.GetAllArchetypes()).Returns([definition]);
        SelectArchetype(definition);

        Assert.ThrowsException<InvalidOperationException>(() => _sut.InitializePlayer(true));

        _players.VerifyNoOtherCalls();
        Assert.AreEqual(1, definition.HealthBase);
    }

    [TestMethod]
    public void InitializePlayer_Adventure_ReturnsIndependentLoadedPlayerWithoutMutatingSelection()
    {
        var selected = NewInitializedPlayer();
        var loaded = NewInitializedPlayer(selected.Id);
        selected.CurrentHealth = 2;
        selected.Archetype.UseResource(3);
        var selectedResource = selected.Archetype.CurrentResource;
        loaded.LevelUp();
        loaded.CurrentHealth = 4;
        loaded.Archetype.UseResource(5);
        loaded.Inventory.Gold = 123m;
        loaded.Inventory.Capacity = 77m;
        var inventory = loaded.Inventory;
        var health = loaded.MaxHealth;
        var maxResource = loaded.Archetype.MaxResource;
        ArrangeExistingCharacter(selected, loaded);

        var result = _sut.InitializePlayer(false);

        Assert.AreSame(loaded, result);
        Assert.AreNotSame(selected, result);
        Assert.AreEqual(2, selected.CurrentHealth);
        Assert.AreEqual(selectedResource, selected.Archetype.CurrentResource);
        Assert.AreEqual(1, selected.Level);
        Assert.AreEqual(2, loaded.Level);
        Assert.AreEqual(health, loaded.CurrentHealth);
        Assert.AreEqual(maxResource, loaded.Archetype.CurrentResource);
        Assert.AreSame(inventory, loaded.Inventory);
        Assert.AreEqual(123m, inventory.Gold);
        Assert.AreEqual(77m, inventory.Capacity);
        _players.Verify(x => x.GetAllPlayers(), Times.Once);
        _players.Verify(x => x.GetPlayerByIdNoTracking(selected.Id), Times.Once);
        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Adventure_MixedSkillTypes_RestoresCorrectCooldownStates()
    {
        var player = NewInitializedPlayer();
        player.LevelUp();
        var basic = CreateSkill("Strike", TestSkillType.Martial);
        var locked = CreateSkill("Future Skill", TestSkillType.Magical);
        locked.RequiredLevel = player.Level + 3;
        var ultimate = (UltimateSkill)CreateSkill("Ultimate", TestSkillType.Ultimate);
        basic.ElapsedTime = 1;
        locked.ElapsedTime = 0;
        ultimate.ElapsedTime = ultimate.Cooldown + 1;
        player.Archetype.Skills.Add(basic);
        player.Archetype.Skills.Add(locked);
        player.Archetype.Skills.Add(ultimate);
        ArrangeExistingCharacter(player, player);
        var level = player.Level;
        var power = ultimate.Power;

        Assert.AreSame(player, _sut.InitializePlayer(false));

        Assert.AreEqual(basic.Cooldown + 1, basic.ElapsedTime);
        Assert.IsFalse(basic.IsOnCooldown);
        // Skill initialization resets runtime time; required-level validation is separate.
        Assert.AreEqual(locked.Cooldown + 1, locked.ElapsedTime);
        Assert.IsTrue(locked.RequiredLevel > player.Level);
        Assert.AreEqual(0, ultimate.ElapsedTime);
        Assert.IsFalse(ultimate.IsReady);
        Assert.AreEqual(power, ultimate.Power);
        Assert.AreEqual(level, player.Level);
    }

    [TestMethod]
    public void InitializePlayer_Adventure_MaximumCooldown_DoesNotOverflowElapsedTime()
    {
        var player = NewInitializedPlayer();
        var skill = CreateSkill("Long Cooldown", TestSkillType.Martial);
        skill.Cooldown = int.MaxValue;
        skill.ElapsedTime = 0;
        player.Archetype.Skills.Add(skill);
        ArrangeExistingCharacter(player, player);

        Assert.AreSame(player, _sut.InitializePlayer(false));

        Assert.AreEqual(int.MaxValue, skill.ElapsedTime);
        Assert.IsFalse(skill.IsOnCooldown);
    }

    [DataTestMethod]
    [DataRow(-1, 34)]
    [DataRow(21, -1)]
    [DataRow(0, 0)]
    public void InitializePlayer_Campaign_NonpositivePersistenceIds_RejectsCreation(int playerId, int inventoryId)
    {
        var definition = NewArchetype();
        _input.Setup(x => x.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns("Hero");
        _archetypes.Setup(x => x.GetAllArchetypes()).Returns([definition]);
        SelectArchetype(definition);
        _players.Setup(x => x.AddPlayer(It.IsAny<Player>())).Callback<Player>(p =>
        {
            p.Id = playerId;
            p.Inventory.Id = inventoryId;
        });

        var ex = Assert.ThrowsException<InvalidOperationException>(() => _sut.InitializePlayer(true));

        StringAssert.Contains(ex.Message, "Failed to persist the new campaign player and inventory.");
        _players.Verify(x => x.AddPlayer(It.IsAny<Player>()), Times.Once);
        _players.VerifyNoOtherCalls();
    }

    #region Character Name Validation

    [TestMethod]
    public void InitializePlayer_Campaign_NameCancelled_DoesNotSelectArchetypeOrPersist()
    {
        // Arrange
        var archetype = NewArchetype();

        _archetypes.Setup(x => x.GetAllArchetypes()).Returns([archetype]);

        _input.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns((string?)null);

        // Act
        var result = _sut.InitializePlayer(true);

        // Assert
        Assert.IsNull(result);

        VerifyMessage("Character creation cancelled. Returning to the main menu.");

        _archetypes.Verify(x => x.GetAllArchetypes(), Times.Once);

        _input.Verify(x => x.ReadOptionalString(CharacterNamePrompt, null), Times.Once);

        VerifyNoArchetypeSelection();

        _input.VerifyNoOtherCalls();
        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    [DataRow("")]
    [DataRow(" ")]
    [DataRow("   ")]
    [DataRow("\t")]
    [DataRow("\r\n")]
    public void InitializePlayer_Campaign_WhitespaceName_Retries(string invalidName)
    {
        // Arrange
        ArrangeCampaignCreation();

        _input.SetupSequence(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns(invalidName)
            .Returns("Valid Hero")
            .Throws(new ApplicationException("Unexpected additional character name input."));

        // Act
        var result = _sut.InitializePlayer(true);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual("Valid Hero", result.Name);

        VerifyMessage("Character name cannot be empty.");

        _input.Verify(x => x.ReadOptionalString(CharacterNamePrompt, null), Times.Exactly(2));

        _players.Verify(x => x.AddPlayer((Player)result), Times.Once);
        _players.Verify(x => x.AddPlayer(It.IsAny<Player>()), Times.Once);
    }

    [TestMethod]
    [DataRow(" Hero ", "Hero")]
    [DataRow("   New Hero   ", "New Hero")]
    [DataRow("\tHero\t", "Hero")]
    [DataRow("Hero of the North", "Hero of the North")]
    public void InitializePlayer_Campaign_ValidName_IsTrimmed(string input, string expectedName)
    {
        // Arrange
        ArrangeCampaignCreation();

        _input.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns(input);

        // Act
        var result = _sut.InitializePlayer(true);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(expectedName, result.Name);

        _input.Verify(x => x.Selector(
            It.IsAny<List<Archetype>>(),
            It.IsAny<Func<Archetype, string>>(),
            $"Select the archetype of {expectedName}",
            It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Once);

        _players.Verify(x => x.AddPlayer(
            It.Is<Player>(p => p.Name == expectedName)), Times.Once);
    }

    [TestMethod]
    public void InitializePlayer_Campaign_MultipleInvalidNames_RetriesUntilValid()
    {
        // Arrange
        ArrangeCampaignCreation();

        _input.SetupSequence(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns("")
            .Returns("  ")
            .Returns("\t")
            .Returns("  Valid Hero  ")
            .Throws(new ApplicationException("Unexpected additional character name input."));

        // Act
        var result = _sut.InitializePlayer(true);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual("Valid Hero", result.Name);

        _input.Verify(x => x.ReadOptionalString(CharacterNamePrompt, null), Times.Exactly(4));

        _output.Verify(o => o.WriteLine(
            "Character name cannot be empty.",
            ConsoleColor.Yellow), Times.Exactly(3));

        _players.Verify(x => x.AddPlayer(It.IsAny<Player>()), Times.Once);
    }

    [TestMethod]
    public void InitializePlayer_Campaign_InvalidNameThenCancelled_DoesNotPersist()
    {
        // Arrange
        var archetype = NewArchetype();

        _archetypes.Setup(x => x.GetAllArchetypes()).Returns([archetype]);

        _input.SetupSequence(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns("   ")
            .Returns((string?)null)
            .Throws(new ApplicationException("Unexpected additional character name input."));

        // Act
        var result = _sut.InitializePlayer(true);

        // Assert
        Assert.IsNull(result);

        VerifyMessage("Character name cannot be empty.");
        VerifyMessage("Character creation cancelled. Returning to the main menu.");

        _input.Verify(x => x.ReadOptionalString(CharacterNamePrompt, null), Times.Exactly(2));

        VerifyNoArchetypeSelection();

        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Campaign_UsesOptionalNameInputInsteadOfLegacyInput()
    {
        // Arrange
        ArrangeCampaignCreation();

        _input.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns("New Hero");

        // Act
        var result = _sut.InitializePlayer(true);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual("New Hero", result.Name);

        _input.Verify(x => x.ReadOptionalString(CharacterNamePrompt, null), Times.Once);

        _input.Verify(x => x.ReadString(
            It.IsAny<string>(),
            It.IsAny<string[]?>()), Times.Never);

        _players.Verify(x => x.AddPlayer((Player)result), Times.Once);
    }

    [TestMethod]
    public void InitializePlayer_Campaign_ChecksArchetypeAvailabilityBeforeRequestingName()
    {
        // Arrange
        var archetype = NewArchetype();
        var operations = new List<string>();

        ArrangeCampaignCreation(archetype);

        _archetypes.Setup(x => x.GetAllArchetypes())
            .Returns(() =>
            {
                operations.Add("GetArchetypes");
                return new List<Archetype> { archetype };
            });

        _input.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns(() =>
            {
                operations.Add("ReadName");
                return "New Hero";
            });

        _input.Setup(x => x.Selector(
                It.IsAny<List<Archetype>>(),
                It.IsAny<Func<Archetype, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Archetype, ConsoleColor>?>()))
            .Returns(() =>
            {
                operations.Add("SelectArchetype");
                return archetype;
            });

        _players.Setup(x => x.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(player =>
            {
                operations.Add("PersistPlayer");

                player.Id = 21;
                player.Inventory.Id = 34;
            });

        // Act
        var result = _sut.InitializePlayer(true);

        // Assert
        Assert.IsNotNull(result);

        CollectionAssert.AreEqual(
            new[]
            {
                "GetArchetypes",
                "ReadName",
                "SelectArchetype",
                "PersistPlayer"
            },
            operations.ToArray());
    }

    #endregion

    #region Character Selection and Recovery

    [TestMethod]
    public void InitializePlayer_Adventure_NoCharactersThenAvailable_CanLoadCharacter()
    {
        // Arrange
        var selected = NewInitializedPlayer();
        var loaded = NewInitializedPlayer(selected.Id);

        loaded.CurrentHealth = 2;
        loaded.Archetype.UseResource(5);

        _players.SetupSequence(x => x.GetAllPlayers())
            .Returns([])
            .Returns([selected]);

        SelectPlayer(selected);

        _players.Setup(x => x.GetPlayerByIdNoTracking(selected.Id))
            .Returns(loaded);

        // Act - first attempt
        var unavailable = _sut.InitializePlayer(false);

        // Assert first attempt
        Assert.IsNull(unavailable);

        _input.VerifyNoOtherCalls();

        _players.Verify(x => x.GetPlayerByIdNoTracking(It.IsAny<int>()), Times.Never);

        VerifyMessage(
            "No saved characters are available. Start a Campaign to create your first character.");

        // Act - second attempt
        var result = _sut.InitializePlayer(false);

        // Assert successful recovery
        Assert.AreSame(loaded, result);

        Assert.AreEqual(loaded.MaxHealth, loaded.CurrentHealth);
        Assert.AreEqual(loaded.Archetype.MaxResource, loaded.Archetype.CurrentResource);

        _players.Verify(x => x.GetAllPlayers(), Times.Exactly(2));
        _players.Verify(x => x.GetPlayerByIdNoTracking(selected.Id), Times.Once);

        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Adventure_SelectionCancelledThenRetried_LoadsSelectedCharacter()
    {
        // Arrange
        var selected = NewInitializedPlayer();
        var loaded = NewInitializedPlayer(selected.Id);

        _players.Setup(x => x.GetAllPlayers()).Returns([selected]);

        _input.SetupSequence(x => x.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                "Select a character to play with",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns((Player?)null)
            .Returns(selected);

        _players.Setup(x => x.GetPlayerByIdNoTracking(selected.Id))
            .Returns(loaded);

        // Act - first selection is cancelled
        var cancelled = _sut.InitializePlayer(false);

        Assert.IsNull(cancelled);

        _players.Verify(x => x.GetPlayerByIdNoTracking(It.IsAny<int>()), Times.Never);

        // Act - retry selection
        var result = _sut.InitializePlayer(false);

        // Assert
        Assert.AreSame(loaded, result);

        VerifyMessage("Character selection cancelled. Returning to the main menu.");

        _players.Verify(x => x.GetAllPlayers(), Times.Exactly(2));
        _players.Verify(x => x.GetPlayerByIdNoTracking(selected.Id), Times.Once);

        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Adventure_MissingCharacterThenRetried_UsesCurrentSelection()
    {
        // Arrange
        var missing = NewInitializedPlayer(21);
        missing.Name = "Missing Hero";

        var replacement = NewInitializedPlayer(22);
        replacement.Name = "Available Hero";

        var loaded = NewInitializedPlayer(replacement.Id);
        loaded.Name = replacement.Name;

        _players.SetupSequence(x => x.GetAllPlayers())
            .Returns([missing, replacement])
            .Returns([replacement]);

        _input.SetupSequence(x => x.Selector(
                It.IsAny<List<Player>>(),
                It.IsAny<Func<Player, string>>(),
                "Select a character to play with",
                It.IsAny<Func<Player, ConsoleColor>?>()))
            .Returns(missing)
            .Returns(replacement);

        _players.Setup(x => x.GetPlayerByIdNoTracking(missing.Id))
            .Returns((Player?)null);

        _players.Setup(x => x.GetPlayerByIdNoTracking(replacement.Id))
            .Returns(loaded);

        // Act - stale selection
        var unavailable = _sut.InitializePlayer(false);

        Assert.IsNull(unavailable);

        // Act - subsequent selection
        var result = _sut.InitializePlayer(false);

        // Assert
        Assert.AreSame(loaded, result);
        Assert.AreEqual(22, result!.Id);
        Assert.AreEqual("Available Hero", result.Name);

        VerifyMessage(
            "Character [Missing Hero] is no longer available. Select Adventure again to choose another character.");

        _players.Verify(x => x.GetAllPlayers(), Times.Exactly(2));

        _players.Verify(x => x.GetPlayerByIdNoTracking(missing.Id), Times.Once);
        _players.Verify(x => x.GetPlayerByIdNoTracking(replacement.Id), Times.Once);

        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Adventure_MultipleCharacters_LoadsOnlySelectedCharacter()
    {
        // Arrange
        var first = NewInitializedPlayer(21);
        first.Name = "First Hero";

        var second = NewInitializedPlayer(22);
        second.Name = "Second Hero";

        var loaded = NewInitializedPlayer(second.Id);
        loaded.Name = second.Name;

        _players.Setup(x => x.GetAllPlayers()).Returns([first, second]);

        SelectPlayer(second);

        _players.Setup(x => x.GetPlayerByIdNoTracking(second.Id))
            .Returns(loaded);

        // Act
        var result = _sut.InitializePlayer(false);

        // Assert
        Assert.AreSame(loaded, result);
        Assert.AreEqual(second.Id, result!.Id);
        Assert.AreEqual(second.Name, result.Name);

        _players.Verify(x => x.GetAllPlayers(), Times.Once);

        _players.Verify(x => x.GetPlayerByIdNoTracking(first.Id), Times.Never);
        _players.Verify(x => x.GetPlayerByIdNoTracking(second.Id), Times.Once);

        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Adventure_DoesNotRequestCampaignNameOrArchetype()
    {
        // Arrange
        var selected = NewInitializedPlayer();
        var loaded = NewInitializedPlayer(selected.Id);

        ArrangeExistingCharacter(selected, loaded);

        // Act
        var result = _sut.InitializePlayer(false);

        // Assert
        Assert.AreSame(loaded, result);

        _input.Verify(x => x.ReadOptionalString(
            It.IsAny<string>(),
            It.IsAny<string[]?>()), Times.Never);

        _input.Verify(x => x.ReadString(
            It.IsAny<string>(),
            It.IsAny<string[]?>()), Times.Never);

        VerifyNoArchetypeSelection();

        _archetypes.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Campaign_DoesNotQueryExistingCharacters()
    {
        // Arrange
        ArrangeCampaignCreation();

        _input.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns("New Campaign Hero");

        // Act
        var result = _sut.InitializePlayer(true);

        // Assert
        Assert.IsNotNull(result);

        _players.Verify(x => x.GetAllPlayers(), Times.Never);

        _players.Verify(x => x.GetPlayerByIdNoTracking(It.IsAny<int>()), Times.Never);

        _input.Verify(x => x.Selector(
            It.IsAny<List<Player>>(),
            It.IsAny<Func<Player, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Player, ConsoleColor>?>()), Times.Never);

        _players.Verify(x => x.AddPlayer((Player)result), Times.Once);
    }

    #endregion

    #region Initialization Failure Handling

    [TestMethod]
    public void InitializePlayer_Campaign_ArchetypeQueryFails_DoesNotPromptOrPersist()
    {
        // Arrange
        var expected = new InvalidOperationException("Archetype query failed.");

        _archetypes.Setup(x => x.GetAllArchetypes())
            .Throws(expected);

        // Act
        var actual = Assert.ThrowsException<InvalidOperationException>(() => _sut.InitializePlayer(true));

        // Assert
        Assert.AreSame(expected, actual);

        _archetypes.Verify(x => x.GetAllArchetypes(), Times.Once);

        _input.VerifyNoOtherCalls();
        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Campaign_NameInputFails_DoesNotSelectArchetypeOrPersist()
    {
        // Arrange
        var archetype = NewArchetype();
        var expected = new ApplicationException("Character input failed.");

        _archetypes.Setup(x => x.GetAllArchetypes()).Returns([archetype]);

        _input.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Throws(expected);

        // Act
        var actual = Assert.ThrowsException<ApplicationException>(() => _sut.InitializePlayer(true));

        // Assert
        Assert.AreSame(expected, actual);

        VerifyNoArchetypeSelection();

        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Adventure_CharacterQueryFails_DoesNotPromptOrLoad()
    {
        // Arrange
        var expected = new InvalidOperationException("Character query failed.");

        _players.Setup(x => x.GetAllPlayers()).Throws(expected);

        // Act
        var actual = Assert.ThrowsException<InvalidOperationException>(() => _sut.InitializePlayer(false));

        // Assert
        Assert.AreSame(expected, actual);

        _players.Verify(x => x.GetAllPlayers(), Times.Once);

        _players.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    #endregion

    private const string CharacterNamePrompt = "\nWhat is the name of your character?";

    private void ArrangeCampaignCreation(Archetype? definition = null)
    {
        var archetype = definition ?? NewArchetype();

        archetype.Id = 7;

        _archetypes.Setup(x => x.GetAllArchetypes()).Returns([archetype]);

        SelectArchetype(archetype);

        _players.Setup(x => x.AddPlayer(It.IsAny<Player>()))
            .Callback<Player>(player =>
            {
                player.Id = 21;
                player.Inventory.Id = 34;
            });
    }

    private void VerifyMessage(string message)
    {
        _output.Verify(o => o.WriteLine(
            message, ConsoleColor.Yellow), Times.Once);
    }

    private void VerifyNoArchetypeSelection()
    {
        _input.Verify(x => x.Selector(
            It.IsAny<List<Archetype>>(),
            It.IsAny<Func<Archetype, string>>(),
            It.IsAny<string>(),
            It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Never);
    }
}