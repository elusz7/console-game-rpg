using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Helpers;

[TestClass]
public class DamageResolverTests
{
    // Provides predictable random values for dodge tests.
    private class FixedRandom(double value) : IRandomProvider
    {
        public int CallCount { get; private set; }

        public double NextDouble()
        {
            CallCount++;
            return value;
        }
        
        public int Next()
        {
            return (int)value;
        }

        public int Next(int maxValue)
        {
            return (int)(value * maxValue);
        }

        public int Next(int minValue, int maxValue)
        {
            return minValue + (int)(value * (maxValue - minValue));
        }
    }

    // ── ResolveMonsterDamage: Standard Damage Only ──

    [TestMethod]
    public void ResolveMonsterDamage_Martial_NoDefense_ReturnsFullDamage()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(20, DamageType.Martial, 0, null);
        var modifiers = new MonsterDamageModifiers(0, 0, null, null);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(20, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.IsFalse(result.IsDodged);
        Assert.AreEqual(DamageType.Martial, result.StandardDamageType);
    }

    [TestMethod]
    public void ResolveMonsterDamage_Martial_WithDefense_ReducesDamage()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(20, DamageType.Martial, 0, null);
        var modifiers = new MonsterDamageModifiers(10, 0, null, null);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(10, result.FinalStandardDamage);
        Assert.IsFalse(result.IsDodged);
    }

    [TestMethod]
    public void ResolveMonsterDamage_Magical_WithResistance_ReducesDamage()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(20, DamageType.Magical, 0, null);
        var modifiers = new MonsterDamageModifiers(0, 10, null, null);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(10, result.FinalStandardDamage);
        Assert.IsFalse(result.IsDodged);
    }

    [TestMethod]
    public void ResolveMonsterDamage_Hybrid_WithDefenseAndResistance_ReducesDamage()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(20, DamageType.Hybrid, 0, null);
        var modifiers = new MonsterDamageModifiers(8, 4, null, null);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(16, result.FinalStandardDamage);
        Assert.IsFalse(result.IsDodged);
    }

    // ── ResolveMonsterDamage: Elemental Damage ──

    [DataTestMethod]
    [DataRow(ElementType.Fire, ElementType.Ice, ElementType.Nature)]
    [DataRow(ElementType.Lightning, ElementType.Ice, ElementType.Nature)]
    [DataRow(ElementType.Ice, ElementType.Fire, ElementType.Nature)]
    [DataRow(ElementType.Nature, ElementType.Fire, ElementType.Ice)]
    [DataRow(ElementType.Radiance, ElementType.Fire, ElementType.Ice)]
    [DataRow(ElementType.Abyssal, ElementType.Fire, ElementType.Ice)]
    public void ResolveMonsterDamage_Elemental_Neutral_ReturnsBaseDamage(
        ElementType attackElement,
        ElementType resilience,
        ElementType vulnerability)
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(10, DamageType.Martial, 10, attackElement);
        var modifiers = new MonsterDamageModifiers(
            0, 0, resilience, vulnerability);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(10, result.FinalStandardDamage);
        Assert.AreEqual(10, result.FinalElementalDamage);
        Assert.IsFalse(result.IsDodged);
    }

    [DataTestMethod]
    [DataRow(ElementType.Fire, ElementType.Ice)]
    [DataRow(ElementType.Lightning, ElementType.Fire)]
    [DataRow(ElementType.Ice, ElementType.Nature)]
    [DataRow(ElementType.Nature, ElementType.Fire)]
    [DataRow(ElementType.Radiance, ElementType.Fire)]
    [DataRow(ElementType.Abyssal, ElementType.Fire)]
    public void ResolveMonsterDamage_Elemental_Resilient_AppliesHalfMultiplier(
        ElementType element,
        ElementType vulnerability)
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(10, DamageType.Martial, 10, element);
        var modifiers = new MonsterDamageModifiers(
            0, 0, element, vulnerability);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(5, result.FinalElementalDamage);
    }

    [DataTestMethod]
    [DataRow(ElementType.Fire, ElementType.Ice)]
    [DataRow(ElementType.Lightning, ElementType.Fire)]
    [DataRow(ElementType.Ice, ElementType.Nature)]
    [DataRow(ElementType.Nature, ElementType.Fire)]
    [DataRow(ElementType.Radiance, ElementType.Fire)]
    [DataRow(ElementType.Abyssal, ElementType.Fire)]
    public void ResolveMonsterDamage_Elemental_Vulnerable_AppliesOnePointFiveMultiplier(
        ElementType element,
        ElementType resilience)
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(10, DamageType.Martial, 10, element);
        var modifiers = new MonsterDamageModifiers(
            0, 0, resilience, element);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(15, result.FinalElementalDamage);
    }

    // ── ResolveMonsterDamage: Combined Standard + Elemental ──

    [TestMethod]
    public void ResolveMonsterDamage_Combined_BothDamagesResolved()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(20, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(
            5, 0, ElementType.Ice, ElementType.Fire);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(15, result.FinalStandardDamage);
        Assert.AreEqual(15, result.FinalElementalDamage);
        Assert.IsFalse(result.IsDodged);
    }

    [TestMethod]
    public void ResolveMonsterDamage_Combined_Dodged_BothZero()
    {
        var resolver = new DamageResolver(new FixedRandom(0.0));
        var attack = new AttackDamage(20, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(
            5, 0, ElementType.Ice, ElementType.Fire);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0.33M);

        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.IsTrue(result.IsDodged);
    }

    // ── ResolveMonsterDamage: Dodge ──

    [TestMethod]
    public void ResolveMonsterDamage_Dodged_ZeroStandardAndElementalDamage()
    {
        var resolver = new DamageResolver(new FixedRandom(0.0));
        var attack = new AttackDamage(20, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(0, 0, null, null);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0.33M);

        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.IsTrue(result.IsDodged);
    }

    [TestMethod]
    public void ResolveMonsterDamage_Dodged_IncomingDamagePreserved()
    {
        var resolver = new DamageResolver(new FixedRandom(0.0));
        var attack = new AttackDamage(20.25M, DamageType.Martial, 10.75M, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(0, 0, null, null);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0.33M);

        Assert.AreEqual(20.25M, result.IncomingStandardDamage);
        Assert.AreEqual(10.75M, result.IncomingElementalDamage);
        Assert.AreEqual(ElementType.Fire, result.Element);
        Assert.IsTrue(result.IsDodged);
        Assert.AreEqual(DamageType.Martial, result.StandardDamageType);
        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.IsFalse(result.TargetDied);
        Assert.IsFalse(result.IsCritical);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ResolveMonsterDamage_DodgeChance_Zero_NeverDodges()
    {
        var resolver = new DamageResolver(new FixedRandom(0.0));
        var attack = new AttackDamage(20, DamageType.Martial, 0, null);
        var modifiers = new MonsterDamageModifiers(0, 0, null, null);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(20, result.FinalStandardDamage);
        Assert.IsFalse(result.IsDodged);
    }

    [DataTestMethod]
    [DataRow(0.32, true)]
    [DataRow(0.33, false)]
    [DataRow(0.34, false)]
    [DataRow(0.99, false)]
    public void ResolveMonsterDamage_DodgeChance_ClampedTo33Percent(double roll, bool expectedDodged)
    {
        var resolver = new DamageResolver(new FixedRandom(roll));
        var attack = new AttackDamage(20, DamageType.Martial, 0, null);
        var modifiers = new MonsterDamageModifiers(0, 0, null, null);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 1M);

        Assert.AreEqual(expectedDodged, result.IsDodged);
        Assert.AreEqual(expectedDodged ? 0 : 20, result.FinalStandardDamage);
    }
    
    [DataTestMethod]
    [DataRow(0.32, true)]
    [DataRow(0.33, false)]
    [DataRow(0.34, false)]
    [DataRow(0.99, false)]
    public void ResolvePlayerDamage_DodgeChance_ClampedTo33Percent(double roll, bool expectedDodged)
    {
        var resolver = new DamageResolver(new FixedRandom(roll));
        var attack = new AttackDamage(20, DamageType.Martial, 0, null);
        var modifiers = new PlayerDamageModifiers(0, 0, 0);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 1M);

        Assert.AreEqual(expectedDodged, result.IsDodged);
        Assert.AreEqual(expectedDodged ? 0 : 20, result.FinalStandardDamage);
    }
    
    [TestMethod]
    public void ResolveMonsterDamage_NegativeDodgeChance_ClampedToZero()
    {
        var resolver = new DamageResolver(new FixedRandom(0.0));
        var attack = new AttackDamage(20, DamageType.Martial, 0, null);
        var modifiers = new MonsterDamageModifiers(0, 0, null, null);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, -0.10M);

        Assert.IsFalse(result.IsDodged);
        Assert.AreEqual(20, result.FinalStandardDamage);
    }
    
    [TestMethod]
    public void ResolvePlayerDamage_NegativeDodgeChance_ClampedToZero()
    {
        var resolver = new DamageResolver(new FixedRandom(0.0));
        var attack = new AttackDamage(20, DamageType.Martial, 0, null);
        var modifiers = new PlayerDamageModifiers(0, 0, 0);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, -0.10M);

        Assert.IsFalse(result.IsDodged);
        Assert.AreEqual(20, result.FinalStandardDamage);
    }
    
    [TestMethod]
    public void ResolvePlayerDamage_DodgeChance_Zero_NeverDodges()
    {
        var resolver = new DamageResolver(new FixedRandom(0.0));
        var attack = new AttackDamage(20, DamageType.Martial, 0, null);
        var modifiers = new PlayerDamageModifiers(0, 0, 0);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0);

        Assert.IsFalse(result.IsDodged);
        Assert.AreEqual(20, result.FinalStandardDamage);
    }
    
    [TestMethod]
    public void ResolveMonsterDamage_InvalidAttack_DoesNotConsumeRandomRoll()
    {
        var rng = new FixedRandom(0.99);
        var resolver = new DamageResolver(rng);
        var attack = new AttackDamage(0, DamageType.Martial, 0, null);
        var modifiers = new MonsterDamageModifiers(0, 0, null, null);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => resolver.ResolveMonsterDamage(attack, modifiers, 0));

        Assert.AreEqual(0, rng.CallCount);
    }

    [TestMethod]
    public void ResolvePlayerDamage_InvalidAttack_DoesNotConsumeRandomRoll()
    {
        var rng = new FixedRandom(0.99);
        var resolver = new DamageResolver(rng);
        var attack = new AttackDamage(0, DamageType.Martial, 0, null);
        var modifiers = new PlayerDamageModifiers(0, 0, 0);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => resolver.ResolvePlayerDamage(attack, modifiers, 0));

        Assert.AreEqual(0, rng.CallCount);
    }

    [TestMethod]
    public void ResolveMonsterDamage_Combined_UsesSingleDodgeRoll()
    {
        var rng = new FixedRandom(0.99);
        var resolver = new DamageResolver(rng);
        var attack = new AttackDamage(20, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(
            5, 0, ElementType.Ice, ElementType.Fire);

        resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(1, rng.CallCount);
    }

    // ── ResolveMonsterDamage: Elemental Rounding ──

    [TestMethod]
    public void ResolveMonsterDamage_Elemental_Resilience_RoundsMidpointAwayFromZero()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(10, DamageType.Martial, 7, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(
            0, 0, ElementType.Fire, ElementType.Ice);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(4, result.FinalElementalDamage);
    }

    [TestMethod]
    public void ResolveMonsterDamage_Elemental_Vulnerability_RoundsMidpointAwayFromZero()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(10, DamageType.Martial, 7, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(
            0, 0, ElementType.Ice, ElementType.Fire);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(11, result.FinalElementalDamage);
    }

    // ── ResolveMonsterDamage: Zero Elemental Damage ──

    [TestMethod]
    public void ResolveMonsterDamage_ZeroElemental_SkipsPrimordialCalculation()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(20, DamageType.Martial, 0, null);
        var modifiers = new MonsterDamageModifiers(
            0, 0, ElementType.Fire, ElementType.Ice);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(20, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
    }

    // ── ResolveMonsterDamage: Null Resilience/Vulnerability ──

    [TestMethod]
    public void ResolveMonsterDamage_Elemental_NullResilienceAndVulnerability_Neutral()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(10, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(0, 0, null, null);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(10, result.FinalElementalDamage);
    }

    // ── ResolvePlayerDamage: Standard Damage Only ──

    [TestMethod]
    public void ResolvePlayerDamage_Martial_NoDefense_ReturnsFullDamage()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(20, DamageType.Martial, 0, null);
        var modifiers = new PlayerDamageModifiers(0, 0, 0);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0);

        Assert.AreEqual(20, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.IsFalse(result.IsDodged);
    }

    [TestMethod]
    public void ResolvePlayerDamage_Magical_WithResistance_ReducesDamage()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(20, DamageType.Magical, 0, null);
        var modifiers = new PlayerDamageModifiers(0, 10, 0);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0);

        Assert.AreEqual(10, result.FinalStandardDamage);
        Assert.IsFalse(result.IsDodged);
    }

    // ── ResolvePlayerDamage: Elemental Damage (Armor Rune Mitigation) ──

    [TestMethod]
    public void ResolvePlayerDamage_Elemental_NoMitigation_ReturnsBaseDamage()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(10, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(0, 0, 0);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0);

        Assert.AreEqual(10, result.FinalStandardDamage);
        Assert.AreEqual(10, result.FinalElementalDamage);
    }

    [TestMethod]
    public void ResolvePlayerDamage_Elemental_PartialMitigation_SubtractsArmorResilience()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(10, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(0, 0, 4);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0);

        Assert.AreEqual(6, result.FinalElementalDamage);
    }

    [TestMethod]
    public void ResolvePlayerDamage_Elemental_FullMitigation_ReturnsZero()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(10, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(0, 0, 10);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0);

        Assert.AreEqual(0, result.FinalElementalDamage);
    }

    [TestMethod]
    public void ResolvePlayerDamage_Elemental_ExcessMitigation_ReturnsZero()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(10, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(0, 0, 15);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0);

        Assert.AreEqual(0, result.FinalElementalDamage);
    }

    // ── ResolvePlayerDamage: Combined Standard + Elemental ──

    [TestMethod]
    public void ResolvePlayerDamage_Combined_BothDamagesResolved()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(20, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(5, 0, 3);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0);

        Assert.AreEqual(15, result.FinalStandardDamage);
        Assert.AreEqual(7, result.FinalElementalDamage);
        Assert.IsFalse(result.IsDodged);
    }

    [TestMethod]
    public void ResolvePlayerDamage_Combined_Dodged_BothZero()
    {
        var resolver = new DamageResolver(new FixedRandom(0.0));
        var attack = new AttackDamage(20, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(5, 0, 3);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0.33M);

        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.IsTrue(result.IsDodged);
    }

    // ── ResolvePlayerDamage: Dodge ──

    [TestMethod]
    public void ResolvePlayerDamage_Dodged_ZeroStandardAndElementalDamage()
    {
        var resolver = new DamageResolver(new FixedRandom(0.0));
        var attack = new AttackDamage(20, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(0, 0, 0);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0.33M);

        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.IsTrue(result.IsDodged);
    }

    [TestMethod]
    public void ResolvePlayerDamage_Dodged_IncomingDamagePreserved()
    {
        var resolver = new DamageResolver(new FixedRandom(0.0));
        var attack = new AttackDamage(20.25M, DamageType.Martial, 10.75M, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(0, 0, 0);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0.33M);

        Assert.AreEqual(20.25M, result.IncomingStandardDamage);
        Assert.AreEqual(10.75M, result.IncomingElementalDamage);
        Assert.AreEqual(ElementType.Fire, result.Element);
        Assert.IsTrue(result.IsDodged);
        Assert.AreEqual(DamageType.Martial, result.StandardDamageType);
        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.IsFalse(result.TargetDied);
        Assert.IsFalse(result.IsCritical);
        Assert.IsNull(result.SkillResult);
    }

    [TestMethod]
    public void ResolvePlayerDamage_Combined_UsesSingleDodgeRoll()
    {
        var rng = new FixedRandom(0.99);
        var resolver = new DamageResolver(rng);
        var attack = new AttackDamage(20, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(5, 0, 3);

        resolver.ResolvePlayerDamage(attack, modifiers, 0);

        Assert.AreEqual(1, rng.CallCount);
    }

    // ── ResolvePlayerDamage: Zero Elemental Damage ──

    [TestMethod]
    public void ResolvePlayerDamage_ZeroElemental_SkipsPrimordialCalculation()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(20, DamageType.Martial, 0, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(0, 0, 5);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0);

        Assert.AreEqual(20, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
    }

    // ── ResolveMonsterDamage: Validation ──

    [DataTestMethod]
    [DataRow(0.0)]
    [DataRow(-1.0)]
    [DataRow(-0.25)]
    public void ResolveMonsterDamage_InvalidDamageComponents_Throws(double damage)
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage((decimal)damage, DamageType.Martial, 0M, null);
        var modifiers = new MonsterDamageModifiers(0, 0, null, null);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => resolver.ResolveMonsterDamage(attack, modifiers, 0));
    }

    [TestMethod]
    public void ResolveMonsterDamage_UndefinedDamageType_Throws()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(20, (DamageType)999, 0, null);
        var modifiers = new MonsterDamageModifiers(0, 0, null, null);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => resolver.ResolveMonsterDamage(attack, modifiers, 0));
    }

    // ── ResolvePlayerDamage: Validation ──

    [DataTestMethod]
    [DataRow(0.0)]
    [DataRow(-1.0)]
    [DataRow(-0.25)]
    public void ResolvePlayerDamage_InvalidDamageComponents_Throws(double damage)
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage((decimal)damage, DamageType.Martial, 0M, null);
        var modifiers = new PlayerDamageModifiers(0, 0, 0);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => resolver.ResolvePlayerDamage(attack, modifiers, 0));
    }
    
    [TestMethod]
    public void ResolveMonsterDamage_ElementalOnly_SkipsStandardCalculation()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(0, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(
            0, 0, ElementType.Fire, ElementType.Ice);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0);

        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(5, result.FinalElementalDamage);
        Assert.IsFalse(result.IsDodged);
    }
    
    [TestMethod]
    public void ResolvePlayerDamage_ElementalOnly_SkipsStandardCalculation()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(0, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(0, 0, 4);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0);

        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(6, result.FinalElementalDamage);
        Assert.IsFalse(result.IsDodged);
    }
    
    [TestMethod]
    public void ResolveMonsterDamage_ElementalOnly_Dodged_ReturnsZeroDamage()
    {
        var resolver = new DamageResolver(new FixedRandom(0.0));
        var attack = new AttackDamage(0, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(0, 0, null, null);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0.33M);

        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.IsTrue(result.IsDodged);
    }
    
    [TestMethod]
    public void ResolvePlayerDamage_ElementalOnly_Dodged_ReturnsZeroDamage()
    {
        var resolver = new DamageResolver(new FixedRandom(0.0));
        var attack = new AttackDamage(0, DamageType.Martial, 10, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(0, 0, 0);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0.33M);

        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.IsTrue(result.IsDodged);
    }
    
    [TestMethod]
    public void Constructor_NullRandomProvider_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new DamageResolver(null!));

        Assert.AreEqual("randomProvider", exception.ParamName);
    }

    // ── Decimal damage resolution ──

    [DataTestMethod]
    [DataRow(DamageType.Martial, 8)]
    [DataRow(DamageType.Magical, 4)]
    [DataRow(DamageType.Hybrid, 7)]
    public void ResolveMonsterDamage_FractionalMitigation_RoundsOnlyFinalDamage(DamageType damageType, int expectedStandard)
    {
        var rng = new FixedRandom(0.99);
        var resolver = new DamageResolver(rng);
        var attack = new AttackDamage(10.25M, damageType, 7.25M, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(2.75M, 6.5M, null, ElementType.Fire);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0M);

        Assert.AreEqual(10.25M, result.IncomingStandardDamage);
        Assert.AreEqual(7.25M, result.IncomingElementalDamage);
        Assert.AreEqual(expectedStandard, result.FinalStandardDamage);
        Assert.AreEqual(11, result.FinalElementalDamage);
        Assert.AreEqual(damageType, result.StandardDamageType);
        Assert.AreEqual(ElementType.Fire, result.Element);
        Assert.IsFalse(result.IsDodged);
        Assert.IsFalse(result.TargetDied);
        Assert.IsFalse(result.IsCritical);
        Assert.IsNull(result.SkillResult);
        Assert.AreEqual(1, rng.CallCount);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, 8)]
    [DataRow(DamageType.Magical, 4)]
    [DataRow(DamageType.Hybrid, 7)]
    public void ResolvePlayerDamage_FractionalMitigation_RoundsOnlyFinalDamage(DamageType damageType, int expectedStandard)
    {
        var rng = new FixedRandom(0.99);
        var resolver = new DamageResolver(rng);
        var attack = new AttackDamage(10.25M, damageType, 7.5M, ElementType.Fire);
        var modifiers = new PlayerDamageModifiers(2.75M, 6.5M, 5);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0M);

        Assert.AreEqual(10.25M, result.IncomingStandardDamage);
        Assert.AreEqual(7.5M, result.IncomingElementalDamage);
        Assert.AreEqual(expectedStandard, result.FinalStandardDamage);
        Assert.AreEqual(3, result.FinalElementalDamage);
        Assert.AreEqual(damageType, result.StandardDamageType);
        Assert.AreEqual(ElementType.Fire, result.Element);
        Assert.IsFalse(result.IsDodged);
        Assert.IsFalse(result.TargetDied);
        Assert.IsFalse(result.IsCritical);
        Assert.IsNull(result.SkillResult);
        Assert.AreEqual(1, rng.CallCount);
    }

    [DataTestMethod]
    [DataRow(0.75, 0)]
    [DataRow(1.0, 1)]
    public void ResolveMonsterDamage_ResilientElementalOnly_HandlesFractionalRounding(double damage, int expectedFinal)
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(0M, DamageType.Magical, (decimal)damage, ElementType.Ice);
        var modifiers = new MonsterDamageModifiers(20M, 20M, ElementType.Ice, null);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0M);

        Assert.AreEqual((decimal)damage, result.IncomingElementalDamage);
        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(expectedFinal, result.FinalElementalDamage);
        Assert.IsFalse(result.IsDodged);
    }

    [DataTestMethod]
    [DataRow(5.49, 0)]
    [DataRow(5.5, 1)]
    public void ResolvePlayerDamage_ArmorResilience_FractionalRemainderRoundsAtEnd(double damage, int expectedFinal)
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(0M, DamageType.Magical, (decimal)damage, ElementType.Ice);
        var modifiers = new PlayerDamageModifiers(20M, 20M, 5);

        var result = resolver.ResolvePlayerDamage(attack, modifiers, 0M);

        Assert.AreEqual((decimal)damage, result.IncomingElementalDamage);
        Assert.AreEqual(0, result.FinalStandardDamage);
        Assert.AreEqual(expectedFinal, result.FinalElementalDamage);
        Assert.IsFalse(result.IsDodged);
    }

    [TestMethod]
    public void ResolveCombinedDamage_RoundsComponentsIndependently()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(1.5M, DamageType.Martial, 1.5M, ElementType.Fire);

        var monster = resolver.ResolveMonsterDamage(attack, new MonsterDamageModifiers(0M, 0M, null, null), 0M);
        var player = resolver.ResolvePlayerDamage(attack, new PlayerDamageModifiers(0M, 0M, 0), 0M);

        // Each component rounds to two, rather than rounding their combined value of three.
        Assert.AreEqual(2, monster.FinalStandardDamage);
        Assert.AreEqual(2, monster.FinalElementalDamage);
        Assert.AreEqual(2, player.FinalStandardDamage);
        Assert.AreEqual(2, player.FinalElementalDamage);
    }

    [TestMethod]
    public void ResolveCombinedDamage_PositiveStandardDamageBelowOne_UsesMinimumOne()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(0.25M, DamageType.Hybrid, 0.25M, ElementType.Fire);

        var monster = resolver.ResolveMonsterDamage(attack, new MonsterDamageModifiers(100M, 100M, null, null), 0M);
        var player = resolver.ResolvePlayerDamage(attack, new PlayerDamageModifiers(100M, 100M, 0), 0M);

        Assert.AreEqual(1, monster.FinalStandardDamage);
        Assert.AreEqual(0, monster.FinalElementalDamage);
        Assert.AreEqual(1, player.FinalStandardDamage);
        Assert.AreEqual(0, player.FinalElementalDamage);
    }

    // ── Dodge boundaries and random provider validation ──

    [DataTestMethod]
    [DataRow(0.1999, true)]
    [DataRow(0.2, false)]
    [DataRow(0.2001, false)]
    public void ResolveDamage_FractionalDodgeChance_UsesStrictThreshold(double roll, bool expectedDodge)
    {
        var rng = new FixedRandom(roll);
        var resolver = new DamageResolver(rng);
        var attack = new AttackDamage(10.5M, DamageType.Martial, 5.5M, ElementType.Fire);

        var monster = resolver.ResolveMonsterDamage(attack, new MonsterDamageModifiers(0M, 0M, null, null), 0.20M);
        var player = resolver.ResolvePlayerDamage(attack, new PlayerDamageModifiers(0M, 0M, 0), 0.20M);

        Assert.AreEqual(expectedDodge, monster.IsDodged);
        Assert.AreEqual(expectedDodge, player.IsDodged);
        Assert.AreEqual(expectedDodge ? 0 : 11, monster.FinalStandardDamage);
        Assert.AreEqual(expectedDodge ? 0 : 6, monster.FinalElementalDamage);
        Assert.AreEqual(expectedDodge ? 0 : 11, player.FinalStandardDamage);
        Assert.AreEqual(expectedDodge ? 0 : 6, player.FinalElementalDamage);
        Assert.AreEqual(2, rng.CallCount);
    }

    [DataTestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    [DataRow(-0.01)]
    [DataRow(1.0)]
    public void ResolveMonsterDamage_InvalidDodgeRoll_Throws(double roll)
    {
        var rng = new FixedRandom(roll);
        var resolver = new DamageResolver(rng);

        Assert.ThrowsException<InvalidOperationException>(() =>
            resolver.ResolveMonsterDamage(new AttackDamage(10M, DamageType.Martial, 0M, null),
                new MonsterDamageModifiers(0M, 0M, null, null), 0M));

        Assert.AreEqual(1, rng.CallCount);
    }

    [DataTestMethod]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    [DataRow(-0.01)]
    [DataRow(1.0)]
    public void ResolvePlayerDamage_InvalidDodgeRoll_Throws(double roll)
    {
        var rng = new FixedRandom(roll);
        var resolver = new DamageResolver(rng);

        Assert.ThrowsException<InvalidOperationException>(() =>
            resolver.ResolvePlayerDamage(new AttackDamage(10M, DamageType.Martial, 0M, null),
                new PlayerDamageModifiers(0M, 0M, 0), 0M));

        Assert.AreEqual(1, rng.CallCount);
    }

    // ── Overflow and result limits ──

    [TestMethod]
    public void ResolveDamage_ComponentsExceedIntMaxValue_ClampsEachIndependently()
    {
        var resolver = new DamageResolver(new FixedRandom(0.99));
        var attack = new AttackDamage(2147483647.5M, DamageType.Martial, 2147483648.5M, ElementType.Fire);

        var monster = resolver.ResolveMonsterDamage(attack, new MonsterDamageModifiers(0M, 0M, null, null), 0M);
        var player = resolver.ResolvePlayerDamage(attack, new PlayerDamageModifiers(0M, 0M, 0), 0M);

        Assert.AreEqual(attack.StandardDamage, monster.IncomingStandardDamage);
        Assert.AreEqual(attack.ElementalDamage, monster.IncomingElementalDamage);
        Assert.AreEqual(int.MaxValue, monster.FinalStandardDamage);
        Assert.AreEqual(int.MaxValue, monster.FinalElementalDamage);
        Assert.AreEqual(4294967294L, (long)monster.FinalStandardDamage + monster.FinalElementalDamage);
        Assert.AreEqual(attack.StandardDamage, player.IncomingStandardDamage);
        Assert.AreEqual(attack.ElementalDamage, player.IncomingElementalDamage);
        Assert.AreEqual(int.MaxValue, player.FinalStandardDamage);
        Assert.AreEqual(int.MaxValue, player.FinalElementalDamage);
        Assert.IsFalse(monster.TargetDied);
        Assert.IsFalse(player.TargetDied);
    }

    [TestMethod]
    public void ResolveMonsterDamage_NonDodgedVulnerabilityDecimalOverflow_Throws()
    {
        var rng = new FixedRandom(0.99);
        var resolver = new DamageResolver(rng);
        var attack = new AttackDamage(0M, DamageType.Martial, decimal.MaxValue, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(0M, 0M, null, ElementType.Fire);

        Assert.ThrowsException<OverflowException>(() => resolver.ResolveMonsterDamage(attack, modifiers, 0M));

        Assert.AreEqual(1, rng.CallCount);
    }

    [TestMethod]
    public void ResolveMonsterDamage_DodgedVulnerabilityAttack_SkipsOverflowingDamageCalculation()
    {
        var rng = new FixedRandom(0.0);
        var resolver = new DamageResolver(rng);
        var attack = new AttackDamage(0M, DamageType.Martial, decimal.MaxValue, ElementType.Fire);
        var modifiers = new MonsterDamageModifiers(0M, 0M, null, ElementType.Fire);

        var result = resolver.ResolveMonsterDamage(attack, modifiers, 0.20M);

        Assert.IsTrue(result.IsDodged);
        Assert.AreEqual(decimal.MaxValue, result.IncomingElementalDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.AreEqual(1, rng.CallCount);
    }

    // ── Validation must occur before dodge resolution ──

    [TestMethod]
    public void ResolveMonsterDamage_InvalidModifiers_DoNotConsumeRandomRoll()
    {
        var rng = new FixedRandom(0.0);
        var resolver = new DamageResolver(rng);
        var attack = new AttackDamage(10M, DamageType.Martial, 0M, null);

        var invalidModifiers = new[]
        {
            new MonsterDamageModifiers(-0.25M, 0M, null, null),
            new MonsterDamageModifiers(0M, -0.25M, null, null),
            new MonsterDamageModifiers(0M, 0M, (ElementType)999, null),
            new MonsterDamageModifiers(0M, 0M, null, (ElementType)999)
        };

        foreach (var modifiers in invalidModifiers)
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => resolver.ResolveMonsterDamage(attack, modifiers, 0.20M));
        }

        Assert.AreEqual(0, rng.CallCount);
    }

    [TestMethod]
    public void ResolvePlayerDamage_InvalidModifiers_DoNotConsumeRandomRoll()
    {
        var rng = new FixedRandom(0.0);
        var resolver = new DamageResolver(rng);
        var attack = new AttackDamage(10M, DamageType.Martial, 0M, null);

        var invalidModifiers = new[]
        {
            new PlayerDamageModifiers(-0.25M, 0M, 0),
            new PlayerDamageModifiers(0M, -0.25M, 0),
            new PlayerDamageModifiers(0M, 0M, -1)
        };

        foreach (var modifiers in invalidModifiers)
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() => resolver.ResolvePlayerDamage(attack, modifiers, 0.20M));
        }

        Assert.AreEqual(0, rng.CallCount);
    }

    [TestMethod]
    public void ResolveDamage_NullAttackOrModifiers_DoesNotConsumeRandomRoll()
    {
        var rng = new FixedRandom(0.0);
        var resolver = new DamageResolver(rng);
        var attack = new AttackDamage(10M, DamageType.Martial, 0M, null);

        Assert.ThrowsException<ArgumentNullException>(() => resolver.ResolveMonsterDamage(null!, new MonsterDamageModifiers(0M, 0M, null, null), 0.20M));
        Assert.ThrowsException<ArgumentNullException>(() => resolver.ResolvePlayerDamage(null!, new PlayerDamageModifiers(0M, 0M, 0), 0.20M));
        Assert.ThrowsException<ArgumentNullException>(() => resolver.ResolveMonsterDamage(attack, null!, 0.20M));
        Assert.ThrowsException<ArgumentNullException>(() => resolver.ResolvePlayerDamage(attack, null!, 0.20M));

        Assert.AreEqual(0, rng.CallCount);
    }

    [TestMethod]
    public void ResolveDamage_InvalidElementalAttack_DoesNotConsumeRandomRoll()
    {
        var rng = new FixedRandom(0.0);
        var resolver = new DamageResolver(rng);

        var invalidAttacks = new[]
        {
            new AttackDamage(10M, DamageType.Martial, -0.25M, ElementType.Fire),
            new AttackDamage(10M, DamageType.Martial, 0.25M, null),
            new AttackDamage(10M, DamageType.Martial, 0.25M, (ElementType)999)
        };

        foreach (var attack in invalidAttacks)
        {
            Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
                resolver.ResolveMonsterDamage(attack, new MonsterDamageModifiers(0M, 0M, null, null), 0.20M));
            Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
                resolver.ResolvePlayerDamage(attack, new PlayerDamageModifiers(0M, 0M, 0), 0.20M));
        }

        Assert.AreEqual(0, rng.CallCount);
    }

    [TestMethod]
    public void Constructor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = Assert.ThrowsException<ArgumentNullException>(() => new DamageResolver(new FixedRandom(0.99), null!));

        Assert.AreEqual("logger", exception.ParamName);
    }
}