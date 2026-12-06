using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using Microsoft.Extensions.Logging;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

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
    private const string Standard = "Standard damage calculated for {TargetType}. Incoming damage: {IncomingStandardDamage}, Damage type: {DamageType}, Defense: {Defense}, Resistance: {Resistance}, Final damage: {FinalStandardDamage}";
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
            Assert.AreEqual(value, matches[0].Properties[key], $"Incorrect structured property: {key}");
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
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20);
        AssertLog(LogLevel.Trace, Incoming, ("TargetType", "Monster"), ("IncomingStandardDamage", 20), ("DamageType", DamageType.Martial), ("IncomingElementalDamage", 10), ("Element", ElementType.Fire));
    }

    [TestMethod]
    public void ResolveMonsterDamage_ValidModifiers_LogsDefensiveModifiers()
    {
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20);
        AssertLog(LogLevel.Trace, MonsterModifiers, ("Defense", 5), ("Resistance", 3), ("Resilience", ElementType.Ice), ("Vulnerability", ElementType.Fire));
    }

    [TestMethod]
    public void ResolveMonsterDamage_ValidAttack_LogsDodgeRoll()
    {
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Monster"), ("RequestedDodgeChance", 0.20), ("EffectiveDodgeChance", 0.20), ("DodgeRoll", 0.99), ("IsDodged", false));
    }

    [TestMethod]
    public void ResolveMonsterDamage_DodgeChanceAboveMaximum_LogsCappedChance()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.34);
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 1.0);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Monster"), ("RequestedDodgeChance", 1.0), ("EffectiveDodgeChance", 0.33), ("DodgeRoll", 0.34), ("IsDodged", false));
    }

    [TestMethod]
    public void ResolveMonsterDamage_NegativeDodgeChance_LogsZeroChance()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.0);
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), -0.10);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Monster"), ("RequestedDodgeChance", -0.10), ("EffectiveDodgeChance", 0.0), ("DodgeRoll", 0.0), ("IsDodged", false));
    }

    [TestMethod]
    public void ResolveMonsterDamage_Dodged_LogsAvoidedDamage()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.0);
        var result = _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20);
        Assert.IsTrue(result.IsDodged);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Monster"), ("RequestedDodgeChance", 0.20), ("EffectiveDodgeChance", 0.20), ("DodgeRoll", 0.0), ("IsDodged", true));
        AssertLog(LogLevel.Debug, Dodged, ("TargetType", "Monster"), ("IncomingStandardDamage", 20), ("IncomingElementalDamage", 10), ("DamageType", DamageType.Martial), ("Element", ElementType.Fire));
    }

    [TestMethod]
    public void ResolveMonsterDamage_Dodged_DoesNotLogDamageCalculations()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.0);
        var result = _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20);
        Assert.IsTrue(result.IsDodged);
        AssertNoLog(Standard);
        AssertNoLog(MonsterElemental);
        AssertNoLog(Completed);
    }

    [TestMethod]
    public void ResolveMonsterDamage_Hit_LogsStandardDamageCalculation()
    {
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20);
        AssertLog(LogLevel.Trace, Standard, ("TargetType", "Monster"), ("IncomingStandardDamage", 20), ("DamageType", DamageType.Martial), ("Defense", 5), ("Resistance", 3), ("FinalStandardDamage", 15));
    }

    [TestMethod]
    public void ResolveMonsterDamage_Hit_LogsElementalDamageCalculation()
    {
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20);
        AssertLog(LogLevel.Trace, MonsterElemental, ("IncomingElementalDamage", 10), ("Element", ElementType.Fire), ("Resilience", ElementType.Ice), ("Vulnerability", ElementType.Fire), ("FinalElementalDamage", 15));
    }

    [TestMethod]
    public void ResolveMonsterDamage_Hit_LogsCompletedResolution()
    {
        _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20);
        AssertLog(LogLevel.Debug, Completed, ("TargetType", "Monster"), ("IncomingStandardDamage", 20), ("FinalStandardDamage", 15), ("IncomingElementalDamage", 10), ("FinalElementalDamage", 15), ("TotalFinalDamage", 30L));
        AssertNoLog(Dodged);
        CollectionAssert.AreEqual(new[] { Incoming, MonsterModifiers, Dodge, Standard, MonsterElemental, Completed }, GetLogs().Select(l => (string)l.Properties["{OriginalFormat}"]!).ToArray());
    }

    [TestMethod]
    public void ResolveMonsterDamage_CombinedDamage_LogsAccurateTotal()
    {
        var result = _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20);
        Assert.AreEqual(15, result.FinalStandardDamage);
        Assert.AreEqual(15, result.FinalElementalDamage);
        AssertLog(LogLevel.Debug, Completed, ("TargetType", "Monster"), ("TotalFinalDamage", (long)result.FinalStandardDamage + result.FinalElementalDamage));
    }

    [TestMethod]
    public void ResolvePlayerDamage_ValidAttack_LogsIncomingDamage()
    {
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20);
        AssertLog(LogLevel.Trace, Incoming, ("TargetType", "Player"), ("IncomingStandardDamage", 20), ("DamageType", DamageType.Martial), ("IncomingElementalDamage", 10), ("Element", ElementType.Fire));
    }

    [TestMethod]
    public void ResolvePlayerDamage_ValidModifiers_LogsDefensiveModifiers()
    {
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20);
        AssertLog(LogLevel.Trace, PlayerModifiers, ("Defense", 5), ("Resistance", 3), ("ArmorResilience", 4));
    }

    [TestMethod]
    public void ResolvePlayerDamage_ValidAttack_LogsDodgeRoll()
    {
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Player"), ("RequestedDodgeChance", 0.20), ("EffectiveDodgeChance", 0.20), ("DodgeRoll", 0.99), ("IsDodged", false));
    }

    [TestMethod]
    public void ResolvePlayerDamage_DodgeChanceAboveMaximum_LogsCappedChance()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.34);
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 1.0);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Player"), ("RequestedDodgeChance", 1.0), ("EffectiveDodgeChance", 0.33), ("DodgeRoll", 0.34), ("IsDodged", false));
    }

    [TestMethod]
    public void ResolvePlayerDamage_NegativeDodgeChance_LogsZeroChance()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.0);
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), -0.10);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Player"), ("RequestedDodgeChance", -0.10), ("EffectiveDodgeChance", 0.0), ("DodgeRoll", 0.0), ("IsDodged", false));
    }

    [TestMethod]
    public void ResolvePlayerDamage_Dodged_LogsAvoidedDamage()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.0);
        var result = _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20);
        Assert.IsTrue(result.IsDodged);
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Player"), ("RequestedDodgeChance", 0.20), ("EffectiveDodgeChance", 0.20), ("DodgeRoll", 0.0), ("IsDodged", true));
        AssertLog(LogLevel.Debug, Dodged, ("TargetType", "Player"), ("IncomingStandardDamage", 20), ("IncomingElementalDamage", 10), ("DamageType", DamageType.Martial), ("Element", ElementType.Fire));
    }

    [TestMethod]
    public void ResolvePlayerDamage_Dodged_DoesNotLogDamageCalculations()
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(0.0);
        var result = _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20);
        Assert.IsTrue(result.IsDodged);
        AssertNoLog(Standard);
        AssertNoLog(PlayerElemental);
        AssertNoLog(Completed);
    }

    [TestMethod]
    public void ResolvePlayerDamage_Hit_LogsStandardDamageCalculation()
    {
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20);
        AssertLog(LogLevel.Trace, Standard, ("TargetType", "Player"), ("IncomingStandardDamage", 20), ("DamageType", DamageType.Martial), ("Defense", 5), ("Resistance", 3), ("FinalStandardDamage", 15));
    }

    [TestMethod]
    public void ResolvePlayerDamage_Hit_LogsElementalDamageCalculation()
    {
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20);
        AssertLog(LogLevel.Trace, PlayerElemental, ("IncomingElementalDamage", 10), ("Element", ElementType.Fire), ("ArmorResilience", 4), ("FinalElementalDamage", 6));
    }

    [TestMethod]
    public void ResolvePlayerDamage_Hit_LogsCompletedResolution()
    {
        _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20);
        AssertLog(LogLevel.Debug, Completed, ("TargetType", "Player"), ("IncomingStandardDamage", 20), ("FinalStandardDamage", 15), ("IncomingElementalDamage", 10), ("FinalElementalDamage", 6), ("TotalFinalDamage", 21L));
        AssertNoLog(Dodged);
        CollectionAssert.AreEqual(new[] { Incoming, PlayerModifiers, Dodge, Standard, PlayerElemental, Completed }, GetLogs().Select(l => (string)l.Properties["{OriginalFormat}"]!).ToArray());
    }

    [TestMethod]
    public void ResolvePlayerDamage_CombinedDamage_LogsAccurateTotal()
    {
        var result = _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20);
        Assert.AreEqual(15, result.FinalStandardDamage);
        Assert.AreEqual(6, result.FinalElementalDamage);
        AssertLog(LogLevel.Debug, Completed, ("TargetType", "Player"), ("TotalFinalDamage", (long)result.FinalStandardDamage + result.FinalElementalDamage));
    }

    [TestMethod]
    public void ResolveMonsterDamage_InvalidAttack_DoesNotLogResolution()
    {
        var attack = new AttackDamage(0, DamageType.Martial, 0, null);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _resolver.ResolveMonsterDamage(attack, CreateMonsterModifiers(), 0.20));
        AssertNoResolution();
    }

    [TestMethod]
    public void ResolveMonsterDamage_InvalidModifiers_DoesNotLogResolution()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _resolver.ResolveMonsterDamage(CreateAttack(), null!, 0.20));
        AssertNoResolution();
        var invalid = new MonsterDamageModifiers(0, 0, (ElementType)999, null);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _resolver.ResolveMonsterDamage(CreateAttack(), invalid, 0.20));
        AssertNoResolution();
    }

    [DataTestMethod]
    [DataRow(0.0, true)]
    [DataRow(0.99, false)]
    public void ResolveMonsterDamage_Logging_ConsumesExactlyOneRandomRoll(double roll, bool expectedDodged)
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(roll);
        var result = _resolver.ResolveMonsterDamage(CreateAttack(), CreateMonsterModifiers(), 0.20);
        Assert.AreEqual(expectedDodged, result.IsDodged);
        _randomMock.Verify(r => r.NextDouble(), Times.Once);
        _randomMock.VerifyNoOtherCalls();
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Monster"), ("DodgeRoll", roll), ("IsDodged", expectedDodged));
    }

    [TestMethod]
    public void ResolveMonsterDamage_LargeCombinedDamage_LogsTotalWithoutOverflow()
    {
        var attack = new AttackDamage(int.MaxValue, DamageType.Martial, int.MaxValue, ElementType.Fire);
        var result = _resolver.ResolveMonsterDamage(attack, new MonsterDamageModifiers(0, 0, null, null), 0.0);
        Assert.AreEqual(int.MaxValue, result.FinalStandardDamage);
        Assert.AreEqual(int.MaxValue, result.FinalElementalDamage);
        AssertLog(LogLevel.Debug, Completed, ("TargetType", "Monster"), ("TotalFinalDamage", 4294967294L));
    }

    [TestMethod]
    public void ResolveMonsterDamage_CalculationFailure_DoesNotLogCompletion()
    {
        var attack = new AttackDamage(20, DamageType.Martial, int.MaxValue, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(0, 0, null, ElementType.Fire);
        Assert.ThrowsException<OverflowException>(() => _resolver.ResolveMonsterDamage(attack, modifiers, 0.0));
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Monster"), ("IsDodged", false));
        AssertNoLog(Completed);
        AssertNoLog(Dodged);
        _randomMock.Verify(r => r.NextDouble(), Times.Once);
    }

    [TestMethod]
    public void ResolvePlayerDamage_InvalidAttack_DoesNotLogResolution()
    {
        var attack = new AttackDamage(0, DamageType.Martial, 0, null);
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => _resolver.ResolvePlayerDamage(attack, CreatePlayerModifiers(), 0.20));
        AssertNoResolution();
    }

    [TestMethod]
    public void ResolvePlayerDamage_InvalidModifiers_DoesNotLogResolution()
    {
        Assert.ThrowsException<ArgumentNullException>(() => _resolver.ResolvePlayerDamage(CreateAttack(), null!, 0.20));
        AssertNoResolution();
    }

    [DataTestMethod]
    [DataRow(0.0, true)]
    [DataRow(0.99, false)]
    public void ResolvePlayerDamage_Logging_ConsumesExactlyOneRandomRoll(double roll, bool expectedDodged)
    {
        _randomMock.Setup(r => r.NextDouble()).Returns(roll);
        var result = _resolver.ResolvePlayerDamage(CreateAttack(), CreatePlayerModifiers(), 0.20);
        Assert.AreEqual(expectedDodged, result.IsDodged);
        _randomMock.Verify(r => r.NextDouble(), Times.Once);
        _randomMock.VerifyNoOtherCalls();
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Player"), ("DodgeRoll", roll), ("IsDodged", expectedDodged));
    }

    [TestMethod]
    public void ResolvePlayerDamage_LargeCombinedDamage_LogsTotalWithoutOverflow()
    {
        var attack = new AttackDamage(int.MaxValue, DamageType.Martial, int.MaxValue, ElementType.Fire);
        var result = _resolver.ResolvePlayerDamage(attack, new PlayerDamageModifiers(0, 0, 0), 0.0);
        Assert.AreEqual(int.MaxValue, result.FinalStandardDamage);
        Assert.AreEqual(int.MaxValue, result.FinalElementalDamage);
        AssertLog(LogLevel.Debug, Completed, ("TargetType", "Player"), ("TotalFinalDamage", 4294967294L));
    }

    [TestMethod]
    public void ResolvePlayerDamage_CalculationFailure_DoesNotLogCompletion()
    {
        var attack = new AttackDamage(int.MaxValue, DamageType.Martial, 0, null);
        var modifiers = new PlayerDamageModifiers(-1, 0, 0);
        Assert.ThrowsException<OverflowException>(() => _resolver.ResolvePlayerDamage(attack, modifiers, 0.0));
        AssertLog(LogLevel.Trace, Dodge, ("TargetType", "Player"), ("IsDodged", false));
        AssertNoLog(Completed);
        AssertNoLog(Dodged);
        _randomMock.Verify(r => r.NextDouble(), Times.Once);
    }

}