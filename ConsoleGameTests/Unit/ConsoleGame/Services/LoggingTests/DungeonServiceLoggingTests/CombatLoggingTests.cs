using ConsoleGame.Factories.Interfaces;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Helpers.Interfaces;
using ConsoleGame.Managers.Interfaces;
using ConsoleGame.Menus;
using ConsoleGame.Models;
using ConsoleGame.Models.Characters;
using ConsoleGame.Services;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.ModelCreationHelper;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests.DungeonServiceLoggingTests;

[TestClass]
public class CombatLoggingTests
{
    private const int Level = 10;
    private const string RoomMenu = "\n=== Room Actions ===";
    private const string Fight = "Fight Monsters";
    private const string QuitLabel = "0. Return to Main Menu";
    private const string Victory = "\nYou have defeated all the monsters in the room!";
    private const string Continue = "You are now free to continue exploring.";
    private const string Cleared = "You have cleared the dungeon of monsters. Congratulations!";
    private const string Pause = "\nPress any key to continue...";
    private const string Death = "You have died! Your dungeon expedition is over.";
    private const string Saved = "Your character progress has been saved.";
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<IDungeonFactory> _factory = null!;
    private Mock<IDungeonConfigurationHelper> _configuration = null!;
    private Mock<ILogger<DungeonService>> _logger = null!;
    private DungeonService _service = null!;
    private Player _player = null!;
    private Dungeon _dungeon = null!;
    private Room _entrance = null!;
    private Room _north = null!;
    private Room _east = null!;
    private readonly Queue<string> _roomActions = new();
    private readonly Queue<int> _combatActions = new();
    private readonly List<string[]> _roomMenus = [];
    private Action<string>? _beforeRoomAction;
    private Action? _beforeCombatAction;
    private int _combatReads;

