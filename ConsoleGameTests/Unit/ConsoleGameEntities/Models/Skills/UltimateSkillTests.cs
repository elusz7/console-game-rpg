using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Skills;

[TestClass]
public class UltimateSkillTests
{
    private UltimateSkill GetSingleEnemyUltimateSkill(int power = 40, int cooldown = 3)
    {
        return new UltimateSkill
        {
            Name = "Divine Cataclysm",
            Power = power,
            Cooldown = cooldown,
            DamageType = DamageType.Hybrid,
            TargetType = TargetType.SingleEnemy,
            RequiredLevel = 3,
            Cost = 10
        };
    }
    
    private UltimateSkill GetMultipleEnemyUltimateSkill(int power = 40, int cooldown = 3)
    {
        return new UltimateSkill
        {
            Name = "Divine Cataclysm",
            Power = power,
            Cooldown = cooldown,
            DamageType = DamageType.Hybrid,
            TargetType = TargetType.AllEnemies,
            RequiredLevel = 3,
            Cost = 10
        };
    }

    private Player GetPlayerCaster(int level = 5, int resource = 50)
    {
        var archetype = new Archetype(resource)
        {
            DefenseBonus = 0, ResistanceBonus = 0
        };
        return new Player
        {
            Level = level,
            Archetype = archetype
        };
    }

    private Monster GetMonsterCaster(int level = 5)
    {
        return new Monster
        {
            Level = level, DodgeChance = 0
        };
    }

    private Player GetPlayerTarget(int hp = 100)
    {
        var archetype = new Archetype
        {
            DefenseBonus = 0,
            ResistanceBonus = 0
        };

        return new Player
        {
            CurrentHealth = hp,
            MaxHealth = hp,
            Archetype = archetype,
            DodgeChance = 0
        };
    }

    private Monster GetMonsterTarget(int hp = 100)
    {
        return new Monster
        {
            CurrentHealth = hp,
            MaxHealth = hp,
            DefensePower = 0,
            Resistance = 0, DodgeChance = 0
        };
    }

    private List<ITargetable> GetMonsterTargets(int count, int hp = 100)
    {
        return [.. Enumerable.Range(0, count).Select(_ => GetMonsterTarget(hp))];
    }

    private sealed class ThrowingMonster : Monster
    {
        public override AttackResolutionResult TakeDamage(
            AttackDamage attack)
        {
            throw new InvalidOperationException(
                "Simulated monster damage failure.");
        }
    }

    private sealed class ThrowingPlayer : Player
    {
        public override AttackResolutionResult TakeDamage(
            AttackDamage attack)
        {
            throw new InvalidOperationException(
                "Simulated player damage failure.");
        }
    }

