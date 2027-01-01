using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Skills;

[TestClass]
public class SupportSkillTests
{
    private static SupportSkill GetBasicSupportSkill()
    {
        return new SupportSkill
        {
            Name = "Inspire",
            Power = 10,
            Duration = 2,
            Cooldown = 3,
            ElapsedTime = 6,
            Cost = 0,
            RequiredLevel = 1,
            StatAffected = StatType.Attack,
            SupportEffect = SupportEffectType.Boost,
            SkillCategory = SkillCategory.Support,
            TargetType = TargetType.Self
        };
    }

    private static Player CreatePlayer(int resource = 20)
    {
        return new Player
        {
            Name = "Test Player",
            Level = 2,
            MaxHealth = 100,
            CurrentHealth = 50,
            Archetype = new Archetype(resource)
            {
                AttackBonus = 25M
            }
        };
    }

    private static Monster CreateMonster()
    {
        return new Monster
        {
            Name = "Test Monster",
            Level = 1,
            MaxHealth = 100,
            CurrentHealth = 50,
            AttackPower = 25M
        };
    }

    private sealed class ThrowingPlayer : Player
    {
        public override void Heal(decimal regainedHealth)
        {
            throw new InvalidOperationException(
                "Simulated healing failure.");
        }
    }

    private sealed class ThrowingMonster : Monster
    {
        public override void Heal(decimal regainedHealth)
        {
            throw new InvalidOperationException(
                "Simulated healing failure.");
        }
    }

    [TestMethod]
    public void Activate_SelfBoostsStat()
    {
        var skill = GetBasicSupportSkill();
        var player = CreatePlayer();
        var original = player.GetStat(StatType.Attack);

        var result = skill.Activate(player);

        Assert.AreEqual(original + 2.5M, player.GetStat(StatType.Attack));
        Assert.AreEqual(25M, player.GetBaseStat(StatType.Attack));
        Assert.AreEqual(2.5M, result.SupportResults.Single().AppliedPower);
        Assert.AreEqual(2.5M, player.ActiveEffectManager.ActiveEffects.Single().Power);
    }

    [TestMethod]
    public void Activate_FailsIfOnCooldown()
    {
        var skill = GetBasicSupportSkill();
        var player = CreatePlayer();
        skill.Activate(player); // Use it once
        Assert.ThrowsException<SkillCooldownException>(() => skill.Activate(player));
    }

    [TestMethod]
    public void UpdateElapsedTime_AdvancesCooldownButDoesNotExpireEffect()
    {
        var skill = GetBasicSupportSkill();
        var player = CreatePlayer();
        skill.Activate(player);

        // Cooldowns and active effect durations advance independently.
        skill.UpdateElapsedTime();
        skill.UpdateElapsedTime();

        Assert.AreEqual(2, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
        Assert.AreEqual(2, player.ActiveEffectManager.ActiveEffects.Single().RemainingDuration);

        player.ActiveEffectManager.TickRoundBased(player.ActiveEffectManager.CaptureRoundBasedEffects());
        player.ActiveEffectManager.TickRoundBased(player.ActiveEffectManager.CaptureRoundBasedEffects());

        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(25M, player.GetStat(StatType.Attack));
        skill.UpdateElapsedTime();
        Assert.IsFalse(skill.IsOnCooldown);
    }

    [TestMethod]
    public void Activate_DoesNotStackOnSameTarget()
    {
        var skill = GetBasicSupportSkill();
        var player = CreatePlayer();

        skill.Activate(player);
        skill.ElapsedTime = 6;
        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(player));
    }

    [TestMethod]
    public void Activate_NullCaster_ThrowsArgumentNullException()
    {
        // Arrange
        var skill = GetBasicSupportSkill();
        var originalElapsedTime = skill.ElapsedTime;

        // Act
        Assert.ThrowsException<ArgumentNullException>(
            () => skill.Activate(null!));

        // Assert
        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
    }

    [TestMethod]
    public void Activate_NegativePower_DoesNotConsumeResources()
    {
        // Arrange
        var skill = GetBasicSupportSkill();
        skill.Power = -10;
        skill.Cost = 5;

        var player = CreatePlayer();

        var originalResource = player.Archetype.CurrentResource;
        var originalElapsedTime = skill.ElapsedTime;
        var originalActionCount = player.ActionItems.Count;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => skill.Activate(player));