    private static IRandomProvider FixedRandom()
    {
        var mock = new Mock<IRandomProvider>();
        mock.Setup(r => r.NextDouble()).Returns(0.99);
        mock.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        mock.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int _) => min);
        return mock.Object;
    }

    private static Weapon GiveWeapon(Player player)
    {
        var weapon = new Weapon(FixedRandom())
        {
            Name = "Dungeon Test Sword", Description = "Combat fixture", ItemType = "Weapon",
            AttackPower = 100, DamageType = DamageType.Martial, RequiredLevel = 1,
            Durability = Item.MAX_DURABILITY, Weight = 1m, Value = 25m
        };
        player.Inventory.AddItem(weapon);
        player.Equip(weapon);
        return weapon;
    }

    private CombatHelper BuildCombat(EquipmentHelper equipment) => new(
        _input.Object, _output.Object,
        new CombatItemHelper(equipment, new CombatConsumableHelper(_input.Object, _output.Object,
            NullLogger<CombatConsumableHelper>.Instance)),
        new CombatRoundCoordinator(new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance),
            NullLogger<CombatRoundCoordinator>.Instance, NullLogger<DamageResolver>.Instance),
        new CombatDisplayHelper(new CombatActionDisplayHelper(_output.Object),
            new CombatMenuDisplayHelper(_output.Object)),
        new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance), NullLogger<CombatHelper>.Instance);

    private void InitMocks()
    {
        _input = new Mock<IInputManager>(MockBehavior.Strict);
        _output = new Mock<IOutputManager>();
        _factory = new Mock<IDungeonFactory>(MockBehavior.Strict);
        _configuration = new Mock<IDungeonConfigurationHelper>(MockBehavior.Strict);
        _logger = new Mock<ILogger<DungeonService>>();
        _logger.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);
    }

    private IIoManager BuildIo()
    {
        var io = new Mock<IIoManager>(MockBehavior.Strict);
        io.SetupGet(i => i.InputManager).Returns(_input.Object);
        io.SetupGet(i => i.OutputManager).Returns(_output.Object);
        return io.Object;
    }

    private void ArrangeDungeon(int level)
    {
        _entrance = new Room("Entrance", "The dungeon entrance.");
        _north = new Room("North Room", "Combat chamber.");
        _east = new Room("East Room", "Another chamber.");
        _entrance.North = _north;
        _north.South = _entrance;
        _north.East = _east;
        _east.West = _north;
        var config = new DungeonConfiguration(level, MythosType.Olympian, null,
            DungeonSize.Small, DungeonBalance.Balanced);
        _dungeon = new Dungeon(FixedRandom());
        _dungeon.SetParameters(config.Level, config.Size, config.Balance, config.Mythos, config.Family);
        _dungeon.Rooms = [_entrance, _north, _east];
        _dungeon.Monsters = [];
        _dungeon.Merchant = new Merchant(Mock.Of<IItemFactory>());

        _configuration.Setup(c => c.EstablishDungeonConfiguration(It.IsAny<IPlayer>()))
            .Returns((IPlayer player) =>
            {
                _player = (Player)player;
                return config;
            });
        _configuration.Setup(c => c.ConfirmDungeonConfiguration(config)).Returns(true);
        _factory.Setup(f => f.CreateDungeon(config.Level, config.Size, config.Balance,
            It.IsAny<MonsterScalingProfile>(), config.Mythos, config.Family)).Returns(_dungeon);
        Assert.IsTrue(_service.SetUpDungeon());
        Assert.AreSame(_entrance, _player.CurrentRoom);

        _input.Reset();
        _output.Invocations.Clear();
        _logger.Invocations.Clear();
        _factory.Invocations.Clear();
        _configuration.Invocations.Clear();
        _roomActions.Clear();
        _combatActions.Clear();
        _roomMenus.Clear();
        _beforeRoomAction = null;
        _beforeCombatAction = null;
        _combatReads = 0;

        // Room menus allow Back; the basic combat menu does not.
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), true)).Returns((int count, bool _) => ReadRoomChoice(count));
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), false)).Returns((int count, bool _) =>
        {
            _combatReads++;
            _beforeCombatAction?.Invoke();
            Assert.IsTrue(_combatActions.Count > 0, "Unexpected combat menu request.");
            var selection = _combatActions.Dequeue();
            Assert.IsTrue(selection >= 1 && selection <= count);
            return selection;
        });
        _input.Setup(i => i.ConfirmAction("making a follow-up attack")).Returns(false);
        _input.Setup(i => i.ReadKey()).Returns(new ConsoleKeyInfo(' ', ConsoleKey.Spacebar, false, false, false));
    }

    private int ReadRoomChoice(int count)
    {
        var lines = _output.Invocations.Where(i => i.Method.Name == nameof(IOutputManager.WriteLine))
            .Select(i => i.Arguments.FirstOrDefault()).OfType<string>().ToArray();
        var start = Array.FindLastIndex(lines, line => line == RoomMenu);
        Assert.IsTrue(start >= 0, "Room menu was not displayed.");
        var options = lines.Skip(start + 1).ToArray();
        _roomMenus.Add(options);
        Assert.IsTrue(_roomActions.Count > 0, "Unexpected room menu request.");
        var action = _roomActions.Dequeue();
        _beforeRoomAction?.Invoke(action);
        if (action == QuitLabel)
        {
            CollectionAssert.Contains(options, QuitLabel);
            return 0;
        }

        var matches = Enumerable.Range(1, count)
            .Where(index => options.Contains($"{index}. {action}")).ToArray();
        Assert.AreEqual(1, matches.Length, $"Expected one room option: {action}");
        return matches.Single();
    }

    private void RoomActions(params string[] actions)
    {
        foreach (var action in actions)
            _roomActions.Enqueue(action);
    }

    private void CombatActions(params int[] actions)
    {
        foreach (var action in actions)
            _combatActions.Enqueue(action);
    }

    private void Enter()
    {
        _service.EnterDungeon();
        Assert.AreEqual(0, _roomActions.Count, "Unused room actions.");
        Assert.AreEqual(0, _combatActions.Count, "Unused combat actions.");
        _factory.VerifyNoOtherCalls();
        _configuration.VerifyNoOtherCalls();
    }

    private Monster AddMonster(Room room, string name = "Goblin", int health = 1, bool fullyLooted = false)
    {
        var monster = new Monster(FixedRandom())
        {
            Name = name, Level = Level, CurrentHealth = health, MaxHealth = Math.Max(1, health),
            AggressionLevel = 1, AttackPower = 1, DefensePower = 0, Resistance = 0,
            DodgeChance = 0, DamageType = DamageType.Martial, Skills = [],
            Strategy = new DefaultStrategy(), IngredientsLooted = fullyLooted, TreasureLooted = fullyLooted,
            Room = room
        };
        room.Monsters.Add(monster);
        _dungeon.Monsters.Add(monster);
        return monster;
    }

    private void SelectTargets(params Monster[] targets)
    {
        var queue = new Queue<Monster>(targets);
        _input.Setup(i => i.Selector(It.IsAny<List<Monster>>(), It.IsAny<Func<Monster, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Monster, ConsoleColor>?>()))
            .Returns((List<Monster> offered, Func<Monster, string> _, string _, Func<Monster, ConsoleColor>? _) =>
            {
                Assert.IsTrue(queue.Count > 0, "Unexpected target selection.");
                Assert.IsTrue(offered.All(m => ReferenceEquals(m.Room, _north) && m.CurrentHealth > 0),
                    "Only living monsters in the current room may be offered.");
                var target = queue.Dequeue();
                Assert.IsTrue(offered.Any(m => ReferenceEquals(m, target)));
                return target;
            });
    }

    private void LethalPlayerEffect()
    {
        _player.CurrentHealth = 1;
        _player.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.ElementalDamageOverTime,
            new ElementalDamageOverTimeEffectKey(ElementType.Fire), 1000, 3));
    }

    private void AssertPresent(Room room, Monster monster)
    {
        Assert.IsTrue(room.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsTrue(_dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    private void AssertRemoved(Room room, Monster monster)
    {
        Assert.IsFalse(room.Monsters.Any(m => ReferenceEquals(m, monster)));
        Assert.IsFalse(_dungeon.Monsters.Any(m => ReferenceEquals(m, monster)));
    }

    private void AssertMessage(string message, ConsoleColor color, int count = 1)
        => _output.Verify(o => o.WriteLine(message, color), Times.Exactly(count));

    private void AssertNoVictory()
    {
        AssertMessage(Victory, ConsoleColor.Green, 0);
        AssertMessage(Continue, ConsoleColor.Cyan, 0);
        AssertMessage(Cleared, ConsoleColor.Green, 0);
        AssertMessage(Saved, ConsoleColor.Cyan, 0);
    }
    private Mock<IPlayerDao> _players = null!;
    private Mock<IRoomNavigationService> _navigation = null!;
    private Mock<IRoomNavigationHelper> _roomHelper = null!;
    private DungeonSession? _cleanedSession;
    private readonly List<Room> _displayedRooms = [];

    [TestInitialize]
    public void Initialize()
    {
        InitMocks();
        _players = new Mock<IPlayerDao>(MockBehavior.Strict);
        var archetypes = new Mock<IArchetypeDao>(MockBehavior.Strict);
        var scaling = new Mock<IMonsterScalingProfileService>(MockBehavior.Strict);
        scaling.Setup(s => s.CreateProfile(It.IsAny<Player>())).Returns(new MonsterScalingProfile(20M, 60));
        _navigation = new Mock<IRoomNavigationService>(MockBehavior.Strict);
        _roomHelper = new Mock<IRoomNavigationHelper>(MockBehavior.Strict);
        _roomHelper.Setup(h => h.DisplayCurrentRoom(It.IsAny<Room>())).Callback<Room>(room => _displayedRooms.Add(room));
        _roomHelper.Setup(h => h.DisplayEntrance(It.IsAny<string>()));
        // Observe the orchestration boundary without duplicating eligibility rules.
        var actualCleanup = new RoomNavigationService(NullLogger<RoomNavigationService>.Instance);
        _navigation.Setup(n => n.CleanUpDeadMonsters(It.IsAny<DungeonSession>()))
            .Callback<DungeonSession>(session =>
            {
                _cleanedSession = session;
                Assert.AreSame(_player, session.Player);
                Assert.AreSame(_dungeon, session.Dungeon);
                actualCleanup.CleanUpDeadMonsters(session);
            });

        var recipes = new Mock<IRecipeDao>(MockBehavior.Strict);
        var craftingService = new Mock<ICraftingService>(MockBehavior.Strict);
        var playerHelper = new PlayerHelper(_input.Object, _output.Object, _players.Object,
            archetypes.Object, NullLogger<PlayerHelper>.Instance);
        var merchant = new MerchantHelper(_input.Object, _output.Object, FixedRandom(),
            recipes.Object, NullLogger<MerchantHelper>.Instance);
        var crafting = new CraftingHelper(_output.Object, _input.Object, recipes.Object,
            craftingService.Object, new RecipeMenu(recipes.Object, _input.Object, _output.Object));
        var equipment = new EquipmentHelper(_input.Object, _output.Object, NullLogger<EquipmentHelper>.Instance);
        _service = new DungeonService(BuildIo(), playerHelper, scaling.Object, _factory.Object,
            _configuration.Object, _navigation.Object, _roomHelper.Object, merchant, crafting,
            equipment, BuildCombat(equipment), _logger.Object);

        var definition = CreateArchetype("Dungeon Warrior", ArchetypeType.Martial, 30);
        definition.Id = 7;
        definition.IsCore = true;
        var player = new Player(FixedRandom())
        {
            Id = 42, Name = "Dungeon Combat Hero", ArchetypeId = definition.Id,
            Archetype = definition.CreateRuntimeArchetype(1)
        };
        player.Initialize();
        while (player.Level < Level) player.LevelUp();
        player.Inventory.Id = 34;
        GiveWeapon(player);
        _players.Setup(p => p.GetAllPlayers()).Returns([player]);
        _players.Setup(p => p.GetPlayerByIdNoTracking(player.Id)).Returns(player);
        _input.Setup(i => i.ReadMenuChoice(2, true)).Returns(2);
        _input.Setup(i => i.Selector(It.IsAny<List<Player>>(), It.IsAny<Func<Player, string>>(),
            It.IsAny<string>(), It.IsAny<Func<Player, ConsoleColor>?>())).Returns(player);
        ArrangeDungeon(Level);
        _players.Invocations.Clear();
        _navigation.Invocations.Clear();
        _roomHelper.Invocations.Clear();
        _displayedRooms.Clear();
        _cleanedSession = null;
        // Combat unit tests start from a non-entrance room; movement has its own suite.
        _player.CurrentRoom = _north;
    }

    private void VerifyCleanup(int count = 1)
    {
        _navigation.Verify(n => n.CleanUpDeadMonsters(It.IsAny<DungeonSession>()), Times.Exactly(count));
        _navigation.VerifyNoOtherCalls();
    }

    private void VerifyNoPersistence()
    {
        _players.Verify(p => p.SavePlayerState(It.IsAny<Player>()), Times.Never);
        _players.VerifyNoOtherCalls();
    }

    private const string AttackStart = "Player {PlayerName} initiated combat in room {RoomName} in dungeon {DungeonLevel}. Player ID: {PlayerId}, Current health: {CurrentHealth}, Living monsters: {MonsterCount}";
    private const string Participant = "Monster {MonsterName} participating in combat against player {PlayerName} in room {RoomName}. Monster level: {MonsterLevel}, Current health: {CurrentHealth}";
    private const string AttackEnd = "Combat ended for player {PlayerName} in room {RoomName} in dungeon {DungeonLevel}. Health before: {HealthBefore}, Health after: {HealthAfter}, Defeated monsters: {DefeatedMonsterCount}, Surviving monsters: {SurvivingMonsterCount}";
    private const string Skipped = "Combat skipped for player {PlayerName}: No living monsters remain in room {RoomName} in dungeon {DungeonLevel}.";
    private const string RoomVictory = "Player {PlayerName} defeated all monsters in room {RoomName} in dungeon {DungeonLevel}. Player ID: {PlayerId}, Current health: {CurrentHealth}";
    private const string DungeonCleared = "Player {PlayerName} cleared dungeon {DungeonLevel} of all monsters. Player ID: {PlayerId}, Player level: {PlayerLevel}, Current health: {CurrentHealth}";
    private const string CombatDeath = "Player {PlayerName} died during combat in room {RoomName} in dungeon {DungeonLevel}. Player ID: {PlayerId}, Defeated monsters: {DefeatedMonsterCount}, Surviving monsters: {SurvivingMonsterCount}";
    private const string SessionEnd = "Game session ended for player {PlayerName}. Player ID: {PlayerId}, Session status: {SessionStatus}, Dungeon: {DungeonLevel}, Player level: {PlayerLevel}, Current health: {CurrentHealth}";

    private sealed record LogEntry(LogLevel Level, Dictionary<string, object?> State, Exception? Error)
    {
        public string Template => (string)State["{OriginalFormat}"]!;
    }

    private List<LogEntry> Logs() => _logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i => new LogEntry((LogLevel)i.Arguments[0],
            ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value),
            (Exception?)i.Arguments[3])).ToList();

    private void Check(LogLevel level, string template, int count = 1, params (string Key, object? Value)[] values)
    {
        var logs = Logs().Where(l => l.Template == template &&
            values.All(p => l.State.TryGetValue(p.Key, out var value) && Equals(p.Value, value))).ToList();
        Assert.AreEqual(count, logs.Count, template);
        foreach (var log in logs)
        {
            Assert.AreEqual(level, log.Level, template);
            Assert.IsNull(log.Error);
        }
    }

    private void Order(params string[] templates)
    {
        var logs = Logs();
        var index = -1;
        foreach (var template in templates)
        {
            index = logs.FindIndex(index + 1, l => l.Template == template);
            Assert.IsTrue(index >= 0, $"Missing or out-of-order event: {template}");
        }
    }

    [TestMethod]
    public void EnterDungeon_Attack_LogsRuntimePlayerAndEncounterContext()
    {
        var monster = AddMonster(_north, "Target", fullyLooted: true);
        AddMonster(_north, "Corpse", health: 0);
        AddMonster(_east, "Elsewhere", health: 10);
        var health = _player.CurrentHealth;
        RoomActions(Fight, QuitLabel);
        CombatActions(1);

        Enter();

        Check(LogLevel.Debug, AttackStart, 1, ("PlayerName", _player.Name), ("PlayerId", _player.Id),
            ("RoomName", _north.Name), ("DungeonLevel", _dungeon.Level), ("CurrentHealth", health),
            ("MonsterCount", 1));
        Check(LogLevel.Trace, Participant, 1, ("MonsterName", monster.Name), ("RoomName", _north.Name),
            ("MonsterLevel", monster.Level), ("CurrentHealth", 1), ("PlayerName", _player.Name));
        Check(LogLevel.Trace, Participant, 1);
        Order(AttackStart, Participant, AttackEnd, RoomVictory, SessionEnd);
    }

    [TestMethod]
    public void EnterDungeon_AttackMultipleMonsters_LogsAccurateOutcomeCounts()
    {
        var first = AddMonster(_north, "First", fullyLooted: true);
        var second = AddMonster(_north, "Second", fullyLooted: true);
        AddMonster(_east, "Elsewhere", health: 20);
        var healthBefore = _player.CurrentHealth;
        SelectTargets(first);
        RoomActions(Fight, QuitLabel);
        CombatActions(1, 1);

        Enter();

        Check(LogLevel.Trace, Participant, 2);
        Check(LogLevel.Debug, AttackEnd, 1, ("PlayerName", _player.Name), ("RoomName", _north.Name),
            ("DungeonLevel", Level), ("HealthBefore", healthBefore), ("HealthAfter", _player.CurrentHealth),
            ("DefeatedMonsterCount", 2), ("SurvivingMonsterCount", 0));
        AssertRemoved(_north, first);
        AssertRemoved(_north, second);
        VerifyCleanup();
    }

    [TestMethod]
    public void EnterDungeon_AttackTraceDisabled_SuppressesParticipantsOnly()
    {
        _logger.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(false);
        AddMonster(_north, fullyLooted: true);
        RoomActions(Fight, QuitLabel);
        CombatActions(1);

        Enter();

        Check(LogLevel.Trace, Participant, 0);
        Check(LogLevel.Debug, AttackStart);
        Check(LogLevel.Debug, AttackEnd);
        Check(LogLevel.Information, RoomVictory);
        Check(LogLevel.Information, DungeonCleared);
        Order(AttackStart, AttackEnd, RoomVictory, DungeonCleared, SessionEnd);
    }

    [TestMethod]
    public void EnterDungeon_AttackLastMonster_LogsRoomVictoryThenDungeonClearExactlyOnce()
    {
        AddMonster(_north, fullyLooted: true);
        RoomActions(Fight, QuitLabel);
        CombatActions(1);

        Enter();

        Check(LogLevel.Information, RoomVictory, 1, ("PlayerName", _player.Name), ("PlayerId", _player.Id),
            ("RoomName", _north.Name), ("DungeonLevel", Level), ("CurrentHealth", _player.CurrentHealth));
        Check(LogLevel.Information, DungeonCleared, 1, ("PlayerName", _player.Name), ("PlayerId", _player.Id),
            ("DungeonLevel", Level), ("PlayerLevel", Level), ("CurrentHealth", _player.CurrentHealth));
        Check(LogLevel.Information, SessionEnd, 1, ("SessionStatus", ExplorationStatus.Quit));
        Order(AttackStart, AttackEnd, RoomVictory, DungeonCleared, SessionEnd);
        VerifyNoPersistence();
    }

    [TestMethod]
    public void EnterDungeon_AttackRoomVictoryWithOtherLivingMonsters_DoesNotLogDungeonClear()
    {
        AddMonster(_north, fullyLooted: true);
        AddMonster(_east, "Other", health: 100);
        RoomActions(Fight, QuitLabel);
        CombatActions(1);

        Enter();

        Check(LogLevel.Information, RoomVictory);
        Check(LogLevel.Information, DungeonCleared, 0);
        Check(LogLevel.Debug, CombatDeath, 0);
        Order(AttackStart, AttackEnd, RoomVictory, SessionEnd);
    }

    [TestMethod]
    public void EnterDungeon_CombatDeath_LogsOutcomeBeforeTerminalSessionStatus()
    {
        AddMonster(_north, health: 100);
        LethalPlayerEffect();
        RoomActions(Fight);

        Enter();

        Check(LogLevel.Debug, AttackEnd, 1, ("HealthBefore", 1), ("HealthAfter", _player.CurrentHealth),
            ("DefeatedMonsterCount", 0), ("SurvivingMonsterCount", 1));
        Check(LogLevel.Debug, CombatDeath, 1, ("PlayerName", _player.Name), ("PlayerId", _player.Id),
            ("RoomName", _north.Name), ("DungeonLevel", Level), ("DefeatedMonsterCount", 0),
            ("SurvivingMonsterCount", 1));
        Check(LogLevel.Information, SessionEnd, 1, ("SessionStatus", ExplorationStatus.PlayerDead));
        Check(LogLevel.Information, RoomVictory, 0);
        Check(LogLevel.Information, DungeonCleared, 0);
        Order(AttackStart, AttackEnd, CombatDeath, SessionEnd);
        VerifyCleanup();
        VerifyNoPersistence();
    }

    [TestMethod]
    public void EnterDungeon_StaleAttackWithNoTargets_LogsSkipWithoutOutcomeOrCleanup()
    {
        var monster = AddMonster(_north);
        AddMonster(_east, "Other", health: 20);
        _beforeRoomAction = action => { if (action == Fight) monster.CurrentHealth = 0; };
        RoomActions(Fight, QuitLabel);

        Enter();

        Check(LogLevel.Debug, AttackStart, 1, ("MonsterCount", 0));
        Check(LogLevel.Debug, Skipped, 1, ("RoomName", _north.Name), ("DungeonLevel", Level));
        Check(LogLevel.Trace, Participant, 0);
        Check(LogLevel.Debug, AttackEnd, 0);
        Check(LogLevel.Information, RoomVictory, 0);
        Check(LogLevel.Information, DungeonCleared, 0);
        Order(AttackStart, Skipped, SessionEnd);
        VerifyCleanup(0);
    }

    [TestMethod]
    public void EnterDungeon_CombatException_DoesNotLogSuccessfulOutcome()
    {
        var error = new InvalidOperationException("Combat input unavailable.");
        AddMonster(_north, health: 100);
        RoomActions(Fight);
        _beforeCombatAction = () => throw error;

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        Check(LogLevel.Debug, AttackStart);
        Check(LogLevel.Debug, AttackEnd, 0);
        Check(LogLevel.Information, RoomVictory, 0);
        Check(LogLevel.Information, DungeonCleared, 0);
        Check(LogLevel.Debug, CombatDeath, 0);
        Check(LogLevel.Information, SessionEnd, 0);
        VerifyCleanup(0);
        VerifyNoPersistence();
    }

    [TestMethod]
    public void EnterDungeon_AttackOutcomeLoggedBeforeCleanup_VictoryLoggedAfterCleanup()
    {
        var monster = AddMonster(_north, fullyLooted: true);
        RoomActions(Fight, QuitLabel);
        CombatActions(1);
        _logger.Setup(l => l.Log(It.IsAny<LogLevel>(), It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(),
            It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()))
            .Callback(new InvocationAction(invocation =>
            {
                var fields = ((IEnumerable<KeyValuePair<string, object?>>)invocation.Arguments[2])
                    .ToDictionary(p => p.Key, p => p.Value);
                var template = fields["{OriginalFormat}"] as string;
                if (template == AttackEnd)
                {
                    Assert.IsTrue(monster.CurrentHealth <= 0);
                    AssertPresent(_north, monster);
                    Assert.IsNull(_cleanedSession);
                }
                if (template == RoomVictory)
                {
                    AssertRemoved(_north, monster);
                    Assert.IsNotNull(_cleanedSession);
                }
            }));

        Enter();

        Order(AttackEnd, RoomVictory, DungeonCleared);
        VerifyCleanup();
    }
    [TestMethod]
    public void EnterDungeon_CleanupFailure_LogsCombatOutcomeButNotRoomVictory()
    {
        var monster = AddMonster(_north, fullyLooted: true);
        var error = new InvalidOperationException("Cleanup failed.");
        _navigation.Setup(n => n.CleanUpDeadMonsters(It.IsAny<DungeonSession>())).Throws(error);
        RoomActions(Fight);
        CombatActions(1);

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.EnterDungeon()));

        Check(LogLevel.Debug, AttackStart);
        Check(LogLevel.Debug, AttackEnd, 1, ("DefeatedMonsterCount", 1), ("SurvivingMonsterCount", 0));
        Check(LogLevel.Information, RoomVictory, 0);
        Check(LogLevel.Information, DungeonCleared, 0);
        Check(LogLevel.Information, SessionEnd, 0);
        AssertPresent(_north, monster);
        Order(AttackStart, AttackEnd);
        VerifyCleanup();
        VerifyNoPersistence();
    }
}