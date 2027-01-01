using ConsoleGame.Factories.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Models.Dungeons;
using ConsoleGame.Models.Sessions;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rooms;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.LoggingTests;

[TestClass]
public class LootHelperLoggingTests
{
    private const string Prompt = "Select a monster to examine";
    private const string NoMonsters = "\nThere are no monsters to examine.";
    private const string Cancelled = "\nMonster inspection cancelled.";
    private const string Unavailable = "\nThe selected monster is no longer available to examine.";

    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IIoManager> _io = null!;
    private Mock<ILootService> _loot = null!;
    private Mock<ILogger<LootHelper>> _logger = null!;
    private LootHelper _helper = null!;

    private Player _player = null!;
    private Room _room = null!;
    private Room _otherRoom = null!;
    private GameSession? _adventure;
    private DungeonSession? _dungeon;
    private List<Monster> _explorationMonsters = null!;

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _io = new Mock<IIoManager>(MockBehavior.Strict);
        _loot = new Mock<ILootService>(MockBehavior.Strict);
        _logger = new Mock<ILogger<LootHelper>>();
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        _io.SetupGet(i => i.InputManager).Returns(_input.Object);
        _io.SetupGet(i => i.OutputManager).Returns(_output.Object);

        _helper = new LootHelper(_io.Object, _loot.Object, _logger.Object);
    }

    private void Start(bool dungeonMode, int level = 15)
    {
        _player = new Player
        {
            Id = 42,
            Name = "Examination Hero",
            Archetype = new Archetype { Name = "Warrior", HealthBase = 10, ArchetypeType = ArchetypeType.Martial }
        };
        _player.Initialize();
        _room = new Room("Entrance", "Current room.");
        _otherRoom = new Room("North Room", "A different room.");
        _room.North = _otherRoom;
        _otherRoom.South = _room;
        _player.CurrentRoom = _room;
        _explorationMonsters = [];
        _adventure = null;
        _dungeon = null;

        var random = Mock.Of<IRandomProvider>();
        var merchant = new Merchant(Mock.Of<IItemFactory>());

        if (dungeonMode)
        {
            var dungeon = new Dungeon(random);
            dungeon.SetParameters(level, DungeonSize.Small, DungeonBalance.Balanced, MythosType.Olympian);
            dungeon.Rooms = [_room, _otherRoom];
            dungeon.Monsters = _explorationMonsters;
            dungeon.Merchant = merchant;
            _dungeon = new DungeonSession(_player, dungeon);
            _dungeon.Initialize();
        }
        else
        {
            var floor = new Floor(random, merchant)
                { Level = level, Rooms = [_room, _otherRoom], Monsters = _explorationMonsters };
            _adventure = new GameSession(_player, floor, false);
        }
    }

    private Monster AddMonster(string name = "Goblin", int health = 0, Room? room = null)
    {
        var location = room ?? _room;
        var monster = new Monster { Name = name, Level = 10, CurrentHealth = health, Room = location };
        location.Monsters.Add(monster);
        _explorationMonsters.Add(monster);
        return monster;
    }

    private void Examine()
    {
        if (_dungeon is not null)
            _helper.Examine(_dungeon);
        else
            _helper.Examine(_adventure!);
    }

    private void Select(Func<List<Monster>, Func<Monster, string>, Monster?> select)
    {
        _input.Setup(i => i.Selector(It.IsAny<List<Monster>>(), It.IsAny<Func<Monster, string>>(), Prompt,
                null))
            .Returns((List<Monster> candidates, Func<Monster, string> display, string _,
                Func<Monster, ConsoleColor>? _) => select(candidates, display));
    }

    private void Select(Monster? monster) => Select((_, _) => monster);

    private void VerifySelection(int count = 1)
    {
        _input.Verify(
            i => i.Selector(It.IsAny<List<Monster>>(), It.IsAny<Func<Monster, string>>(), Prompt,
                null), Times.Exactly(count));
        _input.VerifyNoOtherCalls();
    }

    private void ArrangeLoot(Monster monster, Action? action = null)
    {
        // Explicit reference matching is intentional: different monsters can share IDs and names.
        if (_dungeon is not null)
            _loot.Setup(l => l.LootMonster(_dungeon, It.Is<IMonster>(m => ReferenceEquals(m, monster)), true))
                .Callback(() => action?.Invoke());
        else
            _loot.Setup(l => l.LootMonster(_adventure!, It.Is<IMonster>(m => ReferenceEquals(m, monster)), true))
                .Callback(() => action?.Invoke());
    }

    private void VerifyLoot(Monster monster, int count = 1)
    {
        if (_dungeon is not null)
            _loot.Verify(l => l.LootMonster(_dungeon, It.Is<IMonster>(m => ReferenceEquals(m, monster)), true),
                Times.Exactly(count));
        else
            _loot.Verify(l => l.LootMonster(_adventure!, It.Is<IMonster>(m => ReferenceEquals(m, monster)), true),
                Times.Exactly(count));
        _loot.VerifyNoOtherCalls();
    }

    private const string FloorFailure =
        "Treasure collection failed for player {PlayerName}. Player ID: {PlayerId}, Floor: {FloorLevel}, Room: {RoomName}, Monster: {MonsterName}";

    private const string DungeonFailure =
        "Treasure collection failed for player {PlayerName}. Player ID: {PlayerId}, Dungeon: {DungeonLevel}, Room: {RoomName}, Monster: {MonsterName}";

    private sealed record LogEntry(
        LogLevel Level,
        string Template,
        Dictionary<string, object?> Properties,
        Exception? Exception);

    private List<LogEntry> Logs() => _logger.Invocations
        .Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i =>
        {
            var properties =
                ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value);
            var template = (string)properties["{OriginalFormat}"]!;
            properties.Remove("{OriginalFormat}");
            return new LogEntry((LogLevel)i.Arguments[0], template, properties, i.Arguments[3] as Exception);
        }).ToList();

    private void AssertNoLogging() => Assert.AreEqual(0, Logs().Count);

    private void AssertWarning(LogEntry entry, Monster monster, TreasureException error)
    {
        var dungeonMode = _dungeon is not null;
        Assert.AreEqual(LogLevel.Warning, entry.Level);
        Assert.AreEqual(dungeonMode ? DungeonFailure : FloorFailure, entry.Template);
        Assert.AreSame(error, entry.Exception);
        var expected = new Dictionary<string, object?>
        {
            ["PlayerName"] = _player.Name,
            ["PlayerId"] = _player.Id,
            [dungeonMode ? "DungeonLevel" : "FloorLevel"] =
                dungeonMode ? _dungeon!.Dungeon.Level : _adventure!.CurrentFloor.Level,
            ["RoomName"] = _player.CurrentRoom?.Name,
            ["MonsterName"] = monster.Name
        };

        Assert.AreEqual(expected.Count, entry.Properties.Count);
        foreach (var (key, value) in expected)
        {
            Assert.IsTrue(entry.Properties.TryGetValue(key, out var actual), $"Missing structured property: {key}");
            Assert.AreEqual(value, actual, key);
        }

        Assert.IsFalse(entry.Properties.ContainsKey(dungeonMode ? "FloorLevel" : "DungeonLevel"));
    }

    [DataTestMethod]
    [DataRow("ioManager")]
    [DataRow("lootService")]
    [DataRow("logger")]
    public void Constructor_NullDependency_DoesNotLog(string parameter)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new LootHelper(
            parameter == "ioManager" ? null! : _io.Object,
            parameter == "lootService" ? null! : _loot.Object,
            parameter == "logger" ? null! : _logger.Object));

        Assert.AreEqual(parameter, exception.ParamName);
        AssertNoLogging();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_NullSession_DoesNotLog(bool dungeonMode)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
        {
            if (dungeonMode)
                _helper.Examine((DungeonSession)null!);
            else
                _helper.Examine((GameSession)null!);
        });

        Assert.AreEqual("session", exception.ParamName);
        AssertNoLogging();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_NullRoom_DoesNotLog(bool dungeonMode)
    {
        Start(dungeonMode);
        _player.CurrentRoom = null;

        Assert.ThrowsException<InvalidOperationException>(Examine);

        AssertNoLogging();
        _loot.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false, 10)]
    [DataRow(false, 25)]
    [DataRow(true, 10)]
    [DataRow(true, 25)]
    public void Examine_TreasureException_LogsWarningWithExactContextAndOriginalException(bool dungeonMode, int level)
    {
        Start(dungeonMode, level);
        _player.CurrentRoom = _otherRoom;
        var monster = AddMonster("Defeated Wolf", room: _otherRoom);
        var error = new TreasureException("Inventory is full.");
        Select(monster);
        ArrangeLoot(monster, () => throw error);

        Examine();

        var entry = Logs().Single();
        AssertWarning(entry, monster, error);
        _output.Verify(o => o.WriteLine("\nInventory is full.", ConsoleColor.Red), Times.Once());
        VerifySelection();
        VerifyLoot(monster);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_TreasureException_WarningWrittenBeforeErrorFeedbackAndFinalDisplay(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        var error = new TreasureException("Inventory is full.");
        Select(monster);
        ArrangeLoot(monster, () =>
        {
            AssertNoLogging();
            _player.AddActionItem("Collected gold.");
            throw error;
        });
        _output.Setup(o => o.WriteLine("\nInventory is full.", ConsoleColor.Red)).Callback(() =>
        {
            AssertWarning(Logs().Single(), monster, error);
            Assert.AreEqual(1, _player.ActionItems.Count);
        });
        _output.Setup(o => o.Display()).Callback(() =>
        {
            AssertWarning(Logs().Single(), monster, error);
            Assert.AreEqual(0, _player.ActionItems.Count);
            _output.Verify(o => o.WriteLine("Collected gold.", ConsoleColor.Magenta), Times.Once());
        });

        Examine();

        AssertWarning(Logs().Single(), monster, error);
        _output.Verify(o => o.WriteLine("\nInventory is full.", ConsoleColor.Red), Times.Once());
        _output.Verify(o => o.Display(), Times.Once());
        VerifyLoot(monster);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_EmptyRoom_DoesNotLog(bool dungeonMode)
    {
        Start(dungeonMode);

        Examine();

        AssertNoLogging();
        _output.Verify(o => o.WriteLine(NoMonsters, ConsoleColor.Yellow), Times.Once());
        _loot.VerifyNoOtherCalls();
        VerifySelection(0);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_OnlyLivingMonsters_DoesNotLog(bool dungeonMode)
    {
        Start(dungeonMode);
        AddMonster(health: 10);

        Examine();

        AssertNoLogging();
        _output.Verify(o => o.WriteLine(NoMonsters, ConsoleColor.Yellow), Times.Once());
        _loot.VerifyNoOtherCalls();
        VerifySelection(0);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_CancelledSelection_DoesNotLog(bool dungeonMode)
    {
        Start(dungeonMode);
        AddMonster();
        Select((Monster?)null);

        Examine();

        AssertNoLogging();
        _output.Verify(o => o.WriteLine(Cancelled, ConsoleColor.Yellow), Times.Once());
        _loot.VerifyNoOtherCalls();
        VerifySelection();
    }

    [DataTestMethod]
    [DataRow(false, "removed")]
    [DataRow(true, "removed")]
    [DataRow(false, "revived")]
    [DataRow(true, "revived")]
    [DataRow(false, "room changed")]
    [DataRow(true, "room changed")]
    [DataRow(false, "not offered")]
    [DataRow(true, "not offered")]
    public void Examine_InvalidatedSelection_DoesNotLogTreasureFailure(bool dungeonMode, string invalidation)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        Select((_, _) =>
        {
            switch (invalidation)
            {
                case "removed":
                    _room.Monsters.RemoveAll(m => ReferenceEquals(m, monster));
                    break;
                case "revived":
                    monster.CurrentHealth = 1;
                    break;
                case "room changed":
                    _player.CurrentRoom = _otherRoom;
                    break;
                case "not offered":
                    return AddMonster("Late arrival");
                default:
                    Assert.Fail($"Unexpected invalidation: {invalidation}");
                    break;
            }

            return monster;
        });

        Examine();

        AssertNoLogging();
        _output.Verify(o => o.WriteLine(Unavailable, ConsoleColor.Yellow), Times.Once());
        _loot.VerifyNoOtherCalls();
        VerifySelection();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_Success_DoesNotLogWarningOrDuplicateServiceDiagnostics(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        Select(monster);
        ArrangeLoot(monster, () => _player.AddActionItem("Collected treasure."));

        Examine();

        AssertNoLogging();
        _output.Verify(o => o.WriteLine("Collected treasure.", ConsoleColor.Magenta), Times.Once());
        VerifyLoot(monster);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_UnexpectedLootException_PropagatesWithoutMisleadingWarning(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        var error = new InvalidOperationException("Unexpected loot failure.");
        Select(monster);
        ArrangeLoot(monster, () =>
        {
            _player.AddActionItem("Partial reward.");
            throw error;
        });

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(Examine));

        AssertNoLogging();
        _output.Verify(o => o.WriteLine("Partial reward.", ConsoleColor.Magenta), Times.Once());
        _output.Verify(o => o.Display(), Times.Once());
        VerifyLoot(monster);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_SelectorThrowsTreasureException_DoesNotCatchOrLogItAsLootFailure(bool dungeonMode)
    {
        Start(dungeonMode);
        AddMonster();
        var error = new TreasureException("Selector unexpectedly failed.");
        Select((_, _) => throw error);

        Assert.AreSame(error, Assert.ThrowsException<TreasureException>(Examine));

        AssertNoLogging();
        _output.Verify(o => o.Display(), Times.Never());
        _loot.VerifyNoOtherCalls();
        VerifySelection();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_TreasureFailureThenSuccessfulRetry_LogsOnlyFailedAttempt(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        var error = new TreasureException("Inventory is full.");
        var attempts = 0;
        Select(monster);
        ArrangeLoot(monster, () =>
        {
            if (++attempts == 1)
                throw error;
        });

        Examine();
        AssertWarning(Logs().Single(), monster, error);
        Examine();

        AssertWarning(Logs().Single(), monster, error);
        VerifySelection(2);
        VerifyLoot(monster, 2);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_RepeatedTreasureFailures_LogsEachOriginalExceptionExactlyOnce(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        var first = new TreasureException("Inventory is full.");
        var second = new TreasureException("Consumable capacity reached.");
        var attempts = 0;
        Select(monster);
        ArrangeLoot(monster, () => throw (++attempts == 1 ? first : second));

        Examine();
        Examine();

        var logs = Logs();
        Assert.AreEqual(2, logs.Count);
        AssertWarning(logs[0], monster, first);
        AssertWarning(logs[1], monster, second);
        VerifySelection(2);
        VerifyLoot(monster, 2);
    }

    [TestMethod]
    public void Examine_AdventureThenDungeon_OnSameHelper_UsesSeparateStructuredContexts()
    {
        Start(false, 7);
        var first = AddMonster("Adventure Goblin");
        var floorError = new TreasureException("Floor inventory is full.");
        Select(first);
        ArrangeLoot(first, () => throw floorError);

        Examine();

        AssertWarning(Logs().Single(), first, floorError);
        VerifyLoot(first);

        // Keep the same helper and logger; start another exploration mode.
        Start(true, 20);
        var second = AddMonster("Dungeon Goblin");
        var dungeonError = new TreasureException("Dungeon inventory is full.");
        Select(second);
        ArrangeLoot(second, () => throw dungeonError);

        Examine();

        var logs = Logs();
        Assert.AreEqual(2, logs.Count);
        Assert.AreEqual(FloorFailure, logs[0].Template);
        Assert.AreEqual(7, logs[0].Properties["FloorLevel"]);
        Assert.AreSame(floorError, logs[0].Exception);
        AssertWarning(logs[1], second, dungeonError);
        VerifySelection(2);
        VerifyLoot(second);
    }

    private void CollectRemainingRewards()
    {
        if (_dungeon is not null)
            _helper.CollectRemainingRewards(_dungeon);
        else
            _helper.CollectRemainingRewards(_adventure!);
    }

    private void ArrangeRemainingRewards(Action? action = null)
    {
        if (_dungeon is not null)
            _loot.Setup(l => l.CollectRemainingRewards(_dungeon))
                .Callback(() => action?.Invoke());
        else
            _loot.Setup(l => l.CollectRemainingRewards(_adventure!))
                .Callback(() => action?.Invoke());
    }

    private void VerifyRemainingRewards(int count = 1)
    {
        if (_dungeon is not null)
            _loot.Verify(l => l.CollectRemainingRewards(_dungeon), Times.Exactly(count));
        else
            _loot.Verify(l => l.CollectRemainingRewards(_adventure!), Times.Exactly(count));

        _loot.VerifyNoOtherCalls();

        _input.VerifyNoOtherCalls();
    }

    #region Remaining reward collection logging

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_NullSession_DoesNotLog(bool dungeonMode)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
        {
            if (dungeonMode)
                _helper.CollectRemainingRewards((DungeonSession)null!);
            else
                _helper.CollectRemainingRewards((GameSession)null!);
        });

        Assert.AreEqual("session", exception.ParamName);

        AssertNoLogging();

        _io.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _loot.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_EmptyMonsterCollection_DoesNotLog(bool dungeonMode)
    {
        Start(dungeonMode);

        ArrangeRemainingRewards();

        CollectRemainingRewards();

        AssertNoLogging();

        _output.Verify(o => o.Display(), Times.Once());

        VerifyRemainingRewards();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_Success_DoesNotDuplicateServiceDiagnostics(bool dungeonMode)
    {
        Start(dungeonMode);

        AddMonster("First Goblin");
        AddMonster("Second Goblin", room: _otherRoom);

        ArrangeRemainingRewards(() =>
        {
            AssertNoLogging();

            _player.AddActionItem("Collected gold.");
            _player.AddActionItem("Collected fire essence.");
        });

        _output.Setup(o => o.Display()).Callback(AssertNoLogging);

        CollectRemainingRewards();

        AssertNoLogging();

        _output.Verify(o => o.WriteLine("Collected gold.", ConsoleColor.Magenta), Times.Once());
        _output.Verify(o => o.WriteLine("Collected fire essence.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.Display(), Times.Once());

        Assert.AreEqual(0, _player.ActionItems.Count);

        VerifyRemainingRewards();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_RepeatedCalls_DoNotGenerateDuplicateLogging(bool dungeonMode)
    {
        Start(dungeonMode);

        AddMonster();

        var attempts = 0;

        ArrangeRemainingRewards(() =>
        {
            AssertNoLogging();

            if (++attempts == 1)
                _player.AddActionItem("Collected outstanding rewards.");
        });

        CollectRemainingRewards();
        CollectRemainingRewards();
        CollectRemainingRewards();

        AssertNoLogging();

        Assert.AreEqual(3, attempts);

        _output.Verify(o => o.WriteLine("Collected outstanding rewards.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.Display(), Times.Exactly(3));

        Assert.AreEqual(0, _player.ActionItems.Count);

        VerifyRemainingRewards(3);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_NullCurrentRoom_DoesNotGenerateExaminationWarning(bool dungeonMode)
    {
        Start(dungeonMode);

        AddMonster(room: _otherRoom);

        _player.CurrentRoom = null;

        ArrangeRemainingRewards();

        CollectRemainingRewards();

        AssertNoLogging();

        _output.Verify(o => o.Display(), Times.Once());

        VerifyRemainingRewards();
    }

    #endregion

    #region Remaining reward collection exception logging

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_LivingMonsterValidationFails_PropagatesWithoutLogging(bool dungeonMode)
    {
        Start(dungeonMode);

        AddMonster("Defeated Goblin");
        AddMonster("Living Goblin", health: 10);

        var error = new InvalidOperationException(
            "All monsters must be defeated before collecting remaining rewards.");

        ArrangeRemainingRewards(() => throw error);

        var actual = Assert.ThrowsException<InvalidOperationException>(CollectRemainingRewards);

        Assert.AreSame(error, actual);

        AssertNoLogging();

        _output.Verify(o => o.Display(), Times.Once());
        _output.Verify(o => o.WriteLine(It.IsAny<string>(), ConsoleColor.Red), Times.Never());

        VerifyRemainingRewards();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_TreasureException_PropagatesWithoutExaminationWarning(bool dungeonMode)
    {
        Start(dungeonMode);

        AddMonster();

        var error = new TreasureException("Automatic reward collection failed.");

        ArrangeRemainingRewards(() =>
        {
            _player.AddActionItem("Collected mandatory rewards.");

            throw error;
        });

        _output.Setup(o => o.Display()).Callback(() =>
        {
            AssertNoLogging();
            Assert.AreEqual(0, _player.ActionItems.Count);
        });

        var actual = Assert.ThrowsException<TreasureException>(CollectRemainingRewards);

        Assert.AreSame(error, actual);

        AssertNoLogging();

        _output.Verify(o => o.WriteLine("Collected mandatory rewards.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.WriteLine(It.IsAny<string>(), ConsoleColor.Red), Times.Never());
        _output.Verify(o => o.Display(), Times.Once());

        VerifyRemainingRewards();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_UnexpectedException_PropagatesWithoutDuplicateErrorLogging(bool dungeonMode)
    {
        Start(dungeonMode);

        AddMonster();

        var error = new InvalidOperationException("Ingredient retrieval failed.");

        ArrangeRemainingRewards(() =>
        {
            _player.AddActionItem("Collected boss gold.");

            throw error;
        });

        var actual = Assert.ThrowsException<InvalidOperationException>(CollectRemainingRewards);

        Assert.AreSame(error, actual);

        AssertNoLogging();

        _output.Verify(o => o.WriteLine("Collected boss gold.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.Display(), Times.Once());

        Assert.AreEqual(0, _player.ActionItems.Count);

        VerifyRemainingRewards();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_OverflowException_PropagatesWithoutMisleadingTreasureWarning(bool dungeonMode)
    {
        Start(dungeonMode);

        AddMonster();

        var error = new OverflowException("Ingredient quantity overflow.");

        ArrangeRemainingRewards(() =>
        {
            _player.AddActionItem("Collected boss gold.");

            throw error;
        });

        var actual = Assert.ThrowsException<OverflowException>(CollectRemainingRewards);

        Assert.AreSame(error, actual);

        AssertNoLogging();

        _output.Verify(o => o.WriteLine("Collected boss gold.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.Display(), Times.Once());

        Assert.AreEqual(0, _player.ActionItems.Count);

        VerifyRemainingRewards();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_FailureThenSuccessfulRetry_DoesNotGenerateHelperLogs(bool dungeonMode)
    {
        Start(dungeonMode);

        AddMonster();

        var error = new InvalidOperationException("Ingredient retrieval failed.");
        var attempts = 0;

        ArrangeRemainingRewards(() =>
        {
            AssertNoLogging();

            if (++attempts == 1)
            {
                _player.AddActionItem("Collected boss gold.");

                throw error;
            }

            _player.AddActionItem("Collected remaining ingredients.");
        });

        var actual = Assert.ThrowsException<InvalidOperationException>(CollectRemainingRewards);

        Assert.AreSame(error, actual);

        AssertNoLogging();
        Assert.AreEqual(0, _player.ActionItems.Count);

        CollectRemainingRewards();

        AssertNoLogging();

        Assert.AreEqual(2, attempts);
        Assert.AreEqual(0, _player.ActionItems.Count);

        _output.Verify(o => o.WriteLine("Collected boss gold.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.WriteLine("Collected remaining ingredients.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.Display(), Times.Exactly(2));

        VerifyRemainingRewards(2);
    }

    #endregion

    #region Shared loot logging regressions

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_TreasureFailureFollowedByAutomaticCollection_LogsOnlyExaminationWarning(bool dungeonMode)
    {
        Start(dungeonMode);

        var monster = AddMonster();
        var error = new TreasureException("Inventory is full.");

        Select(monster);

        ArrangeLoot(monster, () => throw error);

        ArrangeRemainingRewards(() =>
        {
            AssertWarning(Logs().Single(), monster, error);

            _player.AddActionItem("Collected remaining rewards.");
        });

        Examine();

        AssertWarning(Logs().Single(), monster, error);

        CollectRemainingRewards();

        // Automatic collection must not add a second warning,
        // replay the first warning, or log its own diagnostics.
        AssertWarning(Logs().Single(), monster, error);

        _output.Verify(o => o.WriteLine("\nInventory is full.", ConsoleColor.Red), Times.Once());

        _output.Verify(o => o.WriteLine("Collected remaining rewards.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.Display(), Times.Exactly(2));

        VerifySelection();

        if (_dungeon is not null)
        {
            _loot.Verify(l => l.LootMonster(_dungeon, monster, true), Times.Once());
            _loot.Verify(l => l.CollectRemainingRewards(_dungeon), Times.Once());
        }
        else
        {
            _loot.Verify(l => l.LootMonster(_adventure!, monster, true), Times.Once());
            _loot.Verify(l => l.CollectRemainingRewards(_adventure!), Times.Once());
        }

        _loot.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_FailureFollowedByExaminationFailure_LogsOnlyExaminationException(
        bool dungeonMode)
    {
        Start(dungeonMode);

        var monster = AddMonster();

        var automaticError = new TreasureException("Automatic collection failed.");
        var examinationError = new TreasureException("Inventory is full.");

        ArrangeRemainingRewards(() => throw automaticError);

        Select(monster);
        ArrangeLoot(monster, () => throw examinationError);

        var actual = Assert.ThrowsException<TreasureException>(CollectRemainingRewards);

        Assert.AreSame(automaticError, actual);

        AssertNoLogging();

        Examine();

        var logs = Logs();

        Assert.AreEqual(1, logs.Count);
        AssertWarning(logs.Single(), monster, examinationError);

        Assert.IsFalse(logs.Any(l => ReferenceEquals(l.Exception, automaticError)));

        _output.Verify(o => o.WriteLine("\nInventory is full.", ConsoleColor.Red), Times.Once());

        _output.Verify(o => o.WriteLine("\nAutomatic collection failed.", ConsoleColor.Red), Times.Never());

        _output.Verify(o => o.Display(), Times.Exactly(2));

        VerifySelection();

        if (_dungeon is not null)
        {
            _loot.Verify(l => l.CollectRemainingRewards(_dungeon), Times.Once());
            _loot.Verify(l => l.LootMonster(_dungeon, monster, true), Times.Once());
        }
        else
        {
            _loot.Verify(l => l.CollectRemainingRewards(_adventure!), Times.Once());
            _loot.Verify(l => l.LootMonster(_adventure!, monster, true), Times.Once());
        }

        _loot.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void CollectRemainingRewards_AdventureThenDungeon_OnSameHelper_DoesNotGenerateLogging()
    {
        Start(false, 7);

        var adventure = _adventure!;

        AddMonster("Adventure Goblin");

        ArrangeRemainingRewards(() =>
        {
            AssertNoLogging();

            _player.AddActionItem("Collected adventure rewards.");
        });

        CollectRemainingRewards();

        AssertNoLogging();

        // Reuse the same helper, logger, and service mock.
        Start(true, 20);

        var dungeon = _dungeon!;

        AddMonster("Dungeon Goblin");

        ArrangeRemainingRewards(() =>
        {
            AssertNoLogging();

            _player.AddActionItem("Collected dungeon rewards.");
        });

        CollectRemainingRewards();

        AssertNoLogging();

        _loot.Verify(l => l.CollectRemainingRewards(adventure), Times.Once());
        _loot.Verify(l => l.CollectRemainingRewards(dungeon), Times.Once());

        _loot.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();

        _output.Verify(o => o.WriteLine("Collected adventure rewards.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.WriteLine("Collected dungeon rewards.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.Display(), Times.Exactly(2));
    }

    #endregion
}