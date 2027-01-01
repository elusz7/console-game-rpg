using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Helpers;

[TestClass]
public class DamageResolverLoggingTests
{
    private Mock<IRandomProvider> _randomMock = null!;
    private Mock<ILogger<DamageResolver>> _loggerMock = null!;
    private DamageResolver _resolver = null!;

    private const string Incoming = "Resolving incoming damage against {TargetType}. Standard damage: {IncomingStandardDamage}, Damage type: {DamageType}, Elemental damage: {IncomingElementalDamage}, Element: {Element}";
    private const string MonsterModifiers = "Monster defensive modifiers: Defense: {Defense}, Resistance: {Resistance}, Resilience: {Resilience}, Vulnerability: {Vulnerability}";
    private const string PlayerModifiers = "Player defensive modifiers: Defense: {Defense}, Resistance: {Resistance}, Armor resilience: {ArmorResilience}";
    private const string Dodge = "Dodge roll resolved for {TargetType}. Requested chance: {RequestedDodgeChance}, Effective chance: {EffectiveDodgeChance}, Roll: {DodgeRoll}, Dodged: {IsDodged}";
    private const string Standard = "Standard damage calculated for {TargetType}. Incoming standard damage: {IncomingStandardDamage}, Damage type: {DamageType}, Defense: {Defense}, Resistance: {Resistance}, Final damage: {FinalStandardDamage}";
    private const string MonsterElemental = "Monster elemental damage calculated. Incoming damage: {IncomingElementalDamage}, Element: {Element}, Resilience: {Resilience}, Vulnerability: {Vulnerability}, Final damage: {FinalElementalDamage}";
    private const string PlayerElemental = "Player elemental damage calculated. Incoming damage: {IncomingElementalDamage}, Element: {Element}, Armor resilience: {ArmorResilience}, Final damage: {FinalElementalDamage}";
    private const string Dodged = "Attack against {TargetType} was dodged. Avoided standard damage: {IncomingStandardDamage}, Avoided elemental damage: {IncomingElementalDamage}, Damage type: {DamageType}, Element: {Element}";
    private const string Completed = "Damage resolution completed for {TargetType}. Incoming standard damage: {IncomingStandardDamage}, Final standard damage: {FinalStandardDamage}, Incoming elemental damage: {IncomingElementalDamage}, Final elemental damage: {FinalElementalDamage}, Total final damage: {TotalFinalDamage}";

    [TestInitialize]
    public void Setup()
    {
        _randomMock = new Mock<IRandomProvider>(MockBehavior.Strict);
        _randomMock.Setup(r => r.NextDouble()).Returns(0.99);
        _loggerMock = new Mock<ILogger<DamageResolver>>();
        _loggerMock.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        _resolver = new DamageResolver(_randomMock.Object, _loggerMock.Object);
    }

    private static AttackDamage CreateAttack() => new(20, DamageType.Martial, 10, ElementType.Fire);
    private static MonsterDamageModifiers CreateMonsterModifiers() => new(5, 3, ElementType.Ice, ElementType.Fire);
    private static PlayerDamageModifiers CreatePlayerModifiers() => new(5, 3, 4);

    private List<(LogLevel Level, Dictionary<string, object?> Properties)> GetLogs()
    {
        return _loggerMock.Invocations
            .Where(i => i.Method.Name == nameof(ILogger.Log))
            .Select(i => ((LogLevel)i.Arguments[0], ((IEnumerable<KeyValuePair<string, object?>>)i.Arguments[2]).ToDictionary(p => p.Key, p => p.Value)))
            .ToList();
    }

    private void AssertLog(LogLevel level, string template, params (string Key, object? Value)[] properties)
    {
        var matches = GetLogs().Where(l => Equals(l.Properties["{OriginalFormat}"], template)).ToList();
        Assert.AreEqual(1, matches.Count, $"Expected exactly one log: {template}");
        Assert.AreEqual(level, matches[0].Level);
        foreach (var (key, value) in properties)
        {
            Assert.IsTrue(matches[0].Properties.ContainsKey(key), $"Missing structured property: {key}");
            var actual = matches[0].Properties[key];
            Assert.AreEqual(value?.GetType(), actual?.GetType(), $"Incorrect structured property type: {key}");
            Assert.AreEqual(value, actual, $"Incorrect structured property: {key}");
        }
    }

