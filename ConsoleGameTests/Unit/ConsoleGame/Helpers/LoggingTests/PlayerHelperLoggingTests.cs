using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;
using static Microsoft.Extensions.Logging.LogLevel;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.LoggingTests;

[TestClass]
public class PlayerHelperLoggingTests
{
    private readonly Mock<IInputManager> _input = new();
    private readonly Mock<IOutputManager> _output = new();
    private readonly Mock<IPlayerDao> _players = new();
    private readonly Mock<IArchetypeDao> _archetypes = new();
    private readonly Mock<ILogger<PlayerHelper>> _logger = new();
    private PlayerHelper _helper = null!;

    private const string Request = "Player initialization requested. Campaign mode: {IsCampaign}";
    private const string CreationStart = "Starting creation of a new campaign character.";
    private const string NameEntered = "Entered name {PlayerName} for new campaign character.";
    private const string ArchetypeCount = "Retrieved archetypes for character creation. Available archetypes: {ArchetypeCount}";
    private const string ArchetypeCancelled = "Archetype selection cancelled during creation of character {PlayerName}.";
    private const string ArchetypeSelected = "Selected archetype {ArchetypeName} for new character {PlayerName}. Archetype ID: {ArchetypeId}, Archetype type: {ArchetypeType}";
    private const string RuntimeArchetype = "Created runtime archetype for player {PlayerName}. Archetype ID: {ArchetypeId}, Runtime skills: {SkillCount}";
    private const string NewInitialized = "Initialized new player {PlayerName}. Level: {PlayerLevel}, Maximum health: {MaxHealth}, Current health: {CurrentHealth}, Maximum resource: {MaxResource}, Current resource: {CurrentResource}";
    private const string Persisting = "Persisting new campaign player {PlayerName}. Archetype ID: {ArchetypeId}";
    private const string PersistenceError = "Persistence validation failed for new campaign player {PlayerName}. Player ID: {PlayerId}, Inventory ID: {InventoryId}";
    private const string Created = "Created campaign player {PlayerName}. Player ID: {PlayerId}, Inventory ID: {InventoryId}, Archetype ID: {ArchetypeId}, Level: {PlayerLevel}";
    private const string CharacterNamePrompt = "\nWhat is the name of your character?";
    private const string NoArchetypes = "Character creation unavailable because no archetypes exist.";
    private const string NameCancelled = "Character name entry cancelled during campaign character creation.";
    private const string Characters = "Retrieved available characters for player selection. Available characters: {CharacterCount}";
    private const string NoCharacters = "No existing characters are available for selection.";
    private const string CharacterCancelled = "Existing character selection cancelled or unavailable.";
    private const string Selected = "Selected existing character {PlayerName}. Player ID: {PlayerId}, Level: {PlayerLevel}";
    private const string NotFound = "Unable to load selected character {PlayerName}. Player ID: {PlayerId}";
    private const string Independent = "Loaded independent player state for {PlayerName}. Player ID: {PlayerId}, Archetype ID: {ArchetypeId}, Level: {PlayerLevel}";
    private const string Loaded = "Loaded existing character {PlayerName}. Player ID: {PlayerId}, Level: {PlayerLevel}, Current health: {CurrentHealth}, Current resource: {CurrentResource}";
    private const string RuntimeStart = "Initializing runtime state for player {PlayerName}. Player ID: {PlayerId}, Level: {PlayerLevel}, Skills: {SkillCount}";
    private const string RuntimeSkill = "Initialized runtime skill {SkillName} for player {PlayerName}. Player level: {PlayerLevel}, Required level: {RequiredLevel}";
    private const string Health = "Restored runtime health for player {PlayerName}. Health before: {HealthBefore}, Health after: {HealthAfter}, Maximum health: {MaxHealth}";
    private const string Resource = "Restored runtime resources for player {PlayerName}. Resource before: {ResourceBefore}, Resource after: {ResourceAfter}, Maximum resource: {MaxResource}";
    private const string RuntimeComplete = "Completed runtime initialization for player {PlayerName}. Player ID: {PlayerId}, Initialized skills: {SkillCount}";
    private const string SaveStart = "Saving player state for {PlayerName}. Player ID: {PlayerId}, Level: {PlayerLevel}, Gold: {CurrentGold}, Inventory items: {ItemCount}";
    private const string Saved = "Successfully saved player state for {PlayerName}. Player ID: {PlayerId}";

