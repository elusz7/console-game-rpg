using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers.LoggingTests;

[TestClass]
public class CombatRoundCoordinatorLoggingTests
{
    private Mock<ILogger<CombatRoundCoordinator>> _coordinatorLoggerMock = null!;
    private Mock<ILogger<DamageResolver>> _resolverLoggerMock = null!;
    private CombatTurnScheduler _scheduler = null!;
    private CombatRoundCoordinator _coordinator = null!;
    private const string Start = "Starting combat round for player {PlayerName}. Player health: {CurrentHealth}, Monsters present: {MonsterCount}";
    private const string Schedule = "Combat round scheduled for player {PlayerName}. Scheduled turns: {TurnCount}";
    private const string Complete = "Completed combat round for player {PlayerName}. Player health: {CurrentHealth}, Living monsters: {LivingMonsterCount}, Scheduled turns: {TurnCount}";
    private const string PlayerStart = "Starting turn for player {PlayerName} at position {TurnPosition}. Health: {CurrentHealth}";
    private const string PlayerEffects = "Advanced turn-based effects for player {PlayerName}. Remaining effects: {ActiveEffectCount}";
    private const string PlayerComplete = "Completed turn for player {PlayerName} at position {TurnPosition}. Health: {CurrentHealth}";
    private const string PlayerDeath = "Combat round interrupted: Player {PlayerName} died during their turn at position {TurnPosition}.";
    private const string Skip = "Skipping scheduled turn for defeated monster {MonsterName} at position {TurnPosition}. Health: {CurrentHealth}";
    private const string MonsterStart = "Starting turn for monster {MonsterName} at position {TurnPosition}. Health: {CurrentHealth}";
    private const string Dot = "Processed damage-over-time effects for monster {MonsterName}. Health before: {HealthBefore}, Health after: {HealthAfter}, Target died: {TargetDied}";
    private const string DotDeath = "Monster {MonsterName} was defeated by damage-over-time effects at turn position {TurnPosition}.";
    private const string Cleanup = "Completed combat death cleanup for monster {MonsterName}.";
    private const string SkipAttack = "Monster {MonsterName} was defeated before attacking at turn position {TurnPosition}.";
    private const string AttackLog = "Monster {MonsterName} completed attack against player {PlayerName}. Standard damage: {StandardDamage}, Elemental damage: {ElementalDamage}, Dodged: {IsDodged}, Player health before: {HealthBefore}, Player health after: {HealthAfter}";
    private const string MonsterDeathPlayer = "Combat round interrupted: Player {PlayerName} was defeated by monster {MonsterName} at turn position {TurnPosition}.";
    private const string MonsterEffects = "Advanced turn-based effects for monster {MonsterName}. Remaining effects: {ActiveEffectCount}";
    private const string MonsterComplete = "Completed turn for monster {MonsterName} at position {TurnPosition}. Health: {CurrentHealth}";
    private const string Display = "Displayed pending combat actions.";
    private const string TimeStart = "Starting end-of-round time advancement for player {PlayerName}.";
    private const string MonsterSkills = "Advanced skill cooldowns for monster {MonsterName}. Skills processed: {SkillCount}";
    private const string PlayerSkills = "Advanced skill cooldowns for player {PlayerName}. Skills processed: {SkillCount}";
    private const string Resource = "Recovered resources for player {PlayerName}. Resource before: {ResourceBefore}, Resource after: {ResourceAfter}, Maximum resource: {MaxResource}";
    private const string TimeComplete = "Completed end-of-round time advancement for player {PlayerName}. Monster skills processed: {MonsterSkillCount}, Player skills processed: {PlayerSkillCount}";