    private void AssertNoLog(string template) => Assert.IsFalse(GetLogs().Any(l => Equals(l.Properties["{OriginalFormat}"], template)), $"Unexpected log: {template}");

    private void AssertNoResolution()
    {
        Assert.AreEqual(0, GetLogs().Count);
        _randomMock.Verify(r => r.NextDouble(), Times.Never);
    }

    [TestMethod]
    public void Constructor_NullRandomProvider_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new DamageResolver(null!, _loggerMock.Object));
        Assert.AreEqual("randomProvider", exception.ParamName);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new DamageResolver(_randomMock.Object, null!));
        Assert.AreEqual("logger", exception.ParamName);
    }

    [TestMethod]
    public void ResolveMonsterDamage_ValidAttack_LogsIncomingDamage()
    {
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20M);
        AssertLog(LogLevel.Trace, Incoming, ("TargetType", "Monster"), ("IncomingStandardDamage", 20M), ("DamageType", DamageType.Martial), ("IncomingElementalDamage", 10M), ("Element", ElementType.Fire));
    }

    [TestMethod]
    public void ResolveMonsterDamage_ValidModifiers_LogsDefensiveModifiers()
    {
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20M);
        AssertLog(LogLevel.Trace, MonsterModifiers, ("Defense", 5M), ("Resistance", 3M), ("Resilience", ElementType.Ice), ("Vulnerability", ElementType.Fire));
    }

    [TestMethod]
    public void ResolveMonsterDamage_ValidAttack_LogsDodgeRoll()
    {
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20M);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Monster"), ("RequestedDodgeChance", 0.20M), ("EffectiveDodgeChance", 0.20M), ("DodgeRoll", 0.99M), ("IsDodged", false));
    }

    [TestMethod]
    public void ResolveMonsterDamage_DodgeChanceAboveMaximum_LogsCappedChance()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.34);
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 1.0M);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Monster"), ("RequestedDodgeChance", 1.0M), ("EffectiveDodgeChance", 0.33M), ("DodgeRoll", 0.34M), ("IsDodged", false));
    }

    [TestMethod]
    public void ResolveMonsterDamage_NegativeDodgeChance_LogsZeroChance()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.0);
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), -0.10M);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Monster"), ("RequestedDodgeChance", -0.10M), ("EffectiveDodgeChance", 0.0M), ("DodgeRoll", 0.0M), ("IsDodged", false));
    }

    [TestMethod]
    public void ResolveMonsterDamage_Dodged_LogsAvoidedDamage()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.0);
        var result = _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20M);
        Assert.IsTrue(result.IsDodged);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Monster"), ("RequestedDodgeChance", 0.20M), ("EffectiveDodgeChance", 0.20M), ("DodgeRoll", 0.0M), ("IsDodged", true));
        AssertLog(LogLevel.Debug, Dodged, ("TargetType", "Monster"), ("IncomingStandardDamage", 20M), ("IncomingElementalDamage", 10M), ("DamageType", DamageType.Martial), ("Element", ElementType.Fire));
    }

    [TestMethod]
    public void ResolveMonsterDamage_Dodged_DoesNotLogDamageCalculations()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.0);
        var result = _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20M);
        Assert.IsTrue(result.IsDodged);
        AssertNoLog(Standard);
        AssertNoLog(MonsterElemental);
        AssertNoLog(Completed);
    }

    [TestMethod]
    public void ResolveMonsterDamage_Hit_LogsStandardDamageCalculation()
    {
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20M);
        AssertLog(LogLevel.Trace, Standard, ("TargetType", "Monster"), ("IncomingStandardDamage", 20M), ("DamageType", DamageType.Martial), ("Defense", 5M), ("Resistance", 3M), ("FinalStandardDamage", 15));
    }

    [TestMethod]
    public void ResolveMonsterDamage_Hit_LogsElementalDamageCalculation()
    {
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20M);
        AssertLog(LogLevel.Trace, MonsterElemental, ("IncomingElementalDamage", 10M), ("Element", ElementType.Fire), ("Resilience", ElementType.Ice), ("Vulnerability", ElementType.Fire), ("FinalElementalDamage", 15));
    }

    [TestMethod]
    public void ResolveMonsterDamage_Hit_LogsCompletedResolution()
    {
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20M);
        AssertLog(LogLevel.Debug, Completed, ("TargetType", "Monster"), ("IncomingStandardDamage", 20M), ("FinalStandardDamage", 15), ("IncomingElementalDamage", 10M), ("FinalElementalDamage", 15), ("TotalFinalDamage", 30L));
        AssertNoLog(Dodged);
        CollectionAssert.AreEqual(new[] { Incoming, MonsterModifiers, Dodge, Standard, MonsterElemental, Completed }, GetLogs().Select(l => (string)l.Properties["{OriginalFormat}"]!).ToArray());
    }

    [TestMethod]
    public void ResolveMonsterDamage_CombinedDamage_LogsAccurateTotal()
    {
        var result = _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20M);
        Assert.AreEqual(15, result.FinalStandardDamage);
        Assert.AreEqual(15, result.FinalElementalDamage);
        AssertLog(LogLevel.Debug, Completed, ("TargetType", "Monster"), ("TotalFinalDamage", (long)result.FinalStandardDamage + result.FinalElementalDamage));
    }

    [TestMethod]
    public void ResolvePlayerDamage_ValidAttack_LogsIncomingDamage()
    {
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20M);
        AssertLog(LogLevel.Trace, Incoming, ("TargetType", "Player"), ("IncomingStandardDamage", 20M), ("DamageType", DamageType.Martial), ("IncomingElementalDamage", 10M), ("Element", ElementType.Fire));
    }

    [TestMethod]
    public void ResolvePlayerDamage_ValidModifiers_LogsDefensiveModifiers()
    {
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20M);
        AssertLog(LogLevel.Trace, PlayerModifiers, ("Defense", 5M), ("Resistance", 3M), ("ArmorResilience", 4));
    }

    [TestMethod]
    public void ResolvePlayerDamage_ValidAttack_LogsDodgeRoll()
    {
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20M);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Player"), ("RequestedDodgeChance", 0.20M), ("EffectiveDodgeChance", 0.20M), ("DodgeRoll", 0.99M), ("IsDodged", false));
    }

    [TestMethod]
    public void ResolvePlayerDamage_DodgeChanceAboveMaximum_LogsCappedChance()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.34);
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 1.0M);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Player"), ("RequestedDodgeChance", 1.0M), ("EffectiveDodgeChance", 0.33M), ("DodgeRoll", 0.34M), ("IsDodged", false));
    }

    [TestMethod]
    public void ResolvePlayerDamage_NegativeDodgeChance_LogsZeroChance()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.0);
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), -0.10M);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Player"), ("RequestedDodgeChance", -0.10M), ("EffectiveDodgeChance", 0.0M), ("DodgeRoll", 0.0M), ("IsDodged", false));
    }

    [TestMethod]
    public void ResolvePlayerDamage_Dodged_LogsAvoidedDamage()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.0);
        var result = _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20M);
        Assert.IsTrue(result.IsDodged);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Player"), ("RequestedDodgeChance", 0.20M), ("EffectiveDodgeChance", 0.20M), ("DodgeRoll", 0.0M), ("IsDodged", true));
        AssertLog(LogLevel.Debug, Dodged, ("TargetType", "Player"), ("IncomingStandardDamage", 20M), ("IncomingElementalDamage", 10M), ("DamageType", DamageType.Martial), ("Element", ElementType.Fire));
    }

    [TestMethod]
    public void ResolvePlayerDamage_Dodged_DoesNotLogDamageCalculations()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.0);
        var result = _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20M);
        Assert.IsTrue(result.IsDodged);
        AssertNoLog(Standard);
        AssertNoLog(PlayerElemental);
        AssertNoLog(Completed);
    }

    [TestMethod]
    public void ResolvePlayerDamage_Hit_LogsStandardDamageCalculation()
    {
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20M);
        AssertLog(LogLevel.Trace, Standard, ("TargetType", "Player"), ("IncomingStandardDamage", 20M), ("DamageType", DamageType.Martial), ("Defense", 5M), ("Resistance", 3M), ("FinalStandardDamage", 15));
    }

    [TestMethod]
    public void ResolvePlayerDamage_Hit_LogsElementalDamageCalculation()
    {
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20M);
        AssertLog(LogLevel.Trace, PlayerElemental, ("IncomingElementalDamage", 10M), ("Element", ElementType.Fire), ("ArmorResilience", 4), ("FinalElementalDamage", 6));
    }

    [TestMethod]
    public void ResolvePlayerDamage_Hit_LogsCompletedResolution()
    {
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20M);
        AssertLog(LogLevel.Debug, Completed, ("TargetType", "Player"), ("IncomingStandardDamage", 20M), ("FinalStandardDamage", 15), ("IncomingElementalDamage", 10M), ("FinalElementalDamage", 6), ("TotalFinalDamage", 21L));
        AssertNoLog(Dodged);
        CollectionAssert.AreEqual(new[] { Incoming, PlayerModifiers, Dodge, Standard, PlayerElemental, Completed }, GetLogs().Select(l => (string)l.Properties["{OriginalFormat}"]!).ToArray());
    }

    [TestMethod]
    public void ResolvePlayerDamage_CombinedDamage_LogsAccurateTotal()
    {
        var result = _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20M);
        Assert.AreEqual(15, result.FinalStandardDamage);
        Assert.AreEqual(6, result.FinalElementalDamage);
        AssertLog(LogLevel.Debug, Completed, ("TargetType", "Player"), ("TotalFinalDamage", (long)result.FinalStandardDamage + result.FinalElementalDamage));
    }

    [TestMethod]
    public void ResolveMonsterDamage_InvalidAttack_DoesNotLogResolution()
    {
        var attack = new AttackDamage(0, DamageType.Martial, 0, null);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _resolver.ResolveMonsterDamage(attack, CreateMonsterModifiers(), 0.20M));
        AssertNoResolution();
    }

    [TestMethod]
    public void ResolveMonsterDamage_InvalidModifiers_DoesNotLogResolution()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _resolver.ResolveMonsterDamage(CreateAttack(), null!, 0.20M));
        AssertNoResolution();
        var invalid = new MonsterDamageModifiers(0, 0, (ElementType)999, null);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _resolver.ResolveMonsterDamage(CreateAttack(), invalid, 0.20M));
        AssertNoResolution();
    }

    [DataTestMethod]
    [DataRow(0.0, true)]
    [DataRow(0.99, false)]
    public void ResolveMonsterDamage_Logging_ConsumesExactlyOneRandomRoll(double roll, bool expectedDodged)
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(roll);
        var result = _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20M);
        Assert.AreEqual(expectedDodged, result.IsDodged);
        _randomMock.Verify(r => r.NextDouble(), Times.Once);
        _randomMock.VerifyNoOtherCalls();
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Monster"), ("DodgeRoll", (decimal)roll), ("IsDodged", expectedDodged));
    }

    [TestMethod]
    public void ResolveMonsterDamage_LargeCombinedDamage_LogsTotalWithoutOverflow()
    {
        var attack = new AttackDamage(int.MaxValue, DamageType.Martial, int.MaxValue, ElementType.Fire);
        var result = _resolver.ResolveMonsterDamage(attack, new MonsterDamageModifiers(0, 0, null, null), 0.0M);
        Assert.AreEqual(int.MaxValue, result.FinalStandardDamage);
        Assert.AreEqual(int.MaxValue, result.FinalElementalDamage);
        AssertLog(LogLevel.Debug, Completed, ("TargetType", "Monster"), ("TotalFinalDamage", 4294967294L));
    }

    [TestMethod]
    public void ResolveMonsterDamage_CalculationFailure_DoesNotLogCompletion()
    {
        var attack = new AttackDamage(20M, DamageType.Martial, decimal.MaxValue, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(0M, 0M, null, ElementType.Fire);
        Assert.ThrowsException<OverflowException>(() => _resolver.ResolveMonsterDamage(attack, modifiers, 0.0M));
        AssertLog(LogLevel.Trace, Incoming, ("TargetType", "Monster"), ("IncomingElementalDamage", decimal.MaxValue));
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Monster"), ("IsDodged", false));
        AssertNoLog(Standard);
        AssertNoLog(MonsterElemental);
        AssertNoLog(Completed);
        AssertNoLog(Dodged);
        CollectionAssert.AreEqual(new[] { Incoming, MonsterModifiers, Dodge }, GetLogs().Select(l => (string)l.Properties["{OriginalFormat}"]!).ToArray());
        _randomMock.Verify(r => r.NextDouble(), Times.Once);
    }

    [TestMethod]
    public void ResolvePlayerDamage_InvalidAttack_DoesNotLogResolution()
    {
        var attack = new AttackDamage(0, DamageType.Martial, 0, null);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _resolver.ResolvePlayerDamage(attack, CreatePlayerModifiers(), 0.20M));
        AssertNoResolution();
    }

    [TestMethod]
    public void ResolvePlayerDamage_InvalidModifiers_DoesNotLogResolution()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _resolver.ResolvePlayerDamage(CreateAttack(), null!, 0.20M));
        AssertNoResolution();
    }

    [DataTestMethod]
    [DataRow(0.0, true)]
    [DataRow(0.99, false)]
    public void ResolvePlayerDamage_Logging_ConsumesExactlyOneRandomRoll(double roll, bool expectedDodged)
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(roll);
        var result = _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20M);
        Assert.AreEqual(expectedDodged, result.IsDodged);
        _randomMock.Verify(r => r.NextDouble(), Times.Once);
        _randomMock.VerifyNoOtherCalls();
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Player"), ("DodgeRoll", (decimal)roll), ("IsDodged", expectedDodged));
    }

    [TestMethod]
    public void ResolvePlayerDamage_LargeCombinedDamage_LogsTotalWithoutOverflow()
    {
        var attack = new AttackDamage(int.MaxValue, DamageType.Martial, int.MaxValue, ElementType.Fire);
        var result = _resolver.ResolvePlayerDamage(attack, new PlayerDamageModifiers(0, 0, 0), 0.0M);
        Assert.AreEqual(int.MaxValue, result.FinalStandardDamage);
        Assert.AreEqual(int.MaxValue, result.FinalElementalDamage);
        AssertLog(LogLevel.Debug, Completed, ("TargetType", "Player"), ("TotalFinalDamage", 4294967294L));
    }

    [TestMethod]
    public void ResolvePlayerDamage_NegativeDefense_DoesNotLogResolution()
    {
        var attack = new AttackDamage(int.MaxValue, DamageType.Martial, 0M, null);
        var modifiers = new PlayerDamageModifiers(-1M, 0M, 0);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _resolver.ResolvePlayerDamage(attack, modifiers, 0M));

        AssertNoResolution();
    }


    // ── Fractional structured log values ──

    [TestMethod]
    public void ResolveMonsterDamage_FractionalAttack_LogsRawDecimalsAndRoundedFinalDamage()
    {
        var attack = new AttackDamage(10.25M, DamageType.Hybrid, 7M, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(2.75M, 6.5M, null, ElementType.Fire);

        var result = _resolver.ResolveMonsterDamage(attack, modifiers, 0.125M);

        Assert.AreEqual(7, result.FinalStandardDamage);
        Assert.AreEqual(11, result.FinalElementalDamage);
        AssertLog(LogLevel.Trace, Incoming, ("TargetType", "Monster"), ("IncomingStandardDamage", 10.25M), ("IncomingElementalDamage", 7M), ("DamageType", DamageType.Hybrid), ("Element", ElementType.Fire));
        AssertLog(LogLevel.Trace, MonsterModifiers, ("Defense", 2.75M), ("Resistance", 6.5M), ("Resilience", null), ("Vulnerability", ElementType.Fire));
        AssertLog(LogLevel.Trace, Dodge, ("RequestedDodgeChance", 0.125M), ("EffectiveDodgeChance", 0.125M), ("DodgeRoll", 0.99M), ("IsDodged", false));
        AssertLog(LogLevel.Trace, Standard, ("IncomingStandardDamage", 10.25M), ("Defense", 2.75M), ("Resistance", 6.5M), ("FinalStandardDamage", 7));
        AssertLog(LogLevel.Trace, MonsterElemental, ("IncomingElementalDamage", 7M), ("FinalElementalDamage", 11));
        AssertLog(LogLevel.Debug, Completed, ("IncomingStandardDamage", 10.25M), ("IncomingElementalDamage", 7M), ("FinalStandardDamage", 7), ("FinalElementalDamage", 11), ("TotalFinalDamage", 18L));
    }

    [TestMethod]
    public void ResolvePlayerDamage_FractionalAttack_LogsRawDecimalsAndRoundedFinalDamage()
    {
        var attack = new AttackDamage(10.25M, DamageType.Martial, 7.5M, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(2.75M, 6.5M, 5);

        var result = _resolver.ResolvePlayerDamage(attack, modifiers, 0.125M);

        Assert.AreEqual(8, result.FinalStandardDamage);
        Assert.AreEqual(3, result.FinalElementalDamage);
        AssertLog(LogLevel.Trace, Incoming, ("TargetType", "Player"), ("IncomingStandardDamage", 10.25M), ("IncomingElementalDamage", 7.5M));
        AssertLog(LogLevel.Trace, PlayerModifiers, ("Defense", 2.75M), ("Resistance", 6.5M), ("ArmorResilience", 5));
        AssertLog(LogLevel.Trace, Standard, ("IncomingStandardDamage", 10.25M), ("Defense", 2.75M), ("FinalStandardDamage", 8));
        AssertLog(LogLevel.Trace, PlayerElemental, ("IncomingElementalDamage", 7.5M), ("ArmorResilience", 5), ("FinalElementalDamage", 3));
        AssertLog(LogLevel.Debug, Completed, ("IncomingStandardDamage", 10.25M), ("IncomingElementalDamage", 7.5M), ("FinalStandardDamage", 8), ("FinalElementalDamage", 3), ("TotalFinalDamage", 11L));
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ResolveDamage_FractionalDodgedAttack_LogsFullAvoidedDamageAndStops(bool monsterTarget)
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.1999);
        var attack = new AttackDamage(10.25M, DamageType.Hybrid, 7.5M, ElementType.Ice);

        var result = monsterTarget
            ? _resolver.ResolveMonsterDamage(attack, CreateMonsterModifiers(), 0.20M)
            : _resolver.ResolvePlayerDamage(attack, CreatePlayerModifiers(), 0.20M);

        Assert.IsTrue(result.IsDodged);
        AssertLog(LogLevel.Trace, Dodge, ("DodgeRoll", 0.1999M), ("RequestedDodgeChance", 0.20M), ("EffectiveDodgeChance", 0.20M), ("IsDodged", true));
        AssertLog(LogLevel.Debug, Dodged, ("TargetType", monsterTarget ? "Monster" : "Player"), ("IncomingStandardDamage", 10.25M), ("IncomingElementalDamage", 7.5M), ("DamageType", DamageType.Hybrid), ("Element", ElementType.Ice));
        CollectionAssert.AreEqual(new[] { Incoming, monsterTarget ? MonsterModifiers : PlayerModifiers, Dodge, Dodged }, GetLogs().Select(l => (string)l.Properties["{OriginalFormat}"]!).ToArray());
        _randomMock.Verify(r => r.NextDouble(), Times.Once);
    }

    [TestMethod]
    public void ResolveMonsterDamage_ResilienceRoundsElementalDamageToZero_LogsCompletedNotDodged()
    {
        var attack = new AttackDamage(0M, DamageType.Magical, 0.75M, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(0M, 0M, ElementType.Fire, null);

        var result = _resolver.ResolveMonsterDamage(attack, modifiers, 0M);

        Assert.IsFalse(result.IsDodged);
        AssertLog(LogLevel.Trace, Standard, ("IncomingStandardDamage", 0M), ("FinalStandardDamage", 0));
        AssertLog(LogLevel.Trace, MonsterElemental, ("IncomingElementalDamage", 0.75M), ("FinalElementalDamage", 0));
        AssertLog(LogLevel.Debug, Completed, ("TotalFinalDamage", 0L));
        AssertNoLog(Dodged);
    }

    [TestMethod]
    public void ResolvePlayerDamage_ArmorResilienceRoundsElementalDamageToZero_LogsCompletedNotDodged()
    {
        var attack = new AttackDamage(0M, DamageType.Magical, 5.49M, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(0M, 0M, 5);

        var result = _resolver.ResolvePlayerDamage(attack, modifiers, 0M);

        Assert.IsFalse(result.IsDodged);
        AssertLog(LogLevel.Trace, Standard, ("IncomingStandardDamage", 0M), ("FinalStandardDamage", 0));
        AssertLog(LogLevel.Trace, PlayerElemental, ("IncomingElementalDamage", 5.49M), ("FinalElementalDamage", 0));
        AssertLog(LogLevel.Debug, Completed, ("TotalFinalDamage", 0L));
        AssertNoLog(Dodged);
    }

    [DataTestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ResolveDamage_ClampedLargeDamage_LogsExactRawValuesAndLongTotal(bool monsterTarget)
    {
        var attack = new AttackDamage(2147483647.5M, DamageType.Martial, 2147483648.5M, ElementType.Fire);

        var result = monsterTarget
            ? _resolver.ResolveMonsterDamage(attack, new MonsterDamageModifiers(0M, 0M, null, null), 0M)
            : _resolver.ResolvePlayerDamage(attack, new PlayerDamageModifiers(0M, 0M, 0), 0M);

        Assert.AreEqual(int.MaxValue, result.FinalStandardDamage);
        Assert.AreEqual(int.MaxValue, result.FinalElementalDamage);
        AssertLog(LogLevel.Trace, Incoming, ("IncomingStandardDamage", 2147483647.5M), ("IncomingElementalDamage", 2147483648.5M));
        AssertLog(LogLevel.Debug, Completed, ("IncomingStandardDamage", 2147483647.5M), ("IncomingElementalDamage", 2147483648.5M), ("FinalStandardDamage", int.MaxValue), ("FinalElementalDamage", int.MaxValue), ("TotalFinalDamage", 4294967294L));
    }

    // ── Logging on failure and validation ──

    [DataTestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(-0.01)]
    [DataRow(1.0)]
    public void ResolveMonsterDamage_InvalidDodgeRoll_LogsOnlyIncomingAndModifiers(double roll)
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(roll);

        Assert.ThrowsException<InvalidOperationException>(() => _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20M));

        CollectionAssert.AreEqual(new[] { Incoming, MonsterModifiers }, GetLogs().Select(l => (string)l.Properties["{OriginalFormat}"]!).ToArray());
        _randomMock.Verify(r => r.NextDouble(), Times.Once);
    }

    [DataTestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(-0.01)]
    [DataRow(1.0)]
    public void ResolvePlayerDamage_InvalidDodgeRoll_LogsOnlyIncomingAndModifiers(double roll)
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(roll);

        Assert.ThrowsException<InvalidOperationException>(() => _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20M));

        CollectionAssert.AreEqual(new[] { Incoming, PlayerModifiers }, GetLogs().Select(l => (string)l.Properties["{OriginalFormat}"]!).ToArray());
        _randomMock.Verify(r => r.NextDouble(), Times.Once);
    }

    [TestMethod]
    public void ResolveMonsterDamage_VulnerabilityAboveIntMaxValue_LogsSuccessfulClampedResolution()
    {
        var attack = new AttackDamage(20M, DamageType.Martial, int.MaxValue, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(0M, 0M, null, ElementType.Fire);

        var result = _resolver.ResolveMonsterDamage(attack, modifiers, 0M);

        Assert.AreEqual(int.MaxValue, result.FinalElementalDamage);
        AssertLog(LogLevel.Trace, MonsterElemental, ("IncomingElementalDamage", (decimal)int.MaxValue), ("FinalElementalDamage", int.MaxValue));
        AssertLog(LogLevel.Debug, Completed, ("FinalStandardDamage", 20), ("FinalElementalDamage", int.MaxValue), ("TotalFinalDamage", 2147483667L));
    }

    [TestMethod]
    public void ResolveDamage_InvalidFractionalModifiers_DoNotLogOrConsumeRandomness()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _resolver.ResolveMonsterDamage(CreateAttack(), new MonsterDamageModifiers(-0.25M, 0M, null, null), 0.20M));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            _resolver.ResolvePlayerDamage(CreateAttack(), new PlayerDamageModifiers(0M, -0.25M, 0), 0.20M));

        AssertNoResolution();
    }
}