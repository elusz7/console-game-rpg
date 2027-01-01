using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces;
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
public class BossSkillTests
{
    private static BossSkill CreateSkill(int power = 30, int cooldown = 2, int phase = 1, DamageType damageType = DamageType.Magical)
        => new()
        {
            Name = "Inferno Slam",
            RequiredLevel = 3,
            TargetType = TargetType.SingleEnemy,
            Power = power,
            Cooldown = cooldown,
            ElapsedTime = cooldown,
            Phase = phase,
            DamageType = damageType,
            SkillCategory = SkillCategory.Ultimate
        };

    private static IRandomProvider CreateRandom(double roll = 0.9)
    {
        var random = new Mock<IRandomProvider>(MockBehavior.Strict);
        random.Setup(r => r.NextDouble()).Returns(roll);
        return random.Object;
    }

    private static BossMonster CreateBoss(int level = 5, decimal attack = 100M)
        => new(CreateRandom())
        {
            Name = "Test boss",
            Level = level,
            ThreatLevel = ThreatLevel.Boss,
            CurrentHealth = 100,
            MaxHealth = 100,
            AttackPower = attack,
            DodgeChance = 0M,
            AggressionLevel = 0M
        };

    private static Player CreatePlayer(int health = 100, decimal defense = 0M, decimal resistance = 0M, double roll = 0.9)
        => new(CreateRandom(roll))
        {
            Name = "Test player",
            Level = 5,
            CurrentHealth = health,
            MaxHealth = health,
            DodgeChance = 0M,
            Archetype = new Archetype(50)
            {
                DefenseBonus = defense,
                ResistanceBonus = resistance,
                AttackBonus = 100M,
                MagicBonus = 100M
            }
        };

