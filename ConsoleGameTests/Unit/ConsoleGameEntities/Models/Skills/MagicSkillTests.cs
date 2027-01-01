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
public class MagicSkillTests
{
    private static MagicSkill GetBasicMagicSkill(TargetType targetType = TargetType.SingleEnemy)
        => new()
        {
            Name = "Arcane Bolt",
            RequiredLevel = 1,
            Cooldown = 3,
            ElapsedTime = 10,
            Power = 10,
            Cost = 2,
            TargetType = targetType,
            DamageType = DamageType.Magical,
            SkillCategory = SkillCategory.Basic
        };

    private static IRandomProvider CreateRandom(double roll = 0.9)
    {
        var random = new Mock<IRandomProvider>(MockBehavior.Strict);
        random.Setup(r => r.NextDouble()).Returns(roll);
        return random.Object;
    }

    private static Player CreatePlayer(int resource = 10, decimal attack = 20M, decimal magic = 100M, int level = 5)
        => new(CreateRandom())
        {
            Name = "Test player",
            Level = level,
            MaxHealth = 100,
            CurrentHealth = 100,
            DodgeChance = 0M,
            Archetype = new Archetype(resource)
            {
                ArchetypeType = ArchetypeType.Magical,
                AttackBonus = attack,
                MagicBonus = magic
            }
        };

    private static Monster CreateMonster(int health = 100, decimal attack = 100M, decimal resistance = 0M, double roll = 0.9)
        => new(CreateRandom(roll))
        {
            Name = "Test monster",
            Level = 5,
            CurrentHealth = health,
            MaxHealth = health,
            AttackPower = attack,
            Resistance = resistance,
            DodgeChance = 0M
        };

