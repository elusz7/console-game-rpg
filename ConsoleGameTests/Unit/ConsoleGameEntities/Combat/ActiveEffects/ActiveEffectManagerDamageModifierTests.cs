using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Combat.ActiveEffects;

[TestClass]
public class ActiveEffectManagerDamageModifierTests
{
    // ---------------------------------------------------------------------------
    // Test setup and helpers
    // ---------------------------------------------------------------------------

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
            Power = 10, // The applied effect power is tracked separately.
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

    // ---------------------------------------------------------------------------
    // GetIncomingDamageIncrease() — Blinded
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void GetIncomingDamageIncrease_NoActiveEffects_ReturnsZero()
    {
        var manager = new ActiveEffectManager();

        var increase = manager.GetIncomingDamageIncrease();

        Assert.AreEqual(0M, increase);
    }

    [TestMethod]
    public void GetIncomingDamageIncrease_BlindedActive_ReturnsPower()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 5);
        manager.Register(effect);

        var increase = manager.GetIncomingDamageIncrease();

        Assert.AreEqual(5M, increase);
    }

    [TestMethod]
    public void GetIncomingDamageIncrease_NoBlindedEffect_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var charred = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 5);
        var shocked = CreateElementalStatusEffect(ElementalStatusEffectType.Shocked, 4);
        var frozen = CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 3);
        manager.Register(charred);
        manager.Register(shocked);
        manager.Register(frozen);

        var increase = manager.GetIncomingDamageIncrease();

        Assert.AreEqual(0M, increase);
    }

    [TestMethod]
    public void GetIncomingDamageIncrease_CorruptedEffect_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 5);
        manager.Register(effect);

        var increase = manager.GetIncomingDamageIncrease();

        Assert.AreEqual(0M, increase);
    }

    [TestMethod]
    public void GetIncomingDamageIncrease_OtherEffectTypes_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var supportEffect = CreateSupportStatModifierEffect(10);
        var dotEffect = CreateDamageOverTimeEffect(8);
        manager.Register(supportEffect);
        manager.Register(dotEffect);

        var increase = manager.GetIncomingDamageIncrease();

        Assert.AreEqual(0M, increase);
    }

    [TestMethod]
    public void GetIncomingDamageIncrease_AfterBlindedRemoval_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 5);
        var result = manager.Register(effect);
        var effectId = result.Effect.EffectId;

        Assert.AreEqual(5M, manager.GetIncomingDamageIncrease());

        manager.RemoveById(effectId);

        Assert.AreEqual(0M, manager.GetIncomingDamageIncrease());
    }

    [TestMethod]
    public void GetIncomingDamageIncrease_AfterClearAll_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var blinded = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 5);
        var charred = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 3);
        manager.Register(blinded);
        manager.Register(charred);

        manager.ClearAll();

        Assert.AreEqual(0M, manager.GetIncomingDamageIncrease());
    }

    [TestMethod]
    public void GetIncomingDamageIncrease_AfterStrongerBlindedRefresh_ReturnsUpdatedPower()
    {
        var manager = new ActiveEffectManager();

        var original = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 3);
        manager.Register(original);

        var stronger = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 7);
        manager.Register(stronger);

        var increase = manager.GetIncomingDamageIncrease();

        Assert.AreEqual(7M, increase);
    }

    [TestMethod]
    public void GetIncomingDamageIncrease_AfterWeakerBlindedRegistration_ReturnsExistingPower()
    {
        var manager = new ActiveEffectManager();

        var stronger = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 7);
        manager.Register(stronger);

        var weaker = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 3);
        manager.Register(weaker);

        var increase = manager.GetIncomingDamageIncrease();

        Assert.AreEqual(7M, increase);
    }

    // ---------------------------------------------------------------------------
    // GetOutgoingDamageDecrease() — Corrupted
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void GetOutgoingDamageDecrease_NoActiveEffects_ReturnsZero()
    {
        var manager = new ActiveEffectManager();

        var decrease = manager.GetOutgoingDamageDecrease();

        Assert.AreEqual(0M, decrease);
    }

    [TestMethod]
    public void GetOutgoingDamageDecrease_CorruptedActive_ReturnsPower()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 5);
        manager.Register(effect);

        var decrease = manager.GetOutgoingDamageDecrease();

        Assert.AreEqual(5M, decrease);
    }

    [TestMethod]
    public void GetOutgoingDamageDecrease_NoCorruptedEffect_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var charred = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 5);
        var shocked = CreateElementalStatusEffect(ElementalStatusEffectType.Shocked, 4);
        var frozen = CreateElementalStatusEffect(ElementalStatusEffectType.Frozen, 3);
        manager.Register(charred);
        manager.Register(shocked);
        manager.Register(frozen);

        var decrease = manager.GetOutgoingDamageDecrease();

        Assert.AreEqual(0M, decrease);
    }

    [TestMethod]
    public void GetOutgoingDamageDecrease_BlindedEffect_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 5);
        manager.Register(effect);

        var decrease = manager.GetOutgoingDamageDecrease();

        Assert.AreEqual(0M, decrease);
    }

    [TestMethod]
    public void GetOutgoingDamageDecrease_OtherEffectTypes_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var supportEffect = CreateSupportStatModifierEffect(10);
        var dotEffect = CreateDamageOverTimeEffect(8);
        manager.Register(supportEffect);
        manager.Register(dotEffect);

        var decrease = manager.GetOutgoingDamageDecrease();

        Assert.AreEqual(0M, decrease);
    }

    [TestMethod]
    public void GetOutgoingDamageDecrease_AfterCorruptedRemoval_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var effect = CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 5);
        var result = manager.Register(effect);
        var effectId = result.Effect.EffectId;

        Assert.AreEqual(5M, manager.GetOutgoingDamageDecrease());

        manager.RemoveById(effectId);

        Assert.AreEqual(0M, manager.GetOutgoingDamageDecrease());
    }

    [TestMethod]
    public void GetOutgoingDamageDecrease_AfterClearAll_ReturnsZero()
    {
        var manager = new ActiveEffectManager();
        var corrupted = CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 5);
        var charred = CreateElementalStatusEffect(ElementalStatusEffectType.Charred, 3);
        manager.Register(corrupted);
        manager.Register(charred);

        manager.ClearAll();

        Assert.AreEqual(0M, manager.GetOutgoingDamageDecrease());
    }

    [TestMethod]
    public void GetOutgoingDamageDecrease_AfterStrongerCorruptedRefresh_ReturnsUpdatedPower()
    {
        var manager = new ActiveEffectManager();

        var original = CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 3);
        manager.Register(original);

        var stronger = CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 7);
        manager.Register(stronger);

        var decrease = manager.GetOutgoingDamageDecrease();

        Assert.AreEqual(7M, decrease);
    }

    [TestMethod]
    public void GetOutgoingDamageDecrease_AfterWeakerCorruptedRegistration_ReturnsExistingPower()
    {
        var manager = new ActiveEffectManager();

        var stronger = CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 7);
        manager.Register(stronger);

        var weaker = CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 3);
        manager.Register(weaker);

        var decrease = manager.GetOutgoingDamageDecrease();

        Assert.AreEqual(7M, decrease);
    }

    // ---------------------------------------------------------------------------
    // Fractional damage modifiers and effect lifecycle
    // ---------------------------------------------------------------------------

    private static decimal GetDamageModifier(ActiveEffectManager manager, ElementalStatusEffectType status)
    {
        return status switch
        {
            ElementalStatusEffectType.Blinded => manager.GetIncomingDamageIncrease(),
            ElementalStatusEffectType.Corrupted => manager.GetOutgoingDamageDecrease(),
            _ => throw new ArgumentOutOfRangeException(nameof(status))
        };
    }

    [DataTestMethod]
    [DataRow(ElementalStatusEffectType.Blinded, 0.0)]
    [DataRow(ElementalStatusEffectType.Blinded, 0.25)]
    [DataRow(ElementalStatusEffectType.Blinded, 5.75)]
    [DataRow(ElementalStatusEffectType.Corrupted, 0.0)]
    [DataRow(ElementalStatusEffectType.Corrupted, 0.25)]
    [DataRow(ElementalStatusEffectType.Corrupted, 5.75)]
    public void GetDamageModifier_FractionalStatusPower_PreservesPrecision(ElementalStatusEffectType status, double power)
    {
        var manager = new ActiveEffectManager();
        manager.Register(CreateElementalStatusEffect(status, (decimal)power));

        Assert.AreEqual((decimal)power, GetDamageModifier(manager, status));
    }

    [TestMethod]
    public void GetDamageModifiers_BlindedAndCorruptedCoexist_ApplyIndependently()
    {
        var manager = new ActiveEffectManager();
        var blinded = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 4.25M);
        var corrupted = CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 2.75M);

        manager.Register(blinded);
        manager.Register(corrupted);

        Assert.AreEqual(4.25M, manager.GetIncomingDamageIncrease());
        Assert.AreEqual(2.75M, manager.GetOutgoingDamageDecrease());

        manager.RemoveById(blinded.EffectId);

        Assert.AreEqual(0M, manager.GetIncomingDamageIncrease());
        Assert.AreEqual(2.75M, manager.GetOutgoingDamageDecrease());
    }

    [DataTestMethod]
    [DataRow(ElementalStatusEffectType.Blinded)]
    [DataRow(ElementalStatusEffectType.Corrupted)]
    public void GetDamageModifier_StrongerFractionalEffect_ReplacesPowerWithoutStacking(ElementalStatusEffectType status)
    {
        var manager = new ActiveEffectManager();
        var original = CreateElementalStatusEffect(status, 3.25M);
        var stronger = CreateElementalStatusEffect(status, 7.5M, duration: 4);
        manager.Register(original);

        var registration = manager.Register(stronger);

        Assert.AreEqual(RegistrationStatus.Strengthened, registration.Registration);
        Assert.AreSame(original, registration.Effect);
        Assert.AreEqual(7.5M, GetDamageModifier(manager, status));
        Assert.AreEqual(4, original.RemainingDuration);
        Assert.AreSame(stronger.SourceCaster, original.SourceCaster);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
    }

    [DataTestMethod]
    [DataRow(ElementalStatusEffectType.Blinded)]
    [DataRow(ElementalStatusEffectType.Corrupted)]
    public void GetDamageModifier_WeakerFractionalEffect_RetainsPowerAndDuration(ElementalStatusEffectType status)
    {
        var manager = new ActiveEffectManager();
        var original = CreateElementalStatusEffect(status, 7.5M, duration: 3);
        manager.Register(original);
        manager.TickTurnBased();

        var weaker = CreateElementalStatusEffect(status, 7.25M, duration: 5);
        var registration = manager.Register(weaker);

        Assert.AreEqual(RegistrationStatus.Retained, registration.Registration);
        Assert.AreEqual(7.5M, GetDamageModifier(manager, status));
        Assert.AreEqual(2, original.RemainingDuration);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
    }

    [DataTestMethod]
    [DataRow(ElementalStatusEffectType.Blinded)]
    [DataRow(ElementalStatusEffectType.Corrupted)]
    public void GetDamageModifier_EqualFractionalEffect_RefreshesDurationWithoutStacking(ElementalStatusEffectType status)
    {
        var manager = new ActiveEffectManager();
        var original = CreateElementalStatusEffect(status, 5.75M, duration: 3);
        manager.Register(original);
        manager.TickTurnBased();

        var registration = manager.Register(CreateElementalStatusEffect(status, 5.75M, duration: 4));

        Assert.AreEqual(RegistrationStatus.Refreshed, registration.Registration);
        Assert.AreSame(original, registration.Effect);
        Assert.AreEqual(5.75M, GetDamageModifier(manager, status));
        Assert.AreEqual(4, original.RemainingDuration);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
    }

    [TestMethod]
    public void GetDamageModifiers_StatusExpiration_UpdatesEachModifierIndependently()
    {
        var manager = new ActiveEffectManager();
        var blinded = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 5.25M, duration: 1);
        var corrupted = CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 2.75M, duration: 2);
        manager.Register(blinded);
        manager.Register(corrupted);

        manager.TickTurnBased();

        Assert.AreEqual(0M, manager.GetIncomingDamageIncrease());
        Assert.AreEqual(2.75M, manager.GetOutgoingDamageDecrease());
        Assert.AreEqual(1, corrupted.RemainingDuration);

        manager.TickTurnBased();

        Assert.AreEqual(0M, manager.GetIncomingDamageIncrease());
        Assert.AreEqual(0M, manager.GetOutgoingDamageDecrease());
        Assert.AreEqual(0, manager.ActiveEffects.Count);
    }

    [TestMethod]
    public void GetDamageModifiers_RoundBasedTick_DoesNotExpireElementalStatuses()
    {
        var manager = new ActiveEffectManager();
        var blinded = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 4.25M, duration: 1);
        var corrupted = CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 3.5M, duration: 1);
        var support = CreateSupportStatModifierEffect(20.5M, duration: 1);
        manager.Register(blinded);
        manager.Register(corrupted);
        manager.Register(support);

        manager.TickRoundBased(manager.CaptureRoundBasedEffects());

        Assert.AreEqual(4.25M, manager.GetIncomingDamageIncrease());
        Assert.AreEqual(3.5M, manager.GetOutgoingDamageDecrease());
        Assert.AreEqual(1, blinded.RemainingDuration);
        Assert.AreEqual(1, corrupted.RemainingDuration);
        Assert.AreEqual(2, manager.ActiveEffects.Count);
    }

    [TestMethod]
    public void GetDamageModifiers_ClearBySource_PreservesOtherCastersModifier()
    {
        var manager = new ActiveEffectManager();
        var blinded = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 5.25M);
        var corrupted = CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 3.75M);
        manager.Register(blinded);
        manager.Register(corrupted);

        manager.ClearBySource(blinded.SourceCaster!);

        Assert.AreEqual(0M, manager.GetIncomingDamageIncrease());
        Assert.AreEqual(3.75M, manager.GetOutgoingDamageDecrease());
        Assert.AreSame(corrupted, manager.ActiveEffects.Single());
    }

    [TestMethod]
    public void GetDamageModifiers_FractionalUnrelatedEffects_DoNotAffectModifiers()
    {
        var manager = new ActiveEffectManager();
        foreach (var status in Enum.GetValues<ElementalStatusEffectType>()
                     .Where(s => s != ElementalStatusEffectType.Blinded && s != ElementalStatusEffectType.Corrupted))
        {
            manager.Register(CreateElementalStatusEffect(status, 15.5M));
        }

        manager.Register(CreateSupportStatModifierEffect(20.25M));
        manager.Register(CreateDamageOverTimeEffect(7.75M));

        Assert.AreEqual(0M, manager.GetIncomingDamageIncrease());
        Assert.AreEqual(0M, manager.GetOutgoingDamageDecrease());
    }

    [DataTestMethod]
    [DataRow(ElementalStatusEffectType.Blinded)]
    [DataRow(ElementalStatusEffectType.Corrupted)]
    public void GetDamageModifier_PowerAboveIntMaxValue_IsNotTruncatedOrClamped(ElementalStatusEffectType status)
    {
        var manager = new ActiveEffectManager();
        const decimal power = 2147483647.75M;
        manager.Register(CreateElementalStatusEffect(status, power));

        Assert.AreEqual(power, GetDamageModifier(manager, status));
    }

    [TestMethod]
    public void GetDamageModifiers_QueriesDoNotMutateOrConsumeEffects()
    {
        var manager = new ActiveEffectManager();
        var blinded = CreateElementalStatusEffect(ElementalStatusEffectType.Blinded, 2.75M);
        var corrupted = CreateElementalStatusEffect(ElementalStatusEffectType.Corrupted, 3.25M);
        manager.Register(blinded);
        manager.Register(corrupted);

        for (var i = 0; i < 3; i++)
        {
            Assert.AreEqual(2.75M, manager.GetIncomingDamageIncrease());
            Assert.AreEqual(3.25M, manager.GetOutgoingDamageDecrease());
        }

        Assert.AreEqual(3, blinded.RemainingDuration);
        Assert.AreEqual(3, corrupted.RemainingDuration);
        Assert.AreEqual(2, manager.ActiveEffects.Count);
    }
}