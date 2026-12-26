using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Combat.ActiveEffects;

[TestClass]
public class ActiveEffectTests
{
    private static ISkill GetTestSkill()
    {
        return new SupportSkill
        {
            Name = "TestSkill",
            Power = 10,
            Cooldown = 3,
            ElapsedTime = 6,
            Cost = 0,
            RequiredLevel = 1,
            TargetType = TargetType.Self,
            SkillCategory = SkillCategory.Support,
            StatAffected = StatType.Attack,
            SupportEffect = SupportEffectType.Boost
        };
    }

    // ---------------------------------------------------------------------------
    // A. Construction and initial state
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void Constructor_SetsEffectTypeAndIdentityKey()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        Assert.AreEqual(ActiveEffectType.SupportStatModifier, effect.EffectType);
        Assert.AreEqual(key, effect.EffectIdentityKey);
    }

    [TestMethod]
    public void Constructor_SetsPower()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 25.75M, 3);

        Assert.AreEqual(25.75M, effect.Power);
    }

    [TestMethod]
    public void Constructor_SetsDuration()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 5);

        Assert.AreEqual(5, effect.Duration);
    }

    [TestMethod]
    public void Constructor_InitializesRemainingDurationToDuration()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 4);

        Assert.AreEqual(4, effect.RemainingDuration);
    }

    [TestMethod]
    public void Constructor_AllowsNullSourceReferences()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        Assert.IsNull(effect.SourceCaster);
        Assert.IsNull(effect.SourceSkill);
        Assert.IsNull(effect.SourceRune);
    }

    [TestMethod]
    public void Constructor_PreservesProvidedSourceReferences()
    {
        var caster = Mock.Of<ITargetable>();
        var skill = GetTestSkill();
        var rune = Mock.Of<IRune>();
        var key = new SupportSkillEffectKey(skill);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            key,
            10,
            3,
            sourceCaster: caster,
            sourceSkill: skill,
            sourceRune: rune);

        Assert.AreSame(caster, effect.SourceCaster);
        Assert.AreSame(skill, effect.SourceSkill);
        Assert.AreSame(rune, effect.SourceRune);
    }

    [TestMethod]
    public void Constructor_RejectsInvalidEffectType()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());

        Assert.ThrowsException<ArgumentException>(
            () => new ActiveEffect((ActiveEffectType)999, key, 10, 3));
    }

    // ---------------------------------------------------------------------------
    // B. Duration validation
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void Constructor_RejectsNegativeDuration()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, -1));
    }

    [TestMethod]
    public void Constructor_RejectsNegativePower()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => new ActiveEffect(ActiveEffectType.SupportStatModifier, key, -0.25M, 3));
    }

    [TestMethod]
    public void Constructor_AllowsZeroRemainingDuration()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 0);

        Assert.AreEqual(0, effect.RemainingDuration);
    }

    [TestMethod]
    public void Constructor_AllowsZeroDurationBeforeRegistration()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 0);

        Assert.AreEqual(0, effect.Duration);
        Assert.AreEqual(0, effect.RemainingDuration);
    }

    [TestMethod]
    public void Constructor_RejectsNullIdentityKey()
    {
        Assert.ThrowsException<ArgumentNullException>(
            () => new ActiveEffect(
                ActiveEffectType.SupportStatModifier,
                null!,
                10,
                3));
    }

    // ---------------------------------------------------------------------------
    // C. Effect identity
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void EffectId_IsInitiallyUnassigned()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        Assert.AreEqual(0L, effect.EffectId);
    }

    [TestMethod]
    public void EffectId_CannotBeChangedAfterAssignment()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        effect.AssignEffectId(42);
        Assert.ThrowsException<InvalidOperationException>(
            () => effect.AssignEffectId(99));
        Assert.AreEqual(42L, effect.EffectId);
    }

    [TestMethod]
    public void EffectId_InvalidAssignmentDoesNotPreventValidAssignment()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier, key, 10, 3);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => effect.AssignEffectId(-1));

        effect.AssignEffectId(42);

        Assert.AreEqual(42L, effect.EffectId);
    }

    [TestMethod]
    public void EffectId_RejectsNonPositiveValue()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => effect.AssignEffectId(0));
    }

    // ---------------------------------------------------------------------------
    // D. Identity-key compatibility
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void SupportStatModifier_RequiresSupportSkillEffectKey()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        Assert.AreEqual(ActiveEffectType.SupportStatModifier, effect.EffectType);
        Assert.IsInstanceOfType(effect.EffectIdentityKey, typeof(SupportSkillEffectKey));
    }

    [TestMethod]
    public void SupportSkillEffectKey_RejectsNullSourceSkill()
    {
        Assert.ThrowsException<ArgumentNullException>(
            () => new SupportSkillEffectKey(null!));
    }

    [TestMethod]
    public void ElementalStatus_RequiresElementalStatusEffectKey()
    {
        var key = new ElementalStatusEffectKey(ElementalStatusEffectType.Charred);
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, key, 10, 3);

        Assert.AreEqual(ActiveEffectType.ElementalStatus, effect.EffectType);
        Assert.IsInstanceOfType(effect.EffectIdentityKey, typeof(ElementalStatusEffectKey));
    }

    [TestMethod]
    public void ElementalDamageOverTime_RequiresElementalDamageOverTimeEffectKey()
    {
        var key = new ElementalDamageOverTimeEffectKey(ElementType.Fire);
        var effect = new ActiveEffect(ActiveEffectType.ElementalDamageOverTime, key, 10, 3);

        Assert.AreEqual(ActiveEffectType.ElementalDamageOverTime, effect.EffectType);
        Assert.IsInstanceOfType(effect.EffectIdentityKey, typeof(ElementalDamageOverTimeEffectKey));
    }

    [TestMethod]
    public void ElementalDamageOverTime_DifferentElementsHaveDifferentIdentityKeys()
    {
        var fireKey = new ElementalDamageOverTimeEffectKey(ElementType.Fire);
        var iceKey = new ElementalDamageOverTimeEffectKey(ElementType.Ice);

        var fire = new ActiveEffect(
            ActiveEffectType.ElementalDamageOverTime, fireKey, 10, 3);

        var ice = new ActiveEffect(
            ActiveEffectType.ElementalDamageOverTime, iceKey, 10, 3);

        Assert.AreNotEqual(
            fire.EffectIdentityKey,
            ice.EffectIdentityKey);
    }

    [TestMethod]
    public void ElementalStatus_DifferentStatusesHaveDifferentIdentityKeys()
    {
        var charredKey = new ElementalStatusEffectKey(
            ElementalStatusEffectType.Charred);

        var shockedKey = new ElementalStatusEffectKey(
            ElementalStatusEffectType.Shocked);

        var charred = new ActiveEffect(
            ActiveEffectType.ElementalStatus, charredKey, 10, 3);

        var shocked = new ActiveEffect(
            ActiveEffectType.ElementalStatus, shockedKey, 10, 3);

        Assert.AreNotEqual(
            charred.EffectIdentityKey,
            shocked.EffectIdentityKey);
    }

    [TestMethod]
    public void Constructor_RejectsMismatchedEffectTypeAndIdentityKey()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());

        Assert.ThrowsException<ArgumentException>(
            () => new ActiveEffect(ActiveEffectType.ElementalStatus, key, 10, 3));
    }

    // ---------------------------------------------------------------------------
    // E. Source ownership
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void SourceCaster_PreservesOriginalReference()
    {
        var caster = Mock.Of<ITargetable>();
        var key = new SupportSkillEffectKey(GetTestSkill());

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            key,
            10,
            3,
            sourceCaster: caster);

        Assert.AreSame(caster, effect.SourceCaster);
    }

    [TestMethod]
    public void SourceSkill_PreservesOriginalReference()
    {
        var skill = GetTestSkill();
        var key = new SupportSkillEffectKey(skill);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            key,
            10,
            3,
            sourceSkill: skill);

        Assert.AreSame(skill, effect.SourceSkill);
    }

    [TestMethod]
    public void SourceInstance_PreservesOriginalReference()
    {
        var rune = Mock.Of<IRune>();
        var key = new SupportSkillEffectKey(GetTestSkill());

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            key,
            10,
            3,
            sourceRune: rune);

        Assert.AreSame(rune, effect.SourceRune);
    }

    [TestMethod]
    public void SourceReferences_AreNotRequired()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        Assert.IsNull(effect.SourceCaster);
        Assert.IsNull(effect.SourceSkill);
        Assert.IsNull(effect.SourceRune);
    }

    // ---------------------------------------------------------------------------
    // F. Controlled mutation
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void Power_CanBeUpdatedForApprovedRefresh()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        effect.Refresh(20.75M, 5);

        Assert.AreEqual(20.75M, effect.Power);
    }

    [TestMethod]
    public void Duration_CanBeUpdatedForApprovedRefresh()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        effect.Refresh(10, 7);

        Assert.AreEqual(7, effect.Duration);
    }

    [TestMethod]
    public void RemainingDuration_CanBeAdvancedByManager()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        effect.DecrementRemainingDuration();

        Assert.AreEqual(2, effect.RemainingDuration);
    }

    [TestMethod]
    public void SourceOwnership_RemainsUnchangedAfterMutation()
    {
        var caster = Mock.Of<ITargetable>();
        var skill = GetTestSkill();
        var key = new SupportSkillEffectKey(skill);

        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier,
            key,
            10,
            3,
            sourceCaster: caster,
            sourceSkill: skill);

        effect.Refresh(20, 5);

        Assert.AreSame(caster, effect.SourceCaster);
        Assert.AreSame(skill, effect.SourceSkill);
    }

    [TestMethod]
    public void EffectIdentity_RemainsUnchangedAfterMutation()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        effect.AssignEffectId(42);
        effect.Refresh(20, 5);

        Assert.AreEqual(42L, effect.EffectId);
        Assert.AreEqual(key, effect.EffectIdentityKey);
    }

    [TestMethod]
    public void Refresh_PreservesOriginalSourceInstance()
    {
        var rune = Mock.Of<IRune>();
        var key = new ElementalDamageOverTimeEffectKey(ElementType.Fire);

        var effect = new ActiveEffect(
            ActiveEffectType.ElementalDamageOverTime,
            key,
            10,
            3,
            sourceRune: rune);

        effect.Refresh(20, 5);

        Assert.AreSame(rune, effect.SourceRune);
    }

    [TestMethod]
    public void Refresh_ResetsRemainingDurationToNewDuration()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        effect.DecrementRemainingDuration();
        effect.DecrementRemainingDuration();
        effect.Refresh(15, 4);

        Assert.AreEqual(4, effect.RemainingDuration);
    }

    [TestMethod]
    public void Refresh_RejectsNegativePower()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => effect.Refresh(-0.25M, 3));
    }

    [TestMethod]
    public void Refresh_RejectsZeroDuration()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => effect.Refresh(10, 0));
    }

    [TestMethod]
    public void Refresh_RejectsNegativeDuration()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => effect.Refresh(10, -1));
    }

    [TestMethod]
    public void Refresh_InvalidValuesLeaveExistingEffectUnchanged()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(
            ActiveEffectType.SupportStatModifier, key, 10.25M, 3);
        effect.DecrementRemainingDuration();

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => effect.Refresh(-0.25M, 5));

        Assert.AreEqual(10.25M, effect.Power);
        Assert.AreEqual(3, effect.Duration);
        Assert.AreEqual(2, effect.RemainingDuration);

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => effect.Refresh(20.75M, 0));

        Assert.AreEqual(10.25M, effect.Power);
        Assert.AreEqual(3, effect.Duration);
        Assert.AreEqual(2, effect.RemainingDuration);
    }

    [TestMethod]
    public void DecrementRemainingDuration_ThrowsWhenExpired()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 1);

        effect.DecrementRemainingDuration(); // RemainingDuration becomes 0

        Assert.ThrowsException<InvalidOperationException>(
            () => effect.DecrementRemainingDuration());
        Assert.AreEqual(0, effect.RemainingDuration);
        Assert.AreEqual(1, effect.Duration);
    }

    [TestMethod]
    public void DecrementRemainingDuration_MultipleTimes()
    {
        var key = new SupportSkillEffectKey(GetTestSkill());
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, key, 10, 3);

        effect.DecrementRemainingDuration();
        Assert.AreEqual(2, effect.RemainingDuration);

        effect.DecrementRemainingDuration();
        Assert.AreEqual(1, effect.RemainingDuration);

        effect.DecrementRemainingDuration();
        Assert.AreEqual(0, effect.RemainingDuration);
    }

    // ---------------------------------------------------------------------------
    // Decimal power and identity-key regressions
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void Constructor_AllowsZeroPower()
    {
        var key = new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen);
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, key, 0M, 3);

        Assert.AreEqual(0M, effect.Power);
        Assert.AreEqual(3, effect.RemainingDuration);
    }

    [TestMethod]
    public void Constructor_AndRefresh_PreservePowerAboveIntMaxValue()
    {
        var key = new ElementalDamageOverTimeEffectKey(ElementType.Fire);
        var effect = new ActiveEffect(ActiveEffectType.ElementalDamageOverTime, key, 2147483647.75M, 3);

        Assert.AreEqual(2147483647.75M, effect.Power);

        effect.Refresh(decimal.MaxValue, 2);

        Assert.AreEqual(decimal.MaxValue, effect.Power);
        Assert.AreEqual(2, effect.Duration);
        Assert.AreEqual(2, effect.RemainingDuration);
    }

    [DataTestMethod]
    [DataRow(ActiveEffectType.SupportStatModifier, ActiveEffectType.ElementalStatus)]
    [DataRow(ActiveEffectType.SupportStatModifier, ActiveEffectType.ElementalDamageOverTime)]
    [DataRow(ActiveEffectType.ElementalStatus, ActiveEffectType.SupportStatModifier)]
    [DataRow(ActiveEffectType.ElementalStatus, ActiveEffectType.ElementalDamageOverTime)]
    [DataRow(ActiveEffectType.ElementalDamageOverTime, ActiveEffectType.SupportStatModifier)]
    [DataRow(ActiveEffectType.ElementalDamageOverTime, ActiveEffectType.ElementalStatus)]
    public void Constructor_RejectsEveryMismatchedEffectTypeAndKey(ActiveEffectType effectType, ActiveEffectType keyType)
    {
        ActiveEffectIdentityKey key = keyType switch
        {
            ActiveEffectType.SupportStatModifier => new SupportSkillEffectKey(GetTestSkill()),
            ActiveEffectType.ElementalStatus => new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen),
            ActiveEffectType.ElementalDamageOverTime => new ElementalDamageOverTimeEffectKey(ElementType.Fire),
            _ => throw new ArgumentOutOfRangeException(nameof(keyType))
        };

        Assert.ThrowsException<ArgumentException>(() => new ActiveEffect(effectType, key, 3.25M, 2));
    }

    [TestMethod]
    public void SupportSkillEffectKey_SameSkillInstance_HasEqualIdentityAndHashCode()
    {
        var skill = GetTestSkill();
        var first = new SupportSkillEffectKey(skill);
        var second = new SupportSkillEffectKey(skill);

        Assert.AreEqual(first, second);
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.AreSame(skill, first.SourceSkill);
        Assert.AreSame(skill, second.SourceSkill);
    }

    [TestMethod]
    public void SupportSkillEffectKey_DistinctIdenticalSkills_HaveDifferentIdentities()
    {
        var first = new SupportSkillEffectKey(GetTestSkill());
        var second = new SupportSkillEffectKey(GetTestSkill());

        Assert.AreNotSame(first.SourceSkill, second.SourceSkill);
        Assert.AreNotEqual(first, second);
        Assert.AreEqual(2, new HashSet<SupportSkillEffectKey> { first, second }.Count);
    }

    [TestMethod]
    public void ElementalEffectKeys_EqualValuesMatchButDifferentKeyTypesRemainDistinct()
    {
        ActiveEffectIdentityKey firstStatus = new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen);
        ActiveEffectIdentityKey secondStatus = new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen);
        ActiveEffectIdentityKey firstDot = new ElementalDamageOverTimeEffectKey(ElementType.Ice);
        ActiveEffectIdentityKey secondDot = new ElementalDamageOverTimeEffectKey(ElementType.Ice);

        Assert.AreEqual(firstStatus, secondStatus);
        Assert.AreEqual(firstStatus.GetHashCode(), secondStatus.GetHashCode());
        Assert.AreEqual(firstDot, secondDot);
        Assert.AreEqual(firstDot.GetHashCode(), secondDot.GetHashCode());
        Assert.AreNotEqual(firstStatus, firstDot);
    }

    [TestMethod]
    public void Refresh_ZeroPowerIsAllowedAndPreservesOwnership()
    {
        var caster = Mock.Of<ITargetable>();
        var rune = Mock.Of<IRune>();
        var skill = GetTestSkill();
        var key = new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen);
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, key, 3.75M, 2, caster, skill, rune);
        effect.AssignEffectId(42);
        effect.DecrementRemainingDuration();

        effect.Refresh(0M, 4);

        Assert.AreEqual(0M, effect.Power);
        Assert.AreEqual(4, effect.Duration);
        Assert.AreEqual(4, effect.RemainingDuration);
        Assert.AreSame(caster, effect.SourceCaster);
        Assert.AreSame(skill, effect.SourceSkill);
        Assert.AreSame(rune, effect.SourceRune);
        Assert.AreEqual(42L, effect.EffectId);
        Assert.AreSame(key, effect.EffectIdentityKey);
    }

    [TestMethod]
    public void Refresh_ExpiredEffect_ResetsRemainingDuration()
    {
        var key = new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen);
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, key, 4.25M, 1);
        effect.DecrementRemainingDuration();

        effect.Refresh(5.75M, 3);

        Assert.AreEqual(5.75M, effect.Power);
        Assert.AreEqual(3, effect.Duration);
        Assert.AreEqual(3, effect.RemainingDuration);
    }

    // ---------------------------------------------------------------------------
    // Strengthening — transfer ownership, preserve identity, validate atomically
    // ---------------------------------------------------------------------------

    [DataTestMethod]
    [DataRow(ActiveEffectType.ElementalStatus)]
    [DataRow(ActiveEffectType.ElementalDamageOverTime)]
    public void Strengthen_StrongerEffect_ReplacesPowerDurationAndOwnership(ActiveEffectType effectType)
    {
        ActiveEffectIdentityKey key = effectType == ActiveEffectType.ElementalStatus
            ? new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen)
            : new ElementalDamageOverTimeEffectKey(ElementType.Ice);
        ActiveEffectIdentityKey incomingKey = effectType == ActiveEffectType.ElementalStatus
            ? new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen)
            : new ElementalDamageOverTimeEffectKey(ElementType.Ice);
        var effect = new ActiveEffect(effectType, key, 4.25M, 3, Mock.Of<ITargetable>(), GetTestSkill(), Mock.Of<IRune>());
        effect.AssignEffectId(42);
        effect.DecrementRemainingDuration();

        var incomingCaster = Mock.Of<ITargetable>();
        var incomingSkill = GetTestSkill();
        var incomingRune = Mock.Of<IRune>();
        var stronger = new ActiveEffect(effectType, incomingKey, 4.75M, 5, incomingCaster, incomingSkill, incomingRune);

        effect.Strengthen(stronger);

        Assert.AreEqual(4.75M, effect.Power);
        Assert.AreEqual(5, effect.Duration);
        Assert.AreEqual(5, effect.RemainingDuration);
        Assert.AreSame(incomingCaster, effect.SourceCaster);
        Assert.AreSame(incomingSkill, effect.SourceSkill);
        Assert.AreSame(incomingRune, effect.SourceRune);
        Assert.AreEqual(effectType, effect.EffectType);
        Assert.AreSame(key, effect.EffectIdentityKey);
        Assert.AreEqual(42L, effect.EffectId);
        Assert.AreEqual(0L, stronger.EffectId);
        Assert.AreEqual(5, stronger.RemainingDuration);
    }

    [TestMethod]
    public void Strengthen_IncomingEffectHasNoSources_ClearsPreviousOwnership()
    {
        var key = new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen);
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, key, 4.25M, 3, Mock.Of<ITargetable>(), GetTestSkill(), Mock.Of<IRune>());
        var stronger = new ActiveEffect(ActiveEffectType.ElementalStatus, key, 5.75M, 4);

        effect.Strengthen(stronger);

        Assert.IsNull(effect.SourceCaster);
        Assert.IsNull(effect.SourceSkill);
        Assert.IsNull(effect.SourceRune);
        Assert.AreEqual(5.75M, effect.Power);
        Assert.AreEqual(4, effect.RemainingDuration);
    }

    [TestMethod]
    public void Strengthen_NullIncomingEffect_ThrowsWithoutMutation()
    {
        var key = new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen);
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, key, 4.25M, 3);
        effect.DecrementRemainingDuration();

        Assert.ThrowsException<ArgumentNullException>(() => effect.Strengthen(null!));

        Assert.AreEqual(4.25M, effect.Power);
        Assert.AreEqual(3, effect.Duration);
        Assert.AreEqual(2, effect.RemainingDuration);
    }

    [TestMethod]
    public void Strengthen_DifferentEffectType_ThrowsWithoutMutation()
    {
        var key = new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen);
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, key, 4.25M, 3);
        var stronger = new ActiveEffect(ActiveEffectType.ElementalDamageOverTime, new ElementalDamageOverTimeEffectKey(ElementType.Ice), 8.75M, 5);

        Assert.ThrowsException<ArgumentException>(() => effect.Strengthen(stronger));

        Assert.AreEqual(4.25M, effect.Power);
        Assert.AreEqual(3, effect.Duration);
        Assert.AreEqual(3, effect.RemainingDuration);
        Assert.AreSame(key, effect.EffectIdentityKey);
    }

    [TestMethod]
    public void Strengthen_DifferentIdentityKey_ThrowsWithoutMutation()
    {
        var key = new ElementalDamageOverTimeEffectKey(ElementType.Fire);
        var effect = new ActiveEffect(ActiveEffectType.ElementalDamageOverTime, key, 4.25M, 3);
        var stronger = new ActiveEffect(ActiveEffectType.ElementalDamageOverTime, new ElementalDamageOverTimeEffectKey(ElementType.Ice), 8.75M, 5);

        Assert.ThrowsException<ArgumentException>(() => effect.Strengthen(stronger));

        Assert.AreEqual(4.25M, effect.Power);
        Assert.AreEqual(3, effect.Duration);
        Assert.AreEqual(3, effect.RemainingDuration);
        Assert.AreSame(key, effect.EffectIdentityKey);
    }

    [DataTestMethod]
    [DataRow(4.0)]
    [DataRow(4.25)]
    public void Strengthen_EqualOrWeakerPower_ThrowsWithoutMutation(double incomingPower)
    {
        var key = new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen);
        var caster = Mock.Of<ITargetable>();
        var skill = GetTestSkill();
        var rune = Mock.Of<IRune>();
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, key, 4.25M, 3, caster, skill, rune);
        effect.AssignEffectId(42);
        effect.DecrementRemainingDuration();
        var incoming = new ActiveEffect(ActiveEffectType.ElementalStatus, key, (decimal)incomingPower, 5, Mock.Of<ITargetable>(), GetTestSkill(), Mock.Of<IRune>());

        Assert.ThrowsException<ArgumentException>(() => effect.Strengthen(incoming));

        Assert.AreEqual(4.25M, effect.Power);
        Assert.AreEqual(3, effect.Duration);
        Assert.AreEqual(2, effect.RemainingDuration);
        Assert.AreSame(caster, effect.SourceCaster);
        Assert.AreSame(skill, effect.SourceSkill);
        Assert.AreSame(rune, effect.SourceRune);
        Assert.AreEqual(42L, effect.EffectId);
    }

    [TestMethod]
    public void Strengthen_StrongerEffectWithZeroDuration_ThrowsWithoutChangingExistingEffect()
    {
        var key = new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen);
        var caster = Mock.Of<ITargetable>();
        var skill = GetTestSkill();
        var rune = Mock.Of<IRune>();
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, key, 4.25M, 3, caster, skill, rune);
        effect.AssignEffectId(42);
        effect.DecrementRemainingDuration();
        var stronger = new ActiveEffect(ActiveEffectType.ElementalStatus, key, 8.75M, 0, Mock.Of<ITargetable>(), GetTestSkill(), Mock.Of<IRune>());

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => effect.Strengthen(stronger));

        Assert.AreEqual(4.25M, effect.Power);
        Assert.AreEqual(3, effect.Duration);
        Assert.AreEqual(2, effect.RemainingDuration);
        Assert.AreSame(caster, effect.SourceCaster);
        Assert.AreSame(skill, effect.SourceSkill);
        Assert.AreSame(rune, effect.SourceRune);
        Assert.AreEqual(42L, effect.EffectId);
    }

    [TestMethod]
    public void DecrementRemainingDuration_InitiallyZeroDuration_ThrowsWithoutGoingNegative()
    {
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen), 4.25M, 0);

        Assert.ThrowsException<InvalidOperationException>(effect.DecrementRemainingDuration);

        Assert.AreEqual(0, effect.RemainingDuration);
        Assert.AreEqual(0, effect.Duration);
    }
}