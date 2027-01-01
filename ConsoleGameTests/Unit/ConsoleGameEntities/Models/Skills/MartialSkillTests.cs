using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Skills;

[TestClass]
public class MartialSkillTests
{
    private static MartialSkill GetBasicMartialSkill(TargetType targetType = TargetType.SingleEnemy)
        => new()
        {
            Name = "Power Slash",
            RequiredLevel = 1,
            Cooldown = 3,
            ElapsedTime = 10,
            Power = 10,
            Cost = 2,
            TargetType = targetType,
            DamageType = DamageType.Martial,
            SkillCategory = SkillCategory.Basic
        };

    private static IRandomProvider CreateRandom(double roll = 0.9)
    {
        var random = new Mock<IRandomProvider>(MockBehavior.Strict);
        random.Setup(r => r.NextDouble()).Returns(roll);
        return random.Object;
    }

    private static Player CreatePlayer(int resource = 10, decimal attack = 100M, decimal magic = 20M, int level = 5)
        => new(CreateRandom())
        {
            Name = "Test player",
            Level = level,
            MaxHealth = 100,
            CurrentHealth = 100,
            DodgeChance = 0M,
            Archetype = new Archetype(resource)
            {
                ArchetypeType = ArchetypeType.Martial,
                AttackBonus = attack,
                MagicBonus = magic
            }
        };

    private static Monster CreateMonster(int health = 100, decimal attack = 100M, decimal defense = 0M, double roll = 0.9)
        => new(CreateRandom(roll))
        {
            Name = "Test monster",
            Level = 5,
            CurrentHealth = health,
            MaxHealth = health,
            AttackPower = attack,
            DefensePower = defense,
            DodgeChance = 0M
        };

