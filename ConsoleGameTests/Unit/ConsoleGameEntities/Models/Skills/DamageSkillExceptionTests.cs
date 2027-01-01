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
public class DamageSkillExceptionTests
{
    private static DamageSkill CreateSkill(string kind)
    {
        DamageSkill skill = kind switch
        {
            "Martial" => new MartialSkill { DamageType = DamageType.Martial },
            "Magic" => new MagicSkill { DamageType = DamageType.Magical },
            "Ultimate" => new UltimateSkill { DamageType = DamageType.Hybrid },
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        skill.Name = $"Test {kind}";
        skill.RequiredLevel = 3;
        skill.Cooldown = 3;
        skill.ElapsedTime = 10;
        skill.Power = 10;
        skill.Cost = 2;
        skill.TargetType = TargetType.SingleEnemy;
        skill.SkillCategory = kind == "Ultimate" ? SkillCategory.Ultimate : SkillCategory.Basic;
        return skill;
    }

    private static IRandomProvider CreateRandom()
    {
        var random = new Mock<IRandomProvider>(MockBehavior.Strict);
        random.Setup(r => r.NextDouble()).Returns(0.9);
        return random.Object;
    }

    private static Player CreatePlayer(int resource = 10, int level = 5, decimal attack = 100M, decimal magic = 100M)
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

    private static Monster CreateMonster(int level = 5, decimal attack = 100M)
        => new(CreateRandom())
        {
            Name = "Test monster",
            Level = level,
            CurrentHealth = 100,
            MaxHealth = 100,
            AttackPower = attack,
            DodgeChance = 0M,
            AggressionLevel = 0M,
            ThreatLevel = ThreatLevel.Medium
        };

    private static ActiveEffect ApplyCorrupted(ITargetable caster, decimal power)
    {
        var effect = new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(ElementalStatusEffectType.Corrupted), power, 3);
        caster.ActiveEffectManager.Register(effect);
        return effect;
    }

    private static void AssertPlayerUnchanged(DamageSkill skill, Player caster, int resource = 10, int elapsed = 10)
    {
        Assert.AreEqual(resource, caster.Archetype.CurrentResource);
        Assert.AreEqual(100, caster.CurrentHealth);
        Assert.AreEqual(0, caster.ActionItems.Count);
        Assert.AreEqual(elapsed, skill.ElapsedTime);
    }

