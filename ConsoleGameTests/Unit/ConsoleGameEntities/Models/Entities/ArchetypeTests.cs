using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Entities;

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

        Assert.AreEqual(6, archetype.AttackBonus);
        Assert.AreEqual(0, archetype.MagicBonus);

        Assert.AreEqual(4, archetype.DefenseBonus);
        Assert.AreEqual(2, archetype.ResistanceBonus);
        Assert.AreEqual(8, archetype.Speed);

        Assert.AreEqual(22, archetype.MaxResource);
        Assert.AreEqual(22, archetype.CurrentResource);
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

        Assert.AreEqual(0, archetype.AttackBonus);
        Assert.AreEqual(4, archetype.MagicBonus);

        Assert.AreEqual(4, archetype.DefenseBonus);
        Assert.AreEqual(2, archetype.ResistanceBonus);
        Assert.AreEqual(8, archetype.Speed);

        Assert.AreEqual(22, archetype.MaxResource);
        Assert.AreEqual(22, archetype.CurrentResource);
        Assert.AreEqual(3, archetype.RecoveryRate);
    }
    
    [TestMethod]
    public void Constructor_NegativeMaxResource_Throws()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => new Archetype(-1));
    }

    [TestMethod]
    public void Constructor_NegativeRecoveryRate_Throws()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => new Archetype(10, -1));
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

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => archetype.UseResource(-1));

        Assert.AreEqual(10, archetype.CurrentResource);
    }

    [TestMethod]
    public void UseResource_InsufficientResource_DoesNotModifyResource()
    {
        var archetype = CreateArchetype();
        archetype.UseResource(8);

        Assert.ThrowsException<SkillResourceException>(
            () => archetype.UseResource(3));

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

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => archetype.RefundResource(-1));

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

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => archetype.RecoverResource(-1));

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

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => archetype.SetMaxResource(-1));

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

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => archetype.SetRecoveryRate(-1));

        Assert.AreEqual(2, archetype.RecoveryRate);
    }
    
    [TestMethod]
    public void LevelUp_ZeroLevel_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => archetype.LevelUpWithHealthIncrease(0));

        Assert.AreEqual(0, archetype.AttackBonus);
        Assert.AreEqual(10, archetype.MaxResource);
    }

    [TestMethod]
    public void LevelUp_NegativeLevel_Throws()
    {
        var archetype = CreateArchetype();

        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => archetype.LevelUpWithHealthIncrease(-1));
    }

    [TestMethod]
    public void LevelUp_InvalidHealthBase_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();
        archetype.HealthBase = 1;

        Assert.ThrowsException<InvalidOperationException>(
            () => archetype.LevelUpWithHealthIncrease(4));

        Assert.AreEqual(0, archetype.AttackBonus);
        Assert.AreEqual(10, archetype.MaxResource);
    }

    [TestMethod]
    public void LevelUp_MaxHealthBase_Throws()
    {
        var archetype = CreateArchetype();
        archetype.HealthBase = int.MaxValue;

        Assert.ThrowsException<InvalidOperationException>(
            () => archetype.LevelUpWithHealthIncrease(4));
    }

    [TestMethod]
    public void LevelUp_UnsupportedArchetypeType_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();
        archetype.ArchetypeType = (ArchetypeType)999;

        Assert.ThrowsException<InvalidOperationException>(
            () => archetype.LevelUpWithHealthIncrease(4));

        Assert.AreEqual(0, archetype.AttackBonus);
        Assert.AreEqual(0, archetype.MagicBonus);
        Assert.AreEqual(10, archetype.MaxResource);
    }

    [TestMethod]
    public void LevelUp_StatOverflow_DoesNotModifyStats()
    {
        var archetype = CreateArchetype();

        archetype.AttackBonus = 5;
        archetype.DefenseBonus = int.MaxValue;

        Assert.ThrowsException<OverflowException>(
            () => archetype.LevelUpWithHealthIncrease(4));

        Assert.AreEqual(5, archetype.AttackBonus);
        Assert.AreEqual(int.MaxValue, archetype.DefenseBonus);
        Assert.AreEqual(10, archetype.MaxResource);
        Assert.AreEqual(10, archetype.CurrentResource);
        Assert.AreEqual(2, archetype.RecoveryRate);
    }

    [TestMethod]
    public void LevelUp_NegativeResourceGrowth_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();
        archetype.ResourceMultiplier = -10m;

        Assert.ThrowsException<InvalidOperationException>(
            () => archetype.LevelUpWithHealthIncrease(4));

        Assert.AreEqual(0, archetype.AttackBonus);
        Assert.AreEqual(10, archetype.MaxResource);
        Assert.AreEqual(10, archetype.CurrentResource);
    }

    [TestMethod]
    public void LevelUp_NegativeRecoveryGrowth_ThrowsWithoutModification()
    {
        var archetype = CreateArchetype();
        archetype.RecoveryGrowth = -5;

        Assert.ThrowsException<InvalidOperationException>(
            () => archetype.LevelUpWithHealthIncrease(4));

        Assert.AreEqual(0, archetype.AttackBonus);
        Assert.AreEqual(10, archetype.MaxResource);
        Assert.AreEqual(2, archetype.RecoveryRate);
    }

    [TestMethod]
    public void LevelUp_RecoveryRate_RespectsOneThirdCap()
    {
        var archetype = CreateArchetype();
        archetype.SetRecoveryRate(10);

        archetype.LevelUpWithHealthIncrease(4);

        // MaxResource: 10 + (4 * 3) = 22
        // RecoveryRate: min(22 / 3, 10 + 1) = 7

        Assert.AreEqual(22, archetype.MaxResource);
        Assert.AreEqual(7, archetype.RecoveryRate);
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

        Assert.ThrowsException<InvalidOperationException>(
            () => archetype.LevelUpWithHealthIncrease(4));

        Assert.AreEqual(5, archetype.AttackBonus);
        Assert.AreEqual(3, archetype.DefenseBonus);
        Assert.AreEqual(10, archetype.MaxResource);
        Assert.AreEqual(5, archetype.CurrentResource);
        Assert.AreEqual(2, archetype.RecoveryRate);
    }
}