    [TestInitialize]
    public void Setup()
    {
        _coordinatorLoggerMock = new Mock<ILogger<CombatRoundCoordinator>>();
        _resolverLoggerMock = new Mock<ILogger<DamageResolver>>();
        _scheduler = new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance);
        _coordinator = new CombatRoundCoordinator(_scheduler, _coordinatorLoggerMock.Object, _resolverLoggerMock.Object);
    }

    // Only the attack outcome is scripted; scheduling, effects and cooldowns are real.
    private sealed class ScriptedMonster : Monster
    {
        public int AttackCount { get; private set; }
        public bool Dodges { get; init; }
        private readonly int _damage = 7;
        private readonly int _elementalDamage = 3;

        public override AttackResolutionResult Attack(IPlayer target)
        {
            AttackCount++;
            var standard = Dodges ? 0 : _damage;
            var elemental = Dodges ? 0 : _elementalDamage;
            target.CurrentHealth -= standard + elemental;
            return new AttackResolutionResult(_damage, standard, DamageType.Martial, _elementalDamage, elemental, ElementType.Fire, Dodges, false) { TargetDied = target.CurrentHealth <= 0 };
        }
    }

    private static Player CreatePlayer(int speed = 10, int health = 100, int resource = 5)
    {
        var player = new Player { Name = "Hero", CurrentHealth = health, MaxHealth = 100, Archetype = new Archetype(10) { Speed = speed } };
        player.Archetype.UseResource(10 - resource);
        return player;
    }

    private static ScriptedMonster CreateMonster(string name = "Goblin", int speed = 5, int health = 100, bool dodged = false) => new() { Name = name, AggressionLevel = speed, MaxHealth = 100, CurrentHealth = health, Dodges = dodged, Skills = [] };

    private static ActiveEffect AddDot(Monster monster, int power)
    {
        var effect = new ActiveEffect(ActiveEffectType.ElementalDamageOverTime, new ElementalDamageOverTimeEffectKey(ElementType.Fire), power, 3);
        monster.ActiveEffectManager.Register(effect);
        return effect;
    }

    private static ActiveEffect AddStatus(ITargetable target)
    {
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Charred), 2, 3);
        target.ActiveEffectManager.Register(effect);
        return effect;
    }

    private static Skill CreateSkill(string name) => new MartialSkill { Name = name, Cooldown = 5, ElapsedTime = 1 };

    private void Run(Player player, List<Monster> monsters, Action? playerTurn = null, Action<Monster>? before = null, Action? display = null) => _coordinator.ExecuteRound(player, monsters, playerTurn ?? (() => { }), before ?? (_ => { }), display ?? (() => { }));

    private List<(LogLevel Level, Dictionary<string, object?> Properties)> Logs() => _coordinatorLoggerMock.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log)).Select(i => ((LogLevel)i.Arguments[0], ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value))).ToList();

    private void AssertLog(LogLevel level, string template, params (string Key, object? Value)[] properties)
    {
        var matches = Logs().Where(l => Equals(l.Properties["{OriginalFormat}"], template) && properties.All(p => l.Properties.TryGetValue(p.Key, out var value) && Equals(value, p.Value))).ToList();
        Assert.AreEqual(1, matches.Count, $"Expected one matching log: {template}");
        Assert.AreEqual(level, matches[0].Level);
    }

    private int Count(string template) => Logs().Count(l => Equals(l.Properties["{OriginalFormat}"], template));
    private void AssertNoLog(params string[] templates) { foreach (var template in templates) Assert.AreEqual(0, Count(template), $"Unexpected log: {template}"); }
    private string[] Sequence() => Logs().Select(l => (string)l.Properties["{OriginalFormat}"]!).ToArray();
    private void AssertOrder(params string[] templates)
    {
        var actual = Sequence();
        var index = -1;
        foreach (var template in templates)
        {
            index = Array.FindIndex(actual, index + 1, x => x == template);
            Assert.IsTrue(index >= 0, $"Missing or out-of-order log: {template}");
        }
    }

    private void AssertResource(int before, int after) => AssertLog(LogLevel.Trace, Resource, ("PlayerName", "Hero"), ("ResourceBefore", before), ("ResourceAfter", after), ("MaxResource", 10));

    [TestMethod]
    public void Constructor_NullTurnScheduler_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new CombatRoundCoordinator(null!, _coordinatorLoggerMock.Object, _resolverLoggerMock.Object));
        Assert.AreEqual("turnScheduler", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new CombatRoundCoordinator(_scheduler, null!, _resolverLoggerMock.Object));
        Assert.AreEqual("logger", exception.ParamName);
    }

    [TestMethod]
    public void ExecuteRound_NullPlayer_DoesNotLogRound()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _coordinator.ExecuteRound(null!, [CreateMonster()], () => { }, _ => { }, () => { }));
        Assert.AreEqual("player", exception.ParamName);
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void ExecuteRound_NullMonsters_DoesNotLogRound()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _coordinator.ExecuteRound(CreatePlayer(), null!, () => { }, _ => { }, () => { }));
        Assert.AreEqual("monsters", exception.ParamName);
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void ExecuteRound_NullPlayerTurn_DoesNotLogRound()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _coordinator.ExecuteRound(CreatePlayer(), [CreateMonster()], null!, _ => { }, () => { }));
        Assert.AreEqual("playerTurn", exception.ParamName);
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void ExecuteRound_NullBeforeMonsterTurn_DoesNotLogRound()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _coordinator.ExecuteRound(CreatePlayer(), [CreateMonster()], () => { }, null!, () => { }));
        Assert.AreEqual("beforeMonsterTurn", exception.ParamName);
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void ExecuteRound_NullDisplayActions_DoesNotLogRound()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _coordinator.ExecuteRound(CreatePlayer(), [CreateMonster()], () => { }, _ => { }, null!));
        Assert.AreEqual("displayActions", exception.ParamName);
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void ExecuteRound_ValidRequest_LogsRoundStart()
    {
        Run(CreatePlayer(), [CreateMonster()]);
        AssertLog(LogLevel.Debug, Start, ("PlayerName", "Hero"), ("CurrentHealth", 100), ("MonsterCount", 1));
    }

    [TestMethod]
    public void ExecuteRound_ValidSchedule_LogsTurnCount()
    {
        Run(CreatePlayer(), [CreateMonster(), CreateMonster("Orc")]);
        AssertLog(LogLevel.Trace, Schedule, ("PlayerName", "Hero"), ("TurnCount", 3));
    }

    [TestMethod]
    public void ExecuteRound_Success_LogsRoundCompletion()
    {
        Run(CreatePlayer(), [CreateMonster()]);
        AssertLog(LogLevel.Debug, Complete, ("PlayerName", "Hero"), ("CurrentHealth", 90), ("LivingMonsterCount", 1), ("TurnCount", 2));
    }

    [TestMethod]
    public void ExecuteRound_MixedCombatants_LogsAccurateLivingMonsterCount()
    {
        Run(CreatePlayer(), [CreateMonster(), CreateMonster("Dead", health: 0)]);
        AssertLog(LogLevel.Debug, Complete, ("LivingMonsterCount", 1), ("TurnCount", 2));
    }

    [TestMethod]
    public void ExecuteRound_EmptySchedule_LogsExistingRoundBehavior()
    {
        var player = CreatePlayer();
        Run(player, []);
        AssertLog(LogLevel.Trace, Schedule, ("TurnCount", 0));
        AssertResource(5, 7);
        AssertLog(LogLevel.Debug, Complete, ("TurnCount", 0), ("LivingMonsterCount", 0));
        AssertNoLog(PlayerStart, MonsterStart);
        Assert.AreEqual(7, player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void ExecuteRound_PlayerTurn_LogsTurnStart()
    {
        Run(CreatePlayer(), [CreateMonster()]);
        AssertLog(LogLevel.Trace, PlayerStart, ("PlayerName", "Hero"), ("TurnPosition", 1), ("CurrentHealth", 100));
    }

    [TestMethod]
    public void ExecuteRound_PlayerTurn_LogsEffectAdvancement()
    {
        var player = CreatePlayer();
        var effect = AddStatus(player);
        Run(player, [CreateMonster()]);
        AssertLog(LogLevel.Trace, PlayerEffects, ("PlayerName", "Hero"), ("ActiveEffectCount", 1));
        Assert.AreEqual(2, effect.RemainingDuration);
    }

    [TestMethod]
    public void ExecuteRound_PlayerTurn_LogsTurnCompletion()
    {
        var player = CreatePlayer();
        Run(player, [CreateMonster()], () => player.CurrentHealth = 80);
        AssertLog(LogLevel.Trace, PlayerComplete, ("PlayerName", "Hero"), ("TurnPosition", 1), ("CurrentHealth", 80));
    }

    [TestMethod]
    public void ExecuteRound_PlayerDiesDuringTurn_LogsInterruption()
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        AddStatus(player);
        Run(player, [monster], () => player.CurrentHealth = 0);
        AssertLog(LogLevel.Debug, PlayerDeath, ("PlayerName", "Hero"), ("TurnPosition", 1));
    }

    [TestMethod]
    public void ExecuteRound_PlayerDiesDuringTurn_DoesNotLogEffectAdvancement()
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        var effect = AddStatus(player);
        Run(player, [monster], () => player.CurrentHealth = 0);
        AssertNoLog(PlayerEffects, PlayerComplete);
        Assert.AreEqual(3, effect.RemainingDuration);
    }

    [TestMethod]
    public void ExecuteRound_PlayerDiesDuringTurn_DoesNotLogRoundCompletion()
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        AddStatus(player);
        Run(player, [monster], () => player.CurrentHealth = 0);
        AssertNoLog(Complete, TimeStart);
        Assert.AreEqual(0, monster.AttackCount);
    }

    [TestMethod]
    public void ExecuteRound_PlayerTurnThrows_DoesNotLogTurnCompletion()
    {
        var expected = new InvalidOperationException("Player turn failed");
        var actual = Assert.ThrowsException<InvalidOperationException>(() => Run(CreatePlayer(), [CreateMonster()], () => throw expected));
        Assert.AreSame(expected, actual);
        AssertNoLog(PlayerComplete, PlayerEffects, Complete);
    }

    [TestMethod]
    public void ExecuteRound_DefeatedMonster_LogsSkippedTurn()
    {
        var monster = CreateMonster();
        Run(CreatePlayer(), [monster], () => monster.CurrentHealth = 0);
        AssertLog(LogLevel.Trace, Skip, ("MonsterName", "Goblin"), ("TurnPosition", 2), ("CurrentHealth", 0));
        Assert.AreEqual(0, monster.AttackCount);
    }

    [TestMethod]
    public void ExecuteRound_LivingMonster_LogsTurnStart()
    {
        Run(CreatePlayer(), [CreateMonster()]);
        AssertLog(LogLevel.Trace, MonsterStart, ("MonsterName", "Goblin"), ("TurnPosition", 2), ("CurrentHealth", 100));
    }

    [TestMethod]
    public void ExecuteRound_MonsterDoT_LogsHealthChanges()
    {
        var monster = CreateMonster();
        var effect = AddDot(monster, 10);
        Run(CreatePlayer(), [monster]);
        AssertLog(LogLevel.Trace, Dot, ("MonsterName", "Goblin"), ("HealthBefore", 100), ("HealthAfter", 90), ("TargetDied", false));
        Assert.AreEqual(2, effect.RemainingDuration);
    }

    [TestMethod]
    public void ExecuteRound_MonsterKilledByDoT_LogsDeath()
    {
        var monster = CreateMonster(health: 5);
        AddDot(monster, 10);
        Run(CreatePlayer(), [monster]);
        AssertLog(LogLevel.Debug, DotDeath, ("MonsterName", "Goblin"), ("TurnPosition", 2));
    }

    [TestMethod]
    public void ExecuteRound_MonsterKilledByDoT_LogsCleanup()
    {
        var monster = CreateMonster(health: 5);
        AddDot(monster, 10);
        Run(CreatePlayer(), [monster]);
        AssertLog(LogLevel.Trace, Cleanup, ("MonsterName", "Goblin"));
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void ExecuteRound_MonsterKilledByDoT_DoesNotLogAttack()
    {
        var monster = CreateMonster(health: 5);
        AddDot(monster, 10);
        Run(CreatePlayer(), [monster]);
        AssertNoLog(AttackLog, MonsterEffects, MonsterComplete);
        Assert.AreEqual(0, monster.AttackCount);
    }

    [TestMethod]
    public void ExecuteRound_MonsterDefeatedBeforeAttack_LogsSkippedAttack()
    {
        var monster = CreateMonster();
        Run(CreatePlayer(), [monster], before: m => m.CurrentHealth = 0);
        AssertLog(LogLevel.Trace, SkipAttack, ("MonsterName", "Goblin"), ("TurnPosition", 2));
        AssertNoLog(AttackLog);
        Assert.AreEqual(0, monster.AttackCount);
    }

    [TestMethod]
    public void ExecuteRound_MonsterAttack_LogsDamageResult()
    {
        var player = CreatePlayer();
        Run(player, [CreateMonster(dodged: false)]);
        AssertLog(LogLevel.Trace, AttackLog, ("MonsterName", "Goblin"), ("PlayerName", "Hero"), ("StandardDamage", 7), ("ElementalDamage", 3), ("IsDodged", false), ("HealthBefore", 100), ("HealthAfter", 90));
    }

    [TestMethod]
    public void ExecuteRound_MonsterAttackDodged_LogsDodgeResult()
    {
        var player = CreatePlayer();
        Run(player, [CreateMonster(dodged: true)]);
        AssertLog(LogLevel.Trace, AttackLog, ("MonsterName", "Goblin"), ("PlayerName", "Hero"), ("StandardDamage", 0), ("ElementalDamage", 0), ("IsDodged", true), ("HealthBefore", 100), ("HealthAfter", 100));
    }

    [TestMethod]
    public void ExecuteRound_MonsterKillsPlayer_LogsInterruption()
    {
        var player = CreatePlayer(health: 5);
        var later = CreateMonster("Later", speed: 1);
        Run(player, [CreateMonster(), later]);
        AssertLog(LogLevel.Debug, MonsterDeathPlayer, ("PlayerName", "Hero"), ("MonsterName", "Goblin"), ("TurnPosition", 2));
        Assert.AreEqual(0, later.AttackCount);
        AssertNoLog(Complete, TimeStart);
    }

    [TestMethod]
    public void ExecuteRound_MonsterTurn_LogsEffectAdvancement()
    {
        var monster = CreateMonster();
        var effect = AddStatus(monster);
        Run(CreatePlayer(), [monster]);
        AssertLog(LogLevel.Trace, MonsterEffects, ("MonsterName", "Goblin"), ("ActiveEffectCount", 1));
        Assert.AreEqual(2, effect.RemainingDuration);
    }

    [TestMethod]
    public void ExecuteRound_MonsterTurn_LogsTurnCompletion()
    {
        Run(CreatePlayer(), [CreateMonster()]);
        AssertLog(LogLevel.Trace, MonsterComplete, ("MonsterName", "Goblin"), ("TurnPosition", 2), ("CurrentHealth", 100));
    }

    [TestMethod]
    public void ExecuteRound_CompletedRound_LogsTimeAdvancementStart()
    {
        Run(CreatePlayer(), [CreateMonster()]);
        AssertLog(LogLevel.Trace, TimeStart, ("PlayerName", "Hero"));
    }

    [TestMethod]
    public void ExecuteRound_CompletedRound_LogsMonsterSkillCounts()
    {
        var monster = CreateMonster();
        var skill = CreateSkill("A");
        monster.Skills.Add(skill);
        Run(CreatePlayer(), [monster]);
        AssertLog(LogLevel.Trace, MonsterSkills, ("MonsterName", "Goblin"), ("SkillCount", 1));
        Assert.AreEqual(2, skill.ElapsedTime);
    }

    [TestMethod]
    public void ExecuteRound_CompletedRound_LogsPlayerSkillCount()
    {
        var player = CreatePlayer();
        var skill = CreateSkill("A");
        player.Archetype.Skills.Add(skill);
        Run(player, [CreateMonster()]);
        AssertLog(LogLevel.Trace, PlayerSkills, ("PlayerName", "Hero"), ("SkillCount", 1));
        Assert.AreEqual(2, skill.ElapsedTime);
    }

    [TestMethod]
    public void ExecuteRound_CompletedRound_LogsResourceRecovery()
    {
        var player = CreatePlayer();
        Run(player, [CreateMonster()]);
        AssertResource(5, 7);
        Assert.AreEqual(7, player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void ExecuteRound_FullPlayerResources_LogsUnchangedResources()
    {
        Run(CreatePlayer(resource: 10), [CreateMonster()]);
        AssertResource(10, 10);
    }

    [TestMethod]
    public void ExecuteRound_CompletedRound_LogsTimeAdvancementSummary()
    {
        var player = CreatePlayer();
        player.Archetype.Skills.Add(CreateSkill("Player skill"));
        var monster = CreateMonster();
        monster.Skills.Add(CreateSkill("A"));
        monster.Skills.Add(CreateSkill("B"));
        Run(player, [monster]);
        AssertLog(LogLevel.Trace, TimeComplete, ("PlayerName", "Hero"), ("MonsterSkillCount", 2), ("PlayerSkillCount", 1));
    }

    [TestMethod]
    public void ExecuteRound_MultipleMonsters_LogsTimeAdvancementOnce()
    {
        var player = CreatePlayer();
        Run(player, [CreateMonster(), CreateMonster("Orc")]);
        Assert.AreEqual(1, Count(TimeStart));
        Assert.AreEqual(1, Count(TimeComplete));
        AssertResource(5, 7);
        Assert.AreEqual(7, player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void ExecuteRound_PlayerDeath_DoesNotLogTimeAdvancement()
    {
        var player = CreatePlayer(health: 5);
        Run(player, [CreateMonster()]);
        AssertNoLog(TimeStart, TimeComplete, Resource, PlayerSkills, MonsterSkills);
        Assert.AreEqual(5, player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void ExecuteRound_ResourceRecoveryFails_DoesNotLogCompletion()
    {
        var player = CreatePlayer();
        // Public APIs reject negative recovery rates. Simulate corrupted persisted state
        // to exercise the actual recovery failure rather than mocking a nonvirtual method.
        var property = typeof(Archetype).GetProperty(nameof(Archetype.RecoveryRate))!;
        property.SetValue(player.Archetype, -1);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => Run(player, [CreateMonster()]));
        AssertLog(LogLevel.Trace, TimeStart, ("PlayerName", "Hero"));
        AssertNoLog(Resource, TimeComplete, Complete);
        Assert.AreEqual(5, player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void ExecuteRound_Success_LogsEventsInExecutionOrder()
    {
        Run(CreatePlayer(), [CreateMonster()]);
        CollectionAssert.AreEqual(new[] { Start, Schedule, PlayerStart, PlayerEffects, Display, PlayerComplete, MonsterStart, Dot, AttackLog, MonsterEffects, Display, MonsterComplete, TimeStart, MonsterSkills, PlayerSkills, Resource, TimeComplete, Display, Complete }, Sequence());
    }

    [TestMethod]
    public void ExecuteRound_DoTDeath_LogsCleanupBeforeDisplayingActions()
    {
        var monster = CreateMonster(health: 5);
        AddDot(monster, 10);
        var observedCleanup = false;
        Run(CreatePlayer(), [monster], display: () => { if (monster.CurrentHealth <= 0) { Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count); observedCleanup = true; } });
        Assert.IsTrue(observedCleanup);
        AssertOrder(Dot, DotDeath, Cleanup, Display, TimeStart);
    }

    [TestMethod]
    public void ExecuteRound_SkippedMonster_DoesNotLogEffectAdvancement()
    {
        var monster = CreateMonster();
        var effect = AddStatus(monster);
        Run(CreatePlayer(), [monster], () => monster.CurrentHealth = 0);
        AssertNoLog(MonsterEffects, MonsterComplete, Dot, AttackLog);
        Assert.AreEqual(3, effect.RemainingDuration);
    }

    [TestMethod]
    public void ExecuteRound_DisplayActions_LogsEachSuccessfulInvocation()
    {
        var calls = 0;
        Run(CreatePlayer(), [CreateMonster()], display: () => { Assert.AreEqual(calls, Count(Display)); calls++; });
        Assert.AreEqual(3, calls);
        Assert.AreEqual(calls, Count(Display));
        Assert.IsTrue(Logs().Where(l => Equals(l.Properties["{OriginalFormat}"], Display)).All(l => l.Level == LogLevel.Trace));
    }

    [TestMethod]
    public void ExecuteRound_CallbackFailure_DoesNotLogRoundCompletion()
    {
        var expected = new InvalidOperationException("Display failed");
        var actual = Assert.ThrowsException<InvalidOperationException>(() => Run(CreatePlayer(), [CreateMonster()], display: () => throw expected));
        Assert.AreSame(expected, actual);
        AssertNoLog(Display, PlayerComplete, TimeStart, Complete);
    }

    [TestMethod]
    public void ExecuteRound_RepeatedRounds_LogsIndependentRoundState()
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        Run(player, [monster]);
        Run(player, [monster]);
        AssertLog(LogLevel.Debug, Start, ("CurrentHealth", 100));
        AssertLog(LogLevel.Debug, Start, ("CurrentHealth", 90));
        AssertResource(5, 7);
        AssertResource(7, 9);
        Assert.AreEqual(2, Count(Complete));
        Assert.AreEqual(80, player.CurrentHealth);
    }
}