    private static void AssertMonsterUnchanged(Monster monster)
    {
        Assert.AreEqual(100, monster.CurrentHealth);
        Assert.AreEqual(0, monster.ActionItems.Count);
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

    // Shared execution validation

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_NullCaster_ThrowsArgumentNullException(string kind)
    {
        var skill = CreateSkill(kind);
        var target = CreateMonster();

        Assert.ThrowsException<ArgumentNullException>(() => skill.Activate(null!, target));

        Assert.AreEqual(10, skill.ElapsedTime);
        Assert.AreEqual(10, skill.Power);
        AssertMonsterUnchanged(target);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_UnsupportedCaster_ThrowsInvalidOperationException(string kind)
    {
        var skill = CreateSkill(kind);
        var caster = new Mock<ITargetable>(MockBehavior.Strict);
        var target = CreateMonster();

        Assert.ThrowsException<InvalidOperationException>(() => skill.Activate(caster.Object, target));

        Assert.AreEqual(10, skill.ElapsedTime);
        AssertMonsterUnchanged(target);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_NegativePower_ThrowsWithoutConsumingResources(string kind)
    {
        var skill = CreateSkill(kind);
        skill.Power = -10;
        var player = CreatePlayer();
        var target = CreateMonster();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.Activate(player, target));

        Assert.AreEqual(-10, skill.Power);
        AssertPlayerUnchanged(skill, player);
        AssertMonsterUnchanged(target);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_InsufficientResources_DoesNotResetCooldown(string kind)
    {
        var skill = CreateSkill(kind);
        skill.Cost = 10;
        var player = CreatePlayer(resource: 5);
        var target = CreateMonster();

        Assert.ThrowsException<SkillResourceException>(() => skill.Activate(player, target));

        AssertPlayerUnchanged(skill, player, resource: 5);
        AssertMonsterUnchanged(target);
        Assert.IsFalse(skill.IsOnCooldown);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_NegativeCost_ThrowsWithoutConsumingResources(string kind)
    {
        var skill = CreateSkill(kind);
        skill.Cost = -1;
        var player = CreatePlayer();
        var target = CreateMonster();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.Activate(player, target));

        AssertPlayerUnchanged(skill, player);
        AssertMonsterUnchanged(target);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_PlayerBelowRequiredLevel_DoesNotSpendResourceOrCooldown(string kind)
    {
        var skill = CreateSkill(kind);
        var player = CreatePlayer(level: 2);
        var target = CreateMonster();

        Assert.ThrowsException<InvalidSkillLevelException>(() => skill.Activate(player, target));

        AssertPlayerUnchanged(skill, player);
        AssertMonsterUnchanged(target);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_MonsterBelowRequiredLevel_DoesNotSpendCooldown(string kind)
    {
        var skill = CreateSkill(kind);
        var caster = CreateMonster(level: 2);
        var target = CreatePlayer();

        Assert.ThrowsException<InvalidSkillLevelException>(() => skill.Activate(caster, target));

        AssertMonsterUnchanged(caster);
        AssertPlayerUnchanged(skill, target);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_PlayerUsingThreatRestrictedSkill_ThrowsConfigurationException(string kind)
    {
        var skill = CreateSkill(kind);
        skill.MinimumThreatLevel = ThreatLevel.High;
        var player = CreatePlayer();
        var target = CreateMonster();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(player, target));

        AssertPlayerUnchanged(skill, player);
        AssertMonsterUnchanged(target);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_MonsterBelowMinimumThreatLevel_DoesNotSpendCooldown(string kind)
    {
        var skill = CreateSkill(kind);
        skill.MinimumThreatLevel = ThreatLevel.High;
        var caster = CreateMonster();
        var target = CreatePlayer();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(caster, target));

        AssertMonsterUnchanged(caster);
        AssertPlayerUnchanged(skill, target);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_InvalidMinimumThreatLevel_ThrowsConfigurationException(string kind)
    {
        var skill = CreateSkill(kind);
        skill.MinimumThreatLevel = (ThreatLevel)999;
        var caster = CreatePlayer();
        var target = CreateMonster();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(caster, target));

        AssertPlayerUnchanged(skill, caster);
        AssertMonsterUnchanged(target);
    }

    // Target validation must complete before any attack or resource consumption

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_MissingSingleTarget_ThrowsInvalidTargetException(string kind)
    {
        var skill = CreateSkill(kind);
        var caster = CreatePlayer();

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster));

        AssertPlayerUnchanged(skill, caster);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_NullOrEmptyEnemyList_ThrowsInvalidTargetException(string kind)
    {
        var skill = CreateSkill(kind);
        skill.TargetType = TargetType.AllEnemies;
        var caster = CreatePlayer();

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster));
        AssertPlayerUnchanged(skill, caster);
        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster, multipleEnemies: []));
        AssertPlayerUnchanged(skill, caster);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_InvalidEnemyType_ThrowsBeforeDamage(string kind)
    {
        var skill = CreateSkill(kind);
        var caster = CreatePlayer();
        var friendly = CreatePlayer();

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster, friendly));

