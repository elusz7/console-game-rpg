using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGame.Helpers.AdventureEnums;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.LoggingTests;

[TestClass]
public class CombatHelperLoggingTests
{
    private Mock<IInputManager> _input = null!;
    private Mock<IOutputManager> _output = null!;
    private Mock<ILogger<CombatHelper>> _logger = null!;
    private Mock<ILogger<CombatRoundCoordinator>> _roundLogger = null!;
    private EquipmentHelper _equipmentHelper = null!;
    private CombatConsumableHelper _consumableHelper = null!;
    private CombatItemHelper _itemHelper = null!;
    private CombatRoundCoordinator _round = null!;
    private CombatDisplayHelper _display = null!;
    private CombatSkillHelper _skills = null!;
    private CombatHelper _helper = null!;
    private Player _player = null!;
    private readonly Queue<int> _choices = new();

    [TestInitialize]
    public void Setup()
    {
        _input = new Mock<IInputManager>();
        _output = new Mock<IOutputManager>();
        _logger = new Mock<ILogger<CombatHelper>>();
        _roundLogger = new Mock<ILogger<CombatRoundCoordinator>>();
        _logger.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(true);
        _choices.Clear();
        _input.Setup(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>())).Returns(() => _choices.Dequeue());
        _input.Setup(i => i.ReadString(It.IsAny<string>(), It.IsAny<string[]>())).Returns("n");
        _equipmentHelper = new EquipmentHelper(
            _input.Object,
            _output.Object, NullLogger<EquipmentHelper>.Instance);
        _consumableHelper = new CombatConsumableHelper(_input.Object,
            _output.Object, NullLogger<CombatConsumableHelper>.Instance);
        _itemHelper = new CombatItemHelper(_equipmentHelper, _consumableHelper);
        _round = new CombatRoundCoordinator(new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance), _roundLogger.Object, NullLogger<DamageResolver>.Instance);
        _display = new CombatDisplayHelper(new CombatActionDisplayHelper(_output.Object), new CombatMenuDisplayHelper(_output.Object));
        _skills = new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance);
        _helper = new CombatHelper(_input.Object, _output.Object, _itemHelper, _round, _display, _skills, _logger.Object);
        _player = new Player(RandomProvider(0.99)) { Name = "Hero", Level = 1, MaxHealth = 100, CurrentHealth = 100, Archetype = new Archetype(100, 0) { Name = "Warrior", ResourceName = "Energy", Speed = 10, ArchetypeType = ArchetypeType.Martial, Skills = [] } };
        _player.Inventory = new Inventory { Player = _player, Items = [], Runes = [], Ingredients = [], Capacity = 100 };
    }

    private static IRandomProvider RandomProvider(double roll)
    {
        var random = new Mock<IRandomProvider>();
        random.Setup(r => r.NextDouble()).Returns(roll);
        return random.Object;
    }

    // Real incoming damage resolution; only the monster's outgoing action is scripted.
    private sealed class ScriptedMonster(IRandomProvider random) : Monster(random)
    {
        public int Attacks { get; private set; }
        public int EndAfter { get; init; } = 1;
        public bool KillPlayer { get; init; }
        public override AttackResolutionResult Attack(IPlayer target)
        {
            Attacks++;
            if (KillPlayer) target.CurrentHealth = 0;
            if (Attacks >= EndAfter) CurrentHealth = 0;
            return new AttackResolutionResult(0, 0, DamageType.Martial, 0, 0, null, false, KillPlayer);
        }
    }

    private static ScriptedMonster CreateMonster(string name = "Goblin", int health = 100, double roll = 0.99, int rounds = 1, bool lethal = false) => new(RandomProvider(roll)) { Name = name, Level = 1, CurrentHealth = health, MaxHealth = health, AggressionLevel = 1, AttackPower = 20, DefensePower = 0, Resistance = 0, DamageType = DamageType.Martial, DodgeChance = 0, Skills = [], EndAfter = rounds, KillPlayer = lethal };

    private void Run(List<Monster> monsters, params int[] choices)
    {
        foreach (var choice in choices) _choices.Enqueue(choice);
        _helper.CombatRunner(_player, monsters);
    }

    private void EquipWeapon()
    {
        var weapon = new Weapon { Name = "Sword", RequiredLevel = 1, AttackPower = 20, DamageType = DamageType.Martial, Durability = 50, Inventory = _player.Inventory };
        _player.Inventory.Items.Add(weapon);
        _player.Equip(weapon);
    }

    private void AddSkill(TargetType target = TargetType.SingleEnemy)
    {
        var skill = new MagicSkill { Name = "Fireball", Description = "Test spell", RequiredLevel = 1, Power = 20, Cost = 10, Cooldown = 2, TargetType = target, SkillCategory = SkillCategory.Basic, DamageType = DamageType.Magical };
        skill.InitializeSkill(1);
        _player.Archetype.Skills.Add(skill);
    }

    // Force failures after the menu has accepted an otherwise usable skill.
    private sealed class ThrowingSkill(Exception failure) : MagicSkill
    {
        public override SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null) => throw failure;
    }

    private void AddThrowingSkill(Exception failure)
    {
        var skill = new ThrowingSkill(failure) { Name = "Fireball", Description = "Test spell", RequiredLevel = 1, Power = 20, Cost = 10, Cooldown = 2, TargetType = TargetType.SingleEnemy, SkillCategory = SkillCategory.Basic, DamageType = DamageType.Magical };
        skill.InitializeSkill(1);
        _player.Archetype.Skills.Add(skill);
    }

    private void AddPotion(ConsumableType type = ConsumableType.Health)
    {
        var potion = new Consumable { Name = "Potion", RequiredLevel = 1, Power = 20, Durability = 1, ConsumableType = type, Inventory = _player.Inventory };
        _player.Inventory.Items.Add(potion);
        _input.Setup(i => i.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string>())).Returns(potion);
    }

    private void SelectMonster(Monster? monster) => _input.Setup(i => i.Selector(It.IsAny<List<Monster>>(), It.IsAny<Func<Monster, string>>(), It.IsAny<string>(), It.IsAny<Func<Monster, ConsoleColor>>())).Returns(monster);
    private void FollowUpYes() => _input.Setup(i => i.ReadString(It.IsAny<string>(), It.IsAny<string[]>())).Returns("y");
    private static void AddDot(ITargetable target, int power) => target.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.ElementalDamageOverTime, new ElementalDamageOverTimeEffectKey(ElementType.Fire), power, 3));

    private sealed record LogEntry(LogLevel Level, Dictionary<string, object?> Properties, Exception? Exception)
    {
        public string Template => (string)Properties["{OriginalFormat}"]!;
    }

    private static List<LogEntry> ReadLogs<T>(Mock<ILogger<T>> logger) => logger.Invocations.Where(i => i.Method.Name == nameof(ILogger.Log)).Select(i => new LogEntry((LogLevel)i.Arguments[0], ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value), i.Arguments[3] as Exception)).ToList();
    private List<LogEntry> Logs() => ReadLogs(_logger);
    private static LogEntry Find(List<LogEntry> logs, LogLevel level, string template, params (string Key, object? Value)[] properties)
    {
        var matches = logs.Where(l => l.Template == template && properties.All(p => l.Properties.TryGetValue(p.Key, out var value) && Equals(value, p.Value))).ToList();
        Assert.AreEqual(1, matches.Count, $"Expected one matching log: {template}");
        Assert.AreEqual(level, matches[0].Level);
        return matches[0];
    }
    private LogEntry AssertLog(LogLevel level, string template, params (string Key, object? Value)[] properties) => Find(Logs(), level, template, properties);
    private int Count(string template) => Logs().Count(l => l.Template == template);
    private void NoLog(params string[] templates) { foreach (var template in templates) Assert.AreEqual(0, Count(template), template); }
    private void AssertOrder(params string[] templates)
    {
        var actual = Logs().Select(l => l.Template).ToArray();
        var index = -1;
        foreach (var template in templates) { index = Array.FindIndex(actual, index + 1, t => t == template); Assert.IsTrue(index >= 0, template); }
    }

    private const string Start = "Combat encounter started for player {PlayerName}. Level: {PlayerLevel}, Health: {CurrentHealth}, Living monsters: {LivingMonsterCount}";
    private const string Restore = "Restored resources at encounter start for player {PlayerName}. Resource before: {ResourceBefore}, Resource after: {ResourceAfter}";
    private const string Config = "Configured damage resolution logging for player {PlayerName} and {MonsterCount} monsters.";
    private const string Round = "Starting combat round {RoundNumber} for player {PlayerName}. Health: {CurrentHealth}, Resource: {CurrentResource}, Living monsters: {LivingMonsterCount}";
    private const string Victory = "Combat encounter ended in victory for player {PlayerName}. Rounds started: {RoundCount}, Remaining health: {CurrentHealth}, Remaining resource: {CurrentResource}, Monsters defeated: {DefeatedMonsterCount}";
    private const string Defeat = "Combat encounter ended in defeat for player {PlayerName}. Rounds started: {RoundCount}, Health: {CurrentHealth}, Remaining monsters: {LivingMonsterCount}";
    private const string Cleanup = "Completed combat encounter cleanup for player {PlayerName}. Monster effects cleared for {MonsterCount} monsters.";
    private const string Stats = "Monster {MonsterName} combat statistics. Health: {CurrentHealth}/{MaxHealth}, Damage type: {DamageType}, Attack: {AttackPower}, Defense: {DefensePower}, Resistance: {Resistance}";
    private const string Dot = "Processed damage-over-time effects for player {PlayerName}. Health before: {HealthBefore}, Health after: {HealthAfter}, Target died: {TargetDied}";
    private const string DotDeath = "Player {PlayerName} was defeated by damage-over-time effects before selecting a combat action.";
    private const string Unavailable = "Combat action selection cancelled or unavailable for player {PlayerName}.";
    private const string ActionResult = "Combat action {ActionType} resolved for player {PlayerName}. Turn consumed: {TurnConsumed}, Defeated targets: {DeadTargetCount}";
    private const string DeathCleanup = "Completed combat death cleanup for monster {MonsterName} following player action {ActionType}.";
    private const string Consumed = "Combat turn consumed for player {PlayerName} by action {ActionType}.";
    private const string Option = "Player {PlayerName} selected combat option {CombatOption}. Available options: {OptionCount}";
    private const string Availability = "Evaluated skill availability for player {PlayerName}. Usable skills: {UsableSkillCount}, Waiting skills: {WaitingSkillCount}, Current resource: {CurrentResource}";
    private const string NoSkills = "No usable combat skills available for player {PlayerName}. Waiting skills: {WaitingSkillCount}";
    private const string SkillCancel = "Skill selection cancelled for player {PlayerName}.";
    private const string SkillTargetCancel = "Target selection cancelled for skill {SkillName} by player {PlayerName}.";
    private const string SkillSelected = "Player {PlayerName} selected skill {SkillName}. Target type: {TargetType}, Selected target: {TargetName}";
    private const string Skip = "Player {PlayerName} skipped their combat turn.";
    private const string AttackStart = "Player {PlayerName} is attacking monster {MonsterName}. Target health: {CurrentHealth}";
    private const string AttackDone = "Player {PlayerName} completed attack against monster {MonsterName}. Standard damage: {StandardDamage}, Elemental damage: {ElementalDamage}, Dodged: {IsDodged}, Target died: {TargetDied}, Remaining target health: {CurrentHealth}";
    private const string EquipmentReject = "Attack prevented for player {PlayerName} because of an equipment issue. Reason: {Reason}";
    private const string SkillStart = "Player {PlayerName} is activating skill {SkillName}. Category: {SkillCategory}, Target type: {TargetType}, Resource before: {ResourceBefore}";
    private const string SkillReject = "Skill {SkillName} activation rejected for player {PlayerName}. Exception type: {ExceptionType}, Reason: {Reason}";
    private const string SkillWarning = "Skill {SkillName} activation failed for player {PlayerName} because of invalid skill state.";
    private const string SkillDone = "Player {PlayerName} successfully activated skill {SkillName}. Resource before: {ResourceBefore}, Resource after: {ResourceAfter}, Defeated targets: {DeadTargetCount}";
    private const string FollowCancel = "Attack target selection cancelled for player {PlayerName}.";
    private const string PotionReject = "Consumable use cancelled or unsuccessful for player {PlayerName}.";
    private const string PotionDone = "Player {PlayerName} successfully used a consumable. Health before: {HealthBefore}, Health after: {HealthAfter}, Resource before: {ResourceBefore}, Resource after: {ResourceAfter}";
    private const string Target = "Combat target selection for purpose {Purpose}. Available targets: {TargetCount}, Selected target: {TargetName}, Cancelled: {IsCancelled}";
    private const string FollowOffer = "Player {PlayerName} responded to follow-up attack offer. Accepted: {FollowUpAccepted}, Available targets: {TargetCount}";
    private const string FollowDone = "Follow-up attack resolved for player {PlayerName}. Attack consumed turn: {TurnConsumed}, Defeated targets: {DeadTargetCount}";

    [TestMethod]
    public void Constructor_NullInputManager_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new CombatHelper(null!, _output.Object, _itemHelper, _round, _display, _skills, _logger.Object));
        Assert.AreEqual("inputManager", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new CombatHelper(_input.Object, null!, _itemHelper, _round, _display, _skills, _logger.Object));
        Assert.AreEqual("outputManager", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullItemHelper_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new CombatHelper(_input.Object, _output.Object, null!, _round, _display, _skills, _logger.Object));
        Assert.AreEqual("itemHelper", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullRoundCoordinator_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new CombatHelper(_input.Object, _output.Object, _itemHelper, null!, _display, _skills, _logger.Object));
        Assert.AreEqual("roundCoordinator", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullDisplayHelper_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new CombatHelper(_input.Object, _output.Object, _itemHelper, _round, null!, _skills, _logger.Object));
        Assert.AreEqual("displayHelper", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullCombatSkillHelper_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new CombatHelper(_input.Object, _output.Object, _itemHelper, _round, _display, null!, _logger.Object));
        Assert.AreEqual("combatSkillHelper", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new CombatHelper(_input.Object, _output.Object, _itemHelper, _round, _display, _skills, null!));
        Assert.AreEqual("logger", ex.ParamName);
    }

    [TestMethod]
    public void CombatDisplayHelper_Constructor_NullActionDisplayHelper_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new CombatDisplayHelper(null!, new CombatMenuDisplayHelper(_output.Object)));
        Assert.AreEqual("actionDisplayHelper", ex.ParamName);
    }

    [TestMethod]
    public void CombatDisplayHelper_Constructor_NullMenuDisplayHelper_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new CombatDisplayHelper(new CombatActionDisplayHelper(_output.Object), null!));
        Assert.AreEqual("menuDisplayHelper", ex.ParamName);
    }

    [TestMethod]
    public void CombatRoundCoordinator_Constructor_NullDamageResolverLogger_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new CombatRoundCoordinator(new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance), _roundLogger.Object, null!));
        Assert.AreEqual("damageResolverLogger", ex.ParamName);
    }

    [TestMethod]
    public void CombatRunner_NullPlayer_DoesNotLogEncounter()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _helper.CombatRunner(null!, []));
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void CombatRunner_NullMonsters_DoesNotLogEncounter()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _helper.CombatRunner(_player, null!));
        Assert.AreEqual(0, Logs().Count);
    }

    [TestMethod]
    public void CombatRunner_ValidEncounter_LogsEncounterStart()
    {
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Information, Start, ("PlayerName", "Hero"), ("PlayerLevel", 1), ("CurrentHealth", 100), ("LivingMonsterCount", 1));
    }

    [TestMethod]
    public void CombatRunner_ValidEncounter_LogsResourceRestoration()
    {
        _player.Archetype.UseResource(60);
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Debug, Restore, ("ResourceBefore", 40), ("ResourceAfter", 100));
    }

    [TestMethod]
    public void CombatRunner_ValidEncounter_LogsDamageResolverConfiguration()
    {
        Run([CreateMonster()], 3);
        Find(ReadLogs(_roundLogger), LogLevel.Trace, Config, ("PlayerName", "Hero"), ("MonsterCount", 1));
    }

    [TestMethod]
    public void CombatRunner_MultipleRounds_LogsSequentialRoundNumbers()
    {
        Run([CreateMonster(rounds: 2)], 3, 3);
        CollectionAssert.AreEqual(new[] { 1, 2 }, Logs().Where(l => l.Template == Round).Select(l => (int)l.Properties["RoundNumber"]!).ToArray());
    }

    [TestMethod]
    public void CombatRunner_Victory_LogsEncounterVictory()
    {
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Information, Victory, ("RoundCount", 1), ("DefeatedMonsterCount", 1), ("CurrentHealth", 100));
        NoLog(Defeat);
    }

    [TestMethod]
    public void CombatRunner_PlayerDefeated_LogsEncounterDefeat()
    {
        Run([CreateMonster(lethal: true)], 3);
        AssertLog(LogLevel.Information, Defeat, ("RoundCount", 1), ("CurrentHealth", 0));
        NoLog(Victory);
    }

    [TestMethod]
    public void CombatRunner_NoLivingMonsters_DoesNotLogRoundStart()
    {
        Run([CreateMonster(health: 0)]);
        NoLog(Round);
    }

    [TestMethod]
    public void CombatRunner_Success_LogsCleanup()
    {
        var monster = CreateMonster();
        AddDot(_player, 1);
        AddDot(monster, 1);
        Run([monster], 3);
        AssertLog(LogLevel.Debug, Cleanup, ("MonsterCount", 1));
        Assert.AreEqual(0, _player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void CombatRunner_Exception_LogsCleanup()
    {
        var expected = new InvalidOperationException("Input failed");
        _input.Setup(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>())).Throws(expected);
        var monster = CreateMonster();
        AddDot(_player, 1);
        AddDot(monster, 1);
        Assert.ThrowsException<InvalidOperationException>(() => Run([monster]));
        AssertLog(LogLevel.Debug, Cleanup, ("MonsterCount", 1));
        Assert.AreEqual(0, _player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void CombatRunner_Exception_DoesNotLogVictoryOrDefeat()
    {
        var expected = new InvalidOperationException("Input failed");
        _input.Setup(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>())).Throws(expected);
        var monster = CreateMonster();
        AddDot(_player, 1);
        AddDot(monster, 1);
        Assert.ThrowsException<InvalidOperationException>(() => Run([monster]));
        NoLog(Victory, Defeat);
    }

    [TestMethod]
    public void CombatRunner_Exception_PropagatesOriginalException()
    {
        var expected = new InvalidOperationException("Input failed");
        _input.Setup(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>())).Throws(expected);
        var monster = CreateMonster();
        AddDot(_player, 1);
        AddDot(monster, 1);
        var actual = Assert.ThrowsException<InvalidOperationException>(() => Run([monster]));
        Assert.AreSame(expected, actual);
    }

    [TestMethod]
    public void CombatRunner_TraceEnabled_LogsMonsterCombatStatistics()
    {
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Trace, Stats, ("MonsterName", "Goblin"), ("CurrentHealth", 100), ("MaxHealth", 100), ("AttackPower", 20), ("DefensePower", 0), ("Resistance", 0));
    }

    [TestMethod]
    public void CombatRunner_TraceDisabled_DoesNotLogMonsterCombatStatistics()
    {
        _logger.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(false);
        Run([CreateMonster()], 3);
        NoLog(Stats);
        _logger.Verify(l => l.IsEnabled(LogLevel.Trace), Times.Once());
    }

    [TestMethod]
    public void CombatRunner_PlayerDoT_LogsHealthChanges()
    {
        AddDot(_player, 10);
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Trace, Dot, ("HealthBefore", 100), ("HealthAfter", 90), ("TargetDied", false));
    }

    [TestMethod]
    public void CombatRunner_PlayerKilledByDoT_LogsDeath()
    {
        _player.CurrentHealth = 5;
        AddDot(_player, 10);
        Run([CreateMonster()]);
        AssertLog(LogLevel.Debug, DotDeath, ("PlayerName", "Hero"));
    }

    [TestMethod]
    public void CombatRunner_PlayerKilledByDoT_DoesNotLogActionSelection()
    {
        _player.CurrentHealth = 5;
        AddDot(_player, 10);
        Run([CreateMonster()]);
        NoLog(Option, ActionResult, Consumed);
        _input.Verify(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>()), Times.Never());
    }

    [TestMethod]
    public void CombatRunner_PlayerSelectsAction_LogsCombatOption()
    {
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Trace, Option, ("CombatOption", CombatOptions.SkipTurn), ("OptionCount", 3));
    }

    [TestMethod]
    public void CombatRunner_ActionCancelled_LogsUnavailableAction()
    {
        SelectMonster(null);
        Run([CreateMonster(), CreateMonster("Orc")], 1, 3);
        AssertLog(LogLevel.Trace, Unavailable, ("PlayerName", "Hero"));
    }

    [TestMethod]
    public void CombatRunner_ActionCompleted_LogsActionResult()
    {
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "SkipTurnAction"), ("TurnConsumed", true), ("DeadTargetCount", 0));
    }

    [TestMethod]
    public void CombatRunner_TurnConsumed_LogsTurnConsumption()
    {
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "SkipTurnAction"));
    }

    [TestMethod]
    public void CombatRunner_PlayerSkipsTurn_LogsSkippedTurn()
    {
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Debug, Skip, ("PlayerName", "Hero"));
    }

    [TestMethod]
    public void CombatRunner_PlayerAttacks_LogsAttackAttempt()
    {
        EquipWeapon();
        Run([CreateMonster()], 1);
        AssertLog(LogLevel.Trace, AttackStart, ("MonsterName", "Goblin"), ("CurrentHealth", 100));
    }

    [TestMethod]
    public void CombatRunner_SuccessfulAttack_LogsDamageResult()
    {
        EquipWeapon();
        Run([CreateMonster()], 1);
        AssertLog(LogLevel.Debug, AttackDone, ("StandardDamage", 20), ("ElementalDamage", 0), ("IsDodged", false), ("CurrentHealth", 80));
    }

    [TestMethod]
    public void CombatRunner_DodgedAttack_LogsDodgeOutcome()
    {
        EquipWeapon();
        Run([CreateMonster(roll: 0.0)], 1);
        AssertLog(LogLevel.Debug, AttackDone, ("IsDodged", true), ("StandardDamage", 0), ("CurrentHealth", 100));
    }

    [TestMethod]
    public void CombatRunner_AttackKillsMonster_LogsTargetDeath()
    {
        EquipWeapon();
        var monster = CreateMonster(health: 10);
        Run([monster], 1);
        AssertLog(LogLevel.Debug, AttackDone, ("TargetDied", true));
        Assert.AreEqual(0, monster.Attacks);
    }

    [TestMethod]
    public void CombatRunner_AttackKillsMonster_LogsDeathCleanup()
    {
        EquipWeapon();
        Run([CreateMonster(health: 10)], 1);
        AssertLog(LogLevel.Debug, DeathCleanup, ("MonsterName", "Goblin"), ("ActionType", "AttackAction"));
    }

    [TestMethod]
    public void CombatRunner_EquipmentException_LogsRejectedAttack()
    {
        Run([CreateMonster()], 1, 3);
        var log = AssertLog(LogLevel.Debug, EquipmentReject, ("PlayerName", "Hero"));
        Assert.IsInstanceOfType(log.Exception, typeof(EquipmentException));
        Assert.AreEqual(log.Exception.Message, log.Properties["Reason"]);
        NoLog(AttackDone);
    }

    [TestMethod]
    public void CombatRunner_SkillSelection_LogsAvailability()
    {
        AddSkill();
        Run([CreateMonster()], 2, 1);
        AssertLog(LogLevel.Trace, Availability, ("UsableSkillCount", 1), ("WaitingSkillCount", 0), ("CurrentResource", 100));
    }

    [TestMethod]
    public void CombatRunner_NoUsableSkills_LogsUnavailableSkills()
    {
        Run([CreateMonster()], 2, 3);
        AssertLog(LogLevel.Debug, NoSkills, ("WaitingSkillCount", 0));
    }

    [TestMethod]
    public void CombatRunner_SkillSelectionCancelled_LogsCancellation()
    {
        AddSkill();
        Run([CreateMonster()], 2, -1, 3);
        AssertLog(LogLevel.Trace, SkillCancel);
        NoLog(SkillStart);
    }

    [TestMethod]
    public void CombatRunner_SkillTargetCancelled_LogsCancellation()
    {
        AddSkill();
        SelectMonster(null);
        Run([CreateMonster(), CreateMonster("Orc")], 2, 1, 3);
        AssertLog(LogLevel.Trace, SkillTargetCancel, ("SkillName", "Fireball"));
        NoLog(SkillStart);
    }

    [TestMethod]
    public void CombatRunner_SkillSelected_LogsSkillDetails()
    {
        AddSkill();
        Run([CreateMonster()], 2, 1);
        AssertLog(LogLevel.Debug, SkillSelected, ("SkillName", "Fireball"), ("TargetType", TargetType.SingleEnemy), ("TargetName", "Goblin"));
    }

    [TestMethod]
    public void CombatRunner_SkillActivation_LogsAttempt()
    {
        AddSkill();
        Run([CreateMonster()], 2, 1);
        AssertLog(LogLevel.Debug, SkillStart, ("SkillName", "Fireball"), ("ResourceBefore", 100));
    }

    [TestMethod]
    public void CombatRunner_SkillActivationSuccess_LogsResourceConsumption()
    {
        AddSkill();
        Run([CreateMonster()], 2, 1);
        AssertLog(LogLevel.Debug, SkillDone, ("ResourceBefore", 100), ("ResourceAfter", 90), ("DeadTargetCount", 0));
    }

    [TestMethod]
    public void CombatRunner_SkillCooldownException_LogsDebugRejection()
    {
        var expected = new SkillCooldownException("Scripted activation failure");
        AddThrowingSkill(expected);
        Run([CreateMonster()], 2, 1, 3);
        var log = AssertLog(LogLevel.Debug, SkillReject, ("SkillName", "Fireball"), ("ExceptionType", expected.GetType().Name), ("Reason", expected.Message));
        Assert.AreSame(expected, log.Exception);
        NoLog(SkillDone);
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", false));
    }

    [TestMethod]
    public void CombatRunner_SkillResourceException_LogsDebugRejection()
    {
        var expected = new SkillResourceException("Scripted activation failure");
        AddThrowingSkill(expected);
        Run([CreateMonster()], 2, 1, 3);
        var log = AssertLog(LogLevel.Debug, SkillReject, ("SkillName", "Fireball"), ("ExceptionType", expected.GetType().Name), ("Reason", expected.Message));
        Assert.AreSame(expected, log.Exception);
        NoLog(SkillDone);
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", false));
    }

    [TestMethod]
    public void CombatRunner_InvalidTargetException_LogsDebugRejection()
    {
        var expected = new InvalidTargetException("Scripted activation failure");
        AddThrowingSkill(expected);
        Run([CreateMonster()], 2, 1, 3);
        var log = AssertLog(LogLevel.Debug, SkillReject, ("SkillName", "Fireball"), ("ExceptionType", expected.GetType().Name), ("Reason", expected.Message));
        Assert.AreSame(expected, log.Exception);
        NoLog(SkillDone);
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", false));
    }

    [TestMethod]
    public void CombatRunner_InvalidSkillLevelException_LogsWarning()
    {
        var expected = new InvalidSkillLevelException("Scripted activation failure");
        AddThrowingSkill(expected);
        Run([CreateMonster()], 2, 1, 3);
        var log = AssertLog(LogLevel.Warning, SkillWarning, ("SkillName", "Fireball"));
        Assert.AreSame(expected, log.Exception);
        NoLog(SkillDone);
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", false));
    }

    [TestMethod]
    public void CombatRunner_InvalidSkillConfigurationException_LogsWarning()
    {
        var expected = new InvalidSkillConfigurationException("Scripted activation failure");
        AddThrowingSkill(expected);
        Run([CreateMonster()], 2, 1, 3);
        var log = AssertLog(LogLevel.Warning, SkillWarning, ("SkillName", "Fireball"));
        Assert.AreSame(expected, log.Exception);
        NoLog(SkillDone);
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", false));
    }

    [TestMethod]
    public void CombatRunner_SkillKillsMultipleMonsters_LogsDeathCount()
    {
        AddSkill(TargetType.AllEnemies);
        Run([CreateMonster(health: 10), CreateMonster("Orc", health: 10)], 2, 1);
        AssertLog(LogLevel.Debug, SkillDone, ("DeadTargetCount", 2));
        Assert.AreEqual(2, Count(DeathCleanup));
    }

    [TestMethod]
    public void CombatRunner_ConsumableUsed_LogsHealthChanges()
    {
        _player.CurrentHealth = 70;
        AddPotion();
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Debug, PotionDone, ("HealthBefore", 70), ("HealthAfter", 90));
    }

    [TestMethod]
    public void CombatRunner_ConsumableUsed_LogsResourceChanges()
    {
        AddPotion(ConsumableType.Resource);
        _input.Setup(i => i.ReadInt(It.IsAny<string>(), It.IsAny<int?>(), It.IsAny<bool>())).Returns(() => { _player.Archetype.UseResource(40); return 3; });
        Run([CreateMonster()]);
        AssertLog(LogLevel.Debug, PotionDone, ("ResourceBefore", 60), ("ResourceAfter", 80));
    }

    [TestMethod]
    public void CombatRunner_ConsumableCancelled_LogsUnsuccessfulUsage()
    {
        AddPotion();
        _input.Setup(i => i.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string>())).Returns((Item?)null);
        Run([CreateMonster()], 3, 4);
        AssertLog(LogLevel.Debug, PotionReject);
        NoLog(PotionDone, FollowOffer);
    }

    [TestMethod]
    public void CombatRunner_FollowUpAttackAccepted_LogsAcceptance()
    {
        EquipWeapon();
        AddPotion();
        FollowUpYes();
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Trace, FollowOffer, ("FollowUpAccepted", true), ("TargetCount", 1));
    }

    [TestMethod]
    public void CombatRunner_FollowUpAttackCompleted_LogsOutcome()
    {
        EquipWeapon();
        AddPotion();
        FollowUpYes();
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Trace, FollowDone, ("TurnConsumed", true), ("DeadTargetCount", 0));
    }

    [TestMethod]
    public void CombatRunner_FollowUpAttackDeclined_LogsRejection()
    {
        AddPotion();
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Trace, FollowOffer, ("FollowUpAccepted", false));
        NoLog(FollowDone, AttackStart);
    }

    [TestMethod]
    public void CombatRunner_FollowUpTargetCancelled_LogsCancellation()
    {
        AddPotion();
        FollowUpYes();
        SelectMonster(null);
        Run([CreateMonster(), CreateMonster("Orc")], 3);
        AssertLog(LogLevel.Trace, FollowCancel);
        AssertLog(LogLevel.Trace, FollowDone, ("TurnConsumed", false), ("DeadTargetCount", 0));
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "UseConsumableAction"));
    }

    [TestMethod]
    public void CombatRunner_FollowUpAttackKillsMonster_LogsDeathCleanup()
    {
        EquipWeapon();
        AddPotion();
        FollowUpYes();
        Run([CreateMonster(health: 10)], 3);
        AssertLog(LogLevel.Debug, DeathCleanup, ("MonsterName", "Goblin"), ("ActionType", "UseConsumableAction"));
    }

    [TestMethod]
    public void CombatRunner_TargetSelected_LogsTargetDetails()
    {
        EquipWeapon();
        var monster = CreateMonster();
        SelectMonster(monster);
        Run([monster, CreateMonster("Orc")], 1);
        AssertLog(LogLevel.Trace, Target, ("Purpose", "attack"), ("TargetCount", 2), ("TargetName", "Goblin"), ("IsCancelled", false));
    }

    [TestMethod]
    public void CombatRunner_TargetCancelled_LogsCancellation()
    {
        SelectMonster(null);
        Run([CreateMonster(), CreateMonster("Orc")], 1, 3);
        AssertLog(LogLevel.Trace, Target, ("Purpose", "attack"), ("TargetCount", 2), ("TargetName", null), ("IsCancelled", true));
    }

    [TestMethod]
    public void CombatRunner_Success_LogsEncounterLifecycleInOrder()
    {
        Run([CreateMonster()], 3);
        AssertOrder(Start, Restore, Round, Dot, Option, Skip, ActionResult, Consumed, Victory, Cleanup);
    }

    [TestMethod]
    public void CombatRunner_FailedAction_DoesNotLogTurnConsumption()
    {
        Run([CreateMonster()], 1, 3);
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "AttackAction"), ("TurnConsumed", false));
        Assert.AreEqual(1, Count(Consumed));
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "SkipTurnAction"));
    }

    [TestMethod]
    public void CombatRunner_Cleanup_LogsOncePerEncounter()
    {
        Run([CreateMonster(rounds: 2)], 3, 3);
        Assert.AreEqual(1, Count(Cleanup));
    }
}