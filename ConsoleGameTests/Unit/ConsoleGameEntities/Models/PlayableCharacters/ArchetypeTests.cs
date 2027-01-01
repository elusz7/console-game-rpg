using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.PlayableCharacters;

[TestClass]
public class ArchetypeTests
{
    private static Archetype CreateArchetype(ArchetypeType type = ArchetypeType.Martial)
    {
        return new Archetype(10)
        {
            Name = "Test",
            ArchetypeType = type,
            AttackMultiplier = 1.5m,
            MagicMultiplier = 1.2m,
            DefenseMultiplier = 1.0m,
            ResistanceMultiplier = 0.5m,
            SpeedMultiplier = 2.0m,
            ResourceMultiplier = 3.0m,
            ResourceName = "Energy",
            RecoveryGrowth = 1,
            HealthBase = 10
        };
    }

    [TestMethod]
    public void UseResource_SufficientResource_ShouldDeduct()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(3);
        Assert.AreEqual(7, archetype.CurrentResource);
    }

    [TestMethod]
    public void UseResource_InsufficientResource_ShouldThrow()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(9);

        Assert.ThrowsException<SkillResourceException>(() => archetype.UseResource(3));
    }

    [TestMethod]
    public void RecoverResource_DefaultRate_ShouldRecover()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(5);
        archetype.RecoverResource();
        Assert.AreEqual(7, archetype.CurrentResource);
    }

    [TestMethod]
    public void RecoverResource_DefaultRate_ShouldNotExceedMax()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(1);
        archetype.RecoverResource();
        Assert.AreEqual(10, archetype.CurrentResource);
    }

    [TestMethod]
    public void RecoverResource_WithParam_ShouldRecover()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(7);
        archetype.RecoverResource(4);
        Assert.AreEqual(7, archetype.CurrentResource);
    }

    [TestMethod]
    public void RecoverResource_WithParam_ShouldNotExceedMax()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(2);
        archetype.RecoverResource(5);
        Assert.AreEqual(10, archetype.CurrentResource);
    }

    [TestMethod]
    public void LevelUp_Martial_ShouldScaleStats()
    {
        // Arrange
        var archetype = CreateArchetype();
        const int newLevel = 4;

        archetype.UseResource(5);

        // Act
        var healthIncrease = archetype.LevelUpWithHealthIncrease(newLevel);

        // Assert
        Assert.IsTrue(healthIncrease is >= 2 and <= 10);

        Assert.AreEqual(1.5M, archetype.AttackBonus);
        Assert.AreEqual(0M, archetype.MagicBonus);

        Assert.AreEqual(1.0M, archetype.DefenseBonus);
        Assert.AreEqual(0.5M, archetype.ResistanceBonus);
        Assert.AreEqual(2.0M, archetype.Speed);

        Assert.AreEqual(13, archetype.MaxResource);
        Assert.AreEqual(13, archetype.CurrentResource);
        Assert.AreEqual(3, archetype.RecoveryRate);
    }

    [TestMethod]
    public void LevelUp_Magical_ShouldScaleStats()
    {
        // Arrange
        var archetype = CreateArchetype(ArchetypeType.Magical);
        const int newLevel = 4;

        archetype.UseResource(5);

        // Act
        var healthIncrease = archetype.LevelUpWithHealthIncrease(newLevel);

        // Assert
        Assert.IsTrue(healthIncrease is >= 2 and <= 10);

        Assert.AreEqual(0M, archetype.AttackBonus);
        Assert.AreEqual(1.2M, archetype.MagicBonus);

        Assert.AreEqual(1.0M, archetype.DefenseBonus);
        Assert.AreEqual(0.5M, archetype.ResistanceBonus);
        Assert.AreEqual(2.0M, archetype.Speed);

        Assert.AreEqual(13, archetype.MaxResource);
        Assert.AreEqual(13, archetype.CurrentResource);
        Assert.AreEqual(3, archetype.RecoveryRate);
    }

    [TestMethod]
    public void Constructor_NegativeMaxResource_Throws()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => new Archetype(-1));
    }

    [TestMethod]
    public void Constructor_NegativeRecoveryRate_Throws()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => new Archetype(10, -1));
    }

    [TestMethod]
    public void InitializeResource_RestoresFullResource()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(8);

        archetype.InitializeResource();

        Assert.AreEqual(10, archetype.CurrentResource);
    }

    [TestMethod]
    public void UseResource_NegativeCost_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => archetype.UseResource(-1));

        Assert.AreEqual(10, archetype.CurrentResource);
    }

    [TestMethod]
    public void UseResource_InsufficientResource_DoesNotModifyResource()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(8);

        Assert.ThrowsException<SkillResourceException>(() => archetype.UseResource(3));

        Assert.AreEqual(2, archetype.CurrentResource);
    }

    [TestMethod]
    public void RefundResource_ValidCost_RestoresResource()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(7);

        archetype.RefundResource(4);

        Assert.AreEqual(7, archetype.CurrentResource);
    }

    [TestMethod]
    public void RefundResource_ExceedsCapacity_CapsAtMaximum()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(3);

        archetype.RefundResource(10);

        Assert.AreEqual(10, archetype.CurrentResource);
    }

    [TestMethod]
    public void RefundResource_NegativeCost_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(5);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => archetype.RefundResource(-1));

        Assert.AreEqual(5, archetype.CurrentResource);
    }

    [TestMethod]
    public void RefundResource_IntMaxValue_DoesNotOverflow()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(9);

        archetype.RefundResource(int.MaxValue);

        Assert.AreEqual(10, archetype.CurrentResource);
    }

    [TestMethod]
    public void RecoverResource_NegativePower_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(5);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => archetype.RecoverResource(-1));

        Assert.AreEqual(5, archetype.CurrentResource);
    }

    [TestMethod]
    public void RecoverResource_IntMaxValue_DoesNotOverflow()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(9);

        archetype.RecoverResource(int.MaxValue);

        Assert.AreEqual(10, archetype.CurrentResource);
    }

    [TestMethod]
    public void SetMaxResource_ValidValue_UpdatesMaximum()
    {
        var archetype = CreateArchetype();

        archetype.SetMaxResource(20);

        Assert.AreEqual(20, archetype.MaxResource);
        Assert.AreEqual(10, archetype.CurrentResource);
    }

    [TestMethod]
    public void SetMaxResource_LowerValue_ClampsCurrentResource()
    {
        var archetype = CreateArchetype();

        archetype.SetMaxResource(5);

        Assert.AreEqual(5, archetype.MaxResource);
        Assert.AreEqual(5, archetype.CurrentResource);
    }

    [TestMethod]
    public void SetMaxResource_NegativeValue_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => archetype.SetMaxResource(-1));

        Assert.AreEqual(10, archetype.MaxResource);
        Assert.AreEqual(10, archetype.CurrentResource);
    }

    [TestMethod]
    public void SetRecoveryRate_ValidValue_UpdatesRecovery()
    {
        var archetype = CreateArchetype();

        archetype.SetRecoveryRate(5);

        Assert.AreEqual(5, archetype.RecoveryRate);
    }

    [TestMethod]
    public void SetRecoveryRate_NegativeValue_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => archetype.SetRecoveryRate(-1));

        Assert.AreEqual(2, archetype.RecoveryRate);
    }

    [TestMethod]
    public void LevelUp_ZeroLevel_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => archetype.LevelUpWithHealthIncrease(0));

        Assert.AreEqual(0M, archetype.AttackBonus);
        Assert.AreEqual(10, archetype.MaxResource);
    }

    [TestMethod]
    public void LevelUp_NegativeLevel_Throws()
    {
        var archetype = CreateArchetype();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => archetype.LevelUpWithHealthIncrease(-1));
    }

    [TestMethod]
    public void LevelUp_InvalidHealthBase_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();
        archetype.HealthBase = 1;

        Assert.ThrowsException<InvalidOperationException>(() => archetype.LevelUpWithHealthIncrease(4));

        Assert.AreEqual(0M, archetype.AttackBonus);
        Assert.AreEqual(10, archetype.MaxResource);
    }

    [TestMethod]
    public void LevelUp_MaxHealthBase_Throws()
    {
        var archetype = CreateArchetype();
        archetype.HealthBase = int.MaxValue;

        Assert.ThrowsException<InvalidOperationException>(() => archetype.LevelUpWithHealthIncrease(4));
    }

    [TestMethod]
    public void LevelUp_UnsupportedArchetypeType_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();
        archetype.ArchetypeType = (ArchetypeType)999;

        Assert.ThrowsException<InvalidOperationException>(() => archetype.LevelUpWithHealthIncrease(4));

        Assert.AreEqual(0M, archetype.AttackBonus);
        Assert.AreEqual(0M, archetype.MagicBonus);
        Assert.AreEqual(10, archetype.MaxResource);
    }

    [TestMethod]
    public void LevelUp_StatOverflow_DoesNotModifyStats()
    {
        var archetype = CreateArchetype();

        archetype.AttackBonus = 5;
        archetype.DefenseBonus = decimal.MaxValue;

        Assert.ThrowsException<OverflowException>(() => archetype.LevelUpWithHealthIncrease(4));

        Assert.AreEqual(5M, archetype.AttackBonus);
        Assert.AreEqual(decimal.MaxValue, archetype.DefenseBonus);
        Assert.AreEqual(10, archetype.MaxResource);
        Assert.AreEqual(10, archetype.CurrentResource);
        Assert.AreEqual(2, archetype.RecoveryRate);
    }

    [TestMethod]
    public void LevelUp_NegativeResourceGrowth_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();
        archetype.ResourceMultiplier = -10m;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => archetype.LevelUpWithHealthIncrease(4));

        Assert.AreEqual(0M, archetype.AttackBonus);
        Assert.AreEqual(10, archetype.MaxResource);
        Assert.AreEqual(10, archetype.CurrentResource);
    }

    [TestMethod]
    public void LevelUp_NegativeRecoveryGrowth_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();
        archetype.RecoveryGrowth = -5;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => archetype.LevelUpWithHealthIncrease(4));

        Assert.AreEqual(0M, archetype.AttackBonus);
        Assert.AreEqual(10, archetype.MaxResource);
        Assert.AreEqual(2, archetype.RecoveryRate);
    }

    [TestMethod]
    public void LevelUp_RecoveryRate_RespectsOneThirdCap()
    {
        var archetype = CreateArchetype();
        archetype.SetRecoveryRate(10);

        archetype.LevelUpWithHealthIncrease(4);

        // MaxResource: 10 + 3 = 13.
        // RecoveryRate: min(13 / 3, 10 + 1) = 4.

        Assert.AreEqual(13, archetype.MaxResource);
        Assert.AreEqual(4, archetype.RecoveryRate);
    }

    [TestMethod]
    public void LevelUp_RandomProviderFailure_DoesNotModifyStats()
    {
        var randomMock = new Mock<IRandomProvider>();

        randomMock
            .Setup(r => r.Next(It.IsAny<int>(), It.IsAny<int>()))
            .Throws(new InvalidOperationException("Random failure"));

        var archetype = new Archetype(randomMock.Object)
        {
            ArchetypeType = ArchetypeType.Martial,
            HealthBase = 10,
            AttackBonus = 5,
            DefenseBonus = 3,
            AttackMultiplier = 1.5m,
            DefenseMultiplier = 1.0m,
            ResourceMultiplier = 3.0m
        };

        archetype.SetMaxResource(10);
        archetype.SetRecoveryRate(2);
        archetype.InitializeResource();
        archetype.UseResource(5);

        Assert.ThrowsException<InvalidOperationException>(() => archetype.LevelUpWithHealthIncrease(4));

        Assert.AreEqual(5M, archetype.AttackBonus);
        Assert.AreEqual(3M, archetype.DefenseBonus);
        Assert.AreEqual(10, archetype.MaxResource);
        Assert.AreEqual(5, archetype.CurrentResource);
        Assert.AreEqual(2, archetype.RecoveryRate);
    }

    [TestMethod]
    public void Constructor_NullRandomProvider_Throws()
    {
        Assert.ThrowsException<ArgumentNullException>(() => new Archetype(null!));
    }

    [TestMethod]
    public void LevelUp_Hybrid_ScalesBothOffensiveStats()
    {
        var archetype = CreateArchetype(ArchetypeType.Hybrid);
        archetype.AttackBonus = 2M;
        archetype.MagicBonus = 3M;
        archetype.UseResource(5);

        archetype.LevelUp(2);

        Assert.AreEqual(3.5M, archetype.AttackBonus);
        Assert.AreEqual(4.2M, archetype.MagicBonus);
        Assert.AreEqual(1M, archetype.DefenseBonus);
        Assert.AreEqual(0.5M, archetype.ResistanceBonus);
        Assert.AreEqual(2M, archetype.Speed);
        Assert.AreEqual(13, archetype.MaxResource);
        Assert.AreEqual(13, archetype.CurrentResource);
        Assert.AreEqual(3, archetype.RecoveryRate);
    }

    [TestMethod]
    public void LevelUp_Martial_PreservesExistingMagicBonus()
    {
        var archetype = CreateArchetype();
        archetype.MagicBonus = 4.25M;

        archetype.LevelUp(2);

        Assert.AreEqual(1.5M, archetype.AttackBonus);
        Assert.AreEqual(4.25M, archetype.MagicBonus);
    }

    [TestMethod]
    public void LevelUp_Magical_PreservesExistingAttackBonus()
    {
        var archetype = CreateArchetype(ArchetypeType.Magical);
        archetype.AttackBonus = 4.25M;

        archetype.LevelUp(2);

        Assert.AreEqual(4.25M, archetype.AttackBonus);
        Assert.AreEqual(1.2M, archetype.MagicBonus);
    }

    [TestMethod]
    public void LevelUp_LevelOne_DoesNotModifyStatsOrResources()
    {
        var archetype = CreateArchetype(ArchetypeType.Hybrid);
        archetype.UseResource(4);

        archetype.LevelUp(1);

        Assert.AreEqual(0M, archetype.AttackBonus);
        Assert.AreEqual(0M, archetype.MagicBonus);
        Assert.AreEqual(0M, archetype.DefenseBonus);
        Assert.AreEqual(0M, archetype.ResistanceBonus);
        Assert.AreEqual(0M, archetype.Speed);
        Assert.AreEqual(10, archetype.MaxResource);
        Assert.AreEqual(6, archetype.CurrentResource);
        Assert.AreEqual(2, archetype.RecoveryRate);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void LevelUp_InvalidLevel_Throws(int level)
    {
        var archetype = CreateArchetype();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => archetype.LevelUp(level));
        Assert.AreEqual(0M, archetype.AttackBonus);
        Assert.AreEqual(10, archetype.MaxResource);
    }

    [TestMethod]
    public void LevelUp_SequentialLevels_PreserveFractionalCombatGrowth()
    {
        var archetype = CreateArchetype(ArchetypeType.Hybrid);

        for (var level = 2; level <= 5; level++)
            archetype.LevelUp(level);

        Assert.AreEqual(6M, archetype.AttackBonus);
        Assert.AreEqual(4.8M, archetype.MagicBonus);
        Assert.AreEqual(4M, archetype.DefenseBonus);
        Assert.AreEqual(2M, archetype.ResistanceBonus);
        Assert.AreEqual(8M, archetype.Speed);
        Assert.AreEqual(22, archetype.MaxResource);
        Assert.AreEqual(22, archetype.CurrentResource);
        Assert.AreEqual(6, archetype.RecoveryRate);
    }

    [TestMethod]
    public void LevelUp_FractionalResourceAndRecoveryGrowth_AccumulatesAcrossLevels()
    {
        var archetype = CreateArchetype();
        archetype.ResourceMultiplier = 0.8M;
        archetype.RecoveryGrowth = 0.25M;

        var expectedMax = new[] { 10, 11, 12, 13, 14 };
        var expectedRecovery = new[] { 2, 2, 2, 3, 3 };

        for (var level = 2; level <= 6; level++)
        {
            archetype.UseResource(1);
            archetype.LevelUp(level);

            Assert.AreEqual(expectedMax[level - 2], archetype.MaxResource, $"Level {level}");
            Assert.AreEqual(expectedMax[level - 2], archetype.CurrentResource, $"Level {level}");
            Assert.AreEqual(expectedRecovery[level - 2], archetype.RecoveryRate, $"Level {level}");
        }
    }

    [TestMethod]
    public void LevelUp_FractionalGrowthAboveOne_CarriesRemainder()
    {
        var archetype = CreateArchetype();
        archetype.ResourceMultiplier = 1.5M;
        archetype.RecoveryGrowth = 0M;

        archetype.LevelUp(2);
        Assert.AreEqual(11, archetype.MaxResource);

        archetype.LevelUp(3);
        Assert.AreEqual(13, archetype.MaxResource);

        archetype.LevelUp(4);
        Assert.AreEqual(14, archetype.MaxResource);

        archetype.LevelUp(5);
        Assert.AreEqual(16, archetype.MaxResource);
    }

    [TestMethod]
    public void LevelUp_ZeroGrowth_RefillsResourcesWithoutIncreasingStats()
    {
        var archetype = CreateArchetype(ArchetypeType.Hybrid);
        archetype.AttackMultiplier = 0M;
        archetype.MagicMultiplier = 0M;
        archetype.DefenseMultiplier = 0M;
        archetype.ResistanceMultiplier = 0M;
        archetype.SpeedMultiplier = 0M;
        archetype.ResourceMultiplier = 0M;
        archetype.RecoveryGrowth = 0M;
        archetype.UseResource(7);

        archetype.LevelUp(2);

        Assert.AreEqual(0M, archetype.AttackBonus);
        Assert.AreEqual(0M, archetype.MagicBonus);
        Assert.AreEqual(0M, archetype.DefenseBonus);
        Assert.AreEqual(0M, archetype.ResistanceBonus);
        Assert.AreEqual(0M, archetype.Speed);
        Assert.AreEqual(10, archetype.MaxResource);
        Assert.AreEqual(10, archetype.CurrentResource);
        Assert.AreEqual(2, archetype.RecoveryRate);
    }

    [TestMethod]
    public void LevelUp_ResourceOverflow_DoesNotModifyStatsOrResources()
    {
        var archetype = CreateArchetype(ArchetypeType.Hybrid);
        archetype.SetMaxResource(int.MaxValue);
        archetype.InitializeResource();
        archetype.UseResource(5);

        Assert.ThrowsException<OverflowException>(() => archetype.LevelUp(2));

        Assert.AreEqual(0M, archetype.AttackBonus);
        Assert.AreEqual(0M, archetype.MagicBonus);
        Assert.AreEqual(0M, archetype.DefenseBonus);
        Assert.AreEqual(0M, archetype.ResistanceBonus);
        Assert.AreEqual(0M, archetype.Speed);
        Assert.AreEqual(int.MaxValue, archetype.MaxResource);
        Assert.AreEqual(int.MaxValue - 5, archetype.CurrentResource);
        Assert.AreEqual(2, archetype.RecoveryRate);
    }

    [TestMethod]
    public void LevelUp_HybridNegativeMagicGrowth_DoesNotCommitAttackGrowth()
    {
        var archetype = CreateArchetype(ArchetypeType.Hybrid);
        archetype.AttackBonus = 2M;
        archetype.MagicBonus = 3M;
        archetype.MagicMultiplier = -0.5M;
        archetype.UseResource(4);

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => archetype.LevelUp(2));

        Assert.AreEqual(2M, archetype.AttackBonus);
        Assert.AreEqual(3M, archetype.MagicBonus);
        Assert.AreEqual(10, archetype.MaxResource);
        Assert.AreEqual(6, archetype.CurrentResource);
    }

    [DataTestMethod]
    [DataRow(2)]
    [DataRow(10)]
    public void LevelUpWithHealthIncrease_UsesInclusiveHealthBaseRange(int expectedHealthIncrease)
    {
        var randomMock = new Mock<IRandomProvider>(MockBehavior.Strict);
        randomMock.Setup(r => r.Next(2, 11)).Returns(expectedHealthIncrease);
        var archetype = CreateArchetype().Clone(randomMock.Object);

        var healthIncrease = archetype.LevelUpWithHealthIncrease(2);

        Assert.AreEqual(expectedHealthIncrease, healthIncrease);
        Assert.AreEqual(1.5M, archetype.AttackBonus);
        Assert.AreEqual(13, archetype.MaxResource);
        randomMock.Verify(r => r.Next(2, 11), Times.Once);
    }

    [TestMethod]
    public void Clone_CopiesDefinitionAndRestoresResources()
    {
        var source = CreateArchetype(ArchetypeType.Hybrid);
        source.Id = 8;
        source.Description = "Hybrid test archetype";
        source.IsCore = true;
        source.AttackBonus = 2.75M;
        source.MagicBonus = 3.25M;
        source.DefenseBonus = 4.5M;
        source.ResistanceBonus = 1.5M;
        source.Speed = 2.25M;
        source.UseResource(6);

        var clone = source.Clone();

        Assert.AreNotSame(source, clone);
        Assert.AreEqual(source.Id, clone.Id);
        Assert.AreEqual(source.Name, clone.Name);
        Assert.AreEqual(source.Description, clone.Description);
        Assert.AreEqual(source.IsCore, clone.IsCore);
        Assert.AreEqual(source.ArchetypeType, clone.ArchetypeType);
        Assert.AreEqual(source.HealthBase, clone.HealthBase);
        Assert.AreEqual(source.AttackBonus, clone.AttackBonus);
        Assert.AreEqual(source.MagicBonus, clone.MagicBonus);
        Assert.AreEqual(source.DefenseBonus, clone.DefenseBonus);
        Assert.AreEqual(source.ResistanceBonus, clone.ResistanceBonus);
        Assert.AreEqual(source.Speed, clone.Speed);
        Assert.AreEqual(source.AttackMultiplier, clone.AttackMultiplier);
        Assert.AreEqual(source.MagicMultiplier, clone.MagicMultiplier);
        Assert.AreEqual(source.DefenseMultiplier, clone.DefenseMultiplier);
        Assert.AreEqual(source.ResistanceMultiplier, clone.ResistanceMultiplier);
        Assert.AreEqual(source.SpeedMultiplier, clone.SpeedMultiplier);
        Assert.AreEqual(source.ResourceName, clone.ResourceName);
        Assert.AreEqual(source.MaxResource, clone.MaxResource);
        Assert.AreEqual(source.RecoveryRate, clone.RecoveryRate);
        Assert.AreEqual(source.ResourceMultiplier, clone.ResourceMultiplier);
        Assert.AreEqual(source.RecoveryGrowth, clone.RecoveryGrowth);
        Assert.AreEqual(10, clone.CurrentResource);
        Assert.AreEqual(4, source.CurrentResource);
    }

    [TestMethod]
    public void Clone_ClonesSkillsWithoutSharingRuntimeState()
    {
        var source = CreateArchetype();
        var skill = new MartialSkill
        {
            Name = "Power Slash",
            RequiredLevel = 1,
            DamageType = DamageType.Martial,
            TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Basic,
            Cost = 2,
            Power = 120,
            Cooldown = 3,
            ElapsedTime = 4
        };
        source.Skills.Add(skill);

        var first = source.Clone();
        var second = source.Clone();
        var firstSkill = first.Skills.Single();
        var secondSkill = second.Skills.Single();

        Assert.AreNotSame(source.Skills, first.Skills);
        Assert.AreNotSame(first.Skills, second.Skills);
        Assert.AreNotSame(skill, firstSkill);
        Assert.AreNotSame(firstSkill, secondSkill);
        Assert.IsInstanceOfType(firstSkill, typeof(MartialSkill));
        Assert.AreEqual(skill.Name, firstSkill.Name);
        Assert.AreEqual(skill.Power, firstSkill.Power);
        Assert.AreEqual(skill.RequiredLevel, firstSkill.RequiredLevel);
        Assert.AreEqual(skill.Cost, firstSkill.Cost);
        Assert.AreEqual(skill.Cooldown, firstSkill.Cooldown);

        firstSkill.InitializeSkill(1);
        secondSkill.InitializeSkill(1);
        firstSkill.Reset();
        firstSkill.Power = 200;
        first.UseResource(3);

        Assert.IsTrue(firstSkill.IsOnCooldown);
        Assert.IsFalse(secondSkill.IsOnCooldown);
        Assert.IsFalse(skill.IsOnCooldown);
        Assert.AreEqual(4, skill.ElapsedTime);
        Assert.AreEqual(120, secondSkill.Power);
        Assert.AreEqual(120, skill.Power);
        Assert.AreEqual(7, first.CurrentResource);
        Assert.AreEqual(10, second.CurrentResource);
        Assert.AreEqual(10, source.CurrentResource);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void CreateRuntimeArchetype_InvalidLevel_Throws(int level)
    {
        var source = CreateArchetype();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => source.CreateRuntimeArchetype(level));
    }

    [TestMethod]
    public void CreateRuntimeArchetype_LevelOne_PreservesTemplateStats()
    {
        var source = CreateArchetype(ArchetypeType.Hybrid);
        source.AttackBonus = 3.5M;
        source.MagicBonus = 2.25M;
        source.UseResource(5);

        var runtime = source.CreateRuntimeArchetype(1);

        Assert.AreNotSame(source, runtime);
        Assert.AreEqual(3.5M, runtime.AttackBonus);
        Assert.AreEqual(2.25M, runtime.MagicBonus);
        Assert.AreEqual(10, runtime.MaxResource);
        Assert.AreEqual(10, runtime.CurrentResource);
        Assert.AreEqual(2, runtime.RecoveryRate);
        Assert.AreEqual(5, source.CurrentResource);
    }

    [TestMethod]
    public void CreateRuntimeArchetype_HigherLevel_AppliesEveryLevelWithoutMutatingTemplate()
    {
        var source = CreateArchetype(ArchetypeType.Hybrid);
        source.AttackBonus = 2M;
        source.MagicBonus = 3M;
        source.ResourceMultiplier = 0.8M;
        source.RecoveryGrowth = 0.25M;
        source.UseResource(5);
        var randomMock = new Mock<IRandomProvider>(MockBehavior.Strict);

        var runtime = source.CreateRuntimeArchetype(5, randomMock.Object);

        Assert.AreEqual(8M, runtime.AttackBonus);
        Assert.AreEqual(7.8M, runtime.MagicBonus);
        Assert.AreEqual(4M, runtime.DefenseBonus);
        Assert.AreEqual(2M, runtime.ResistanceBonus);
        Assert.AreEqual(8M, runtime.Speed);
        Assert.AreEqual(13, runtime.MaxResource);
        Assert.AreEqual(13, runtime.CurrentResource);
        Assert.AreEqual(3, runtime.RecoveryRate);

        Assert.AreEqual(2M, source.AttackBonus);
        Assert.AreEqual(3M, source.MagicBonus);
        Assert.AreEqual(0M, source.DefenseBonus);
        Assert.AreEqual(10, source.MaxResource);
        Assert.AreEqual(5, source.CurrentResource);
        Assert.AreEqual(2, source.RecoveryRate);
        randomMock.VerifyNoOtherCalls();
    }
}