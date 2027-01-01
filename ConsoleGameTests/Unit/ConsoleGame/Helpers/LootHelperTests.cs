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

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers;

[TestClass]
public class LootHelperTests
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

        // Automatic reward collection must never request player input.
        _io.VerifyGet(i => i.InputManager, Times.Never());
        _input.VerifyNoOtherCalls();
    }

    private void VerifyEarlyReturn(string message, bool selected)
    {
        _output.Verify(o => o.WriteLine(message, ConsoleColor.Yellow), Times.Once());
        _output.Verify(o => o.WriteLine(), Times.Exactly(selected ? 1 : 0));
        _output.VerifyNoOtherCalls();
        _loot.VerifyNoOtherCalls();
        VerifySelection(selected ? 1 : 0);
    }

    private void VerifyActionItemsDisplayed(params string[] messages)
    {
        var calls = _output.Invocations;
        var displayIndex = calls.ToList().FindIndex(i => i.Method.Name == nameof(IOutputManager.Display));
        Assert.IsTrue(displayIndex >= 0, "Examination must flush the output.");

        foreach (var message in messages)
        {
            _output.Verify(o => o.WriteLine(message, ConsoleColor.Magenta), Times.Once());
            var index = calls.ToList().FindIndex(i => i.Method.Name == nameof(IOutputManager.WriteLine) &&
                                                      i.Arguments.Count == 2 && Equals(i.Arguments[0], message) &&
                                                      Equals(i.Arguments[1], ConsoleColor.Magenta));
            Assert.IsTrue(index >= 0 && index < displayIndex, $"Action item must precede Display: {message}");
        }

        Assert.AreEqual(0, _player.ActionItems.Count);
        _output.Verify(o => o.Display(), Times.Once());
    }

    [TestMethod]
    public void Constructor_NullIoManager_ThrowsArgumentNullException()
    {
        var exception =
            Assert.ThrowsException<ArgumentNullException>(() => new LootHelper(null!, _loot.Object, _logger.Object));
        Assert.AreEqual("ioManager", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLootService_ThrowsArgumentNullException()
    {
        var exception =
            Assert.ThrowsException<ArgumentNullException>(() => new LootHelper(_io.Object, null!, _logger.Object));
        Assert.AreEqual("lootService", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception =
            Assert.ThrowsException<ArgumentNullException>(() => new LootHelper(_io.Object, _loot.Object, null!));
        Assert.AreEqual("logger", exception.ParamName);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_NullSession_ThrowsBeforeInputOutputOrLoot(bool dungeonMode)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
        {
            if (dungeonMode)
                _helper.Examine((DungeonSession)null!);
            else
                _helper.Examine((GameSession)null!);
        });

        Assert.AreEqual("session", exception.ParamName);
        _io.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _loot.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_NullCurrentRoom_ThrowsBeforeInputOutputOrLoot(bool dungeonMode)
    {
        Start(dungeonMode);
        _player.CurrentRoom = null;

        var exception = Assert.ThrowsException<InvalidOperationException>(Examine);

        Assert.AreEqual("Current room is null.", exception.Message);
        _io.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _loot.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_EmptyRoom_DisplaysNoMonstersMessage(bool dungeonMode)
    {
        Start(dungeonMode);

        Examine();

        VerifyEarlyReturn(NoMonsters, selected: false);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_OnlyLivingMonstersInRoom_DoesNotOfferOtherRoomsDefeatedMonsters(bool dungeonMode)
    {
        Start(dungeonMode);
        var living = AddMonster("Living Goblin", 1);
        var remote = AddMonster("Remote Corpse", room: _otherRoom);

        Examine();

        VerifyEarlyReturn(NoMonsters, selected: false);
        Assert.AreSame(living, _room.Monsters.Single());
        Assert.AreSame(remote, _otherRoom.Monsters.Single());
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_MixedMonsters_OffersOnlyDefeatedMonstersInCurrentRoom(bool dungeonMode)
    {
        Start(dungeonMode);
        var first = AddMonster("First Corpse");
        AddMonster("Living Goblin", 10);
        var second = AddMonster("Second Corpse");
        AddMonster("Remote Corpse", room: _otherRoom);

        Select((candidates, display) =>
        {
            Assert.AreEqual(2, candidates.Count);
            Assert.AreSame(first, candidates[0]);
            Assert.AreSame(second, candidates[1]);
            Assert.AreEqual(first.Name, display(first));
            Assert.AreEqual(second.Name, display(second));
            Assert.AreNotSame(_room.Monsters, candidates);
            return second;
        });
        ArrangeLoot(second);

        Examine();

        VerifySelection();
        VerifyLoot(second);
        _output.Verify(o => o.Display(), Times.Once());
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_SelectionCancelled_DoesNotCollectLootOrClearPendingActionItems(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        _player.AddActionItem("Pending reward.");
        Select((Monster?)null);

        Examine();

        VerifyEarlyReturn(Cancelled, selected: true);
        Assert.AreSame(monster, _room.Monsters.Single());
        Assert.IsFalse(monster.IngredientsLooted);
        Assert.IsFalse(monster.TreasureLooted);
        Assert.AreEqual(1, _player.ActionItems.Count);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_SelectorReturnsMonsterFromAnotherRoom_RejectsSelection(bool dungeonMode)
    {
        Start(dungeonMode);
        AddMonster();
        var remote = AddMonster("Remote Corpse", room: _otherRoom);
        Select(remote);

        Examine();

        VerifyEarlyReturn(Unavailable, selected: true);
        Assert.AreSame(remote, _otherRoom.Monsters.Single());
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_SelectorReturnsLivingMonster_RejectsSelection(bool dungeonMode)
    {
        Start(dungeonMode);
        AddMonster();
        var living = AddMonster("Living Goblin", 10);
        Select(living);

        Examine();

        VerifyEarlyReturn(Unavailable, selected: true);
        Assert.AreEqual(10, living.CurrentHealth);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_MonsterRemovedDuringSelection_RejectsSelection(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        Select((candidates, _) =>
        {
            Assert.AreSame(monster, candidates.Single());
            _room.Monsters.RemoveAll(m => ReferenceEquals(m, monster));
            return monster;
        });

        Examine();

        VerifyEarlyReturn(Unavailable, selected: true);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_MonsterRevivedDuringSelection_RejectsSelection(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        Select((candidates, _) =>
        {
            Assert.AreSame(monster, candidates.Single());
            monster.CurrentHealth = 1;
            return monster;
        });

        Examine();

        VerifyEarlyReturn(Unavailable, selected: true);
        Assert.AreEqual(1, monster.CurrentHealth);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_PlayerChangesRoomDuringSelection_RejectsSelection(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        Select((candidates, _) =>
        {
            Assert.AreSame(monster, candidates.Single());
            _player.CurrentRoom = _otherRoom;
            return monster;
        });

        Examine();

        VerifyEarlyReturn(Unavailable, selected: true);
        Assert.AreSame(_otherRoom, _player.CurrentRoom);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_NewMonsterAddedDuringSelection_RejectsMonsterNotOriginallyOffered(bool dungeonMode)
    {
        Start(dungeonMode);
        var original = AddMonster();
        original.Id = 7;
        Select((candidates, _) =>
        {
            Assert.AreSame(original, candidates.Single());
            var replacement = AddMonster(original.Name);
            replacement.Id = original.Id;
            return replacement;
        });

        Examine();

        VerifyEarlyReturn(Unavailable, selected: true);
        Assert.AreEqual(2, _room.Monsters.Count);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_DistinctMonstersWithSameNameAndId_CollectsSelectedReferenceOnly(bool dungeonMode)
    {
        Start(dungeonMode);
        var first = AddMonster();
        var second = AddMonster();
        first.Id = second.Id = 7;
        Select((candidates, _) =>
        {
            Assert.AreEqual(2, candidates.Count);
            Assert.AreSame(first, candidates[0]);
            Assert.AreSame(second, candidates[1]);
            return second;
        });
        ArrangeLoot(second);

        Examine();

        VerifySelection();
        VerifyLoot(second);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_ValidSelection_DelegatesToCorrectSessionWithTreasureRequested(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        Select(monster);
        ArrangeLoot(monster, () =>
        {
            Assert.AreSame(_room, _player.CurrentRoom);
            Assert.AreSame(monster, _room.Monsters.Single());
            _output.Verify(o => o.Display(), Times.Never());
        });

        Examine();

        VerifySelection();
        VerifyLoot(monster);
        _output.Verify(o => o.WriteLine(), Times.Once());
        _output.Verify(o => o.Display(), Times.Once());
        _output.VerifyNoOtherCalls();
        Assert.AreSame(_room, _player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Running, _dungeon?.Status ?? _adventure!.Status);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_Success_DisplaysAndClearsAllPendingActionItemsBeforeFlushing(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        _player.AddActionItem("Existing combat message.");
        Select(monster);
        ArrangeLoot(monster, () =>
        {
            _player.AddActionItem("Collected gold.");
            _player.AddActionItem("Collected ingredient.");
        });

        _output.Setup(o => o.Display()).Callback(() => Assert.AreEqual(0, _player.ActionItems.Count));

        Examine();

        VerifyActionItemsDisplayed("Existing combat message.", "Collected gold.", "Collected ingredient.");
        _output.Verify(o => o.WriteLine(), Times.Exactly(2));
        VerifySelection();
        VerifyLoot(monster);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_TreasureException_DisplaysErrorAndAnyCommittedRewardsWithoutPropagating(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        var error = new TreasureException("Inventory is full.");
        Select(monster);
        ArrangeLoot(monster, () =>
        {
            _player.AddActionItem("Collected mandatory rewards.");
            throw error;
        });

        Examine();

        _output.Verify(o => o.WriteLine("\nInventory is full.", ConsoleColor.Red), Times.Once());
        VerifyActionItemsDisplayed("Collected mandatory rewards.");
        Assert.AreSame(monster, _room.Monsters.Single());
        Assert.AreEqual(ExplorationStatus.Running, _dungeon?.Status ?? _adventure!.Status);
        VerifySelection();
        VerifyLoot(monster);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_UnexpectedLootException_PropagatesOriginalExceptionButFlushesPendingRewards(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        var error = new InvalidOperationException("Unexpected failure.");
        Select(monster);
        ArrangeLoot(monster, () =>
        {
            _player.AddActionItem("Reward collected before failure.");
            throw error;
        });

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(Examine));

        VerifyActionItemsDisplayed("Reward collected before failure.");
        _output.Verify(o => o.WriteLine(It.IsAny<string>(), ConsoleColor.Red), Times.Never());
        VerifySelection();
        VerifyLoot(monster);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_SelectorThrows_PropagatesWithoutEnteringLootOrFlushingActionItems(bool dungeonMode)
    {
        Start(dungeonMode);
        AddMonster();
        var error = new InvalidOperationException("Selector failure.");
        _player.AddActionItem("Pending action.");
        Select((_, _) => throw error);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(Examine));

        Assert.AreEqual(1, _player.ActionItems.Count);
        _output.Verify(o => o.WriteLine(), Times.Once());
        _output.VerifyNoOtherCalls();
        _loot.VerifyNoOtherCalls();
        VerifySelection();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_SecondAttemptAfterTreasureFailure_CanCollectAgainWithoutReplayingFeedback(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        Select(monster);
        var attempts = 0;
        ArrangeLoot(monster, () =>
        {
            if (++attempts == 1)
            {
                _player.AddActionItem("Collected mandatory rewards.");
                throw new TreasureException("Inventory is full.");
            }

            _player.AddActionItem("Collected remaining treasure.");
        });

        Examine();
        Assert.AreEqual(0, _player.ActionItems.Count);
        Examine();

        Assert.AreEqual(2, attempts);
        _output.Verify(o => o.WriteLine("\nInventory is full.", ConsoleColor.Red), Times.Once());
        _output.Verify(o => o.WriteLine("Collected mandatory rewards.", ConsoleColor.Magenta), Times.Once());
        _output.Verify(o => o.WriteLine("Collected remaining treasure.", ConsoleColor.Magenta), Times.Once());
        _output.Verify(o => o.Display(), Times.Exactly(2));
        Assert.AreEqual(0, _player.ActionItems.Count);
        VerifySelection(2);
        VerifyLoot(monster, 2);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_MonsterRemovedByLootService_NextExaminationUsesFreshRoomContents(bool dungeonMode)
    {
        Start(dungeonMode);
        var monster = AddMonster();
        Select(monster);
        ArrangeLoot(monster, () =>
        {
            _room.Monsters.RemoveAll(m => ReferenceEquals(m, monster));
            _explorationMonsters.RemoveAll(m => ReferenceEquals(m, monster));
        });

        Examine();
        Examine();

        Assert.AreEqual(0, _room.Monsters.Count);
        Assert.AreEqual(0, _explorationMonsters.Count);
        _output.Verify(o => o.WriteLine(NoMonsters, ConsoleColor.Yellow), Times.Once());
        _output.Verify(o => o.Display(), Times.Once());
        VerifySelection();
        VerifyLoot(monster);
    }

    #region Remaining reward collection

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_NullSession_ThrowsBeforeInputOutputOrLoot(bool dungeonMode)
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
        {
            if (dungeonMode)
                _helper.CollectRemainingRewards((DungeonSession)null!);
            else
                _helper.CollectRemainingRewards((GameSession)null!);
        });

        Assert.AreEqual("session", exception.ParamName);

        _io.VerifyNoOtherCalls();
        _input.VerifyNoOtherCalls();
        _output.VerifyNoOtherCalls();
        _loot.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_ValidSession_DelegatesToCorrectServiceOverload(bool dungeonMode)
    {
        Start(dungeonMode);

        var monster = AddMonster();

        ArrangeRemainingRewards(() =>
        {
            Assert.AreSame(_room, _player.CurrentRoom);
            Assert.AreSame(monster, _explorationMonsters.Single());

            Assert.AreEqual(ExplorationStatus.Running,
                _dungeon?.Status ?? _adventure!.Status);

            _output.VerifyNoOtherCalls();
        });

        CollectRemainingRewards();

        VerifyRemainingRewards();

        Assert.AreSame(_room, _player.CurrentRoom);
        Assert.AreEqual(ExplorationStatus.Running,
            _dungeon?.Status ?? _adventure!.Status);

        _output.Verify(o => o.Display(), Times.Once());
        _output.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_EmptyMonsterCollection_StillDelegatesToLootService(bool dungeonMode)
    {
        Start(dungeonMode);

        Assert.AreEqual(0, _explorationMonsters.Count);

        ArrangeRemainingRewards();

        CollectRemainingRewards();

        VerifyRemainingRewards();

        _output.Verify(o => o.Display(), Times.Once());
        _output.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_NullCurrentRoom_StillDelegatesToLootService(bool dungeonMode)
    {
        Start(dungeonMode);

        AddMonster(room: _otherRoom);

        _player.CurrentRoom = null;

        ArrangeRemainingRewards();

        CollectRemainingRewards();

        VerifyRemainingRewards();

        Assert.IsNull(_player.CurrentRoom);

        _output.Verify(o => o.Display(), Times.Once());
        _output.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_MonstersInMultipleRooms_DelegatesEntireSessionWithoutSelectingMonsters(
        bool dungeonMode)
    {
        Start(dungeonMode);

        var first = AddMonster("Current Room Goblin");
        var second = AddMonster("Remote Goblin", room: _otherRoom);

        ArrangeRemainingRewards(() =>
        {
            Assert.AreEqual(2, _explorationMonsters.Count);

            Assert.AreSame(first, _explorationMonsters[0]);
            Assert.AreSame(second, _explorationMonsters[1]);

            Assert.AreSame(_room, first.Room);
            Assert.AreSame(_otherRoom, second.Room);

            Assert.AreSame(_room, _player.CurrentRoom);
        });

        CollectRemainingRewards();

        VerifyRemainingRewards();

        Assert.AreSame(_room, _player.CurrentRoom);

        _output.Verify(o => o.Display(), Times.Once());
        _output.VerifyNoOtherCalls();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_NoActionItems_FlushesWithoutWritingEmptyLines(bool dungeonMode)
    {
        Start(dungeonMode);

        Assert.AreEqual(0, _player.ActionItems.Count);

        ArrangeRemainingRewards();

        CollectRemainingRewards();

        Assert.AreEqual(0, _player.ActionItems.Count);

        _output.Verify(o => o.Display(), Times.Once());
        _output.VerifyNoOtherCalls();

        VerifyRemainingRewards();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_Success_DisplaysAndClearsAllActionItemsBeforeFlushing(bool dungeonMode)
    {
        Start(dungeonMode);

        _player.AddActionItem("Existing combat message.");

        ArrangeRemainingRewards(() =>
        {
            // Existing action items must not be discarded before collection.
            Assert.AreEqual(1, _player.ActionItems.Count);

            _output.VerifyNoOtherCalls();

            _player.AddActionItem("Collected boss gold.");
            _player.AddActionItem("Collected fire essence.");
            _player.AddActionItem("Collected fire core.");
        });

        _output.Setup(o => o.Display())
            .Callback(() => Assert.AreEqual(0, _player.ActionItems.Count));

        CollectRemainingRewards();

        VerifyActionItemsDisplayed(
            "Existing combat message.",
            "Collected boss gold.",
            "Collected fire essence.",
            "Collected fire core.");

        _output.Verify(o => o.WriteLine(), Times.Once());
        _output.VerifyNoOtherCalls();

        VerifyRemainingRewards();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_ActionItemsDisplayedInOriginalOrder(bool dungeonMode)
    {
        Start(dungeonMode);

        _player.AddActionItem("Existing combat message.");

        ArrangeRemainingRewards(() =>
        {
            _player.AddActionItem("Collected gold.");
            _player.AddActionItem("Collected essence.");
            _player.AddActionItem("Collected core.");
        });

        CollectRemainingRewards();

        var messages = _output.Invocations
            .Where(i => i.Method.Name == nameof(IOutputManager.WriteLine) &&
                        i.Arguments is [_, ConsoleColor.Magenta])
            .Select(i => (string)i.Arguments[0])
            .ToArray();

        CollectionAssert.AreEqual(
            new[]
            {
                "Existing combat message.",
                "Collected gold.",
                "Collected essence.",
                "Collected core."
            },
            messages);

        VerifyActionItemsDisplayed(
            "Existing combat message.",
            "Collected gold.",
            "Collected essence.",
            "Collected core.");

        _output.Verify(o => o.WriteLine(), Times.Once());
        _output.VerifyNoOtherCalls();

        VerifyRemainingRewards();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_RepeatedCalls_DoNotReplayClearedActionItems(bool dungeonMode)
    {
        Start(dungeonMode);

        var attempts = 0;

        ArrangeRemainingRewards(() =>
        {
            if (++attempts == 1)
            {
                _player.AddActionItem("Collected boss gold.");
                _player.AddActionItem("Collected fire essence.");
            }
            else
            {
                Assert.AreEqual(0, _player.ActionItems.Count);
            }
        });

        CollectRemainingRewards();
        CollectRemainingRewards();
        CollectRemainingRewards();

        Assert.AreEqual(3, attempts);
        Assert.AreEqual(0, _player.ActionItems.Count);

        _output.Verify(o => o.WriteLine("Collected boss gold.", ConsoleColor.Magenta), Times.Once());
        _output.Verify(o => o.WriteLine("Collected fire essence.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.WriteLine(), Times.Once());
        _output.Verify(o => o.Display(), Times.Exactly(3));

        _output.VerifyNoOtherCalls();

        VerifyRemainingRewards(3);
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_ServiceChangesMonsterCollection_DoesNotInterfereWithCleanup(bool dungeonMode)
    {
        Start(dungeonMode);

        var first = AddMonster("First Goblin");
        var second = AddMonster("Second Goblin", room: _otherRoom);

        ArrangeRemainingRewards(() =>
        {
            first.IngredientsLooted = true;
            first.TreasureLooted = true;

            second.IngredientsLooted = true;
            second.TreasureLooted = true;

            _room.Monsters.RemoveAll(m => ReferenceEquals(m, first));
            _otherRoom.Monsters.RemoveAll(m => ReferenceEquals(m, second));

            _explorationMonsters.Clear();

            _player.AddActionItem("Collected first reward.");
            _player.AddActionItem("Collected second reward.");
        });

        CollectRemainingRewards();

        Assert.AreEqual(0, _explorationMonsters.Count);
        Assert.AreEqual(0, _room.Monsters.Count);
        Assert.AreEqual(0, _otherRoom.Monsters.Count);

        Assert.AreSame(_room, _player.CurrentRoom);

        VerifyActionItemsDisplayed("Collected first reward.", "Collected second reward.");

        VerifyRemainingRewards();
    }

    #endregion

    #region Remaining reward collection exception regressions

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_ServiceThrowsWithoutActionItems_PropagatesAndFlushesOutput(bool dungeonMode)
    {
        Start(dungeonMode);

        var error = new InvalidOperationException("Remaining reward collection failed.");

        ArrangeRemainingRewards(() => throw error);

        var exception = Assert.ThrowsException<InvalidOperationException>(CollectRemainingRewards);

        Assert.AreSame(error, exception);

        Assert.AreEqual(0, _player.ActionItems.Count);

        _output.Verify(o => o.Display(), Times.Once());
        _output.VerifyNoOtherCalls();

        VerifyRemainingRewards();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_UnexpectedException_DisplaysCommittedRewardsAndPropagates(bool dungeonMode)
    {
        Start(dungeonMode);

        _player.AddActionItem("Existing combat message.");

        var error = new InvalidOperationException("Ingredient lookup failed.");

        ArrangeRemainingRewards(() =>
        {
            _player.AddActionItem("Collected boss gold.");

            throw error;
        });

        _output.Setup(o => o.Display())
            .Callback(() => Assert.AreEqual(0, _player.ActionItems.Count));

        var exception = Assert.ThrowsException<InvalidOperationException>(CollectRemainingRewards);

        Assert.AreSame(error, exception);

        VerifyActionItemsDisplayed(
            "Existing combat message.",
            "Collected boss gold.");

        _output.Verify(o => o.WriteLine(), Times.Once());

        _output.Verify(o => o.WriteLine(It.IsAny<string>(), ConsoleColor.Red), Times.Never());

        _output.VerifyNoOtherCalls();

        Assert.AreEqual(ExplorationStatus.Running,
            _dungeon?.Status ?? _adventure!.Status);

        VerifyRemainingRewards();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_TreasureException_PropagatesRatherThanSwallowingFailure(bool dungeonMode)
    {
        Start(dungeonMode);

        var error = new TreasureException("Reward collection failed.");

        ArrangeRemainingRewards(() =>
        {
            _player.AddActionItem("Previously committed reward.");

            throw error;
        });

        var exception = Assert.ThrowsException<TreasureException>(CollectRemainingRewards);

        Assert.AreSame(error, exception);

        VerifyActionItemsDisplayed("Previously committed reward.");

        // Unlike Examine(), automatic collection does not handle
        // the exception as a recoverable interactive treasure error.
        _output.Verify(o => o.WriteLine(It.IsAny<string>(), ConsoleColor.Red), Times.Never());

        _output.Verify(o => o.WriteLine(), Times.Once());
        _output.VerifyNoOtherCalls();

        Assert.AreEqual(ExplorationStatus.Running,
            _dungeon?.Status ?? _adventure!.Status);

        VerifyRemainingRewards();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_OverflowException_DisplaysPendingRewardsAndPropagates(bool dungeonMode)
    {
        Start(dungeonMode);

        var error = new OverflowException("Ingredient quantity overflow.");

        ArrangeRemainingRewards(() =>
        {
            _player.AddActionItem("Collected boss gold.");

            throw error;
        });

        var exception = Assert.ThrowsException<OverflowException>(CollectRemainingRewards);

        Assert.AreSame(error, exception);

        VerifyActionItemsDisplayed("Collected boss gold.");

        _output.Verify(o => o.WriteLine(), Times.Once());
        _output.VerifyNoOtherCalls();

        VerifyRemainingRewards();
    }

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CollectRemainingRewards_FailureThenRetry_DoesNotReplayPreviouslyDisplayedRewards(bool dungeonMode)
    {
        Start(dungeonMode);

        var error = new InvalidOperationException("Ingredient retrieval failed.");

        var attempts = 0;

        ArrangeRemainingRewards(() =>
        {
            if (++attempts == 1)
            {
                _player.AddActionItem("Collected boss gold.");

                throw error;
            }

            // Previously displayed feedback must have been cleared.
            Assert.AreEqual(0, _player.ActionItems.Count);

            _player.AddActionItem("Collected outstanding ingredients.");
        });

        var exception = Assert.ThrowsException<InvalidOperationException>(CollectRemainingRewards);

        Assert.AreSame(error, exception);
        Assert.AreEqual(0, _player.ActionItems.Count);

        _output.Verify(o => o.WriteLine("Collected boss gold.", ConsoleColor.Magenta), Times.Once());
        _output.Verify(o => o.Display(), Times.Once());

        // Retry after the underlying service failure is resolved.
        CollectRemainingRewards();

        Assert.AreEqual(2, attempts);
        Assert.AreEqual(0, _player.ActionItems.Count);

        _output.Verify(o => o.WriteLine("Collected boss gold.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.WriteLine("Collected outstanding ingredients.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.WriteLine(), Times.Exactly(2));
        _output.Verify(o => o.Display(), Times.Exactly(2));

        _output.VerifyNoOtherCalls();

        VerifyRemainingRewards(2);
    }

    #endregion

    #region Shared loot feedback regressions

    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Examine_FollowedByRemainingRewardCollection_DoesNotReplayExaminationFeedback(bool dungeonMode)
    {
        Start(dungeonMode);

        var monster = AddMonster();

        Select(monster);

        ArrangeLoot(monster, () => { _player.AddActionItem("Collected physical treasure."); });

        ArrangeRemainingRewards(() =>
        {
            Assert.AreEqual(0, _player.ActionItems.Count);

            _player.AddActionItem("Collected remaining ingredients.");
        });

        Examine();

        Assert.AreEqual(0, _player.ActionItems.Count);

        // Isolate automatic collection from the interactive calls.
        _input.Invocations.Clear();
        _io.Invocations.Clear();

        CollectRemainingRewards();

        Assert.AreEqual(0, _player.ActionItems.Count);

        _output.Verify(o => o.WriteLine("Collected physical treasure.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.WriteLine("Collected remaining ingredients.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.Display(), Times.Exactly(2));

        _input.VerifyNoOtherCalls();
        _io.VerifyGet(i => i.InputManager, Times.Never());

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
    public void CollectRemainingRewards_FollowedByExamination_DoesNotReplayAutomaticRewardFeedback(bool dungeonMode)
    {
        Start(dungeonMode);

        var monster = AddMonster();

        ArrangeRemainingRewards(() => { _player.AddActionItem("Collected automatic rewards."); });

        Select(monster);

        ArrangeLoot(monster, () =>
        {
            Assert.AreEqual(0, _player.ActionItems.Count);

            _player.AddActionItem("Collected remaining treasure.");
        });

        CollectRemainingRewards();

        Assert.AreEqual(0, _player.ActionItems.Count);

        _input.VerifyNoOtherCalls();

        Examine();

        Assert.AreEqual(0, _player.ActionItems.Count);

        _output.Verify(o => o.WriteLine("Collected automatic rewards.", ConsoleColor.Magenta), Times.Once());

        _output.Verify(o => o.WriteLine("Collected remaining treasure.", ConsoleColor.Magenta), Times.Once());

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

    #endregion
}