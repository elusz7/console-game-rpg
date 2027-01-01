using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers.LoggingTests;

[TestClass]
public class CombatSkillHelperLoggingTests
{
    private const string Start =
        "Evaluating combat skill availability for player {PlayerName}. Level: {PlayerLevel}, Current resource: {CurrentResource}, Maximum resource: {MaxResource}, Total skills: {TotalSkillCount}";

    private const string Locked =
        "Skill {SkillName} is locked for player {PlayerName}. Required level: {RequiredLevel}, Player level: {PlayerLevel}";

    private const string Available =
        "Skill {SkillName} is available for player {PlayerName}. Cost: {SkillCost}, Current resource: {CurrentResource}";

    private const string Excluded =
        "Skill {SkillName} exceeds maximum resources for player {PlayerName}. Cost: {SkillCost}, Maximum resource: {MaxResource}";

    private const string Waiting =
        "Skill {SkillName} is waiting for player {PlayerName}. Insufficient resources: {InsufficientResources}, On cooldown: {IsOnCooldown}, Cost: {SkillCost}, Current resource: {CurrentResource}";

    private const string UltimateWaiting =
        "Ultimate skill {SkillName} is waiting for readiness for player {PlayerName}.";

    private const string UltimateAvailable =
        "Ultimate skill {SkillName} is available for player {PlayerName}. Cost: {SkillCost}, Current resource: {CurrentResource}";

    private const string UltimateExcluded =
        "Ultimate skill {SkillName} is ready but has insufficient resources for player {PlayerName}. Cost: {SkillCost}, Current resource: {CurrentResource}";

    private const string Unlocks =
        "Evaluated skill unlock requirements for player {PlayerName}. Unlocked skills: {UnlockedSkillCount}, Locked skills: {LockedSkillCount}";

    private const string Complete =
        "Completed combat skill availability evaluation for player {PlayerName}. Usable skills: {UsableSkillCount}, Waiting skills: {WaitingSkillCount}, Locked skills: {LockedSkillCount}, Excluded skills: {ExcludedSkillCount}";

    private readonly Mock<ILogger<CombatSkillHelper>> _loggerMock = new();
    private CombatSkillHelper _helper = null!;

    [TestInitialize]
    public void Setup()
    {
        _loggerMock.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        _helper = new CombatSkillHelper(_loggerMock.Object);
    }

    private static Player CreatePlayer(int current = 100, int maximum = 100)
    {
        var player = new Player
        {
            Name = "Hero", Level = 1,
            Archetype = new Archetype(maximum)
                { Name = "Test Archetype", ArchetypeType = ArchetypeType.Martial, Skills = new List<Skill>() }
        };
        if (current < maximum)
            player.Archetype.UseResource(maximum - current);
        return player;
    }

    private static Skill Regular(string name = "Strike", int cost = 10, int level = 1, bool ready = true) =>
        new SupportSkill
        {
            Name = name, RequiredLevel = level, Cost = cost, Cooldown = 3, ElapsedTime = ready ? 3 : 0,
            Power = 10, TargetType = TargetType.Self, SkillCategory = SkillCategory.Support
        };

    private static UltimateSkill Ultimate(string name = "Nova", int cost = 20, int level = 1, bool ready = true) =>
        new()
        {
            Name = name, RequiredLevel = level, Cost = cost, Cooldown = 3, ElapsedTime = ready ? 3 : 0,
            Power = 50, TargetType = TargetType.SingleEnemy, SkillCategory = SkillCategory.Ultimate,
            DamageType = DamageType.Magical
        };

    private CombatSkillAvailability Evaluate(Player player, params Skill[] skills)
    {
        foreach (var skill in skills)
            player.Archetype.Skills.Add(skill);
        return _helper.GetAvailableSkills(player);
    }

    private static void AssertSkills(CombatSkillAvailability result, Skill[] usable, Skill[] waiting)
    {
        CollectionAssert.AreEqual(usable, result.UsableSkills.ToArray());
        CollectionAssert.AreEqual(waiting, result.WaitingSkills.ToArray());
    }