        AssertPlayerUnchanged(skill, caster);
        AssertPlayerUnchanged(skill, friendly);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_AllEnemies_RejectsInvalidLaterTargetWithoutDamagingEarlierTarget(string kind)
    {
        var skill = CreateSkill(kind);
        skill.TargetType = TargetType.AllEnemies;
        var caster = CreatePlayer();
        var first = CreateMonster();
        var friendly = CreatePlayer();

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster, multipleEnemies: [first, friendly]));

        AssertPlayerUnchanged(skill, caster);
        AssertPlayerUnchanged(skill, friendly);
        AssertMonsterUnchanged(first);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_AllEnemies_NullEntry_RejectsBeforeDamagingEarlierTarget(string kind)
    {
        var skill = CreateSkill(kind);
        skill.TargetType = TargetType.AllEnemies;
        var caster = CreatePlayer();
        var first = CreateMonster();

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster, multipleEnemies: [first, null!]));

        AssertPlayerUnchanged(skill, caster);
        AssertMonsterUnchanged(first);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_AllEnemies_DuplicateTarget_RejectsBeforeDamage(string kind)
    {
        var skill = CreateSkill(kind);
        skill.TargetType = TargetType.AllEnemies;
        var caster = CreatePlayer();
        var target = CreateMonster();

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster, multipleEnemies: [target, target]));

        AssertPlayerUnchanged(skill, caster);
        AssertMonsterUnchanged(target);
    }

    [DataTestMethod]
    [DataRow("Martial", TargetType.Self)]
    [DataRow("Martial", TargetType.SingleAlly)]
    [DataRow("Martial", TargetType.AllAllies)]
    [DataRow("Magic", TargetType.Self)]
    [DataRow("Magic", TargetType.SingleAlly)]
    [DataRow("Magic", TargetType.AllAllies)]
    [DataRow("Ultimate", TargetType.Self)]
    [DataRow("Ultimate", TargetType.SingleAlly)]
    [DataRow("Ultimate", TargetType.AllAllies)]
    public void Activate_PlayerUnsupportedTargetType_ThrowsConfigurationException(string kind, TargetType targetType)
    {
        var skill = CreateSkill(kind);
        skill.TargetType = targetType;
        var caster = CreatePlayer();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(caster));

        AssertPlayerUnchanged(skill, caster);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_InvalidTargetTypeEnum_ThrowsInvalidTargetException(string kind)
    {
        var skill = CreateSkill(kind);
        skill.TargetType = (TargetType)999;
        var caster = CreatePlayer();
        var target = CreateMonster();

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster, target));

        AssertPlayerUnchanged(skill, caster);
        AssertMonsterUnchanged(target);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_MonsterAllEnemies_RejectsEvenWhenProvidedTargetsAreValid(string kind)
    {
        var skill = CreateSkill(kind);
        skill.TargetType = TargetType.AllEnemies;
        var caster = CreateMonster();
        var target = CreatePlayer();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(caster, multipleEnemies: [target]));

        AssertMonsterUnchanged(caster);
        AssertPlayerUnchanged(skill, target);
    }

    // Damage construction must succeed before activation is committed

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_InvalidDamageType_ThrowsBeforeConsumingResource(string kind)
    {
        var skill = CreateSkill(kind);
        skill.DamageType = (DamageType)999;
        var caster = CreatePlayer();
        var target = CreateMonster();

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.CreateAttackDamage(caster));
        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.Activate(caster, target));

        AssertPlayerUnchanged(skill, caster);
        AssertMonsterUnchanged(target);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_ZeroPower_ThrowsAttackExceptionWithoutSpendingResource(string kind)
    {
        var skill = CreateSkill(kind);
        skill.Power = 0;
        var caster = CreatePlayer();
        var target = CreateMonster();

        Assert.AreEqual(0M, skill.CreateAttackDamage(caster).StandardDamage);
        Assert.ThrowsException<AttackException>(() => skill.Activate(caster, target));

        AssertPlayerUnchanged(skill, caster);
        AssertMonsterUnchanged(target);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_ZeroOffensiveStat_ThrowsAttackExceptionWithoutSpendingResource(string kind)
    {
        var skill = CreateSkill(kind);
        var caster = CreatePlayer(attack: 0M, magic: 0M);
        var target = CreateMonster();

        Assert.AreEqual(0M, skill.CreateAttackDamage(caster).StandardDamage);
        Assert.ThrowsException<AttackException>(() => skill.Activate(caster, target));

        AssertPlayerUnchanged(skill, caster);
        AssertMonsterUnchanged(target);
    }

    [DataTestMethod]
    [DataRow("Martial", 10.0)]
    [DataRow("Martial", 10.25)]
    [DataRow("Magic", 10.0)]
    [DataRow("Magic", 10.25)]
    [DataRow("Ultimate", 10.0)]
    [DataRow("Ultimate", 10.25)]
    public void Activate_CorruptedSuppressesAllDamage_DoesNotSpendResourceOrCooldown(string kind, double reduction)
    {
        var skill = CreateSkill(kind);
        var caster = CreatePlayer();
        var target = CreateMonster();
        var corrupted = ApplyCorrupted(caster, (decimal)reduction);

        Assert.AreEqual(10M, skill.CalculateDamagePower(caster));
        Assert.AreEqual(0M, skill.CreateAttackDamage(caster).StandardDamage);
        Assert.ThrowsException<AttackException>(() => skill.Activate(caster, target));

        AssertPlayerUnchanged(skill, caster);
        AssertMonsterUnchanged(target);
        Assert.AreEqual(3, corrupted.RemainingDuration);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_MonsterDamageSuppressed_DoesNotSpendCooldown(string kind)
    {
        var skill = CreateSkill(kind);
        var caster = CreateMonster();
        var target = CreatePlayer();
        ApplyCorrupted(caster, 10M);

        Assert.ThrowsException<AttackException>(() => skill.Activate(caster, target));

        AssertMonsterUnchanged(caster);
        AssertPlayerUnchanged(skill, target);
    }

    // Ordering of shared validation and damage calculation

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_OnCooldown_TakesPrecedenceOverCasterAndTargetValidation(string kind)
    {
        var skill = CreateSkill(kind);
        skill.ElapsedTime = 2;
        skill.Power = -10;

        Assert.ThrowsException<SkillCooldownException>(() => skill.Activate(null!));

        Assert.AreEqual(2, skill.ElapsedTime);
        Assert.AreEqual(-10, skill.Power);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_InvalidCasterLevel_TakesPrecedenceOverMissingTarget(string kind)
    {
        var skill = CreateSkill(kind);
        var caster = CreatePlayer(level: 2);

        Assert.ThrowsException<InvalidSkillLevelException>(() => skill.Activate(caster));

        AssertPlayerUnchanged(skill, caster);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_InvalidTarget_TakesPrecedenceOverSuppressedDamageAndInsufficientResource(string kind)
    {
        var skill = CreateSkill(kind);
        skill.Power = 0;
        var caster = CreatePlayer(resource: 0);

        Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(caster));

        AssertPlayerUnchanged(skill, caster, resource: 0);
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_SuppressedDamage_TakesPrecedenceOverInsufficientResource(string kind)
    {
        var skill = CreateSkill(kind);
        skill.Power = 0;
        var caster = CreatePlayer(resource: 0);
        var target = CreateMonster();

        Assert.ThrowsException<AttackException>(() => skill.Activate(caster, target));

        AssertPlayerUnchanged(skill, caster, resource: 0);
        AssertMonsterUnchanged(target);
    }

    // Once execution is committed, exceptions do not refund the skill

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_TargetThrows_ResourcesConsumedAndCooldownReset(string kind)
    {
        var skill = CreateSkill(kind);
        var caster = CreatePlayer();
        var target = new ThrowingMonster { CurrentHealth = 100, MaxHealth = 100 };

        var exception = Assert.ThrowsException<InvalidOperationException>(() => skill.Activate(caster, target));

        StringAssert.Contains(exception.Message, "Simulated target failure");
        Assert.AreEqual(8, caster.Archetype.CurrentResource);
        AssertMonsterUnchanged(target);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
        CollectionAssert.Contains(caster.ActionItems.Values.ToList(), $"You use {skill.Name}!");
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_MonsterTargetThrows_CooldownResetAndActionRetained(string kind)
    {
        var skill = CreateSkill(kind);
        var caster = CreateMonster();
        var target = new ThrowingPlayer { CurrentHealth = 100, MaxHealth = 100, Archetype = new Archetype(10) };

        var exception = Assert.ThrowsException<InvalidOperationException>(() => skill.Activate(caster, target));

        StringAssert.Contains(exception.Message, "Simulated player target failure");
        Assert.AreEqual(100, target.CurrentHealth);
        Assert.AreEqual(10, target.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
        CollectionAssert.Contains(caster.ActionItems.Values.ToList(), $"Test monster uses {skill.Name}!");
    }

    [DataTestMethod]
    [DataRow("Martial")]
    [DataRow("Magic")]
    [DataRow("Ultimate")]
    public void Activate_AllEnemies_LaterTargetThrows_EarlierDamageRetainedAndRemainingTargetsUntouched(string kind)
    {
        var skill = CreateSkill(kind);
        skill.TargetType = TargetType.AllEnemies;
        var caster = CreatePlayer();
        var first = CreateMonster();
        var second = new ThrowingMonster { CurrentHealth = 100, MaxHealth = 100 };
        var third = CreateMonster();

        var exception = Assert.ThrowsException<InvalidOperationException>(() => skill.Activate(caster, multipleEnemies: [first, second, third]));

        StringAssert.Contains(exception.Message, "Simulated target failure");
        Assert.AreEqual(90, first.CurrentHealth);
        AssertMonsterUnchanged(second);
        AssertMonsterUnchanged(third);
        Assert.AreEqual(8, caster.Archetype.CurrentResource);
        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
        Assert.AreEqual(1, caster.ActionItems.Count);
    }
}