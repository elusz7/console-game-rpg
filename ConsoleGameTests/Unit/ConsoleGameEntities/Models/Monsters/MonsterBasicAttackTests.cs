using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGameTests.TestHelpers.StrategyHelper;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Monsters;

[TestClass]
public class MonsterBasicAttackTests
{
    private class TestMonster(
        bool statusEffectSucceeds,
        ElementType element = ElementType.Fire,
        int elementalPower = 12)
        : DummyMonster(element, elementalPower)
    {
        public int StatusEffectAttempts { get; private set; }

        protected override bool ApplyStatusEffect()
        {
            StatusEffectAttempts++;
            return statusEffectSucceeds;
        }
    }
    
    // ── Standard damage only ──

    [TestMethod]
    public void MakeBasicAttack_StandardDamageOnly()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster();

        monster.MakeBasicAttack(player);

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.IsNull(player.ElementDealt);
    }

    // ── Elemental damage only ──

    [TestMethod]
    public void MakeBasicAttack_ElementalDamageOnly()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster(attackElement: ElementType.Fire, elementalPower: 5)
        {
            AttackPower = 0
        };

        monster.MakeBasicAttack(player);

        Assert.AreEqual(0M, player.DamageTaken);
        Assert.AreEqual(5M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Fire, player.ElementDealt);
    }

    // ── Combined damage ──

    [TestMethod]
    public void MakeBasicAttack_CombinedDamage()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster(attackElement: ElementType.Fire, elementalPower: 5);

        monster.MakeBasicAttack(player);

        Assert.AreEqual(50M, player.DamageTaken);
        Assert.AreEqual(5M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Fire, player.ElementDealt);
    }

    // ── Multiplier affects standard damage only ──

    [TestMethod]
    public void MakeBasicAttack_MultiplierAffectsStandardDamageOnly()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster(attackElement: ElementType.Fire, elementalPower: 5);

        monster.MakeBasicAttack(player, multiplier: 1.5M);

        var expectedStandard = 75M;
        Assert.AreEqual(expectedStandard, player.DamageTaken);
        Assert.AreEqual(5M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Fire, player.ElementDealt);
    }

    // ── Corrupted reduces both components ──

    [TestMethod]
    public void MakeBasicAttack_CorruptedReducesBothComponents()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster(attackElement: ElementType.Fire, elementalPower: 5);

        var corruptedEffect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 10,
            duration: 3);

        monster.ActiveEffectManager.Register(corruptedEffect);

        monster.MakeBasicAttack(player);

        Assert.AreEqual(50M - 10M, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.IsNull(player.ElementDealt);
    }

    // ── Corrupted reduces either component to zero ──

    [TestMethod]
    public void MakeBasicAttack_CorruptedReducesStandardToZero_ElementalSurvives()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster(attackElement: ElementType.Fire, elementalPower: 60)
        {
            AttackPower = 50
        };

        var corruptedEffect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 50,
            duration: 3);

        monster.ActiveEffectManager.Register(corruptedEffect);

        monster.MakeBasicAttack(player);

        Assert.AreEqual(0M, player.DamageTaken);
        Assert.AreEqual(10M, player.ElementalDamageTaken);
        Assert.AreEqual(ElementType.Fire, player.ElementDealt);
    }

    [TestMethod]
    public void MakeBasicAttack_CorruptedReducesElementalToZero_StandardSurvives()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster(attackElement: ElementType.Fire, elementalPower: 5);

        var corruptedEffect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 5,
            duration: 3);

        monster.ActiveEffectManager.Register(corruptedEffect);

        monster.MakeBasicAttack(player);

        Assert.AreEqual(50M - 5M, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.IsNull(player.ElementDealt);
    }

    // ── Corrupted reduces both to zero and throws ──

    [TestMethod]
    public void MakeBasicAttack_CorruptedReducesBothToZero_ThrowsAttackException()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster();

        var corruptedEffect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 50,
            duration: 3);

        monster.ActiveEffectManager.Register(corruptedEffect);

        Assert.ThrowsException<AttackException>(() => monster.MakeBasicAttack(player));
    }

    // ── Damage components never become negative ──

    [TestMethod]
    public void MakeBasicAttack_DamageComponentsNeverBecomeNegative()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster(attackElement: ElementType.Fire, elementalPower: 3)
        {
            AttackPower = 10
        };

        var corruptedEffect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 100,
            duration: 3);

        monster.ActiveEffectManager.Register(corruptedEffect);

        Assert.ThrowsException<AttackException>(() => monster.MakeBasicAttack(player));

        Assert.AreEqual(0M, player.DamageTaken);
        Assert.AreEqual(0M, player.ElementalDamageTaken);
    }

    // ── Element is null when elemental damage is zero ──

    [TestMethod]
    public void MakeBasicAttack_ElementIsNullWhenElementalDamageIsZero()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster(attackElement: ElementType.Fire, elementalPower: 5);

        var corruptedEffect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 5,
            duration: 3);

        monster.ActiveEffectManager.Register(corruptedEffect);

        monster.MakeBasicAttack(player);

        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.IsNull(player.ElementDealt);
    }

    [TestMethod]
    public void MakeBasicAttack_ElementIsNullWithoutElementalProperties()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster();

        monster.MakeBasicAttack(player);

        Assert.AreEqual(0M, player.ElementalDamageTaken);
        Assert.IsNull(player.ElementDealt);
    }

    // ── Correct action messages for each component ──

    [TestMethod]
    public void MakeBasicAttack_ActionMessages_ForStandardDamageOnly()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster();

        monster.MakeBasicAttack(player);

        var actionValues = monster.ActionItems.Values.ToList();
        Assert.IsTrue(actionValues.Any(a => a.Contains("50") && a.Contains(monster.DamageType.ToString())));
        Assert.IsFalse(actionValues.Any(a => a.Contains("Fire")));
    }

    [TestMethod]
    public void MakeBasicAttack_ActionMessages_ForBothComponents()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster(attackElement: ElementType.Fire, elementalPower: 5);

        monster.MakeBasicAttack(player);

        var actionValues = monster.ActionItems.Values.ToList();
        Assert.IsTrue(actionValues.Any(a => a.Contains("50") && a.Contains(monster.DamageType.ToString())));
        Assert.IsTrue(actionValues.Any(a => a.Contains("5") && a.Contains("Fire")));
    }

    [TestMethod]
    public void MakeBasicAttack_ActionMessages_NoElementalMessage_WhenElementalDamageIsZero()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster(attackElement: ElementType.Fire, elementalPower: 5);

        var corruptedEffect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            power: 5,
            duration: 3);

        monster.ActiveEffectManager.Register(corruptedEffect);

        monster.MakeBasicAttack(player);

        var actionValues = monster.ActionItems.Values.ToList();
        Assert.IsTrue(actionValues.Any(a => a.Contains("45") && a.Contains(monster.DamageType.ToString())));
        Assert.IsFalse(actionValues.Any(a => a.Contains("Fire")));
    }

    // ── Midpoint rounding behavior ──

    [TestMethod]
    public void MakeBasicAttack_MidpointRoundingBehavior()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster
        {
            AttackPower = 33
        };

        var result = monster.MakeBasicAttack(player, multiplier: 1.5M);

        Assert.AreEqual(49.5M, player.DamageTaken);
        Assert.AreEqual(49.5M, result.IncomingStandardDamage);
        Assert.AreEqual(50L, player.FinalStandardDamageTaken);
        Assert.AreEqual(50, result.FinalStandardDamage);
        Assert.AreEqual(50, player.CurrentHealth);
    }
    
    // ── Status Effect Probability

    [DataTestMethod]
    [DataRow(ThreatLevel.Low, 0.0)]
    [DataRow(ThreatLevel.Medium, 5.0)]
    [DataRow(ThreatLevel.High, 10.0)]
    [DataRow(ThreatLevel.Elite, 20.0)]
    [DataRow(ThreatLevel.Boss, 30.0)]
    public void ApplyElementalStatusEffect_ThreatLevel_UsesExpectedProbability(
        ThreatLevel threatLevel,
        double expectedChance)
    {
        var monster = new DummyMonster
        {
            ThreatLevel = threatLevel
        };

        var threshold = expectedChance / 100.0;

        if (expectedChance > 0)
        {
            Assert.IsTrue(
                monster.ApplyElementalStatusEffect(threshold - 0.001),
                $"{threatLevel} should succeed immediately below its threshold.");
        }

        Assert.IsFalse(
            monster.ApplyElementalStatusEffect(threshold),
            $"{threatLevel} should fail at its probability threshold.");
    }
    
    [TestMethod]
    public void ApplyElementalStatusEffect_InvalidRoll_ThrowsArgumentOutOfRangeException()
    {
        var monster = new DummyMonster
        {
            ThreatLevel = ThreatLevel.Medium
        };

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => monster.ApplyElementalStatusEffect(-0.01));

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => monster.ApplyElementalStatusEffect(1.0));
    }

    [TestMethod]
    public void ApplyElementalStatusEffect_InvalidThreatLevel_ThrowsAttackException()
    {
        var monster = new DummyMonster
        {
            ThreatLevel = (ThreatLevel)999
        };

        Assert.ThrowsException<AttackException>(
            () => monster.ApplyElementalStatusEffect(0.0));
    }
    
    // ── StatusEffectHits
    [TestMethod]
    public void MakeBasicAttack_ElementalHit_StatusEffectUsesExpectedPower()
    {
        var testCases = new[]
        {
            (ThreatLevel.Medium, 3),
            (ThreatLevel.High, 4),
            (ThreatLevel.Elite, 5),
            (ThreatLevel.Boss, 7)
        };

        foreach (var (threatLevel, expectedPower) in testCases)
        {
            var player = new DummyPlayer();
            var monster = new TestMonster(true)
            {
                ThreatLevel = threatLevel
            };

            monster.MakeBasicAttack(player);

            var statusEffect = player.ActiveEffectManager
                .GetByType(ActiveEffectType.ElementalStatus)
                .Single();

            Assert.AreEqual((decimal)expectedPower, statusEffect.Power,
                $"{threatLevel} should produce status power {expectedPower}.");
        }
    }
    
    [TestMethod]
    public void MakeBasicAttack_ElementalHit_StatusEffectUsesExpectedDuration()
    {
        var testCases = new[]
        {
            (ThreatLevel.Medium, 2),
            (ThreatLevel.High, 3),
            (ThreatLevel.Elite, 4),
            (ThreatLevel.Boss, 6)
        };

        foreach (var (threatLevel, expectedDuration) in testCases)
        {
            var player = new DummyPlayer();
            var monster = new TestMonster(true)
            {
                ThreatLevel = threatLevel
            };

            monster.MakeBasicAttack(player);

            var statusEffect = player.ActiveEffectManager
                .GetByType(ActiveEffectType.ElementalStatus)
                .Single();

            Assert.AreEqual(expectedDuration, statusEffect.Duration,
                $"{threatLevel} should produce duration {expectedDuration}.");
        }
    }
    
    [TestMethod]
    public void MakeBasicAttack_ElementalHit_StatusEffectUsesAttackElement()
    {
        var testCases = new[]
        {
            (ElementType.Fire, ElementalStatusEffectType.Charred),
            (ElementType.Lightning, ElementalStatusEffectType.Shocked),
            (ElementType.Ice, ElementalStatusEffectType.Frozen),
            (ElementType.Nature, ElementalStatusEffectType.Snared),
            (ElementType.Radiance, ElementalStatusEffectType.Blinded),
            (ElementType.Abyssal, ElementalStatusEffectType.Corrupted)
        };

        foreach (var (element, expectedStatus) in testCases)
        {
            var player = new DummyPlayer();
            var monster = new TestMonster(true, element)
            {
                ThreatLevel = ThreatLevel.Medium
            };

            monster.MakeBasicAttack(player);

            var statusEffect = player.ActiveEffectManager
                .GetByType(ActiveEffectType.ElementalStatus)
                .Single();

            var identityKey = (ElementalStatusEffectKey)statusEffect.EffectIdentityKey;

            Assert.AreEqual(expectedStatus, identityKey.StatusType,
                $"{element} should inflict {expectedStatus}.");
        }
    }
    
    [TestMethod]
    public void MakeBasicAttack_ElementalHit_StatusChanceSucceeds_RegistersStatusEffect()
    {
        var player = new DummyPlayer();
        var monster = new TestMonster(true)
        {
            ThreatLevel = ThreatLevel.Medium
        };

        monster.MakeBasicAttack(player);

        Assert.AreEqual(1, monster.StatusEffectAttempts);
        Assert.AreEqual(1, player.ActiveEffectManager.GetByType(ActiveEffectType.ElementalStatus).Count);

        Assert.AreEqual(1, player.ActiveEffectManager.GetByType(ActiveEffectType.ElementalDamageOverTime).Count);
    }
    [TestMethod]
    public void MakeBasicAttack_ElementalHit_StatusChanceFails_StillRegistersDamageOverTime()
    {
        var player = new DummyPlayer();
        var monster = new TestMonster(false)
        {
            ThreatLevel = ThreatLevel.Boss
        };

        monster.MakeBasicAttack(player);

        Assert.AreEqual(1, monster.StatusEffectAttempts);
        Assert.AreEqual(0, player.ActiveEffectManager.GetByType(ActiveEffectType.ElementalStatus).Count);

        Assert.AreEqual(1, player.ActiveEffectManager.GetByType(ActiveEffectType.ElementalDamageOverTime).Count);
    }
    
    [TestMethod]
    public void MakeBasicAttack_ElementalHit_StatusEffectSetsSourceCaster()
    {
        var player = new DummyPlayer();
        var monster = new TestMonster(true)
        {
            ThreatLevel = ThreatLevel.Medium
        };

        monster.MakeBasicAttack(player);

        var statusEffect = player.ActiveEffectManager
            .GetByType(ActiveEffectType.ElementalStatus)
            .Single();

        Assert.AreSame(monster, statusEffect.SourceCaster);
    }
    
    private class FixedResultPlayer(AttackResolutionResult result) : DummyPlayer
    {
        public override AttackResolutionResult TakeDamage(AttackDamage attack)
        {
            return result;
        }
    }
    
    [TestMethod]
    public void MakeBasicAttack_DodgedElementalAttack_DoesNotRegisterEffects()
    {
        var result = new AttackResolutionResult(
            50M, 0, DamageType.Martial,
            12M, 0, ElementType.Fire,
            true, false);

        var player = new FixedResultPlayer(result);
        var monster = new TestMonster(true) { ThreatLevel = ThreatLevel.Medium };

        var actual = monster.MakeBasicAttack(player);

        Assert.AreSame(result, actual);
        Assert.AreEqual(0, monster.StatusEffectAttempts);
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
    }
    
    [TestMethod]
    public void MakeBasicAttack_NegatedElementalDamage_DoesNotRegisterEffects()
    {
        var result = new AttackResolutionResult(
            50M, 50, DamageType.Martial,
            12M, 0, ElementType.Fire,
            false, false);

        var player = new FixedResultPlayer(result);
        var monster = new TestMonster(true) { ThreatLevel = ThreatLevel.Medium };

        var actual = monster.MakeBasicAttack(player);

        Assert.AreSame(result, actual);
        Assert.AreEqual(0, monster.StatusEffectAttempts);
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
    }
    
    [TestMethod]
    public void MakeBasicAttack_ElementalHit_DoTEffectSetsSourceCaster()
    {
        var player = new DummyPlayer();
        var monster = new TestMonster(false)
        {
            ThreatLevel = ThreatLevel.Medium
        };

        monster.MakeBasicAttack(player);

        var dotEffect = player.ActiveEffectManager
            .GetByType(ActiveEffectType.ElementalDamageOverTime)
            .Single();

        Assert.AreSame(monster, dotEffect.SourceCaster);
        Assert.IsNull(dotEffect.SourceRune);
    }

    // ── Effective offensive stats and decimal damage ──

    private static void RegisterSupportModifier(DummyMonster monster, StatType stat, SupportEffectType type, decimal power)
    {
        var skill = new DummySupportSkill { StatAffected = stat, SupportEffect = type };

        monster.ActiveEffectManager.Register(new ActiveEffect(
            ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill),
            power, 3, sourceCaster: monster, sourceSkill: skill));
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, 62.5)]
    [DataRow(DamageType.Magical, 42.5)]
    [DataRow(DamageType.Hybrid, 52.5)]
    public void MakeBasicAttack_DamageType_UsesAppropriateEffectiveOffensiveStat(DamageType damageType, double expectedDamage)
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster { DamageType = damageType };

        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Boost, 12.5M);
        RegisterSupportModifier(monster, StatType.Magic, SupportEffectType.Reduce, 7.5M);

        var result = monster.MakeBasicAttack(player);

        Assert.AreEqual((decimal)expectedDamage, player.DamageTaken);
        Assert.AreEqual((decimal)expectedDamage, result.IncomingStandardDamage);
        Assert.AreEqual(damageType, result.StandardDamageType);
        Assert.AreEqual(50M, monster.AttackPower);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void MakeBasicAttack_FractionalBasePower_PreservesPrecisionUntilResolution()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster { AttackPower = 12.75M };

        var result = monster.MakeBasicAttack(player, multiplier: 1.2M);

        Assert.AreEqual(15.3M, result.IncomingStandardDamage);
        Assert.AreEqual(15.3M, player.DamageTaken);
        Assert.AreEqual(15, result.FinalStandardDamage);
        Assert.AreEqual(85, player.CurrentHealth);
    }

    [TestMethod]
    public void MakeBasicAttack_EffectiveStatAndMultiplier_AppliedBeforeCorruption()
    {
        var player = new DummyPlayer();
        var monster = new TestMonster(false, elementalPower: 12) { DamageType = DamageType.Hybrid };

        RegisterSupportModifier(monster, StatType.Attack, SupportEffectType.Boost, 12.5M);
        RegisterSupportModifier(monster, StatType.Magic, SupportEffectType.Reduce, 7.5M);
        monster.ActiveEffectManager.Register(new ActiveEffect(
            ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            3.5M, 3));

        var result = monster.MakeBasicAttack(player, multiplier: 1.5M);

        // Hybrid effective power is 52.5; only standard damage is multiplied.
        Assert.AreEqual(75.25M, result.IncomingStandardDamage);
        Assert.AreEqual(8.5M, result.IncomingElementalDamage);
        Assert.AreEqual(75, result.FinalStandardDamage);
        Assert.AreEqual(9, result.FinalElementalDamage);
        Assert.AreEqual(DamageType.Hybrid, result.StandardDamageType);
        Assert.AreEqual(ElementType.Fire, result.Element);
        Assert.AreEqual(16, player.CurrentHealth);
    }

    [TestMethod]
    public void MakeBasicAttack_ZeroMultiplier_PreservesElementalDamage()
    {
        var player = new DummyPlayer();
        var monster = new TestMonster(false, elementalPower: 5);

        var result = monster.MakeBasicAttack(player, multiplier: 0M);

        Assert.AreEqual(0M, result.IncomingStandardDamage);
        Assert.AreEqual(5M, result.IncomingElementalDamage);
        Assert.AreEqual(ElementType.Fire, result.Element);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void MakeBasicAttack_ZeroMultiplierWithoutElement_ThrowsWithoutAttacking()
    {
        var player = new DummyPlayer();
        var monster = new DummyMonster();

        Assert.ThrowsException<AttackException>(() => monster.MakeBasicAttack(player, multiplier: 0M));

        Assert.AreEqual(0, player.AttackCount);
        Assert.AreEqual(100, player.CurrentHealth);
        Assert.AreEqual(0, monster.ActionItems.Count);
    }

    [TestMethod]
    public void CreateBasicAttackDamage_PreviewMatchesExecutedAttackWithoutSideEffects()
    {
        var player = new DummyPlayer();
        var monster = new TestMonster(false, elementalPower: 9) { AttackPower = 20.5M, DamageType = DamageType.Magical };
        RegisterSupportModifier(monster, StatType.Magic, SupportEffectType.Boost, 2.25M);

        var preview = monster.CreateBasicAttackDamage(1.5M);

        Assert.AreEqual(34.125M, preview.StandardDamage);
        Assert.AreEqual(9M, preview.ElementalDamage);
        Assert.AreEqual(DamageType.Magical, preview.DamageType);
        Assert.AreEqual(ElementType.Fire, preview.Element);
        Assert.AreEqual(0, monster.ActionItems.Count);
        Assert.AreEqual(0, monster.StatusEffectAttempts);
        Assert.AreEqual(1, monster.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(3, monster.ActiveEffectManager.ActiveEffects.Single().RemainingDuration);

        var result = monster.MakeBasicAttack(player, multiplier: 1.5M);

        Assert.AreEqual(preview.StandardDamage, result.IncomingStandardDamage);
        Assert.AreEqual(preview.ElementalDamage, result.IncomingElementalDamage);
        Assert.AreEqual(preview.DamageType, result.StandardDamageType);
        Assert.AreEqual(preview.Element, result.Element);
        Assert.AreEqual(1, player.AttackCount);
    }

    [TestMethod]
    public void CreateBasicAttackDamage_CorruptionSuppressesBothComponents_ReturnsZeroDamage()
    {
        var monster = new DummyMonster(ElementType.Fire, 5);
        monster.ActiveEffectManager.Register(new ActiveEffect(
            ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            60M, 3));

        var preview = monster.CreateBasicAttackDamage();

        Assert.AreEqual(0M, preview.StandardDamage);
        Assert.AreEqual(0M, preview.ElementalDamage);
        Assert.IsNull(preview.Element);
        Assert.AreEqual(0, monster.ActionItems.Count);
    }

    [TestMethod]
    public void MakeBasicAttack_FractionalElementalDamageRoundsToZero_DoesNotAttemptEffects()
    {
        var player = new DummyPlayer();
        var monster = new TestMonster(true, elementalPower: 5) { ThreatLevel = ThreatLevel.Medium };
        monster.ActiveEffectManager.Register(new ActiveEffect(
            ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            4.75M, 3));

        var result = monster.MakeBasicAttack(player);

        Assert.AreEqual(0.25M, result.IncomingElementalDamage);
        Assert.AreEqual(0, result.FinalElementalDamage);
        Assert.AreEqual(0, monster.StatusEffectAttempts);
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void MakeBasicAttack_CorruptedElementalHit_DoTPowerUsesOriginalElementalPower()
    {
        var player = new DummyPlayer();
        var monster = new TestMonster(false, elementalPower: 13);
        monster.ActiveEffectManager.Register(new ActiveEffect(
            ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted),
            8.5M, 3));

        var result = monster.MakeBasicAttack(player);

        Assert.AreEqual(4.5M, result.IncomingElementalDamage);
        Assert.AreEqual(5, result.FinalElementalDamage);

        var dotEffect = player.ActiveEffectManager.GetByType(ActiveEffectType.ElementalDamageOverTime).Single();

        // DoT uses original elemental power, not the remaining or rounded hit damage.
        Assert.AreEqual(3.25M, dotEffect.Power);
        Assert.AreEqual(3, dotEffect.Duration);
        Assert.AreSame(monster, dotEffect.SourceCaster);
    }
}