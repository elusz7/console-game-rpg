using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Skills;

[TestClass]
public class SupportSkillTests
{
    private SupportSkill GetBasicSupportSkill()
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
            SupportEffect = (int)SupportEffectType.Boost,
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
                AttackBonus = 0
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
            CurrentHealth = 50
        };
    }

    private sealed class ThrowingPlayer : Player
    {
        public override void Heal(int regainedHealth)
        {
            throw new InvalidOperationException(
                "Simulated healing failure.");
        }
    }

    private sealed class ThrowingMonster : Monster
    {
        public override void Heal(int regainedHealth)
        {
            throw new InvalidOperationException(
                "Simulated healing failure.");
        }
    }

    [TestMethod]
    public void Activate_SelfBoostsStat()
    {
        var skill = GetBasicSupportSkill();
        var player = new Player { Level = 2, Archetype = new Archetype { AttackBonus = 0 } };
        int original = player.GetStat(StatType.Attack);

        skill.Activate(player);

        Assert.AreEqual(original + skill.Power, player.GetStat(StatType.Attack));
    }

    [TestMethod]
    public void Activate_FailsIfOnCooldown()
    {
        var skill = GetBasicSupportSkill();

        var player = new Player { Level = 2, Archetype = new Archetype { AttackBonus = 0 } };
        skill.Activate(player); // Use it once
        Assert.ThrowsException<SkillCooldownException>(() => skill.Activate(player));
    }

    [TestMethod]
    public void UpdateElapsedTime_RemovesExpiredEffect()
    {
        var skill = GetBasicSupportSkill();
        var player = new Player { Level = 2, Archetype = new Archetype { AttackBonus = 0 } };
        skill.Activate(player);

        // Simulate turns passing
        skill.UpdateElapsedTime(); // now 1 turn left
        skill.UpdateElapsedTime(); // now 0, should expire
        
        Assert.AreEqual(2, skill.ElapsedTime);
    }

    [TestMethod]
    public void Activate_DoesNotStackOnSameTarget()
    {
        var skill = GetBasicSupportSkill();
        var player = new Player { Level = 2, Archetype = new Archetype { AttackBonus = 0 } };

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

        var originalResource = player.Archetype.CurrentResource;
        var originalHealth = player.CurrentHealth;

        // Act
        var result = skill.Activate(player);

        // Assert
        Assert.IsNotNull(result);

        Assert.AreEqual(
            originalHealth + skill.Power,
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
        // Arrange
        var skill = GetBasicSupportSkill();

        skill.Name = "Test Multi-Target Support";
        skill.TargetType = TargetType.AllEnemies;
        skill.SupportEffect = SupportEffectType.Reduce;
        skill.StatAffected = StatType.Health;
        skill.Duration = 0;
        skill.Power = 10;
        skill.Cost = 5;

        var player = CreatePlayer();

        var firstMonster = CreateMonster();

        var secondMonster = new ThrowingMonster
        {
            Name = "Throwing Monster",
            Level = 1,
            MaxHealth = 100,
            CurrentHealth = 50
        };

        var targets = new List<ITargetable>
        {
            firstMonster,
            secondMonster
        };

        var originalResource = player.Archetype.CurrentResource;
        var originalFirstHealth = firstMonster.CurrentHealth;
        var originalSecondHealth = secondMonster.CurrentHealth;

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => skill.Activate(player, multipleEnemies: targets));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Simulated healing failure");

        // First target was successfully affected.
        Assert.AreEqual(
            originalFirstHealth + skill.Power,
            firstMonster.CurrentHealth);

        // Second target failed without changing health.
        Assert.AreEqual(
            originalSecondHealth,
            secondMonster.CurrentHealth);

        // Partial success counts as a spent skill.
        Assert.AreEqual(
            originalResource - skill.Cost,
            player.Archetype.CurrentResource);

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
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
}