    private static ActiveEffect RegisterStatus(ITargetable target, ElementalStatusEffectType status, decimal power, int duration = 3)
    {
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(status), power, duration);
        target.ActiveEffectManager.Register(effect);
        return effect;
    }

    private static ActiveEffect RegisterMagicModifier(ITargetable target, SupportEffectType type, decimal power)
    {
        var skill = new SupportSkill { Name = "Magic modifier", StatAffected = StatType.Magic, SupportEffect = type };
        var effect = new ActiveEffect(ActiveEffectType.SupportStatModifier, new SupportSkillEffectKey(skill), power, 2, sourceSkill: skill);
        target.ActiveEffectManager.Register(effect);
        return effect;
    }

    [TestMethod]
    public void Activate_Throws_WhenOnCooldown()
    {
        var skill = GetBasicMagicSkill();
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
        var skill = GetBasicMagicSkill();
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
        var skill = GetBasicMagicSkill(TargetType.AllEnemies);
        var caster = CreatePlayer();

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster));

        Assert.AreEqual(10, caster.Archetype.CurrentResource);
        Assert.AreEqual(10, skill.ElapsedTime);
    }

    [TestMethod]
    public void Activate_Throws_WhenNotEnoughResource()
    {
        var skill = GetBasicMagicSkill();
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
        var skill = GetBasicMagicSkill();
        var monster = CreateMonster(health: 50);
        var caster = CreatePlayer();

        var result = skill.Activate(caster, monster);
        var attack = result.AttackResults.Single();

        Assert.AreEqual(40, monster.CurrentHealth);
        Assert.AreEqual(10M, attack.IncomingStandardDamage);
        Assert.AreEqual(10, attack.FinalStandardDamage);
        Assert.AreEqual(DamageType.Magical, attack.StandardDamageType);
        Assert.AreEqual(0M, attack.IncomingElementalDamage);
        Assert.AreEqual(0, attack.FinalElementalDamage);
        Assert.IsNull(attack.Element);
        Assert.IsFalse(attack.IsDodged);
        Assert.IsFalse(attack.TargetDied);
        Assert.AreSame(skill, result.Skill);
        Assert.IsTrue(result.HasAttackResults);
        Assert.IsFalse(result.HasSupportResults);
        Assert.AreEqual(8, caster.Archetype.CurrentResource);
        CollectionAssert.Contains(caster.ActionItems.Values.ToList(), "You use Arcane Bolt!");
    }

    [TestMethod]
    public void Activate_DealsDamageToAllEnemies()
    {
        var skill = GetBasicMagicSkill(TargetType.AllEnemies);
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
        var skill = GetBasicMagicSkill(TargetType.AllEnemies);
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
        var skill = GetBasicMagicSkill();
        var caster = CreatePlayer();

        skill.Activate(caster, CreateMonster());

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
    }

    [TestMethod]
    public void Activate_MonsterCaster_AttacksPlayer()
    {
        var skill = GetBasicMagicSkill();
        var player = CreatePlayer();
        var monster = CreateMonster();

        var result = skill.Activate(monster, player);

        Assert.AreEqual(90, player.CurrentHealth);
        Assert.AreEqual(10M, result.AttackResults.Single().IncomingStandardDamage);
        Assert.AreEqual(10, player.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
        CollectionAssert.Contains(monster.ActionItems.Values.ToList(), "Test monster uses Arcane Bolt!");
    }

    // ---------------------------------------------------------------------------
    // Percentage power and attack construction
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void CalculateDamagePower_PlayerUsesMagicStatRatherThanFlatSkillPowerOrAttack()
    {
        var player = CreatePlayer(attack: 500M, magic: 73.5M);
        player.Archetype.ArchetypeType = ArchetypeType.Martial;
        var skill = GetBasicMagicSkill();
        skill.Power = 15;

        Assert.AreEqual(11.025M, skill.CalculateDamagePower(player));
        Assert.AreEqual(15, skill.Power);
        Assert.AreEqual(10, player.Archetype.CurrentResource);
        Assert.AreEqual(10, skill.ElapsedTime);
    }

    [TestMethod]
    public void CalculateDamagePower_MonsterMagicUsesFractionalAttackPower()
    {
        var monster = CreateMonster(attack: 37.5M);
        var skill = GetBasicMagicSkill();

        Assert.AreEqual(3.75M, skill.CalculateDamagePower(monster));
    }

    [TestMethod]
    public void CalculateDamagePower_PlayerMagicIncludesEquippedWeaponAttack()
    {
        var player = CreatePlayer(magic: 27.5M);
        var weapon = new Weapon { Name = "Test staff", AttackPower = 15, DamageType = DamageType.Magical };
        weapon.Equip();
        player.Equipment.Add(weapon);
        var skill = GetBasicMagicSkill();

        Assert.AreEqual(42.5M, player.GetStat(StatType.Magic));
        Assert.AreEqual(4.25M, skill.CalculateDamagePower(player));
    }

    [TestMethod]
    public void CalculateDamagePower_UsesModifiedMagicStatWithoutCompoundingOrConsumingEffects()
    {
        var player = CreatePlayer(magic: 40M);
        var boost = RegisterMagicModifier(player, SupportEffectType.Boost, 7.25M);
        var reduction = RegisterMagicModifier(player, SupportEffectType.Reduce, 2.75M);
        var skill = GetBasicMagicSkill();
        skill.Power = 25;

        Assert.AreEqual(11.125M, skill.CalculateDamagePower(player));
        Assert.AreEqual(11.125M, skill.CalculateDamagePower(player));
        Assert.AreEqual(44.5M, player.GetStat(StatType.Magic));
        Assert.AreEqual(40M, player.GetBaseStat(StatType.Magic));
        Assert.AreEqual(2, boost.RemainingDuration);
        Assert.AreEqual(2, reduction.RemainingDuration);
    }

    [TestMethod]
    public void CreateAttackDamage_AppliesFractionalCorruptedReductionAfterScaling()
    {
        var caster = CreatePlayer(magic: 125M);
        var corrupted = RegisterStatus(caster, ElementalStatusEffectType.Corrupted, 2.25M);
        var skill = GetBasicMagicSkill();

        var attack = skill.CreateAttackDamage(caster);

        Assert.AreEqual(12.5M, skill.CalculateDamagePower(caster));
        Assert.AreEqual(10.25M, attack.StandardDamage);
        Assert.AreEqual(DamageType.Magical, attack.DamageType);
        Assert.AreEqual(0M, attack.ElementalDamage);
        Assert.IsNull(attack.Element);
        Assert.AreEqual(3, corrupted.RemainingDuration);
        Assert.AreEqual(10, caster.Archetype.CurrentResource);
    }

    [TestMethod]
    public void CreateAttackDamage_ClampsDamageAboveIntMaxValue()
    {
        var caster = CreatePlayer(magic: 3000000000M);
        var skill = GetBasicMagicSkill();
        skill.Power = 100;

        Assert.AreEqual(3000000000M, skill.CalculateDamagePower(caster));
        Assert.AreEqual((decimal)int.MaxValue, skill.CreateAttackDamage(caster).StandardDamage);
    }

    [DataTestMethod]
    [DataRow(0.0, 10, 0.0)]
    [DataRow(100.0, 0, 0.0)]
    [DataRow(100.0, 10, 10.0)]
    [DataRow(100.0, 10, 12.5)]
    public void Activate_NonPositiveEffectiveDamage_RejectsWithoutSpendingResourceOrCooldown(double magic, int power, double corrupted)
    {
        var caster = CreatePlayer(magic: (decimal)magic);
        var target = CreateMonster();
        var skill = GetBasicMagicSkill();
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
        var skill = GetBasicMagicSkill();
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
    public void Activate_FractionalCorruptedAndBlindedPower_ResolvesResistanceBeforeRounding()
    {
        var caster = CreatePlayer(magic: 125M);
        var target = CreateMonster(resistance: 2.5M);
        target.DefensePower = 50M;
        RegisterStatus(caster, ElementalStatusEffectType.Corrupted, 2.25M);
        RegisterStatus(target, ElementalStatusEffectType.Blinded, 1.75M);
        var skill = GetBasicMagicSkill();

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
        var caster = CreatePlayer(magic: 2.5M);
        var target = CreateMonster(resistance: 50M);
        var skill = GetBasicMagicSkill();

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
        var skill = GetBasicMagicSkill();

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
    public void Activate_AllEnemies_ResolvesEachTargetsResistanceBlindedAndDodgeIndependently()
    {
        var caster = CreatePlayer();
        var first = CreateMonster(resistance: 3.25M);
        var second = CreateMonster(resistance: 5M);
        RegisterStatus(second, ElementalStatusEffectType.Blinded, 2.5M);
        var dodging = CreateMonster(roll: 0.0);
        dodging.DodgeChance = 0.25M;
        var skill = GetBasicMagicSkill(TargetType.AllEnemies);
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
        var skill = GetBasicMagicSkill(TargetType.AllEnemies);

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
        var skill = GetBasicMagicSkill();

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
        var skill = GetBasicMagicSkill(TargetType.Self);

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
        var skill = GetBasicMagicSkill(targetType);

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
        var skill = GetBasicMagicSkill(TargetType.AllEnemies);

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster, multipleEnemies: [monster, monster]));

        Assert.AreEqual(100, monster.CurrentHealth);
        Assert.AreEqual(10, caster.Archetype.CurrentResource);
        Assert.AreEqual(10, skill.ElapsedTime);
    }

    [TestMethod]
    public void Clone_PreservesMagicConfigurationAndKeepsCooldownIndependent()
    {
        var skill = GetBasicMagicSkill(TargetType.AllEnemies);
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

    // ---------------------------------------------------------------------------
    // Damage type configuration and magical / hybrid mitigation
    // ---------------------------------------------------------------------------

    [DataTestMethod]
    [DataRow(DamageType.Magical, 9.75)]
    [DataRow(DamageType.Martial, 4.25)]
    [DataRow(DamageType.Hybrid, 7.0)]
    public void CalculateDamagePower_UsesConfiguredDamageTypeRatherThanSkillClass(DamageType damageType, double expected)
    {
        var caster = CreatePlayer(attack: 42.5M, magic: 97.5M);
        var skill = GetBasicMagicSkill();
        skill.DamageType = damageType;

        Assert.AreEqual((decimal)expected, skill.CalculateDamagePower(caster));

        var attack = skill.CreateAttackDamage(caster);
        Assert.AreEqual(damageType, attack.DamageType);
        Assert.AreEqual((decimal)expected, attack.StandardDamage);
        Assert.AreEqual(0M, attack.ElementalDamage);
        Assert.IsNull(attack.Element);
    }

    [TestMethod]
    public void Activate_HybridDamage_AveragesModifiedAttackAndMagicThenUsesHalfHigherMitigation()
    {
        var caster = CreatePlayer(attack: 40M, magic: 80M);
        var attackBoost = new SupportSkill
        {
            Name = "Attack boost",
            StatAffected = StatType.Attack,
            SupportEffect = SupportEffectType.Boost
        };
        caster.ActiveEffectManager.Register(new ActiveEffect(ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(attackBoost), 10M, 2, sourceSkill: attackBoost));
        RegisterMagicModifier(caster, SupportEffectType.Reduce, 5M);
        var target = CreateMonster(resistance: 8M);
        target.DefensePower = 12M;
        var skill = GetBasicMagicSkill();
        skill.DamageType = DamageType.Hybrid;
        skill.Power = 40;

        // ((40 + 10) + (80 - 5)) / 2 * 40% = 25, then 25 - (12 * 0.5) = 19.
        var attack = skill.Activate(caster, target).AttackResults.Single();

        Assert.AreEqual(25M, attack.IncomingStandardDamage);
        Assert.AreEqual(DamageType.Hybrid, attack.StandardDamageType);
        Assert.AreEqual(19, attack.FinalStandardDamage);
        Assert.AreEqual(81, target.CurrentHealth);
        Assert.AreEqual(8, caster.Archetype.CurrentResource);
    }

    [TestMethod]
    public void Activate_ShockedTarget_ReducesResistanceWhileCharredDefenseDoesNotAffectMagic()
    {
        var caster = CreatePlayer(magic: 125M);
        var shocked = CreateMonster(resistance: 5M);
        shocked.DefensePower = 20M;
        RegisterStatus(shocked, ElementalStatusEffectType.Shocked, 2.25M);

        var charred = CreateMonster(resistance: 5M);
        charred.DefensePower = 20M;
        RegisterStatus(charred, ElementalStatusEffectType.Charred, 2.25M);

        var skill = GetBasicMagicSkill(TargetType.AllEnemies);
        var result = skill.Activate(caster, multipleEnemies: [shocked, charred]);

        // Shocked: 12.5 - (5 - 2.25) = 9.75 => 10.
        // Charred only affects defense: 12.5 - 5 = 7.5 => 8.
        Assert.AreEqual(2.75M, shocked.GetStat(StatType.Resistance));
        Assert.AreEqual(5M, charred.GetStat(StatType.Resistance));
        Assert.AreEqual(12.5M, result.AttackResults[0].IncomingStandardDamage);
        Assert.AreEqual(12.5M, result.AttackResults[1].IncomingStandardDamage);
        Assert.AreEqual(10, result.AttackResults[0].FinalStandardDamage);
        Assert.AreEqual(8, result.AttackResults[1].FinalStandardDamage);
        Assert.AreEqual(90, shocked.CurrentHealth);
        Assert.AreEqual(92, charred.CurrentHealth);
    }

    [TestMethod]
    public void Activate_MonsterMagicCaster_UsesPlayerResistanceInsteadOfDefense()
    {
        var caster = CreateMonster(attack: 125M);
        var player = CreatePlayer();
        player.Archetype.DefenseBonus = 50M;
        player.Archetype.ResistanceBonus = 3.75M;
        var skill = GetBasicMagicSkill();

        var attack = skill.Activate(caster, player).AttackResults.Single();

        Assert.AreEqual(12.5M, attack.IncomingStandardDamage);
        Assert.AreEqual(9, attack.FinalStandardDamage);
        Assert.AreEqual(91, player.CurrentHealth);
        Assert.AreEqual(DamageType.Magical, attack.StandardDamageType);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.AreEqual(10, player.Archetype.CurrentResource);
    }
}