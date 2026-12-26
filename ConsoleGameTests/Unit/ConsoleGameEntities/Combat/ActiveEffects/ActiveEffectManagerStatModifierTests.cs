using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Combat.ActiveEffects;

[TestClass]
public class ActiveEffectManagerStatModifierTests
{
    // ---------------------------------------------------------------------------
    // Test setup and helpers
    // ---------------------------------------------------------------------------
    private const decimal DefaultBaseStat = 100M;

    private static ActiveEffect CreateElementalStatusEffect(
        ElementalStatusEffectType statusType,
        decimal power,
        int duration = 3)
    {
        var key = new ElementalStatusEffectKey(statusType);
        var caster = Mock.Of<ITargetable>();
        return new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            key,
            power,
            duration,
            sourceCaster: caster);
    }

    private static ActiveEffect CreateSupportModifier(StatType stat, SupportEffectType effectType, decimal power, int duration = 3)
    {
        var skill = new SupportSkill
        {
            Name = "Test Support Modifier",
            Power = 10, // Skill definition power is distinct from the applied decimal effect power.
            StatAffected = stat,
            SupportEffect = effectType,
            Duration = duration,
            Cooldown = duration + 2,
            ElapsedTime = duration + 2,
            Cost = 0,
            RequiredLevel = 1,
            TargetType = TargetType.Self,
            SkillCategory = SkillCategory.Support
        };

        return new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(skill),
            power,
            duration,
            sourceSkill: skill);
    }

    private static ActiveEffect CreateDamageOverTimeEffect(decimal power, int duration = 3)
    {
        var key = new ElementalDamageOverTimeEffectKey(ElementType.Fire);
        var caster = Mock.Of<ITargetable>();
        return new ActiveEffect(
            ActiveEffectType.ElementalDamageOverTime,
            key,
            power,
            duration,
            sourceCaster: caster);
    }

    // ---------------------------------------------------------------------------
    // Default and unsupported stat tests
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void GetStatModifier_NoActiveEffects_ReturnsZero()
    {
        var manager = new ActiveEffectManager();

        var modifier = manager.GetStatModifier(StatType.Defense, DefaultBaseStat);

        Assert.AreEqual(0M, modifier);
    }

    [TestMethod]
    public void GetStatModifier_Charred_DoesNotAffectAttackOrMagic()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 5);
        manager.Register(effect);

        var attackModifier = manager.GetStatModifier(StatType.Attack, DefaultBaseStat);
        var magicModifier = manager.GetStatModifier(StatType.Magic, DefaultBaseStat);

        Assert.AreEqual(0M, attackModifier);
        Assert.AreEqual(0M, magicModifier);
    }

    [TestMethod]
    public void GetStatModifier_Health_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 5);
        manager.Register(effect);

        var modifier = manager.GetStatModifier(StatType.Health, DefaultBaseStat);

        Assert.AreEqual(0M, modifier);
    }

    [TestMethod]
    public void GetStatModifier_NoMatchingStatus_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 5);
        manager.Register(effect);

        var resistanceModifier = manager.GetStatModifier(StatType.Resistance, DefaultBaseStat);
        var speedModifier = manager.GetStatModifier(StatType.Speed, DefaultBaseStat);

        Assert.AreEqual(0M, resistanceModifier);
        Assert.AreEqual(0M, speedModifier);
    }

    // ---------------------------------------------------------------------------
    // Individual status mapping tests
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void GetStatModifier_Charred_ReducesDefense()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 5);
        manager.Register(effect);

        var modifier = manager.GetStatModifier(StatType.Defense, DefaultBaseStat);

        Assert.AreEqual(-5M, modifier);
    }

    [TestMethod]
    public void GetStatModifier_Shocked_ReducesResistance()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Shocked, 4);
        manager.Register(effect);

        var modifier = manager.GetStatModifier(StatType.Resistance, DefaultBaseStat);

        Assert.AreEqual(-4M, modifier);
    }

    [TestMethod]
    public void GetStatModifier_Snared_ReducesSpeed()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Snared, 3);
        manager.Register(effect);

        var modifier = manager.GetStatModifier(StatType.Speed, DefaultBaseStat);

        Assert.AreEqual(-3M, modifier);
    }

    // ---------------------------------------------------------------------------
    // Status isolation tests
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void GetStatModifier_Charred_DoesNotAffectOtherStats()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 5);
        manager.Register(effect);

        var resistanceModifier = manager.GetStatModifier(StatType.Resistance, DefaultBaseStat);
        var speedModifier = manager.GetStatModifier(StatType.Speed, DefaultBaseStat);

        Assert.AreEqual(0M, resistanceModifier);
        Assert.AreEqual(0M, speedModifier);
    }

    [TestMethod]
    public void GetStatModifier_Shocked_DoesNotAffectOtherStats()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Shocked, 5);
        manager.Register(effect);

        var defenseModifier = manager.GetStatModifier(StatType.Defense, DefaultBaseStat);
        var speedModifier = manager.GetStatModifier(StatType.Speed, DefaultBaseStat);

        Assert.AreEqual(0M, defenseModifier);
        Assert.AreEqual(0M, speedModifier);
    }

    [TestMethod]
    public void GetStatModifier_Snared_DoesNotAffectOtherStats()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Snared, 5);
        manager.Register(effect);

        var defenseModifier = manager.GetStatModifier(StatType.Defense, DefaultBaseStat);
        var resistanceModifier = manager.GetStatModifier(StatType.Resistance, DefaultBaseStat);

        Assert.AreEqual(0M, defenseModifier);
        Assert.AreEqual(0M, resistanceModifier);
    }

    // ---------------------------------------------------------------------------
    // Aggregation and coexistence tests
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void GetStatModifier_DifferentStatuses_OnlyIncludesMatchingStat()
    {
        var manager = new ActiveEffectManager();
        var charred = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 5);
        var shocked = CreateElementalStatusEffect(ElementalStatusEffectType.Shocked, 4);
        var snared = CreateElementalStatusEffect(ElementalStatusEffectType.Snared, 3);
        manager.Register(charred);
        manager.Register(shocked);
        manager.Register(snared);

        var defenseModifier = manager.GetStatModifier(StatType.Defense, DefaultBaseStat);
        var resistanceModifier = manager.GetStatModifier(StatType.Resistance, DefaultBaseStat);
        var speedModifier = manager.GetStatModifier(StatType.Speed, DefaultBaseStat);

        Assert.AreEqual(-5M, defenseModifier);
        Assert.AreEqual(-4M, resistanceModifier);
        Assert.AreEqual(-3M, speedModifier);
    }

    [TestMethod]
    public void GetStatModifier_UnrelatedEffects_AreIgnored()
    {
        var manager = new ActiveEffectManager();

        var supportEffect = CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 10);
        var dotEffect = CreateDamageOverTimeEffect(8);

        manager.Register(supportEffect);
        manager.Register(dotEffect);

        Assert.AreEqual(0M, manager.GetStatModifier(StatType.Defense, DefaultBaseStat));
        Assert.AreEqual(0M, manager.GetStatModifier(StatType.Resistance, DefaultBaseStat));
        Assert.AreEqual(0M, manager.GetStatModifier(StatType.Speed, DefaultBaseStat));

        Assert.AreEqual(10M, manager.GetStatModifier(StatType.Attack, DefaultBaseStat));
    }

    // ---------------------------------------------------------------------------
    // Removal and dynamic recalculation tests
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void GetStatModifier_AfterRemovingEffect_UpdatesModifier()
    {
        var manager = new ActiveEffectManager();
        var charred = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 5);
        var result = manager.Register(charred);
        var effectId = result.Effect.EffectId;

        Assert.AreEqual(-5M, manager.GetStatModifier(StatType.Defense, DefaultBaseStat));

        manager.RemoveById(effectId);

        Assert.AreEqual(0M, manager.GetStatModifier(StatType.Defense, DefaultBaseStat));
    }

    [TestMethod]
    public void GetStatModifier_AfterRemovingOneOfMultipleEffects_UpdatesModifier()
    {
        var manager = new ActiveEffectManager();
        var charred = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 5);
        var shocked = CreateElementalStatusEffect(ElementalStatusEffectType.Shocked, 4);
        var charredResult = manager.Register(charred);
        manager.Register(shocked);
        var charredId = charredResult.Effect.EffectId;

        manager.RemoveById(charredId);

        var defenseModifier = manager.GetStatModifier(StatType.Defense, DefaultBaseStat);
        var resistanceModifier = manager.GetStatModifier(StatType.Resistance, DefaultBaseStat);

        Assert.AreEqual(0M, defenseModifier);
        Assert.AreEqual(-4M, resistanceModifier);
    }

    [TestMethod]
    public void GetStatModifier_AfterClearAll_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var charred = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 5);
        var shocked = CreateElementalStatusEffect(ElementalStatusEffectType.Shocked, 4);
        var snared = CreateElementalStatusEffect(ElementalStatusEffectType.Snared, 3);
        manager.Register(charred);
        manager.Register(shocked);
        manager.Register(snared);

        manager.ClearAll();

        var defenseModifier = manager.GetStatModifier(StatType.Defense, DefaultBaseStat);
        var resistanceModifier = manager.GetStatModifier(StatType.Resistance, DefaultBaseStat);
        var speedModifier = manager.GetStatModifier(StatType.Speed, DefaultBaseStat);

        Assert.AreEqual(0M, defenseModifier);
        Assert.AreEqual(0M, resistanceModifier);
        Assert.AreEqual(0M, speedModifier);
    }
    
    //stacking rule preserved
    [TestMethod]
    public void GetStatModifier_AfterStrongerStatusRefresh_UsesUpdatedPower()
    {
        var manager = new ActiveEffectManager();

        var original = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 3);
        manager.Register(original);

        var stronger = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 7);
        manager.Register(stronger);

        var modifier = manager.GetStatModifier(StatType.Defense, DefaultBaseStat);

        Assert.AreEqual(-7M, modifier);
    }
    
    [TestMethod]
    public void GetStatModifier_MultipleBoostsExceedIntRange_CapsWithoutOverflow()
    {
        var manager = new ActiveEffectManager();

        var firstBoost = CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, int.MaxValue);
        var secondBoost = CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 1);

        manager.Register(firstBoost);
        manager.Register(secondBoost);

        var modifier = manager.GetStatModifier(StatType.Attack, DefaultBaseStat);

        Assert.AreEqual(100M, modifier);

        Assert.AreEqual(2, manager.ActiveEffects.Count);
        Assert.AreEqual((decimal)int.MaxValue, firstBoost.Power);
        Assert.AreEqual(1M, secondBoost.Power);
        Assert.AreEqual(3, firstBoost.RemainingDuration);
        Assert.AreEqual(3, secondBoost.RemainingDuration);
    }
    
    [TestMethod]
    public void GetStatModifier_MultipleReductionsExceedIntRange_CapsWithoutOverflow()
    {
        var manager = new ActiveEffectManager();

        var firstReduction = CreateSupportModifier(StatType.Defense, SupportEffectType.Reduce, int.MaxValue);
        var secondReduction = CreateSupportModifier(StatType.Defense, SupportEffectType.Reduce, 2);

        manager.Register(firstReduction);
        manager.Register(secondReduction);

        var modifier = manager.GetStatModifier(StatType.Defense, DefaultBaseStat);

        Assert.AreEqual(-60M, modifier);

        Assert.AreEqual(2, manager.ActiveEffects.Count);
        Assert.AreEqual((decimal)int.MaxValue, firstReduction.Power);
        Assert.AreEqual(2M, secondReduction.Power);
        Assert.AreEqual(3, firstReduction.RemainingDuration);
        Assert.AreEqual(3, secondReduction.RemainingDuration);
    }
    
    [TestMethod]
    public void GetStatModifier_CombinedStatusAndSkillExceedIntRange_PreservesDecimalModifier()
    {
        var manager = new ActiveEffectManager();

        var charred = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, int.MaxValue);
        var defenseReduction = CreateSupportModifier(StatType.Defense, SupportEffectType.Reduce, 2);

        manager.Register(charred);
        manager.Register(defenseReduction);

        var modifier = manager.GetStatModifier(StatType.Defense, DefaultBaseStat);

        Assert.AreEqual(-2147483649M, modifier);

        Assert.AreEqual(2, manager.ActiveEffects.Count);
        Assert.AreEqual((decimal)int.MaxValue, charred.Power);
        Assert.AreEqual(2M, defenseReduction.Power);
        Assert.AreEqual(3, charred.RemainingDuration);
        Assert.AreEqual(3, defenseReduction.RemainingDuration);
    }
    
    [TestMethod]
    public void GetStatModifier_SingleBoostBelowCap_ReturnsFullModifier()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 25));

        Assert.AreEqual(25M, manager.GetStatModifier(StatType.Attack, DefaultBaseStat));
    }
    
    [TestMethod]
    public void GetStatModifier_SingleReductionBelowCap_ReturnsFullModifier()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Attack, SupportEffectType.Reduce, 25));

        Assert.AreEqual(-25M, manager.GetStatModifier(StatType.Attack, DefaultBaseStat));
    }
    
    [TestMethod]
    public void GetStatModifier_MultipleBoostsAboveCap_CapsAt100Percent()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 70));
        manager.Register(CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 60));

        Assert.AreEqual(100M, manager.GetStatModifier(StatType.Attack, DefaultBaseStat));
    }
    
    [TestMethod]
    public void GetStatModifier_MultipleReductionsAboveCap_CapsAt60Percent()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Attack, SupportEffectType.Reduce, 40));
        manager.Register(CreateSupportModifier(StatType.Attack, SupportEffectType.Reduce, 35));

        Assert.AreEqual(-60M, manager.GetStatModifier(StatType.Attack, DefaultBaseStat));
    }
    
    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void GetStatModifier_SupportedStat_AppliesAggregateCaps(StatType stat)
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(stat, SupportEffectType.Boost, 150));

        Assert.AreEqual(100M, manager.GetStatModifier(stat, DefaultBaseStat));

        manager.ClearAll();

        manager.Register(CreateSupportModifier(stat, SupportEffectType.Reduce, 150));

        Assert.AreEqual(-60M, manager.GetStatModifier(stat, DefaultBaseStat));
    }
    
    [TestMethod]
    public void GetStatModifier_OpposingModifiersBelowCaps_ReturnsNetModifier()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 40));
        manager.Register(CreateSupportModifier(StatType.Attack, SupportEffectType.Reduce, 25));

        Assert.AreEqual(15M, manager.GetStatModifier(StatType.Attack, DefaultBaseStat));
    }
    
    [TestMethod]
    public void GetStatModifier_DifferentStats_AppliesIndependentCaps()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 150));
        manager.Register(CreateSupportModifier(StatType.Magic, SupportEffectType.Boost, 80));
        manager.Register(CreateSupportModifier(StatType.Defense, SupportEffectType.Reduce, 90));
        manager.Register(CreateSupportModifier(StatType.Resistance, SupportEffectType.Reduce, 20));

        Assert.AreEqual(100M, manager.GetStatModifier(StatType.Attack, 100));
        Assert.AreEqual(50M, manager.GetStatModifier(StatType.Magic, 50));
        Assert.AreEqual(-60M, manager.GetStatModifier(StatType.Defense, 100));
        Assert.AreEqual(-20M, manager.GetStatModifier(StatType.Resistance, 100));
        Assert.AreEqual(0M, manager.GetStatModifier(StatType.Speed, 100));
    }
    
    [DataTestMethod]
    [DataRow(SupportEffectType.Boost)]
    [DataRow(SupportEffectType.Reduce)]
    public void GetStatModifier_ZeroBaseStat_ReturnsZeroSupportModifier(SupportEffectType effectType)
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Attack, effectType, 50));

        Assert.AreEqual(0M, manager.GetStatModifier(StatType.Attack, 0));
    }
    
    [TestMethod]
    public void GetStatModifier_HealthSupportModifier_ReturnsZero()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Health, SupportEffectType.Boost, 50));

        Assert.AreEqual(0M, manager.GetStatModifier(StatType.Health, DefaultBaseStat));
    }
    
    [DataTestMethod]
    [DataRow(1, -0.6)]
    [DataRow(2, -1.2)]
    [DataRow(3, -1.8)]
    [DataRow(4, -2.4)]
    [DataRow(5, -3.0)]
    [DataRow(7, -4.2)]
    [DataRow(10, -6.0)]
    [DataRow(50, -30.0)]
    [DataRow(100, -60.0)]
    public void GetStatModifier_LowBaseStat_ReductionPreservesDecimalPrecision(int baseStat, double expectedModifier)
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Speed, SupportEffectType.Reduce, 100));

        Assert.AreEqual((decimal)expectedModifier, manager.GetStatModifier(StatType.Speed, baseStat));
    }
    
    [DataTestMethod]
    [DataRow(StatType.Defense, ElementalStatusEffectType.Charred)]
    [DataRow(StatType.Resistance, ElementalStatusEffectType.Shocked)]
    [DataRow(StatType.Speed, ElementalStatusEffectType.Snared)]
    public void GetStatModifier_ElementalStatus_AppliesOutsideSupportCap(StatType stat, ElementalStatusEffectType statusType)
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(stat, SupportEffectType.Reduce, 100));
        manager.Register(CreateElementalStatusEffect(statusType, 15));

        var modifier = manager.GetStatModifier(stat, DefaultBaseStat);

        Assert.AreEqual(-75M, modifier);
    }

    [TestMethod]
    public void GetStatModifier_ElementalStatusAndCappedBoost_ReturnsCombinedModifier()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Defense, SupportEffectType.Boost, 150));
        manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 10));

        Assert.AreEqual(90M, manager.GetStatModifier(StatType.Defense, DefaultBaseStat));
    }
    
    [TestMethod]
    public void GetStatModifier_ZeroBaseStat_ElementalStatusStillApplies()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 5));

        Assert.AreEqual(-5M, manager.GetStatModifier(StatType.Defense, 0));
    }
    
    [TestMethod]
    public void GetStatModifier_AfterRemovingCappedBoost_RecalculatesRemainingBoost()
    {
        var manager = new ActiveEffectManager();

        var firstBoost = CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 70);
        var secondBoost = CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 60);

        var registration = manager.Register(firstBoost);
        manager.Register(secondBoost);

        Assert.AreEqual(100M, manager.GetStatModifier(StatType.Attack, DefaultBaseStat));

        manager.RemoveById(registration.Effect.EffectId);

        Assert.AreEqual(60M, manager.GetStatModifier(StatType.Attack, DefaultBaseStat));
        Assert.AreEqual(60M, secondBoost.Power);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
    }
    
    [TestMethod]
    public void GetStatModifier_AfterRemovingCappedReduction_RecalculatesRemainingReduction()
    {
        var manager = new ActiveEffectManager();

        var firstReduction = CreateSupportModifier(StatType.Attack, SupportEffectType.Reduce, 45);
        var secondReduction = CreateSupportModifier(StatType.Attack, SupportEffectType.Reduce, 40);

        var registration = manager.Register(firstReduction);
        manager.Register(secondReduction);

        Assert.AreEqual(-60M, manager.GetStatModifier(StatType.Attack, DefaultBaseStat));

        manager.RemoveById(registration.Effect.EffectId);

        Assert.AreEqual(-40M, manager.GetStatModifier(StatType.Attack, DefaultBaseStat));
        Assert.AreEqual(40M, secondReduction.Power);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
    }
    
    [TestMethod]
    public void GetStatModifier_AfterBoostExpires_RecalculatesRemainingBoost()
    {
        var manager = new ActiveEffectManager();

        var firstBoost = CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 70, duration: 1);
        var secondBoost = CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 60, duration: 3);

        manager.Register(firstBoost);
        manager.Register(secondBoost);

        Assert.AreEqual(100M, manager.GetStatModifier(StatType.Attack, DefaultBaseStat));

        var roundStartEffects = manager.CaptureRoundBasedEffects();
        manager.TickRoundBased(roundStartEffects);

        Assert.AreEqual(60M, manager.GetStatModifier(StatType.Attack, DefaultBaseStat));
        Assert.AreEqual(1, manager.ActiveEffects.Count);
        Assert.AreEqual(60M, secondBoost.Power);
        Assert.AreEqual(2, secondBoost.RemainingDuration);
    }
    
    [TestMethod]
    public void GetStatModifier_BaseStatChanges_RecalculatesBoostCap()
    {
        var manager = new ActiveEffectManager();

        var boost = CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 80);
        manager.Register(boost);

        Assert.AreEqual(80M, manager.GetStatModifier(StatType.Attack, 100));
        Assert.AreEqual(50M, manager.GetStatModifier(StatType.Attack, 50));
        Assert.AreEqual(25M, manager.GetStatModifier(StatType.Attack, 25));
        Assert.AreEqual(80M, manager.GetStatModifier(StatType.Attack, 100));

        Assert.AreEqual(80M, boost.Power);
    }
    
    [TestMethod]
    public void GetStatModifier_BaseStatChanges_RecalculatesReductionCap()
    {
        var manager = new ActiveEffectManager();

        var reduction = CreateSupportModifier(StatType.Defense, SupportEffectType.Reduce, 50);
        manager.Register(reduction);

        Assert.AreEqual(-50M, manager.GetStatModifier(StatType.Defense, 100));
        Assert.AreEqual(-30M, manager.GetStatModifier(StatType.Defense, 50));
        Assert.AreEqual(-15M, manager.GetStatModifier(StatType.Defense, 25));
        Assert.AreEqual(-50M, manager.GetStatModifier(StatType.Defense, 100));

        Assert.AreEqual(50M, reduction.Power);
    }
    
    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 100)]
    [DataRow(SupportEffectType.Reduce, 60)]
    public void GetRemainingSupportModifierCapacity_NoEffects_ReturnsMaximum(SupportEffectType effectType, int expectedCapacity)
    {
        var manager = new ActiveEffectManager();

        var capacity = manager.GetRemainingSupportModifierCapacity(StatType.Attack, effectType, DefaultBaseStat);

        Assert.AreEqual((decimal)expectedCapacity, capacity);
    }
    
    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 40, 60)]
    [DataRow(SupportEffectType.Reduce, 25, 35)]
    public void GetRemainingSupportModifierCapacity_PartiallyFilled_ReturnsRemaining(SupportEffectType effectType, int existingPower, int expectedCapacity)
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Attack, effectType, existingPower));

        var capacity = manager.GetRemainingSupportModifierCapacity(StatType.Attack, effectType, DefaultBaseStat);

        Assert.AreEqual((decimal)expectedCapacity, capacity);
    }
    
    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 100)]
    [DataRow(SupportEffectType.Boost, 150)]
    [DataRow(SupportEffectType.Reduce, 60)]
    [DataRow(SupportEffectType.Reduce, 90)]
    public void GetRemainingSupportModifierCapacity_AtOrAboveCap_ReturnsZero(SupportEffectType effectType, int existingPower)
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Attack, effectType, existingPower));

        var capacity = manager.GetRemainingSupportModifierCapacity(StatType.Attack, effectType, DefaultBaseStat);

        Assert.AreEqual(0M, capacity);
    }
    
    [TestMethod]
    public void GetRemainingSupportModifierCapacity_OpposingEffects_AreIndependent()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 80));
        manager.Register(CreateSupportModifier(StatType.Attack, SupportEffectType.Reduce, 50));

        var boostCapacity = manager.GetRemainingSupportModifierCapacity(StatType.Attack, SupportEffectType.Boost, DefaultBaseStat);
        var reductionCapacity = manager.GetRemainingSupportModifierCapacity(StatType.Attack, SupportEffectType.Reduce, DefaultBaseStat);

        Assert.AreEqual(20M, boostCapacity);
        Assert.AreEqual(10M, reductionCapacity);
    }
    
    [TestMethod]
    public void GetRemainingSupportModifierCapacity_DifferentStat_IsUnaffected()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 100));

        var capacity = manager.GetRemainingSupportModifierCapacity(StatType.Magic, SupportEffectType.Boost, DefaultBaseStat);

        Assert.AreEqual(100M, capacity);
    }
    
    [TestMethod]
    public void GetRemainingSupportModifierCapacity_ElementalStatus_DoesNotConsumeCapacity()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 50));

        var capacity = manager.GetRemainingSupportModifierCapacity(StatType.Defense, SupportEffectType.Reduce, DefaultBaseStat);

        Assert.AreEqual(60M, capacity);
    }
    
    [DataTestMethod]
    [DataRow(SupportEffectType.Boost)]
    [DataRow(SupportEffectType.Reduce)]
    public void GetRemainingSupportModifierCapacity_ZeroBaseStat_ReturnsZero(SupportEffectType effectType)
    {
        var manager = new ActiveEffectManager();

        Assert.AreEqual(0M, manager.GetRemainingSupportModifierCapacity(StatType.Attack, effectType, 0));
    }

    [DataTestMethod]
    [DataRow(SupportEffectType.Boost)]
    [DataRow(SupportEffectType.Reduce)]
    public void GetRemainingSupportModifierCapacity_Health_ReturnsZero(SupportEffectType effectType)
    {
        var manager = new ActiveEffectManager();

        Assert.AreEqual(0M, manager.GetRemainingSupportModifierCapacity(StatType.Health, effectType, DefaultBaseStat));
    }
    
    [TestMethod]
    public void GetRemainingSupportModifierCapacity_NegativeBaseStat_ThrowsArgumentOutOfRangeException()
    {
        var manager = new ActiveEffectManager();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => manager.GetRemainingSupportModifierCapacity(StatType.Attack, SupportEffectType.Boost, -1));
    }
    
    [TestMethod]
    public void GetRemainingSupportModifierCapacity_AfterRemovingEffect_RestoresCapacity()
    {
        var manager = new ActiveEffectManager();

        var firstBoost = CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 70);
        var secondBoost = CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 60);

        var registration = manager.Register(firstBoost);
        manager.Register(secondBoost);

        Assert.AreEqual(0M, manager.GetRemainingSupportModifierCapacity(StatType.Attack, SupportEffectType.Boost, DefaultBaseStat));

        manager.RemoveById(registration.Effect.EffectId);

        Assert.AreEqual(40M, manager.GetRemainingSupportModifierCapacity(StatType.Attack, SupportEffectType.Boost, DefaultBaseStat));
    }
    
    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 20, 30, 30)]
    [DataRow(SupportEffectType.Boost, 80, 30, 20)]
    [DataRow(SupportEffectType.Boost, 100, 30, 0)]
    [DataRow(SupportEffectType.Boost, 150, 30, 0)]
    [DataRow(SupportEffectType.Reduce, 20, 30, 30)]
    [DataRow(SupportEffectType.Reduce, 50, 30, 10)]
    [DataRow(SupportEffectType.Reduce, 60, 30, 0)]
    [DataRow(SupportEffectType.Reduce, 90, 30, 0)]
    public void GetApplicableSupportModifier_VaryingCapacity_ReturnsExpectedPower(SupportEffectType effectType, int existingPower, int requestedPower, int expectedPower)
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportModifier(StatType.Attack, effectType, existingPower));

        var applicablePower = manager.GetApplicableSupportModifier(StatType.Attack, effectType, DefaultBaseStat, requestedPower);

        Assert.AreEqual((decimal)expectedPower, applicablePower);
    }
    
    [TestMethod]
    public void GetApplicableSupportModifier_ZeroRequestedPower_ReturnsZero()
    {
        var manager = new ActiveEffectManager();

        var applicablePower = manager.GetApplicableSupportModifier(StatType.Attack, SupportEffectType.Boost, DefaultBaseStat, 0);

        Assert.AreEqual(0M, applicablePower);
    }
    
    [TestMethod]
    public void GetApplicableSupportModifier_NegativeRequestedPower_ThrowsArgumentOutOfRangeException()
    {
        var manager = new ActiveEffectManager();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => manager.GetApplicableSupportModifier(StatType.Attack, SupportEffectType.Boost, DefaultBaseStat, -1));
    }
    
    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 100)]
    [DataRow(SupportEffectType.Reduce, 60)]
    public void GetApplicableSupportModifier_RequestedPowerExceedsMaximum_ReturnsMaximum(SupportEffectType effectType, int expectedPower)
    {
        var manager = new ActiveEffectManager();

        var applicablePower = manager.GetApplicableSupportModifier(StatType.Attack, effectType, DefaultBaseStat, int.MaxValue);

        Assert.AreEqual((decimal)expectedPower, applicablePower);
    }

    [TestMethod]
    public void GetApplicableSupportModifier_Calculation_DoesNotMutateEffects()
    {
        var manager = new ActiveEffectManager();

        var boost = CreateSupportModifier(StatType.Attack, SupportEffectType.Boost, 80);
        manager.Register(boost);

        var firstResult = manager.GetApplicableSupportModifier(StatType.Attack, SupportEffectType.Boost, DefaultBaseStat, 30);
        var secondResult = manager.GetApplicableSupportModifier(StatType.Attack, SupportEffectType.Boost, DefaultBaseStat, 50);

        Assert.AreEqual(20M, firstResult);
        Assert.AreEqual(20M, secondResult);

        Assert.AreEqual(1, manager.ActiveEffects.Count);
        Assert.AreSame(boost, manager.ActiveEffects.Single());
        Assert.AreEqual(80M, boost.Power);
        Assert.AreEqual(3, boost.RemainingDuration);
        Assert.AreEqual(80M, manager.GetStatModifier(StatType.Attack, DefaultBaseStat));
    }

    // ---------------------------------------------------------------------------
    // Fractional effect power and percentage-based caps
    // ---------------------------------------------------------------------------

    [DataTestMethod]
    [DataRow(StatType.Defense, ElementalStatusEffectType.Charred)]
    [DataRow(StatType.Resistance, ElementalStatusEffectType.Shocked)]
    [DataRow(StatType.Speed, ElementalStatusEffectType.Snared)]
    public void GetStatModifier_FractionalElementalStatus_PreservesFullPrecision(StatType stat, ElementalStatusEffectType status)
    {
        var manager = new ActiveEffectManager();
        manager.Register(CreateElementalStatusEffect(status, 3.75M));

        Assert.AreEqual(-3.75M, manager.GetStatModifier(stat, 2.5M));
    }

    [DataTestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void GetStatModifier_FractionalBaseStat_UsesIndependentBoostAndReductionCaps(StatType stat)
    {
        var manager = new ActiveEffectManager();
        const decimal baseStat = 10.25M;

        manager.Register(CreateSupportModifier(stat, SupportEffectType.Boost, 8.75M));
        manager.Register(CreateSupportModifier(stat, SupportEffectType.Boost, 4.5M));

        Assert.AreEqual(10.25M, manager.GetStatModifier(stat, baseStat));

        manager.Register(CreateSupportModifier(stat, SupportEffectType.Reduce, 4.25M));
        manager.Register(CreateSupportModifier(stat, SupportEffectType.Reduce, 3.75M));

        // Maximum boost is 10.25, maximum reduction is 6.15.
        Assert.AreEqual(4.10M, manager.GetStatModifier(stat, baseStat));
        Assert.AreEqual(0M, manager.GetRemainingSupportModifierCapacity(stat, SupportEffectType.Boost, baseStat));
        Assert.AreEqual(0M, manager.GetRemainingSupportModifierCapacity(stat, SupportEffectType.Reduce, baseStat));
    }

    [TestMethod]
    public void GetStatModifier_FractionalStatusAndSupportEffects_CombineWithoutClampingToBaseStat()
    {
        var manager = new ActiveEffectManager();
        manager.Register(CreateSupportModifier(StatType.Defense, SupportEffectType.Reduce, 10M));
        manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 5.75M));

        // The reduction cap applies only to support effects: 3.15 + 5.75 = 8.90.
        Assert.AreEqual(-8.90M, manager.GetStatModifier(StatType.Defense, 5.25M));
    }

    [TestMethod]
    public void GetStatModifier_FractionalOpposingEffectsBelowCaps_ReturnsExactNetModifier()
    {
        var manager = new ActiveEffectManager();
        manager.Register(CreateSupportModifier(StatType.Speed, SupportEffectType.Boost, 2.75M));
        manager.Register(CreateSupportModifier(StatType.Speed, SupportEffectType.Reduce, 1.125M));

        Assert.AreEqual(1.625M, manager.GetStatModifier(StatType.Speed, 10.25M));
    }

    [TestMethod]
    public void GetStatModifier_NegativeFractionalBaseStat_ThrowsArgumentOutOfRangeException()
    {
        var manager = new ActiveEffectManager();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => manager.GetStatModifier(StatType.Attack, -0.25M));
    }

    [TestMethod]
    public void GetStatModifier_FractionalStatusExpires_LeavesSupportModifierUnchanged()
    {
        var manager = new ActiveEffectManager();
        var status = CreateElementalStatusEffect(ElementalStatusEffectType.Snared, 1.75M, duration: 1);
        var boost = CreateSupportModifier(StatType.Speed, SupportEffectType.Boost, 2.25M, duration: 2);
        manager.Register(status);
        manager.Register(boost);

        Assert.AreEqual(0.5M, manager.GetStatModifier(StatType.Speed, 10.25M));

        manager.TickTurnBased();

        Assert.AreEqual(2.25M, manager.GetStatModifier(StatType.Speed, 10.25M));
        Assert.AreEqual(2, boost.RemainingDuration);
    }

    // ---------------------------------------------------------------------------
    // Fractional capacity and applicable support power
    // ---------------------------------------------------------------------------

    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 10.25, 7.75)]
    [DataRow(SupportEffectType.Reduce, 6.15, 3.65)]
    public void GetRemainingSupportModifierCapacity_FractionalBaseAndPower_PreservesPrecision(SupportEffectType type, double maximum, double remaining)
    {
        var manager = new ActiveEffectManager();
        const decimal baseStat = 10.25M;

        Assert.AreEqual((decimal)maximum, manager.GetRemainingSupportModifierCapacity(StatType.Attack, type, baseStat));

        manager.Register(CreateSupportModifier(StatType.Attack, type, 2.5M));

        Assert.AreEqual((decimal)remaining, manager.GetRemainingSupportModifierCapacity(StatType.Attack, type, baseStat));
    }

    [DataTestMethod]
    [DataRow(SupportEffectType.Boost, 8.75, 2.0, 1.5)]
    [DataRow(SupportEffectType.Reduce, 5.5, 1.0, 0.65)]
    [DataRow(SupportEffectType.Reduce, 5.5, 0.25, 0.25)]
    [DataRow(SupportEffectType.Reduce, 6.15, 1.0, 0.0)]
    public void GetApplicableSupportModifier_FractionalCapacityAndRequest_ReturnsExactApplicablePower(SupportEffectType type, double existing, double requested, double expected)
    {
        var manager = new ActiveEffectManager();
        var effect = CreateSupportModifier(StatType.Defense, type, (decimal)existing);
        manager.Register(effect);

        var result = manager.GetApplicableSupportModifier(StatType.Defense, type, 10.25M, (decimal)requested);

        Assert.AreEqual((decimal)expected, result);
        Assert.AreEqual((decimal)existing, effect.Power);
        Assert.AreEqual(3, effect.RemainingDuration);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
        Assert.AreSame(effect, manager.ActiveEffects.Single());
    }

    [TestMethod]
    public void GetRemainingSupportModifierCapacity_FractionalBaseChanges_RecalculatesWithoutMutatingEffects()
    {
        var manager = new ActiveEffectManager();
        var reduction = CreateSupportModifier(StatType.Defense, SupportEffectType.Reduce, 3.25M);
        manager.Register(reduction);

        Assert.AreEqual(2.90M, manager.GetRemainingSupportModifierCapacity(StatType.Defense, SupportEffectType.Reduce, 10.25M));
        Assert.AreEqual(0M, manager.GetRemainingSupportModifierCapacity(StatType.Defense, SupportEffectType.Reduce, 5.25M));
        Assert.AreEqual(2.90M, manager.GetRemainingSupportModifierCapacity(StatType.Defense, SupportEffectType.Reduce, 10.25M));
        Assert.AreEqual(3.25M, reduction.Power);
    }

    [TestMethod]
    public void GetRemainingSupportModifierCapacity_FractionalReductionExpires_RestoresCapacity()
    {
        var manager = new ActiveEffectManager();
        var reduction = CreateSupportModifier(StatType.Defense, SupportEffectType.Reduce, 2.75M, duration: 1);
        manager.Register(reduction);

        Assert.AreEqual(3.40M, manager.GetRemainingSupportModifierCapacity(StatType.Defense, SupportEffectType.Reduce, 10.25M));

        manager.TickRoundBased(manager.CaptureRoundBasedEffects());

        Assert.AreEqual(6.15M, manager.GetRemainingSupportModifierCapacity(StatType.Defense, SupportEffectType.Reduce, 10.25M));
        Assert.AreEqual(0, manager.ActiveEffects.Count);
    }

    [TestMethod]
    public void GetApplicableSupportModifier_HealthAndZeroBaseStat_ReturnZero()
    {
        var manager = new ActiveEffectManager();

        Assert.AreEqual(0M, manager.GetApplicableSupportModifier(StatType.Health, SupportEffectType.Boost, 10.25M, 5.5M));
        Assert.AreEqual(0M, manager.GetApplicableSupportModifier(StatType.Attack, SupportEffectType.Reduce, 0M, 5.5M));
    }

    [TestMethod]
    public void GetSupportModifierCapacity_InvalidEffectType_Throws()
    {
        var manager = new ActiveEffectManager();
        var invalidType = (SupportEffectType)999;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            manager.GetRemainingSupportModifierCapacity(StatType.Attack, invalidType, 10.25M));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            manager.GetApplicableSupportModifier(StatType.Attack, invalidType, 10.25M, 1.25M));
    }

    [TestMethod]
    public void GetApplicableSupportModifier_NegativeFractionalInput_Throws()
    {
        var manager = new ActiveEffectManager();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            manager.GetApplicableSupportModifier(StatType.Attack, SupportEffectType.Boost, 10.25M, -0.25M));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            manager.GetApplicableSupportModifier(StatType.Attack, SupportEffectType.Boost, -0.25M, 1.25M));
    }
}