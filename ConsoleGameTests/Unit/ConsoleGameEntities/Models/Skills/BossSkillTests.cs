using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Skills;

[TestClass]
public class BossSkillTests
{
    private static BossSkill GetBasicBossSkill(int power = 20, int cooldown = 2)
    {
        return new BossSkill
        {
            Name = "Inferno Slam",
            TargetType = TargetType.SingleEnemy,
            Power = power,
            Cooldown = cooldown,
            DamageType = DamageType.Magical
        };
    }

    private static Player GetTargetablePlayer(int health = 100)
    {
        return new Player
        {
            CurrentHealth = health,
            MaxHealth = health,
            Level = 1,
            Archetype = new Archetype() { ResistanceBonus = 0, DefenseBonus = 0 }
        };
    }

    private static BossMonster GetMonsterCaster(int level = 5)
    {
        return new BossMonster
        {
            CurrentHealth = 10,
            Level = level, 
            DodgeChance = 0,
            AggressionLevel = 0
        };
    }

    [TestMethod]
    public void InitializeSkill_SetsPhaseAndResetsCooldown()
    {
        var skill = GetBasicBossSkill();
        skill.ElapsedTime = 99;

        skill.InitializeSkill(1);

        Assert.AreEqual(1, skill.Phase);
        Assert.AreEqual(0, skill.ElapsedTime);
    }

    [TestMethod]
    public void Activate_ThrowsIfNotReady()
    {
        var skill = GetBasicBossSkill();
        skill.ElapsedTime = 1; // Not enough for cooldown of 2

        var monster = GetMonsterCaster();
        var target = GetTargetablePlayer();

        Assert.ThrowsException<SkillCooldownException>(() => { skill.Activate(monster, target); });
    }

    [TestMethod]
    public void Activate_DealsBaseDamage_Phase1()
    {
        var skill = GetBasicBossSkill(power: 30);
        skill.ElapsedTime = 2;
        skill.Phase = 1;

        var monster = GetMonsterCaster();
        var target = GetTargetablePlayer(health: 100);

        skill.Activate(monster, target);

        Assert.AreEqual(70, target.CurrentHealth); // 30 damage
    }

    [TestMethod]
    public void Activate_DealsBonusDamage_Phase2()
    {
        var skill = GetBasicBossSkill(power: 30);
        skill.ElapsedTime = 2;
        skill.Phase = 2;

        var monster = GetMonsterCaster();
        var target = GetTargetablePlayer(health: 100);

        skill.Activate(monster, target);

        Assert.AreEqual(55, target.CurrentHealth); // 30 * 1.5 = 45 damage
    }

    [TestMethod]
    public void Activate_DealsBonusDamage_Phase3()
    {
        var skill = GetBasicBossSkill(power: 30);
        skill.ElapsedTime = 2;
        skill.Phase = 3;

        var monster = GetMonsterCaster();
        var target = GetTargetablePlayer(health: 100);

        skill.Activate(monster, target);

        Assert.AreEqual(40, target.CurrentHealth); // 30 * 2.0 = 60 damage
    }

    [TestMethod]
    public void Activate_AddsSkillToActionLog()
    {
        var skill = GetBasicBossSkill();
        skill.Phase = 1;
        skill.ElapsedTime = 2;

        var monster = GetMonsterCaster();
        var target = GetTargetablePlayer();

        skill.Activate(monster, target);

        Assert.IsTrue(monster.ActionItems.Values.Any(a => a.Contains($"uses {skill.Name}")));
    }
    