    private static ActiveEffect RegisterStatus(ITargetable target, ElementalStatusEffectType status, decimal power, int duration = 3)
    {
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(status), power, duration);
        target.ActiveEffectManager.Register(effect);
        return effect;
    }

    private static ActiveEffect RegisterAttackModifier(ITargetable target, SupportEffectType type, decimal power)
    {
        var skill = new SupportSkill { Name = "Attack modifier", StatAffected = StatType.Attack, SupportEffect = type };
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill), power, 2, sourceSkill: skill);
        target.ActiveEffectManager.Register(effect);
        return effect;
    }

    [TestMethod]
    public void Activate_Throws_WhenOnCooldown()
    {
        var skill = GetBasicMartialSkill();
        skill.ElapsedTime = 0;
        var caster = CreatePlayer();
        var target = CreateMonster();

        Assert.ThrowsException<SkillCooldownException>(() => skill.Activate(caster, target));

        Assert.AreEqual(10, caster.Archetype.CurrentResource);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(0, caster.ActionItems.Count);
    }

    [TestMethod]
    public void Activate_Throws_WhenCasterLevelTooLow()
    {
        var skill = GetBasicMartialSkill();
        var caster = CreatePlayer(level: 0);
        var target = CreateMonster();

        Assert.ThrowsException<InvalidSkillLevelException>(() => skill.Activate(caster, target));

        Assert.AreEqual(10, caster.Archetype.CurrentResource);
        Assert.AreEqual(10, skill.ElapsedTime);
        Assert.AreEqual(100, target.CurrentHealth);
    }

    [TestMethod]
    public void Activate_Throws_WhenTargetsAreMissing()
    {
        var skill = GetBasicMartialSkill(TargetType.AllEnemies);
        var caster = CreatePlayer();

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster));

        Assert.AreEqual(10, caster.Archetype.CurrentResource);
        Assert.AreEqual(10, skill.ElapsedTime);
    }

    [TestMethod]
    public void Activate_Throws_WhenNotEnoughResource()
    {
        var skill = GetBasicMartialSkill();
        skill.Cost = 10;
        var caster = CreatePlayer(resource: 5);
        var target = CreateMonster();

        Assert.ThrowsException<SkillResourceException>(() => skill.Activate(caster, target));

        Assert.AreEqual(5, caster.Archetype.CurrentResource);
        Assert.AreEqual(10, skill.ElapsedTime);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(0, caster.ActionItems.Count);
    }

    [TestMethod]
    public void Activate_DealsDamageToSingleEnemy()
    {
        var skill = GetBasicMartialSkill();
        var monster = CreateMonster(health: 50);
        var caster = CreatePlayer();

        var result = skill.Activate(caster, monster);
        var attack = result.AttackResults.Single();

        Assert.AreEqual(40, monster.CurrentHealth);
        Assert.AreEqual(10M, attack.IncomingStandardDamage);
        Assert.AreEqual(10, attack.FinalStandardDamage);
        Assert.AreEqual(DamageType.Martial, attack.StandardDamageType);
        Assert.AreEqual(0M, attack.IncomingElementalDamage);
        Assert.AreEqual(0, attack.FinalElementalDamage);
        Assert.IsNull(attack.Element);
        Assert.IsFalse(attack.IsDodged);
        Assert.IsFalse(attack.TargetDied);
        Assert.AreSame(skill, result.Skill);
        Assert.IsTrue(result.HasAttackResults);
        Assert.IsFalse(result.HasSupportResults);
        Assert.AreEqual(8, caster.Archetype.CurrentResource);
        CollectionAssert.Contains(caster.ActionItems.Values.ToList(), "You use Power Slash!");
    }

    [TestMethod]
    public void Activate_DealsDamageToAllEnemies()
    {
        var skill = GetBasicMartialSkill(TargetType.AllEnemies);
        var first = CreateMonster(health: 40);
        var second = CreateMonster(health: 40);
        var caster = CreatePlayer();

        var result = skill.Activate(caster, multipleEnemies: [first, second]);

        Assert.AreEqual(30, first.CurrentHealth);
        Assert.AreEqual(30, second.CurrentHealth);
        Assert.AreEqual(2, result.AttackResults.Count);
        Assert.AreEqual(10M, result.AttackResults[0].IncomingStandardDamage);
        Assert.AreEqual(10M, result.AttackResults[1].IncomingStandardDamage);
        Assert.AreEqual(8, caster.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.AreEqual(1, caster.ActionItems.Count);
    }

    [TestMethod]
    public void Activate_OneMonsterDies_ReportsDeathAndContinuesAttackingRemainingTargets()
    {
        var skill = GetBasicMartialSkill(TargetType.AllEnemies);
        var first = CreateMonster(health: 5);
        var second = CreateMonster();
        var caster = CreatePlayer();

        var result = skill.Activate(caster, multipleEnemies: [first, second]);

        Assert.AreEqual(2, result.AttackResults.Count);
        Assert.AreEqual(1, result.AttackResults.Count(ar => ar.TargetDied));
        Assert.IsTrue(result.AttackResults[0].TargetDied);
        Assert.IsFalse(result.AttackResults[1].TargetDied);
        Assert.IsTrue(first.CurrentHealth <= 0);
        Assert.AreEqual(90, second.CurrentHealth);
        Assert.AreEqual(8, caster.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
    }

    [TestMethod]
    public void Activate_ResetsCooldownAfterUse()
    {
        var skill = GetBasicMartialSkill();
        var caster = CreatePlayer();

        skill.Activate(caster, CreateMonster());

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
    }

    [TestMethod]
    public void Activate_MonsterCaster_AttacksPlayer()
    {
        var skill = GetBasicMartialSkill();
        var player = CreatePlayer();
        var monster = CreateMonster();

        var result = skill.Activate(monster, player);

        Assert.AreEqual(90, player.CurrentHealth);
        Assert.AreEqual(10M, result.AttackResults.Single().IncomingStandardDamage);
        Assert.AreEqual(10, player.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
        CollectionAssert.Contains(monster.ActionItems.Values.ToList(), "Test monster uses Power Slash!");
    }

    // ---------------------------------------------------------------------------
    // Percentage power and attack construction
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void CalculateDamagePower_PlayerUsesAttackStatRatherThanFlatSkillPowerOrMagic()
    {
        var player = CreatePlayer(attack: 73.5M, magic: 500M);
        player.Archetype.ArchetypeType = ArchetypeType.Magical;
        var skill = GetBasicMartialSkill();
        skill.Power = 15;

        Assert.AreEqual(11.025M, skill.CalculateDamagePower(player));
        Assert.AreEqual(15, skill.Power);
        Assert.AreEqual(10, player.Archetype.CurrentResource);
        Assert.AreEqual(10, skill.ElapsedTime);
    }

    [TestMethod]
    public void CalculateDamagePower_MonsterUsesFractionalAttackStat()
    {
        var monster = CreateMonster(attack: 37.5M);
        var skill = GetBasicMartialSkill();

        Assert.AreEqual(3.75M, skill.CalculateDamagePower(monster));
    }

    [TestMethod]
    public void CalculateDamagePower_PlayerIncludesEquippedWeaponAttack()
    {
        var player = CreatePlayer(attack: 27.5M);
        var weapon = new Weapon { Name = "Test sword", AttackPower = 15, DamageType = DamageType.Martial };
        weapon.Equip();
        player.Equipment.Add(weapon);
        var skill = GetBasicMartialSkill();

        Assert.AreEqual(42.5M, player.GetStat(StatType.Attack));
        Assert.AreEqual(4.25M, skill.CalculateDamagePower(player));
    }

    [TestMethod]
    public void CalculateDamagePower_UsesModifiedAttackStatWithoutCompoundingOrConsumingEffects()
    {
        var player = CreatePlayer(attack: 40M);
        var boost = RegisterAttackModifier(player, SupportEffectType.Boost, 7.25M);
        var reduction = RegisterAttackModifier(player, SupportEffectType.Reduce, 2.75M);
        var skill = GetBasicMartialSkill();
        skill.Power = 25;

        Assert.AreEqual(11.125M, skill.CalculateDamagePower(player));
        Assert.AreEqual(11.125M, skill.CalculateDamagePower(player));
        Assert.AreEqual(44.5M, player.GetStat(StatType.Attack));
        Assert.AreEqual(40M, player.GetBaseStat(StatType.Attack));
        Assert.AreEqual(2, boost.RemainingDuration);
        Assert.AreEqual(2, reduction.RemainingDuration);
    }

    [TestMethod]
    public void CreateAttackDamage_AppliesFractionalCorruptedReductionAfterScaling()
    {
        var caster = CreatePlayer(attack: 125M);
        var corrupted = RegisterStatus(caster, ElementalStatusEffectType.Corrupted, 2.25M);
        var skill = GetBasicMartialSkill();

        var attack = skill.CreateAttackDamage(caster);

        Assert.AreEqual(12.5M, skill.CalculateDamagePower(caster));
        Assert.AreEqual(10.25M, attack.StandardDamage);
        Assert.AreEqual(DamageType.Martial, attack.DamageType);
        Assert.AreEqual(0M, attack.ElementalDamage);
        Assert.IsNull(attack.Element);
        Assert.AreEqual(3, corrupted.RemainingDuration);
        Assert.AreEqual(10, caster.Archetype.CurrentResource);
    }

    [TestMethod]
    public void CreateAttackDamage_ClampsDamageAboveIntMaxValue()
    {
        var caster = CreatePlayer(attack: 3000000000M);
        var skill = GetBasicMartialSkill();
        skill.Power = 100;

        Assert.AreEqual(3000000000M, skill.CalculateDamagePower(caster));
        Assert.AreEqual((decimal)int.MaxValue, skill.CreateAttackDamage(caster).StandardDamage);
    }

    [DataTestMethod]
    [DataRow(0.0, 10, 0.0)]
    [DataRow(100.0, 0, 0.0)]
    [DataRow(100.0, 10, 10.0)]
    [DataRow(100.0, 10, 12.5)]
    public void Activate_NonPositiveEffectiveDamage_RejectsWithoutSpendingResourceOrCooldown(double attack, int power, double corrupted)
    {
        var caster = CreatePlayer(attack: (decimal)attack);
        var target = CreateMonster();
        var skill = GetBasicMartialSkill();
        skill.Power = power;
        if (corrupted > 0)
            RegisterStatus(caster, ElementalStatusEffectType.Corrupted, (decimal)corrupted);

        Assert.AreEqual(0M, skill.CreateAttackDamage(caster).StandardDamage);
        Assert.ThrowsException<AttackException>(() => skill.Activate(caster, target));

        Assert.AreEqual(10, caster.Archetype.CurrentResource);
        Assert.AreEqual(10, skill.ElapsedTime);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(0, caster.ActionItems.Count);
        Assert.AreEqual(0, target.ActionItems.Count);
    }

    [TestMethod]
    public void CreateAttackDamage_InvalidDamageType_ThrowsWithoutResourceOrCooldownChanges()
    {
        var caster = CreatePlayer();
        var skill = GetBasicMartialSkill();
        skill.DamageType = (DamageType)999;

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.CreateAttackDamage(caster));
        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(caster, CreateMonster()));

        Assert.AreEqual(10, caster.Archetype.CurrentResource);
        Assert.AreEqual(10, skill.ElapsedTime);
        Assert.AreEqual(0, caster.ActionItems.Count);
    }

    // ---------------------------------------------------------------------------
    // Real combat resolution and target-specific outcomes
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void Activate_FractionalCorruptedAndBlindedPower_ResolvesDefenseBeforeRounding()
    {
        var caster = CreatePlayer(attack: 125M);
        var target = CreateMonster(defense: 2.5M);
        target.Resistance = 50M;
        RegisterStatus(caster, ElementalStatusEffectType.Corrupted, 2.25M);
        RegisterStatus(target, ElementalStatusEffectType.Blinded, 1.75M);
        var skill = GetBasicMartialSkill();

        var result = skill.Activate(caster, target);
        var attack = result.AttackResults.Single();

        // 12.5 - 2.25 + 1.75 = 12; 12 - 2.5 = 9.5, rounded to 10.
        Assert.AreEqual(12M, attack.IncomingStandardDamage);
        Assert.AreEqual(10, attack.FinalStandardDamage);
        Assert.AreEqual(90, target.CurrentHealth);
        Assert.AreEqual(0M, attack.IncomingElementalDamage);
        Assert.AreEqual(0, attack.FinalElementalDamage);
    }

    [TestMethod]
    public void Activate_PositiveDamageBelowOne_IsResolvedToMinimumStandardDamage()
    {
        var caster = CreatePlayer(attack: 2.5M);
        var target = CreateMonster(defense: 50M);
        var skill = GetBasicMartialSkill();

        var attack = skill.Activate(caster, target).AttackResults.Single();

        Assert.AreEqual(0.25M, attack.IncomingStandardDamage);
        Assert.AreEqual(1, attack.FinalStandardDamage);
        Assert.AreEqual(99, target.CurrentHealth);
    }

    [TestMethod]
    public void Activate_DodgedAttack_StillConsumesResourcesAndResetsCooldown()
    {
        var caster = CreatePlayer();
        var target = CreateMonster(roll: 0.0);
        target.DodgeChance = 0.25M;
        var skill = GetBasicMartialSkill();

        var result = skill.Activate(caster, target);
        var attack = result.AttackResults.Single();

        Assert.IsTrue(attack.IsDodged);
        Assert.AreEqual(10M, attack.IncomingStandardDamage);
        Assert.AreEqual(0, attack.FinalStandardDamage);
        Assert.IsFalse(attack.TargetDied);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(8, caster.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
    }

    [TestMethod]
    public void Activate_AllEnemies_ResolvesEachTargetsDefenseBlindedAndDodgeIndependently()
    {
        var caster = CreatePlayer();
        var first = CreateMonster(defense: 3.25M);
        var second = CreateMonster(defense: 5M);
        RegisterStatus(second, ElementalStatusEffectType.Blinded, 2.5M);
        var dodging = CreateMonster(roll: 0.0);
        dodging.DodgeChance = 0.25M;
        var skill = GetBasicMartialSkill(TargetType.AllEnemies);
        skill.Power = 15;

        var result = skill.Activate(caster, multipleEnemies: [first, second, dodging]);

        Assert.AreEqual(3, result.AttackResults.Count);
        Assert.AreEqual(15M, result.AttackResults[0].IncomingStandardDamage);
        Assert.AreEqual(12, result.AttackResults[0].FinalStandardDamage);
        Assert.AreEqual(17.5M, result.AttackResults[1].IncomingStandardDamage);
        Assert.AreEqual(13, result.AttackResults[1].FinalStandardDamage);
        Assert.IsTrue(result.AttackResults[2].IsDodged);
        Assert.AreEqual(0, result.AttackResults[2].FinalStandardDamage);
        Assert.AreEqual(88, first.CurrentHealth);
        Assert.AreEqual(87, second.CurrentHealth);
        Assert.AreEqual(100, dodging.CurrentHealth);
        Assert.AreEqual(8, caster.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
    }

    [TestMethod]
    public void Activate_AllEnemies_PartialTargetFailurePreservesEarlierDamageAndSpendsSkill()
    {
        var caster = CreatePlayer();
        var first = CreateMonster();
        var throwing = new ThrowingMonster { Name = "Throwing monster", CurrentHealth = 100, MaxHealth = 100 };
        var last = CreateMonster();
        var skill = GetBasicMartialSkill(TargetType.AllEnemies);

        var exception = Assert.ThrowsException<InvalidOperationException>(
            () => skill.Activate(caster, multipleEnemies: [first, throwing, last]));

        StringAssert.Contains(exception.Message, "Simulated target failure");
        Assert.AreEqual(90, first.CurrentHealth);
        Assert.AreEqual(100, throwing.CurrentHealth);
        Assert.AreEqual(100, last.CurrentHealth);
        Assert.AreEqual(8, caster.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
    }

    private sealed class ThrowingMonster : Monster
    {
        public override AttackResolutionResult TakeDamage(AttackDamage attack)
            => throw new InvalidOperationException("Simulated target failure.");
    }

    private sealed class ThrowingPlayer : Player
    {
        public override AttackResolutionResult TakeDamage(AttackDamage attack)
            => throw new InvalidOperationException("Simulated player target failure.");
    }

    [TestMethod]
    public void Activate_MonsterCaster_TargetThrows_StillResetsCooldown()
    {
        var caster = CreateMonster();
        var target = new ThrowingPlayer { Name = "Throwing player", CurrentHealth = 100, MaxHealth = 100 };
        var skill = GetBasicMartialSkill();

        Assert.ThrowsException<InvalidOperationException>(() => skill.Activate(caster, target));

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(1, caster.ActionItems.Count);
    }

    // ---------------------------------------------------------------------------
    // Damage-only targeting rules and cloning
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void Activate_PlayerSelfTargeting_ThrowsConfigurationExceptionWithoutSpendingResources()
    {
        var caster = CreatePlayer();
        var skill = GetBasicMartialSkill(TargetType.Self);

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(caster));

        Assert.AreEqual(10, caster.Archetype.CurrentResource);
        Assert.AreEqual(10, skill.ElapsedTime);
        Assert.AreEqual(100, caster.CurrentHealth);
    }

    [DataTestMethod]
    [DataRow(TargetType.Self)]
    [DataRow(TargetType.AllEnemies)]
    public void Activate_MonsterNonSingleEnemyTargeting_ThrowsConfigurationException(TargetType targetType)
    {
        var caster = CreateMonster();
        var player = CreatePlayer();
        var skill = GetBasicMartialSkill(targetType);

        Assert.ThrowsException<InvalidSkillConfigurationException>(
            () => skill.Activate(caster, multipleEnemies: [player]));

        Assert.AreEqual(10, skill.ElapsedTime);
        Assert.AreEqual(100, player.CurrentHealth);
        Assert.AreEqual(0, caster.ActionItems.Count);
    }

    [TestMethod]
    public void Activate_DuplicateEnemies_ThrowsBeforeApplyingDamageOrSpendingResources()
    {
        var caster = CreatePlayer();
        var monster = CreateMonster();
        var skill = GetBasicMartialSkill(TargetType.AllEnemies);

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster, multipleEnemies: [monster, monster]));

        Assert.AreEqual(100, monster.CurrentHealth);
        Assert.AreEqual(10, caster.Archetype.CurrentResource);
        Assert.AreEqual(10, skill.ElapsedTime);
    }

    [TestMethod]
    public void Clone_PreservesMartialConfigurationAndKeepsCooldownIndependent()
    {
        var skill = GetBasicMartialSkill(TargetType.AllEnemies);
        skill.Id = 42;
        skill.MinimumThreatLevel = ThreatLevel.High;
        skill.Power = 35;
        skill.Cost = 4;
        var clone = skill.Clone();

        Assert.AreNotSame(skill, clone);
        Assert.AreEqual(skill.Name, clone.Name);
        Assert.AreEqual(skill.DamageType, clone.DamageType);
        Assert.AreEqual(skill.TargetType, clone.TargetType);
        Assert.AreEqual(skill.Power, clone.Power);
        Assert.AreEqual(skill.Cost, clone.Cost);
        Assert.AreEqual(skill.Cooldown, clone.Cooldown);
        Assert.AreEqual(skill.RequiredLevel, clone.RequiredLevel);
        Assert.AreEqual(skill.MinimumThreatLevel, clone.MinimumThreatLevel);
        Assert.AreEqual(skill.SkillCategory, clone.SkillCategory);
        Assert.AreEqual(0, clone.Id);
        Assert.AreEqual(0, clone.ElapsedTime);

        clone.InitializeSkill(5);
        clone.Reset();

        Assert.IsTrue(clone.IsOnCooldown);
        Assert.IsFalse(skill.IsOnCooldown);
        Assert.AreEqual(10, skill.ElapsedTime);
    }
}