    [TestInitialize]
    public void Setup()
    {
        _helper = new PlayerHelper(_input.Object, _output.Object, _players.Object, _archetypes.Object, _logger.Object);

        _input.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null)).Returns("Hero");

        _archetypes.Setup(x => x.GetAllArchetypes()).Returns([]);
        _players.Setup(x => x.GetAllPlayers()).Returns([]);

        _input.Setup(x => x.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Archetype, ConsoleColor>?>())).Returns((Archetype?)null);

        _input.Setup(x => x.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Player, ConsoleColor>?>())).Returns((Player?)null);
    }

    private sealed record LogEntry(LogLevel Level, Dictionary<string, object?> Properties)
    {
        public string Template => (string)Properties["{OriginalFormat}"]!;
    }

    private List<LogEntry> Logs() => _logger.Invocations
        .Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i => new LogEntry((LogLevel)i.Arguments[0], ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value)))
        .ToList();

    private void Check(string template, LogLevel level, params (string Key, object? Value)[] properties)
    {
        var matches = Logs().Where(l => string.Equals(l.Template, template, StringComparison.Ordinal)).ToList();
        Assert.AreEqual(1, matches.Count, template);
        var log = matches[0];
        Assert.AreEqual(level, log.Level, template);
        foreach (var (key, value) in properties)
        {
            Assert.IsTrue(log.Properties.ContainsKey(key), key);
            Assert.AreEqual(value, log.Properties[key], key);
        }
    }

    private void Absent(string template) => Assert.IsFalse(Logs().Any(l => string.Equals(l.Template, template, StringComparison.Ordinal)), template);

    private void Order(params string[] templates)
    {
        var logs = Logs();
        Assert.AreEqual(templates.Length, logs.Count);
        for (var i = 0; i < templates.Length; i++)
            Assert.IsTrue(string.Equals(logs[i].Template, templates[i], StringComparison.Ordinal), logs[i].Template);
    }

    private static Archetype NewArchetype(int skillCount = 2)
    {
        var archetype = CreateArchetype("Warrior", ArchetypeType.Martial, 20);
        archetype.Id = 3;
        for (var i = 0; i < skillCount; i++)
        {
            var skill = CreateSkill($"Strike {i + 1}", TestSkillType.Martial);
            skill.Id = i + 1;
            archetype.Skills.Add(skill);
        }
        return archetype;
    }

    private Archetype ArrangeCreation(int playerId = 11, int inventoryId = 22, int skillCount = 2)
    {
        var archetype = NewArchetype(skillCount);
        _archetypes.Setup(x => x.GetAllArchetypes()).Returns([archetype]);
        _input.Setup(x => x.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(), It.IsAny<string>(), It.IsAny<Func<Archetype, ConsoleColor>?>())).Returns(archetype);
        _players.Setup(x => x.AddPlayer(It.IsAny<Player>())).Callback<Player>(p => { p.Id = playerId; p.Inventory.Id = inventoryId; });
        return archetype;
    }

    private static Player NewPlayer(int skillCount = 2)
    {
        var player = new Player { Name = "Hero", Archetype = NewArchetype(skillCount), ArchetypeId = 3 };
        player.Initialize();
        player.Id = 11;
        player.Inventory.Id = 22;
        player.Inventory.Gold = 75m;
        player.Level = 4;
        player.CurrentHealth = 3;
        player.Archetype.UseResource(7);
        foreach (var skill in player.Archetype.Skills)
            skill.ElapsedTime = 0;
        return player;
    }

    private Player ArrangeLoading(int skillCount = 2)
    {
        var selection = NewPlayer(0);
        var loaded = NewPlayer(skillCount);
        _players.Setup(x => x.GetAllPlayers()).Returns([selection]);
        _input.Setup(x => x.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(), It.IsAny<string>(), It.IsAny<Func<Player, ConsoleColor>?>())).Returns(selection);
        _players.Setup(x => x.GetPlayerByIdNoTracking(selection.Id)).Returns(loaded);
        return loaded;
    }

    private IPlayer Create() => _helper.InitializePlayer(true) ?? throw new AssertFailedException("Expected created player.");
    private IPlayer Load() => _helper.InitializePlayer(false) ?? throw new AssertFailedException("Expected loaded player.");

    [TestMethod]
    public void Constructor_NullInputManager_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new PlayerHelper(null!, _output.Object, _players.Object, _archetypes.Object, _logger.Object));
        Assert.AreEqual("inputManager", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new PlayerHelper(_input.Object, null!, _players.Object, _archetypes.Object, _logger.Object));
        Assert.AreEqual("outputManager", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullPlayerDao_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new PlayerHelper(_input.Object, _output.Object, null!, _archetypes.Object, _logger.Object));
        Assert.AreEqual("playerDao", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullArchetypeDao_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new PlayerHelper(_input.Object, _output.Object, _players.Object, null!, _logger.Object));
        Assert.AreEqual("archetypeDao", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new PlayerHelper(_input.Object, _output.Object, _players.Object, _archetypes.Object, null!));
        Assert.AreEqual("logger", ex.ParamName);
    }

    [TestMethod]
    public void SavePlayer_NullPlayer_DoesNotLogSave()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _helper.SavePlayer(null!));
        Assert.AreEqual(0, Logs().Count);
        _players.Verify(x => x.SavePlayerState(It.IsAny<Player>()), Times.Never);
    }

    [TestMethod]
    public void InitializePlayer_CampaignMode_LogsInitializationRequest()
    {
        Assert.IsNull(_helper.InitializePlayer(true));
        Check(Request, Debug, ("IsCampaign", true));
    }

    [TestMethod]
    public void InitializePlayer_NonCampaignMode_LogsInitializationRequest()
    {
        Assert.IsNull(_helper.InitializePlayer(false));
        Check(Request, Debug, ("IsCampaign", false));
    }

    [TestMethod]
    public void InitializePlayer_CreateCharacter_LogsCreationStart()
    {
        Assert.IsNull(_helper.InitializePlayer(true));
        Check(CreationStart, Debug);
    }

    [TestMethod]
    public void InitializePlayer_CharacterNameEntered_LogsName()
    {
        _archetypes.Setup(x => x.GetAllArchetypes()).Returns([NewArchetype()]);

        Assert.IsNull(_helper.InitializePlayer(true));

        Check(NameEntered, Trace, ("PlayerName", "Hero"));
    }

    [TestMethod]
    public void InitializePlayer_AvailableArchetypes_LogsArchetypeCount()
    {
        ArrangeCreation();
        Create();
        Check(ArchetypeCount, Trace, ("ArchetypeCount", 1));
    }

    [TestMethod]
    public void InitializePlayer_EmptyArchetypes_LogsZeroArchetypes()
    {
        Assert.IsNull(_helper.InitializePlayer(true));

        Check(ArchetypeCount, Trace, ("ArchetypeCount", 0));
        Check(NoArchetypes, Warning);

        Absent(NameEntered);
        Absent(NameCancelled);
        Absent(ArchetypeCancelled);
        Absent(ArchetypeSelected);
        Absent(Persisting);
        Absent(Created);

        Order(Request, CreationStart, ArchetypeCount, NoArchetypes);

        _input.VerifyNoOtherCalls();
        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_ArchetypeSelectionCancelled_LogsCancellation()
    {
        ArrangeCreation();
        _input.Setup(x => x.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(), It.IsAny<string>(), It.IsAny<Func<Archetype, ConsoleColor>?>())).Returns((Archetype?)null);
        Assert.IsNull(_helper.InitializePlayer(true));
        Check(ArchetypeCancelled, Debug, ("PlayerName", "Hero"));
        _players.Verify(x => x.AddPlayer(It.IsAny<Player>()), Times.Never);
    }

    [TestMethod]
    public void InitializePlayer_ArchetypeSelected_LogsArchetypeDetails()
    {
        var archetype = ArrangeCreation();
        Create();
        Check(ArchetypeSelected, Debug, ("ArchetypeName", archetype.Name), ("PlayerName", "Hero"), ("ArchetypeId", 3), ("ArchetypeType", ArchetypeType.Martial));
    }

    [TestMethod]
    public void InitializePlayer_RuntimeArchetypeCreated_LogsSkillCount()
    {
        var archetype = ArrangeCreation();
        var player = Create();
        Assert.AreNotSame(archetype, player.Archetype);
        Assert.AreEqual(2, player.Archetype.Skills.Count);
        Check(RuntimeArchetype, Trace, ("PlayerName", "Hero"), ("ArchetypeId", 3), ("SkillCount", 2));
    }

    [TestMethod]
    public void InitializePlayer_NewPlayerInitialized_LogsInitialState()
    {
        ArrangeCreation();
        var player = Create();
        Assert.AreEqual(1, player.Level);
        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Check(NewInitialized, Debug, ("PlayerName", "Hero"), ("PlayerLevel", 1), ("MaxHealth", player.MaxHealth), ("CurrentHealth", player.MaxHealth), ("MaxResource", player.Archetype.MaxResource), ("CurrentResource", player.Archetype.MaxResource));
    }

    [TestMethod]
    public void InitializePlayer_PersistingNewPlayer_LogsPersistenceRequest()
    {
        ArrangeCreation();
        _players.Setup(x => x.AddPlayer(It.IsAny<Player>())).Callback<Player>(p => { Check(Persisting, Trace, ("PlayerName", "Hero"), ("ArchetypeId", 3)); Absent(Created); p.Id = 11; p.Inventory.Id = 22; });
        Create();
        _players.Verify(x => x.AddPlayer(It.IsAny<Player>()), Times.Once);
    }

    [TestMethod]
    public void InitializePlayer_PersistenceSuccess_LogsCharacterCreation()
    {
        ArrangeCreation();
        var player = Create();
        Assert.AreEqual(11, player.Id);
        Assert.AreEqual(22, player.Inventory.Id);
        Check(Created, Information, ("PlayerName", "Hero"), ("PlayerId", 11), ("InventoryId", 22), ("ArchetypeId", 3), ("PlayerLevel", 1));
    }

    [TestMethod]
    public void InitializePlayer_InvalidPlayerId_LogsPersistenceError()
    {
        ArrangeCreation(playerId: 0);
        Assert.ThrowsException<InvalidOperationException>(() => _helper.InitializePlayer(true));
        Check(PersistenceError, Error, ("PlayerName", "Hero"), ("PlayerId", 0), ("InventoryId", 22));
        Absent(Created);
    }

    [TestMethod]
    public void InitializePlayer_InvalidInventoryId_LogsPersistenceError()
    {
        ArrangeCreation(inventoryId: 0);
        Assert.ThrowsException<InvalidOperationException>(() => _helper.InitializePlayer(true));
        Check(PersistenceError, Error, ("PlayerName", "Hero"), ("PlayerId", 11), ("InventoryId", 0));
        Absent(Created);
    }

    [TestMethod]
    public void InitializePlayer_AddPlayerException_DoesNotLogCreationSuccess()
    {
        ArrangeCreation();
        var failure = new InvalidOperationException("Database unavailable");
        _players.Setup(x => x.AddPlayer(It.IsAny<Player>())).Throws(failure);
        Assert.AreSame(failure, Assert.ThrowsException<InvalidOperationException>(() => _helper.InitializePlayer(true)));
        Absent(Created);
        Absent(PersistenceError); // The DAO threw before ID validation.
        Order(Request, CreationStart, ArchetypeCount, NameEntered, ArchetypeSelected,
            RuntimeArchetype, NewInitialized, Persisting);
    }

    [TestMethod]
    public void InitializePlayer_AvailableCharacters_LogsCharacterCount()
    {
        ArrangeLoading();
        Load();
        Check(Characters, Trace, ("CharacterCount", 1));
    }

    [TestMethod]
    public void InitializePlayer_NoCharacters_LogsUnavailableCharacters()
    {
        Assert.IsNull(_helper.InitializePlayer(false));

        Check(Characters, Trace, ("CharacterCount", 0));
        Check(NoCharacters, Debug);

        Absent(CharacterCancelled);
        Absent(Selected);
        Absent(NotFound);
        Absent(RuntimeStart);
        Absent(Loaded);

        Order(Request, Characters, NoCharacters);

        _players.Verify(x => x.GetAllPlayers(), Times.Once);
        _players.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _archetypes.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_CharacterSelectionCancelled_LogsCancellation()
    {
        ArrangeLoading();
        _input.Setup(x => x.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(), It.IsAny<string>(), It.IsAny<Func<Player, ConsoleColor>?>())).Returns((Player?)null);
        Assert.IsNull(_helper.InitializePlayer(false));
        Check(CharacterCancelled, Debug);
        _players.Verify(x => x.GetPlayerByIdNoTracking(It.IsAny<int>()), Times.Never);
    }

    [TestMethod]
    public void InitializePlayer_CharacterSelected_LogsCharacterDetails()
    {
        ArrangeLoading();
        Load();
        Check(Selected, Debug, ("PlayerName", "Hero"), ("PlayerId", 11), ("PlayerLevel", 4));
    }

    [TestMethod]
    public void InitializePlayer_SelectedCharacterNotFound_LogsWarning()
    {
        ArrangeLoading();
        _players.Setup(x => x.GetPlayerByIdNoTracking(11)).Returns((Player?)null);
        Assert.IsNull(_helper.InitializePlayer(false));
        Check(NotFound, Warning, ("PlayerName", "Hero"), ("PlayerId", 11));
    }

    [TestMethod]
    public void InitializePlayer_CharacterLoaded_LogsIndependentPlayerState()
    {
        var expected = ArrangeLoading();
        Assert.AreSame(expected, Load());
        Check(Independent, Trace, ("PlayerName", "Hero"), ("PlayerId", 11), ("ArchetypeId", 3), ("PlayerLevel", 4));
    }

    [TestMethod]
    public void InitializePlayer_LoadSuccess_LogsCharacterLoaded()
    {
        ArrangeLoading();
        var player = Load();
        Check(Loaded, Information, ("PlayerName", "Hero"), ("PlayerId", 11), ("PlayerLevel", 4), ("CurrentHealth", player.MaxHealth), ("CurrentResource", player.Archetype.MaxResource));
    }

    [TestMethod]
    public void InitializePlayer_LoadException_DoesNotLogLoadSuccess()
    {
        ArrangeLoading();
        var failure = new InvalidOperationException("Load failed");
        _players.Setup(x => x.GetPlayerByIdNoTracking(11)).Throws(failure);
        Assert.AreSame(failure, Assert.ThrowsException<InvalidOperationException>(() => _helper.InitializePlayer(false)));
        Absent(Loaded);
        Absent(NotFound); // A thrown exception is not a missing record.
        Order(Request, Characters, Selected);
    }

    [TestMethod]
    public void InitializePlayer_RuntimeInitialization_LogsInitializationStart()
    {
        ArrangeLoading();
        Load();
        Check(RuntimeStart, Trace, ("PlayerName", "Hero"), ("PlayerId", 11), ("PlayerLevel", 4), ("SkillCount", 2));
    }

    [TestMethod]
    public void InitializePlayer_RuntimeSkillsInitialized_LogsEachSkill()
    {
        var player = ArrangeLoading();
        Load();
        var logs = Logs().Where(l => string.Equals(l.Template, RuntimeSkill, StringComparison.Ordinal)).ToList();
        Assert.AreEqual(2, logs.Count);
        foreach (var skill in player.Archetype.Skills)
        {
            var log = logs.Single(l => Equals(l.Properties["SkillName"], skill.Name));
            Assert.AreEqual(Trace, log.Level);
            Assert.AreEqual("Hero", log.Properties["PlayerName"]);
            Assert.AreEqual(4, log.Properties["PlayerLevel"]);
            Assert.AreEqual(skill.RequiredLevel, log.Properties["RequiredLevel"]);
            Assert.IsFalse(skill.IsOnCooldown);
        }
    }

    [TestMethod]
    public void InitializePlayer_NoRuntimeSkills_LogsZeroSkillCount()
    {
        ArrangeLoading(0);
        Load();
        Check(RuntimeStart, Trace, ("SkillCount", 0));
        Check(RuntimeComplete, Debug, ("SkillCount", 0));
        Absent(RuntimeSkill);
    }

    [TestMethod]
    public void InitializePlayer_RuntimeHealthRestored_LogsHealthChanges()
    {
        var player = ArrangeLoading();
        var before = player.CurrentHealth;
        Load();
        Assert.AreEqual(player.MaxHealth, player.CurrentHealth);
        Check(Health, Trace, ("PlayerName", "Hero"), ("HealthBefore", before), ("HealthAfter", player.MaxHealth), ("MaxHealth", player.MaxHealth));
    }

    [TestMethod]
    public void InitializePlayer_RuntimeResourcesRestored_LogsResourceChanges()
    {
        var player = ArrangeLoading();
        var before = player.Archetype.CurrentResource;
        Load();
        Assert.AreEqual(player.Archetype.MaxResource, player.Archetype.CurrentResource);
        Check(Resource, Trace, ("PlayerName", "Hero"), ("ResourceBefore", before), ("ResourceAfter", player.Archetype.MaxResource), ("MaxResource", player.Archetype.MaxResource));
    }

    [TestMethod]
    public void InitializePlayer_RuntimeInitializationSuccess_LogsCompletion()
    {
        ArrangeLoading();
        Load();
        Check(RuntimeComplete, Debug, ("PlayerName", "Hero"), ("PlayerId", 11), ("SkillCount", 2));
    }

    [TestMethod]
    public void InitializePlayer_RuntimeInitializationFailure_DoesNotLogCompletion()
    {
        var player = ArrangeLoading();
        // Deliberately malformed persisted skill configuration.
        player.Archetype.Skills.First().Cooldown = -1;
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _helper.InitializePlayer(false));
        Check(RuntimeStart, Trace);
        Absent(RuntimeComplete);
        Absent(Loaded);
        Absent(Health);
        Absent(Resource);
        Absent(RuntimeSkill);
        Order(Request, Characters, Selected, Independent, RuntimeStart);
    }

    [TestMethod]
    public void SavePlayer_ValidPlayer_LogsSaveRequest()
    {
        var player = NewPlayer();
        _helper.SavePlayer(player);
        Check(SaveStart, Debug, ("PlayerName", "Hero"), ("PlayerId", 11), ("PlayerLevel", 4), ("CurrentGold", 75m), ("ItemCount", 0));
    }

    [TestMethod]
    public void SavePlayer_Success_LogsSaveCompletion()
    {
        var player = NewPlayer();
        _helper.SavePlayer(player);
        Check(Saved, Debug, ("PlayerName", "Hero"), ("PlayerId", 11));
        _players.Verify(x => x.SavePlayerState(player), Times.Once);
    }

    [TestMethod]
    public void SavePlayer_DaoException_DoesNotLogSaveCompletion()
    {
        var player = NewPlayer();
        _players.Setup(x => x.SavePlayerState(player)).Throws(new InvalidOperationException("Save failed"));
        Assert.ThrowsException<InvalidOperationException>(() => _helper.SavePlayer(player));
        Check(SaveStart, Debug);
        Absent(Saved);
    }

    [TestMethod]
    public void SavePlayer_DaoException_PropagatesOriginalException()
    {
        var player = NewPlayer();
        var failure = new InvalidOperationException("Save failed");
        _players.Setup(x => x.SavePlayerState(player)).Throws(failure);
        Assert.AreSame(failure, Assert.ThrowsException<InvalidOperationException>(() => _helper.SavePlayer(player)));
    }

    [TestMethod]
    public void SavePlayer_Success_LogsEventsInExecutionOrder()
    {
        var player = NewPlayer();
        _players.Setup(x => x.SavePlayerState(player)).Callback(() => { Check(SaveStart, Debug); Absent(Saved); });
        _helper.SavePlayer(player);
        Order(SaveStart, Saved);
    }

    [TestMethod]
    public void InitializePlayer_CreateCharacterSuccess_LogsEventsInExecutionOrder()
    {
        ArrangeCreation();
        Create();
        Order(Request, CreationStart, ArchetypeCount, NameEntered, ArchetypeSelected,
            RuntimeArchetype, NewInitialized, Persisting, Created);
    }

    [TestMethod]
    public void InitializePlayer_LoadCharacterSuccess_LogsEventsInExecutionOrder()
    {
        ArrangeLoading();
        Load();
        Order(Request, Characters, Selected, Independent, RuntimeStart, RuntimeSkill, RuntimeSkill, Health, Resource, RuntimeComplete, Loaded);
    }

    [TestMethod]
    public void InitializePlayer_ArchetypeSelectionCancelled_DoesNotLogCreationSuccess()
    {
        _archetypes.Setup(x => x.GetAllArchetypes()).Returns([NewArchetype()]);

        Assert.IsNull(_helper.InitializePlayer(true));

        Check(ArchetypeCancelled, Debug, ("PlayerName", "Hero"));

        Absent(NoArchetypes);
        Absent(NameCancelled);
        Absent(ArchetypeSelected);
        Absent(RuntimeArchetype);
        Absent(NewInitialized);
        Absent(Persisting);
        Absent(PersistenceError);
        Absent(Created);

        Order(Request, CreationStart, ArchetypeCount, NameEntered, ArchetypeCancelled);

        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_CharacterNotFound_DoesNotLogLoadSuccess()
    {
        ArrangeLoading();
        _players.Setup(x => x.GetPlayerByIdNoTracking(11)).Returns((Player?)null);
        Assert.IsNull(_helper.InitializePlayer(false));
        Absent(RuntimeStart);
        Absent(RuntimeComplete);
        Absent(Loaded);
    }

    [TestMethod]
    public void InitializePlayer_Campaign_InvalidHealthBase_DoesNotLogInitializationOrPersistence()
    {
        var definition = ArrangeCreation();
        definition.HealthBase = 1;

        Assert.ThrowsException<InvalidOperationException>(() => _helper.InitializePlayer(true));

        Check(RuntimeArchetype, Trace, ("PlayerName", "Hero"), ("ArchetypeId", 3), ("SkillCount", 2));
        Order(Request, CreationStart, ArchetypeCount, NameEntered, ArchetypeSelected, RuntimeArchetype);
        _players.Verify(x => x.AddPlayer(It.IsAny<Player>()), Times.Never);
    }

    [TestMethod]
    public void InitializePlayer_Campaign_ArchetypeDaoThrows_LogsOnlyPrecedingEvents()
    {
        var failure = new InvalidOperationException("Archetype query failed");

        _archetypes.Setup(x => x.GetAllArchetypes()).Throws(failure);

        Assert.AreSame(failure, Assert.ThrowsException<InvalidOperationException>(() => _helper.InitializePlayer(true)));

        Order(Request, CreationStart);

        Absent(ArchetypeCount);
        Absent(NameEntered);
        Absent(NoArchetypes);
        Absent(Created);

        _input.VerifyNoOtherCalls();
        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Adventure_PlayerListThrows_DoesNotLogSelectionOrLoad()
    {
        var failure = new InvalidOperationException("Player query failed");
        _players.Setup(x => x.GetAllPlayers()).Throws(failure);

        Assert.AreSame(failure, Assert.ThrowsException<InvalidOperationException>(() => _helper.InitializePlayer(false)));

        Check(Request, Debug, ("IsCampaign", false));
        Order(Request);
    }

    [TestMethod]
    public void InitializePlayer_Adventure_MixedSkills_LogsEachInitializationInOrder()
    {
        var player = ArrangeLoading(0);
        var basic = CreateSkill("Strike", TestSkillType.Martial);
        var ultimate = (UltimateSkill)CreateSkill("Ultimate", TestSkillType.Ultimate);
        ultimate.RequiredLevel = 3;
        ultimate.ElapsedTime = ultimate.Cooldown + 1;
        var locked = CreateSkill("Future Skill", TestSkillType.Magical);
        locked.RequiredLevel = 7;
        player.Archetype.Skills.Add(basic);
        player.Archetype.Skills.Add(ultimate);
        player.Archetype.Skills.Add(locked);

        Assert.AreSame(player, Load());

        Check(RuntimeStart, Trace, ("SkillCount", 3), ("PlayerLevel", 4));
        var skills = Logs().Where(l => l.Template == RuntimeSkill).ToList();
        CollectionAssert.AreEqual(new[] { "Strike", "Ultimate", "Future Skill" }, skills.Select(l => (string)l.Properties["SkillName"]!).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 3, 7 }, skills.Select(l => (int)l.Properties["RequiredLevel"]!).ToArray());
        Assert.IsTrue(skills.All(l => l.Level == Trace && Equals(l.Properties["PlayerLevel"], 4) && Equals(l.Properties["PlayerName"], "Hero")));
        Assert.IsFalse(basic.IsOnCooldown);
        Assert.AreEqual(0, ultimate.ElapsedTime);
        Assert.IsFalse(ultimate.IsReady);
        Assert.IsFalse(locked.IsOnCooldown);
        Assert.IsTrue(locked.RequiredLevel > player.Level);
        Check(RuntimeComplete, Debug, ("SkillCount", 3));
        Order(Request, Characters, Selected, Independent, RuntimeStart, RuntimeSkill, RuntimeSkill, RuntimeSkill, Health, Resource, RuntimeComplete, Loaded);
    }

    [TestMethod]
    public void InitializePlayer_Adventure_SecondSkillInvalid_LogsOnlyCompletedSkill()
    {
        var player = ArrangeLoading();
        var skills = player.Archetype.Skills.ToList();
        skills[1].Cooldown = -1;
        var healthBefore = player.CurrentHealth;
        var resourceBefore = player.Archetype.CurrentResource;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _helper.InitializePlayer(false));

        Check(RuntimeSkill, Trace, ("SkillName", skills[0].Name), ("PlayerLevel", player.Level), ("RequiredLevel", skills[0].RequiredLevel));
        Assert.AreEqual(healthBefore, player.CurrentHealth);
        Assert.AreEqual(resourceBefore, player.Archetype.CurrentResource);
        Order(Request, Characters, Selected, Independent, RuntimeStart, RuntimeSkill);
    }

    [TestMethod]
    public void SavePlayer_PopulatedInventory_LogsCurrentGoldAndItemCount()
    {
        var player = NewPlayer();
        player.Inventory.Gold = 123.45m;
        player.Inventory.AddItem(new Weapon { Name = "Sword", RequiredLevel = 1, Durability = 10, DamageType = DamageType.Martial });
        player.Inventory.AddItem(new Consumable { Name = "Potion", RequiredLevel = 1, Durability = 1, ConsumableType = ConsumableType.Health });
        _players.Setup(x => x.SavePlayerState(player)).Callback(() =>
        {
            Check(SaveStart, Debug, ("PlayerName", "Hero"), ("PlayerId", 11), ("PlayerLevel", 4), ("CurrentGold", 123.45m), ("ItemCount", 2));
            Absent(Saved);
        });

        _helper.SavePlayer(player);

        Check(Saved, Debug, ("PlayerName", "Hero"), ("PlayerId", 11));
        Order(SaveStart, Saved);
    }

    [DataTestMethod]
    [DataRow(-1, 22)]
    [DataRow(11, -1)]
    [DataRow(0, 0)]
    public void InitializePlayer_Campaign_NonpositiveIds_LogActualFailedIds(int playerId, int inventoryId)
    {
        ArrangeCreation(playerId, inventoryId);

        Assert.ThrowsException<InvalidOperationException>(() => _helper.InitializePlayer(true));

        Check(PersistenceError, Error, ("PlayerName", "Hero"), ("PlayerId", playerId), ("InventoryId", inventoryId));
        Order(Request, CreationStart, ArchetypeCount, NameEntered, ArchetypeSelected,
            RuntimeArchetype, NewInitialized, Persisting, PersistenceError);
    }

    [TestMethod]
    public void InitializePlayer_Campaign_NameCancelled_LogsCancellationWithoutPersisting()
    {
        ArrangeCreation();

        _input.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null)).Returns((string?)null);

        Assert.IsNull(_helper.InitializePlayer(true));

        Check(ArchetypeCount, Trace, ("ArchetypeCount", 1));
        Check(NameCancelled, Debug);

        Absent(NameEntered);
        Absent(NoArchetypes);
        Absent(ArchetypeCancelled);
        Absent(ArchetypeSelected);
        Absent(RuntimeArchetype);
        Absent(NewInitialized);
        Absent(Persisting);
        Absent(PersistenceError);
        Absent(Created);

        Order(Request, CreationStart, ArchetypeCount, NameCancelled);

        _input.Verify(x => x.ReadOptionalString(CharacterNamePrompt, null), Times.Once);

        _input.Verify(x => x.Selector(It.IsAny<List<Archetype>>(), It.IsAny<Func<Archetype, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Archetype, ConsoleColor>?>()), Times.Never);

        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Campaign_InvalidNamesThenValidName_LogsOnlyAcceptedName()
    {
        ArrangeCreation();

        _input.SetupSequence(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns("")
            .Returns("   ")
            .Returns("\t")
            .Returns("Hero")
            .Throws(new InvalidOperationException("Unexpected additional name input."));

        var player = Create();

        Assert.AreEqual("Hero", player.Name);

        Check(NameEntered, Trace, ("PlayerName", "Hero"));
        Check(Created, Information, ("PlayerName", "Hero"));

        Absent(NameCancelled);
        Absent(ArchetypeCancelled);
        Absent(NoArchetypes);

        Order(Request, CreationStart, ArchetypeCount, NameEntered, ArchetypeSelected,
            RuntimeArchetype, NewInitialized, Persisting, Created);

        _input.Verify(x => x.ReadOptionalString(CharacterNamePrompt, null), Times.Exactly(4));
        _players.Verify(x => x.AddPlayer((Player)player), Times.Once);
    }

    [TestMethod]
    public void InitializePlayer_Campaign_NameContainsSurroundingWhitespace_LogsNormalizedName()
    {
        ArrangeCreation();

        _input.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null)).Returns("  Hero  ");

        var player = Create();

        Assert.AreEqual("Hero", player.Name);

        Check(NameEntered, Trace, ("PlayerName", "Hero"));
        Check(ArchetypeSelected, Debug, ("PlayerName", "Hero"));
        Check(RuntimeArchetype, Trace, ("PlayerName", "Hero"));
        Check(NewInitialized, Debug, ("PlayerName", "Hero"));
        Check(Persisting, Trace, ("PlayerName", "Hero"));
        Check(Created, Information, ("PlayerName", "Hero"));

        _players.Verify(x => x.AddPlayer((Player)player), Times.Once);
    }

    [DataTestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("\t")]
    public void InitializePlayer_Campaign_InvalidNameThenCancellation_DoesNotLogNameEntered(string invalidName)
    {
        ArrangeCreation();

        _input.SetupSequence(x => x.ReadOptionalString(CharacterNamePrompt, null))
            .Returns(invalidName)
            .Returns((string?)null)
            .Throws(new InvalidOperationException("Unexpected additional name input."));

        Assert.IsNull(_helper.InitializePlayer(true));

        Check(NameCancelled, Debug);

        Absent(NameEntered);
        Absent(ArchetypeSelected);
        Absent(Persisting);
        Absent(Created);

        Order(Request, CreationStart, ArchetypeCount, NameCancelled);

        _input.Verify(x => x.ReadOptionalString(CharacterNamePrompt, null), Times.Exactly(2));
        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Adventure_SelectionCancelled_LogsCancellationWithoutLoading()
    {
        ArrangeLoading();

        _input.Setup(x => x.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Player, ConsoleColor>?>())).Returns((Player?)null);

        Assert.IsNull(_helper.InitializePlayer(false));

        Check(Characters, Trace, ("CharacterCount", 1));
        Check(CharacterCancelled, Debug);

        Absent(NoCharacters);
        Absent(Selected);
        Absent(NotFound);
        Absent(Independent);
        Absent(RuntimeStart);
        Absent(RuntimeComplete);
        Absent(Loaded);

        Order(Request, Characters, CharacterCancelled);

        _players.Verify(x => x.GetAllPlayers(), Times.Once);
        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Adventure_CharacterUnavailableAfterSelection_LogsWarningWithoutInitializing()
    {
        ArrangeLoading();

        _players.Setup(x => x.GetPlayerByIdNoTracking(11)).Returns((Player?)null);

        Assert.IsNull(_helper.InitializePlayer(false));

        Check(Characters, Trace, ("CharacterCount", 1));
        Check(Selected, Debug, ("PlayerName", "Hero"), ("PlayerId", 11), ("PlayerLevel", 4));
        Check(NotFound, Warning, ("PlayerName", "Hero"), ("PlayerId", 11));

        Absent(NoCharacters);
        Absent(CharacterCancelled);
        Absent(Independent);
        Absent(RuntimeStart);
        Absent(RuntimeSkill);
        Absent(Health);
        Absent(Resource);
        Absent(RuntimeComplete);
        Absent(Loaded);

        Order(Request, Characters, Selected, NotFound);

        _players.Verify(x => x.GetAllPlayers(), Times.Once);
        _players.Verify(x => x.GetPlayerByIdNoTracking(11), Times.Once);
        _players.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void InitializePlayer_Campaign_NameInputThrows_PropagatesExceptionWithoutLoggingCancellation()
    {
        ArrangeCreation();

        var failure = new InvalidOperationException("Character input failed");

        _input.Setup(x => x.ReadOptionalString(CharacterNamePrompt, null)).Throws(failure);

        Assert.AreSame(failure, Assert.ThrowsException<InvalidOperationException>(() => _helper.InitializePlayer(true)));

        Check(ArchetypeCount, Trace, ("ArchetypeCount", 1));

        Absent(NameEntered);
        Absent(NameCancelled);
        Absent(ArchetypeCancelled);
        Absent(ArchetypeSelected);
        Absent(Persisting);
        Absent(Created);

        Order(Request, CreationStart, ArchetypeCount);

        _players.VerifyNoOtherCalls();
    }
}