    private static ActiveEffect RegisterStatus(ITargetable target, ElementalStatusEffectType status, decimal power)
    {
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(status), power, 3);
        target.ActiveEffectManager.Register(effect);
        return effect;
    }

    private static ActiveEffect RegisterStatModifier(ITargetable target, StatType stat, SupportEffectType type, decimal power)
    {
        var skill = new SupportSkill { Name = "Stat modifier", StatAffected = stat, SupportEffect = type };
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill), power, 2, sourceSkill: skill);
        target.ActiveEffectManager.Register(effect);
        return effect;
    }

    private static void AssertActivationUnchanged(BossSkill skill, BossMonster boss, Player target)
    {
        Assert.AreEqual(2, skill.ElapsedTime);
        Assert.IsTrue(skill.IsReady);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(50, target.Archetype.CurrentResource);
        Assert.AreEqual(0, boss.ActionItems.Count);
        Assert.AreEqual(0, target.ActionItems.Count);
    }

    // Initialization and charging

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(20)]
    public void InitializeSkill_SetsPhaseOneAndResetsCooldownWithoutRescaling(int level)
    {
        var skill = CreateSkill(phase: 3);
        skill.ElapsedTime = 99;

        skill.InitializeSkill(level);

        Assert.AreEqual(1, skill.Phase);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.AreEqual(30, skill.Power);
        Assert.AreEqual(2, skill.Cooldown);
        Assert.IsTrue(skill.IsOnCooldown);
        Assert.IsFalse(skill.IsReady);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-100)]
    public void InitializeSkill_InvalidLevel_DoesNotModifySkill(int level)
    {
        var skill = CreateSkill(phase: 3);
        skill.ElapsedTime = 5;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.InitializeSkill(level));

        Assert.AreEqual(3, skill.Phase);
        Assert.AreEqual(5, skill.ElapsedTime);
        Assert.AreEqual(30, skill.Power);
        Assert.AreEqual(2, skill.Cooldown);
    }

    [DataTestMethod]
    [DataRow(-10, 2)]
    [DataRow(30, -1)]
    public void InitializeSkill_InvalidConfiguration_DoesNotModifySkill(int power, int cooldown)
    {
        var skill = CreateSkill(power: power, cooldown: cooldown, phase: 3);
        skill.ElapsedTime = 5;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.InitializeSkill(5));

        Assert.AreEqual(3, skill.Phase);
        Assert.AreEqual(5, skill.ElapsedTime);
        Assert.AreEqual(power, skill.Power);
        Assert.AreEqual(cooldown, skill.Cooldown);
    }

    [TestMethod]
    public void InitializeSkill_MaximumValues_DoNotOverflow()
    {
        var skill = CreateSkill(power: int.MaxValue, cooldown: int.MaxValue, phase: 3);

        skill.InitializeSkill(int.MaxValue);

        Assert.AreEqual(1, skill.Phase);
        Assert.AreEqual(int.MaxValue, skill.Power);
        Assert.AreEqual(int.MaxValue, skill.Cooldown);
        Assert.AreEqual(0, skill.ElapsedTime);
    }

    [TestMethod]
    public void IsReady_RequiresFullChargeAndResetPreservesPhase()
    {
        var skill = CreateSkill(phase: 3);
        skill.Reset();

        Assert.AreEqual(3, skill.Phase);
        Assert.IsFalse(skill.IsReady);
        skill.UpdateElapsedTime();
        Assert.IsFalse(skill.IsReady);
        skill.UpdateElapsedTime();
        Assert.IsTrue(skill.IsReady);
        Assert.IsFalse(skill.IsOnCooldown);
        skill.UpdateElapsedTime();
        Assert.IsTrue(skill.IsReady);
    }

    [TestMethod]
    public void InitializeSkill_ZeroCooldown_IsImmediatelyReady()
    {
        var skill = CreateSkill(cooldown: 0);
        skill.InitializeSkill(5);

        Assert.AreEqual(1, skill.Phase);
        Assert.IsTrue(skill.IsReady);

        skill.Activate(CreateBoss(), CreatePlayer());

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsReady);
    }

    // Phase multipliers and effective percentage damage

    [DataTestMethod]
    [DataRow(1, 30.0, 30)]
    [DataRow(2, 36.0, 36)]
    [DataRow(3, 43.5, 44)]
    public void Activate_EachPhase_AppliesPercentagePowerAndPhaseMultiplier(int phase, double incoming, int finalDamage)
    {
        var skill = CreateSkill(phase: phase);
        var boss = CreateBoss();
        var target = CreatePlayer();

        Assert.AreEqual((decimal)incoming, skill.CalculateDamagePower(boss));

        var result = skill.Activate(boss, target);
        var attack = result.AttackResults.Single();

        Assert.AreSame(skill, result.Skill);
        Assert.IsTrue(result.HasAttackResults);
        Assert.IsFalse(result.HasSupportResults);
        Assert.AreEqual((decimal)incoming, attack.IncomingStandardDamage);
        Assert.AreEqual(finalDamage, attack.FinalStandardDamage);
        Assert.AreEqual(DamageType.Magical, attack.StandardDamageType);
        Assert.AreEqual(0M, attack.IncomingElementalDamage);
        Assert.AreEqual(0, attack.FinalElementalDamage);
        Assert.IsNull(attack.Element);
        Assert.IsFalse(attack.IsDodged);
        Assert.IsFalse(attack.TargetDied);
        Assert.AreEqual(100 - finalDamage, target.CurrentHealth);
        Assert.AreEqual(50, target.Archetype.CurrentResource);
        Assert.AreEqual(phase, skill.Phase);
        Assert.AreEqual(30, skill.Power);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsFalse(skill.IsReady);
        CollectionAssert.Contains(boss.ActionItems.Values.ToList(), "Test boss uses Inferno Slam!");
    }

    [DataTestMethod]
    [DataRow(1, 22.5)]
    [DataRow(2, 27.0)]
    [DataRow(3, 32.625)]
    public void CalculateDamagePower_PreservesFractionalPowerUntilResolution(int phase, double expected)
    {
        var skill = CreateSkill(phase: phase);
        var boss = CreateBoss(attack: 75M);

        Assert.AreEqual((decimal)expected, skill.CalculateDamagePower(boss));
        Assert.AreEqual((decimal)expected, skill.CreateAttackDamage(boss).StandardDamage);
        Assert.AreEqual(30, skill.Power);
        Assert.AreEqual(2, skill.ElapsedTime);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, 36.0)]
    [DataRow(DamageType.Magical, 32.4)]
    [DataRow(DamageType.Hybrid, 34.2)]
    public void CalculateDamagePower_UsesConfiguredEffectiveOffensiveStat(DamageType type, double expected)
    {
        var boss = CreateBoss(attack: 90M);
        var boost = RegisterStatModifier(boss, StatType.Attack, SupportEffectType.Boost, 10M);
        var skill = CreateSkill(phase: 2, damageType: type);

        Assert.AreEqual(100M, boss.GetStat(StatType.Attack));
        Assert.AreEqual(90M, boss.GetStat(StatType.Magic));
        Assert.AreEqual((decimal)expected, skill.CalculateDamagePower(boss));
        Assert.AreEqual((decimal)expected, skill.CalculateDamagePower(boss));
        Assert.AreEqual(90M, boss.GetBaseStat(StatType.Attack));
        Assert.AreEqual(2, boost.RemainingDuration);
    }

    [TestMethod]
    public void CreateAttackDamage_AppliesCorruptedAfterPhaseScalingAndOmitsElementalDamage()
    {
        var skill = CreateSkill(phase: 3);
        var boss = CreateBoss();
        boss.ElementalPower = 20;
        var corrupted = RegisterStatus(boss, ElementalStatusEffectType.Corrupted, 2.25M);

        var attack = skill.CreateAttackDamage(boss);

        Assert.AreEqual(43.5M, skill.CalculateDamagePower(boss));
        Assert.AreEqual(41.25M, attack.StandardDamage);
        Assert.AreEqual(DamageType.Magical, attack.DamageType);
        Assert.AreEqual(0M, attack.ElementalDamage);
        Assert.IsNull(attack.Element);
        Assert.AreEqual(3, corrupted.RemainingDuration);
        Assert.IsTrue(skill.IsReady);
    }

    [TestMethod]
    public void Activate_LargePower_ClampsToMaximumInsteadOfOverflowing()
    {
        var skill = CreateSkill(power: int.MaxValue, phase: 3);
        var boss = CreateBoss(attack: 100M);

        Assert.AreEqual(int.MaxValue * 1.45M, skill.CalculateDamagePower(boss));
        Assert.AreEqual((decimal)int.MaxValue, skill.CreateAttackDamage(boss).StandardDamage);
        Assert.AreEqual(int.MaxValue, skill.Power);
        Assert.AreEqual(3, skill.Phase);
        Assert.IsTrue(skill.IsReady);

        var target = CreatePlayer();
        var attack = skill.Activate(boss, target).AttackResults.Single();

        Assert.AreEqual((decimal)int.MaxValue, attack.IncomingStandardDamage);
        Assert.AreEqual(int.MaxValue, attack.FinalStandardDamage);
        Assert.IsTrue(attack.TargetDied);
        Assert.AreEqual(100 - int.MaxValue, target.CurrentHealth);
        Assert.AreEqual(0, skill.ElapsedTime);
    }

    // Combat resolution

    [DataTestMethod]
    [DataRow(DamageType.Martial, 24)]
    [DataRow(DamageType.Magical, 28)]
    [DataRow(DamageType.Hybrid, 30)]
    public void Activate_PhaseTwo_UsesDamageTypeSpecificMitigation(DamageType type, int expected)
    {
        var skill = CreateSkill(phase: 2, damageType: type);
        var boss = CreateBoss();
        var target = CreatePlayer(defense: 12M, resistance: 8M);

        var attack = skill.Activate(boss, target).AttackResults.Single();

        Assert.AreEqual(36M, attack.IncomingStandardDamage);
        Assert.AreEqual(type, attack.StandardDamageType);
        Assert.AreEqual(expected, attack.FinalStandardDamage);
        Assert.AreEqual(100 - expected, target.CurrentHealth);
    }

    [TestMethod]
    public void Activate_FractionalModifiers_RoundsOnlyAfterMitigation()
    {
        var skill = CreateSkill(phase: 3);
        var boss = CreateBoss();
        var target = CreatePlayer(resistance: 4.5M);
        RegisterStatus(boss, ElementalStatusEffectType.Corrupted, 2.25M);
        RegisterStatus(target, ElementalStatusEffectType.Blinded, 1.75M);

        // 43.5 - 2.25 + 1.75 = 43; 43 - 4.5 = 38.5, rounded to 39.
        var attack = skill.Activate(boss, target).AttackResults.Single();

        Assert.AreEqual(43M, attack.IncomingStandardDamage);
        Assert.AreEqual(39, attack.FinalStandardDamage);
        Assert.AreEqual(61, target.CurrentHealth);
    }

    [TestMethod]
    public void Activate_PositiveDamageBelowOne_ResolvesToMinimumStandardDamage()
    {
        var skill = CreateSkill(power: 10);
        var boss = CreateBoss(attack: 2.5M);
        var target = CreatePlayer(resistance: 50M);

        var attack = skill.Activate(boss, target).AttackResults.Single();

        Assert.AreEqual(0.25M, attack.IncomingStandardDamage);
        Assert.AreEqual(1, attack.FinalStandardDamage);
        Assert.AreEqual(99, target.CurrentHealth);
    }

    [TestMethod]
    public void Activate_LethalDamage_ReturnsTargetDeathAndStartsCooldown()
    {
        var skill = CreateSkill(phase: 3);
        var boss = CreateBoss();
        var target = CreatePlayer(health: 30);

        var attack = skill.Activate(boss, target).AttackResults.Single();

        Assert.IsTrue(attack.TargetDied);
        Assert.AreEqual(44, attack.FinalStandardDamage);
        Assert.IsTrue(target.CurrentHealth <= 0);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsFalse(skill.IsReady);
    }

    [TestMethod]
    public void Activate_DodgedAttack_StillStartsCooldownAndLogsActivation()
    {
        var skill = CreateSkill(phase: 2);
        var boss = CreateBoss();
        var target = CreatePlayer(roll: 0.0);
        target.DodgeChance = 0.25M;

        var attack = skill.Activate(boss, target).AttackResults.Single();

        Assert.IsTrue(attack.IsDodged);
        Assert.AreEqual(36M, attack.IncomingStandardDamage);
        Assert.AreEqual(0, attack.FinalStandardDamage);
        Assert.IsFalse(attack.TargetDied);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.AreEqual(2, skill.Phase);
        Assert.IsFalse(skill.IsReady);
        CollectionAssert.Contains(boss.ActionItems.Values.ToList(), "Test boss uses Inferno Slam!");
    }

    [TestMethod]
    public void Activate_ReadySkill_AppliesOneAttackAndStartsCooldownBeforeTargetResolution()
    {
        var skill = CreateSkill();
        var boss = CreateBoss();
        var target = new Mock<Player>();
        target.Setup(t => t.TakeDamage(It.IsAny<AttackDamage>()))
            .Returns((AttackDamage attack) =>
            {
                Assert.AreEqual(0, skill.ElapsedTime);
                Assert.IsFalse(skill.IsReady);
                Assert.AreEqual(30M, attack.StandardDamage);
                return new AttackResolutionResult(30M, 30, DamageType.Magical, 0M, 0, null, false, false);
            });

        var result = skill.Activate(boss, target.Object);

        Assert.AreEqual(1, result.AttackResults.Count);
        Assert.AreEqual(0, skill.ElapsedTime);
        target.Verify(t => t.TakeDamage(It.IsAny<AttackDamage>()), Times.Once);
    }

    [TestMethod]
    public void Activate_AfterUse_RequiresFullRechargeWithoutResettingPhase()
    {
        var skill = CreateSkill(phase: 2);
        var boss = CreateBoss();
        var target = CreatePlayer();

        skill.Activate(boss, target);
        skill.UpdateElapsedTime();

        Assert.ThrowsException<SkillCooldownException>(() => skill.Activate(boss, target));
        Assert.AreEqual(64, target.CurrentHealth);
        Assert.AreEqual(1, skill.ElapsedTime);
        skill.UpdateElapsedTime();
        Assert.IsTrue(skill.IsReady);

        skill.Activate(boss, target);

        Assert.AreEqual(28, target.CurrentHealth);
        Assert.AreEqual(2, skill.Phase);
        Assert.AreEqual(0, skill.ElapsedTime);
    }

    [TestMethod]
    public void Activate_TargetThrows_ResetsCooldownAndRetainsActionLog()
    {
        var skill = CreateSkill(phase: 2);
        var boss = CreateBoss();
        var target = new Mock<Player>();
        target.Setup(t => t.TakeDamage(It.IsAny<AttackDamage>()))
            .Throws(new InvalidOperationException("Simulated target failure."));

        var exception = Assert.ThrowsException<InvalidOperationException>(() => skill.Activate(boss, target.Object));

        StringAssert.Contains(exception.Message, "Simulated target failure");
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
        Assert.AreEqual(2, skill.Phase);
        CollectionAssert.Contains(boss.ActionItems.Values.ToList(), "Test boss uses Inferno Slam!");
        target.Verify(t => t.TakeDamage(It.IsAny<AttackDamage>()), Times.Once);
    }

    // Validation before activation is committed

    [TestMethod]
    public void Activate_ThrowsIfNotReady()
    {
        var skill = CreateSkill();
        var boss = CreateBoss();
        var target = CreatePlayer();
        skill.ElapsedTime = 1;

        Assert.ThrowsException<SkillCooldownException>(() => skill.Activate(boss, target));

        Assert.AreEqual(1, skill.ElapsedTime);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(0, boss.ActionItems.Count);
    }

    [TestMethod]
    public void Activate_NullCaster_ThrowsArgumentNullException()
    {
        var skill = CreateSkill();
        var target = CreatePlayer();

        Assert.ThrowsException<ArgumentNullException>(() => skill.Activate(null!, target));

        Assert.IsTrue(skill.IsReady);
        Assert.AreEqual(2, skill.ElapsedTime);
        Assert.AreEqual(100, target.CurrentHealth);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(4)]
    [DataRow(int.MaxValue)]
    public void Activate_InvalidPhase_DoesNotResetCooldown(int phase)
    {
        var skill = CreateSkill(phase: phase);
        var boss = CreateBoss();
        var target = CreatePlayer();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.CalculateDamagePower(boss));
        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(boss, target));

        Assert.AreEqual(phase, skill.Phase);
        AssertActivationUnchanged(skill, boss, target);
    }

    [TestMethod]
    public void Activate_NegativePower_DoesNotResetCooldown()
    {
        var skill = CreateSkill(power: -10);
        var boss = CreateBoss();
        var target = CreatePlayer();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.Activate(boss, target));

        Assert.AreEqual(-10, skill.Power);
        AssertActivationUnchanged(skill, boss, target);
    }

    [DataTestMethod]
    [DataRow(0.0, 30, 0.0)]
    [DataRow(100.0, 0, 0.0)]
    [DataRow(100.0, 30, 36.0)]
    [DataRow(100.0, 30, 40.0)]
    public void Activate_SuppressedDamage_DoesNotSpendCharge(double attackPower, int power, double corrupted)
    {
        var skill = CreateSkill(power: power, phase: 2);
        var boss = CreateBoss(attack: (decimal)attackPower);
        var target = CreatePlayer();
        if (corrupted > 0)
            RegisterStatus(boss, ElementalStatusEffectType.Corrupted, (decimal)corrupted);

        Assert.AreEqual(0M, skill.CreateAttackDamage(boss).StandardDamage);
        Assert.ThrowsException<AttackException>(() => skill.Activate(boss, target));

        AssertActivationUnchanged(skill, boss, target);
    }

    [TestMethod]
    public void Activate_InvalidDamageType_RejectsBeforeSpendingCharge()
    {
        var skill = CreateSkill(damageType: (DamageType)999);
        var boss = CreateBoss();
        var target = CreatePlayer();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(boss, target));

        AssertActivationUnchanged(skill, boss, target);
    }

    [TestMethod]
    public void Activate_BossBelowRequiredLevel_RejectsBeforeSpendingCharge()
    {
        var skill = CreateSkill();
        var boss = CreateBoss(level: 2);
        var target = CreatePlayer();

        Assert.ThrowsException<InvalidSkillLevelException>(() => skill.Activate(boss, target));

        AssertActivationUnchanged(skill, boss, target);
    }

    [TestMethod]
    public void Activate_BossBelowMinimumThreatLevel_RejectsBeforeSpendingCharge()
    {
        var skill = CreateSkill();
        skill.MinimumThreatLevel = ThreatLevel.Boss;
        var boss = CreateBoss();
        boss.ThreatLevel = ThreatLevel.Elite;
        var target = CreatePlayer();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(boss, target));

        AssertActivationUnchanged(skill, boss, target);
    }

    [TestMethod]
    public void Activate_OrdinaryMonsterCaster_RejectsEvenWhenThreatLevelIsBoss()
    {
        var skill = CreateSkill();
        var caster = new Monster(CreateRandom()) { Name = "Not a boss", Level = 5, AttackPower = 100M, ThreatLevel = ThreatLevel.Boss };
        var target = CreatePlayer();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.CalculateDamagePower(caster));
        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(caster, target));

        Assert.AreEqual(2, skill.ElapsedTime);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(0, caster.ActionItems.Count);
    }

    [TestMethod]
    public void Activate_PlayerCaster_RejectsWithoutSpendingResourceOrCharge()
    {
        var skill = CreateSkill();
        var caster = CreatePlayer();
        var target = CreateBoss();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.CalculateDamagePower(caster));
        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(caster, target));

        Assert.AreEqual(2, skill.ElapsedTime);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(50, caster.Archetype.CurrentResource);
        Assert.AreEqual(0, caster.ActionItems.Count);
    }

    [TestMethod]
    public void Activate_MissingSingleTarget_RejectsBeforeSpendingCharge()
    {
        var skill = CreateSkill();
        var boss = CreateBoss();

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(boss));

        Assert.AreEqual(2, skill.ElapsedTime);
        Assert.AreEqual(0, boss.ActionItems.Count);
    }

    [TestMethod]
    public void Activate_MonsterTarget_RejectsBeforeSpendingCharge()
    {
        var skill = CreateSkill();
        var boss = CreateBoss();
        var target = CreateBoss();

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(boss, target));

        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(2, skill.ElapsedTime);
        Assert.AreEqual(0, boss.ActionItems.Count);
    }

    [DataTestMethod]
    [DataRow(TargetType.Self)]
    [DataRow(TargetType.AllEnemies)]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    public void Activate_NonSingleEnemyTargetType_RejectsBeforeSpendingCharge(TargetType targetType)
    {
        var skill = CreateSkill();
        skill.TargetType = targetType;
        var boss = CreateBoss();
        var target = CreatePlayer();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(boss, target, [target]));

        AssertActivationUnchanged(skill, boss, target);
    }

    // Boss phase integration and cloning

    [TestMethod]
    public void Activate_AfterBossPhaseTransition_UsesUpdatedPhaseAndAttackPower()
    {
        var boss = CreateBoss();
        var skill = CreateSkill();
        boss.Skills.Add(skill);

        // Boss loses phase one: 100 * 0.75 + level 5 * 0.20 = 76 attack.
        var phaseChange = boss.TakeDamage(new AttackDamage(100M, DamageType.Martial, 0M, null));

        Assert.IsFalse(phaseChange.TargetDied);
        Assert.AreEqual(2, boss.CurrentPhase);
        Assert.AreEqual(2, skill.Phase);
        Assert.AreEqual(76M, boss.AttackPower);
        Assert.IsTrue(skill.IsReady);

        var target = CreatePlayer();
        var attack = skill.Activate(boss, target).AttackResults.Single();

        // 76 * 30% * 1.20 = 27.36, rounded to 27.
        Assert.AreEqual(27.36M, attack.IncomingStandardDamage);
        Assert.AreEqual(27, attack.FinalStandardDamage);
        Assert.AreEqual(73, target.CurrentHealth);
        Assert.AreEqual(0, skill.ElapsedTime);
    }

    [TestMethod]
    public void Clone_PreservesConfigurationAndPhaseButNotRuntimeChargeOrIdentity()
    {
        var skill = CreateSkill(phase: 3, damageType: DamageType.Hybrid);
        skill.Id = 42;
        skill.Description = "Test boss ability";
        skill.IsCore = true;
        skill.SkillType = "Boss";
        skill.Cost = 12;
        skill.MinimumThreatLevel = ThreatLevel.Boss;

        var clone = skill.Clone();

        Assert.AreNotSame(skill, clone);
        Assert.AreEqual(skill.Name, clone.Name);
        Assert.AreEqual(skill.Description, clone.Description);
        Assert.AreEqual(skill.IsCore, clone.IsCore);
        Assert.AreEqual(skill.RequiredLevel, clone.RequiredLevel);
        Assert.AreEqual(skill.Cost, clone.Cost);
        Assert.AreEqual(skill.MinimumThreatLevel, clone.MinimumThreatLevel);
        Assert.AreEqual(skill.Power, clone.Power);
        Assert.AreEqual(skill.Cooldown, clone.Cooldown);
        Assert.AreEqual(skill.Phase, clone.Phase);
        Assert.AreEqual(skill.DamageType, clone.DamageType);
        Assert.AreEqual(skill.TargetType, clone.TargetType);
        Assert.AreEqual(skill.SkillType, clone.SkillType);
        Assert.AreEqual(skill.SkillCategory, clone.SkillCategory);
        Assert.AreEqual(0, clone.Id);
        Assert.AreEqual(0, clone.ElapsedTime);
        Assert.IsFalse(clone.IsReady);
        Assert.IsTrue(skill.IsReady);
    }

    [TestMethod]
    public void Clone_InitializationAndActivation_KeepOriginalPhaseAndCooldownIndependent()
    {
        var original = CreateSkill(phase: 3);
        var clone = original.Clone();

        clone.InitializeSkill(5);
        Assert.AreEqual(1, clone.Phase);
        Assert.AreEqual(3, original.Phase);
        clone.UpdateElapsedTime();
        clone.UpdateElapsedTime();

        clone.Activate(CreateBoss(), CreatePlayer());

        Assert.AreEqual(0, clone.ElapsedTime);
        Assert.AreEqual(2, original.ElapsedTime);
        Assert.IsTrue(original.IsReady);
        Assert.AreEqual(3, original.Phase);
        clone.Power = 99;
        Assert.AreEqual(30, original.Power);
    }
}