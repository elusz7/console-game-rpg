using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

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

    private static Player CreatePlayer(decimal speed = 5M) => new() { Name = "Hero", Archetype = new Archetype { Speed = speed } };

    private static Monster CreateMonster(string name, decimal speed, int health = 100) => new() { Name = name, AggressionLevel = speed, MaxHealth = 100, CurrentHealth = health };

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

    private void AssertPlayerPosition(int position, decimal speed, bool last = false) => AssertLog(LogLevel.Trace, last ? PlayerLast : PlayerPosition, ("PlayerName", "Hero"), ("TurnPosition", position), ("PlayerSpeed", speed));

    private void AssertMonsterPosition(string name, int position, decimal speed, int index) => AssertLog(LogLevel.Trace, MonsterPosition, ("MonsterName", name), ("TurnPosition", position), ("MonsterSpeed", speed), ("OriginalIndex", index));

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
        AssertLog(LogLevel.Trace, PlayerSnapshot, ("PlayerName", "Hero"), ("PlayerSpeed", 12M));
    }

    [TestMethod]
    public void ScheduleTurns_LivingMonster_LogsEffectiveSpeed()
    {
        _scheduler.ScheduleTurns(CreatePlayer(), [CreateMonster("Dead", 20, 0), CreateMonster("A", 8)]);
        AssertLog(LogLevel.Trace, MonsterSnapshot, ("MonsterName", "A"), ("MonsterSpeed", 8M), ("OriginalIndex", 1));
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
        AssertLog(LogLevel.Trace, Tie, ("PlayerName", "Hero"), ("MonsterName", "A"), ("Speed", 5M));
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
        AssertLog(LogLevel.Trace, Tie, ("PlayerName", "Hero"), ("MonsterName", "A"), ("Speed", 5M));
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
        AssertLog(LogLevel.Trace, PlayerSnapshot, ("PlayerSpeed", 9M));
        AssertLog(LogLevel.Trace, MonsterSnapshot, ("MonsterName", "A"), ("MonsterSpeed", 10M), ("OriginalIndex", 0));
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
        var turns = scheduled.ToList();
        Assert.AreSame(monster, turns[0].Monster);
        Assert.AreEqual(CombatantType.Player, turns[1].Type);
        AssertLog(LogLevel.Trace, PlayerSnapshot, ("PlayerSpeed", 5M));
        AssertLog(LogLevel.Trace, MonsterSnapshot, ("MonsterName", "A"), ("MonsterSpeed", 8M));
        AssertMonsterPosition("A", 1, 8, 0);
        AssertPlayerPosition(2, 5, last: true);
        Assert.AreEqual(logCount, GetLogs().Count);
        _ = scheduled.ToList();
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
        CollectionAssert.AreEqual(new[] { 5M, 12M }, FindLogs(PlayerSnapshot).Select(l => (decimal)l.Properties["PlayerSpeed"]!).ToArray());
        CollectionAssert.AreEqual(new[] { 8M, 3M }, FindLogs(MonsterSnapshot).Select(l => (decimal)l.Properties["MonsterSpeed"]!).ToArray());
        AssertPlayerPosition(2, 5, last: true);
        AssertPlayerPosition(1, 12);
        Assert.AreEqual(2, FindLogs(Completed).Count);
        Assert.AreSame(monster, first[0].Monster);
        Assert.AreEqual(CombatantType.Player, second[0].Type);
        Assert.AreSame(monster, second[1].Monster);
    }

    private static ActiveEffect RegisterSpeedModifier(ITargetable target, SupportEffectType type, decimal power)
    {
        var skill = new SupportSkill { Name = "Speed modifier", Duration = 3, StatAffected = StatType.Speed, SupportEffect = type, TargetType = TargetType.Self };
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill), power, 3, sourceCaster: target, sourceSkill: skill);
        target.ActiveEffectManager.Register(effect);
        return effect;
    }

    private static ActiveEffect RegisterSnared(ITargetable target, decimal power)
    {
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Snared), power, 3);
        target.ActiveEffectManager.Register(effect);
        return effect;
    }

    [TestMethod]
    public void ScheduleTurns_FractionalSpeeds_LogsExactDecimalValuesAndCorrectPositions()
    {
        var player = CreatePlayer(5.25M);
        var slower = CreateMonster("Slower", 5.24M);
        var faster = CreateMonster("Faster", 5.26M);
        var tied = CreateMonster("Tied", 5.25M);

        var turns = _scheduler.ScheduleTurns(player, [slower, faster, tied]).ToList();

        AssertLog(LogLevel.Trace, PlayerSnapshot, ("PlayerName", "Hero"), ("PlayerSpeed", 5.25M));
        AssertLog(LogLevel.Trace, MonsterSnapshot, ("MonsterName", "Slower"), ("MonsterSpeed", 5.24M), ("OriginalIndex", 0));
        AssertLog(LogLevel.Trace, MonsterSnapshot, ("MonsterName", "Faster"), ("MonsterSpeed", 5.26M), ("OriginalIndex", 1));
        AssertLog(LogLevel.Trace, MonsterSnapshot, ("MonsterName", "Tied"), ("MonsterSpeed", 5.25M), ("OriginalIndex", 2));

        AssertMonsterPosition("Faster", 1, 5.26M, 1);
        AssertLog(LogLevel.Trace, Tie, ("PlayerName", "Hero"), ("MonsterName", "Tied"), ("Speed", 5.25M));
        AssertPlayerPosition(2, 5.25M);
        AssertMonsterPosition("Tied", 3, 5.25M, 2);
        AssertMonsterPosition("Slower", 4, 5.24M, 0);

        CollectionAssert.AreEqual(new[] { 5.26M, 5.25M, 5.25M, 5.24M }, turns.Select(t => t.EffectiveSpeed).ToArray());
        Assert.AreSame(faster, turns[0].Monster);
        Assert.AreEqual(CombatantType.Player, turns[1].Type);
        Assert.AreSame(tied, turns[2].Monster);
        Assert.AreSame(slower, turns[3].Monster);
        AssertSummary(3, 0, 4);
    }

    [TestMethod]
    public void ScheduleTurns_FractionalModifiers_LogsEffectiveRatherThanBaseSpeeds()
    {
        var player = CreatePlayer(8M);
        var monster = CreateMonster("A", 8M);
        var boost = RegisterSpeedModifier(player, SupportEffectType.Boost, 2.25M);
        var reduction = RegisterSpeedModifier(player, SupportEffectType.Reduce, 1.5M);
        var playerSnared = RegisterSnared(player, 1.75M);
        var monsterSnared = RegisterSnared(monster, 1.25M);

        // Player: 8 + 2.25 - 1.5 - 1.75 = 7; monster: 8 - 1.25 = 6.75.
        var turns = _scheduler.ScheduleTurns(player, [monster]).ToList();

        AssertLog(LogLevel.Trace, PlayerSnapshot, ("PlayerSpeed", 7M));
        AssertLog(LogLevel.Trace, MonsterSnapshot, ("MonsterName", "A"), ("MonsterSpeed", 6.75M), ("OriginalIndex", 0));
        AssertPlayerPosition(1, 7M);
        AssertMonsterPosition("A", 2, 6.75M, 0);
        AssertNoLog(Tie);
        Assert.AreEqual(7M, turns[0].EffectiveSpeed);
        Assert.AreEqual(6.75M, turns[1].EffectiveSpeed);
        Assert.AreEqual(3, boost.RemainingDuration);
        Assert.AreEqual(3, reduction.RemainingDuration);
        Assert.AreEqual(3, playerSnared.RemainingDuration);
        Assert.AreEqual(3, monsterSnared.RemainingDuration);
    }

    [TestMethod]
    public void ScheduleTurns_ExcessiveSpeedModifiers_LogsCappedEffectiveSpeeds()
    {
        var player = CreatePlayer(5M);
        var monster = CreateMonster("A", 10M);
        RegisterSpeedModifier(player, SupportEffectType.Boost, 100M);
        RegisterSpeedModifier(monster, SupportEffectType.Reduce, 100M);

        _scheduler.ScheduleTurns(player, [monster]);

        AssertLog(LogLevel.Trace, PlayerSnapshot, ("PlayerSpeed", 10M));
        AssertLog(LogLevel.Trace, MonsterSnapshot, ("MonsterName", "A"), ("MonsterSpeed", 4M));
        AssertPlayerPosition(1, 10M);
        AssertMonsterPosition("A", 2, 4M, 0);
    }

    [TestMethod]
    public void ScheduleTurns_ZeroEffectiveSpeeds_LogsDecimalZeroAndOnlyOneTie()
    {
        var player = CreatePlayer(5M);
        var first = CreateMonster("A", -2M);
        var second = CreateMonster("B", 0M);
        RegisterSnared(player, 10M);

        var turns = _scheduler.ScheduleTurns(player, [first, second]).ToList();

        AssertLog(LogLevel.Trace, PlayerSnapshot, ("PlayerSpeed", 0M));
        AssertLog(LogLevel.Trace, MonsterSnapshot, ("MonsterName", "A"), ("MonsterSpeed", 0M), ("OriginalIndex", 0));
        AssertLog(LogLevel.Trace, MonsterSnapshot, ("MonsterName", "B"), ("MonsterSpeed", 0M), ("OriginalIndex", 1));
        AssertLog(LogLevel.Trace, Tie, ("MonsterName", "A"), ("Speed", 0M));
        Assert.AreEqual(1, FindLogs(Tie).Count);
        AssertPlayerPosition(1, 0M);
        AssertMonsterPosition("A", 2, 0M, 0);
        AssertMonsterPosition("B", 3, 0M, 1);
        CollectionAssert.AreEqual(new[] { 0M, 0M, 0M }, turns.Select(t => t.EffectiveSpeed).ToArray());
    }

    [TestMethod]
    public void ScheduleTurns_MixedLivingAndDefeatedMonsters_LogsSnapshotOrderBeforeScheduledOrder()
    {
        var player = CreatePlayer(5M);
        var slow = CreateMonster("Slow", 3M);
        var dead = CreateMonster("Dead", 20M, 0);
        var fast = CreateMonster("Fast", 8M);
        var tied = CreateMonster("Tied", 5M);

        _scheduler.ScheduleTurns(player, [slow, dead, fast, tied]);

        CollectionAssert.AreEqual(new[] { "Slow", "Fast", "Tied" }, FindLogs(MonsterSnapshot).Select(l => (string)l.Properties["MonsterName"]!).ToArray());
        CollectionAssert.AreEqual(new[] { 0, 2, 3 }, FindLogs(MonsterSnapshot).Select(l => (int)l.Properties["OriginalIndex"]!).ToArray());
        CollectionAssert.AreEqual(new[] { "Fast", "Tied", "Slow" }, FindLogs(MonsterPosition).Select(l => (string)l.Properties["MonsterName"]!).ToArray());
        AssertLog(LogLevel.Trace, Exclusion, ("MonsterName", "Dead"), ("CurrentHealth", 0), ("OriginalIndex", 1));

        var templates = GetLogs().Select(l => (string)l.Properties["{OriginalFormat}"]!).ToArray();
        CollectionAssert.AreEqual(new[] { Attempt, PlayerSnapshot, MonsterSnapshot, Exclusion, MonsterSnapshot, MonsterSnapshot, MonsterPosition, Tie, PlayerPosition, MonsterPosition, MonsterPosition, Order, Completed }, templates);
        AssertLog(LogLevel.Debug, Order, ("TurnOrder", "Monster: Fast -> Player: Hero -> Monster: Tied -> Monster: Slow"));
        AssertSummary(3, 1, 4);
    }

    [TestMethod]
    public void ScheduleTurns_AllMonstersDefeated_LogsOnlyAttemptSnapshotExclusionsAndSkip()
    {
        var player = CreatePlayer(4.5M);
        var first = CreateMonster("A", 8M, 0);
        var second = CreateMonster("B", 3M, -5);

        var turns = _scheduler.ScheduleTurns(player, [first, second]).ToList();

        Assert.AreEqual(0, turns.Count);
        AssertLog(LogLevel.Debug, Attempt, ("MonsterCount", 2));
        AssertLog(LogLevel.Trace, PlayerSnapshot, ("PlayerSpeed", 4.5M));
        AssertLog(LogLevel.Trace, Exclusion, ("MonsterName", "A"), ("CurrentHealth", 0), ("OriginalIndex", 0));
        AssertLog(LogLevel.Trace, Exclusion, ("MonsterName", "B"), ("CurrentHealth", -5), ("OriginalIndex", 1));
        AssertLog(LogLevel.Debug, Skipped, ("PlayerName", "Hero"));

        CollectionAssert.AreEqual(new[] { Attempt, PlayerSnapshot, Exclusion, Exclusion, Skipped }, GetLogs().Select(l => (string)l.Properties["{OriginalFormat}"]!).ToArray());
        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Debug), Times.Never);
    }

    [TestMethod]
    public void ScheduleTurns_MonsterDefeatedAfterScheduling_LogsExclusionOnlyOnNextRound()
    {
        var player = CreatePlayer(5M);
        var fast = CreateMonster("Fast", 8M);
        var slow = CreateMonster("Slow", 3M);
        var monsters = new List<Monster> { fast, slow };

        var first = _scheduler.ScheduleTurns(player, monsters);
        AssertSummary(2, 0, 3);
        AssertNoLog(Exclusion);

        var originalLogCount = GetLogs().Count;
        fast.CurrentHealth = 0;
        Assert.AreEqual(3, first.Count());
        Assert.AreEqual(originalLogCount, GetLogs().Count);
        AssertNoLog(Exclusion);

        _loggerMock.Invocations.Clear();
        var second = _scheduler.ScheduleTurns(player, monsters).ToList();

        Assert.AreEqual(2, second.Count);
        AssertLog(LogLevel.Trace, Exclusion, ("MonsterName", "Fast"), ("CurrentHealth", 0), ("OriginalIndex", 0));
        AssertLog(LogLevel.Trace, MonsterSnapshot, ("MonsterName", "Slow"), ("MonsterSpeed", 3M), ("OriginalIndex", 1));
        Assert.AreEqual(1, FindLogs(MonsterSnapshot).Count);
        AssertPlayerPosition(1, 5M);
        AssertMonsterPosition("Slow", 2, 3M, 1);
        AssertSummary(1, 1, 2);
    }

    [TestMethod]
    public void ScheduleTurns_SpeedModifierRemovedAfterScheduling_LogsNewSpeedOnlyOnNextRound()
    {
        var player = CreatePlayer(5M);
        var monster = CreateMonster("A", 8M);
        RegisterSpeedModifier(player, SupportEffectType.Boost, 4M);
        var first = _scheduler.ScheduleTurns(player, [monster]);

        AssertLog(LogLevel.Trace, PlayerSnapshot, ("PlayerSpeed", 9M));
        AssertPlayerPosition(1, 9M);
        var logCount = GetLogs().Count;

        player.ActiveEffectManager.ClearAll();

        Assert.AreEqual(9M, first.First().EffectiveSpeed);
        Assert.AreEqual(logCount, GetLogs().Count);

        _loggerMock.Invocations.Clear();
        var second = _scheduler.ScheduleTurns(player, [monster]).ToList();

        AssertLog(LogLevel.Trace, PlayerSnapshot, ("PlayerSpeed", 5M));
        AssertMonsterPosition("A", 1, 8M, 0);
        AssertPlayerPosition(2, 5M, last: true);
        Assert.AreEqual(5M, second[1].EffectiveSpeed);
        AssertSummary(1, 0, 2);
    }

    [TestMethod]
    public void ScheduleTurns_FormattedOrderDebugGuard_DoesNotAffectTraceOrSummary()
    {
        var player = CreatePlayer(5.25M);
        var monster = CreateMonster("A", 8M);

        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Debug)).Returns(true);
        var enabled = _scheduler.ScheduleTurns(player, [monster]).ToList();
        AssertLog(LogLevel.Debug, Order, ("TurnOrder", "Monster: A -> Player: Hero"));
        var enabledTemplates = GetLogs().Select(l => (string)l.Properties["{OriginalFormat}"]!).Where(t => t != Order).ToArray();

        _loggerMock.Invocations.Clear();
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Debug)).Returns(false);
        var disabled = _scheduler.ScheduleTurns(player, [monster]).ToList();

        // Only the formatted-order message is explicitly guarded in production.
        // Moq records the other Log calls even when IsEnabled is false.
        AssertNoLog(Order);
        CollectionAssert.AreEqual(enabledTemplates, GetLogs().Select(l => (string)l.Properties["{OriginalFormat}"]!).ToArray());
        CollectionAssert.AreEqual(enabled, disabled);
        AssertLog(LogLevel.Trace, PlayerSnapshot, ("PlayerSpeed", 5.25M));
        AssertSummary(1, 0, 2);
        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Debug), Times.Once);
    }
}