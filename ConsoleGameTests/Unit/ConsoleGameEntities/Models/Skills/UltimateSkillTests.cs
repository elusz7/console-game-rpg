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
public class UltimateSkillTests
{
    private static UltimateSkill CreateSkill(TargetType targetType = TargetType.SingleEnemy, int power = 40, int cooldown = 3)
        => new()
        {
            Name = "Divine Cataclysm",
            Power = power,
            Cooldown = cooldown,
            ElapsedTime = cooldown,
            DamageType = DamageType.Hybrid,
            TargetType = targetType,
            RequiredLevel = 3,
            Cost = 10,
            SkillCategory = SkillCategory.Ultimate
        };

    private static IRandomProvider CreateRandom(double roll = 0.9)
    {
        var random = new Mock<IRandomProvider>(MockBehavior.Strict);
        random.Setup(r => r.NextDouble()).Returns(roll);
        return random.Object;
    }

    private static Player CreatePlayer(int level = 5, int resource = 50, decimal attack = 100M, decimal magic = 100M)
        => new(CreateRandom())
        {
            Name = "Test player",
            Level = level,
            CurrentHealth = 100,
            MaxHealth = 100,
            DodgeChance = 0M,
            Archetype = new Archetype(resource)
            {
                ArchetypeType = ArchetypeType.Hybrid,
                AttackBonus = attack,
                MagicBonus = magic
            }
        };

    private static Monster CreateMonster(int health = 100, int level = 5, decimal attack = 100M, decimal defense = 0M, decimal resistance = 0M, double roll = 0.9)
        => new(CreateRandom(roll))
        {
            Name = "Test monster",
            Level = level,
            CurrentHealth = health,
            MaxHealth = health,
            AttackPower = attack,
            DefensePower = defense,
            Resistance = resistance,
            DodgeChance = 0M
        };

