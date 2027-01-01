using ConsoleGame.Exceptions;
using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.DungeonServiceTests;

[TestClass]
public class SetupTests
{
    private const int MinimumLevel = 10;
    private const string EnteredMessagePrefix =
        "\nYou have successfully entered the level ";
    private const string GenerationFailureMessage =
        "Unable to generate a dungeon using the selected configuration. Please try another theme.";

    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IIoManager> _io = null!;
    private Mock<IRoomNavigationService> _navigationService = null!;
    private Mock<IRoomNavigationHelper> _navigationHelper = null!;
    private Mock<IPlayerDao> _players = null!;
    private Mock<IArchetypeDao> _archetypes = null!;
    private Mock<IMonsterScalingProfileService> _scaling = null!;
    private Mock<IDungeonFactory> _factory = null!;
    private Mock<IDungeonConfigurationHelper> _configuration = null!;
    private PlayerHelper _playerHelper = null!;
    private CraftingHelper _craftingHelper = null!;
    private EquipmentHelper _equipmentHelper = null!;
    private CombatHelper _combatHelper = null!;
    private DungeonService _service = null!;

    private readonly MonsterScalingProfile _profile = new(20M, 60);

    [TestInitialize]
    public void Initialize()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();

        _io = new Mock<IIoManager>();
        _io.SetupGet(i => i.InputManager).Returns(_input.Object);
        _io.SetupGet(i => i.OutputManager).Returns(_output.Object);

        _players = new Mock<IPlayerDao>(MockBehavior.Strict);
        _archetypes = new Mock<IArchetypeDao>(MockBehavior.Strict);
        _scaling = new Mock<IMonsterScalingProfileService>(MockBehavior.Strict);
        _factory = new Mock<IDungeonFactory>(MockBehavior.Strict);
        _configuration = new Mock<IDungeonConfigurationHelper>(MockBehavior.Strict);

        _navigationService = new Mock<IRoomNavigationService>(MockBehavior.Strict);
        _navigationHelper = new Mock<IRoomNavigationHelper>();

        _playerHelper = new PlayerHelper(
            _input.Object, _output.Object, _players.Object, _archetypes.Object,
            NullLogger<PlayerHelper>.Instance);
        var merchantHelper = new MerchantHelper(
            _input.Object,
            _output.Object,
            Mock.Of<IRandomProvider>(),
            new Mock<IRecipeDao>(MockBehavior.Strict).Object,
            NullLogger<MerchantHelper>.Instance);

        var craftingRecipes = new Mock<IRecipeDao>(MockBehavior.Strict);
        var craftingService = new Mock<ICraftingService>(MockBehavior.Strict);

        var recipeMenu = new RecipeMenu(
            craftingRecipes.Object, _input.Object, _output.Object);

        _craftingHelper = new CraftingHelper(
            _output.Object, _input.Object, craftingRecipes.Object,
            craftingService.Object, recipeMenu);

        _equipmentHelper = new EquipmentHelper(_input.Object, _output.Object, NullLogger<EquipmentHelper>.Instance);
        var consumableHelper = new CombatConsumableHelper(
            _input.Object, _output.Object, NullLogger<CombatConsumableHelper>.Instance);

