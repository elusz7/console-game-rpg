using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Combat.ActiveEffects;

[TestClass]
public class ActiveEffectManagerHealingTests
{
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

    private static ActiveEffect CreateSupportStatModifierEffect(decimal power, int duration = 3)
    {
        var skill = new SupportSkill
        {
            Name = "TestSupportSkill",
            Power = 10, // Applied effect power is tracked separately.
            StatAffected = StatType.Attack,
            SupportEffect = SupportEffectType.Boost,
            Cooldown = 2,
            ElapsedTime = 4,
            Cost = 0,
            RequiredLevel = 1,
            TargetType = TargetType.Self,
            SkillCategory = SkillCategory.Support
        };
        var key = new SupportSkillEffectKey(skill);
        return new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            key,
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

    [TestMethod]
    public void GetHealingReduction_NoActiveEffects_ReturnsZero()
    {
        var manager = new ActiveEffectManager();

        Assert.AreEqual(0M, manager.GetHealingReduction());
    }

    [TestMethod]
    public void GetHealingReduction_FrozenEffect_ReturnsPower()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateElementalStatusEffect(
            ElementalStatusEffectType.Frozen, power: 10));

        Assert.AreEqual(10M, manager.GetHealingReduction());
    }

    [TestMethod]
    public void GetHealingReduction_NonFrozenStatuses_ReturnsZero()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateElementalStatusEffect(
            ElementalStatusEffectType.Charred, power: 10));
        manager.Register(CreateElementalStatusEffect(
            ElementalStatusEffectType.Shocked, power: 15));
        manager.Register(CreateElementalStatusEffect(
            ElementalStatusEffectType.Snared, power: 20));
        manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, power: 12.5M));
        manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, power: 8.75M));

        Assert.AreEqual(0M, manager.GetHealingReduction());
    }

    [TestMethod]
    public void GetHealingReduction_AfterFrozenRemoval_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var frozen = CreateElementalStatusEffect(
            ElementalStatusEffectType.Frozen, power: 10);

        manager.Register(frozen);

        manager.RemoveById(frozen.EffectId);

        Assert.AreEqual(0M, manager.GetHealingReduction());
    }

    [TestMethod]
    public void GetHealingReduction_AfterStrongerFrozenRefresh_ReturnsUpdatedPower()
    {
        var manager = new ActiveEffectManager();

        var original = CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 10.25M, duration: 3);
        manager.Register(original);
        manager.TickTurnBased();

        var stronger = CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 20.75M, duration: 4);
        var registration = manager.Register(stronger);

        Assert.AreEqual(RegistrationStatus.Strengthened, registration.Registration);
        Assert.AreSame(original, registration.Effect);
        Assert.AreEqual(20.75M, manager.GetHealingReduction());
        Assert.AreEqual(4, original.RemainingDuration);
        Assert.AreSame(stronger.SourceCaster, original.SourceCaster);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
    }

    [TestMethod]
    public void GetHealingReduction_NonElementalEffects_ReturnsZero()
    {
        var manager = new ActiveEffectManager();

        manager.Register(CreateSupportStatModifierEffect(power: 10));
        manager.Register(CreateDamageOverTimeEffect(power: 15));

        Assert.AreEqual(0M, manager.GetHealingReduction());
    }

    [DataTestMethod]
    [DataRow(0.0)]
    [DataRow(0.25)]
    [DataRow(5.75)]
    [DataRow(125.5)]
    [DataRow(2147483647.75)]
    public void GetHealingReduction_FrozenPower_PreservesDecimalPrecisionWithoutClamping(double power)
    {
        var manager = new ActiveEffectManager();
        manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, (decimal)power));

        Assert.AreEqual((decimal)power, manager.GetHealingReduction());
    }

    [TestMethod]
    public void GetHealingReduction_FrozenWithOtherEffects_ReturnsOnlyFrozenPower()
    {
        var manager = new ActiveEffectManager();
        manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 5.75M));
        manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 6.25M));
        manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 7.5M));
        manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 8.25M));
        manager.Register(CreateSupportStatModifierEffect(20.25M));
        manager.Register(CreateDamageOverTimeEffect(12.5M));

        Assert.AreEqual(5.75M, manager.GetHealingReduction());
        Assert.AreEqual(6.25M, manager.GetIncomingDamageIncrease());
        Assert.AreEqual(7.5M, manager.GetOutgoingDamageDecrease());
    }

    [TestMethod]
    public void GetHealingReduction_AfterWeakerFrozenRegistration_RetainsPowerAndDuration()
    {
        var manager = new ActiveEffectManager();
        var original = CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 7.75M, duration: 3);
        manager.Register(original);
        manager.TickTurnBased();

        var weaker = CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 7.5M, duration: 5);
        var registration = manager.Register(weaker);

        Assert.AreEqual(RegistrationStatus.Retained, registration.Registration);
        Assert.AreSame(original, registration.Effect);
        Assert.AreEqual(7.75M, manager.GetHealingReduction());
        Assert.AreEqual(2, original.RemainingDuration);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
    }

    [TestMethod]
    public void GetHealingReduction_AfterEqualFrozenRegistration_RefreshesDurationWithoutStacking()
    {
        var manager = new ActiveEffectManager();
        var original = CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 5.75M, duration: 3);
        manager.Register(original);
        manager.TickTurnBased();

        var registration = manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 5.75M, duration: 4));

        Assert.AreEqual(RegistrationStatus.Refreshed, registration.Registration);
        Assert.AreSame(original, registration.Effect);
        Assert.AreEqual(5.75M, manager.GetHealingReduction());
        Assert.AreEqual(4, original.RemainingDuration);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
    }

    [TestMethod]
    public void GetHealingReduction_FrozenExpiresOnTurnTick_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var frozen = CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 5.25M, duration: 2);
        var blinded = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 3.75M, duration: 3);
        manager.Register(frozen);
        manager.Register(blinded);

        manager.TickTurnBased();

        Assert.AreEqual(5.25M, manager.GetHealingReduction());
        Assert.AreEqual(1, frozen.RemainingDuration);

        manager.TickTurnBased();

        Assert.AreEqual(0M, manager.GetHealingReduction());
        Assert.AreEqual(3.75M, manager.GetIncomingDamageIncrease());
        Assert.AreEqual(1, manager.ActiveEffects.Count);
        Assert.AreSame(blinded, manager.ActiveEffects[0]);
    }

    [TestMethod]
    public void GetHealingReduction_RoundBasedTick_DoesNotExpireFrozen()
    {
        var manager = new ActiveEffectManager();
        var frozen = CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 4.25M, duration: 1);
        manager.Register(frozen);
        manager.Register(CreateSupportStatModifierEffect(10.5M, duration: 1));

        manager.TickRoundBased(manager.CaptureRoundBasedEffects());

        Assert.AreEqual(4.25M, manager.GetHealingReduction());
        Assert.AreEqual(1, frozen.RemainingDuration);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
        Assert.AreSame(frozen, manager.ActiveEffects[0]);
    }

    [TestMethod]
    public void GetHealingReduction_AfterFrozenRemovalByIdentityKey_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 8.25M));
        manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 3.5M));

        manager.RemoveByIdentityKey(new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen));

        Assert.AreEqual(0M, manager.GetHealingReduction());
        Assert.AreEqual(3.5M, manager.GetOutgoingDamageDecrease());
    }

    [TestMethod]
    public void GetHealingReduction_ClearBySource_OnlyRemovesFrozenFromMatchingCaster()
    {
        var manager = new ActiveEffectManager();
        var frozen = CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 6.25M);
        var blinded = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 4.75M);
        manager.Register(frozen);
        manager.Register(blinded);

        manager.ClearBySource(Mock.Of<ITargetable>());

        Assert.AreEqual(6.25M, manager.GetHealingReduction());

        manager.ClearBySource(frozen.SourceCaster!);

        Assert.AreEqual(0M, manager.GetHealingReduction());
        Assert.AreEqual(4.75M, manager.GetIncomingDamageIncrease());
        Assert.AreEqual(1, manager.ActiveEffects.Count);
        Assert.AreSame(blinded, manager.ActiveEffects[0]);
    }

    [TestMethod]
    public void GetHealingReduction_AfterClearAll_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        manager.Register(CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 7.25M));
        manager.Register(CreateSupportStatModifierEffect(11.5M));

        manager.ClearAll();

        Assert.AreEqual(0M, manager.GetHealingReduction());
        Assert.AreEqual(0, manager.ActiveEffects.Count);
    }

    [TestMethod]
    public void GetHealingReduction_RepeatedQueries_DoNotMutateOrConsumeFrozen()
    {
        var manager = new ActiveEffectManager();
        var frozen = CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 3.75M, duration: 2);
        manager.Register(frozen);

        Assert.AreEqual(3.75M, manager.GetHealingReduction());
        Assert.AreEqual(3.75M, manager.GetHealingReduction());
        Assert.AreEqual(3.75M, manager.GetHealingReduction());

        Assert.AreEqual(3.75M, frozen.Power);
        Assert.AreEqual(2, frozen.RemainingDuration);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
    }
}