using ConsoleGame.Services;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Services.LoggingTests;

[TestClass]
public class MonsterSkillAssignmentServiceLoggingTests
{
    private Mock<IRandomProvider> _randomMock = null!;
    private Mock<ILogger<MonsterSkillAssignmentService>> _loggerMock = null!;
    private MonsterSkillAssignmentService _service = null!;

    private const string RequestMessage = "Monster skill assignment requested. Monster: {MonsterName}, Level: {Level}, Threat: {ThreatLevel}, Behavior: {Behavior}, Damage type: {DamageType}, Regular target: {RegularTarget}, Eligible skills: {EligibleCount}";
    private const string CompletionMessage = "Monster skill assignment completed. Monster: {MonsterName}, Level: {Level}, Threat: {ThreatLevel}, Behavior: {Behavior}, Requested regular skills: {RegularTarget}, Assigned regular skills: {RegularCount}, Damage skills: {DamageCount}, Support skills: {SupportCount}, Ultimate skills: {UltimateCount}, Boss skills: {BossCount}";
    private const string ShortfallMessage = "Monster regular skill assignment below target. Monster: {MonsterName}, Requested: {Requested}, Assigned: {Assigned}";
    private const string MissingSignatureMessage = "Boss monster received no eligible signature skills. Monster: {MonsterName}, Level: {Level}";
    private const string SkillAssignedMessage = "Monster skill assigned. Monster: {MonsterName}, Skill: {SkillName}, Skill type: {SkillType}, Category: {Category}, Power: {Power}, Cooldown: {Cooldown}, Required level: {RequiredLevel}, Minimum threat: {MinimumThreatLevel}, Target type: {TargetType}";

