using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Combat.ActiveEffects;

[TestClass]
public class ActiveEffectManagerDoTTickTests
{
    private static ActiveEffect CreateDamageOverTimeEffect(
        ElementType element,
        decimal power,
        int duration,
        ITargetable? sourceCaster = null,
        IRune? sourceRune = null,
        ISkill? sourceSkill = null)
    {
        var key = new ElementalDamageOverTimeEffectKey(element);
        return new ActiveEffect(
            ActiveEffectType.ElementalDamageOverTime,
            key,
            power,
            duration,
            sourceCaster: sourceCaster,
            sourceRune: sourceRune,
            sourceSkill: sourceSkill);
    }

    // ---------------------------------------------------------------------------
    // ProcessDoTTicks — duration and expiration
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ProcessDoTTicks_DurationThree_ProcessesThreeTicksAndExpires()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>();
        target.Setup(t => t.ApplyElementalDamage(It.IsAny<decimal>(), It.IsAny<ElementType>()))
            .Returns(new DoTEffectResult(5, 5, ElementType.Fire, false));

        var effect = CreateDamageOverTimeEffect(ElementType.Fire, 5, 3);
        manager.Register(effect);

        // Tick 1
        var result1 = manager.ProcessDoTTicks(target.Object);
        Assert.AreEqual(1, result1.EffectResults.Count);
        Assert.AreEqual<int?>(3, result1.EffectResults[0].RemainingDurationBefore);
        Assert.AreEqual<int?>(2, result1.EffectResults[0].RemainingDurationAfter);
        Assert.AreEqual<long?>(effect.EffectId, result1.EffectResults[0].EffectId);
        Assert.AreEqual(1, result1.ProcessedEffects.Count);
        Assert.AreEqual(0, result1.ExpiredEffects.Count);
        Assert.AreEqual(2, effect.RemainingDuration);
        Assert.AreEqual(1, manager.ActiveEffects.Count);

        // Tick 2
        var result2 = manager.ProcessDoTTicks(target.Object);
        Assert.AreEqual(1, result2.EffectResults.Count);
        Assert.AreEqual<int?>(2, result2.EffectResults[0].RemainingDurationBefore);
        Assert.AreEqual<int?>(1, result2.EffectResults[0].RemainingDurationAfter);
        Assert.AreEqual<long?>(effect.EffectId, result2.EffectResults[0].EffectId);
        Assert.AreEqual(1, result2.ProcessedEffects.Count);
        Assert.AreEqual(0, result2.ExpiredEffects.Count);
        Assert.AreEqual(1, effect.RemainingDuration);
        Assert.AreEqual(1, manager.ActiveEffects.Count);

        // Tick 3 — expires
        var result3 = manager.ProcessDoTTicks(target.Object);
        Assert.AreEqual(1, result3.EffectResults.Count);
        Assert.AreEqual<int?>(1, result3.EffectResults[0].RemainingDurationBefore);
        Assert.AreEqual<int?>(0, result3.EffectResults[0].RemainingDurationAfter);
        Assert.AreEqual<long?>(effect.EffectId, result3.EffectResults[0].EffectId);
        Assert.AreEqual(1, result3.ProcessedEffects.Count);
        Assert.AreEqual(1, result3.ExpiredEffects.Count);
        Assert.AreSame(effect, result3.ExpiredEffects[0]);
        Assert.AreEqual(0, effect.RemainingDuration);
        Assert.AreEqual(0, manager.ActiveEffects.Count);