    private void AssertLog(LogLevel level, string template, params (string Key, object Value)[] properties)
    {
        var matches = _loggerMock.Invocations.Where(i => i.Method.Name == "Log" && Equals(i.Arguments[0], level))
            .Select(i =>
                ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value))
            .Where(p => p.TryGetValue("{OriginalFormat}", out var format) && Equals(format, template))
            .Where(p => properties.All(expected =>
                p.TryGetValue(expected.Key, out var actual) && Equals(actual, expected.Value)))
            .ToList();
        Assert.AreEqual(1, matches.Count, $"Expected exactly one {level} log matching: {template}");
    }

    private void Trace(string template, params (string Key, object Value)[] properties) =>
        AssertLog(LogLevel.Trace, template, properties);

    private void Summary(int usable, int waiting, int locked, int excluded) => AssertLog(LogLevel.Debug, Complete,
        ("PlayerName", "Hero"), ("UsableSkillCount", usable), ("WaitingSkillCount", waiting),
        ("LockedSkillCount", locked), ("ExcludedSkillCount", excluded));

    private void AssertWaiting(string name, bool resources, bool cooldown, int cost, int current) => Trace(Waiting,
        ("SkillName", name), ("PlayerName", "Hero"), ("InsufficientResources", resources), ("IsOnCooldown", cooldown),
        ("SkillCost", cost), ("CurrentResource", current));

    private void AssertAvailable(string template, string name, int cost, int current) => Trace(template,
        ("SkillName", name), ("PlayerName", "Hero"), ("SkillCost", cost), ("CurrentResource", current));

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => new CombatSkillHelper(null!));
        Assert.AreEqual("logger", ex.ParamName);
    }

    [TestMethod]
    public void GetAvailableSkills_NullPlayer_DoesNotLogEvaluation()
    {
        var ex = Assert.ThrowsException<ArgumentNullException>(() => _helper.GetAvailableSkills(null!));
        Assert.AreEqual("player", ex.ParamName);
        Assert.IsFalse(_loggerMock.Invocations.Any(i => i.Method.Name == "Log"));
    }

    [TestMethod]
    public void GetAvailableSkills_ValidPlayer_LogsEvaluationStart()
    {
        Evaluate(CreatePlayer(40), Regular());
        Trace(Start, ("PlayerName", "Hero"), ("PlayerLevel", 1), ("CurrentResource", 40), ("MaxResource", 100),
            ("TotalSkillCount", 1));
    }

    [TestMethod]
    public void GetAvailableSkills_EmptySkillCollection_LogsZeroSkills()
    {
        AssertSkills(Evaluate(CreatePlayer()), [], []);
        Trace(Start, ("TotalSkillCount", 0));
        Trace(Unlocks, ("UnlockedSkillCount", 0), ("LockedSkillCount", 0));
        Summary(0, 0, 0, 0);
    }

    [TestMethod]
    public void GetAvailableSkills_LockedSkill_LogsLevelRequirement()
    {
        AssertSkills(Evaluate(CreatePlayer(), Regular(level: 5)), [], []);
        Trace(Locked, ("SkillName", "Strike"), ("PlayerName", "Hero"), ("RequiredLevel", 5), ("PlayerLevel", 1));
    }

    [TestMethod]
    public void GetAvailableSkills_MixedLevelRequirements_LogsUnlockCounts()
    {
        Evaluate(CreatePlayer(), Regular(), Regular("Locked", level: 2), Ultimate());
        Trace(Unlocks, ("PlayerName", "Hero"), ("UnlockedSkillCount", 2), ("LockedSkillCount", 1));
    }

    [TestMethod]
    public void GetAvailableSkills_UsableRegularSkill_LogsAvailability()
    {
        var skill = Regular(cost: 10, ready: true);
        var result = Evaluate(CreatePlayer(), skill);
        AssertSkills(result, [skill], []);
        AssertAvailable(Available, "Strike", 10, 100);
    }

    [TestMethod]
    public void GetAvailableSkills_InsufficientResources_LogsWaitingReason()
    {
        var skill = Regular(cost: 20, ready: true);
        var result = Evaluate(CreatePlayer(10), skill);
        AssertSkills(result, [], [skill]);
        AssertWaiting("Strike", true, false, 20, 10);
    }

    [TestMethod]
    public void GetAvailableSkills_SkillOnCooldown_LogsWaitingReason()
    {
        var skill = Regular(cost: 10, ready: false);
        var result = Evaluate(CreatePlayer(), skill);
        AssertSkills(result, [], [skill]);
        AssertWaiting("Strike", false, true, 10, 100);
    }

    [TestMethod]
    public void GetAvailableSkills_InsufficientResourcesAndCooldown_LogsBothReasons()
    {
        var skill = Regular(cost: 20, ready: false);
        var result = Evaluate(CreatePlayer(10), skill);
        AssertSkills(result, [], [skill]);
        AssertWaiting("Strike", true, true, 20, 10);
    }

    [TestMethod]
    public void GetAvailableSkills_CostExceedsMaximumResource_LogsExclusion()
    {
        var skill = Regular(cost: 101, ready: true);
        var result = Evaluate(CreatePlayer(), skill);
        AssertSkills(result, [], []);
        Trace(Excluded, ("SkillName", "Strike"), ("PlayerName", "Hero"), ("SkillCost", 101), ("MaxResource", 100));
    }

    [TestMethod]
    public void GetAvailableSkills_CostEqualsCurrentResource_LogsAvailability()
    {
        var skill = Regular(cost: 20, ready: true);
        var result = Evaluate(CreatePlayer(20), skill);
        AssertSkills(result, [skill], []);
        AssertAvailable(Available, "Strike", 20, 20);
    }

    [TestMethod]
    public void GetAvailableSkills_CostEqualsMaximumResource_LogsWaiting()
    {
        var skill = Regular(cost: 100, ready: true);
        var result = Evaluate(CreatePlayer(99), skill);
        AssertSkills(result, [], [skill]);
        AssertWaiting("Strike", true, false, 100, 99);
    }

    [TestMethod]
    public void GetAvailableSkills_ReadyUltimateWithResources_LogsAvailability()
    {
        var skill = Ultimate(cost: 20, level: 1, ready: true);
        var result = Evaluate(CreatePlayer(), skill);
        AssertSkills(result, [skill], []);
        AssertAvailable(UltimateAvailable, "Nova", 20, 100);
    }

    [TestMethod]
    public void GetAvailableSkills_UnreadyUltimate_LogsWaiting()
    {
        var skill = Ultimate(cost: 20, level: 1, ready: false);
        var result = Evaluate(CreatePlayer(), skill);
        AssertSkills(result, [], [skill]);
        Trace(UltimateWaiting, ("SkillName", "Nova"), ("PlayerName", "Hero"));
    }

    [TestMethod]
    public void GetAvailableSkills_UnreadyUltimateWithoutResources_LogsWaiting()
    {
        var skill = Ultimate(cost: 20, level: 1, ready: false);
        var result = Evaluate(CreatePlayer(10), skill);
        AssertSkills(result, [], [skill]);
        Trace(UltimateWaiting, ("SkillName", "Nova"), ("PlayerName", "Hero"));
    }

    [TestMethod]
    public void GetAvailableSkills_ReadyUltimateWithoutResources_LogsExclusion()
    {
        var skill = Ultimate(cost: 20, level: 1, ready: true);
        var result = Evaluate(CreatePlayer(10), skill);
        AssertSkills(result, [], []);
        AssertAvailable(UltimateExcluded, "Nova", 20, 10);
    }

    [TestMethod]
    public void GetAvailableSkills_LockedUltimate_LogsLevelRequirement()
    {
        var skill = Ultimate(cost: 20, level: 5, ready: true);
        var result = Evaluate(CreatePlayer(), skill);
        AssertSkills(result, [], []);
        Trace(Locked, ("SkillName", "Nova"), ("RequiredLevel", 5), ("PlayerLevel", 1));
    }

    [TestMethod]
    public void GetAvailableSkills_ReadyUltimate_CostEqualsCurrentResource_LogsAvailability()
    {
        var skill = Ultimate(cost: 20, level: 1, ready: true);
        var result = Evaluate(CreatePlayer(20), skill);
        AssertSkills(result, [skill], []);
        AssertAvailable(UltimateAvailable, "Nova", 20, 20);
    }

    [TestMethod]
    public void GetAvailableSkills_Success_LogsCompletionSummary()
    {
        Evaluate(CreatePlayer(), Regular());
        Summary(1, 0, 0, 0);
    }

    [TestMethod]
    public void GetAvailableSkills_MixedSkills_LogsAccurateClassificationCounts()
    {
        var regular = Regular();
        var waiting = Regular("Wait", cost: 60);
        var ultimate = Ultimate();
        var unready = Ultimate("Charging", ready: false);
        var result = Evaluate(CreatePlayer(50), regular, waiting, ultimate, unready, Regular("Locked", level: 2),
            Regular("Too expensive", cost: 101), Ultimate("Unaffordable", cost: 60));
        AssertSkills(result, [regular, ultimate], [waiting, unready]);
        Summary(2, 2, 1, 2);
        Trace(Unlocks, ("UnlockedSkillCount", 6), ("LockedSkillCount", 1));
    }

    [TestMethod]
    public void GetAvailableSkills_AllSkillsLocked_LogsZeroAvailableSkills()
    {
        AssertSkills(Evaluate(CreatePlayer(), Regular(level: 2), Ultimate(level: 3)), [], []);
        Summary(0, 0, 2, 0);
    }

    [TestMethod]
    public void GetAvailableSkills_AllSkillsExcluded_LogsZeroAvailableSkills()
    {
        AssertSkills(Evaluate(CreatePlayer(10), Regular(cost: 101), Ultimate(cost: 20)), [], []);
        Summary(0, 0, 0, 2);
    }

    [TestMethod]
    public void GetAvailableSkills_MultipleSkills_LogsEachClassificationOnce()
    {
        Evaluate(CreatePlayer(50), Regular(), Regular("Wait", cost: 60), Regular("Locked", level: 2),
            Regular("Expensive", cost: 101), Ultimate(), Ultimate("Charging", ready: false),
            Ultimate("Unaffordable", cost: 60));
        var templates = new[]
            { Available, Waiting, Locked, Excluded, UltimateAvailable, UltimateWaiting, UltimateExcluded };
        foreach (var template in templates)
            Trace(template);
        Assert.AreEqual(10, _loggerMock.Invocations.Count(i => i.Method.Name == "Log"));
    }

    [TestMethod]
    public void GetAvailableSkills_RepeatedEvaluation_LogsUpdatedResourceState()
    {
        var player = CreatePlayer(30);
        var skill = Regular(cost: 20);
        AssertSkills(Evaluate(player, skill), [skill], []);
        AssertAvailable(Available, "Strike", 20, 30);
        Summary(1, 0, 0, 0);
        _loggerMock.Invocations.Clear();
        player.Archetype.UseResource(20);
        AssertSkills(Evaluate(player), [], [skill]);
        AssertWaiting("Strike", true, false, 20, 10);
        Summary(0, 1, 0, 0);
    }

    [TestMethod]
    public void GetAvailableSkills_RepeatedEvaluation_LogsUpdatedCooldownState()
    {
        var player = CreatePlayer();
        var skill = Regular(ready: false);
        AssertSkills(Evaluate(player, skill), [], [skill]);
        AssertWaiting("Strike", false, true, 10, 100);
        _loggerMock.Invocations.Clear();
        skill.ElapsedTime = skill.Cooldown;
        AssertSkills(Evaluate(player), [skill], []);
        AssertAvailable(Available, "Strike", 10, 100);
        Summary(1, 0, 0, 0);
    }

    [TestMethod]
    public void GetAvailableSkills_RepeatedEvaluation_LogsUpdatedUltimateReadiness()
    {
        var player = CreatePlayer();
        var skill = Ultimate(ready: false);
        AssertSkills(Evaluate(player, skill), [], [skill]);
        Trace(UltimateWaiting, ("SkillName", "Nova"));
        _loggerMock.Invocations.Clear();
        skill.ElapsedTime = skill.Cooldown;
        AssertSkills(Evaluate(player), [skill], []);
        AssertAvailable(UltimateAvailable, "Nova", 20, 100);
        Summary(1, 0, 0, 0);
    }

    [TestMethod]
    public void GetAvailableSkills_Logging_PreservesRegularBeforeUltimateOrdering()
    {
        var ultimate1 = Ultimate("U1");
        var ultimate2 = Ultimate("U2");
        var regular1 = Regular("R1");
        var regular2 = Regular("R2");
        var waitingUltimate = Ultimate("WU", ready: false);
        var waitingRegular = Regular("WR", ready: false);
        var result = Evaluate(CreatePlayer(), ultimate1, waitingUltimate, regular1, ultimate2, waitingRegular,
            regular2);
        AssertSkills(result, [regular1, regular2, ultimate1, ultimate2], [waitingRegular, waitingUltimate]);
        Summary(4, 2, 0, 0);
    }

    // Log-level guards and the allocation-free single-skill query

    private int LogCount(LogLevel level)
        => _loggerMock.Invocations.Count(i => i.Method.Name == "Log" && Equals(i.Arguments[0], level));

    private void AssertNoLogging()
    {
        Assert.IsFalse(_loggerMock.Invocations.Any(i => i.Method.Name == "Log"));
        Assert.IsFalse(_loggerMock.Invocations.Any(i => i.Method.Name == "IsEnabled"));
    }

    [DataTestMethod]
    [DataRow(true, true, 9, 1)]
    [DataRow(true, false, 9, 0)]
    [DataRow(false, true, 0, 1)]
    [DataRow(false, false, 0, 0)]
    public void GetAvailableSkills_EnabledLogLevels_ControlDiagnosticsWithoutChangingClassification(bool traceEnabled,
        bool debugEnabled, int expectedTrace, int expectedDebug)
    {
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(traceEnabled);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Debug)).Returns(debugEnabled);

        var player = CreatePlayer(50);
        var regular = Regular("Ready");
        var waiting = Regular("Waiting", cost: 60);
        var locked = Regular("Locked", level: 2);
        var excluded = Regular("Excluded", cost: 101);
        var ultimate = Ultimate("Ready ultimate");
        var charging = Ultimate("Charging ultimate", ready: false);
        var unaffordable = Ultimate("Unaffordable ultimate", cost: 60);

        var result = Evaluate(player, ultimate, charging, regular, locked, waiting, unaffordable, excluded);

        AssertSkills(result, [regular, ultimate], [waiting, charging]);
        Assert.AreEqual(expectedTrace, LogCount(LogLevel.Trace));
        Assert.AreEqual(expectedDebug, LogCount(LogLevel.Debug));
        Assert.AreEqual(expectedTrace + expectedDebug, _loggerMock.Invocations.Count(i => i.Method.Name == "Log"));

        if (traceEnabled)
        {
            Trace(Start, ("PlayerName", "Hero"), ("PlayerLevel", 1), ("CurrentResource", 50), ("MaxResource", 100),
                ("TotalSkillCount", 7));
            Trace(Unlocks, ("PlayerName", "Hero"), ("UnlockedSkillCount", 6), ("LockedSkillCount", 1));
            AssertAvailable(Available, "Ready", 10, 50);
            AssertWaiting("Waiting", true, false, 60, 50);
            Trace(Locked, ("SkillName", "Locked"), ("RequiredLevel", 2), ("PlayerLevel", 1));
            Trace(Excluded, ("SkillName", "Excluded"), ("SkillCost", 101), ("MaxResource", 100));
            AssertAvailable(UltimateAvailable, "Ready ultimate", 20, 50);
            Trace(UltimateWaiting, ("SkillName", "Charging ultimate"));
            AssertAvailable(UltimateExcluded, "Unaffordable ultimate", 60, 50);
        }

        if (debugEnabled)
            Summary(2, 2, 1, 2);

        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Trace), Times.Once);
        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Debug), Times.Once);
    }

    [TestMethod]
    public void IsSkillUsable_OwnedUsableAndUnavailableSkills_DoesNotEmitOrCheckLogs()
    {
        var player = CreatePlayer(50);
        var ready = Regular("Ready");
        var waiting = Regular("Waiting", ready: false);
        var locked = Regular("Locked", level: 2);
        var excluded = Regular("Excluded", cost: 101);
        var readyUltimate = Ultimate("Ready ultimate");
        var charging = Ultimate("Charging ultimate", ready: false);
        var unaffordable = Ultimate("Unaffordable ultimate", cost: 60);

        foreach (var skill in new Skill[] { ready, waiting, locked, excluded, readyUltimate, charging, unaffordable })
            player.Archetype.Skills.Add(skill);

        Assert.IsTrue(_helper.IsSkillUsable(player, ready));
        Assert.IsTrue(_helper.IsSkillUsable(player, readyUltimate));
        Assert.IsFalse(_helper.IsSkillUsable(player, waiting));
        Assert.IsFalse(_helper.IsSkillUsable(player, locked));
        Assert.IsFalse(_helper.IsSkillUsable(player, excluded));
        Assert.IsFalse(_helper.IsSkillUsable(player, charging));
        Assert.IsFalse(_helper.IsSkillUsable(player, unaffordable));

        AssertNoLogging();
    }

    [TestMethod]
    public void IsSkillUsable_UnownedSkillWithMatchingIdAndName_DoesNotLog()
    {
        var player = CreatePlayer();
        var owned = Regular();
        var unowned = Regular();
        owned.Id = 42;
        unowned.Id = 42;
        player.Archetype.Skills.Add(owned);

        Assert.IsTrue(_helper.IsSkillUsable(player, owned));
        Assert.IsFalse(_helper.IsSkillUsable(player, unowned));

        AssertNoLogging();
    }

    [TestMethod]
    public void IsSkillUsable_NullPlayer_DoesNotLog()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => _helper.IsSkillUsable(null!, Regular()));

        Assert.AreEqual("player", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void IsSkillUsable_NullSkill_DoesNotLog()
    {
        var exception =
            Assert.ThrowsException<ArgumentNullException>(() => _helper.IsSkillUsable(CreatePlayer(), null!));

        Assert.AreEqual("skill", exception.ParamName);
        AssertNoLogging();
    }

    [TestMethod]
    public void IsSkillUsable_AfterLoggedEvaluation_DoesNotAddDuplicateDiagnostics()
    {
        var player = CreatePlayer();
        var ready = Regular();
        var charging = Ultimate(ready: false);

        AssertSkills(Evaluate(player, ready, charging), [ready], [charging]);
        var invocationCount = _loggerMock.Invocations.Count;

        for (var i = 0; i < 3; i++)
        {
            Assert.IsTrue(_helper.IsSkillUsable(player, ready));
            Assert.IsFalse(_helper.IsSkillUsable(player, charging));
        }

        Assert.AreEqual(invocationCount, _loggerMock.Invocations.Count);
        AssertAvailable(Available, "Strike", 10, 100);
        Trace(UltimateWaiting, ("SkillName", "Nova"), ("PlayerName", "Hero"));
        Summary(1, 1, 0, 0);
    }

    // Classification precedence and updated runtime state

    [TestMethod]
    public void GetAvailableSkills_RegularSkillExceedsMaximumAndIsOnCooldown_LogsOnlyExclusion()
    {
        var skill = Regular(cost: 101, ready: false);

        AssertSkills(Evaluate(CreatePlayer(10), skill), [], []);

        Trace(Excluded, ("SkillName", "Strike"), ("PlayerName", "Hero"), ("SkillCost", 101), ("MaxResource", 100));
        Summary(0, 0, 0, 1);
        Assert.AreEqual(3, LogCount(LogLevel.Trace));
        Assert.AreEqual(1, LogCount(LogLevel.Debug));
    }

    [TestMethod]
    public void GetAvailableSkills_UnchargedUltimateExceedsMaximum_LogsWaitingRatherThanExclusion()
    {
        var skill = Ultimate(cost: 101, ready: false);

        AssertSkills(Evaluate(CreatePlayer(10), skill), [], [skill]);

        Trace(UltimateWaiting, ("SkillName", "Nova"), ("PlayerName", "Hero"));
        Summary(0, 1, 0, 0);
        Assert.AreEqual(3, LogCount(LogLevel.Trace));
        Assert.AreEqual(1, LogCount(LogLevel.Debug));
    }

    [TestMethod]
    public void GetAvailableSkills_LockedUnaffordableChargingUltimate_LogsOnlyLevelRestriction()
    {
        var skill = Ultimate(cost: 101, level: 2, ready: false);

        AssertSkills(Evaluate(CreatePlayer(10), skill), [], []);

        Trace(Locked, ("SkillName", "Nova"), ("PlayerName", "Hero"), ("RequiredLevel", 2), ("PlayerLevel", 1));
        Trace(Unlocks, ("UnlockedSkillCount", 0), ("LockedSkillCount", 1));
        Summary(0, 0, 1, 0);
        Assert.AreEqual(3, LogCount(LogLevel.Trace));
        Assert.AreEqual(1, LogCount(LogLevel.Debug));
    }

    [TestMethod]
    public void GetAvailableSkills_RepeatedEvaluation_LogsMaximumResourceIncrease()
    {
        var player = CreatePlayer(current: 10, maximum: 10);
        var skill = Regular(cost: 15);

        AssertSkills(Evaluate(player, skill), [], []);
        Trace(Excluded, ("SkillName", "Strike"), ("SkillCost", 15), ("MaxResource", 10));
        Summary(0, 0, 0, 1);

        _loggerMock.Invocations.Clear();
        player.Archetype.SetMaxResource(15);

        AssertSkills(Evaluate(player), [], [skill]);
        Trace(Start, ("CurrentResource", 10), ("MaxResource", 15));
        AssertWaiting("Strike", true, false, 15, 10);
        Summary(0, 1, 0, 0);
    }

    [TestMethod]
    public void GetAvailableSkills_RepeatedEvaluation_LogsLevelUnlock()
    {
        var player = CreatePlayer();
        var skill = Regular(level: 2);

        AssertSkills(Evaluate(player, skill), [], []);
        Trace(Locked, ("SkillName", "Strike"), ("PlayerLevel", 1), ("RequiredLevel", 2));
        Summary(0, 0, 1, 0);

        _loggerMock.Invocations.Clear();
        player.Level = 2;

        AssertSkills(Evaluate(player), [skill], []);
        Trace(Start, ("PlayerLevel", 2));
        Trace(Unlocks, ("UnlockedSkillCount", 1), ("LockedSkillCount", 0));
        AssertAvailable(Available, "Strike", 10, 100);
        Summary(1, 0, 0, 0);
    }

    [TestMethod]
    public void GetAvailableSkills_UltimateChargesWithoutResources_LogsWaitingThenExclusionThenAvailability()
    {
        var player = CreatePlayer(10);
        var skill = Ultimate(cost: 20, ready: false);
        skill.ElapsedTime = 2;

        AssertSkills(Evaluate(player, skill), [], [skill]);
        Trace(UltimateWaiting, ("SkillName", "Nova"), ("PlayerName", "Hero"));
        Summary(0, 1, 0, 0);

        _loggerMock.Invocations.Clear();
        skill.UpdateElapsedTime();

        AssertSkills(Evaluate(player), [], []);
        AssertAvailable(UltimateExcluded, "Nova", 20, 10);
        Summary(0, 0, 0, 1);

        _loggerMock.Invocations.Clear();
        player.Archetype.RecoverResource(10);

        AssertSkills(Evaluate(player), [skill], []);
        AssertAvailable(UltimateAvailable, "Nova", 20, 20);
        Summary(1, 0, 0, 0);
    }

    [TestMethod]
    public void GetAvailableSkills_LogsSkillClassificationsInEvaluationOrderAndSummaryLast()
    {
        var player = CreatePlayer(50);
        var ultimate = Ultimate("Nova");
        var regular = Regular("Strike");
        var locked = Regular("Locked", level: 2);
        var charging = Ultimate("Charging", ready: false);

        AssertSkills(Evaluate(player, ultimate, regular, locked, charging), [regular, ultimate], [charging]);

        var loggedTemplates = _loggerMock.Invocations
            .Where(i => i.Method.Name == "Log")
            .Select(i =>
                ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).Single(p => p.Key == "{OriginalFormat}")
                .Value)
            .ToArray();

        CollectionAssert.AreEqual(
            new object[] { Start, UltimateAvailable, Available, Locked, UltimateWaiting, Unlocks, Complete },
            loggedTemplates);
        Summary(2, 1, 1, 0);
    }

    #region Availability Presentation Logging

    [TestMethod]
    public void GetUnavailableSkills_NullPlayer_DoesNotLog()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.GetUnavailableSkills(null!));

        Assert.AreEqual("player", exception.ParamName);

        AssertNoLogging();
    }

    [TestMethod]
    public void GetUnavailableSkillReason_NullPlayer_DoesNotLog()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.GetUnavailableSkillReason(null!, Regular()));

        Assert.AreEqual("player", exception.ParamName);

        AssertNoLogging();
    }

    [TestMethod]
    public void GetUnavailableSkillReason_NullSkill_DoesNotLog()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() =>
            _helper.GetUnavailableSkillReason(CreatePlayer(), null!));

        Assert.AreEqual("skill", exception.ParamName);

        AssertNoLogging();
    }

    [TestMethod]
    public void GetUnavailableSkills_EmptySkillCollection_DoesNotLog()
    {
        var result = _helper.GetUnavailableSkills(CreatePlayer());

        Assert.AreEqual(0, result.Count);

        AssertNoLogging();
    }

    [TestMethod]
    public void GetUnavailableSkills_AllSkillsUsable_DoesNotLog()
    {
        var player = CreatePlayer();

        var regular = Regular();
        var ultimate = Ultimate();

        player.Archetype.Skills.Add(regular);
        player.Archetype.Skills.Add(ultimate);

        var result = _helper.GetUnavailableSkills(player);

        Assert.AreEqual(0, result.Count);

        AssertNoLogging();
    }

    [TestMethod]
    public void GetUnavailableSkills_MixedAvailabilityStates_DoesNotEmitOrCheckLogs()
    {
        var player = CreatePlayer(50);

        var ready = Regular("Ready");
        var waiting = Regular("Waiting", cost: 60);
        var cooldown = Regular("Cooldown", ready: false);
        var locked = Regular("Locked", level: 2);
        var excluded = Regular("Excluded", cost: 101);

        var readyUltimate = Ultimate("Ready Ultimate");
        var charging = Ultimate("Charging Ultimate", ready: false);
        var unaffordable = Ultimate("Unaffordable Ultimate", cost: 60);
        var lockedUltimate = Ultimate("Locked Ultimate", level: 2);

        foreach (var skill in new Skill[]
                 {
                     readyUltimate,
                     charging,
                     ready,
                     waiting,
                     cooldown,
                     locked,
                     unaffordable,
                     excluded,
                     lockedUltimate
                 })
        {
            player.Archetype.Skills.Add(skill);
        }

        var result = _helper.GetUnavailableSkills(player);

        CollectionAssert.AreEqual(new Skill[]
        {
            waiting,
            cooldown,
            locked,
            excluded,
            charging,
            unaffordable,
            lockedUltimate
        }, result);

        AssertNoLogging();
    }

    [TestMethod]
    public void GetUnavailableSkillReason_UsableSkills_DoesNotEmitOrCheckLogs()
    {
        var player = CreatePlayer();

        var regular = Regular();
        var ultimate = Ultimate();

        player.Archetype.Skills.Add(regular);
        player.Archetype.Skills.Add(ultimate);

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, regular));
        Assert.IsNull(_helper.GetUnavailableSkillReason(player, ultimate));

        AssertNoLogging();
    }

    [TestMethod]
    public void GetUnavailableSkillReason_UnavailableSkills_DoesNotEmitOrCheckLogs()
    {
        var player = CreatePlayer(50);
        player.Archetype.ResourceName = "Mana";

        var waiting = Regular("Waiting", cost: 60);
        var cooldown = Regular("Cooldown", ready: false);
        var locked = Regular("Locked", level: 2);
        var excluded = Regular("Excluded", cost: 101);
        var charging = Ultimate("Charging Ultimate", ready: false);
        var unaffordable = Ultimate("Unaffordable Ultimate", cost: 60);

        foreach (var skill in new Skill[]
                 {
                     waiting,
                     cooldown,
                     locked,
                     excluded,
                     charging,
                     unaffordable
                 })
        {
            player.Archetype.Skills.Add(skill);
        }

        Assert.AreEqual(
            "Requires 60 Mana (available: 50).",
            _helper.GetUnavailableSkillReason(player, waiting));

        Assert.AreEqual(
            "Cooldown: 3 turns remaining.",
            _helper.GetUnavailableSkillReason(player, cooldown));

        Assert.AreEqual(
            "Requires level 2 (current level: 1).",
            _helper.GetUnavailableSkillReason(player, locked));

        Assert.AreEqual(
            "Requires 101 Mana (maximum: 100).",
            _helper.GetUnavailableSkillReason(player, excluded));

        Assert.AreEqual(
            "Charging: 3 turns remaining.",
            _helper.GetUnavailableSkillReason(player, charging));

        Assert.AreEqual(
            "Requires 60 Mana (available: 50).",
            _helper.GetUnavailableSkillReason(player, unaffordable));

        AssertNoLogging();
    }

    [TestMethod]
    public void GetUnavailableSkillReason_MultipleRestrictions_DoesNotEmitOrCheckLogs()
    {
        var player = CreatePlayer(10);
        player.Archetype.ResourceName = "Mana";

        var regular = Regular(cost: 20, ready: false);
        var ultimate = Ultimate(cost: 101, ready: false);

        player.Archetype.Skills.Add(regular);
        player.Archetype.Skills.Add(ultimate);

        Assert.AreEqual(
            "Cooldown: 3 turns remaining. Requires 20 Mana (available: 10).",
            _helper.GetUnavailableSkillReason(player, regular));

        Assert.AreEqual(
            "Charging: 3 turns remaining. Requires 101 Mana (maximum: 100).",
            _helper.GetUnavailableSkillReason(player, ultimate));

        AssertNoLogging();
    }

    [TestMethod]
    public void GetUnavailableSkillReason_UnownedSkill_DoesNotLog()
    {
        var player = CreatePlayer();

        var owned = Regular();
        var unowned = Regular();

        owned.Id = 42;
        unowned.Id = 42;

        player.Archetype.Skills.Add(owned);

        Assert.AreEqual(
            "This skill does not belong to the player.",
            _helper.GetUnavailableSkillReason(player, unowned));

        AssertNoLogging();
    }

    [TestMethod]
    public void GetUnavailableSkillReason_RemovedSkill_DoesNotLog()
    {
        var player = CreatePlayer();

        var skill = Regular();

        player.Archetype.Skills.Add(skill);

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, skill));

        player.Archetype.Skills.Remove(skill);

        Assert.AreEqual(
            "This skill does not belong to the player.",
            _helper.GetUnavailableSkillReason(player, skill));

        AssertNoLogging();
    }

    [TestMethod]
    public void GetUnavailableSkills_AfterLoggedEvaluation_DoesNotAddDuplicateDiagnostics()
    {
        var player = CreatePlayer(50);

        var ready = Regular("Ready");
        var waiting = Regular("Waiting", cost: 60);
        var locked = Regular("Locked", level: 2);
        var excluded = Regular("Excluded", cost: 101);
        var charging = Ultimate("Charging Ultimate", ready: false);
        var unaffordable = Ultimate("Unaffordable Ultimate", cost: 60);

        AssertSkills(
            Evaluate(player, ready, waiting, locked, excluded, charging, unaffordable),
            [ready],
            [waiting, charging]);

        var invocationCount = _loggerMock.Invocations.Count;

        for (var i = 0; i < 3; i++)
        {
            var unavailable = _helper.GetUnavailableSkills(player);

            CollectionAssert.AreEqual(new Skill[]
            {
                waiting,
                locked,
                excluded,
                charging,
                unaffordable
            }, unavailable);
        }

        Assert.AreEqual(invocationCount, _loggerMock.Invocations.Count);

        Summary(1, 2, 1, 2);

        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Trace), Times.Once());
        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Debug), Times.Once());
    }

    [TestMethod]
    public void GetUnavailableSkillReason_AfterLoggedEvaluation_DoesNotAddDuplicateDiagnostics()
    {
        var player = CreatePlayer(50);
        player.Archetype.ResourceName = "Mana";

        var ready = Regular("Ready");
        var waiting = Regular("Waiting", cost: 60);
        var charging = Ultimate("Charging Ultimate", ready: false);

        AssertSkills(
            Evaluate(player, ready, waiting, charging),
            [ready],
            [waiting, charging]);

        var invocationCount = _loggerMock.Invocations.Count;

        for (var i = 0; i < 3; i++)
        {
            Assert.IsNull(
                _helper.GetUnavailableSkillReason(player, ready));

            Assert.AreEqual(
                "Requires 60 Mana (available: 50).",
                _helper.GetUnavailableSkillReason(player, waiting));

            Assert.AreEqual(
                "Charging: 3 turns remaining.",
                _helper.GetUnavailableSkillReason(player, charging));
        }

        Assert.AreEqual(invocationCount, _loggerMock.Invocations.Count);

        AssertAvailable(Available, "Ready", 10, 50);
        AssertWaiting("Waiting", true, false, 60, 50);
        Trace(UltimateWaiting, ("SkillName", "Charging Ultimate"));
        Summary(1, 2, 0, 0);

        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Trace), Times.Once());
        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Debug), Times.Once());
    }

    [TestMethod]
    public void AvailabilityPresentation_RuntimeStateChanges_UpdateFeedbackWithoutLogging()
    {
        var player = CreatePlayer(10);
        player.Archetype.ResourceName = "Mana";

        var skill = Regular(cost: 20, ready: false);
        skill.ElapsedTime = 2;

        player.Archetype.Skills.Add(skill);

        CollectionAssert.AreEqual(
            new Skill[] { skill },
            _helper.GetUnavailableSkills(player));

        Assert.AreEqual(
            "Cooldown: 1 turn remaining. Requires 20 Mana (available: 10).",
            _helper.GetUnavailableSkillReason(player, skill));

        skill.UpdateElapsedTime();

        Assert.AreEqual(
            "Requires 20 Mana (available: 10).",
            _helper.GetUnavailableSkillReason(player, skill));

        player.Archetype.RecoverResource(10);

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, skill));
        Assert.AreEqual(0, _helper.GetUnavailableSkills(player).Count);

        AssertNoLogging();
    }

    [DataTestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void AvailabilityPresentation_LogLevelConfiguration_DoesNotAffectFeedback(
        bool traceEnabled, bool debugEnabled)
    {
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Trace)).Returns(traceEnabled);
        _loggerMock.Setup(l => l.IsEnabled(LogLevel.Debug)).Returns(debugEnabled);

        var player = CreatePlayer(50);
        player.Archetype.ResourceName = "Mana";

        var ready = Regular("Ready");
        var waiting = Regular("Waiting", cost: 60);
        var charging = Ultimate("Charging Ultimate", ready: false);

        player.Archetype.Skills.Add(ready);
        player.Archetype.Skills.Add(waiting);
        player.Archetype.Skills.Add(charging);

        CollectionAssert.AreEqual(
            new Skill[] { waiting, charging },
            _helper.GetUnavailableSkills(player));

        Assert.IsNull(_helper.GetUnavailableSkillReason(player, ready));

        Assert.AreEqual(
            "Requires 60 Mana (available: 50).",
            _helper.GetUnavailableSkillReason(player, waiting));

        Assert.AreEqual(
            "Charging: 3 turns remaining.",
            _helper.GetUnavailableSkillReason(player, charging));

        AssertNoLogging();
    }

    [TestMethod]
    public void AvailabilityPresentation_BeforeLoggedEvaluation_DoesNotChangeClassificationDiagnostics()
    {
        var player = CreatePlayer(50);

        var ready = Regular("Ready");
        var waiting = Regular("Waiting", cost: 60);
        var locked = Regular("Locked", level: 2);
        var excluded = Regular("Excluded", cost: 101);
        var readyUltimate = Ultimate("Ready Ultimate");
        var charging = Ultimate("Charging Ultimate", ready: false);
        var unaffordable = Ultimate("Unaffordable Ultimate", cost: 60);

        foreach (var skill in new Skill[]
                 {
                     ready,
                     waiting,
                     locked,
                     excluded,
                     readyUltimate,
                     charging,
                     unaffordable
                 })
        {
            player.Archetype.Skills.Add(skill);
        }

        var unavailable = _helper.GetUnavailableSkills(player);

        foreach (var skill in unavailable)
        {
            Assert.IsNotNull(
                _helper.GetUnavailableSkillReason(player, skill));
        }

        AssertNoLogging();

        var result = _helper.GetAvailableSkills(player);

        AssertSkills(
            result,
            [ready, readyUltimate],
            [waiting, charging]);

        Trace(Start,
            ("PlayerName", "Hero"),
            ("CurrentResource", 50),
            ("MaxResource", 100),
            ("TotalSkillCount", 7));

        Trace(Unlocks,
            ("UnlockedSkillCount", 6),
            ("LockedSkillCount", 1));

        Summary(2, 2, 1, 2);

        Assert.AreEqual(9, LogCount(LogLevel.Trace));
        Assert.AreEqual(1, LogCount(LogLevel.Debug));

        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Trace), Times.Once());
        _loggerMock.Verify(l => l.IsEnabled(LogLevel.Debug), Times.Once());
    }

    #endregion
}