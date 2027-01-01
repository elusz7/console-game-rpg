using ConsoleGame.Helpers;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGame.Managers.Interfaces;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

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
        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()))
            .Returns((int maximum, bool allowBack) =>
            {
                if (_choices.Count == 0)
                {
                    throw new AssertFailedException(
                        $"Unexpected combat menu request. Maximum: {maximum}, Allow back: {allowBack}.");
                }

                return _choices.Dequeue();
            });
        _input.Setup(i => i.ConfirmAction("making a follow-up attack"))
            .Returns(false);
        _equipmentHelper = new EquipmentHelper(
            _input.Object,
            _output.Object, NullLogger<EquipmentHelper>.Instance);
        _consumableHelper = new CombatConsumableHelper(_input.Object,
            _output.Object, NullLogger<CombatConsumableHelper>.Instance);
        _itemHelper = new CombatItemHelper(_equipmentHelper, _consumableHelper);
        _round = new CombatRoundCoordinator(new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance),
            _roundLogger.Object, NullLogger<DamageResolver>.Instance);
        _display = new CombatDisplayHelper(new CombatActionDisplayHelper(_output.Object),
            new CombatMenuDisplayHelper(_output.Object));
        _skills = new CombatSkillHelper(NullLogger<CombatSkillHelper>.Instance);
        _helper = new CombatHelper(_input.Object, _output.Object, _itemHelper, _round, _display, _skills,
            _logger.Object);
        _player = new Player(RandomProvider(0.99))
        {
            Name = "Hero", Level = 1, MaxHealth = 100, CurrentHealth = 100,
            Archetype = new Archetype(100, 0)
            {
                Name = "Warrior", ResourceName = "Energy", Speed = 10, MagicBonus = 50M,
                ArchetypeType = ArchetypeType.Martial, Skills = []
            }
        };
        _player.Inventory = new Inventory
            { Player = _player, Items = [], Runes = [], Ingredients = [], Capacity = 100 };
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

        public override AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies)
        {
            ArgumentNullException.ThrowIfNull(target);
            ArgumentNullException.ThrowIfNull(allies);

            Attacks++;

            if (KillPlayer)
            {
                var damage = target.CurrentHealth;
                target.CurrentHealth = 0;
                return new AttackResolutionResult(damage, damage, DamageType.Martial, 0, 0, null, false, false)
                    { TargetDied = true };
            }

            if (Attacks >= EndAfter)
                CurrentHealth = 0;

            return new AttackResolutionResult(0, 0, DamageType.Martial, 0, 0, null, false, false);
        }
    }

    private static ScriptedMonster
        CreateMonster(string name = "Goblin", int health = 100, double roll = 0.99, int rounds = 1,
            bool lethal = false) => new(RandomProvider(roll))
    {
        Name = name, Level = 1, CurrentHealth = health, MaxHealth = health, AggressionLevel = 1, AttackPower = 20,
        DefensePower = 0, Resistance = 0, DamageType = DamageType.Martial, DodgeChance = 0, Skills = [],
        EndAfter = rounds, KillPlayer = lethal
    };

    private void Run(List<Monster> monsters, params int[] choices)
    {
        foreach (var choice in choices) _choices.Enqueue(choice);
        _helper.CombatRunner(_player, monsters);
        Assert.AreEqual(0, _choices.Count, "All scripted menu choices should be consumed.");
    }

    private Weapon EquipWeapon()
    {
        var weapon = new Weapon(RandomProvider(0.99))
        {
            Name = "Sword", RequiredLevel = 1, AttackPower = 20, DamageType = DamageType.Martial,
            Durability = Item.MAX_DURABILITY, Inventory = _player.Inventory
        };
        _player.Inventory.Items.Add(weapon);
        _player.Equip(weapon);
        return weapon;
    }

    private MagicSkill AddSkill(TargetType target = TargetType.SingleEnemy)
    {
        var skill = new MagicSkill
        {
            Name = "Fireball", Description = "Test spell", RequiredLevel = 1, Power = 20, Cost = 10, Cooldown = 2,
            TargetType = target, SkillCategory = SkillCategory.Basic, DamageType = DamageType.Magical
        };
        skill.InitializeSkill(1);
        _player.Archetype.Skills.Add(skill);
        return skill;
    }

    // Force failures after the menu has accepted an otherwise usable skill.
    private sealed class ThrowingSkill(Exception failure) : MagicSkill
    {
        public override SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null,
            List<ITargetable>? multipleEnemies = null) => throw failure;
    }

    private void AddThrowingSkill(Exception failure)
    {
        var skill = new ThrowingSkill(failure)
        {
            Name = "Fireball", Description = "Test spell", RequiredLevel = 1, Power = 20, Cost = 10, Cooldown = 2,
            TargetType = TargetType.SingleEnemy, SkillCategory = SkillCategory.Basic, DamageType = DamageType.Magical
        };
        skill.InitializeSkill(1);
        _player.Archetype.Skills.Add(skill);
    }

    private Consumable AddPotion(ConsumableType type = ConsumableType.Health, int durability = 1)
    {
        var potion = new Consumable
        {
            Name = "Potion", RequiredLevel = 1, Power = 20, Durability = durability, ConsumableType = type,
            Inventory = _player.Inventory
        };
        _player.Inventory.Items.Add(potion);
        _input.Setup(i => i.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns(potion);
        return potion;
    }

    private void SelectMonster(Monster? monster) => _input.Setup(i => i.Selector(It.IsAny<List<Monster>>(),
            It.IsAny<Func<Monster, string>>(), It.IsAny<string>(), It.IsAny<Func<Monster, ConsoleColor>>()))
        .Returns(monster);

    private void FollowUpYes() =>
        _input.Setup(i => i.ConfirmAction("making a follow-up attack"))
            .Returns(true);

    private static void AddDot(ITargetable target, int power) => target.ActiveEffectManager.Register(
        new ActiveEffect(ActiveEffectType.ElementalDamageOverTime,
            new ElementalDamageOverTimeEffectKey(ElementType.Fire), power, 3));

    private sealed record LogEntry(LogLevel Level, Dictionary<string, object?> Properties, Exception? Exception)
    {
        public string Template => (string)Properties["{OriginalFormat}"]!;
    }

    private static List<LogEntry> ReadLogs<T>(Mock<ILogger<T>> logger) => logger.Invocations
        .Where(i => i.Method.Name == nameof(ILogger.Log)).Select(i => new LogEntry((LogLevel)i.Arguments[0],
            ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value),
            i.Arguments[3] as Exception)).ToList();

    private List<LogEntry> Logs() => ReadLogs(_logger);

    private static LogEntry Find(List<LogEntry> logs, LogLevel level, string template,
        params (string Key, object? Value)[] properties)
    {
        var matches = logs.Where(l =>
            l.Template == template &&
            properties.All(p =>
                l.Properties.TryGetValue(p.Key, out var value) &&
                MatchesProperty(p.Key, p.Value, value))).ToList();

        Assert.AreEqual(1, matches.Count, $"Expected one matching log: {template}");
        Assert.AreEqual(level, matches[0].Level);

        return matches[0];
    }

    private LogEntry AssertLog(LogLevel level, string template, params (string Key, object? Value)[] properties) =>
        Find(Logs(), level, template, properties);

    private int Count(string template) => Logs().Count(l => l.Template == template);

    private void NoLog(params string[] templates)
    {
        foreach (var template in templates) Assert.AreEqual(0, Count(template), template);
    }

    private void AssertOrder(params string[] templates)
    {
        var actual = Logs().Select(l => l.Template).ToArray();
        var index = -1;
        foreach (var template in templates)
        {
            index = Array.FindIndex(actual, index + 1, t => t == template);
            Assert.IsTrue(index >= 0, template);
        }
    }

    private const string Start =
        "Combat encounter started for player {PlayerName}. Level: {PlayerLevel}, Health: {CurrentHealth}, Living monsters: {LivingMonsterCount}";

    private const string Restore =
        "Restored resources at encounter start for player {PlayerName}. Resource before: {ResourceBefore}, Resource after: {ResourceAfter}";

    private const string Config =
        "Configured damage resolution logging for player {PlayerName} and {MonsterCount} monsters.";

    private const string Round =
        "Starting combat round {RoundNumber} for player {PlayerName}. Health: {CurrentHealth}, Resource: {CurrentResource}, Living monsters: {LivingMonsterCount}";

    private const string Victory =
        "Combat encounter ended in victory for player {PlayerName}. Rounds started: {RoundCount}, Remaining health: {CurrentHealth}, Remaining resource: {CurrentResource}, Monsters defeated: {DefeatedMonsterCount}";

    private const string Defeat =
        "Combat encounter ended in defeat for player {PlayerName}. Rounds started: {RoundCount}, Health: {CurrentHealth}, Remaining monsters: {LivingMonsterCount}";

    private const string Cleanup =
        "Completed combat encounter cleanup for player {PlayerName}. Monster effects cleared for {MonsterCount} monsters.";

    private const string Stats =
        "Monster {MonsterName} combat statistics. Health: {CurrentHealth}/{MaxHealth}, Damage type: {DamageType}, Attack: {AttackPower}, Defense: {DefensePower}, Resistance: {Resistance}";

    private const string Dot =
        "Processed damage-over-time effects for player {PlayerName}. Health before: {HealthBefore}, Health after: {HealthAfter}, Target died: {TargetDied}";

    private const string DotDeath =
        "Player {PlayerName} was defeated by damage-over-time effects before selecting a combat action.";

    private const string Unavailable = "Combat action selection cancelled or unavailable for player {PlayerName}.";

    private const string ActionResult =
        "Combat action {ActionType} resolved for player {PlayerName}. Turn consumed: {TurnConsumed}, Defeated targets: {DeadTargetCount}";

    private const string DeathCleanup =
        "Completed combat death cleanup for monster {MonsterName} following player action {ActionType}.";

    private const string Consumed = "Combat turn consumed for player {PlayerName} by action {ActionType}.";

    private const string Option =
        "Player {PlayerName} selected combat option {CombatOption}. Available options: {OptionCount}";

    private const string Availability =
        "Evaluated skill availability for player {PlayerName}. Usable skills: {UsableSkillCount}, Waiting skills: {WaitingSkillCount}, Current resource: {CurrentResource}";

    private const string NoSkills =
        "No usable combat skills available for player {PlayerName}. Waiting skills: {WaitingSkillCount}";

    private const string SkillCancel = "Skill selection cancelled for player {PlayerName}.";
    private const string SkillTargetCancel = "Target selection cancelled for skill {SkillName} by player {PlayerName}.";

    private const string SkillSelected =
        "Player {PlayerName} selected skill {SkillName}. Target type: {TargetType}, Selected target: {TargetName}";

    private const string Skip = "Player {PlayerName} skipped their combat turn.";

    private const string AttackStart =
        "Player {PlayerName} is attacking monster {MonsterName}. Target health: {CurrentHealth}";

    private const string AttackDone =
        "Player {PlayerName} completed attack against monster {MonsterName}. Standard damage: {StandardDamage}, Elemental damage: {ElementalDamage}, Dodged: {IsDodged}, Target died: {TargetDied}, Remaining target health: {CurrentHealth}";

    private const string EquipmentReject =
        "Attack prevented for player {PlayerName} because of an equipment issue. Reason: {Reason}";

    private const string SkillStart =
        "Player {PlayerName} is activating skill {SkillName}. Category: {SkillCategory}, Target type: {TargetType}, Resource before: {ResourceBefore}";

    private const string SkillReject =
        "Skill {SkillName} activation rejected for player {PlayerName}. Exception type: {ExceptionType}, Reason: {Reason}";

    private const string SkillWarning =
        "Skill {SkillName} activation failed for player {PlayerName} because of invalid skill state.";

    private const string SkillDone =
        "Player {PlayerName} successfully activated skill {SkillName}. Resource before: {ResourceBefore}, Resource after: {ResourceAfter}, Defeated targets: {DeadTargetCount}";

    private const string FollowCancel = "Attack target selection cancelled for player {PlayerName}.";
    private const string PotionReject = "Consumable use cancelled or unsuccessful for player {PlayerName}.";

    private const string PotionDone =
        "Player {PlayerName} successfully used a consumable. Health before: {HealthBefore}, Health after: {HealthAfter}, Resource before: {ResourceBefore}, Resource after: {ResourceAfter}";

    private const string Target =
        "Combat target selection for purpose {Purpose}. Available targets: {TargetCount}, Selected target: {TargetName}, Cancelled: {IsCancelled}";

    private const string FollowOffer =
        "Player {PlayerName} responded to follow-up attack offer. Accepted: {FollowUpAccepted}, Available targets: {TargetCount}";

    private const string FollowDone =
        "Follow-up attack resolved for player {PlayerName}. Attack consumed turn: {TurnConsumed}, Defeated targets: {DeadTargetCount}";

    private const string InvalidMenuChoice =
        "Invalid combat menu choice {MenuChoice} for player {PlayerName}. Available options: {OptionCount}";

    private const string SkillUnavailableBeforeActivation =
        "Selected skill {SkillName} is no longer available for player {PlayerName}. Reason: {Reason}";

    [TestMethod]
    public void Constructor_NullInputManager_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatHelper(null!, _output.Object, _itemHelper, _round, _display, _skills, _logger.Object));
        Assert.AreEqual("inputManager", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullOutputManager_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatHelper(_input.Object, null!, _itemHelper, _round, _display, _skills, _logger.Object));
        Assert.AreEqual("outputManager", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullItemHelper_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatHelper(_input.Object, _output.Object, null!, _round, _display, _skills, _logger.Object));
        Assert.AreEqual("itemHelper", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullRoundCoordinator_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatHelper(_input.Object, _output.Object, _itemHelper, null!, _display, _skills, _logger.Object));
        Assert.AreEqual("roundCoordinator", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullDisplayHelper_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatHelper(_input.Object, _output.Object, _itemHelper, _round, null!, _skills, _logger.Object));
        Assert.AreEqual("displayHelper", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullCombatSkillHelper_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatHelper(_input.Object, _output.Object, _itemHelper, _round, _display, null!, _logger.Object));
        Assert.AreEqual("combatSkillHelper", ex.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatHelper(_input.Object, _output.Object, _itemHelper, _round, _display, _skills, null!));
        Assert.AreEqual("logger", ex.ParamName);
    }

    [TestMethod]
    public void CombatDisplayHelper_Constructor_NullActionDisplayHelper_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatDisplayHelper(null!, new CombatMenuDisplayHelper(_output.Object)));
        Assert.AreEqual("actionDisplayHelper", ex.ParamName);
    }

    [TestMethod]
    public void CombatDisplayHelper_Constructor_NullMenuDisplayHelper_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatDisplayHelper(new CombatActionDisplayHelper(_output.Object), null!));
        Assert.AreEqual("menuDisplayHelper", ex.ParamName);
    }

    [TestMethod]
    public void CombatRoundCoordinator_Constructor_NullDamageResolverLogger_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() =>
            new CombatRoundCoordinator(new CombatTurnScheduler(NullLogger<CombatTurnScheduler>.Instance),
                _roundLogger.Object, null!));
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
        AssertLog(LogLevel.Information, Start, ("PlayerName", "Hero"), ("PlayerLevel", 1), ("CurrentHealth", 100),
            ("LivingMonsterCount", 1));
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
        CollectionAssert.AreEqual(new[] { 1, 2 },
            Logs().Where(l => l.Template == Round).Select(l => (int)l.Properties["RoundNumber"]!).ToArray());
    }

    [TestMethod]
    public void CombatRunner_Victory_LogsEncounterVictory()
    {
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Information, Victory, ("RoundCount", 1), ("DefeatedMonsterCount", 1), ("CurrentHealth", 100),
            ("CurrentResource", 100));
        NoLog(Defeat);
    }

    [TestMethod]
    public void CombatRunner_PlayerDefeated_LogsEncounterDefeat()
    {
        Run([CreateMonster(lethal: true)], 3);
        AssertLog(LogLevel.Information, Defeat, ("RoundCount", 1), ("CurrentHealth", 0), ("LivingMonsterCount", 1));
        NoLog(Victory);
    }

    [TestMethod]
    public void CombatRunner_NoLivingMonsters_DoesNotLogRoundStart()
    {
        Run([CreateMonster(health: 0)]);
        NoLog(Round, Dot, Option, ActionResult, Consumed, Defeat);
        AssertLog(LogLevel.Information, Victory, ("RoundCount", 0), ("DefeatedMonsterCount", 1), ("CurrentHealth", 100),
            ("CurrentResource", 100));
        AssertLog(LogLevel.Debug, Cleanup, ("MonsterCount", 1));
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

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()))
            .Throws(expected);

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

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()))
            .Throws(expected);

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

        _input.Setup(i => i.ReadMenuChoice(It.IsAny<int>(), It.IsAny<bool>()))
            .Throws(expected);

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
        AssertLog(LogLevel.Trace, Stats, ("MonsterName", "Goblin"), ("CurrentHealth", 100), ("MaxHealth", 100),
            ("DamageType", DamageType.Martial), ("AttackPower", 20M), ("DefensePower", 0M), ("Resistance", 0M));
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
        AssertLog(LogLevel.Trace, Dot, ("HealthBefore", 5), ("HealthAfter", -5), ("TargetDied", true));
        AssertLog(LogLevel.Information, Defeat, ("CurrentHealth", -5), ("LivingMonsterCount", 1));
        AssertOrder(Dot, DotDeath, Defeat, Cleanup);
    }

    [TestMethod]
    public void CombatRunner_PlayerKilledByDoT_DoesNotLogActionSelection()
    {
        _player.CurrentHealth = 5;
        AddDot(_player, 10);

        Run([CreateMonster()]);

        NoLog(Option, ActionResult, Consumed);
    }

    private static bool MatchesProperty(string key, object? expected, object? actual)
    {
        if (key == "CombatOption" && expected is string expectedOption)
        {
            return actual is Enum actualOption &&
                   string.Equals(actualOption.ToString(), expectedOption, StringComparison.Ordinal);
        }

        return Equals(expected, actual);
    }

    [TestMethod]
    public void CombatRunner_PlayerSelectsAction_LogsCombatOption()
    {
        Run([CreateMonster()], 3);

        AssertLog(LogLevel.Trace, Option,
            ("CombatOption", "SkipTurn"),
            ("OptionCount", 3));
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
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "SkipTurnAction"), ("TurnConsumed", true),
            ("DeadTargetCount", 0));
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
        AssertLog(LogLevel.Debug, AttackDone, ("StandardDamage", 20), ("ElementalDamage", 0), ("IsDodged", false),
            ("TargetDied", false), ("CurrentHealth", 80));
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "AttackAction"), ("TurnConsumed", true),
            ("DeadTargetCount", 0));
        NoLog(DeathCleanup);
    }

    [TestMethod]
    public void CombatRunner_DodgedAttack_LogsDodgeOutcome()
    {
        EquipWeapon();
        Run([CreateMonster(roll: 0.0)], 1);
        AssertLog(LogLevel.Debug, AttackDone, ("IsDodged", true), ("StandardDamage", 0), ("ElementalDamage", 0),
            ("TargetDied", false), ("CurrentHealth", 100));
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "AttackAction"), ("TurnConsumed", true),
            ("DeadTargetCount", 0));
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "AttackAction"));
        NoLog(DeathCleanup);
    }

    [TestMethod]
    public void CombatRunner_AttackKillsMonster_LogsTargetDeath()
    {
        EquipWeapon();
        var monster = CreateMonster(health: 10);
        Run([monster], 1);
        AssertLog(LogLevel.Debug, AttackDone, ("TargetDied", true), ("StandardDamage", 20), ("CurrentHealth", -10));
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "AttackAction"), ("TurnConsumed", true),
            ("DeadTargetCount", 1));
        Assert.AreEqual(0, monster.Attacks);
    }

    [TestMethod]
    public void CombatRunner_AttackKillsMonster_LogsDeathCleanup()
    {
        EquipWeapon();
        Run([CreateMonster(health: 10)], 1);
        AssertLog(LogLevel.Debug, DeathCleanup, ("MonsterName", "Goblin"), ("ActionType", "AttackAction"));
        AssertOrder(AttackDone, ActionResult, DeathCleanup, Consumed, Victory, Cleanup);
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
        AssertLog(LogLevel.Trace, Availability, ("UsableSkillCount", 1), ("WaitingSkillCount", 0),
            ("CurrentResource", 100));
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
        Run([CreateMonster()], 2, 0, 3);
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
        AssertLog(LogLevel.Debug, SkillSelected, ("SkillName", "Fireball"), ("TargetType", TargetType.SingleEnemy),
            ("TargetName", "Goblin"));
    }

    [TestMethod]
    public void CombatRunner_SkillActivation_LogsAttempt()
    {
        AddSkill();
        Run([CreateMonster()], 2, 1);
        AssertLog(LogLevel.Debug, SkillStart, ("SkillName", "Fireball"), ("SkillCategory", SkillCategory.Basic),
            ("TargetType", TargetType.SingleEnemy), ("ResourceBefore", 100));
    }

    [TestMethod]
    public void CombatRunner_SkillActivationSuccess_LogsResourceConsumption()
    {
        AddSkill();
        Run([CreateMonster()], 2, 1);
        AssertLog(LogLevel.Debug, SkillDone, ("SkillName", "Fireball"), ("ResourceBefore", 100), ("ResourceAfter", 90),
            ("DeadTargetCount", 0));
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", true),
            ("DeadTargetCount", 0));
        NoLog(FollowOffer, DeathCleanup);
    }

    [TestMethod]
    public void CombatRunner_SkillCooldownException_LogsDebugRejection()
    {
        var expected = new SkillCooldownException("Scripted activation failure");
        AddThrowingSkill(expected);
        Run([CreateMonster()], 2, 1, 3);
        var log = AssertLog(LogLevel.Debug, SkillReject, ("SkillName", "Fireball"),
            ("ExceptionType", expected.GetType().Name), ("Reason", expected.Message));
        Assert.AreSame(expected, log.Exception);
        NoLog(SkillDone);
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", false),
            ("DeadTargetCount", 0));
        Assert.AreEqual(1, Count(Consumed));
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "SkipTurnAction"));
        Assert.AreEqual(100, _player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void CombatRunner_SkillResourceException_LogsDebugRejection()
    {
        var expected = new SkillResourceException("Scripted activation failure");
        AddThrowingSkill(expected);
        Run([CreateMonster()], 2, 1, 3);
        var log = AssertLog(LogLevel.Debug, SkillReject, ("SkillName", "Fireball"),
            ("ExceptionType", expected.GetType().Name), ("Reason", expected.Message));
        Assert.AreSame(expected, log.Exception);
        NoLog(SkillDone);
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", false),
            ("DeadTargetCount", 0));
        Assert.AreEqual(1, Count(Consumed));
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "SkipTurnAction"));
        Assert.AreEqual(100, _player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void CombatRunner_InvalidTargetException_LogsDebugRejection()
    {
        var expected = new InvalidTargetException("Scripted activation failure");
        AddThrowingSkill(expected);
        Run([CreateMonster()], 2, 1, 3);
        var log = AssertLog(LogLevel.Debug, SkillReject, ("SkillName", "Fireball"),
            ("ExceptionType", expected.GetType().Name), ("Reason", expected.Message));
        Assert.AreSame(expected, log.Exception);
        NoLog(SkillDone);
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", false),
            ("DeadTargetCount", 0));
        Assert.AreEqual(1, Count(Consumed));
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "SkipTurnAction"));
        Assert.AreEqual(100, _player.Archetype.CurrentResource);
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
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", false),
            ("DeadTargetCount", 0));
        Assert.AreEqual(1, Count(Consumed));
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "SkipTurnAction"));
        Assert.AreEqual(100, _player.Archetype.CurrentResource);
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
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", false),
            ("DeadTargetCount", 0));
        Assert.AreEqual(1, Count(Consumed));
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "SkipTurnAction"));
        Assert.AreEqual(100, _player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void CombatRunner_SkillKillsMultipleMonsters_LogsDeathCount()
    {
        AddSkill(TargetType.AllEnemies);
        var first = CreateMonster(health: 10);
        var second = CreateMonster("Orc", health: 10);
        Run([first, second], 2, 1);
        AssertLog(LogLevel.Debug, SkillDone, ("DeadTargetCount", 2));
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", true),
            ("DeadTargetCount", 2));
        AssertLog(LogLevel.Debug, DeathCleanup, ("MonsterName", first.Name), ("ActionType", "UseSkillAction"));
        AssertLog(LogLevel.Debug, DeathCleanup, ("MonsterName", second.Name), ("ActionType", "UseSkillAction"));
        Assert.AreEqual(2, Count(DeathCleanup));
        Assert.AreEqual(0, first.Attacks);
        Assert.AreEqual(0, second.Attacks);
        AssertOrder(SkillDone, ActionResult, DeathCleanup, DeathCleanup, Consumed, Victory, Cleanup);
    }

    [TestMethod]
    public void CombatRunner_ConsumableUsed_LogsHealthChanges()
    {
        _player.CurrentHealth = 70;
        AddPotion();
        Run([CreateMonster()], 3);
        AssertLog(LogLevel.Debug, PotionDone, ("HealthBefore", 70), ("HealthAfter", 90), ("ResourceBefore", 100),
            ("ResourceAfter", 100));
    }

    [TestMethod]
    public void CombatRunner_ConsumableUsed_LogsResourceChanges()
    {
        AddPotion(ConsumableType.Resource);
        var reads = 0;

        _input.Setup(i => i.ReadMenuChoice(4, false))
            .Returns(() =>
            {
                Assert.AreEqual(0, reads++, "The successful consumable should consume the turn.");

                _player.Archetype.UseResource(40);

                return 3;
            });

        Run([CreateMonster()]);

        AssertLog(LogLevel.Debug, PotionDone,
            ("HealthBefore", 100),
            ("HealthAfter", 100),
            ("ResourceBefore", 60),
            ("ResourceAfter", 80));

        Assert.AreEqual(1, reads);

        _input.Verify(i => i.ReadMenuChoice(4, false), Times.Once);
    }

    [TestMethod]
    public void CombatRunner_ConsumableCancelled_LogsUnsuccessfulUsage()
    {
        AddPotion();
        _input.Setup(i => i.SelectItem(It.IsAny<string>(), It.IsAny<List<Item>>(), It.IsAny<string?>()))
            .Returns((Item?)null);
        Run([CreateMonster()], 3, 4);
        AssertLog(LogLevel.Debug, PotionReject);
        NoLog(PotionDone, FollowOffer, FollowDone);
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseConsumableAction"), ("TurnConsumed", false),
            ("DeadTargetCount", 0));
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "SkipTurnAction"));
        Assert.AreEqual(1, Count(Consumed));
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
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseConsumableAction"), ("TurnConsumed", true),
            ("DeadTargetCount", 0));
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "UseConsumableAction"));
        Assert.AreEqual(1, Count(Consumed));
    }

    [TestMethod]
    public void CombatRunner_FollowUpAttackKillsMonster_LogsDeathCleanup()
    {
        EquipWeapon();
        AddPotion();
        FollowUpYes();
        Run([CreateMonster(health: 10)], 3);
        AssertLog(LogLevel.Debug, DeathCleanup, ("MonsterName", "Goblin"), ("ActionType", "UseConsumableAction"));
        AssertLog(LogLevel.Trace, FollowDone, ("TurnConsumed", true), ("DeadTargetCount", 1));
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseConsumableAction"), ("TurnConsumed", true),
            ("DeadTargetCount", 1));
        AssertOrder(PotionDone, FollowOffer, AttackDone, FollowDone, ActionResult, DeathCleanup, Consumed);
    }

    [TestMethod]
    public void CombatRunner_TargetSelected_LogsTargetDetails()
    {
        EquipWeapon();
        var monster = CreateMonster();
        SelectMonster(monster);
        Run([monster, CreateMonster("Orc")], 1);
        AssertLog(LogLevel.Trace, Target, ("Purpose", "attack"), ("TargetCount", 2), ("TargetName", "Goblin"),
            ("IsCancelled", false));
    }

    [TestMethod]
    public void CombatRunner_TargetCancelled_LogsCancellation()
    {
        SelectMonster(null);
        Run([CreateMonster(), CreateMonster("Orc")], 1, 3);
        AssertLog(LogLevel.Trace, Target, ("Purpose", "attack"), ("TargetCount", 2), ("TargetName", null),
            ("IsCancelled", true));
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

    private void AddHealingSkill()
    {
        var skill = new SupportSkill
        {
            Name = "Heal", RequiredLevel = 1, Power = 20, Cost = 10, Cooldown = 3, Duration = 0,
            TargetType = TargetType.Self, SkillCategory = SkillCategory.Support, StatAffected = StatType.Health,
            SupportEffect = SupportEffectType.Boost
        };
        skill.InitializeSkill(1);
        _player.Archetype.Skills.Add(skill);
    }

    [TestMethod]
    public void CombatRunner_TraceEnabled_LogsEffectiveDecimalStatsAfterElementalModifiers()
    {
        var monster = CreateMonster();
        monster.AttackPower = 20.25M;
        monster.DefensePower = 7.75M;
        monster.Resistance = 4.50M;
        monster.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Charred), 2.50M, 2));
        monster.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Shocked), 1.25M, 2));

        Run([monster], 3);

        AssertLog(LogLevel.Trace, Stats, ("MonsterName", monster.Name), ("AttackPower", 20.25M),
            ("DefensePower", 5.25M), ("Resistance", 3.25M));
    }

    [TestMethod]
    public void CombatRunner_ElementalWeaponAttack_LogsActualStandardAndMitigatedElementalDamage()
    {
        var weapon = EquipWeapon();
        var rune = new WeaponRune
            { Name = "Fire", Element = ElementType.Fire, Power = 5, Rarity = RarityLevel.Common, Duration = 3 };
        var inventoryRune = new InventoryRune { Rune = rune, Tier = 2, Quantity = 1 };
        weapon.EquipRune(new EquippedRune { InventoryRune = inventoryRune, Tier = 2 });
        var monster = CreateMonster();
        monster.Resilience = ElementType.Fire;

        Run([monster], 1);

        AssertLog(LogLevel.Debug, AttackDone, ("MonsterName", monster.Name), ("StandardDamage", 20),
            ("ElementalDamage", 5), ("CurrentHealth", 75), ("IsDodged", false), ("TargetDied", false));
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "AttackAction"), ("TurnConsumed", true),
            ("DeadTargetCount", 0));
        NoLog(DeathCleanup);
    }

    [TestMethod]
    public void CombatRunner_SkillOnCooldown_LogsWaitingAndNoUsableSkills()
    {
        var skill = AddSkill();
        skill.ElapsedTime = 0;

        Run([CreateMonster()], 2, 3);

        AssertLog(LogLevel.Trace, Availability, ("UsableSkillCount", 0), ("WaitingSkillCount", 1),
            ("CurrentResource", 100));
        AssertLog(LogLevel.Debug, NoSkills, ("WaitingSkillCount", 1));
        NoLog(SkillSelected, SkillStart, SkillDone, SkillReject, SkillWarning);
        Assert.AreEqual(1, Count(Consumed));
        AssertOrder(Availability, NoSkills, Unavailable, Skip, ActionResult, Consumed);
    }

    [TestMethod]
    public void CombatRunner_SkillAboveMaximumResource_LogsNoUsableOrWaitingSkills()
    {
        AddSkill().Cost = 101;

        Run([CreateMonster()], 2, 3);

        AssertLog(LogLevel.Trace, Availability, ("UsableSkillCount", 0), ("WaitingSkillCount", 0),
            ("CurrentResource", 100));
        AssertLog(LogLevel.Debug, NoSkills, ("WaitingSkillCount", 0));
        NoLog(SkillSelected, SkillStart, SkillDone, SkillReject, SkillWarning);
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "SkipTurnAction"));
    }

    [TestMethod]
    public void CombatRunner_AllEnemySkillWithSurvivor_LogsOnlyActualDefeatedTargets()
    {
        AddSkill(TargetType.AllEnemies);
        var first = CreateMonster("First", health: 1);
        var survivor = CreateMonster("Survivor");
        var third = CreateMonster("Third", health: 1);

        Run([first, survivor, third], 2, 1);

        AssertLog(LogLevel.Debug, SkillDone, ("DeadTargetCount", 2), ("ResourceBefore", 100), ("ResourceAfter", 90));
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", true),
            ("DeadTargetCount", 2));
        AssertLog(LogLevel.Debug, DeathCleanup, ("MonsterName", first.Name), ("ActionType", "UseSkillAction"));
        AssertLog(LogLevel.Debug, DeathCleanup, ("MonsterName", third.Name), ("ActionType", "UseSkillAction"));
        Assert.AreEqual(2, Count(DeathCleanup));
        AssertLog(LogLevel.Trace, Stats, ("MonsterName", survivor.Name), ("CurrentHealth", 90));
        AssertOrder(SkillDone, ActionResult, DeathCleanup, DeathCleanup, Consumed, Stats, Victory, Cleanup);
        Assert.AreEqual(0, first.Attacks);
        Assert.AreEqual(1, survivor.Attacks);
        Assert.AreEqual(0, third.Attacks);
    }

    [TestMethod]
    public void CombatRunner_SupportSkillFollowUpDeclined_LogsSuccessfulTurn()
    {
        _player.CurrentHealth = 50;
        AddHealingSkill();

        Run([CreateMonster()], 2, 1);

        AssertLog(LogLevel.Debug, SkillStart, ("SkillName", "Heal"), ("SkillCategory", SkillCategory.Support),
            ("TargetType", TargetType.Self));
        AssertLog(LogLevel.Debug, SkillDone, ("ResourceBefore", 100), ("ResourceAfter", 90), ("DeadTargetCount", 0));
        AssertLog(LogLevel.Trace, FollowOffer, ("FollowUpAccepted", false), ("TargetCount", 1));
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", true),
            ("DeadTargetCount", 0));
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "UseSkillAction"));
        Assert.AreEqual(70, _player.CurrentHealth);
        Assert.AreEqual(1, Count(Consumed));
        NoLog(FollowDone, AttackStart, DeathCleanup);
    }

    [TestMethod]
    public void CombatRunner_SupportSkillFollowUpKillsMonster_LogsActionDeathAndCleanup()
    {
        _player.CurrentHealth = 50;
        AddHealingSkill();
        EquipWeapon();
        FollowUpYes();
        var monster = CreateMonster(health: 10);

        Run([monster], 2, 1);

        AssertLog(LogLevel.Debug, SkillDone, ("DeadTargetCount", 0));
        AssertLog(LogLevel.Trace, FollowOffer, ("FollowUpAccepted", true), ("TargetCount", 1));
        AssertLog(LogLevel.Debug, AttackDone, ("TargetDied", true));
        AssertLog(LogLevel.Trace, FollowDone, ("TurnConsumed", true), ("DeadTargetCount", 1));
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", true),
            ("DeadTargetCount", 1));
        AssertLog(LogLevel.Debug, DeathCleanup, ("MonsterName", monster.Name), ("ActionType", "UseSkillAction"));
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "UseSkillAction"));
        Assert.AreEqual(0, monster.Attacks);
        AssertOrder(SkillDone, FollowOffer, AttackDone, FollowDone, ActionResult, DeathCleanup, Consumed, Victory,
            Cleanup);
    }

    [TestMethod]
    public void CombatRunner_SupportSkillFollowUpEquipmentFailure_LogsSuccessfulSkillAndFailedAttack()
    {
        _player.CurrentHealth = 50;
        AddHealingSkill();
        FollowUpYes();

        Run([CreateMonster()], 2, 1);

        AssertLog(LogLevel.Debug, SkillDone, ("DeadTargetCount", 0));
        var rejection = AssertLog(LogLevel.Debug, EquipmentReject, ("PlayerName", "Hero"));
        Assert.IsInstanceOfType(rejection.Exception, typeof(EquipmentException));
        AssertLog(LogLevel.Trace, FollowDone, ("TurnConsumed", false), ("DeadTargetCount", 0));
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseSkillAction"), ("TurnConsumed", true),
            ("DeadTargetCount", 0));
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "UseSkillAction"));
        Assert.AreEqual(1, Count(Consumed));
        Assert.AreEqual(70, _player.CurrentHealth);
        NoLog(AttackDone, SkillReject, SkillWarning, DeathCleanup);
    }

    [TestMethod]
    public void CombatRunner_ExhaustedConsumable_LogsFailureWithoutFollowUpOrConsumption()
    {
        var potion = AddPotion(durability: 0);
        _player.CurrentHealth = 50;

        Run([CreateMonster()], 3, 4);

        AssertLog(LogLevel.Debug, PotionReject, ("PlayerName", "Hero"));
        AssertLog(LogLevel.Trace, ActionResult, ("ActionType", "UseConsumableAction"), ("TurnConsumed", false),
            ("DeadTargetCount", 0));
        AssertLog(LogLevel.Trace, Consumed, ("ActionType", "SkipTurnAction"));
        Assert.AreEqual(1, Count(Consumed));
        Assert.AreEqual(50, _player.CurrentHealth);
        Assert.AreEqual(0, potion.Durability);
        Assert.IsTrue(_player.Inventory.Items.Contains(potion));
        NoLog(PotionDone, FollowOffer, FollowDone, DeathCleanup);
    }

    #region Combat UI Regression Logging

    [TestMethod]
    public void CombatRunner_InvalidMenuChoice_LogsRejectionWithoutConsumingTurn()
    {
        Run([CreateMonster()], 0, 3);

        var entry = AssertLog(LogLevel.Debug, InvalidMenuChoice,
            ("MenuChoice", 0),
            ("PlayerName", "Hero"),
            ("OptionCount", 3));

        Assert.IsNull(entry.Exception);

        AssertLog(LogLevel.Trace, Unavailable, ("PlayerName", "Hero"));

        AssertLog(LogLevel.Trace, Option,
            ("CombatOption", "SkipTurn"),
            ("OptionCount", 3));

        Assert.AreEqual(1, Count(Option));
        Assert.AreEqual(1, Count(ActionResult));
        Assert.AreEqual(1, Count(Consumed));

        AssertLog(LogLevel.Trace, Consumed,
            ("ActionType", "SkipTurnAction"));

        AssertOrder(
            InvalidMenuChoice,
            Unavailable,
            Option,
            Skip,
            ActionResult,
            Consumed);
    }

    [TestMethod]
    public void CombatRunner_SkillBecomesUnavailableBeforeActivation_LogsRejectionWithoutActivation()
    {
        var skill = AddSkill();

        _input.Setup(i => i.ReadMenuChoice(1, true))
            .Returns(() =>
            {
                skill.Reset();

                return 1;
            });

        Run([CreateMonster()], 2, 3);

        var entry = AssertLog(LogLevel.Debug, SkillUnavailableBeforeActivation,
            ("PlayerName", "Hero"),
            ("SkillName", skill.Name),
            ("Reason", "Cooldown: 2 turns remaining."));

        Assert.IsNull(entry.Exception);

        AssertLog(LogLevel.Trace, ActionResult,
            ("ActionType", "UseSkillAction"),
            ("TurnConsumed", false),
            ("DeadTargetCount", 0));

        AssertLog(LogLevel.Trace, Consumed,
            ("ActionType", "SkipTurnAction"));

        NoLog(SkillStart, SkillDone, SkillReject, SkillWarning);

        Assert.AreEqual(100, _player.Archetype.CurrentResource);
        Assert.AreEqual(1, skill.ElapsedTime);

        AssertOrder(
            SkillSelected,
            SkillUnavailableBeforeActivation,
            ActionResult,
            Skip,
            Consumed);
    }

    [TestMethod]
    public void CombatRunner_RemovedSkillBeforeActivation_LogsOwnershipRejection()
    {
        var skill = AddSkill();

        var first = CreateMonster("First");
        var second = CreateMonster("Second");

        _input.Setup(i => i.Selector(
                It.IsAny<List<Monster>>(),
                It.IsAny<Func<Monster, string>>(),
                It.IsAny<string>(),
                It.IsAny<Func<Monster, ConsoleColor>>()))
            .Returns(() =>
            {
                _player.Archetype.Skills.Remove(skill);

                return first;
            });

        Run([first, second], 2, 1, 3);

        var entry = AssertLog(LogLevel.Debug, SkillUnavailableBeforeActivation,
            ("PlayerName", "Hero"),
            ("SkillName", skill.Name),
            ("Reason", "This skill does not belong to the player."));

        Assert.IsNull(entry.Exception);

        NoLog(SkillStart, SkillDone, SkillReject, SkillWarning);

        Assert.AreEqual(100, _player.Archetype.CurrentResource);

        AssertLog(LogLevel.Trace, Consumed,
            ("ActionType", "SkipTurnAction"));

        Assert.AreEqual(1, Count(Consumed));
    }

    [TestMethod]
    public void CombatRunner_UnsupportedSkillTargetType_LogsRejectionWithoutSuccess()
    {
        AddSkill((TargetType)999);

        Run([CreateMonster()], 2, 1, 3);

        var entry = AssertLog(LogLevel.Debug, SkillReject,
            ("SkillName", "Fireball"),
            ("ExceptionType", nameof(InvalidTargetException)),
            ("Reason", "Unsupported combat skill target type."));

        Assert.IsInstanceOfType(entry.Exception, typeof(InvalidTargetException));

        NoLog(SkillDone);

        AssertLog(LogLevel.Trace, ActionResult,
            ("ActionType", "UseSkillAction"),
            ("TurnConsumed", false));

        AssertLog(LogLevel.Trace, Consumed,
            ("ActionType", "SkipTurnAction"));

        Assert.AreEqual(1, Count(Consumed));
    }

    [TestMethod]
    public void CombatRunner_UnrelatedAttackTarget_LogsCancellationWithoutAttack()
    {
        EquipWeapon();

        var first = CreateMonster("First");
        var second = CreateMonster("Second");

        var unrelated = CreateMonster("Unrelated");

        SelectMonster(unrelated);

        Run([first, second], 1, 3);

        AssertLog(LogLevel.Trace, Target,
            ("Purpose", "attack"),
            ("TargetCount", 2),
            ("TargetName", null),
            ("IsCancelled", true));

        AssertLog(LogLevel.Trace, Unavailable);

        NoLog(AttackStart, AttackDone);

        AssertLog(LogLevel.Trace, Consumed,
            ("ActionType", "SkipTurnAction"));

        Assert.AreEqual(100, unrelated.CurrentHealth);
    }

    [TestMethod]
    public void CombatRunner_NoUsableSkillsWithContextualFeedback_PreservesClassificationLogs()
    {
        var skill = AddSkill();

        skill.Cost = 101;

        Run([CreateMonster()], 2, 3);

        AssertLog(LogLevel.Trace, Availability,
            ("UsableSkillCount", 0),
            ("WaitingSkillCount", 0),
            ("CurrentResource", 100));

        AssertLog(LogLevel.Debug, NoSkills,
            ("WaitingSkillCount", 0));

        Assert.AreEqual(1, Count(Availability));
        Assert.AreEqual(1, Count(NoSkills));

        _output.Verify(x => x.WriteLine(
            "Fireball [Unavailable: Requires 101 Energy (maximum: 100).]",
            ConsoleColor.DarkRed), Times.Once);

        NoLog(SkillSelected, SkillStart, SkillDone);
    }

    #endregion
}