        var combatItemHelper = new CombatItemHelper(_equipmentHelper, consumableHelper);
        var turnScheduler = new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance);

        var roundCoordinator = new CombatRoundCoordinator(
            turnScheduler, NullLogger<CombatRoundCoordinator>.Instance,
            NullLogger<DamageResolver>.Instance);

        var combatDisplayHelper = new CombatDisplayHelper(
            new CombatActionDisplayHelper(_output.Object),
            new CombatMenuDisplayHelper(_output.Object));

        var combatSkillHelper = new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance);

        _combatHelper = new CombatHelper(
            _input.Object, _output.Object, combatItemHelper, roundCoordinator,
            combatDisplayHelper, combatSkillHelper, NullLogger<CombatHelper>.Instance);

        _service = new DungeonService(
            _io.Object, _playerHelper, _scaling.Object, _factory.Object,
            _configuration.Object, _navigationService.Object, _navigationHelper.Object, merchantHelper, _craftingHelper,
            _equipmentHelper, _combatHelper, Mock.Of<ILootHelper>(), NullLogger<DungeonService>.Instance);
    }

    #region Constructor validation

    [TestMethod]
    [DataRow("ioManager")]
    [DataRow("playerHelper")]
    [DataRow("monsterScalingProfileService")]
    [DataRow("dungeonFactory")]
    [DataRow("configurationHelper")]
    [DataRow("roomNavigationService")]
    [DataRow("roomNavigationHelper")]
    [DataRow("merchantHelper")]
    [DataRow("craftingHelper")]
    [DataRow("equipmentHelper")]
    [DataRow("combatHelper")]
    [DataRow("logger")]
    public void Constructor_NullDependency_ThrowsArgumentNullException(string parameter)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new DungeonService(
            parameter == "ioManager" ? null! : _io.Object,
            parameter == "playerHelper" ? null! : _playerHelper,
            parameter == "monsterScalingProfileService" ? null! : _scaling.Object,
            parameter == "dungeonFactory" ? null! : _factory.Object,
            parameter == "configurationHelper" ? null! : _configuration.Object,
            parameter == "roomNavigationService" ? null! : _navigationService.Object,
            parameter == "roomNavigationHelper" ? null! : _navigationHelper.Object,
            parameter == "merchantHelper" ? null! : new MerchantHelper(
                _input.Object,
                _output.Object,
                Mock.Of<IRandomProvider>(),
                new Mock<IRecipeDao>(MockBehavior.Strict).Object,
                NullLogger<MerchantHelper>.Instance),
            parameter == "craftingHelper" ? null! : _craftingHelper,
            parameter == "equipmentHelper" ? null!: _equipmentHelper,
            parameter == "combatHelper" ? null! : _combatHelper, Mock.Of<ILootHelper>(),

            parameter == "logger" ? null! : NullLogger<DungeonService>.Instance));

        Assert.AreEqual(parameter, exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLootHelper_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            new DungeonService(
                _io.Object, _playerHelper, _scaling.Object, _factory.Object,
                _configuration.Object, _navigationService.Object,
                _navigationHelper.Object, new MerchantHelper(
                    _input.Object,
                    _output.Object,
                    Mock.Of<IRandomProvider>(),
                    new Mock<IRecipeDao>(MockBehavior.Strict).Object,
                    NullLogger<MerchantHelper>.Instance), _craftingHelper,
                _equipmentHelper, _combatHelper, null!, NullLogger<DungeonService>.Instance));

        Assert.AreEqual("lootHelper", exception.ParamName);
    }

    #endregion

    #region Player initialization

    [TestMethod]
    public void SetUpDungeon_PlayerMenuCancelled_DoesNotRequestConfiguration()
    {
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(0);

        Assert.IsFalse(_service.SetUpDungeon());

        _players.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
        VerifyNoConfigurationOrGeneration();
        AssertUnavailableSession();
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpDungeon_NoSavedCharacters_DoesNotRequestConfiguration()
    {
        _players.Setup(d => d.GetAllPlayers()).Returns([]);
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(2);

        Assert.IsFalse(_service.SetUpDungeon());

        _players.Verify(d => d.GetAllPlayers(), Times.Once);
        _players.VerifyNoOtherCalls();
        VerifyNoConfigurationOrGeneration();
        AssertUnavailableSession();
        _input.Verify(i => i.ReadMenuChoice(2, true), Times.Once);
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpDungeon_ExistingCharacterSelectionCancelled_DoesNotGenerateDungeon()
    {
        _players.Setup(d => d.GetAllPlayers()).Returns([NewPlayer()]);
        ChoosePlayer(null);

        Assert.IsFalse(_service.SetUpDungeon());

        _players.Verify(d => d.GetAllPlayers(), Times.Once);
        _players.VerifyNoOtherCalls();
        VerifyNoConfigurationOrGeneration();
        AssertUnavailableSession();
    }

    [TestMethod]
    public void SetUpDungeon_SelectedPlayerReloadsBelowMinimumLevel_RejectsEntry()
    {
        var listed = NewPlayer();
        var reloaded = NewPlayer(MinimumLevel - 1);

        ArrangeExistingPlayer(listed);
        _players.Setup(d => d.GetPlayerByIdNoTracking(listed.Id)).Returns(reloaded);

        Assert.IsFalse(_service.SetUpDungeon());

        _players.Verify(d => d.GetPlayerByIdNoTracking(listed.Id), Times.Once);
        VerifyNoConfigurationOrGeneration();
        VerifyNoExistingPlayerPersistence();
        AssertUnavailableSession();
    }

    [TestMethod]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void SetUpDungeon_ReloadedExistingPlayer_UsesReloadedArchetypeForGeneration(ArchetypeType archetypeType)
    {
        var listed = NewPlayer();
        var reloaded = NewPlayer(id: listed.Id, archetypeType: archetypeType);
        var configuration = StandardConfiguration(reloaded.Level);

        Assert.AreNotSame(listed, reloaded);
        Assert.AreNotEqual(listed.Archetype.ArchetypeType, reloaded.Archetype.ArchetypeType);

        ArrangeExistingPlayer(listed);
        _players.Setup(d => d.GetPlayerByIdNoTracking(listed.Id)).Returns(reloaded);
        ArrangeConfiguration(reloaded, configuration);
        _scaling.Setup(s => s.CreateProfile(reloaded)).Returns(_profile);
        SetupFactory(configuration, archetypeType);

        Assert.IsTrue(_service.SetUpDungeon());

        _players.Verify(d => d.GetPlayerByIdNoTracking(listed.Id), Times.Once);
        VerifyGenerationAttempt(reloaded, configuration);
        VerifyNoExistingPlayerPersistence();
        AssertAvailableSession();
    }

    [TestMethod]
    public void SetUpDungeon_NewCharacterNameCancelled_DoesNotGenerateDungeon()
    {
        _archetypes.Setup(d => d.GetAllArchetypes()).Returns([NewArchetype()]);
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(1);
        _input.Setup(i => i.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns((string?)null);

        Assert.IsFalse(_service.SetUpDungeon());

        _players.VerifyNoOtherCalls();
        VerifyNoConfigurationOrGeneration();
        AssertUnavailableSession();
    }

    [TestMethod]
    [DataRow(ArchetypeType.Martial)]
    [DataRow(ArchetypeType.Magical)]
    [DataRow(ArchetypeType.Hybrid)]
    public void SetUpDungeon_NewCharacterStartsAtMinimumLevel_UsesLevelTenForConfigurationAndScaling(ArchetypeType archetypeType)
    {
        var definition = NewArchetype(archetypeType);
        _archetypes.Setup(d => d.GetAllArchetypes()).Returns([definition]);
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(1);
        _input.Setup(i => i.ReadOptionalString(It.IsAny<string>(), It.IsAny<string[]?>())).Returns("New Dungeon Hero");
        _input.Setup(i => i.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Archetype, ConsoleColor>?>())).Returns(definition);

        Player? created = null;
        _players.Setup(d => d.AddPlayer(It.IsAny<Player>())).Callback<Player>(player =>
        {
            created = player;
            Assert.AreEqual(MinimumLevel, player.Level);
            player.Id = 21;
            player.Inventory.Id = 34;
        });

        var configuration = StandardConfiguration(MinimumLevel);
        _configuration.Setup(c => c.EstablishDungeonConfiguration(It.IsAny<IPlayer>())).Returns((IPlayer player) =>
        {
            Assert.IsNotNull(created);
            Assert.AreSame(created, player);
            Assert.AreEqual(MinimumLevel, player.Level);
            Assert.AreEqual(21, created.Id);
            Assert.AreEqual(34, created.Inventory.Id);
            return configuration;
        });
        _configuration.Setup(c => c.ConfirmDungeonConfiguration(configuration)).Returns(true);
        _scaling.Setup(s => s.CreateProfile(It.IsAny<Player>())).Returns(() =>
        {
            Assert.IsNotNull(created);
            Assert.AreEqual(MinimumLevel, created.Level);
            return _profile;
        });
        SetupFactory(configuration, archetypeType);

        Assert.IsTrue(_service.SetUpDungeon());

        Assert.IsNotNull(created);
        Assert.AreEqual("New Dungeon Hero", created.Name);
        Assert.AreEqual(MinimumLevel, created.Level);
        Assert.AreEqual(archetypeType, created.Archetype.ArchetypeType);
        _players.Verify(d => d.AddPlayer(created), Times.Once);
        _players.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never);
        VerifyGenerationAttempt(created, configuration);
        AssertAvailableSession();
    }

    #endregion

    #region Configuration delegation and generation

    [TestMethod]
    public void SetUpDungeon_ConfigurationCancelled_DoesNotConfirmOrGenerate()
    {
        var player = NewPlayer();
        ArrangeExistingPlayer(player);
        _configuration.Setup(c => c.EstablishDungeonConfiguration(player)).Returns((DungeonConfiguration?)null);

        Assert.IsFalse(_service.SetUpDungeon());

        _configuration.Verify(c => c.EstablishDungeonConfiguration(player), Times.Once);
        _configuration.VerifyNoOtherCalls();
        VerifyNoGeneration();
        AssertUnavailableSession();
    }

    [TestMethod]
    [DataRow(10, ArchetypeType.Martial)]
    [DataRow(17, ArchetypeType.Martial)]
    [DataRow(25, ArchetypeType.Martial)]
    [DataRow(10, ArchetypeType.Magical)]
    [DataRow(17, ArchetypeType.Magical)]
    [DataRow(25, ArchetypeType.Magical)]
    [DataRow(10, ArchetypeType.Hybrid)]
    [DataRow(17, ArchetypeType.Hybrid)]
    [DataRow(25, ArchetypeType.Hybrid)]
    public void SetUpDungeon_ExistingPlayer_PassesPlayerAndLevelThroughToGeneration(int level, ArchetypeType archetypeType)
    {
        var player = NewPlayer(level, archetypeType: archetypeType);
        var configuration = StandardConfiguration(player.Level);
        ArrangeConfirmedSession(player, configuration);

        Assert.IsTrue(_service.SetUpDungeon());

        VerifyGenerationAttempt(player, configuration);
        VerifyNoExistingPlayerPersistence();
        AssertAvailableSession();
    }

    [TestMethod]
    [DataRow(DungeonSize.Small, DungeonBalance.Balanced, false)]
    [DataRow(DungeonSize.Small, DungeonBalance.Overrun, false)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Balanced, false)]
    [DataRow(DungeonSize.Medium, DungeonBalance.Overrun, false)]
    [DataRow(DungeonSize.Large, DungeonBalance.Balanced, false)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun, false)]
    [DataRow(DungeonSize.Large, DungeonBalance.Overrun, true)]
    public void SetUpDungeon_ConfirmedConfiguration_ForwardsAllValuesToFactory(
        DungeonSize size, DungeonBalance balance, bool familyTheme)
    {
        var player = NewPlayer(12);
        var configuration = new DungeonConfiguration(player.Level,
            familyTheme ? null : MythosType.Sunborn,
            familyTheme ? CreatureFamily.Beast : null, size, balance);
        ArrangeConfirmedSession(player, configuration);

        Assert.IsTrue(_service.SetUpDungeon());

        VerifyGenerationAttempt(player, configuration);
        VerifyNoExistingPlayerPersistence();
        AssertAvailableSession();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUpDungeon_ConfirmationDeclined_DoesNotCreateScalingProfileOrDungeon(bool familyTheme)
    {
        var player = NewPlayer();
        var configuration = new DungeonConfiguration(player.Level,
            familyTheme ? null : MythosType.Olympian,
            familyTheme ? CreatureFamily.Beast : null, DungeonSize.Medium, DungeonBalance.Overrun);
        ArrangeExistingPlayer(player);
        ArrangeConfiguration(player, configuration, confirm: false);

        Assert.IsFalse(_service.SetUpDungeon());

        VerifyConfiguration(player, configuration);
        VerifyNoGeneration();
        AssertUnavailableSession();
    }

    [TestMethod]
    public void SetUpDungeon_ConfirmedConfiguration_ConfirmsBeforeCreatingProfileAndDungeon()
    {
        var player = NewPlayer();
        var configuration = StandardConfiguration(player.Level);
        ArrangeExistingPlayer(player);

        var sequence = new MockSequence();
        _configuration.InSequence(sequence).Setup(c => c.EstablishDungeonConfiguration(player)).Returns(configuration);
        _configuration.InSequence(sequence).Setup(c => c.ConfirmDungeonConfiguration(configuration)).Returns(true);
        _scaling.InSequence(sequence).Setup(s => s.CreateProfile(player)).Returns(_profile);
        _factory.InSequence(sequence).Setup(f => f.CreateDungeon(configuration.Level, configuration.Size,
            configuration.Balance, _profile, player.Archetype.ArchetypeType, configuration.Mythos, configuration.Family))
            .Returns(() => NewDungeon(configuration));

        Assert.IsTrue(_service.SetUpDungeon());

        VerifyGenerationAttempt(player, configuration);
        VerifyNoExistingPlayerPersistence();
        AssertAvailableSession();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUpDungeon_MonsterGenerationFails_DisplaysFeedbackAndReturnsFalse(bool failScaling)
    {
        var player = NewPlayer();
        var configuration = StandardConfiguration(player.Level);
        ArrangeConfirmedSession(player, configuration);

        var error = new MonsterGenerationException("Missing eligible boss template.");
        if (failScaling)
            _scaling.Setup(s => s.CreateProfile(player)).Throws(error);
        else
            SetupFactoryFailure(configuration, player.Archetype.ArchetypeType, error);

        Assert.IsFalse(_service.SetUpDungeon());

        VerifyConfiguration(player, configuration);
        _scaling.Verify(s => s.CreateProfile(player), Times.Once);
        if (failScaling)
            _factory.VerifyNoOtherCalls();
        else
            VerifyFactory(configuration, player.Archetype.ArchetypeType);
        _output.Verify(o => o.WriteLine(GenerationFailureMessage, ConsoleColor.Yellow), Times.Once);
        AssertUnavailableSession();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUpDungeon_UnexpectedGenerationOrScalingFailure_PropagatesOriginalException(bool failScaling)
    {
        var player = NewPlayer();
        var configuration = StandardConfiguration(player.Level);
        ArrangeConfirmedSession(player, configuration);

        var expected = new InvalidOperationException("Unexpected generation or scaling failure.");
        if (failScaling)
            _scaling.Setup(s => s.CreateProfile(player)).Throws(expected);
        else
            SetupFactoryFailure(configuration, player.Archetype.ArchetypeType, expected);

        Assert.AreSame(expected, Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpDungeon()));

        VerifyConfiguration(player, configuration);
        _scaling.Verify(s => s.CreateProfile(player), Times.Once);
        if (failScaling)
            _factory.VerifyNoOtherCalls();
        else
            VerifyFactory(configuration, player.Archetype.ArchetypeType);
        _output.Verify(o => o.WriteLine(GenerationFailureMessage, ConsoleColor.Yellow), Times.Never);
        AssertUnavailableSession();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUpDungeon_ConfigurationFailure_PropagatesWithoutGeneratingDungeon(bool failConfirmation)
    {
        var player = NewPlayer();
        var configuration = StandardConfiguration(player.Level);
        ArrangeExistingPlayer(player);
        var expected = new InvalidOperationException("Configuration failed.");

        if (failConfirmation)
        {
            _configuration.Setup(c => c.EstablishDungeonConfiguration(player)).Returns(configuration);
            _configuration.Setup(c => c.ConfirmDungeonConfiguration(configuration)).Throws(expected);
        }
        else
            _configuration.Setup(c => c.EstablishDungeonConfiguration(player)).Throws(expected);

        Assert.AreSame(expected, Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpDungeon()));

        _configuration.Verify(c => c.EstablishDungeonConfiguration(player), Times.Once);
        _configuration.Verify(c => c.ConfirmDungeonConfiguration(It.IsAny<DungeonConfiguration>()),
            failConfirmation ? Times.Once() : Times.Never());
        _configuration.VerifyNoOtherCalls();
        VerifyNoGeneration();
        AssertUnavailableSession();
    }

    #endregion

    #region Session isolation and recovery

    [TestMethod]
    public void EnterDungeon_BeforeSetup_ThrowsWithoutDisplayingEntryMessage()
    {
        AssertUnavailableSession();
        VerifyNoConfigurationOrGeneration();
        _input.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void SetUpDungeon_SuccessfulSetupThenPlayerInitializationCancelled_ClearsPreviousSession()
    {
        var player = NewPlayer();
        var configuration = StandardConfiguration(player.Level);
        InitializeSession(player, configuration);
        AssertAvailableSession();

        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(0);

        Assert.IsFalse(_service.SetUpDungeon());

        AssertUnavailableSession();
        VerifyGenerationAttempt(player, configuration);
    }

    [TestMethod]
    public void SetUpDungeon_SuccessfulSetupThenConfigurationCancelled_ClearsPreviousSession()
    {
        var player = NewPlayer();
        var configuration = StandardConfiguration(player.Level);
        InitializeSession(player, configuration);
        AssertAvailableSession();

        _configuration.Setup(c => c.EstablishDungeonConfiguration(player)).Returns((DungeonConfiguration?)null);

        Assert.IsFalse(_service.SetUpDungeon());

        AssertUnavailableSession();
        _configuration.Verify(c => c.EstablishDungeonConfiguration(player), Times.Exactly(2));
        _configuration.Verify(c => c.ConfirmDungeonConfiguration(configuration), Times.Once);
        _scaling.Verify(s => s.CreateProfile(player), Times.Once);
        VerifyFactory(configuration, player.Archetype.ArchetypeType);
    }

    [TestMethod]
    public void SetUpDungeon_SuccessfulSetupThenConfirmationDeclined_ClearsPreviousSession()
    {
        var player = NewPlayer();
        var configuration = StandardConfiguration(player.Level);
        InitializeSession(player, configuration);
        AssertAvailableSession();

        _configuration.Setup(c => c.ConfirmDungeonConfiguration(configuration)).Returns(false);

        Assert.IsFalse(_service.SetUpDungeon());

        AssertUnavailableSession();
        VerifyConfiguration(player, configuration, 2);
        _scaling.Verify(s => s.CreateProfile(player), Times.Once);
        VerifyFactory(configuration, player.Archetype.ArchetypeType);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SetUpDungeon_SuccessfulSetupThenGenerationFails_ClearsPreviousSession(bool recoverable)
    {
        var player = NewPlayer();
        var configuration = StandardConfiguration(player.Level);
        InitializeSession(player, configuration);
        AssertAvailableSession();

        Exception error = recoverable
            ? new MonsterGenerationException("Monster generation failed.")
            : new InvalidOperationException("Unexpected generation failure.");
        SetupFactoryFailure(configuration, player.Archetype.ArchetypeType, error);

        if (recoverable)
            Assert.IsFalse(_service.SetUpDungeon());
        else
            Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpDungeon()));

        AssertUnavailableSession();
        VerifyConfiguration(player, configuration, 2);
        _scaling.Verify(s => s.CreateProfile(player), Times.Exactly(2));
        VerifyFactory(configuration, player.Archetype.ArchetypeType, 2);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SetUpDungeon_SuccessfulSetupThenConfigurationThrows_ClearsPreviousSession(bool failConfirmation)
    {
        var player = NewPlayer();
        var configuration = StandardConfiguration(player.Level);
        InitializeSession(player, configuration);
        AssertAvailableSession();

        var error = new InvalidOperationException("Configuration failed.");
        if (failConfirmation)
            _configuration.Setup(c => c.ConfirmDungeonConfiguration(configuration)).Throws(error);
        else
            _configuration.Setup(c => c.EstablishDungeonConfiguration(player)).Throws(error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.SetUpDungeon()));

        AssertUnavailableSession();
        _scaling.Verify(s => s.CreateProfile(player), Times.Once);
        VerifyFactory(configuration, player.Archetype.ArchetypeType);
    }

    [TestMethod]
    public void SetUpDungeon_GenerationFailsThenRetried_CanCreateNewSession()
    {
        var player = NewPlayer();
        var configuration = StandardConfiguration(player.Level);
        ArrangeConfirmedSession(player, configuration);
        _factory.SetupSequence(f => f.CreateDungeon(configuration.Level, configuration.Size, configuration.Balance,
            _profile, player.Archetype.ArchetypeType, configuration.Mythos, configuration.Family))
            .Throws(new MonsterGenerationException("Templates unavailable."))
            .Returns(NewDungeon(configuration));

        Assert.IsFalse(_service.SetUpDungeon());
        AssertUnavailableSession();

        Assert.IsTrue(_service.SetUpDungeon());

        VerifyConfiguration(player, configuration, 2);
        _scaling.Verify(s => s.CreateProfile(player), Times.Exactly(2));
        VerifyFactory(configuration, player.Archetype.ArchetypeType, 2);
        AssertAvailableSession();
    }

    [TestMethod]
    public void SetUpDungeon_CompletedSetupThenDifferentPlayerAndTheme_UsesNewConfiguration()
    {
        var first = NewPlayer();
        var firstConfiguration = StandardConfiguration(first.Level);
        InitializeSession(first, firstConfiguration);
        AssertAvailableSession();

        var second = NewPlayer(12, 22, ArchetypeType.Magical);
        var secondConfiguration = new DungeonConfiguration(second.Level, null, CreatureFamily.Beast,
            DungeonSize.Large, DungeonBalance.Overrun);
        ArrangeConfirmedSession(second, secondConfiguration);

        Assert.IsTrue(_service.SetUpDungeon());

        _configuration.Verify(c => c.EstablishDungeonConfiguration(first), Times.Once);
        _configuration.Verify(c => c.ConfirmDungeonConfiguration(firstConfiguration), Times.Once);
        _configuration.Verify(c => c.EstablishDungeonConfiguration(second), Times.Once);
        _configuration.Verify(c => c.ConfirmDungeonConfiguration(secondConfiguration), Times.Once);
        _configuration.VerifyNoOtherCalls();
        _scaling.Verify(s => s.CreateProfile(first), Times.Once);
        _scaling.Verify(s => s.CreateProfile(second), Times.Once);
        VerifyFactory(firstConfiguration, first.Archetype.ArchetypeType);
        VerifyFactory(secondConfiguration, second.Archetype.ArchetypeType);
        _factory.VerifyNoOtherCalls();
        AssertAvailableSession();
    }

    [TestMethod]
    public void SetUpDungeon_SameConfigurationDifferentPlayer_UsesCurrentArchetypeForEachGeneration()
    {
        var first = NewPlayer(archetypeType: ArchetypeType.Martial);
        var second = NewPlayer(id: 22, archetypeType: ArchetypeType.Hybrid);
        var configuration = StandardConfiguration(MinimumLevel);

        InitializeSession(first, configuration);
        AssertAvailableSession();

        ArrangeConfirmedSession(second, configuration);

        Assert.IsTrue(_service.SetUpDungeon());

        _configuration.Verify(c => c.EstablishDungeonConfiguration(first), Times.Once);
        _configuration.Verify(c => c.EstablishDungeonConfiguration(second), Times.Once);
        _configuration.Verify(c => c.ConfirmDungeonConfiguration(configuration), Times.Exactly(2));
        _configuration.VerifyNoOtherCalls();

        _scaling.Verify(s => s.CreateProfile(first), Times.Once);
        _scaling.Verify(s => s.CreateProfile(second), Times.Once);
        _scaling.VerifyNoOtherCalls();

        VerifyFactory(configuration, ArchetypeType.Martial);
        VerifyFactory(configuration, ArchetypeType.Hybrid);
        _factory.VerifyNoOtherCalls();

        VerifyNoExistingPlayerPersistence();
        AssertAvailableSession();
    }

    #endregion

    #region Helpers

    private static Archetype NewArchetype(ArchetypeType archetypeType = ArchetypeType.Martial)
    {
        var definition = CreateArchetype($"Dungeon {archetypeType}", archetypeType, 30);
        definition.Id = 7;
        definition.IsCore = true;
        return definition;
    }

    private static Player NewPlayer(int level = MinimumLevel, int id = 21, ArchetypeType archetypeType = ArchetypeType.Martial)
    {
        var definition = NewArchetype(archetypeType);
        var player = new Player
        {
            Id = id,
            Name = $"Dungeon Hero {id}",
            ArchetypeId = definition.Id,
            Archetype = definition.CreateRuntimeArchetype(1)
        };
        player.Initialize();
        while (player.Level < level)
            player.LevelUp();
        player.Inventory.Id = id + 100;
        return player;
    }

    private static DungeonConfiguration StandardConfiguration(int level)
        => new(level, MythosType.Olympian, null, DungeonSize.Small, DungeonBalance.Balanced);

    private static Dungeon NewDungeon(DungeonConfiguration configuration)
    {
        var dungeon = new Dungeon(Mock.Of<IRandomProvider>());

        dungeon.SetParameters(configuration.Level, configuration.Size, configuration.Balance,
            configuration.Mythos, configuration.Family);

        dungeon.Rooms = [
            CreateRoom("Entrance"),
            .. Enumerable.Range(1, (int)configuration.Size)
                .Select(i => CreateRoom($"Room {i}"))
        ];

        var monster = MonsterDefinitionRules.Create(ThreatLevel.Low);
        var boss = MonsterDefinitionRules.Create(ThreatLevel.Boss);

        monster.CurrentHealth = 50;
        boss.CurrentHealth = 100;

        monster.Room = dungeon.Rooms[1];
        boss.Room = dungeon.Rooms[^1];

        monster.Room.Monsters.Add(monster);
        boss.Room.Monsters.Add(boss);

        dungeon.Monsters = [monster, boss];
        dungeon.Merchant = new Merchant(Mock.Of<IItemFactory>());

        return dungeon;
    }

    private void ChoosePlayer(Player? player)
    {
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(2);
        _input.Setup(i => i.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Player, ConsoleColor>?>())).Returns(player);
    }

    private void ArrangeExistingPlayer(Player player)
    {
        _players.Setup(d => d.GetAllPlayers()).Returns([player]);
        _players.Setup(d => d.GetPlayerByIdNoTracking(player.Id)).Returns(player);
        ChoosePlayer(player);
    }

    private void ArrangeConfiguration(Player player, DungeonConfiguration configuration, bool confirm = true)
    {
        _configuration.Setup(c => c.EstablishDungeonConfiguration(player)).Returns(configuration);
        _configuration.Setup(c => c.ConfirmDungeonConfiguration(configuration)).Returns(confirm);
    }

    private void SetupFactory(DungeonConfiguration configuration, ArchetypeType archetypeType)
        => _factory.Setup(f => f.CreateDungeon(configuration.Level, configuration.Size, configuration.Balance,
            _profile, archetypeType, configuration.Mythos, configuration.Family)).Returns(() => NewDungeon(configuration));

    private void SetupFactoryFailure(DungeonConfiguration configuration, ArchetypeType archetypeType, Exception error)
        => _factory.Setup(f => f.CreateDungeon(configuration.Level, configuration.Size, configuration.Balance,
            _profile, archetypeType, configuration.Mythos, configuration.Family)).Throws(error);

    private void ArrangeConfirmedSession(Player player, DungeonConfiguration configuration)
    {
        ArrangeExistingPlayer(player);
        ArrangeConfiguration(player, configuration);
        _scaling.Setup(s => s.CreateProfile(player)).Returns(_profile);
        SetupFactory(configuration, player.Archetype.ArchetypeType);
    }

    private void InitializeSession(Player player, DungeonConfiguration configuration)
    {
        ArrangeConfirmedSession(player, configuration);
        Assert.IsTrue(_service.SetUpDungeon());
    }

    private void VerifyConfiguration(Player player, DungeonConfiguration configuration, int count = 1)
    {
        _configuration.Verify(c => c.EstablishDungeonConfiguration(player), Times.Exactly(count));
        _configuration.Verify(c => c.ConfirmDungeonConfiguration(configuration), Times.Exactly(count));
        _configuration.VerifyNoOtherCalls();
    }

    private void VerifyFactory(DungeonConfiguration configuration, ArchetypeType archetypeType, int count = 1)
        => _factory.Verify(f => f.CreateDungeon(configuration.Level, configuration.Size, configuration.Balance,
            _profile, archetypeType, configuration.Mythos, configuration.Family), Times.Exactly(count));

    private void VerifyGenerationAttempt(Player player, DungeonConfiguration configuration)
    {
        VerifyConfiguration(player, configuration);
        _scaling.Verify(s => s.CreateProfile(player), Times.Once);
        VerifyFactory(configuration, player.Archetype.ArchetypeType);
        _scaling.VerifyNoOtherCalls();
        _factory.VerifyNoOtherCalls();
    }

    private void VerifyNoGeneration()
    {
        _scaling.VerifyNoOtherCalls();
        _factory.VerifyNoOtherCalls();
    }

    private void VerifyNoConfigurationOrGeneration()
    {
        _configuration.VerifyNoOtherCalls();
        VerifyNoGeneration();
    }

    private void VerifyNoExistingPlayerPersistence()
    {
        _players.Verify(d => d.AddPlayer(It.IsAny<Player>()), Times.Never);
        _players.Verify(d => d.SavePlayerState(It.IsAny<Player>()), Times.Never);
        _players.Verify(d => d.UpdatePlayer(It.IsAny<Player>()), Times.Never);
    }

    private int EntryMessageCount() => _output.Invocations.Count(i =>
        i.Method.Name == nameof(IOutputManager.WriteLine) &&
        i.Arguments.Count > 0 &&
        i.Arguments[0] is string message &&
        IsEntryMessage(message));

    private int DisplayCount() => _output.Invocations.Count(i => i.Method.Name == nameof(IOutputManager.Display));

    private void AssertAvailableSession()
    {
        // Preserve the two-option character initialization menu.
        _input.Setup(i => i.ReadMenuChoice(It.Is<int>(count => count > 2), true))
            .Returns(0);

        var entryCount = EntryMessageCount();
        var displayCount = DisplayCount();

        _service.EnterDungeon();

        Assert.AreEqual(entryCount + 1, EntryMessageCount());

        _output.Verify(o => o.WriteLine(
            It.Is<string>(message => IsEntryMessage(message)),
            ConsoleColor.Green), Times.Exactly(entryCount + 1));

        Assert.IsTrue(DisplayCount() > displayCount,
            "Entering the dungeon should display console output.");
    }

    private void AssertUnavailableSession()
    {
        var entryCount = EntryMessageCount();
        var displayCount = DisplayCount();
        var exception = Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon());
        Assert.AreEqual("A dungeon session must be initialized before entering the dungeon.", exception.Message);
        Assert.AreEqual(entryCount, EntryMessageCount());
        Assert.AreEqual(displayCount, DisplayCount());
    }

    #endregion

    private static bool IsEntryMessage(string message)
    {
        return message.StartsWith(EnteredMessagePrefix, StringComparison.Ordinal)
               && message.EndsWith(" dungeon!", StringComparison.Ordinal);
    }
}