    private static void RegisterStatus(ITargetable target, ElementalStatusEffectType status, decimal power)
        => target.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(status), power, 3));

    private static ActiveEffect RegisterStatModifier(ITargetable target, StatType stat, SupportEffectType type, decimal power)
    {
        var skill = new SupportSkill { Name = "Stat modifier", StatAffected = stat, SupportEffect = type };
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill), power, 2, sourceSkill: skill);
        target.ActiveEffectManager.Register(effect);
        return effect;
    }

    // Initialization and ultimate charge-up

    [DataTestMethod]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(5)]
    [DataRow(8)]
    [DataRow(10)]
    [DataRow(15)]
    [DataRow(20)]
    public void InitializeSkill_AnyValidLevel_PreservesPowerAndCooldownAndStartsUncharged(int level)
    {
        var skill = CreateSkill(cooldown: 4);
        skill.ElapsedTime = 99;

        skill.InitializeSkill(level);

        Assert.AreEqual(40, skill.Power);
        Assert.AreEqual(4, skill.Cooldown);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
        Assert.IsFalse(skill.IsReady);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(-100)]
    public void InitializeSkill_InvalidLevel_DoesNotModifySkill(int level)
    {
        var skill = CreateSkill();
        skill.ElapsedTime = 10;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.InitializeSkill(level));

        Assert.AreEqual(40, skill.Power);
        Assert.AreEqual(3, skill.Cooldown);
        Assert.AreEqual(10, skill.ElapsedTime);
        Assert.IsTrue(skill.IsReady);
    }

    [DataTestMethod]
    [DataRow(-10, 3)]
    [DataRow(40, -1)]
    public void InitializeSkill_InvalidConfiguration_DoesNotModifySkill(int power, int cooldown)
    {
        var skill = CreateSkill(power: power, cooldown: cooldown);
        skill.ElapsedTime = 10;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.InitializeSkill(5));

        Assert.AreEqual(power, skill.Power);
        Assert.AreEqual(cooldown, skill.Cooldown);
        Assert.AreEqual(10, skill.ElapsedTime);
    }

    [TestMethod]
    public void InitializeSkill_MaximumPowerAndLevel_DoNotOverflow()
    {
        var skill = CreateSkill(power: int.MaxValue, cooldown: int.MaxValue);

        skill.InitializeSkill(int.MaxValue);

        Assert.AreEqual(int.MaxValue, skill.Power);
        Assert.AreEqual(int.MaxValue, skill.Cooldown);
        Assert.AreEqual(0, skill.ElapsedTime);
    }

    [TestMethod]
    public void InitializeSkill_RepeatedInitialization_DoesNotCompoundOrChangeConfiguration()
    {
        var skill = CreateSkill(cooldown: 4);

        foreach (var level in new[] { 5, 10, 15, 20, 3 })
        {
            skill.ElapsedTime = 10;
            skill.InitializeSkill(level);

            Assert.AreEqual(40, skill.Power);
            Assert.AreEqual(4, skill.Cooldown);
            Assert.AreEqual(0, skill.ElapsedTime);
            Assert.IsFalse(skill.IsReady);
        }
    }

    [TestMethod]
    public void InitializeSkill_FirstInitializationFails_CanRetryWithCorrectedConfiguration()
    {
        var skill = CreateSkill(power: -1);
        skill.ElapsedTime = 10;

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.InitializeSkill(5));
        Assert.AreEqual(10, skill.ElapsedTime);

        skill.Power = 40;
        skill.InitializeSkill(5);

        Assert.AreEqual(40, skill.Power);
        Assert.AreEqual(3, skill.Cooldown);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsFalse(skill.IsReady);
    }

    [TestMethod]
    public void IsReady_BecomesTrueOnlyWhenFullCooldownHasElapsed()
    {
        var skill = CreateSkill();
        skill.InitializeSkill(5);

        for (var elapsed = 0; elapsed < skill.Cooldown; elapsed++)
        {
            Assert.AreEqual(elapsed, skill.ElapsedTime);
            Assert.IsFalse(skill.IsReady);
            Assert.IsTrue(skill.IsOnCooldown);
            skill.UpdateElapsedTime();
        }

        Assert.AreEqual(3, skill.ElapsedTime);
        Assert.IsTrue(skill.IsReady);
        Assert.IsFalse(skill.IsOnCooldown);
        skill.UpdateElapsedTime();
        Assert.IsTrue(skill.IsReady);
        skill.Reset();
        Assert.IsFalse(skill.IsReady);
    }

    [TestMethod]
    public void InitializeSkill_ZeroCooldown_IsImmediatelyReady()
    {
        var skill = CreateSkill(cooldown: 0);

        skill.InitializeSkill(5);

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsReady);
        Assert.IsFalse(skill.IsOnCooldown);

        skill.Activate(CreatePlayer(), CreateMonster());

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsReady);
    }

    [TestMethod]
    public void InitializeSkill_ZeroPower_IsValidButCannotDealDamage()
    {
        var skill = CreateSkill(power: 0, cooldown: 0);
        var caster = CreatePlayer();
        var target = CreateMonster();

        skill.InitializeSkill(5);

        Assert.AreEqual(0, skill.Power);
        Assert.ThrowsException<AttackException>(() => skill.Activate(caster, target));
        Assert.AreEqual(50, caster.Archetype.CurrentResource);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.IsTrue(skill.IsReady);
    }

    // Percentage damage and resolution

    [DataTestMethod]
    [DataRow(DamageType.Martial, 17.0)]
    [DataRow(DamageType.Magical, 39.0)]
    [DataRow(DamageType.Hybrid, 28.0)]
    public void CalculateDamagePower_PlayerUsesConfiguredOffensiveStat(DamageType damageType, double expected)
    {
        var caster = CreatePlayer(attack: 42.5M, magic: 97.5M);
        var skill = CreateSkill();
        skill.DamageType = damageType;

        Assert.AreEqual((decimal)expected, skill.CalculateDamagePower(caster));
        var attack = skill.CreateAttackDamage(caster);
        Assert.AreEqual((decimal)expected, attack.StandardDamage);
        Assert.AreEqual(damageType, attack.DamageType);
        Assert.AreEqual(0M, attack.ElementalDamage);
        Assert.IsNull(attack.Element);
        Assert.AreEqual(50, caster.Archetype.CurrentResource);
        Assert.IsTrue(skill.IsReady);
    }

    [DataTestMethod]
    [DataRow(3)]
    [DataRow(10)]
    [DataRow(20)]
    public void CalculateDamagePower_SameStatsAtDifferentLevels_ProducesSameDamage(int level)
    {
        var skill = CreateSkill(power: 150);
        var caster = CreatePlayer(level: level, attack: 40M, magic: 80M);
        skill.InitializeSkill(level);

        Assert.AreEqual(90M, skill.CalculateDamagePower(caster));
        Assert.AreEqual(150, skill.Power);
        Assert.AreEqual(3, skill.Cooldown);
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial)]
    [DataRow(DamageType.Magical)]
    [DataRow(DamageType.Hybrid)]
    public void CalculateDamagePower_MonsterUsesFractionalAttackPower(DamageType damageType)
    {
        var skill = CreateSkill();
        skill.DamageType = damageType;

        Assert.AreEqual(15M, skill.CalculateDamagePower(CreateMonster(attack: 37.5M)));
    }

    [TestMethod]
    public void CalculateDamagePower_HybridUsesModifiedAttackAndMagicWithoutChangingBaseStats()
    {
        var caster = CreatePlayer(attack: 40M, magic: 80M);
        var boost = RegisterStatModifier(caster, StatType.Attack, SupportEffectType.Boost, 10M);
        var reduction = RegisterStatModifier(caster, StatType.Magic, SupportEffectType.Reduce, 5M);
        var skill = CreateSkill();

        Assert.AreEqual(25M, skill.CalculateDamagePower(caster));
        Assert.AreEqual(25M, skill.CalculateDamagePower(caster));
        Assert.AreEqual(40M, caster.GetBaseStat(StatType.Attack));
        Assert.AreEqual(80M, caster.GetBaseStat(StatType.Magic));
        Assert.AreEqual(2, boost.RemainingDuration);
        Assert.AreEqual(2, reduction.RemainingDuration);
    }

    [TestMethod]
    public void CreateAttackDamage_AppliesCorruptedAfterPercentageScalingWithoutElementalDamage()
    {
        var caster = CreatePlayer(attack: 40M, magic: 80M);
        RegisterStatus(caster, ElementalStatusEffectType.Corrupted, 2.25M);
        var skill = CreateSkill();

        var attack = skill.CreateAttackDamage(caster);

        Assert.AreEqual(24M, skill.CalculateDamagePower(caster));
        Assert.AreEqual(21.75M, attack.StandardDamage);
        Assert.AreEqual(DamageType.Hybrid, attack.DamageType);
        Assert.AreEqual(0M, attack.ElementalDamage);
        Assert.IsNull(attack.Element);
        Assert.AreEqual(50, caster.Archetype.CurrentResource);
        Assert.IsTrue(skill.IsReady);
    }

    [TestMethod]
    public void CreateAttackDamage_LargePower_ClampsInsteadOfOverflowing()
    {
        var skill = CreateSkill(power: int.MaxValue);
        var caster = CreatePlayer(level: 10, attack: 200M, magic: 200M);

        Assert.AreEqual(2M * int.MaxValue, skill.CalculateDamagePower(caster));
        Assert.AreEqual((decimal)int.MaxValue, skill.CreateAttackDamage(caster).StandardDamage);
        Assert.AreEqual(int.MaxValue, skill.Power);
        Assert.AreEqual(50, caster.Archetype.CurrentResource);
        Assert.IsTrue(skill.IsReady);
    }

    [TestMethod]
    public void Activate_PlayerSingleTarget_DealsDamageConsumesResourceAndResetsCharge()
    {
        var skill = CreateSkill();
        var caster = CreatePlayer();
        var target = CreateMonster();

        var result = skill.Activate(caster, target);
        var attack = result.AttackResults.Single();

        Assert.AreSame(skill, result.Skill);
        Assert.IsTrue(result.HasAttackResults);
        Assert.IsFalse(result.HasSupportResults);
        Assert.AreEqual(40M, attack.IncomingStandardDamage);
        Assert.AreEqual(40, attack.FinalStandardDamage);
        Assert.AreEqual(DamageType.Hybrid, attack.StandardDamageType);
        Assert.AreEqual(0M, attack.IncomingElementalDamage);
        Assert.AreEqual(0, attack.FinalElementalDamage);
        Assert.IsNull(attack.Element);
        Assert.IsFalse(attack.IsDodged);
        Assert.IsFalse(attack.TargetDied);
        Assert.AreEqual(60, target.CurrentHealth);
        Assert.AreEqual(40, caster.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsFalse(skill.IsReady);
        CollectionAssert.Contains(caster.ActionItems.Values.ToList(), "You use Divine Cataclysm!");
    }

    [DataTestMethod]
    [DataRow(DamageType.Martial, 28)]
    [DataRow(DamageType.Magical, 32)]
    [DataRow(DamageType.Hybrid, 34)]
    public void Activate_UsesDamageTypeSpecificMitigation(DamageType damageType, int expected)
    {
        var skill = CreateSkill();
        skill.DamageType = damageType;
        var target = CreateMonster(defense: 12M, resistance: 8M);

        var attack = skill.Activate(CreatePlayer(), target).AttackResults.Single();

        Assert.AreEqual(40M, attack.IncomingStandardDamage);
        Assert.AreEqual(expected, attack.FinalStandardDamage);
        Assert.AreEqual(100 - expected, target.CurrentHealth);
    }

    [TestMethod]
    public void Activate_HybridDamage_AppliesFractionalModifiersAndRoundsAfterMitigation()
    {
        var caster = CreatePlayer(attack: 40M, magic: 80M);
        RegisterStatModifier(caster, StatType.Attack, SupportEffectType.Boost, 10M);
        RegisterStatModifier(caster, StatType.Magic, SupportEffectType.Reduce, 5M);
        RegisterStatus(caster, ElementalStatusEffectType.Corrupted, 2.25M);
        var target = CreateMonster(defense: 11M, resistance: 8M);
        RegisterStatus(target, ElementalStatusEffectType.Blinded, 1.25M);

        // 25 - 2.25 + 1.25 = 24; 24 - 5.5 = 18.5, rounded to 19.
        var attack = CreateSkill().Activate(caster, target).AttackResults.Single();

        Assert.AreEqual(24M, attack.IncomingStandardDamage);
        Assert.AreEqual(19, attack.FinalStandardDamage);
        Assert.AreEqual(81, target.CurrentHealth);
    }

    [TestMethod]
    public void Activate_MonsterSingleTarget_DealsDamageWithoutConsumingPlayerResource()
    {
        var skill = CreateSkill();
        var caster = CreateMonster(attack: 100M);
        var target = CreatePlayer();
        target.Archetype.DefenseBonus = 12M;
        target.Archetype.ResistanceBonus = 8M;

        var attack = skill.Activate(caster, target).AttackResults.Single();

        Assert.AreEqual(40M, attack.IncomingStandardDamage);
        Assert.AreEqual(34, attack.FinalStandardDamage);
        Assert.AreEqual(66, target.CurrentHealth);
        Assert.AreEqual(50, target.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsFalse(skill.IsReady);
        CollectionAssert.Contains(caster.ActionItems.Values.ToList(), "Test monster uses Divine Cataclysm!");
    }

    [TestMethod]
    public void Activate_PlayerAllEnemies_DealsDamageToAllAndConsumesResourceOnce()
    {
        var skill = CreateSkill(TargetType.AllEnemies);
        var caster = CreatePlayer();
        var enemies = new[] { CreateMonster(), CreateMonster(), CreateMonster() };

        var result = skill.Activate(caster, multipleEnemies: [.. enemies]);

        Assert.AreEqual(3, result.AttackResults.Count);
        Assert.IsTrue(result.AttackResults.All(r => r.FinalStandardDamage == 40));
        Assert.IsTrue(enemies.All(e => e.CurrentHealth == 60));
        Assert.AreEqual(40, caster.Archetype.CurrentResource);
        Assert.AreEqual(1, caster.ActionItems.Count);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsFalse(skill.IsReady);
    }

    [TestMethod]
    public void Activate_AllEnemies_ReportsDeathsAndContinuesAttackingRemainingTargets()
    {
        var skill = CreateSkill(TargetType.AllEnemies, power: 200);
        var caster = CreatePlayer();
        var first = CreateMonster(health: 50);
        var second = CreateMonster(health: 50);
        var survivor = CreateMonster(health: 300);

        var result = skill.Activate(caster, multipleEnemies: [first, second, survivor]);

        Assert.AreEqual(3, result.AttackResults.Count);
        Assert.IsTrue(result.AttackResults[0].TargetDied);
        Assert.IsTrue(result.AttackResults[1].TargetDied);
        Assert.IsFalse(result.AttackResults[2].TargetDied);
        Assert.IsTrue(first.CurrentHealth <= 0);
        Assert.IsTrue(second.CurrentHealth <= 0);
        Assert.AreEqual(100, survivor.CurrentHealth);
        Assert.AreEqual(40, caster.Archetype.CurrentResource);
        Assert.IsFalse(skill.IsReady);
    }

    [TestMethod]
    public void Activate_AllEnemies_ResolvesMitigationAndDodgeIndependently()
    {
        var skill = CreateSkill(TargetType.AllEnemies);
        var first = CreateMonster(defense: 12M);
        var second = CreateMonster(resistance: 6M);
        var dodging = CreateMonster(roll: 0.0);
        dodging.DodgeChance = 0.25M;
        RegisterStatus(second, ElementalStatusEffectType.Blinded, 2M);
        var caster = CreatePlayer();

        var result = skill.Activate(caster, multipleEnemies: [first, second, dodging]);

        Assert.AreEqual(3, result.AttackResults.Count);
        Assert.AreEqual(34, result.AttackResults[0].FinalStandardDamage);
        Assert.AreEqual(42M, result.AttackResults[1].IncomingStandardDamage);
        Assert.AreEqual(39, result.AttackResults[1].FinalStandardDamage);
        Assert.IsTrue(result.AttackResults[2].IsDodged);
        Assert.AreEqual(0, result.AttackResults[2].FinalStandardDamage);
        Assert.AreEqual(66, first.CurrentHealth);
        Assert.AreEqual(61, second.CurrentHealth);
        Assert.AreEqual(100, dodging.CurrentHealth);
        Assert.AreEqual(40, caster.Archetype.CurrentResource);
        Assert.IsFalse(skill.IsReady);
    }

    [TestMethod]
    public void Activate_DodgedSingleTarget_StillConsumesResourceAndResetsCharge()
    {
        var skill = CreateSkill();
        var caster = CreatePlayer();
        var target = CreateMonster(roll: 0.0);
        target.DodgeChance = 0.25M;

        var attack = skill.Activate(caster, target).AttackResults.Single();

        Assert.IsTrue(attack.IsDodged);
        Assert.AreEqual(0, attack.FinalStandardDamage);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(40, caster.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsFalse(skill.IsReady);
    }

    [TestMethod]
    public void Activate_AfterUse_RequiresFullRechargeBeforeNextActivation()
    {
        var skill = CreateSkill();
        var caster = CreatePlayer();
        var target = CreateMonster();

        skill.Activate(caster, target);
        skill.UpdateElapsedTime();
        skill.UpdateElapsedTime();

        Assert.ThrowsException<SkillCooldownException>(() => skill.Activate(caster, target));
        Assert.AreEqual(60, target.CurrentHealth);
        Assert.AreEqual(40, caster.Archetype.CurrentResource);

        skill.UpdateElapsedTime();
        Assert.IsTrue(skill.IsReady);
        skill.Activate(caster, target);

        Assert.AreEqual(20, target.CurrentHealth);
        Assert.AreEqual(30, caster.Archetype.CurrentResource);
        Assert.IsFalse(skill.IsReady);
    }

    // Validation failures do not spend resources or charge

    [TestMethod]
    public void Activate_ThrowsIfSkillNotReady()
    {
        var skill = CreateSkill();
        var caster = CreatePlayer();
        var target = CreateMonster();
        skill.InitializeSkill(5);

        Assert.ThrowsException<SkillCooldownException>(() => skill.Activate(caster, target));

        Assert.AreEqual(50, caster.Archetype.CurrentResource);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.AreEqual(0, caster.ActionItems.Count);
    }

    [TestMethod]
    public void Activate_ThrowsIfPlayerLevelTooLow()
    {
        var skill = CreateSkill();
        var caster = CreatePlayer(level: 2);
        var target = CreateMonster();

        Assert.ThrowsException<InvalidSkillLevelException>(() => skill.Activate(caster, target));

        Assert.AreEqual(50, caster.Archetype.CurrentResource);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(3, skill.ElapsedTime);
    }

    [TestMethod]
    public void Activate_ThrowsIfMonsterLevelTooLow()
    {
        var skill = CreateSkill();
        var caster = CreateMonster(level: 2);
        var target = CreatePlayer();

        Assert.ThrowsException<InvalidSkillLevelException>(() => skill.Activate(caster, target));

        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(3, skill.ElapsedTime);
        Assert.AreEqual(0, caster.ActionItems.Count);
    }

    [DataTestMethod]
    [DataRow(TargetType.SingleEnemy)]
    [DataRow(TargetType.AllEnemies)]
    public void Activate_ThrowsIfNoTargets(TargetType targetType)
    {
        var skill = CreateSkill(targetType);
        var caster = CreatePlayer();

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster));

        Assert.AreEqual(50, caster.Archetype.CurrentResource);
        Assert.IsTrue(skill.IsReady);
        Assert.AreEqual(0, caster.ActionItems.Count);
    }

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(5)]
    public void Activate_InsufficientResources_DoesNotResetCooldown(int resource)
    {
        var skill = CreateSkill();
        var caster = CreatePlayer(resource: resource);
        var target = CreateMonster();

        Assert.ThrowsException<SkillResourceException>(() => skill.Activate(caster, target));

        Assert.AreEqual(resource, caster.Archetype.CurrentResource);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(3, skill.ElapsedTime);
        Assert.IsTrue(skill.IsReady);
        Assert.AreEqual(0, caster.ActionItems.Count);
    }

    [TestMethod]
    public void Activate_NullCaster_ThrowsArgumentNullException()
    {
        var skill = CreateSkill();
        var target = CreateMonster();

        Assert.ThrowsException<ArgumentNullException>(() => skill.Activate(null!, target));

        Assert.AreEqual(40, skill.Power);
        Assert.AreEqual(3, skill.Cooldown);
        Assert.AreEqual(3, skill.ElapsedTime);
        Assert.AreEqual(100, target.CurrentHealth);
    }

    [TestMethod]
    public void Activate_NegativePower_DoesNotConsumeResources()
    {
        var skill = CreateSkill(power: -10);
        var caster = CreatePlayer();
        var target = CreateMonster();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.Activate(caster, target));

        Assert.AreEqual(50, caster.Archetype.CurrentResource);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(3, skill.ElapsedTime);
        Assert.AreEqual(0, caster.ActionItems.Count);
    }

    [DataTestMethod]
    [DataRow(0.0, 40, 0.0)]
    [DataRow(100.0, 0, 0.0)]
    [DataRow(100.0, 40, 40.0)]
    [DataRow(100.0, 40, 42.5)]
    public void Activate_SuppressedDamage_DoesNotConsumeResourceOrCharge(double stat, int power, double corrupted)
    {
        var skill = CreateSkill(power: power);
        var caster = CreatePlayer(attack: (decimal)stat, magic: (decimal)stat);
        var target = CreateMonster();
        if (corrupted > 0)
            RegisterStatus(caster, ElementalStatusEffectType.Corrupted, (decimal)corrupted);

        Assert.AreEqual(0M, skill.CreateAttackDamage(caster).StandardDamage);
        Assert.ThrowsException<AttackException>(() => skill.Activate(caster, target));

        Assert.AreEqual(50, caster.Archetype.CurrentResource);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.IsTrue(skill.IsReady);
        Assert.AreEqual(0, caster.ActionItems.Count);
    }

    [TestMethod]
    public void Activate_InvalidDamageType_RejectsBeforeSpendingResource()
    {
        var skill = CreateSkill();
        skill.DamageType = (DamageType)999;
        var caster = CreatePlayer();
        var target = CreateMonster();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(caster, target));

        Assert.AreEqual(50, caster.Archetype.CurrentResource);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.IsTrue(skill.IsReady);
    }

    [TestMethod]
    public void Activate_DuplicateTargets_RejectsBeforeDamageOrResourceConsumption()
    {
        var skill = CreateSkill(TargetType.AllEnemies);
        var caster = CreatePlayer();
        var target = CreateMonster();

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster, multipleEnemies: [target, target]));

        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(50, caster.Archetype.CurrentResource);
        Assert.IsTrue(skill.IsReady);
    }

    [TestMethod]
    public void Activate_PlayerSelfTargeting_RejectsBeforeSpendingResource()
    {
        var skill = CreateSkill(TargetType.Self);
        var caster = CreatePlayer();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(caster));

        Assert.AreEqual(100, caster.CurrentHealth);
        Assert.AreEqual(50, caster.Archetype.CurrentResource);
        Assert.IsTrue(skill.IsReady);
    }

    [DataTestMethod]
    [DataRow(TargetType.Self)]
    [DataRow(TargetType.AllEnemies)]
    public void Activate_MonsterNonSingleEnemyTargeting_RejectsBeforeDamage(TargetType targetType)
    {
        var skill = CreateSkill(targetType);
        var caster = CreateMonster();
        var target = CreatePlayer();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(caster, multipleEnemies: [target]));

        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(0, caster.ActionItems.Count);
        Assert.IsTrue(skill.IsReady);
    }

    [TestMethod]
    public void Activate_MonsterBelowMinimumThreatLevel_RejectsWithoutSpendingCharge()
    {
        var skill = CreateSkill();
        skill.MinimumThreatLevel = ThreatLevel.High;
        var caster = CreateMonster();
        caster.ThreatLevel = ThreatLevel.Medium;
        var target = CreatePlayer();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(caster, target));

        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(0, caster.ActionItems.Count);
        Assert.IsTrue(skill.IsReady);
    }

    // Failures after execution begins

    private sealed class ThrowingMonster : Monster
    {
        public override AttackResolutionResult TakeDamage(AttackDamage attack)
            => throw new InvalidOperationException("Simulated monster damage failure.");
    }

    private sealed class ThrowingPlayer : Player
    {
        public override AttackResolutionResult TakeDamage(AttackDamage attack)
            => throw new InvalidOperationException("Simulated player damage failure.");
    }

    [TestMethod]
    public void Activate_PlayerTargetThrows_ConsumesResourcesAndResetsCooldown()
    {
        var skill = CreateSkill();
        var caster = CreatePlayer();
        var target = new ThrowingMonster { CurrentHealth = 100, MaxHealth = 100 };

        var exception = Assert.ThrowsException<InvalidOperationException>(() => skill.Activate(caster, target));

        StringAssert.Contains(exception.Message, "Simulated monster damage failure");
        Assert.AreEqual(40, caster.Archetype.CurrentResource);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsFalse(skill.IsReady);
    }

    [TestMethod]
    public void Activate_MonsterTargetThrows_ResetsCooldown()
    {
        var skill = CreateSkill();
        var caster = CreateMonster();
        var target = new ThrowingPlayer { CurrentHealth = 100, MaxHealth = 100 };

        var exception = Assert.ThrowsException<InvalidOperationException>(() => skill.Activate(caster, target));

        StringAssert.Contains(exception.Message, "Simulated player damage failure");
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsFalse(skill.IsReady);
    }

    [TestMethod]
    public void Activate_AllEnemies_SecondTargetThrows_PreservesEarlierDamageAndResetsCooldown()
    {
        var skill = CreateSkill(TargetType.AllEnemies);
        var caster = CreatePlayer();
        var first = CreateMonster();
        var second = new ThrowingMonster { CurrentHealth = 100, MaxHealth = 100 };
        var third = CreateMonster();

        var exception = Assert.ThrowsException<InvalidOperationException>(() => skill.Activate(caster, multipleEnemies: [first, second, third]));

        StringAssert.Contains(exception.Message, "Simulated monster damage failure");
        Assert.AreEqual(60, first.CurrentHealth);
        Assert.AreEqual(100, second.CurrentHealth);
        Assert.AreEqual(100, third.CurrentHealth);
        Assert.AreEqual(40, caster.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsFalse(skill.IsReady);
    }

    // Cloning

    [TestMethod]
    public void Clone_PreservesConfigurationButStartsWithIndependentCharge()
    {
        var skill = CreateSkill(TargetType.AllEnemies, power: 125, cooldown: 4);
        skill.Id = 42;
        skill.Description = "Test ultimate";
        skill.IsCore = true;
        skill.SkillType = "Ultimate";
        skill.MinimumThreatLevel = ThreatLevel.High;
        var clone = skill.Clone();

        Assert.AreNotSame(skill, clone);
        Assert.AreEqual(skill.Name, clone.Name);
        Assert.AreEqual(skill.Description, clone.Description);
        Assert.AreEqual(skill.IsCore, clone.IsCore);
        Assert.AreEqual(skill.DamageType, clone.DamageType);
        Assert.AreEqual(skill.TargetType, clone.TargetType);
        Assert.AreEqual(skill.Power, clone.Power);
        Assert.AreEqual(skill.Cost, clone.Cost);
        Assert.AreEqual(skill.Cooldown, clone.Cooldown);
        Assert.AreEqual(skill.RequiredLevel, clone.RequiredLevel);
        Assert.AreEqual(skill.MinimumThreatLevel, clone.MinimumThreatLevel);
        Assert.AreEqual(skill.SkillCategory, clone.SkillCategory);
        Assert.AreEqual(skill.SkillType, clone.SkillType);
        Assert.AreEqual(0, clone.Id);
        Assert.AreEqual(0, clone.ElapsedTime);
        Assert.IsFalse(clone.IsReady);
        Assert.IsTrue(skill.IsReady);
    }

    [TestMethod]
    public void Clone_DifferentCharacterLevels_KeepConfiguredPowerAndCooldownAndIndependentCharge()
    {
        var original = CreateSkill(cooldown: 4);
        var first = original.Clone();
        var second = original.Clone();

        first.InitializeSkill(5);
        second.InitializeSkill(20);

        for (var i = 0; i < 4; i++)
            first.UpdateElapsedTime();

        Assert.AreEqual(40, first.Power);
        Assert.AreEqual(40, second.Power);
        Assert.AreEqual(4, first.Cooldown);
        Assert.AreEqual(4, second.Cooldown);
        Assert.IsTrue(first.IsReady);
        Assert.IsFalse(second.IsReady);
        first.Activate(CreatePlayer(), CreateMonster());

        Assert.AreEqual(0, first.ElapsedTime);
        Assert.AreEqual(0, second.ElapsedTime);
        Assert.AreEqual(4, original.ElapsedTime);
        Assert.IsTrue(original.IsReady);
        first.Power = 80;
        Assert.AreEqual(40, second.Power);
        Assert.AreEqual(40, original.Power);
    }
}