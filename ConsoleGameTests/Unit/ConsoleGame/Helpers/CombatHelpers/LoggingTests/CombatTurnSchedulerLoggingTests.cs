using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers.LoggingTests;

[TestClass]
public class CombatTurnSchedulerLoggingTests
{
    private Mock<ILogger<CombatTurnScheduler>> _loggerMock = null!;
    private CombatTurnScheduler _scheduler = null!;

    private const string Attempt = "Scheduling combat turns for player {PlayerName}. Monsters present: {MonsterCount}";
    private const string PlayerSnapshot = "Captured round-start Speed for player {PlayerName}: {PlayerSpeed}";
    private const string MonsterSnapshot = "Captured round-start Speed for monster {MonsterName}: {MonsterSpeed}. Original index: {OriginalIndex}";
    private const string Exclusion = "Excluding defeated monster {MonsterName} from turn scheduling. Health: {CurrentHealth}, Original index: {OriginalIndex}";
    private const string Skipped = "Skipping combat turn scheduling for player {PlayerName}: No living monsters remain.";
    private const string Tie = "Player {PlayerName} wins Speed tie against monster {MonsterName}. Effective Speed: {Speed}";
    private const string PlayerPosition = "Scheduled player {PlayerName} at turn position {TurnPosition}. Effective Speed: {PlayerSpeed}";
    private const string PlayerLast = "Scheduled player {PlayerName} last at turn position {TurnPosition}. Effective Speed: {PlayerSpeed}";
    private const string MonsterPosition = "Scheduled monster {MonsterName} at turn position {TurnPosition}. Effective Speed: {MonsterSpeed}, Original index: {OriginalIndex}";
    private const string Order = "Combat turn order for player {PlayerName}: {TurnOrder}";
    private const string Completed = "Completed combat turn scheduling for player {PlayerName}. Living monsters: {LivingMonsterCount}, Excluded monsters: {ExcludedMonsterCount}, Scheduled turns: {TurnCount}";