    [TestMethod]
    public void Activate_ReadySkill_StartsCooldown()
    {
        var skill = new BossSkill
        {
            Name = "Boss Strike",
            Phase = 1,
            Power = 20,
            Cooldown = 3,
            TargetType = TargetType.SingleEnemy,
            DamageType = DamageType.Martial,
            ElapsedTime = 3
        };

        var caster = new Mock<BossMonster>();
        var target = new Mock<Player>();
        
        skill.Activate(caster.Object, target.Object);

        Assert.AreEqual(0, skill.ElapsedTime);
        target.Verify(
            t => t.TakeDamage(It.IsAny<AttackDamage>()),
            Times.Once);
    }
    
    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-100)]
    public void InitializeSkill_InvalidLevel_DoesNotModifySkill(int level)
    {
        // Arrange
        var skill = GetBasicBossSkill();
        skill.Phase = 3;
        skill.ElapsedTime = 5;

        var originalPhase = skill.Phase;
        var originalElapsedTime = skill.ElapsedTime;
        var originalPower = skill.Power;
        var originalCooldown = skill.Cooldown;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => skill.InitializeSkill(level));

        // Assert
        Assert.AreEqual(originalPhase, skill.Phase);
        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(originalPower, skill.Power);
        Assert.AreEqual(originalCooldown, skill.Cooldown);
    }
    
    [TestMethod]
    public void Activate_NullCaster_ThrowsArgumentNullException()
    {
        // Arrange
        var skill = GetBasicBossSkill();
        skill.Phase = 1;
        skill.ElapsedTime = skill.Cooldown;

        var target = GetTargetablePlayer();

        var originalElapsedTime = skill.ElapsedTime;
        var originalHealth = target.CurrentHealth;

        // Act
        Assert.ThrowsException<ArgumentNullException>(
            () => skill.Activate(null!, target));

        // Assert
        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(originalHealth, target.CurrentHealth);
    }
    
    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(4)]
    [DataRow(int.MaxValue)]
    public void Activate_InvalidPhase_DoesNotResetCooldown(int phase)
    {
        // Arrange
        var skill = GetBasicBossSkill();
        skill.Phase = phase;
        skill.ElapsedTime = skill.Cooldown;

        var caster = GetMonsterCaster();
        var target = GetTargetablePlayer();

        var originalElapsedTime = skill.ElapsedTime;
        var originalHealth = target.CurrentHealth;
        var originalActionCount = caster.ActionItems.Count;

        // Act
        Assert.ThrowsException<InvalidSkillConfigurationException>(
            () => skill.Activate(caster, target));

        // Assert
        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(originalHealth, target.CurrentHealth);
        Assert.AreEqual(originalActionCount, caster.ActionItems.Count);
        Assert.AreEqual(phase, skill.Phase);
    }
    
    [TestMethod]
    public void Activate_NegativePower_DoesNotResetCooldown()
    {
        // Arrange
        var skill = GetBasicBossSkill(power: -10);
        skill.Phase = 1;
        skill.ElapsedTime = skill.Cooldown;

        var caster = GetMonsterCaster();
        var target = GetTargetablePlayer();

        var originalElapsedTime = skill.ElapsedTime;
        var originalHealth = target.CurrentHealth;
        var originalActionCount = caster.ActionItems.Count;

        // Act
        Assert.ThrowsException<ArgumentOutOfRangeException>(
            () => skill.Activate(caster, target));

        // Assert
        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(originalHealth, target.CurrentHealth);
        Assert.AreEqual(originalActionCount, caster.ActionItems.Count);
        Assert.AreEqual(-10, skill.Power);
    }
    
    [TestMethod]
    public void Activate_DamageOverflow_DoesNotResetCooldown()
    {
        // Arrange
        var skill = GetBasicBossSkill(power: int.MaxValue);
        skill.Phase = 3;
        skill.ElapsedTime = skill.Cooldown;

        var caster = GetMonsterCaster();
        var target = GetTargetablePlayer();

        var originalElapsedTime = skill.ElapsedTime;
        var originalHealth = target.CurrentHealth;
        var originalActionCount = caster.ActionItems.Count;

        // Act
        Assert.ThrowsException<OverflowException>(
            () => skill.Activate(caster, target));

        // Assert
        Assert.AreEqual(originalElapsedTime, skill.ElapsedTime);
        Assert.AreEqual(originalHealth, target.CurrentHealth);
        Assert.AreEqual(originalActionCount, caster.ActionItems.Count);

        Assert.AreEqual(int.MaxValue, skill.Power);
        Assert.AreEqual(3, skill.Phase);
    }
    
    [TestMethod]
    public void Activate_TargetThrows_ResetsCooldown()
    {
        // Arrange
        var skill = GetBasicBossSkill();
        skill.Phase = 1;
        skill.ElapsedTime = skill.Cooldown;

        var caster = GetMonsterCaster();

        var targetMock = new Mock<Player>();

        targetMock
            .Setup(t => t.TakeDamage(It.IsAny<AttackDamage>()))
            .Throws(new InvalidOperationException(
                "Simulated target failure."));

        // Act
        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => skill.Activate(caster, targetMock.Object));

        // Assert
        StringAssert.Contains(
            exception.Message,
            "Simulated target failure");

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);

        Assert.IsTrue(
            caster.ActionItems.Values.Any(
                a => a.Contains($"uses {skill.Name}")));

        targetMock.Verify(
            t => t.TakeDamage(It.IsAny<AttackDamage>()),
            Times.Once);
    }
    
    
}