        var result4 = manager.ProcessDoTTicks(target.Object);
        Assert.AreEqual(0, result4.TickCount);
        target.Verify(t => t.ApplyElementalDamage(5M, ElementType.Fire), Times.Exactly(3));
    }

    // ---------------------------------------------------------------------------
    // ProcessDoTTicks — newly registered effects are not ticked
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ProcessDoTTicks_DoesNotTickNewlyRegisteredEffect()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>();

        var effect1 = CreateDamageOverTimeEffect(ElementType.Fire, 5, 3);
        var effect2 = CreateDamageOverTimeEffect(ElementType.Ice, 8, 3);

        target.Setup(t => t.ApplyElementalDamage(It.IsAny<decimal>(), It.IsAny<ElementType>()))
            .Callback<decimal, ElementType>((_, _) => manager.Register(effect2))
            .Returns((decimal damage, ElementType element) =>
                new DoTEffectResult(damage, (int)damage, element, false));

        manager.Register(effect1);

        var result = manager.ProcessDoTTicks(target.Object);

        Assert.AreEqual(1, result.ProcessedEffects.Count);
        Assert.AreSame(effect1, result.ProcessedEffects[0]);
        Assert.AreEqual(2, manager.ActiveEffects.Count);
        Assert.AreEqual(3, effect2.RemainingDuration);
        target.Verify(t => t.ApplyElementalDamage(5M, ElementType.Fire), Times.Once);
        target.Verify(t => t.ApplyElementalDamage(It.IsAny<decimal>(), ElementType.Ice), Times.Never);
    }

    // ---------------------------------------------------------------------------
    // TickTurnBased — does not decrement DoT effects
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void TickTurnBased_DoesNotDecrementDoT()
    {
        var manager = new ActiveEffectManager();

        var dotEffect = CreateDamageOverTimeEffect(ElementType.Fire, 5, 3);
        manager.Register(dotEffect);

        var result = manager.TickTurnBased();

        Assert.AreEqual(0, result.ProcessedEffects.Count);
        Assert.AreEqual(0, result.ExpiredEffects.Count);
        Assert.AreEqual(3, dotEffect.RemainingDuration);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
    }

    // ---------------------------------------------------------------------------
    // ProcessDoTTicks — decrements duration after processed tick
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ProcessDoTTicks_DecrementsDurationAfterProcessedTick()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>();
        target.Setup(t => t.ApplyElementalDamage(It.IsAny<decimal>(), It.IsAny<ElementType>()))
            .Returns(new DoTEffectResult(10, 10, ElementType.Fire, false));

        var effect = CreateDamageOverTimeEffect(ElementType.Fire, 10, 5);
        manager.Register(effect);
        Assert.AreEqual(5, effect.RemainingDuration);

        var result = manager.ProcessDoTTicks(target.Object);

        Assert.AreEqual(1, result.ProcessedEffects.Count);
        Assert.AreEqual(4, effect.RemainingDuration);
        Assert.AreEqual(0, result.ExpiredEffects.Count);
    }

    // ---------------------------------------------------------------------------
    // ProcessDoTTicks — zero damage still consumes duration
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ProcessDoTTicks_ZeroDamageStillConsumesDuration()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>();
        target.Setup(t => t.ApplyElementalDamage(It.IsAny<decimal>(), It.IsAny<ElementType>()))
            .Returns(new DoTEffectResult(0, 0, ElementType.Fire, false));

        var effect = CreateDamageOverTimeEffect(ElementType.Fire, 0, 2);
        manager.Register(effect);

        var result1 = manager.ProcessDoTTicks(target.Object);
        Assert.AreEqual(1, result1.EffectResults.Count);
        Assert.AreEqual(0M, result1.EffectResults[0].InitialDamage);
        Assert.AreEqual(1, effect.RemainingDuration);

        var result2 = manager.ProcessDoTTicks(target.Object);
        Assert.AreEqual(1, result2.ExpiredEffects.Count);
        Assert.AreEqual(0, effect.RemainingDuration);
        Assert.AreEqual(0, manager.ActiveEffects.Count);

        target.Verify(
            t => t.ApplyElementalDamage(0, ElementType.Fire),
            Times.Exactly(2));
    }

    // ---------------------------------------------------------------------------
    // ProcessDoTTicks — target dies stops processing subsequent effects
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ProcessDoTTicks_TargetDies_StopsProcessingSubsequentEffects()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>();

        target.SetupSequence(t => t.ApplyElementalDamage(It.IsAny<decimal>(), It.IsAny<ElementType>()))
            .Returns(new DoTEffectResult(5, 5, ElementType.Fire, false))
            .Returns(new DoTEffectResult(8, 8, ElementType.Ice, true));

        var fireEffect = CreateDamageOverTimeEffect(ElementType.Fire, 5, 5);
        var iceEffect = CreateDamageOverTimeEffect(ElementType.Ice, 8, 5);
        var natureEffect = CreateDamageOverTimeEffect(ElementType.Nature, 3, 4);

        manager.Register(fireEffect);
        manager.Register(iceEffect);
        manager.Register(natureEffect);

        var result = manager.ProcessDoTTicks(target.Object);

        // Only the first two effects are processed; the second kills the target.
        Assert.AreEqual(2, result.EffectResults.Count);
        Assert.AreEqual(2, result.ProcessedEffects.Count);
        Assert.AreSame(fireEffect, result.ProcessedEffects[0]);
        Assert.AreSame(iceEffect, result.ProcessedEffects[1]);
        Assert.IsTrue(result.EffectResults[1].TargetDied);
        Assert.IsTrue(result.TargetDied);
        Assert.AreSame(result.EffectResults[1], result.LethalTick);

        // Both processed effects consume one duration tick.
        Assert.AreEqual(4, fireEffect.RemainingDuration);
        Assert.AreEqual(4, iceEffect.RemainingDuration);

        // The third effect is untouched.
        Assert.AreEqual(4, natureEffect.RemainingDuration);
        Assert.AreEqual(3, manager.ActiveEffects.Count);

        target.Verify(
            t => t.ApplyElementalDamage(It.IsAny<decimal>(), It.IsAny<ElementType>()),
            Times.Exactly(2));
    }

    // ---------------------------------------------------------------------------
    // ProcessDoTTicks — uses current (strengthened) power
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ProcessDoTTicks_UsesStrengthenedEffectPower()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>();
        var capturedDamage = 0M;
        var capturedElement = ElementType.Fire;
        target.Setup(t => t.ApplyElementalDamage(It.IsAny<decimal>(), It.IsAny<ElementType>()))
            .Returns((decimal damage, ElementType element) =>
            {
                capturedDamage = damage;
                capturedElement = element;
                return new DoTEffectResult(damage, (int)damage, element, false);
            });

        var sourceCaster = Mock.Of<ITargetable>();
        var effect = CreateDamageOverTimeEffect(ElementType.Fire, 10, 5, sourceCaster: sourceCaster);
        manager.Register(effect);

        // Strengthen the effect to a higher power
        var strongerEffect = CreateDamageOverTimeEffect(ElementType.Fire, 20, 5, sourceCaster: sourceCaster);
        var updateResult = manager.Register(strongerEffect);
        Assert.AreEqual(RegistrationStatus.Strengthened, updateResult.Registration);

        var result = manager.ProcessDoTTicks(target.Object);

        // The tick should use the current (strengthened) power of 20
        Assert.AreEqual(20M, capturedDamage);
        Assert.AreEqual(ElementType.Fire, capturedElement);
        Assert.AreEqual(1, result.EffectResults.Count);
        Assert.AreEqual(20M, result.EffectResults[0].InitialDamage);
    }

    // ---------------------------------------------------------------------------
    // ProcessDoTTicks — Blinded status does not increase DoT damage
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ProcessDoTTicks_BlindedDoesNotIncreaseDamage()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>();
        var capturedDamage = 0M;
        target.Setup(t => t.ApplyElementalDamage(It.IsAny<decimal>(), It.IsAny<ElementType>()))
            .Returns((decimal damage, ElementType element) =>
            {
                capturedDamage = damage;
                return new DoTEffectResult(damage, (int)damage, element, false);
            });

        var effect = CreateDamageOverTimeEffect(ElementType.Fire, 10, 3);
        manager.Register(effect);

        // Add a Blinded status effect to the same manager
        var blindedKey = new ElementalStatusEffectKey(ElementalStatusEffectType.Blinded);
        var blindedEffect = new ActiveEffect(
            ActiveEffectType.ElementalStatus,
            blindedKey,
            5,
            3);
        manager.Register(blindedEffect);

        var result = manager.ProcessDoTTicks(target.Object);

        // ProcessDoTTicks passes effect.Power directly; Blinded does not increase it
        Assert.AreEqual(10M, capturedDamage);
        Assert.AreEqual(1, result.EffectResults.Count);

        Assert.AreEqual(2, manager.ActiveEffects.Count);
        Assert.AreEqual(3, blindedEffect.RemainingDuration);
        Assert.IsTrue(manager.ActiveEffects.Contains(blindedEffect));
    }

    // ---------------------------------------------------------------------------
    // ProcessDoTTicks — stronger refresh replaces source
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ProcessDoTTicks_StrongerRefresh_UsesNewSource()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>();
        target.Setup(t => t.ApplyElementalDamage(It.IsAny<decimal>(), It.IsAny<ElementType>()))
            .Returns(new DoTEffectResult(20, 20, ElementType.Fire, false));

        var originalCaster = Mock.Of<ITargetable>();
        var originalRune = Mock.Of<IRune>();
        var originalSkill = Mock.Of<ISkill>();

        var effect = CreateDamageOverTimeEffect(
            ElementType.Fire, 10, 3,
            sourceCaster: originalCaster,
            sourceRune: originalRune, sourceSkill: originalSkill);
        manager.Register(effect);

        // Apply a stronger refresh from a different source
        var newCaster = Mock.Of<ITargetable>();
        var newRune = Mock.Of<IRune>();
        var newSkill = Mock.Of<ISkill>();
        var strongerEffect = CreateDamageOverTimeEffect(
            ElementType.Fire, 20, 5,
            sourceCaster: newCaster,
            sourceRune: newRune, sourceSkill: newSkill);
        var updateResult = manager.Register(strongerEffect);
        Assert.AreEqual(RegistrationStatus.Strengthened, updateResult.Registration);

        // Strengthening retains the effect identity but replaces its ownership.
        Assert.AreSame(effect, updateResult.Effect);
        Assert.AreSame(newCaster, effect.SourceCaster);
        Assert.AreSame(newRune, effect.SourceRune);
        Assert.AreSame(newSkill, effect.SourceSkill);
        Assert.AreEqual(20M, effect.Power);
        Assert.AreEqual(5, effect.RemainingDuration);

        var result = manager.ProcessDoTTicks(target.Object);
        Assert.AreEqual(1, result.ProcessedEffects.Count);
        Assert.AreSame(effect, result.ProcessedEffects[0]);
        Assert.AreSame(newCaster, result.EffectResults[0].SourceCaster);
        Assert.AreSame(newRune, result.EffectResults[0].SourceRune);
        Assert.AreSame(newSkill, result.EffectResults[0].SourceSkill);
        Assert.AreEqual<long?>(effect.EffectId, result.EffectResults[0].EffectId);
    }

    [TestMethod]
    public void ProcessDoTTicks_TargetThrows_DoesNotConsumeCurrentEffectDuration()
    {
        // Arrange
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>();

        var effect = CreateDamageOverTimeEffect(
            ElementType.Fire,
            10,
            3);

        manager.Register(effect);

        target
            .Setup(t => t.ApplyElementalDamage(
                10,
                ElementType.Fire))
            .Throws(new InvalidOperationException(
                "Simulated DoT failure."));

        var originalDuration = effect.RemainingDuration;

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => manager.ProcessDoTTicks(target.Object));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Simulated DoT failure");

        Assert.AreEqual(originalDuration, effect.RemainingDuration);

        Assert.AreEqual(1, manager.ActiveEffects.Count);
        Assert.AreSame(effect, manager.ActiveEffects[0]);

        target.Verify(
            t => t.ApplyElementalDamage(10, ElementType.Fire),
            Times.Once);
    }

    [TestMethod]
    public void ProcessDoTTicks_SecondEffectThrows_PreservesEarlierSuccessfulTick()
    {
        // Arrange
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>();

        var fireEffect = CreateDamageOverTimeEffect(
            ElementType.Fire,
            10,
            3);

        var iceEffect = CreateDamageOverTimeEffect(
            ElementType.Ice,
            20,
            4);

        manager.Register(fireEffect);
        manager.Register(iceEffect);

        target
            .Setup(t => t.ApplyElementalDamage(
                10,
                ElementType.Fire))
            .Returns(new DoTEffectResult(
                10,
                10,
                ElementType.Fire,
                false));

        target
            .Setup(t => t.ApplyElementalDamage(
                20,
                ElementType.Ice))
            .Throws(new InvalidOperationException(
                "Second DoT failed."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => manager.ProcessDoTTicks(target.Object));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Second DoT failed");

        // First effect completed its tick.
        Assert.AreEqual(2, fireEffect.RemainingDuration);

        // Second effect threw before its duration was decremented.
        Assert.AreEqual(4, iceEffect.RemainingDuration);

        // Neither effect expired or was removed.
        Assert.AreEqual(2, manager.ActiveEffects.Count);

        Assert.AreSame(fireEffect, manager.ActiveEffects[0]);
        Assert.AreSame(iceEffect, manager.ActiveEffects[1]);

        target.Verify(
            t => t.ApplyElementalDamage(10, ElementType.Fire),
            Times.Once);

        target.Verify(
            t => t.ApplyElementalDamage(20, ElementType.Ice),
            Times.Once);
    }

    // ---------------------------------------------------------------------------
    // Decimal damage, ownership, lifecycle and result accounting
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ProcessDoTTicks_NullTarget_ThrowsArgumentNullException()
    {
        var manager = new ActiveEffectManager();

        Assert.ThrowsException<ArgumentNullException>(() => manager.ProcessDoTTicks(null!));
    }

    [TestMethod]
    public void ProcessDoTTicks_NoEffects_ReturnsEmptyResults()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>(MockBehavior.Strict);

        var result = manager.ProcessDoTTicks(target.Object);

        Assert.AreEqual(0, result.TickCount);
        Assert.AreEqual(0, result.ProcessedEffects.Count);
        Assert.AreEqual(0, result.ExpiredEffects.Count);
        Assert.AreEqual(0M, result.TotalInitialDamage);
        Assert.AreEqual(0M, result.TotalMitigatedDamage);
        Assert.AreEqual(0L, result.TotalFinalDamage);
        Assert.IsFalse(result.TargetDied);
        Assert.IsNull(result.LethalTick);
        target.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void ProcessDoTTicks_FractionalPower_PassesExactDecimalAndPreservesDamageResult()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>(MockBehavior.Strict);
        var effect = CreateDamageOverTimeEffect(ElementType.Fire, 7.75M, 2);
        manager.Register(effect);
        target.Setup(t => t.ApplyElementalDamage(7.75M, ElementType.Fire))
            .Returns(new DoTEffectResult(7.75M, 6, ElementType.Fire, false)
            {
                MitigatedDamage = 5.75M,
                TargetHealthBefore = 20,
                TargetHealthAfter = 14
            });

        var result = manager.ProcessDoTTicks(target.Object);
        var tick = result.EffectResults[0];

        Assert.AreEqual(7.75M, tick.InitialDamage);
        Assert.AreEqual(5.75M, tick.MitigatedDamage);
        Assert.AreEqual(6, tick.FinalDamage);
        Assert.AreEqual(2M, tick.DamagePrevented);
        Assert.AreEqual(0.25M, tick.RoundingAdjustment);
        Assert.AreEqual<int?>(20, tick.TargetHealthBefore);
        Assert.AreEqual<int?>(14, tick.TargetHealthAfter);
        Assert.AreEqual(1, effect.RemainingDuration);
        target.Verify(t => t.ApplyElementalDamage(7.75M, ElementType.Fire), Times.Once);
    }

    [TestMethod]
    public void ProcessDoTTicks_FullyMitigatedPositivePower_ConsumesDurationAndReportsPrevention()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>();
        var effect = CreateDamageOverTimeEffect(ElementType.Ice, 4.5M, 1);
        manager.Register(effect);
        target.Setup(t => t.ApplyElementalDamage(4.5M, ElementType.Ice))
            .Returns(new DoTEffectResult(4.5M, 0, ElementType.Ice, false)
            {
                MitigatedDamage = 0M,
                TargetHealthBefore = 10,
                TargetHealthAfter = 10
            });

        var result = manager.ProcessDoTTicks(target.Object);

        Assert.AreEqual(1, result.TickCount);
        Assert.AreEqual(0, result.DamagingTicks);
        Assert.AreEqual(1, result.ZeroDamageTicks);
        Assert.AreEqual(4.5M, result.TotalDamagePrevented);
        Assert.AreEqual(0L, result.TotalActualHealthRemoved);
        Assert.AreEqual(0, effect.RemainingDuration);
        Assert.AreSame(effect, result.ExpiredEffects[0]);
        Assert.AreEqual(0, manager.ActiveEffects.Count);
    }

    [TestMethod]
    public void ProcessDoTTicks_OnlyStatusesAndSupportEffects_DoesNotTickThem()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>(MockBehavior.Strict);
        var status = new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen), 3.25M, 2);
        var skill = new SupportSkill { StatAffected = StatType.Attack, SupportEffect = SupportEffectType.Boost };
        var support = new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill), 5.75M, 3, sourceSkill: skill);
        manager.Register(status);
        manager.Register(support);

        var result = manager.ProcessDoTTicks(target.Object);

        Assert.AreEqual(0, result.TickCount);
        Assert.AreEqual(0, result.ProcessedEffects.Count);
        Assert.AreEqual(0, result.ExpiredEffects.Count);
        Assert.AreEqual(2, status.RemainingDuration);
        Assert.AreEqual(3, support.RemainingDuration);
        Assert.AreEqual(2, manager.ActiveEffects.Count);
        target.VerifyNoOtherCalls();
    }

    [TestMethod]
    public void TickRoundBased_DoesNotDecrementDoT()
    {
        var manager = new ActiveEffectManager();
        var dot = CreateDamageOverTimeEffect(ElementType.Fire, 4.25M, 1);
        var skill = new SupportSkill { StatAffected = StatType.Attack, SupportEffect = SupportEffectType.Boost };
        var support = new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill), 5.75M, 1, sourceSkill: skill);
        manager.Register(dot);
        manager.Register(support);

        var result = manager.TickRoundBased(manager.CaptureRoundBasedEffects());

        Assert.AreEqual(1, result.ProcessedEffects.Count);
        Assert.AreSame(support, result.ExpiredEffects[0]);
        Assert.AreEqual(1, dot.RemainingDuration);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
        Assert.AreSame(dot, manager.ActiveEffects[0]);
    }

    [TestMethod]
    public void ProcessDoTTicks_EarlierTickRemovesLaterEffect_SkipsRemovedEffect()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>(MockBehavior.Strict);
        var fire = CreateDamageOverTimeEffect(ElementType.Fire, 3.25M, 2);
        var ice = CreateDamageOverTimeEffect(ElementType.Ice, 4.5M, 3);
        manager.Register(fire);
        manager.Register(ice);
        target.Setup(t => t.ApplyElementalDamage(3.25M, ElementType.Fire))
            .Callback(() => manager.RemoveById(ice.EffectId))
            .Returns(new DoTEffectResult(3.25M, 3, ElementType.Fire, false) { MitigatedDamage = 3.25M });

        var result = manager.ProcessDoTTicks(target.Object);

        Assert.AreEqual(1, result.TickCount);
        Assert.AreSame(fire, result.ProcessedEffects[0]);
        Assert.AreEqual(0, result.ExpiredEffects.Count);
        Assert.AreEqual(3, ice.RemainingDuration);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
        target.Verify(t => t.ApplyElementalDamage(It.IsAny<decimal>(), ElementType.Ice), Times.Never);
    }

    [TestMethod]
    public void ProcessDoTTicks_RemovedEffectReplacedWithSameIdentity_DefersReplacement()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>(MockBehavior.Strict);
        var fire = CreateDamageOverTimeEffect(ElementType.Fire, 3.25M, 2);
        var original = CreateDamageOverTimeEffect(ElementType.Ice, 4.5M, 3);
        var replacement = CreateDamageOverTimeEffect(ElementType.Ice, 9.75M, 4);
        manager.Register(fire);
        manager.Register(original);
        target.Setup(t => t.ApplyElementalDamage(3.25M, ElementType.Fire))
            .Callback(() =>
            {
                manager.RemoveById(original.EffectId);
                manager.Register(replacement);
            })
            .Returns(new DoTEffectResult(3.25M, 3, ElementType.Fire, false) { MitigatedDamage = 3.25M });

        var result = manager.ProcessDoTTicks(target.Object);

        Assert.AreEqual(1, result.TickCount);
        Assert.AreEqual(3, original.RemainingDuration);
        Assert.AreEqual(4, replacement.RemainingDuration);
        Assert.AreNotEqual(original.EffectId, replacement.EffectId);
        Assert.AreSame(replacement, manager.GetByIdentityKey(replacement.EffectIdentityKey));
        target.Verify(t => t.ApplyElementalDamage(It.IsAny<decimal>(), ElementType.Ice), Times.Never);
    }

    [TestMethod]
    public void ProcessDoTTicks_EqualPowerRefresh_RetainsOriginalOwnership()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>();
        var originalCaster = Mock.Of<ITargetable>();
        var originalRune = Mock.Of<IRune>();
        var originalSkill = Mock.Of<ISkill>();
        var effect = CreateDamageOverTimeEffect(ElementType.Fire, 5.75M, 2, originalCaster, originalRune, originalSkill);
        manager.Register(effect);

        var refresh = CreateDamageOverTimeEffect(ElementType.Fire, 5.75M, 4, Mock.Of<ITargetable>(), Mock.Of<IRune>(), Mock.Of<ISkill>());
        var registration = manager.Register(refresh);
        target.Setup(t => t.ApplyElementalDamage(5.75M, ElementType.Fire))
            .Returns(new DoTEffectResult(5.75M, 6, ElementType.Fire, false) { MitigatedDamage = 5.75M });

        var result = manager.ProcessDoTTicks(target.Object);
        var tick = result.EffectResults[0];

        Assert.AreEqual(RegistrationStatus.Refreshed, registration.Registration);
        Assert.AreSame(effect, registration.Effect);
        Assert.AreSame(originalCaster, tick.SourceCaster);
        Assert.AreSame(originalRune, tick.SourceRune);
        Assert.AreSame(originalSkill, tick.SourceSkill);
        Assert.AreEqual<int?>(4, tick.RemainingDurationBefore);
        Assert.AreEqual<int?>(3, tick.RemainingDurationAfter);
    }

    [TestMethod]
    public void ProcessDoTTicks_WeakerEffectRejected_UsesOriginalFractionalPowerAndSource()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>(MockBehavior.Strict);
        var caster = Mock.Of<ITargetable>();
        var effect = CreateDamageOverTimeEffect(ElementType.Fire, 5.75M, 2, caster);
        manager.Register(effect);
        var registration = manager.Register(CreateDamageOverTimeEffect(ElementType.Fire, 5.5M, 5, Mock.Of<ITargetable>()));
        target.Setup(t => t.ApplyElementalDamage(5.75M, ElementType.Fire))
            .Returns(new DoTEffectResult(5.75M, 6, ElementType.Fire, false) { MitigatedDamage = 5.75M });

        var result = manager.ProcessDoTTicks(target.Object);

        Assert.AreEqual(RegistrationStatus.RejectedWeaker, registration.Registration);
        Assert.AreSame(effect, registration.Effect);
        Assert.AreSame(caster, result.EffectResults[0].SourceCaster);
        Assert.AreEqual(5.75M, result.EffectResults[0].InitialDamage);
        Assert.AreEqual<int?>(2, result.EffectResults[0].RemainingDurationBefore);
        Assert.AreEqual<int?>(1, result.EffectResults[0].RemainingDurationAfter);
        Assert.AreEqual(1, manager.ActiveEffects.Count);
    }

    [TestMethod]
    public void ProcessDoTTicks_OwnershipChangesDuringDamageResolution_ReportsPreResolutionOwnership()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>(MockBehavior.Strict);
        var originalCaster = Mock.Of<ITargetable>();
        var originalRune = Mock.Of<IRune>();
        var originalSkill = Mock.Of<ISkill>();
        var effect = CreateDamageOverTimeEffect(ElementType.Fire, 4.25M, 3, originalCaster, originalRune, originalSkill);
        var stronger = CreateDamageOverTimeEffect(ElementType.Fire, 7.75M, 5, Mock.Of<ITargetable>(), Mock.Of<IRune>(), Mock.Of<ISkill>());
        manager.Register(effect);
        target.Setup(t => t.ApplyElementalDamage(4.25M, ElementType.Fire))
            .Callback(() => manager.Register(stronger))
            .Returns(new DoTEffectResult(4.25M, 4, ElementType.Fire, false) { MitigatedDamage = 4.25M });

        var result = manager.ProcessDoTTicks(target.Object);
        var tick = result.EffectResults[0];

        Assert.AreEqual<long?>(effect.EffectId, tick.EffectId);
        Assert.AreSame(originalCaster, tick.SourceCaster);
        Assert.AreSame(originalRune, tick.SourceRune);
        Assert.AreSame(originalSkill, tick.SourceSkill);
        Assert.AreEqual<int?>(3, tick.RemainingDurationBefore);
        Assert.AreEqual<int?>(4, tick.RemainingDurationAfter);
        Assert.AreEqual(7.75M, effect.Power);
        Assert.AreSame(stronger.SourceCaster, effect.SourceCaster);
        Assert.AreEqual(4, effect.RemainingDuration);
    }

    [TestMethod]
    public void ProcessDoTTicks_LethalFinalTick_ExpiresEffectAndSkipsLaterTicks()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>(MockBehavior.Strict);
        var fire = CreateDamageOverTimeEffect(ElementType.Fire, 8.5M, 1);
        var ice = CreateDamageOverTimeEffect(ElementType.Ice, 3.25M, 2);
        manager.Register(fire);
        manager.Register(ice);
        target.Setup(t => t.ApplyElementalDamage(8.5M, ElementType.Fire))
            .Returns(new DoTEffectResult(8.5M, 9, ElementType.Fire, true)
            {
                MitigatedDamage = 8.5M,
                TargetHealthBefore = 4,
                TargetHealthAfter = -5
            });

        var result = manager.ProcessDoTTicks(target.Object);

        Assert.AreEqual(1, result.TickCount);
        Assert.IsTrue(result.TargetDied);
        Assert.AreSame(result.EffectResults[0], result.LethalTick);
        Assert.AreSame(fire, result.ExpiredEffects[0]);
        Assert.AreEqual(0, fire.RemainingDuration);
        Assert.AreEqual(2, ice.RemainingDuration);
        Assert.AreEqual(4L, result.TotalActualHealthRemoved);
        Assert.AreEqual(5L, result.TotalOverkill);
        Assert.AreSame(ice, manager.ActiveEffects[0]);
        target.Verify(t => t.ApplyElementalDamage(It.IsAny<decimal>(), ElementType.Ice), Times.Never);
    }

    [TestMethod]
    public void ProcessDoTTicks_BossPhaseTransitionWithoutDeath_ContinuesProcessing()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>(MockBehavior.Strict);
        manager.Register(CreateDamageOverTimeEffect(ElementType.Fire, 5M, 2));
        manager.Register(CreateDamageOverTimeEffect(ElementType.Ice, 2M, 2));
        target.Setup(t => t.ApplyElementalDamage(5M, ElementType.Fire))
            .Returns(new DoTEffectResult(5M, 5, ElementType.Fire, false)
            {
                TargetHealthBefore = 3,
                TargetHealthAfter = 20,
                BossPhaseBefore = 1,
                BossPhaseAfter = 2
            });
        target.Setup(t => t.ApplyElementalDamage(2M, ElementType.Ice))
            .Returns(new DoTEffectResult(2M, 2, ElementType.Ice, false)
            {
                TargetHealthBefore = 20,
                TargetHealthAfter = 18,
                BossPhaseBefore = 2,
                BossPhaseAfter = 2
            });

        var result = manager.ProcessDoTTicks(target.Object);

        Assert.AreEqual(2, result.TickCount);
        Assert.IsTrue(result.EffectResults[0].BossPhaseTransitioned);
        Assert.AreEqual<int?>(1, result.EffectResults[0].BossPhaseBefore);
        Assert.AreEqual<int?>(2, result.EffectResults[0].BossPhaseAfter);
        Assert.IsFalse(result.EffectResults[1].BossPhaseTransitioned);
        Assert.IsFalse(result.TargetDied);
        Assert.IsNull(result.LethalTick);
    }

    [TestMethod]
    public void ProcessDoTTicks_MixedDamageResults_AggregatesMitigationRoundingAndHealthAccounting()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>(MockBehavior.Strict);
        manager.Register(CreateDamageOverTimeEffect(ElementType.Fire, 6.25M, 1));
        manager.Register(CreateDamageOverTimeEffect(ElementType.Ice, 4.5M, 2));
        manager.Register(CreateDamageOverTimeEffect(ElementType.Nature, 5M, 1));

        target.Setup(t => t.ApplyElementalDamage(6.25M, ElementType.Fire))
            .Returns(new DoTEffectResult(6.25M, 4, ElementType.Fire, false)
            {
                MitigatedDamage = 3.75M, TargetHealthBefore = 9, TargetHealthAfter = 5
            });
        target.Setup(t => t.ApplyElementalDamage(4.5M, ElementType.Ice))
            .Returns(new DoTEffectResult(4.5M, 0, ElementType.Ice, false)
            {
                MitigatedDamage = 0M, TargetHealthBefore = 5, TargetHealthAfter = 5
            });
        target.Setup(t => t.ApplyElementalDamage(5M, ElementType.Nature))
            .Returns(new DoTEffectResult(5M, 8, ElementType.Nature, true)
            {
                MitigatedDamage = 7.5M, TargetHealthBefore = 5, TargetHealthAfter = -3
            });

        var result = manager.ProcessDoTTicks(target.Object);

        Assert.AreEqual(3, result.TickCount);
        Assert.AreEqual(2, result.DamagingTicks);
        Assert.AreEqual(1, result.ZeroDamageTicks);
        Assert.AreEqual(15.75M, result.TotalInitialDamage);
        Assert.AreEqual(11.25M, result.TotalMitigatedDamage);
        Assert.AreEqual(12L, result.TotalFinalDamage);
        Assert.AreEqual(7M, result.TotalDamagePrevented);
        Assert.AreEqual(2.5M, result.TotalDamageAmplified);
        Assert.AreEqual(0.75M, result.TotalRoundingAdjustment);
        Assert.AreEqual(9L, result.TotalActualHealthRemoved);
        Assert.AreEqual(3L, result.TotalOverkill);
        Assert.IsTrue(result.HasCompleteHealthAccounting);
        Assert.IsTrue(result.TargetDied);
        Assert.AreSame(result.EffectResults[2], result.LethalTick);
        Assert.AreEqual(2, result.ExpiredEffects.Count);
    }

    [TestMethod]
    public void ProcessDoTTicks_MissingHealthAccounting_ReportsIncompleteAccounting()
    {
        var manager = new ActiveEffectManager();
        var target = new Mock<ITargetable>();
        manager.Register(CreateDamageOverTimeEffect(ElementType.Fire, 4M, 1));
        manager.Register(CreateDamageOverTimeEffect(ElementType.Ice, 3M, 1));
        target.Setup(t => t.ApplyElementalDamage(4M, ElementType.Fire))
            .Returns(new DoTEffectResult(4M, 4, ElementType.Fire, false)
            {
                TargetHealthBefore = 10, TargetHealthAfter = 6
            });
        target.Setup(t => t.ApplyElementalDamage(3M, ElementType.Ice))
            .Returns(new DoTEffectResult(3M, 3, ElementType.Ice, false));

        var result = manager.ProcessDoTTicks(target.Object);

        Assert.IsFalse(result.HasCompleteHealthAccounting);
        Assert.IsTrue(result.EffectResults[0].HasHealthAccounting);
        Assert.IsFalse(result.EffectResults[1].HasHealthAccounting);
        Assert.AreEqual(7L, result.TotalFinalDamage);
        Assert.AreEqual(4L, result.TotalActualHealthRemoved);
        Assert.AreEqual(0L, result.TotalOverkill);
    }
}