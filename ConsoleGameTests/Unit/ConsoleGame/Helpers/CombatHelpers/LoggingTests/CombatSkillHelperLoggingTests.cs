using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGame.Helpers.CombatHelpers.LoggingTests;

[TestClass]
public class CombatSkillHelperLoggingTests
{
    private const string Start = "Evaluating combat skill availability for player {PlayerName}. Level: {PlayerLevel}, Current resource: {CurrentResource}, Maximum resource: {MaxResource}, Total skills: {TotalSkillCount}";
    private const string Locked = "Skill {SkillName} is locked for player {PlayerName}. Required level: {RequiredLevel}, Player level: {PlayerLevel}";
    private const string Available = "Skill {SkillName} is available for player {PlayerName}. Cost: {SkillCost}, Current resource: {CurrentResource}";
    private const string Excluded = "Skill {SkillName} exceeds maximum resources for player {PlayerName}. Cost: {SkillCost}, Maximum resource: {MaxResource}";
    private const string Waiting = "Skill {SkillName} is waiting for player {PlayerName}. Insufficient resources: {InsufficientResources}, On cooldown: {IsOnCooldown}, Cost: {SkillCost}, Current resource: {CurrentResource}";
    private const string UltimateWaiting = "Ultimate skill {SkillName} is waiting for readiness for player {PlayerName}.";
    private const string UltimateAvailable = "Ultimate skill {SkillName} is available for player {PlayerName}. Cost: {SkillCost}, Current resource: {CurrentResource}";
    private const string UltimateExcluded = "Ultimate skill {SkillName} is ready but has insufficient resources for player {PlayerName}. Cost: {SkillCost}, Current resource: {CurrentResource}";
    private const string Unlocks = "Evaluated skill unlock requirements for player {PlayerName}. Unlocked skills: {UnlockedSkillCount}, Locked skills: {LockedSkillCount}";
    private const string Complete = "Completed combat skill availability evaluation for player {PlayerName}. Usable skills: {UsableSkillCount}, Waiting skills: {WaitingSkillCount}, Locked skills: {LockedSkillCount}, Excluded skills: {ExcludedSkillCount}";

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
        var player = new Player { Name = "Hero", Level = 1, Archetype = new Archetype(maximum) { Name = "Test Archetype", ArchetypeType = ArchetypeType.Martial, Skills = new List<Skill>() } };
        if (current < maximum)
            player.Archetype.UseResource(maximum - current);
        return player;
    }

    private static Skill Regular(string name = "Strike", int cost = 10, int level = 1, bool ready = true) => new SupportSkill
    {
        Name = name, RequiredLevel = level, Cost = cost, Cooldown = 3, ElapsedTime = ready ? 3 : 0,
        Power = 10, TargetType = TargetType.Self, SkillCategory = SkillCategory.Support
    };

    private static UltimateSkill Ultimate(string name = "Nova", int cost = 20, int level = 1, bool ready = true) => new()
    {
        Name = name, RequiredLevel = level, Cost = cost, Cooldown = 3, ElapsedTime = ready ? 3 : 0,
        Power = 50, TargetType = TargetType.SingleEnemy, SkillCategory = SkillCategory.Ultimate, DamageType = DamageType.Magical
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
            .Select(i => ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value))
            .Where(p => p.TryGetValue("{OriginalFormat}", out var format) && Equals(format, template))
            .Where(p => properties.All(expected => p.TryGetValue(expected.Key, out var actual) && Equals(actual, expected.Value)))
            .ToList();
        Assert.AreEqual(1, matches.Count, $"Expected exactly one {level} log matching: {template}");
    }

    private void Trace(string template, params (string Key, object Value)[] properties) => AssertLog(LogLevel.Trace, template, properties);
    private void Summary(int usable, int waiting, int locked, int excluded) => AssertLog(LogLevel.Debug, Complete, ("PlayerName", "Hero"), ("UsableSkillCount", usable), ("WaitingSkillCount", waiting), ("LockedSkillCount", locked), ("ExcludedSkillCount", excluded));
    private void AssertWaiting(string name, bool resources, bool cooldown, int cost, int current) => Trace(Waiting, ("SkillName", name), ("PlayerName", "Hero"), ("InsufficientResources", resources), ("IsOnCooldown", cooldown), ("SkillCost", cost), ("CurrentResource", current));
    private void AssertAvailable(string template, string name, int cost, int current) => Trace(template, ("SkillName", name), ("PlayerName", "Hero"), ("SkillCost", cost), ("CurrentResource", current));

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
        Trace(Start, ("PlayerName", "Hero"), ("PlayerLevel", 1), ("CurrentResource", 40), ("MaxResource", 100), ("TotalSkillCount", 1));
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
        var result = Evaluate(CreatePlayer(50), regular, waiting, ultimate, unready, Regular("Locked", level: 2), Regular("Too expensive", cost: 101), Ultimate("Unaffordable", cost: 60));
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
        Evaluate(CreatePlayer(50), Regular(), Regular("Wait", cost: 60), Regular("Locked", level: 2), Regular("Expensive", cost: 101), Ultimate(), Ultimate("Charging", ready: false), Ultimate("Unaffordable", cost: 60));
        var templates = new[] { Available, Waiting, Locked, Excluded, UltimateAvailable, UltimateWaiting, UltimateExcluded };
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
        var result = Evaluate(CreatePlayer(), ultimate1, waitingUltimate, regular1, ultimate2, waitingRegular, regular2);
        AssertSkills(result, [regular1, regular2, ultimate1, ultimate2], [waitingRegular, waitingUltimate]);
        Summary(4, 2, 0, 0);
    }
}