    [TestMethod]
    public void InitializeSkill_SetsPowerAndResetsCooldown()
    {
        var skill = GetSingleEnemyUltimateSkill();
        skill.ElapsedTime = 99;

        skill.InitializeSkill(10);

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.Power > 40); // Scaled
    }

    [TestMethod]
    public void Activate_PlayerSingleTarget_DealsDamageAndConsumesResource()
    {
        var skill = GetSingleEnemyUltimateSkill();
        skill.ElapsedTime = 3;
        var player = GetPlayerCaster(level: 5);
        var target = GetMonsterTarget();

        skill.InitializeSkill(player.Level);
        skill.ElapsedTime = skill.Cooldown;
        
        skill.Activate(player, singleEnemy: target);

        if (target.CurrentHealth == target.MaxHealth)
        {
            Assert.IsTrue(target.ActionItems.Values.Any(a => a.Contains("dodged")));
            return;
        }

        Assert.IsTrue(target.CurrentHealth < 100);
        Assert.IsTrue(player.Archetype.CurrentResource < 50);
    }

    [TestMethod]
    public void Activate_MonsterSingleTarget_DealsDamage()
    {
        var skill = GetSingleEnemyUltimateSkill();
        skill.ElapsedTime = 3;
        var monster = GetMonsterCaster(level: 5);
        var target = GetPlayerTarget();
        
        skill.InitializeSkill(monster.Level);
        skill.ElapsedTime = skill.Cooldown;

        skill.Activate(monster, singleEnemy: target);

        Assert.IsTrue(target.CurrentHealth < 100);
    }

    [TestMethod]
    public void Activate_PlayerAllEnemies_DealsDamageToAll()
    {
        var skill = GetMultipleEnemyUltimateSkill();
        skill.TargetType = TargetType.AllEnemies;
        skill.ElapsedTime = 3;

        var player = GetPlayerCaster(level: 5);
        var enemies = GetMonsterTargets(3);
        
        skill.InitializeSkill(player.Level);
        skill.ElapsedTime = skill.Cooldown;

        skill.Activate(player, multipleEnemies: enemies);

        foreach (var enemy in enemies.Cast<Monster>())
        {
            Assert.IsTrue(enemy.CurrentHealth < 100);
        }
    }

    [TestMethod]
    public void Activate_ThrowsIfSkillNotReady()
    {
        var skill = GetSingleEnemyUltimateSkill();
        skill.ElapsedTime = 1;
        var player = GetPlayerCaster();
        var target = GetMonsterTarget();
        
        skill.InitializeSkill(player.Level);

        Assert.ThrowsException<SkillCooldownException>(() =>
            skill.Activate(player, singleEnemy: target)
        );
    }

    [TestMethod]
    public void Activate_ThrowsIfLevelTooLow()
    {
        var skill = GetSingleEnemyUltimateSkill();
        skill.ElapsedTime = 3;

        var player = GetPlayerCaster(level: 2); // Below RequiredLevel
        var target = GetMonsterTarget();

        Assert.ThrowsException<InvalidSkillLevelException>(() =>
            skill.Activate(player, singleEnemy: target)
        );
    }

    [TestMethod]
    public void Activate_ThrowsIfNoTargets()
    {
        var skill = GetSingleEnemyUltimateSkill();
        skill.ElapsedTime = 3;
        var player = GetPlayerCaster();

        Assert.ThrowsException<InvalidTargetException>(() =>
            skill.Activate(player)
        );
    }

    [TestMethod]
    public void Activate_ThrowsIfInsufficientResource()
    {
        var skill = GetSingleEnemyUltimateSkill();
        skill.ElapsedTime = 3;
        var player = GetPlayerCaster(resource: 0);
        var target = GetMonsterTarget();

        Assert.ThrowsException<SkillResourceException>(() =>
            skill.Activate(player, singleEnemy: target)
        );
    }

    [TestMethod]
    public void Activate_AllEnemies_ThrowsMonsterDeathIfAnyDie()
    {
        var skill = GetMultipleEnemyUltimateSkill(power: 200); // guaranteed kill
        skill.TargetType = TargetType.AllEnemies;
        skill.ElapsedTime = 3;

        var player = GetPlayerCaster();
        var enemies = GetMonsterTargets(2, hp: 50);
        
        skill.InitializeSkill(player.Level);
        skill.ElapsedTime = skill.Cooldown;

        var results = skill.Activate(player, null, enemies);

        Assert.AreEqual(2, results.AttackResults.Count(ar => ar.TargetDied));
    }
    
    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-100)]
    public void InitializeSkill_InvalidLevel_DoesNotModifySkill(
        int level)
    {
        // Arrange
        var skill = GetSingleEnemyUltimateSkill();
        skill.ElapsedTime = 10;

        var originalPower = skill.Power;
        var originalCooldown = skill.Cooldown;
        var originalElapsedTime = skill.ElapsedTime;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => skill.InitializeSkill(level));

        // Assert
        Assert.AreEqual(originalPower, skill.Power);
        Assert.AreEqual(originalCooldown, skill.Cooldown);
        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
    }
    
    [TestMethod]
    public void InitializeSkill_ScalingOverflow_DoesNotModifySkill()
    {
        // Arrange
        var skill = GetSingleEnemyUltimateSkill(
            power: int.MaxValue,
            cooldown: 3);

        skill.ElapsedTime = 10;

        var originalPower = skill.Power;
        var originalCooldown = skill.Cooldown;
        var originalElapsedTime = skill.ElapsedTime;

        // Act
        Assert.ThrowsException<OverflowException>(
            () => skill.InitializeSkill(10));

        // Assert
        Assert.AreEqual(originalPower, skill.Power);
        Assert.AreEqual(originalCooldown, skill.Cooldown);
        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
    }
    
    [TestMethod]
    public void Activate_NullCaster_ThrowsArgumentNullException()
    {
        // Arrange
        var skill = GetSingleEnemyUltimateSkill();
        skill.InitializeSkill(5);
        skill.ElapsedTime = skill.Cooldown;

        var target = GetMonsterTarget();

        var originalPower = skill.Power;
        var originalCooldown = skill.Cooldown;
        var originalElapsedTime = skill.ElapsedTime;
        var originalHealth = target.CurrentHealth;

        // Act
        Assert.ThrowsException<ArgumentNullException>(
            () => skill.Activate(null!, singleEnemy: target));

        // Assert
        Assert.AreEqual(originalPower, skill.Power);
        Assert.AreEqual(originalCooldown, skill.Cooldown);
        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(originalHealth, target.CurrentHealth);
    }
    
    [TestMethod]
    public void Activate_NegativePower_DoesNotConsumeResources()
    {
        // Arrange
        var skill = GetSingleEnemyUltimateSkill();
        var player = GetPlayerCaster(level: 5);
        var target = GetMonsterTarget();

        skill.InitializeSkill(player.Level);
        skill.ElapsedTime = skill.Cooldown;
        skill.Power = -10;

        var originalResource = player.Archetype.CurrentResource;
        var originalElapsedTime = skill.ElapsedTime;
        var originalHealth = target.CurrentHealth;
        var originalActionCount = player.ActionItems.Count;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => skill.Activate(player, singleEnemy: target));

        // Assert
        Assert.AreEqual(
            originalResource,
            player.Archetype.CurrentResource);

        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(originalHealth, target.CurrentHealth);
        Assert.AreEqual(originalActionCount, player.ActionItems.Count);
    }
    
    [TestMethod]
    public void Activate_LevelScalingOverflow_DoesNotConsumeResources()
    {
        // Arrange
        var skill = GetSingleEnemyUltimateSkill(
            power: int.MaxValue,
            cooldown: 3);

        skill.InitializeSkill(3);
        skill.ElapsedTime = skill.Cooldown;

        var player = GetPlayerCaster(level: 10);
        var target = GetMonsterTarget();

        var originalResource = player.Archetype.CurrentResource;
        var originalPower = skill.Power;
        var originalCooldown = skill.Cooldown;
        var originalElapsedTime = skill.ElapsedTime;
        var originalHealth = target.CurrentHealth;

        // Act
        Assert.ThrowsException<OverflowException>(
            () => skill.Activate(player, singleEnemy: target));

        // Assert
        Assert.AreEqual(
            originalResource,
            player.Archetype.CurrentResource);

        Assert.AreEqual(originalPower, skill.Power);
        Assert.AreEqual(originalCooldown, skill.Cooldown);
        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(originalHealth, target.CurrentHealth);
    }
    
    [TestMethod]
    public void Activate_InsufficientResources_DoesNotResetCooldown()
    {
        // Arrange
        var skill = GetSingleEnemyUltimateSkill();
        var player = GetPlayerCaster(level: 5, resource: 5);
        var target = GetMonsterTarget();

        skill.InitializeSkill(player.Level);
        skill.ElapsedTime = skill.Cooldown;

        var originalResource = player.Archetype.CurrentResource;
        var originalElapsedTime = skill.ElapsedTime;
        var originalHealth = target.CurrentHealth;
        var originalActionCount = player.ActionItems.Count;

        // Act
        Assert.ThrowsException<SkillResourceException>(
            () => skill.Activate(player, singleEnemy: target));

        // Assert
        Assert.AreEqual(
            originalResource,
            player.Archetype.CurrentResource);

        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(originalHealth, target.CurrentHealth);
        Assert.AreEqual(originalActionCount, player.ActionItems.Count);

        Assert.IsTrue(skill.IsReady);
    }
    
    [TestMethod]
    public void Activate_PlayerTargetThrows_ConsumesResourcesAndResetsCooldown()
    {
        // Arrange
        var skill = GetSingleEnemyUltimateSkill();
        var player = GetPlayerCaster(level: 5, resource: 50);

        var target = new ThrowingMonster
        {
            Name = "Throwing Monster",
            MaxHealth = 100,
            CurrentHealth = 100,
            DodgeChance = 0
        };

        skill.InitializeSkill(player.Level);
        skill.ElapsedTime = skill.Cooldown;

        var originalResource = player.Archetype.CurrentResource;
        var originalHealth = target.CurrentHealth;

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => skill.Activate(player, singleEnemy: target));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Simulated monster damage failure");

        Assert.AreEqual(
            originalResource - skill.Cost,
            player.Archetype.CurrentResource);

        Assert.AreEqual(originalHealth, target.CurrentHealth);

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
    }
    
    [TestMethod]
    public void Activate_MonsterTargetThrows_ResetsCooldown()
    {
        // Arrange
        var skill = GetSingleEnemyUltimateSkill();
        var monster = GetMonsterCaster(level: 5);

        var target = new ThrowingPlayer
        {
            Name = "Throwing Player",
            MaxHealth = 100,
            CurrentHealth = 100,
            DodgeChance = 0,
            Archetype = new Archetype(20)
        };

        skill.InitializeSkill(monster.Level);
        skill.ElapsedTime = skill.Cooldown;

        var originalHealth = target.CurrentHealth;

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => skill.Activate(monster, singleEnemy: target));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Simulated player damage failure");

        Assert.AreEqual(originalHealth, target.CurrentHealth);

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
    }
    
    [TestMethod]
    public void Activate_AllEnemies_SecondTargetThrows_ResetsCooldown()
    {
        // Arrange
        var skill = GetMultipleEnemyUltimateSkill();
        skill.TargetType = TargetType.AllEnemies;

        var player = GetPlayerCaster(level: 5, resource: 50);

        var firstTarget = GetMonsterTarget(hp: 100);

        var secondTarget = new ThrowingMonster
        {
            Name = "Throwing Monster",
            MaxHealth = 100,
            CurrentHealth = 100,
            DodgeChance = 0
        };

        var targets = new List<ITargetable>
        {
            firstTarget,
            secondTarget
        };

        skill.InitializeSkill(player.Level);
        skill.ElapsedTime = skill.Cooldown;

        var originalResource = player.Archetype.CurrentResource;
        var originalFirstHealth = firstTarget.CurrentHealth;
        var originalSecondHealth = secondTarget.CurrentHealth;

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => skill.Activate(
                player,
                multipleEnemies: targets));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Simulated monster damage failure");

        // First target was successfully damaged.
        Assert.IsTrue(firstTarget.CurrentHealth < originalFirstHealth);

        // Second target threw before taking damage.
        Assert.AreEqual(
            originalSecondHealth,
            secondTarget.CurrentHealth);

        // Partial execution still consumes resources.
        Assert.AreEqual(
            originalResource - skill.Cost,
            player.Archetype.CurrentResource);

        // The ultimate enters cooldown.
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
    }
    
    [DataTestMethod]
    [DataRow(1, 40, 4)]
    [DataRow(3, 40, 4)]
    [DataRow(5, 40, 4)]
    [DataRow(8, 80, 3)]
    [DataRow(10, 120, 3)]
    [DataRow(15, 160, 4)]
    [DataRow(20, 240, 3)]
    public void InitializeSkill_LevelScaling_CalculatesExactPowerAndCooldown(
        int level,
        int expectedPower,
        int expectedCooldown)
    {
        // Arrange
        var skill = GetSingleEnemyUltimateSkill(
            power: 40,
            cooldown: 3);

        // Act
        skill.InitializeSkill(level);

        // Assert
        Assert.AreEqual(expectedPower, skill.Power);
        Assert.AreEqual(expectedCooldown, skill.Cooldown);

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsFalse(skill.IsReady);
        Assert.IsTrue(skill.IsOnCooldown);
    }

    [DataTestMethod]
    [DataRow(5)]
    [DataRow(10)]
    [DataRow(15)]
    [DataRow(20)]
    public void InitializeSkill_RepeatedInitialization_DoesNotCompoundScaling(
        int level)
    {
        // Arrange
        var skill = GetSingleEnemyUltimateSkill(
            power: 40,
            cooldown: 3);

        skill.InitializeSkill(level);

        var expectedPower = skill.Power;
        var expectedCooldown = skill.Cooldown;

        // Act and Assert
        for (var attempt = 0; attempt < 3; attempt++)
        {
            skill.ElapsedTime = skill.Cooldown + 1;

            skill.InitializeSkill(level);

            Assert.AreEqual(
                expectedPower,
                skill.Power,
                $"Power compounded during initialization {attempt + 1}.");

            Assert.AreEqual(
                expectedCooldown,
                skill.Cooldown,
                $"Cooldown compounded during initialization {attempt + 1}.");

            Assert.AreEqual(0, skill.ElapsedTime);
            Assert.IsFalse(skill.IsReady);
        }
    }
    
    [TestMethod]
    public void InitializeSkill_DifferentLevels_ScalesFromOriginalBaseline()
    {
        // Arrange
        var skill = GetSingleEnemyUltimateSkill(
            power: 40,
            cooldown: 3);

        // Include both increasing and decreasing levels.
        var levels = new[] { 5, 10, 15, 20, 3, 10 };

        // Act and Assert
        foreach (var level in levels)
        {
            // A fresh skill represents the correct baseline.
            var expectedSkill = GetSingleEnemyUltimateSkill(
                power: 40,
                cooldown: 3);

            expectedSkill.InitializeSkill(level);

            skill.InitializeSkill(level);

            Assert.AreEqual(
                expectedSkill.Power,
                skill.Power,
                $"Incorrect power at level {level}.");

            Assert.AreEqual(
                expectedSkill.Cooldown,
                skill.Cooldown,
                $"Incorrect cooldown at level {level}.");

            Assert.AreEqual(0, skill.ElapsedTime);
            Assert.IsFalse(skill.IsReady);
        }
    }
    
    [TestMethod]
    public void Clone_DifferentCharacterLevels_ProgressIndependently()
    {
        // Arrange
        var definition = GetSingleEnemyUltimateSkill(
            power: 40,
            cooldown: 3);

        var firstSkill = definition.Clone();
        var secondSkill = definition.Clone();

        // Act
        firstSkill.InitializeSkill(10);
        secondSkill.InitializeSkill(20);

        // Assert
        Assert.AreNotSame(definition, firstSkill);
        Assert.AreNotSame(definition, secondSkill);
        Assert.AreNotSame(firstSkill, secondSkill);

        Assert.AreEqual(120, firstSkill.Power);
        Assert.AreEqual(3, firstSkill.Cooldown);

        Assert.AreEqual(240, secondSkill.Power);
        Assert.AreEqual(3, secondSkill.Cooldown);

        Assert.AreEqual(40, definition.Power);
        Assert.AreEqual(3, definition.Cooldown);

        // Charging the first ultimate cannot charge the second.
        for (var turn = 0; turn < firstSkill.Cooldown; turn++)
        {
            firstSkill.UpdateElapsedTime();
        }

        Assert.IsTrue(firstSkill.IsReady);
        Assert.IsFalse(secondSkill.IsReady);

        Assert.AreEqual(0, secondSkill.ElapsedTime);

        firstSkill.Reset();

        Assert.AreEqual(0, firstSkill.ElapsedTime);
        Assert.AreEqual(240, secondSkill.Power);
        Assert.AreEqual(40, definition.Power);
    }

    [TestMethod]
    public void Clone_InitializedUltimate_PreservesOriginalScalingBaseline()
    {
        // Arrange
        var skill = GetSingleEnemyUltimateSkill(
            power: 40,
            cooldown: 3);

        skill.InitializeSkill(10);

        Assert.AreEqual(120, skill.Power);
        Assert.AreEqual(3, skill.Cooldown);

        var clone = skill.Clone();

        // Act
        clone.InitializeSkill(20);

        // Assert
        Assert.AreNotSame(skill, clone);

        Assert.AreEqual(240, clone.Power);
        Assert.AreEqual(3, clone.Cooldown);

        // The original runtime skill remains unchanged.
        Assert.AreEqual(120, skill.Power);
        Assert.AreEqual(3, skill.Cooldown);
    }
    
    [TestMethod]
    public void InitializeSkill_FirstInitializationFails_CanRetryWithCorrectedBaseline()
    {
        // Arrange
        var skill = GetSingleEnemyUltimateSkill(
            power: int.MaxValue,
            cooldown: 3);

        skill.ElapsedTime = 10;

        // Act
        Assert.ThrowsException<OverflowException>(
            () => skill.InitializeSkill(10));

        // Verify the failed initialization did not modify
        // the visible skill state.
        Assert.AreEqual(int.MaxValue, skill.Power);
        Assert.AreEqual(3, skill.Cooldown);
        Assert.AreEqual(10, skill.ElapsedTime);

        // Correct the invalid definition and retry.
        skill.Power = 40;

        skill.InitializeSkill(10);

        // Assert
        Assert.AreEqual(120, skill.Power);
        Assert.AreEqual(3, skill.Cooldown);
        Assert.AreEqual(0, skill.ElapsedTime);
    }
    
    
}