    [TestInitialize]
    public void Setup()
    {
        _loggerMock = new Mock<ILogger<CombatTurnScheduler>>();
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Debug)).Returns(true);
        _scheduler = new CombatTurnScheduler(_loggerMock.Object);
    }

    private static Player CreatePlayer(int speed = 5) => new() { Name = "Hero", Archetype = new Archetype { Speed = speed } };

    private static Monster CreateMonster(string name, int speed, int health = 100) => new() { Name = name, AggressionLevel = speed, MaxHealth = 100, CurrentHealth = health };

    private List<(LogLevel Level, Dictionary<string, object?> Properties)> GetLogs() => _loggerMock.Invocations
        .Where(i => i.Method.Name == nameof(ILogger.Log))
        .Select(i => ((LogLevel)i.Arguments[0], ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value)))
        .ToList();

    private List<(LogLevel Level, Dictionary<string, object?> Properties)> FindLogs(string template) => GetLogs().Where(l => Equals(l.Properties["{OriginalFormat}"], template)).ToList();

    private void AssertLog(LogLevel level, string template, params (string Key, object? Value)[] properties)
    {
        var matches = FindLogs(template).Where(l => properties.All(p => l.Properties.TryGetValue(p.Key, out var value) && Equals(value, p.Value))).ToList();
        Assert.AreEqual(1, matches.Count, $"Expected one matching log: {template}; properties: {string.Join(", ", properties)}");
        Assert.AreEqual(level, matches[0].Level);
    }

    private void AssertNoLog(string template) => Assert.AreEqual(0, FindLogs(template).Count, $"Unexpected log: {template}");

    private void AssertPlayerPosition(int position, int speed, bool last = false) => AssertLog(LogLevel.Trace, last ? PlayerLast : PlayerPosition, ("PlayerName", "Hero"), ("TurnPosition", position), ("PlayerSpeed", speed));

    private void AssertMonsterPosition(string name, int position, int speed, int index) => AssertLog(LogLevel.Trace, MonsterPosition, ("MonsterName", name), ("TurnPosition", position), ("MonsterSpeed", speed), ("OriginalIndex", index));

    private void AssertSummary(int living, int excluded, int turns) => AssertLog(LogLevel.Debug, Completed, ("PlayerName", "Hero"), ("LivingMonsterCount", living), ("ExcludedMonsterCount", excluded), ("TurnCount", turns));

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new CombatTurnScheduler(null!));
        Assert.AreEqual("logger", exception.ParamName);
    }

    [TestMethod]
    public void ScheduleTurns_NullPlayer_DoesNotLogScheduling()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _scheduler.ScheduleTurns(null!, []));
        Assert.AreEqual("player", exception.ParamName);
        Assert.AreEqual(0, GetLogs().Count);
    }

    [TestMethod]
    public void ScheduleTurns_NullMonsters_DoesNotLogScheduling()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _scheduler.ScheduleTurns(CreatePlayer(), null!));
        Assert.AreEqual("monsters", exception.ParamName);
        Assert.AreEqual(0, GetLogs().Count);
    }

    [TestMethod]
    public void ScheduleTurns_ValidRequest_LogsSchedulingAttempt()
    {
        _scheduler.ScheduleTurns(CreatePlayer(), [CreateMonster("A", 8), CreateMonster("B", 3)]);
        AssertLog(LogLevel.Debug, Attempt, ("PlayerName", "Hero"), ("MonsterCount", 2));
        Assert.AreEqual(Attempt, GetLogs()[0].Properties["{OriginalFormat}"]);
    }

    [TestMethod]
    public void ScheduleTurns_ValidPlayer_LogsEffectiveSpeed()
    {
        _scheduler.ScheduleTurns(CreatePlayer(12), [CreateMonster("A", 8)]);
        AssertLog(LogLevel.Trace, PlayerSnapshot, ("PlayerName", "Hero"), ("PlayerSpeed", 12));
    }

    [TestMethod]
    public void ScheduleTurns_LivingMonster_LogsEffectiveSpeed()
    {
        _scheduler.ScheduleTurns(CreatePlayer(), [CreateMonster("Dead", 20, 0), CreateMonster("A", 8)]);
        AssertLog(LogLevel.Trace, MonsterSnapshot, ("MonsterName", "A"), ("MonsterSpeed", 8), ("OriginalIndex", 1));
        Assert.AreEqual(1, FindLogs(MonsterSnapshot).Count);
    }

    [TestMethod]
    public void ScheduleTurns_DefeatedMonster_LogsExclusion()
    {
        var dead = CreateMonster("Dead", 20, -3);
        var turns = _scheduler.ScheduleTurns(CreatePlayer(), [CreateMonster("A", 8), dead]).ToList();
        AssertLog(LogLevel.Trace, Exclusion, ("MonsterName", "Dead"), ("CurrentHealth", -3), ("OriginalIndex", 1));
        Assert.IsFalse(turns.Any(t => ReferenceEquals(t.Monster, dead)));
        Assert.IsFalse(FindLogs(MonsterSnapshot).Any(l => Equals(l.Properties["MonsterName"], "Dead")));
    }

    [TestMethod]
    public void ScheduleTurns_EmptyMonsterList_LogsSkippedScheduling()
    {
        var turns = _scheduler.ScheduleTurns(CreatePlayer(), []).ToList();
        Assert.AreEqual(0, turns.Count);
        AssertLog(LogLevel.Debug, Skipped, ("PlayerName", "Hero"));
    }

    [TestMethod]
    public void ScheduleTurns_AllMonstersDefeated_LogsSkippedScheduling()
    {
        var turns = _scheduler.ScheduleTurns(CreatePlayer(), [CreateMonster("A", 8, 0), CreateMonster("B", 3, -1)]).ToList();
        Assert.AreEqual(0, turns.Count);
        AssertLog(LogLevel.Debug, Skipped, ("PlayerName", "Hero"));
    }

    [TestMethod]
    public void ScheduleTurns_PlayerFastest_LogsFirstPosition()
    {
        var turns = _scheduler.ScheduleTurns(CreatePlayer(10), [CreateMonster("A", 8), CreateMonster("B", 3)]).ToList();
        AssertPlayerPosition(1, 10);
        Assert.AreEqual(CombatantType.Player, turns[0].Type);
        Assert.AreEqual(1, turns.Count(t => t.Type == CombatantType.Player));
        AssertNoLog(PlayerLast);
    }

    [TestMethod]
    public void ScheduleTurns_PlayerBetweenMonsters_LogsCorrectPosition()
    {
        var turns = _scheduler.ScheduleTurns(CreatePlayer(), [CreateMonster("A", 8), CreateMonster("B", 3)]).ToList();
        AssertPlayerPosition(2, 5);
        Assert.AreEqual(CombatantType.Player, turns[1].Type);
        Assert.AreEqual(1, turns.Count(t => t.Type == CombatantType.Player));
        AssertNoLog(PlayerLast);
    }

    [TestMethod]
    public void ScheduleTurns_PlayerSlowest_LogsLastPosition()
    {
        var turns = _scheduler.ScheduleTurns(CreatePlayer(1), [CreateMonster("A", 8), CreateMonster("B", 3)]).ToList();
        AssertPlayerPosition(3, 1, last: true);
        Assert.AreEqual(CombatantType.Player, turns[2].Type);
        Assert.AreEqual(1, turns.Count(t => t.Type == CombatantType.Player));
        AssertNoLog(PlayerPosition);
    }

    [TestMethod]
    public void ScheduleTurns_PlayerMonsterSpeedTie_LogsPlayerTieVictory()
    {
        var monster = CreateMonster("A", 5);
        var turns = _scheduler.ScheduleTurns(CreatePlayer(), [monster]).ToList();
        AssertLog(LogLevel.Trace, Tie, ("PlayerName", "Hero"), ("MonsterName", "A"), ("Speed", 5));
        AssertPlayerPosition(1, 5);
        Assert.AreEqual(CombatantType.Player, turns[0].Type);
        Assert.AreSame(monster, turns[1].Monster);
    }

    [TestMethod]
    public void ScheduleTurns_NoSpeedTie_DoesNotLogTieVictory()
    {
        _scheduler.ScheduleTurns(CreatePlayer(), [CreateMonster("A", 8), CreateMonster("B", 3)]);
        AssertNoLog(Tie);
    }

    [TestMethod]
    public void ScheduleTurns_MultipleTiedMonsters_LogsTieVictoryOnce()
    {
        var turns = _scheduler.ScheduleTurns(CreatePlayer(), [CreateMonster("A", 5), CreateMonster("B", 5)]).ToList();
        AssertLog(LogLevel.Trace, Tie, ("PlayerName", "Hero"), ("MonsterName", "A"), ("Speed", 5));
        Assert.AreEqual(1, FindLogs(Tie).Count);
        Assert.AreEqual(1, FindLogs(PlayerPosition).Count);
        Assert.AreEqual(1, turns.Count(t => t.Type == CombatantType.Player));
    }

    [TestMethod]
    public void ScheduleTurns_MonstersWithEqualSpeed_LogsOriginalOrder()
    {
        var a = CreateMonster("A", 8);
        var b = CreateMonster("B", 8);
        var turns = _scheduler.ScheduleTurns(CreatePlayer(), [a, CreateMonster("Dead", 20, 0), b]).ToList();
        AssertMonsterPosition("A", 1, 8, 0);
        AssertMonsterPosition("B", 2, 8, 2);
        Assert.AreSame(a, turns[0].Monster);
        Assert.AreSame(b, turns[1].Monster);
    }

    [TestMethod]
    public void ScheduleTurns_SpeedModifierActive_LogsEffectiveSpeed()
    {
        var player = CreatePlayer();
        var monster = CreateMonster("A", 8);
        var skill = new SupportSkill { Name = "Speed Boost", Power = 4, Duration = 3, Cooldown = 5, StatAffected = StatType.Speed, SupportEffect = SupportEffectType.Boost, TargetType = TargetType.Self, ElapsedTime = 5 };
        player.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill), skill.Power, skill.Duration, sourceCaster: player, sourceSkill: skill));
        var monsterSkill = new SupportSkill { Name = "Monster Speed Boost", Power = 2, Duration = 3, StatAffected = StatType.Speed, SupportEffect = SupportEffectType.Boost, TargetType = TargetType.Self };
        monster.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(monsterSkill), monsterSkill.Power, monsterSkill.Duration, sourceCaster: monster, sourceSkill: monsterSkill));
        var turns = _scheduler.ScheduleTurns(player, [monster]).ToList();
        AssertLog(LogLevel.Trace, PlayerSnapshot, ("PlayerSpeed", 9));
        AssertLog(LogLevel.Trace, MonsterSnapshot, ("MonsterName", "A"), ("MonsterSpeed", 10), ("OriginalIndex", 0));
        AssertMonsterPosition("A", 1, 10, 0);
        AssertPlayerPosition(2, 9, last: true);
        Assert.AreSame(monster, turns[0].Monster);
    }

    [TestMethod]
    public void ScheduleTurns_MultipleLivingMonsters_LogsEachPosition()
    {
        var a = CreateMonster("A", 3);
        var b = CreateMonster("B", 8);
        var c = CreateMonster("C", 1);
        var turns = _scheduler.ScheduleTurns(CreatePlayer(), [a, b, c]).ToList();
        AssertMonsterPosition("B", 1, 8, 1);
        AssertPlayerPosition(2, 5);
        AssertMonsterPosition("A", 3, 3, 0);
        AssertMonsterPosition("C", 4, 1, 2);
        Assert.AreEqual(3, FindLogs(MonsterPosition).Count);
        Assert.AreEqual(1, FindLogs(PlayerPosition).Count);
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, GetLogs().Where(l => l.Properties.ContainsKey("TurnPosition")).Select(l => (int)l.Properties["TurnPosition"]!).ToArray());
        Assert.AreSame(b, turns[0].Monster);
        Assert.AreSame(a, turns[2].Monster);
        Assert.AreSame(c, turns[3].Monster);
    }

    [TestMethod]
    public void ScheduleTurns_Success_LogsFinalTurnOrder()
    {
        _scheduler.ScheduleTurns(CreatePlayer(), [CreateMonster("A", 3), CreateMonster("B", 8)]);
        AssertLog(LogLevel.Debug, Order, ("PlayerName", "Hero"), ("TurnOrder", "Monster: B -> Player: Hero -> Monster: A"));
        Assert.AreEqual(Order, GetLogs()[^2].Properties["{OriginalFormat}"]);
    }

    [TestMethod]
    public void ScheduleTurns_Success_LogsCompletionSummary()
    {
        _scheduler.ScheduleTurns(CreatePlayer(), [CreateMonster("A", 8), CreateMonster("B", 3)]);
        AssertSummary(2, 0, 3);
        Assert.AreEqual(Completed, GetLogs()[^1].Properties["{OriginalFormat}"]);
    }

    [TestMethod]
    public void ScheduleTurns_MixedLivingAndDeadMonsters_LogsAccurateCounts()
    {
        var turns = _scheduler.ScheduleTurns(CreatePlayer(), [CreateMonster("Dead A", 20, 0), CreateMonster("A", 8), CreateMonster("Dead B", 10, -1), CreateMonster("B", 3)]).ToList();
        AssertSummary(2, 2, 3);
        Assert.AreEqual(2, FindLogs(Exclusion).Count);
        Assert.AreEqual(2, FindLogs(MonsterSnapshot).Count);
        Assert.AreEqual(3, turns.Count);
    }

    [TestMethod]
    public void ScheduleTurns_DebugDisabled_DoesNotLogFormattedTurnOrder()
    {
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Debug)).Returns(false);
        var monster = CreateMonster("A", 8);
        var turns = _scheduler.ScheduleTurns(CreatePlayer(), [monster]).ToList();
        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Debug), Times.Once());
        AssertNoLog(Order);
        // A loose ILogger mock records unguarded Log calls even when IsEnabled returns false.
        AssertSummary(1, 0, 2);
        Assert.AreSame(monster, turns[0].Monster);
        Assert.AreEqual(CombatantType.Player, turns[1].Type);
    }

    [TestMethod]
    public void ScheduleTurns_NoLivingMonsters_DoesNotLogScheduledTurns()
    {
        var turns = _scheduler.ScheduleTurns(CreatePlayer(), [CreateMonster("Dead", 8, 0)]).ToList();
        Assert.AreEqual(0, turns.Count);
        AssertNoLog(PlayerPosition);
        AssertNoLog(PlayerLast);
        AssertNoLog(MonsterPosition);
        AssertNoLog(MonsterSnapshot);
        AssertNoLog(Tie);
        AssertNoLog(Order);
    }

    [TestMethod]
    public void ScheduleTurns_NoLivingMonsters_DoesNotLogCompletion()
    {
        _scheduler.ScheduleTurns(CreatePlayer(), []);
        AssertNoLog(Completed);
        AssertLog(LogLevel.Debug, Skipped, ("PlayerName", "Hero"));
        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Debug), Times.Never());
    }

    [TestMethod]
    public void ScheduleTurns_SpeedChangesAfterScheduling_PreservesLoggedSnapshot()
    {
        var player = CreatePlayer();
        var monster = CreateMonster("A", 8);
        var scheduled = _scheduler.ScheduleTurns(player, [monster]);
        var logCount = GetLogs().Count;
        player.Archetype.Speed = 20;
        monster.AggressionLevel = 1;
        var combatTurns = scheduled as CombatTurn[] ?? scheduled.ToArray();
        var turns = combatTurns.ToList();
        Assert.AreSame(monster, turns[0].Monster);
        Assert.AreEqual(CombatantType.Player, turns[1].Type);
        AssertLog(LogLevel.Trace, PlayerSnapshot, ("PlayerSpeed", 5));
        AssertLog(LogLevel.Trace, MonsterSnapshot, ("MonsterName", "A"), ("MonsterSpeed", 8));
        AssertMonsterPosition("A", 1, 8, 0);
        AssertPlayerPosition(2, 5, last: true);
        Assert.AreEqual(logCount, GetLogs().Count);
        _ = combatTurns.ToList();
        Assert.AreEqual(logCount, GetLogs().Count);
    }

    [TestMethod]
    public void ScheduleTurns_RepeatedScheduling_LogsUpdatedEffectiveSpeed()
    {
        var player = CreatePlayer();
        var monster = CreateMonster("A", 8);
        var first = _scheduler.ScheduleTurns(player, [monster]).ToList();
        player.Archetype.Speed = 12;
        monster.AggressionLevel = 3;
        var second = _scheduler.ScheduleTurns(player, [monster]).ToList();
        CollectionAssert.AreEqual(new[] { 5, 12 }, FindLogs(PlayerSnapshot).Select(l => (int)l.Properties["PlayerSpeed"]!).ToArray());
        CollectionAssert.AreEqual(new[] { 8, 3 }, FindLogs(MonsterSnapshot).Select(l => (int)l.Properties["MonsterSpeed"]!).ToArray());
        AssertPlayerPosition(2, 5, last: true);
        AssertPlayerPosition(1, 12);
        Assert.AreEqual(2, FindLogs(Completed).Count);
        Assert.AreSame(monster, first[0].Monster);
        Assert.AreEqual(CombatantType.Player, second[0].Type);
        Assert.AreSame(monster, second[1].Monster);
    }
}