    [TestInitialize]
    public void Setup()
    {
        _randomMock = new Mock<IRandomProvider>();
        _loggerMock = new Mock<ILogger<MonsterSkillAssignmentService>>();

        _randomMock.Setup(r => r.Next(It.IsAny<int>())).Returns(0);
        _randomMock.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int min, int _) => min);

        _loggerMock.Setup(logger => logger.IsEnabled(LogLevel.Trace)).Returns(true);
        _loggerMock.Setup(logger => logger.IsEnabled(LogLevel.Debug)).Returns(true);
        _loggerMock.Setup(logger => logger.IsEnabled(LogLevel.Warning)).Returns(true);

        _service = new MonsterSkillAssignmentService(_randomMock.Object, _loggerMock.Object);
    }

    // -------------------------------------------------------
    // Test helpers
    // -------------------------------------------------------

    private sealed record CapturedLog(LogLevel Level, string Template, IReadOnlyDictionary<string, object?> Properties, Exception? Exception);

    private List<CapturedLog> GetLogs()
    {
        var logs = new List<CapturedLog>();

        foreach (var invocation in _loggerMock.Invocations)
        {
            if (invocation.Method.Name != nameof(ILogger.Log))
                continue;

            if (invocation.Arguments[2] is not IEnumerable<KeyValuePair<string, object?>> state)
                continue;

            var properties = state.ToDictionary(pair => pair.Key, pair => pair.Value);

            var template = properties.TryGetValue("{OriginalFormat}", out var originalFormat)
                ? originalFormat?.ToString() ?? string.Empty
                : string.Empty;

            logs.Add(new CapturedLog(
                (LogLevel)invocation.Arguments[0],
                template,
                properties,
                (Exception?)invocation.Arguments[3]));
        }

        return logs;
    }

    private List<CapturedLog> FindLogs(string template, LogLevel level)
    {
        var logs = GetLogs().Where(log => string.Equals(log.Template, template, StringComparison.Ordinal)).ToList();
        foreach (var log in logs)
        {
            Assert.AreEqual(level, log.Level, template);
            Assert.IsNull(log.Exception, template);
        }
        return logs;
    }

    private void Check(string template, LogLevel level, params (string Name, object? Value)[] properties)
    {
        var logs = FindLogs(template, level);

        Assert.AreEqual(1, logs.Count, template);

        CheckProperties(logs.Single(), properties);
    }

    private static void CheckProperties(CapturedLog log, params (string Name, object? Value)[] properties)
    {
        foreach (var (name, expectedValue) in properties)
        {
            Assert.IsTrue(
                log.Properties.TryGetValue(name, out var actualValue),
                $"Expected structured property '{name}' in log '{log.Template}'.");

            Assert.AreEqual(
                expectedValue,
                actualValue,
                $"Incorrect structured property '{name}' in log '{log.Template}'.");
        }
    }

    private void CheckNotLogged(string template)
    {
        Assert.IsFalse(
            GetLogs().Any(log => string.Equals(log.Template, template, StringComparison.Ordinal)),
            $"Unexpected log: {template}");
    }

    private static Monster CreateMonster(ThreatLevel threat = ThreatLevel.High, MonsterBehaviorType behavior = MonsterBehaviorType.Offensive, int level = 10)
    {
        Monster monster = threat switch
        {
            ThreatLevel.Boss => new BossMonster(new MonsterSkillSelector()),
            ThreatLevel.Elite => new EliteMonster(),
            _ => new Monster()
        };

        monster.Id = 100;
        monster.Name = "Test Monster";
        monster.Level = level;
        monster.ThreatLevel = threat;
        monster.BehaviorType = threat == ThreatLevel.Boss ? MonsterBehaviorType.Boss : behavior;
        monster.DamageType = DamageType.Martial;
        monster.AttackPower = 100;
        monster.CurrentHealth = 100;
        monster.MaxHealth = 100;
        monster.Skills = [];

        return monster;
    }

    private static MartialSkill CreateDamageSkill(string name = "Heavy Strike", int power = 140)
    {
        return new MartialSkill
        {
            Name = name,
            RequiredLevel = 1,
            Power = power,
            Cooldown = 3,
            DamageType = DamageType.Martial,
            TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Basic
        };
    }

    private static SupportSkill CreateSupportSkill(string name = "Attack Boost")
    {
        return new SupportSkill
        {
            Name = name,
            RequiredLevel = 1,
            Power = 25,
            Duration = 2,
            Cooldown = 5,
            TargetType = TargetType.Self,
            SkillCategory = SkillCategory.Support,
            StatAffected = StatType.Attack,
            SupportEffect = SupportEffectType.Boost
        };
    }

    private static UltimateSkill CreateUltimateSkill()
    {
        return new UltimateSkill
        {
            Name = "Test Ultimate",
            RequiredLevel = 1,
            Power = 250,
            Cooldown = 8,
            DamageType = DamageType.Martial,
            TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Ultimate
        };
    }

    private static BossSkill CreateBossSkill()
    {
        return new BossSkill
        {
            Name = "Test Signature",
            RequiredLevel = 1,
            Power = 275,
            Cooldown = 7,
            DamageType = DamageType.Martial,
            TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Ultimate
        };
    }

    private static List<Skill> CreateDamagePool(int count)
    {
        return Enumerable.Range(1, count)
            .Select(i => (Skill)CreateDamageSkill($"Damage Skill {i}"))
            .ToList();
    }

    // -------------------------------------------------------
    // Assignment request logging
    // -------------------------------------------------------

    [TestMethod]
    public void AssignSkills_ValidRequest_LogsAssignmentParameters()
    {
        var monster = CreateMonster();

        var pool = CreateDamagePool(5);

        _service.AssignSkills(monster, pool);

        Check(RequestMessage, LogLevel.Debug,
            ("MonsterName", monster.Name),
            ("Level", monster.Level),
            ("ThreatLevel", monster.ThreatLevel),
            ("Behavior", monster.BehaviorType),
            ("DamageType", monster.DamageType),
            ("RegularTarget", 3),
            ("EligibleCount", 5));
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.Low, 0)]
    [DataRow(ThreatLevel.Medium, 1)]
    [DataRow(ThreatLevel.High, 3)]
    [DataRow(ThreatLevel.Elite, 5)]
    [DataRow(ThreatLevel.Boss, 7)]
    public void AssignSkills_DifferentThreatLevels_LogsExpectedRegularTarget(ThreatLevel threat, int expectedTarget)
    {
        var monster = CreateMonster(threat);

        _service.AssignSkills(monster, CreateDamagePool(20));

        Check(RequestMessage, LogLevel.Debug,
            ("ThreatLevel", threat),
            ("RegularTarget", expectedTarget));
    }

    [TestMethod]
    public void AssignSkills_MaximumBudgetRoll_LogsMaximumRegularTarget()
    {
        _randomMock.Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>())).Returns((int _, int max) => max - 1);

        var monster = CreateMonster();

        _service.AssignSkills(monster, CreateDamagePool(10));

        Check(RequestMessage, LogLevel.Debug,
            ("RegularTarget", 5));
    }

    [TestMethod]
    public void AssignSkills_IneligibleDefinitions_LogsFilteredEligibleCount()
    {
        var monster = CreateMonster();

        var valid = CreateDamageSkill("Valid");

        var locked = CreateDamageSkill("Locked");
        locked.RequiredLevel = monster.Level + 1;

        var unrelated = CreateDamageSkill("Unrelated");
        unrelated.MonsterId = monster.Id + 1;

        var playerSkill = CreateDamageSkill("Player Skill");
        playerSkill.ArchetypeId = 1;

        _service.AssignSkills(monster, [valid, locked, unrelated, playerSkill]);

        Check(RequestMessage, LogLevel.Debug,
            ("EligibleCount", 1));
    }

    [TestMethod]
    public void AssignSkills_EmptyPool_LogsZeroEligibleSkills()
    {
        var monster = CreateMonster();

        _service.AssignSkills(monster, []);

        Check(RequestMessage, LogLevel.Debug,
            ("EligibleCount", 0));
    }

    // -------------------------------------------------------
    // Assignment completion logging
    // -------------------------------------------------------

    [TestMethod]
    public void AssignSkills_SuccessfulAssignment_LogsFinalLoadoutCounts()
    {
        var monster = CreateMonster();

        _service.AssignSkills(monster, CreateDamagePool(5));

        Check(CompletionMessage, LogLevel.Debug,
            ("MonsterName", monster.Name),
            ("Level", monster.Level),
            ("ThreatLevel", monster.ThreatLevel),
            ("Behavior", monster.BehaviorType),
            ("RegularTarget", 3),
            ("RegularCount", 3),
            ("DamageCount", 3),
            ("SupportCount", 0),
            ("UltimateCount", 0),
            ("BossCount", 0));
    }

    [TestMethod]
    public void AssignSkills_MixedDamageAndSupport_LogsSeparateCategoryCounts()
    {
        var monster = CreateMonster();

        _service.AssignSkills(monster,
        [
            CreateDamageSkill(),
            CreateSupportSkill()
        ]);

        Check(CompletionMessage, LogLevel.Debug,
            ("RegularTarget", 3),
            ("RegularCount", 2),
            ("DamageCount", 1),
            ("SupportCount", 1),
            ("UltimateCount", 0),
            ("BossCount", 0));
    }

    [TestMethod]
    public void AssignSkills_EliteReceivesUltimate_LogsUltimateSeparatelyFromRegularDamage()
    {
        var monster = CreateMonster(ThreatLevel.Elite);

        var pool = CreateDamagePool(10);
        pool.Add(CreateUltimateSkill());

        _service.AssignSkills(monster, pool);

        Check(CompletionMessage, LogLevel.Debug,
            ("RegularTarget", 5),
            ("RegularCount", 5),
            ("DamageCount", 5),
            ("SupportCount", 0),
            ("UltimateCount", 1),
            ("BossCount", 0));
    }

    [TestMethod]
    public void AssignSkills_BossReceivesSpecializedSkills_LogsSeparateSignatureAndUltimateCounts()
    {
        var monster = CreateMonster(ThreatLevel.Boss);

        var pool = CreateDamagePool(10);
        pool.Add(CreateUltimateSkill());
        pool.Add(CreateBossSkill());

        _service.AssignSkills(monster, pool);

        Check(CompletionMessage, LogLevel.Debug,
            ("RegularTarget", 7),
            ("RegularCount", 7),
            ("DamageCount", 7),
            ("SupportCount", 0),
            ("UltimateCount", 1),
            ("BossCount", 1));
    }

    [TestMethod]
    public void AssignSkills_EmptyPool_LogsZeroAssignedSkills()
    {
        var monster = CreateMonster();

        _service.AssignSkills(monster, []);

        Check(CompletionMessage, LogLevel.Debug,
            ("RegularTarget", 3),
            ("RegularCount", 0),
            ("DamageCount", 0),
            ("SupportCount", 0),
            ("UltimateCount", 0),
            ("BossCount", 0));
    }

    // -------------------------------------------------------
    // Assignment shortfall logging
    // -------------------------------------------------------

    [TestMethod]
    public void AssignSkills_InsufficientPool_LogsRegularSkillShortfall()
    {
        var monster = CreateMonster();

        _service.AssignSkills(monster, [CreateDamageSkill()]);

        Check(ShortfallMessage, LogLevel.Trace,
            ("MonsterName", monster.Name),
            ("Requested", 3),
            ("Assigned", 1));
    }

    [TestMethod]
    public void AssignSkills_NoEligibleSkills_LogsCompleteRegularSkillShortfall()
    {
        var monster = CreateMonster();

        _service.AssignSkills(monster, []);

        Check(ShortfallMessage, LogLevel.Trace,
            ("MonsterName", monster.Name),
            ("Requested", 3),
            ("Assigned", 0));
    }

    [TestMethod]
    public void AssignSkills_FullRegularBudgetSatisfied_DoesNotLogShortfall()
    {
        var monster = CreateMonster();

        _service.AssignSkills(monster, CreateDamagePool(10));

        CheckNotLogged(ShortfallMessage);
    }

    [TestMethod]
    public void AssignSkills_ZeroRegularBudget_DoesNotLogShortfall()
    {
        var monster = CreateMonster(ThreatLevel.Low);

        _service.AssignSkills(monster, []);

        CheckNotLogged(ShortfallMessage);
    }

    [TestMethod]
    public void AssignSkills_BehaviorRejectsAllEligibleSupportSkills_LogsShortfall()
    {
        var monster = CreateMonster(behavior: MonsterBehaviorType.Berserker);

        _service.AssignSkills(monster, [CreateSupportSkill()]);

        // Definition passes general eligibility but not behavior compatibility.
        Check(RequestMessage, LogLevel.Debug,
            ("EligibleCount", 1));

        Check(ShortfallMessage, LogLevel.Trace,
            ("Requested", 3),
            ("Assigned", 0));
    }

    [TestMethod]
    public void AssignSkills_DuplicateDefinitionsPreventFullBudget_LogsActualAssignedCount()
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();

        _service.AssignSkills(monster, [skill, skill, skill]);

        Check(ShortfallMessage, LogLevel.Trace,
            ("Requested", 3),
            ("Assigned", 1));
    }

    // -------------------------------------------------------
    // Missing boss signature warning
    // -------------------------------------------------------

    [TestMethod]
    public void AssignSkills_BossWithoutSignatureSkills_LogsWarning()
    {
        var monster = CreateMonster(ThreatLevel.Boss);

        _service.AssignSkills(monster, CreateDamagePool(10));

        Check(MissingSignatureMessage, LogLevel.Warning,
            ("MonsterName", monster.Name),
            ("Level", monster.Level));
    }

    [TestMethod]
    public void AssignSkills_BossSignatureLockedByLevel_LogsWarning()
    {
        var monster = CreateMonster(ThreatLevel.Boss);

        var signature = CreateBossSkill();
        signature.RequiredLevel = monster.Level + 1;

        _service.AssignSkills(monster, [signature]);

        Check(MissingSignatureMessage, LogLevel.Warning,
            ("MonsterName", monster.Name),
            ("Level", monster.Level));
    }

    [TestMethod]
    public void AssignSkills_BossSignatureBelongsToAnotherMonster_LogsWarning()
    {
        var monster = CreateMonster(ThreatLevel.Boss);

        var signature = CreateBossSkill();
        signature.MonsterId = monster.Id + 1;

        _service.AssignSkills(monster, [signature]);

        Check(MissingSignatureMessage, LogLevel.Warning,
            ("MonsterName", monster.Name),
            ("Level", monster.Level));
    }

    [TestMethod]
    public void AssignSkills_BossReceivesSignatureSkill_DoesNotLogWarning()
    {
        var monster = CreateMonster(ThreatLevel.Boss);

        _service.AssignSkills(monster, [CreateBossSkill()]);

        CheckNotLogged(MissingSignatureMessage);
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    public void AssignSkills_NonBossWithoutSignatureSkills_DoesNotLogWarning(ThreatLevel threat)
    {
        var monster = CreateMonster(threat);

        _service.AssignSkills(monster, CreateDamagePool(10));

        CheckNotLogged(MissingSignatureMessage);
    }

    // -------------------------------------------------------
    // Per-skill trace logging
    // -------------------------------------------------------

    [TestMethod]
    public void AssignSkills_TraceEnabled_LogsAssignedSkillProperties()
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();
        skill.MinimumThreatLevel = ThreatLevel.Medium;

        _service.AssignSkills(monster, [skill]);

        var assigned = monster.Skills.Single();
        Check(SkillAssignedMessage, LogLevel.Trace,
            ("MonsterName", monster.Name),
            ("SkillName", skill.Name),
            ("SkillType", nameof(MartialSkill)),
            ("Category", skill.SkillCategory),
            ("Power", assigned.Power),
            ("Cooldown", assigned.Cooldown),
            ("RequiredLevel", skill.RequiredLevel),
            ("MinimumThreatLevel", skill.MinimumThreatLevel),
            ("TargetType", skill.TargetType));
    }

    [TestMethod]
    public void AssignSkills_TraceEnabled_LogsNullMinimumThreatLevel()
    {
        var monster = CreateMonster();

        var skill = CreateDamageSkill();
        skill.MinimumThreatLevel = null;

        _service.AssignSkills(monster, [skill]);

        Check(SkillAssignedMessage, LogLevel.Trace,
            ("MinimumThreatLevel", null));
    }

    [TestMethod]
    public void AssignSkills_TraceEnabled_LogsEveryAssignedSkillExactlyOnce()
    {
        var monster = CreateMonster();

        _service.AssignSkills(monster, CreateDamagePool(10));

        var logs = FindLogs(SkillAssignedMessage, LogLevel.Trace);

        Assert.AreEqual(monster.Skills.Count, logs.Count);

        foreach (var skill in monster.Skills)
        {
            var matching = logs.Where(log =>
                Equals(log.Properties["SkillName"], skill.Name)).ToList();

            Assert.AreEqual(1, matching.Count, skill.Name);

            CheckProperties(matching.Single(),
                ("MonsterName", monster.Name),
                ("SkillName", skill.Name),
                ("SkillType", skill.GetType().Name),
                ("Category", skill.SkillCategory),
                ("Power", skill.Power),
                ("Cooldown", skill.Cooldown),
                ("RequiredLevel", skill.RequiredLevel),
                ("MinimumThreatLevel", skill.MinimumThreatLevel),
                ("TargetType", skill.TargetType));
        }
    }

    [TestMethod]
    public void AssignSkills_TraceEnabled_LogsOnlySelectedSkills()
    {
        var monster = CreateMonster(ThreatLevel.Low);

        _randomMock.Setup(r => r.Next(0, 2)).Returns(1);

        var first = CreateDamageSkill("Selected");
        var second = CreateDamageSkill("Not Selected");

        _service.AssignSkills(monster, [first, second]);

        Check(SkillAssignedMessage, LogLevel.Trace,
            ("SkillName", "Selected"));
    }

    [TestMethod]
    public void AssignSkills_TraceEnabled_DoesNotLogIneligibleDefinitionsAsAssigned()
    {
        var monster = CreateMonster();

        var valid = CreateDamageSkill("Valid");

        var invalid = CreateDamageSkill("Invalid");
        invalid.RequiredLevel = monster.Level + 1;

        _service.AssignSkills(monster, [valid, invalid]);

        Check(SkillAssignedMessage, LogLevel.Trace,
            ("SkillName", "Valid"));
    }

    [TestMethod]
    public void AssignSkills_TraceEnabled_LogsSupportSkillType()
    {
        var monster = CreateMonster();

        var skill = CreateSupportSkill();

        _service.AssignSkills(monster, [skill]);

        Check(SkillAssignedMessage, LogLevel.Trace,
            ("SkillName", skill.Name),
            ("SkillType", nameof(SupportSkill)),
            ("Category", SkillCategory.Support));
    }

    [TestMethod]
    public void AssignSkills_TraceEnabled_LogsSpecializedSkillTypes()
    {
        var monster = CreateMonster(ThreatLevel.Boss);

        _service.AssignSkills(monster,
        [
            CreateUltimateSkill(),
            CreateBossSkill()
        ]);

        var logs = FindLogs(SkillAssignedMessage, LogLevel.Trace);

        Assert.AreEqual(2, logs.Count);

        var ultimate = logs.Single(log =>
            Equals(log.Properties["SkillType"], nameof(UltimateSkill)));

        var signature = logs.Single(log =>
            Equals(log.Properties["SkillType"], nameof(BossSkill)));

        CheckProperties(ultimate,
            ("SkillName", "Test Ultimate"),
            ("Category", SkillCategory.Ultimate));

        CheckProperties(signature,
            ("SkillName", "Test Signature"),
            ("Category", SkillCategory.Ultimate));
    }

    [TestMethod]
    public void AssignSkills_TraceDisabled_DoesNotLogIndividualSkillDetails()
    {
        _loggerMock.Setup(logger => logger.IsEnabled(LogLevel.Trace)).Returns(false);

        var monster = CreateMonster();

        _service.AssignSkills(monster, CreateDamagePool(10));

        CheckNotLogged(SkillAssignedMessage);

        _loggerMock.Verify(logger => logger.IsEnabled(LogLevel.Trace), Times.Once);
    }

    [TestMethod]
    public void AssignSkills_TraceDisabled_StillLogsAssignmentRequestAndCompletion()
    {
        _loggerMock.Setup(logger => logger.IsEnabled(LogLevel.Trace)).Returns(false);

        var monster = CreateMonster();

        _service.AssignSkills(monster, CreateDamagePool(10));

        Check(RequestMessage, LogLevel.Debug);
        Check(CompletionMessage, LogLevel.Debug);
        CheckNotLogged(SkillAssignedMessage);
    }

    [TestMethod]
    public void AssignSkills_TraceDisabled_BossWarningStillLogged()
    {
        _loggerMock.Setup(logger => logger.IsEnabled(LogLevel.Trace)).Returns(false);

        var monster = CreateMonster(ThreatLevel.Boss);

        _service.AssignSkills(monster, CreateDamagePool(10));

        Check(MissingSignatureMessage, LogLevel.Warning,
            ("MonsterName", monster.Name));
    }

    [TestMethod]
    public void AssignSkills_EmptyLoadout_DoesNotLogIndividualSkillDetails()
    {
        var monster = CreateMonster();

        _service.AssignSkills(monster, []);

        CheckNotLogged(SkillAssignedMessage);
    }

    // -------------------------------------------------------
    // Logging lifecycle and validation
    // -------------------------------------------------------

    [TestMethod]
    public void AssignSkills_SuccessfulAssignment_LogsRequestBeforeCompletion()
    {
        var monster = CreateMonster();

        _service.AssignSkills(monster, CreateDamagePool(10));

        var logs = GetLogs();

        var requestIndex = logs.FindIndex(log => string.Equals(log.Template, RequestMessage, StringComparison.Ordinal));
        var completionIndex = logs.FindIndex(log => string.Equals(log.Template, CompletionMessage, StringComparison.Ordinal));

        Assert.IsTrue(requestIndex >= 0);
        Assert.IsTrue(completionIndex > requestIndex);
    }

    [TestMethod]
    public void AssignSkills_Shortfall_LogsShortfallBeforeCompletion()
    {
        var monster = CreateMonster();

        _service.AssignSkills(monster, [CreateDamageSkill()]);

        var logs = GetLogs();

        var requestIndex = logs.FindIndex(log => string.Equals(log.Template, RequestMessage, StringComparison.Ordinal));
        var shortfallIndex = logs.FindIndex(log => string.Equals(log.Template, ShortfallMessage, StringComparison.Ordinal));
        var completionIndex = logs.FindIndex(log => string.Equals(log.Template, CompletionMessage, StringComparison.Ordinal));

        Assert.IsTrue(requestIndex >= 0);
        Assert.IsTrue(shortfallIndex > requestIndex);
        Assert.IsTrue(completionIndex > shortfallIndex);
    }

    [TestMethod]
    public void AssignSkills_NullMonster_DoesNotLogAssignment()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _service.AssignSkills(null!, []));

        Assert.AreEqual(0, GetLogs().Count);
    }

    [TestMethod]
    public void AssignSkills_NullPool_DoesNotLogAssignment()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _service.AssignSkills(CreateMonster(), null!));

        Assert.AreEqual(0, GetLogs().Count);
    }

    [TestMethod]
    public void AssignSkills_InvalidMonsterLevel_DoesNotLogAssignment()
    {
        var monster = CreateMonster(level: 0);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _service.AssignSkills(monster, []));

        Assert.AreEqual(0, GetLogs().Count);
    }

    [TestMethod]
    public void AssignSkills_RepeatedAssignments_LogsEachAssignmentLifecycle()
    {
        var monster = CreateMonster();

        var pool = CreateDamagePool(10);

        _service.AssignSkills(monster, pool);
        _service.AssignSkills(monster, pool);

        Assert.AreEqual(2, FindLogs(RequestMessage, LogLevel.Debug).Count);
        Assert.AreEqual(2, FindLogs(CompletionMessage, LogLevel.Debug).Count);
        Assert.AreEqual(6, FindLogs(SkillAssignedMessage, LogLevel.Trace).Count);
    }

    [TestMethod]
    public void AssignSkills_SuccessfulRegularAssignment_DoesNotLogErrorsOrWarnings()
    {
        var monster = CreateMonster();

        _service.AssignSkills(monster, CreateDamagePool(10));

        Assert.IsFalse(GetLogs().Any(log =>
            log.Level is LogLevel.Warning or LogLevel.Error or LogLevel.Critical));
    }

    // -------------------------------------------------------
    // Logger filtering and failed assignment
    // -------------------------------------------------------

    [DataTestMethod]
    [DataRow(false, false, false)]
    [DataRow(true, false, false)]
    [DataRow(false, true, false)]
    [DataRow(false, false, true)]
    [DataRow(true, true, true)]
    public void AssignSkills_EnabledLevels_ControlCorrespondingEvents(bool debug, bool trace, bool warning)
    {
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Debug)).Returns(debug);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(trace);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Warning)).Returns(warning);
        var boss = CreateMonster(ThreatLevel.Boss);

        _service.AssignSkills(boss, [CreateDamageSkill()]);

        Assert.AreEqual(1, boss.Skills.Count);
        var expected = new List<string>();
        if (debug) expected.Add(RequestMessage);
        if (trace) expected.Add(ShortfallMessage);
        if (debug) expected.Add(CompletionMessage);
        if (warning) expected.Add(MissingSignatureMessage);
        if (trace) expected.Add(SkillAssignedMessage);

        CollectionAssert.AreEqual(expected, GetLogs().Select(l => l.Template).ToList());
        if (debug)
        {
            Check(RequestMessage, LogLevel.Debug, ("EligibleCount", 1));
            Check(CompletionMessage, LogLevel.Debug, ("RegularCount", 1), ("BossCount", 0));
        }
        if (trace)
        {
            Check(ShortfallMessage, LogLevel.Trace, ("Requested", 7), ("Assigned", 1));
            Check(SkillAssignedMessage, LogLevel.Trace, ("SkillName", boss.Skills.Single().Name));
        }
        if (warning) Check(MissingSignatureMessage, LogLevel.Warning, ("MonsterName", boss.Name));
    }

    [TestMethod]
    public void AssignSkills_SpecializedSkillsOnly_LogsRegularShortfallWithoutCountingSpecializedSkills()
    {
        var boss = CreateMonster(ThreatLevel.Boss);

        _service.AssignSkills(boss, [CreateBossSkill(), CreateUltimateSkill()]);

        Check(ShortfallMessage, LogLevel.Trace, ("Requested", 7), ("Assigned", 0));
        Check(CompletionMessage, LogLevel.Debug, ("RegularCount", 0), ("DamageCount", 0), ("BossCount", 1), ("UltimateCount", 1));
        CheckNotLogged(MissingSignatureMessage);
    }

    [TestMethod]
    public void AssignSkills_UltimateChanceRejected_LogsNoUltimateAssignment()
    {
        var elite = CreateMonster(ThreatLevel.Elite);
        _randomMock.Setup(r => r.Next(100)).Returns(75);

        _service.AssignSkills(elite, [CreateUltimateSkill()]);

        Check(RequestMessage, LogLevel.Debug, ("EligibleCount", 1));
        Check(ShortfallMessage, LogLevel.Trace, ("Requested", 5), ("Assigned", 0));
        Check(CompletionMessage, LogLevel.Debug, ("UltimateCount", 0), ("RegularCount", 0));
        CheckNotLogged(SkillAssignedMessage);
    }

    [TestMethod]
    public void AssignSkills_ReplacesExistingLoadout_LogsOnlyNewSkills()
    {
        var monster = CreateMonster();
        monster.Skills.Add(CreateDamageSkill("Old"));

        _service.AssignSkills(monster, [CreateDamageSkill("New")]);

        Check(SkillAssignedMessage, LogLevel.Trace, ("SkillName", "New"));
        Check(CompletionMessage, LogLevel.Debug, ("RegularCount", 1));
    }

    [TestMethod]
    public void AssignSkills_PoolEnumerationFails_DoesNotLogRequestOrCompletion()
    {
        var monster = CreateMonster();
        var error = new InvalidOperationException("Enumeration failed.");

        IEnumerable<Skill> Pool()
        {
            yield return CreateDamageSkill();
            throw error;
        }

        Assert.AreSame(error, Assert.ThrowsException<InvalidOperationException>(() => _service.AssignSkills(monster, Pool())));
        Assert.AreEqual(0, GetLogs().Count);
    }

    private sealed class ThrowingCloneSkill : MartialSkill
    {
        public override MartialSkill Clone() => throw new InvalidOperationException("Cloning failed.");
    }

    [TestMethod]
    public void AssignSkills_CloneFails_LogsRequestButNotCompletedAssignment()
    {
        var monster = CreateMonster();
        var previous = CreateDamageSkill("Previous");
        monster.Skills.Add(previous);
        var definition = new ThrowingCloneSkill
        {
            Name = "Throwing", RequiredLevel = 1, Power = 140, Cooldown = 3,
            SkillCategory = SkillCategory.Basic, TargetType = TargetType.SingleEnemy, DamageType = DamageType.Martial
        };

        Assert.ThrowsException<InvalidOperationException>(() => _service.AssignSkills(monster, [definition]));

        Check(RequestMessage, LogLevel.Debug, ("EligibleCount", 1));
        Check(ShortfallMessage, LogLevel.Trace, ("Requested", 3), ("Assigned", 1));
        CheckNotLogged(CompletionMessage);
        CheckNotLogged(SkillAssignedMessage);
        Assert.AreSame(previous, monster.Skills.Single());
    }

    [TestMethod]
    public void AssignSkills_InvalidBossTypeAndThreat_DoesNotLogAssignment()
    {
        var monster = CreateMonster();
        monster.ThreatLevel = ThreatLevel.Boss;

        Assert.ThrowsException<InvalidOperationException>(() => _service.AssignSkills(monster, []));

        Assert.AreEqual(0, GetLogs().Count);
    }
}