        // Assert
        Assert.AreEqual(
            originalResource,
            player.Archetype.CurrentResource);

        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(originalActionCount, player.ActionItems.Count);
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void Activate_ZeroDuration_DoesNotConsumeResources()
    {
        // Arrange
        var skill = GetBasicSupportSkill();
        skill.Duration = 0;
        skill.Cost = 5;

        var player = CreatePlayer();

        var originalResource = player.Archetype.CurrentResource;
        var originalElapsedTime = skill.ElapsedTime;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => skill.Activate(player));

        // Assert
        Assert.AreEqual(
            originalResource,
            player.Archetype.CurrentResource);

        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(0, player.ActionItems.Count);
    }

    [DataTestMethod]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(10)]
    public void Activate_DurationNotLessThanCooldown_ThrowsConfigurationException(
        int duration)
    {
        // Arrange
        var skill = GetBasicSupportSkill();
        skill.Duration = duration;
        skill.Cost = 5;

        var player = CreatePlayer();

        var originalResource = player.Archetype.CurrentResource;
        var originalElapsedTime = skill.ElapsedTime;

        // Act
        Assert.ThrowsException<InvalidSkillConfigurationException>(
            () => skill.Activate(player));

        // Assert
        Assert.AreEqual(
            originalResource,
            player.Archetype.CurrentResource);

        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void Activate_HealingWithZeroDuration_Succeeds()
    {
        // Arrange
        var skill = GetBasicSupportSkill();
        skill.StatAffected = StatType.Health;
        skill.Duration = 0;
        skill.Cost = 5;

        var player = CreatePlayer();
        player.MaxHealth = 125;

        var originalResource = player.Archetype.CurrentResource;
        var originalHealth = player.CurrentHealth;

        // Act
        var result = skill.Activate(player);

        // Assert
        Assert.IsNotNull(result);
        Assert.AreEqual(12.5M, result.TotalRequestedHealing);
        Assert.AreEqual(13L, result.TotalHealingRestored);
        Assert.AreEqual(0.5M, result.TotalHealingRoundingAdjustment);
        Assert.IsTrue(result.HasSupportResults);
        Assert.IsFalse(result.HasAttackResults);

        Assert.AreEqual(
            originalHealth + 13,
            player.CurrentHealth);

        Assert.AreEqual(
            originalResource - skill.Cost,
            player.Archetype.CurrentResource);

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);

        // Healing is immediate, not a timed effect.
        Assert.AreEqual(
            0,
            player.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void Activate_EffectApplicationThrows_RefundsResources()
    {
        // Arrange
        var skill = GetBasicSupportSkill();
        skill.StatAffected = StatType.Health;
        skill.Duration = 0;
        skill.Cost = 5;

        var player = new ThrowingPlayer
        {
            Name = "Test Player",
            Level = 2,
            MaxHealth = 100,
            CurrentHealth = 50,
            Archetype = new Archetype(20)
        };

        var originalResource = player.Archetype.CurrentResource;
        var originalElapsedTime = skill.ElapsedTime;
        var originalActionCount = player.ActionItems.Count;

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => skill.Activate(player));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Simulated healing failure");

        Assert.AreEqual(
            originalResource,
            player.Archetype.CurrentResource);

        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(originalActionCount, player.ActionItems.Count);
        Assert.AreEqual(50, player.CurrentHealth);
    }

    [TestMethod]
    public void Activate_DuplicateEffect_RefundsResourcesAndPreservesCooldown()
    {
        // Arrange
        var skill = GetBasicSupportSkill();
        skill.Cost = 5;

        var player = CreatePlayer();

        // First activation applies the effect.
        skill.Activate(player);

        Assert.AreEqual(15, player.Archetype.CurrentResource);
        Assert.AreEqual(1, player.ActiveEffectManager.ActiveEffects.Count);

        // Make the skill available again before the effect expires.
        skill.ElapsedTime = 6;

        var originalResource = player.Archetype.CurrentResource;
        var originalElapsedTime = skill.ElapsedTime;
        var originalEffectCount =
            player.ActiveEffectManager.ActiveEffects.Count;

        // Act
        Assert.ThrowsException<InvalidTargetException>(
            () => skill.Activate(player));

        // Assert
        Assert.AreEqual(
            originalResource,
            player.Archetype.CurrentResource);

        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);

        Assert.AreEqual(
            originalEffectCount,
            player.ActiveEffectManager.ActiveEffects.Count);

        // The effect remains active but does not stack.
        Assert.AreEqual(
            1,
            player.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void Activate_PartialMultiTargetFailure_ConsumesResourcesAndResetsCooldown()
    {
        var skill = GetBasicSupportSkill();
        skill.TargetType = TargetType.AllEnemies;
        skill.SupportEffect = SupportEffectType.Reduce;
        skill.Cost = 5;
        var player = CreatePlayer();
        var firstMonster = CreateMonster();
        var secondMonster = new ThrowingStatMonster
        {
            Name = "Throwing monster",
            Level = 1,
            CurrentHealth = 50,
            MaxHealth = 100,
            AttackPower = 25M
        };

        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => skill.Activate(player, multipleEnemies: [firstMonster, secondMonster]));

        StringAssert.Contains(exception.Message, "Simulated stat failure");
        Assert.AreEqual(22.5M, firstMonster.GetStat(StatType.Attack));
        Assert.AreEqual(2.5M, firstMonster.ActiveEffectManager.ActiveEffects.Single().Power);
        Assert.AreEqual(0, secondMonster.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(15, player.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
    }

    private sealed class ThrowingStatMonster : Monster
    {
        public override decimal GetStat(StatType stat)
        {
            if (stat == StatType.Attack)
                throw new InvalidOperationException("Simulated stat failure.");
            return base.GetStat(stat);
        }
    }

    [TestMethod]
    public void UpdateElapsedTime_IntMaxValue_DoesNotOverflow()
    {
        // Arrange
        var skill = GetBasicSupportSkill();
        skill.ElapsedTime = int.MaxValue;

        // Act
        skill.UpdateElapsedTime();

        // Assert
        Assert.AreEqual(int.MaxValue, skill.ElapsedTime);
        Assert.IsFalse(skill.IsOnCooldown);
    }

    private static SupportSkill CreateHealingSkill(TargetType targetType = TargetType.Self)
    {
        var skill = GetBasicSupportSkill();
        skill.StatAffected = StatType.Health;
        skill.Duration = 0;
        skill.Cost = 5;
        skill.TargetType = targetType;
        return skill;
    }

    private static void SetFrozen(ITargetable target, decimal power)
    {
        target.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Frozen), power, 2));
    }

    // ---------------------------------------------------------------------------
    // Percentage power, applicable capacity and result reporting
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void CalculateSupportPower_UsesRecipientsUnmodifiedBaseStat_NotCasterOrBuffedStat()
    {
        var caster = CreatePlayer();
        caster.Archetype.AttackBonus = 80M;
        var target = CreateMonster();
        target.AttackPower = 37.5M;
        var previous = GetBasicSupportSkill();
        previous.Power = 20;
        previous.Activate(target);

        var skill = GetBasicSupportSkill();
        skill.Power = 15;

        Assert.AreEqual(45M, target.GetStat(StatType.Attack));
        Assert.AreEqual(37.5M, target.GetBaseStat(StatType.Attack));
        Assert.AreEqual(5.625M, skill.CalculateSupportPower(caster, target));
        Assert.AreEqual(5.625M, skill.CalculateApplicableSupportPower(caster, target));
        Assert.AreEqual(1, target.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(20, caster.Archetype.CurrentResource);
    }

    [TestMethod]
    public void CalculateSupportPower_SmallStatModifier_PreservesFractionWithoutMinimumOne()
    {
        var player = CreatePlayer();
        player.Archetype.AttackBonus = 2.5M;
        var skill = GetBasicSupportSkill();
        skill.Power = 10;

        Assert.AreEqual(0.25M, skill.CalculateSupportPower(player, player));

        var result = skill.Activate(player);

        Assert.AreEqual(2.75M, player.GetStat(StatType.Attack));
        Assert.AreEqual(0.25M, result.TotalAppliedModifier);
    }

    [DataTestMethod]
    [DataRow(30, 1, 1.0)]
    [DataRow(125, 10, 12.5)]
    [DataRow(100, 0, 0.0)]
    public void CalculateSupportPower_HealingUsesMaximumHealthAndMinimumForPositivePower(int maximumHealth, int power, double expected)
    {
        var caster = CreateMonster();
        var target = CreateMonster();
        target.MaxHealth = maximumHealth;
        target.CurrentHealth = 1;
        var skill = CreateHealingSkill(TargetType.SingleAlly);
        skill.Power = power;

        Assert.AreEqual((decimal)expected, skill.CalculateSupportPower(caster, target));
        Assert.AreEqual((decimal)expected, skill.CalculateApplicableSupportPower(caster, target));
    }

    [TestMethod]
    public void CalculateSupportPower_InvalidCasterOrNullArguments_Throws()
    {
        var skill = GetBasicSupportSkill();
        var player = CreatePlayer();

        Assert.ThrowsException<ArgumentNullException>(() => skill.CalculateSupportPower(null!, player));
        Assert.ThrowsException<ArgumentNullException>(() => skill.CalculateSupportPower(player, null!));
        Assert.ThrowsException<InvalidOperationException>(() => skill.CalculateSupportPower(Mock.Of<ITargetable>(), player));
        Assert.ThrowsException<ArgumentNullException>(() => skill.CalculateApplicableSupportPower(null!, player));
        Assert.ThrowsException<ArgumentNullException>(() => skill.CalculateApplicableSupportPower(player, null!));
    }

    [TestMethod]
    public void Activate_PartiallyCappedBoost_StoresRequestedPowerAndReportsApplicablePower()
    {
        var player = CreatePlayer();
        var first = GetBasicSupportSkill();
        first.Power = 80;
        first.Duration = 1;
        first.Activate(player);
        var second = GetBasicSupportSkill();
        second.Power = 50;
        second.Cost = 5;

        Assert.AreEqual(12.5M, second.CalculateSupportPower(player, player));
        Assert.AreEqual(5M, second.CalculateApplicableSupportPower(player, player));
        Assert.AreEqual(45M, player.GetStat(StatType.Attack));

        var result = second.Activate(player);
        var applied = result.SupportResults.Single();
        var effect = player.ActiveEffectManager.GetByIdentityKey(new SupportSkillEffectKey(second));

        Assert.IsNotNull(effect);
        Assert.AreEqual(12.5M, effect.Power);
        Assert.AreEqual(12.5M, applied.RequestedPower);
        Assert.AreEqual(5M, applied.ApplicablePower);
        Assert.AreEqual(5M, applied.AppliedPower);
        Assert.AreEqual(45M, applied.StatBefore);
        Assert.AreEqual(50M, applied.StatAfter);
        Assert.AreEqual(2, applied.Duration);
        Assert.AreSame(player, effect.SourceCaster);
        Assert.AreSame(second, effect.SourceSkill);
        Assert.AreEqual(15, player.Archetype.CurrentResource);

        player.ActiveEffectManager.TickRoundBased(player.ActiveEffectManager.CaptureRoundBasedEffects());

        Assert.AreEqual(37.5M, player.GetStat(StatType.Attack));
        Assert.AreSame(effect, player.ActiveEffectManager.ActiveEffects.Single());
    }

    [TestMethod]
    public void Activate_PartiallyCappedReduction_ReportsRemainingSixtyPercentCapacity()
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        var first = GetBasicSupportSkill();
        first.TargetType = TargetType.SingleEnemy;
        first.SupportEffect = SupportEffectType.Reduce;
        first.Power = 50;
        first.Activate(player, monster);

        var second = GetBasicSupportSkill();
        second.TargetType = TargetType.SingleEnemy;
        second.SupportEffect = SupportEffectType.Reduce;
        second.Power = 40;

        Assert.AreEqual(10M, second.CalculateSupportPower(player, monster));
        Assert.AreEqual(2.5M, second.CalculateApplicableSupportPower(player, monster));

        var result = second.Activate(player, monster);
        var applied = result.SupportResults.Single();

        Assert.AreEqual(10M, monster.GetStat(StatType.Attack));
        Assert.AreEqual(25M, monster.GetBaseStat(StatType.Attack));
        Assert.AreEqual(10M, applied.RequestedPower);
        Assert.AreEqual(2.5M, applied.ApplicablePower);
        Assert.AreEqual(2.5M, applied.AppliedPower);
        Assert.AreEqual(12.5M, applied.StatBefore);
        Assert.AreEqual(10M, applied.StatAfter);
        Assert.AreEqual(10M, monster.ActiveEffectManager.GetByIdentityKey(new SupportSkillEffectKey(second))!.Power);
    }

    [TestMethod]
    public void Activate_FullyCappedBoost_RefundsResourcesAndDoesNotResetCooldown()
    {
        var player = CreatePlayer();
        var first = GetBasicSupportSkill();
        first.Power = 100;
        first.Activate(player);
        var second = GetBasicSupportSkill();
        second.Cost = 5;
        var actionCount = player.ActionItems.Count;
        var elapsed = second.ElapsedTime;

        Assert.AreEqual(0M, second.CalculateApplicableSupportPower(player, player));
        Assert.ThrowsException<InvalidTargetException>(() => second.Activate(player));

        Assert.AreEqual(20, player.Archetype.CurrentResource);
        Assert.AreEqual(elapsed, second.ElapsedTime);
        Assert.AreEqual(actionCount, player.ActionItems.Count);
        Assert.AreEqual(1, player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(50M, player.GetStat(StatType.Attack));
    }

    [DataTestMethod]
    [DataRow(0.0, 10)]
    [DataRow(-5.0, 10)]
    [DataRow(25.0, 0)]
    public void Activate_NonPositiveRequestedModifier_RejectsAndRefundsResources(double baseAttack, int power)
    {
        var player = CreatePlayer();
        player.Archetype.AttackBonus = (decimal)baseAttack;
        var skill = GetBasicSupportSkill();
        skill.Power = power;
        skill.Cost = 5;

        Assert.AreEqual(0M, skill.CalculateSupportPower(player, player));
        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(player));

        Assert.AreEqual(20, player.Archetype.CurrentResource);
        Assert.AreEqual(6, skill.ElapsedTime);
        Assert.AreEqual(0, player.ActionItems.Count);
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void Activate_StatFloorDistinguishesApplicablePowerFromActualChange()
    {
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 10M;
        player.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Charred), 12M, 2));
        var skill = GetBasicSupportSkill();
        skill.StatAffected = StatType.Defense;
        skill.Power = 50;

        var result = skill.Activate(player);
        var applied = result.SupportResults.Single();

        Assert.AreEqual(5M, applied.RequestedPower);
        Assert.AreEqual(5M, applied.ApplicablePower);
        Assert.AreEqual(3M, applied.AppliedPower);
        Assert.AreEqual(0M, applied.StatBefore);
        Assert.AreEqual(3M, applied.StatAfter);
        Assert.AreEqual(3M, result.TotalAppliedModifier);
    }

    // ---------------------------------------------------------------------------
    // Immediate healing and target-specific result accounting
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void Activate_FractionalFrozenReduction_ReportsHealingAndRoundingWithoutDoubleReduction()
    {
        var player = CreatePlayer();
        player.MaxHealth = 125;
        SetFrozen(player, 1.75M);
        var skill = CreateHealingSkill();

        var result = skill.Activate(player);
        var applied = result.SupportResults.Single();
        Assert.IsTrue(applied.Healing.HasValue);
        var healing = applied.Healing.Value;

        Assert.AreEqual(12.5M, applied.RequestedPower);
        Assert.AreEqual(10.75M, applied.ApplicablePower);
        Assert.AreEqual(11M, applied.AppliedPower);
        Assert.AreEqual(61, player.CurrentHealth);
        Assert.AreEqual(1.75M, healing.PreventedByEffects);
        Assert.AreEqual(0.25M, healing.RoundingAdjustment);
        Assert.AreEqual(11, healing.Restored);
        Assert.AreEqual(0, applied.Duration);
        Assert.AreEqual(1, player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(1.75M, player.ActiveEffectManager.GetHealingReduction());
        Assert.AreEqual(1.75M, result.TotalHealingPrevented);
        Assert.AreEqual(11L, result.TotalHealingRestored);
    }

    [TestMethod]
    public void Activate_HealingNearMaximumHealth_ReportsOverhealingAndActualRestoration()
    {
        var player = CreatePlayer();
        player.MaxHealth = 125;
        player.CurrentHealth = 122;
        var skill = CreateHealingSkill();

        var result = skill.Activate(player);
        var applied = result.SupportResults.Single();

        Assert.AreEqual(125, player.CurrentHealth);
        Assert.AreEqual(12.5M, result.TotalRequestedHealing);
        Assert.AreEqual(9.5M, result.TotalOverhealing);
        Assert.AreEqual(3M, applied.ApplicablePower);
        Assert.AreEqual(3M, applied.AppliedPower);
        Assert.AreEqual(3L, result.TotalHealingRestored);
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
    }

    [DataTestMethod]
    [DataRow(100, 0.0, 10)] // Full health.
    [DataRow(0, 0.0, 10)]   // Defeated.
    [DataRow(-2, 0.0, 10)]  // Negative health.
    [DataRow(50, 10.0, 10)] // Fully prevented.
    [DataRow(50, 9.75, 10)] // Positive but rounds to zero.
    [DataRow(50, 0.0, 0)]   // Zero requested power.
    public void Activate_HealingCannotRestoreHealth_RejectsAndRefundsResources(int currentHealth, double reduction, int power)
    {
        var player = CreatePlayer();
        player.CurrentHealth = currentHealth;
        if (reduction > 0)
            SetFrozen(player, (decimal)reduction);
        var skill = CreateHealingSkill();
        skill.Power = power;
        var effectCount = player.ActiveEffectManager.ActiveEffects.Count;

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(player));

        Assert.AreEqual(currentHealth, player.CurrentHealth);
        Assert.AreEqual(20, player.Archetype.CurrentResource);
        Assert.AreEqual(6, skill.ElapsedTime);
        Assert.AreEqual(0, player.ActionItems.Count);
        Assert.AreEqual(effectCount, player.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void Activate_MonsterSingleAllyHealing_UsesAllysMaximumHealth()
    {
        var caster = CreateMonster();
        var ally = CreateMonster();
        ally.MaxHealth = 125;
        ally.CurrentHealth = 40;
        var skill = CreateHealingSkill(TargetType.SingleAlly);

        var result = skill.Activate(caster, ally);

        Assert.AreEqual(53, ally.CurrentHealth);
        Assert.AreEqual(50, caster.CurrentHealth);
        Assert.AreSame(ally, result.SupportResults.Single().Target);
        Assert.AreEqual(12.5M, result.TotalRequestedHealing);
        Assert.AreEqual(13L, result.TotalHealingRestored);
        Assert.AreEqual(1, result.HealingTargets);
        Assert.AreEqual(0, result.ModifierTargets);
        Assert.AreEqual(0, skill.ElapsedTime);
    }

    [TestMethod]
    public void Activate_AllAlliesHealing_SkipsFullHealthAndReportsSuccessfulTargets()
    {
        var caster = CreateMonster();
        var first = CreateMonster();
        first.MaxHealth = 125;
        first.CurrentHealth = 40;
        SetFrozen(first, 2M);
        var full = CreateMonster();
        full.CurrentHealth = full.MaxHealth;
        var last = CreateMonster();
        last.CurrentHealth = 98;
        var skill = CreateHealingSkill(TargetType.AllAllies);

        var result = skill.Activate(caster, multipleEnemies: [first, full, last]);

        Assert.AreEqual(51, first.CurrentHealth);
        Assert.AreEqual(100, full.CurrentHealth);
        Assert.AreEqual(100, last.CurrentHealth);
        Assert.AreEqual(2, result.AppliedSupportTargets);
        Assert.AreEqual(2, result.HealingTargets);
        Assert.AreSame(first, result.SupportResults[0].Target);
        Assert.AreSame(last, result.SupportResults[1].Target);
        Assert.AreEqual(22.5M, result.TotalRequestedHealing);
        Assert.AreEqual(13L, result.TotalHealingRestored);
        Assert.AreEqual(2M, result.TotalHealingPrevented);
        Assert.AreEqual(8M, result.TotalOverhealing);
        Assert.AreEqual(0.5M, result.TotalHealingRoundingAdjustment);
    }

    [TestMethod]
    public void Activate_AllAlliesPartialHealingFailure_PreservesSuccessfulHealingAndResetsCooldown()
    {
        var caster = CreateMonster();
        var first = CreateMonster();
        var second = new ThrowingMonster { Name = "Throwing ally", Level = 1, CurrentHealth = 50, MaxHealth = 100 };
        var skill = CreateHealingSkill(TargetType.AllAllies);

        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => skill.Activate(caster, multipleEnemies: [first, second]));

        StringAssert.Contains(exception.Message, "Simulated healing failure");
        Assert.AreEqual(60, first.CurrentHealth);
        Assert.AreEqual(50, second.CurrentHealth);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
    }

    [TestMethod]
    public void Activate_AllEnemiesModifier_UsesIndividualBaseStatsAndSkipsZeroPowerTarget()
    {
        var player = CreatePlayer();
        var first = CreateMonster();
        first.AttackPower = 25M;
        var second = CreateMonster();
        second.AttackPower = 37.5M;
        var zero = CreateMonster();
        zero.AttackPower = 0M;
        var skill = GetBasicSupportSkill();
        skill.TargetType = TargetType.AllEnemies;
        skill.SupportEffect = SupportEffectType.Reduce;
        skill.Cost = 5;

        var result = skill.Activate(player, multipleEnemies: [first, zero, second]);

        Assert.AreEqual(22.5M, first.GetStat(StatType.Attack));
        Assert.AreEqual(33.75M, second.GetStat(StatType.Attack));
        Assert.AreEqual(0, zero.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(15, player.Archetype.CurrentResource);
        Assert.AreEqual(2, result.ModifierTargets);
        Assert.AreEqual(6.25M, result.TotalRequestedModifier);
        Assert.AreEqual(6.25M, result.TotalApplicableModifier);
        Assert.AreEqual(6.25M, result.TotalAppliedModifier);
        Assert.AreSame(first, result.SupportResults[0].Target);
        Assert.AreSame(second, result.SupportResults[1].Target);
    }

    [TestMethod]
    public void Activate_MonsterSingleAllyModifier_RegistersEffectOnlyOnRecipient()
    {
        var caster = CreateMonster();
        var ally = CreateMonster();
        var skill = GetBasicSupportSkill();
        skill.TargetType = TargetType.SingleAlly;

        var result = skill.Activate(caster, ally);

        Assert.AreEqual(25M, caster.GetStat(StatType.Attack));
        Assert.AreEqual(27.5M, ally.GetStat(StatType.Attack));
        Assert.AreEqual(0, caster.ActiveEffectManager.ActiveEffects.Count);
        var effect = ally.ActiveEffectManager.ActiveEffects.Single();
        Assert.AreSame(caster, effect.SourceCaster);
        Assert.AreSame(skill, effect.SourceSkill);
        Assert.AreSame(ally, result.SupportResults.Single().Target);
    }

    // ---------------------------------------------------------------------------
    // Target validation, activation events and runtime clone isolation
    // ---------------------------------------------------------------------------

    [DataTestMethod]
    [DataRow(TargetType.Self, StatType.Attack, SupportEffectType.Reduce, 2)]
    [DataRow(TargetType.SingleEnemy, StatType.Attack, SupportEffectType.Boost, 2)]
    [DataRow(TargetType.SingleEnemy, StatType.Health, SupportEffectType.Reduce, 0)]
    [DataRow(TargetType.Self, StatType.Health, SupportEffectType.Boost, 1)]
    [DataRow(TargetType.Self, (StatType)999, SupportEffectType.Boost, 2)]
    [DataRow(TargetType.Self, StatType.Attack, (SupportEffectType)999, 2)]
    public void Activate_InvalidSupportConfiguration_ThrowsBeforeSpendingResources(TargetType targetType, StatType stat, SupportEffectType effect, int duration)
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        var skill = GetBasicSupportSkill();
        skill.TargetType = targetType;
        skill.StatAffected = stat;
        skill.SupportEffect = effect;
        skill.Duration = duration;
        skill.Cost = 5;

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(player, monster));

        Assert.AreEqual(20, player.Archetype.CurrentResource);
        Assert.AreEqual(6, skill.ElapsedTime);
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void Activate_PlayerAllyTargeting_ThrowsBeforeSpendingResources()
    {
        var player = CreatePlayer();
        var ally = CreatePlayer();
        var skill = CreateHealingSkill(TargetType.SingleAlly);

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(player, ally));

        Assert.AreEqual(20, player.Archetype.CurrentResource);
        Assert.AreEqual(6, skill.ElapsedTime);
        Assert.AreEqual(50, ally.CurrentHealth);
    }

    [TestMethod]
    public void Activate_MonsterAllEnemiesModifier_RejectsConfiguration()
    {
        var monster = CreateMonster();
        var player = CreatePlayer();
        var skill = GetBasicSupportSkill();
        skill.TargetType = TargetType.AllEnemies;
        skill.SupportEffect = SupportEffectType.Reduce;

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(monster, multipleEnemies: [player]));

        Assert.AreEqual(6, skill.ElapsedTime);
        Assert.AreEqual(25M, player.GetStat(StatType.Attack));
        Assert.AreEqual(0, player.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void Activate_MonsterAllyTargetingDefeatedOrSelf_RejectsBeforeApplyingEffects()
    {
        var monster = CreateMonster();
        var defeated = CreateMonster();
        defeated.CurrentHealth = 0;
        var skill = CreateHealingSkill(TargetType.SingleAlly);

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(monster, defeated));
        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(monster, monster));

        Assert.AreEqual(50, monster.CurrentHealth);
        Assert.AreEqual(0, defeated.CurrentHealth);
        Assert.AreEqual(6, skill.ElapsedTime);
    }

    [TestMethod]
    public void Activate_DuplicateMultiTargets_RejectsBeforeSpendingResources()
    {
        var player = CreatePlayer();
        var monster = CreateMonster();
        var skill = GetBasicSupportSkill();
        skill.TargetType = TargetType.AllEnemies;
        skill.SupportEffect = SupportEffectType.Reduce;
        skill.Cost = 5;

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(player, multipleEnemies: [monster, monster]));

        Assert.AreEqual(20, player.Archetype.CurrentResource);
        Assert.AreEqual(6, skill.ElapsedTime);
        Assert.AreEqual(0, monster.ActiveEffectManager.ActiveEffects.Count);
    }

    [TestMethod]
    public void Activate_ActivationResolvedEvent_ReportsCommittedResultOnce()
    {
        var player = CreatePlayer();
        var skill = GetBasicSupportSkill();
        skill.Cost = 5;
        var count = 0;
        ITargetable? reportedCaster = null;
        SkillResolutionResult? reported = null;
        skill.ActivationResolved += (caster, result) =>
        {
            count++;
            reportedCaster = caster;
            reported = result;
            Assert.AreEqual(15, player.Archetype.CurrentResource);
            Assert.AreEqual(0, skill.ElapsedTime);
            Assert.AreEqual(27.5M, player.GetStat(StatType.Attack));
        };

        var result = skill.Activate(player);

        Assert.AreEqual(1, count);
        Assert.AreSame(player, reportedCaster);
        Assert.AreSame(result, reported);
        Assert.AreSame(skill, result.Skill);
        Assert.IsTrue(result.HasSupportResults);
        Assert.IsFalse(result.HasAttackResults);

        Assert.ThrowsException<SkillCooldownException>(() => skill.Activate(player));
        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public void Clone_PreservesConfigurationButIsolatesCooldownAndEffectIdentity()
    {
        var original = GetBasicSupportSkill();
        original.Cost = 5;
        var player = CreatePlayer();
        original.Activate(player);
        var clone = original.Clone();

        Assert.AreNotSame(original, clone);
        Assert.AreEqual(original.Name, clone.Name);
        Assert.AreEqual(original.Power, clone.Power);
        Assert.AreEqual(original.Duration, clone.Duration);
        Assert.AreEqual(original.Cooldown, clone.Cooldown);
        Assert.AreEqual(original.StatAffected, clone.StatAffected);
        Assert.AreEqual(original.SupportEffect, clone.SupportEffect);
        Assert.AreEqual(original.TargetType, clone.TargetType);
        Assert.AreEqual(original.SkillCategory, clone.SkillCategory);

        clone.InitializeSkill(player.Level);
        Assert.IsFalse(clone.IsOnCooldown);
        Assert.IsTrue(original.IsOnCooldown);
        clone.Activate(player);

        Assert.AreEqual(2, player.ActiveEffectManager.ActiveEffects.Count);
        Assert.AreNotEqual(new SupportSkillEffectKey(original), new SupportSkillEffectKey(clone));
        Assert.AreEqual(30M, player.GetStat(StatType.Attack));
        Assert.AreEqual(10, player.Archetype.CurrentResource);
    }
}