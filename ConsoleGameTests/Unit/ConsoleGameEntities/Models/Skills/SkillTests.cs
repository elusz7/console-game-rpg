using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Exceptions.Skills;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Moq;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Skills;

[TestClass]
public class SkillTests
{
    // Expose protected base-class helpers without involving a particular skill's combat rules.
    private sealed class TestSkill : Skill
    {
        public bool AllowAllyTargets { get; set; }
        protected override bool AllowsAllyTargets => AllowAllyTargets;

        public decimal PercentagePower(decimal baseValue, bool minimumOne = false, decimal multiplier = 1M)
            => CalculatePercentagePower(baseValue, minimumOne, multiplier);

        public void CheckCaster(ITargetable caster) => ValidateCasterRequirements(caster);

        public void CheckTargets(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
            => ValidateTargets(caster, singleEnemy, multipleEnemies);

        public void Spend(Player player) => ConsumePlayerResources(player);
        public void Refund(Player player) => RefundPlayerResources(player);

        public override SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
            => throw new NotSupportedException("Use a concrete skill for activation tests.");

        public override Skill Clone()
        {
            var clone = new TestSkill();
            CopyTo(clone);
            return clone;
        }
    }

    private static Player CreatePlayer(int resource = 12, int level = 3)
    {
        return new Player
        {
            Name = "Test Player",
            Level = level,
            MaxHealth = 100,
            CurrentHealth = 100,
            Archetype = new Archetype(resource) { AttackBonus = 100M }
        };
    }

    private static Monster CreateMonster(int level = 3, ThreatLevel threat = ThreatLevel.Low)
    {
        return new Monster
        {
            Name = "Test Monster",
            Level = level,
            ThreatLevel = threat,
            MaxHealth = 100,
            CurrentHealth = 100,
            AttackPower = 10M,
            DodgeChance = 0M,
            AggressionLevel = 0M
        };
    }

    private static MartialSkill CreateReadyDamageSkill(int cost = 5)
        => new()
        {
            Name = "Test strike",
            Power = 5,
            DamageType = DamageType.Martial,
            RequiredLevel = 1,
            Cost = cost,
            Cooldown = 5,
            ElapsedTime = 10,
            TargetType = TargetType.SingleEnemy,
            SkillCategory = SkillCategory.Basic
        };

    [TestMethod]
    public void Activate_Throws_WhenSkillIsOnCooldown()
    {
        var skill = new MartialSkill { Cooldown = 5, ElapsedTime = 0 };
        var caster = new Player();

        var ex = Assert.ThrowsException<SkillCooldownException>(() => skill.Activate(caster));
        StringAssert.Contains(ex.Message, "on cooldown");
    }

    [TestMethod]
    public void Activate_Throws_WhenCasterLevelTooLow()
    {
        var caster = new Player() { Level = 3 };

        var skill = new MartialSkill { RequiredLevel = 5, ElapsedTime = 10 };

        var ex = Assert.ThrowsException<InvalidSkillLevelException>(() => skill.Activate(caster));
        StringAssert.Contains(ex.Message, "does not meet the required level");
    }

    [TestMethod]
    public void Activate_Throws_WhenTargetMissing_ForSingleEnemy()
    {
        var player = new Player { Level = 3 };

        var skill = new MartialSkill { RequiredLevel = 1, TargetType = TargetType.SingleEnemy, ElapsedTime = 10 };

        var ex = Assert.ThrowsException<InvalidTargetException>(() => skill.Activate(player));
        StringAssert.Contains(ex.Message, "Single enemy target not provided");
    }

    [TestMethod]
    public void Activate_ConsumesResources_AndAddsActionItem_ForPlayer()
    {
        var player = CreatePlayer();
        player.Archetype.UseResource(2);
        var skill = CreateReadyDamageSkill();
        var monster = CreateMonster();

        var result = skill.Activate(player, monster);

        Assert.AreEqual(5, player.Archetype.CurrentResource);
        CollectionAssert.Contains(player.ActionItems.Values.ToList(), "You use Test strike!");
        Assert.AreSame(skill, result.Skill);
        Assert.IsTrue(result.HasAttackResults);
        Assert.IsFalse(result.HasSupportResults);
        Assert.AreEqual(5M, result.AttackResults.Single().IncomingStandardDamage);
    }

    [TestMethod]
    public void Activate_Throws_SkillResourceException_WhenUseResourceThrows()
    {
        var skill = CreateReadyDamageSkill(cost: 10);
        var caster = CreatePlayer(resource: 5);
        var monster = CreateMonster();

        var ex = Assert.ThrowsException<SkillResourceException>(() => skill.Activate(caster, monster));

        StringAssert.Contains(ex.Message, "Not enough resource");
        Assert.AreEqual(5, caster.Archetype.CurrentResource);
        Assert.AreEqual(10, skill.ElapsedTime);
        Assert.AreEqual(0, caster.ActionItems.Count);
        Assert.AreEqual(100, monster.CurrentHealth);
    }

    [TestMethod]
    public void Activate_ResetsElapsedTime_AfterActivation()
    {
        var player = CreatePlayer();
        var skill = CreateReadyDamageSkill();
        var monster = CreateMonster();

        var result = skill.Activate(player, monster);

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
        Assert.AreSame(skill, result.Skill);
        Assert.AreEqual(1, result.AttackResults.Count);
    }

    [TestMethod]
    public void UpdateElapsedTime_IncrementsElapsedTime()
    {
        var skill = new MartialSkill { ElapsedTime = 5 };
        skill.UpdateElapsedTime();
        Assert.AreEqual(6, skill.ElapsedTime);
    }

    [TestMethod]
    public void InitializeSkill_SetsElapsedTimeToCooldownPlusOne()
    {
        var skill = new MartialSkill { Cooldown = 5 };
        skill.InitializeSkill(1);
        Assert.AreEqual(6, skill.ElapsedTime);
    }

    [TestMethod]
    public void IsOnCooldown_ReturnsTrue_WhenElapsedTimeLessThanCooldown()
    {
        var skill = new MartialSkill { Cooldown = 5, ElapsedTime = 3 };
        Assert.IsTrue(skill.IsOnCooldown);
    }

    [TestMethod]
    public void IsOnCooldown_ReturnsFalse_WhenElapsedTimeEqualsOrGreaterThanCooldown()
    {
        var skill = new MartialSkill { Cooldown = 5, ElapsedTime = 5 };
        Assert.IsFalse(skill.IsOnCooldown);

        skill.ElapsedTime = 10;
        Assert.IsFalse(skill.IsOnCooldown);
    }

    // ---------------------------------------------------------------------------
    // Shared percentage power calculation
    // ---------------------------------------------------------------------------

    [DataTestMethod]
    [DataRow(100.0, 25, false, 1.0, 25.0)]
    [DataRow(17.5, 15, false, 1.0, 2.625)]
    [DataRow(17.5, 15, false, 0.5, 1.3125)]
    [DataRow(20.0, 150, false, 1.25, 37.5)]
    [DataRow(2.5, 10, false, 1.0, 0.25)]
    [DataRow(2.5, 10, true, 1.0, 1.0)]
    [DataRow(20.0, 10, true, 0.25, 1.0)]
    [DataRow(17.5, 15, true, 1.0, 2.625)]
    public void CalculatePercentagePower_AppliesPercentageMultiplierAndOptionalMinimum(
        double baseValue, int power, bool minimumOne, double multiplier, double expected)
    {
        var skill = new TestSkill { Power = power };

        var result = skill.PercentagePower((decimal)baseValue, minimumOne, (decimal)multiplier);

        Assert.AreEqual((decimal)expected, result);
        Assert.AreEqual(power, skill.Power);
    }

    [DataTestMethod]
    [DataRow(0.0, 25, true, 1.0)]
    [DataRow(-5.0, 25, true, 1.0)]
    [DataRow(100.0, 0, true, 1.0)]
    [DataRow(100.0, 25, true, 0.0)]
    public void CalculatePercentagePower_NonPositiveInputDoesNotProduceMinimumOne(
        double baseValue, int power, bool minimumOne, double multiplier)
    {
        var skill = new TestSkill { Power = power };

        Assert.AreEqual(0M, skill.PercentagePower((decimal)baseValue, minimumOne, (decimal)multiplier));
    }

    [TestMethod]
    public void CalculatePercentagePower_NegativePower_ThrowsEvenWithZeroBase()
    {
        var skill = new TestSkill { Power = -1 };

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.PercentagePower(0M, minimumOne: true));
    }

    [TestMethod]
    public void CalculatePercentagePower_NegativeMultiplier_ThrowsEvenWithZeroPower()
    {
        var skill = new TestSkill { Power = 0 };

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.PercentagePower(100M, multiplier: -0.25M));
    }

    [TestMethod]
    public void CalculatePercentagePower_LargePower_PreservesDecimalResultAboveIntMaxValue()
    {
        var skill = new TestSkill { Power = int.MaxValue };

        Assert.AreEqual(2147483647000M, skill.PercentagePower(100000M));
    }

    [TestMethod]
    public void CalculatePercentagePower_DecimalOverflow_ThrowsInsteadOfWrapping()
    {
        var skill = new TestSkill { Power = 200 };

        Assert.ThrowsException<OverflowException>(() => skill.PercentagePower(decimal.MaxValue));
    }

    // ---------------------------------------------------------------------------
    // Cooldown lifecycle and boundaries
    // ---------------------------------------------------------------------------

    [DataTestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(100)]
    public void InitializeSkill_NonNegativeLevel_SetsReadyCooldownRegardlessOfPriorElapsedTime(int level)
    {
        var skill = new TestSkill { Cooldown = 4, ElapsedTime = 1, RequiredLevel = 5 };

        skill.InitializeSkill(level);

        Assert.AreEqual(5, skill.ElapsedTime);
        Assert.IsFalse(skill.IsOnCooldown);
        Assert.AreEqual(5, skill.RequiredLevel);
    }

    [TestMethod]
    public void InitializeSkill_NegativeLevel_ThrowsWithoutChangingElapsedTime()
    {
        var skill = new TestSkill { Cooldown = 4, ElapsedTime = 2 };

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.InitializeSkill(-1));

        Assert.AreEqual(2, skill.ElapsedTime);
    }

    [TestMethod]
    public void InitializeSkill_NegativeCooldown_ThrowsWithoutChangingElapsedTime()
    {
        var skill = new TestSkill { Cooldown = -1, ElapsedTime = 2 };

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.InitializeSkill(1));

        Assert.AreEqual(2, skill.ElapsedTime);
    }

    [TestMethod]
    public void InitializeSkill_MaximumCooldown_SaturatesWithoutOverflow()
    {
        var skill = new TestSkill { Cooldown = int.MaxValue, ElapsedTime = 0 };

        skill.InitializeSkill(1);

        Assert.AreEqual(int.MaxValue, skill.ElapsedTime);
        Assert.IsFalse(skill.IsOnCooldown);
    }

    [TestMethod]
    public void UpdateElapsedTime_NearMaximumValue_SaturatesWithoutOverflow()
    {
        var skill = new TestSkill { Cooldown = int.MaxValue, ElapsedTime = int.MaxValue - 1 };
        Assert.IsTrue(skill.IsOnCooldown);

        skill.UpdateElapsedTime();

        Assert.AreEqual(int.MaxValue, skill.ElapsedTime);
        Assert.IsFalse(skill.IsOnCooldown);

        skill.UpdateElapsedTime();

        Assert.AreEqual(int.MaxValue, skill.ElapsedTime);
        Assert.IsFalse(skill.IsOnCooldown);
    }

    [TestMethod]
    public void Reset_PositiveCooldown_MakesSkillUnavailableUntilElapsedTimeReachesCooldown()
    {
        var skill = new TestSkill { Cooldown = 2, ElapsedTime = 10 };

        skill.Reset();

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsTrue(skill.IsOnCooldown);
        skill.UpdateElapsedTime();
        Assert.IsTrue(skill.IsOnCooldown);
        skill.UpdateElapsedTime();
        Assert.IsFalse(skill.IsOnCooldown);
    }

    [TestMethod]
    public void Reset_ZeroCooldown_RemainsReady()
    {
        var skill = new TestSkill { Cooldown = 0, ElapsedTime = 10 };

        skill.Reset();

        Assert.AreEqual(0, skill.ElapsedTime);
        Assert.IsFalse(skill.IsOnCooldown);
    }

    // ---------------------------------------------------------------------------
    // Shared caster requirements
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ValidateCasterRequirements_NullOrUnsupportedCaster_Throws()
    {
        var skill = new TestSkill { Power = 10, RequiredLevel = 1 };

        Assert.ThrowsException<ArgumentNullException>(() => skill.CheckCaster(null!));
        Assert.ThrowsException<InvalidOperationException>(() => skill.CheckCaster(Mock.Of<ITargetable>()));
    }

    [TestMethod]
    public void ValidateCasterRequirements_NegativePower_ThrowsBeforeResourceChanges()
    {
        var skill = new TestSkill { Power = -1, Cost = 5, RequiredLevel = 1, ElapsedTime = 10 };
        var player = CreatePlayer();

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.CheckCaster(player));

        Assert.AreEqual(12, player.Archetype.CurrentResource);
        Assert.AreEqual(10, skill.ElapsedTime);
    }

    [TestMethod]
    public void ValidateCasterRequirements_LevelAtRequirement_IsValidForPlayerAndMonster()
    {
        var skill = new TestSkill { RequiredLevel = 3, Power = 10 };

        skill.CheckCaster(CreatePlayer(level: 3));
        skill.CheckCaster(CreateMonster(level: 3));
    }

    [TestMethod]
    public void ValidateCasterRequirements_MonsterLevelBelowRequirement_Throws()
    {
        var skill = new TestSkill { RequiredLevel = 4, Power = 10 };

        var ex = Assert.ThrowsException<InvalidSkillLevelException>(() => skill.CheckCaster(CreateMonster(level: 3)));

        StringAssert.Contains(ex.Message, "does not meet the required level");
    }

    [TestMethod]
    public void ValidateCasterRequirements_UndefinedMinimumThreatLevel_Throws()
    {
        var skill = new TestSkill { RequiredLevel = 1, Power = 10, MinimumThreatLevel = (ThreatLevel)999 };

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.CheckCaster(CreateMonster()));
        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.CheckCaster(CreatePlayer()));
    }

    [TestMethod]
    public void ValidateCasterRequirements_PlayerCannotUseMonsterThreatRestrictedSkill()
    {
        var skill = new TestSkill { RequiredLevel = 1, Power = 10, MinimumThreatLevel = ThreatLevel.Low };
        var player = CreatePlayer();

        var exception = Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.CheckCaster(player));

        StringAssert.Contains(exception.Message, "Players cannot use monster threat-restricted skills");
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    public void ValidateCasterRequirements_MonsterBelowMinimumThreatLevel_Throws(ThreatLevel threat)
    {
        var skill = new TestSkill { RequiredLevel = 1, Power = 10, MinimumThreatLevel = ThreatLevel.High };

        var ex = Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.CheckCaster(CreateMonster(threat: threat)));

        StringAssert.Contains(ex.Message, "does not meet the minimum threat level");
    }

    [DataTestMethod]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void ValidateCasterRequirements_MonsterAtOrAboveMinimumThreatLevel_IsValid(ThreatLevel threat)
    {
        var skill = new TestSkill { RequiredLevel = 1, Power = 10, MinimumThreatLevel = ThreatLevel.High };

        skill.CheckCaster(CreateMonster(threat: threat));
    }

    // ---------------------------------------------------------------------------
    // Shared target validation
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ValidateTargets_NullCaster_Throws()
    {
        var skill = new TestSkill { TargetType = TargetType.Self };

        Assert.ThrowsException<ArgumentNullException>(() => skill.CheckTargets(null!));
    }

    [TestMethod]
    public void ValidateTargets_UnsupportedCasterOrUndefinedTargetType_Throws()
    {
        var skill = new TestSkill { TargetType = TargetType.Self };
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(Mock.Of<ITargetable>()));

        skill.TargetType = (TargetType)999;
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(CreatePlayer()));
    }

    [TestMethod]
    public void ValidateTargets_Self_DoesNotRequireAnotherCombatant()
    {
        var skill = new TestSkill { TargetType = TargetType.Self };

        skill.CheckTargets(CreatePlayer());
        skill.CheckTargets(CreateMonster());
    }

    [TestMethod]
    public void ValidateTargets_SingleEnemy_AllowsOppositeCombatantTypes()
    {
        var skill = new TestSkill { TargetType = TargetType.SingleEnemy };
        var player = CreatePlayer();
        var monster = CreateMonster();

        skill.CheckTargets(player, monster);
        skill.CheckTargets(monster, player);
    }

    [TestMethod]
    public void ValidateTargets_SingleEnemy_RejectsMissingSameSideOrUnsupportedTarget()
    {
        var skill = new TestSkill { TargetType = TargetType.SingleEnemy };
        var player = CreatePlayer();
        var monster = CreateMonster();

        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(player));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(player, CreatePlayer()));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(monster, CreateMonster()));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(player, Mock.Of<ITargetable>()));
    }

    [TestMethod]
    public void ValidateTargets_AllEnemies_RejectsNullEmptyMixedOrNullContainingCollections()
    {
        var skill = new TestSkill { TargetType = TargetType.AllEnemies };
        var player = CreatePlayer();
        var monster = CreateMonster();

        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(player));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(player, multipleEnemies: []));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(player, multipleEnemies: [monster, CreatePlayer()]));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(player, multipleEnemies: [monster, null!]));
    }

    [TestMethod]
    public void ValidateTargets_AllEnemies_UsesReferenceIdentityForDuplicateDetection()
    {
        var skill = new TestSkill { TargetType = TargetType.AllEnemies };
        var player = CreatePlayer();
        var first = CreateMonster();
        var second = CreateMonster();
        first.Id = 42;
        second.Id = 42;

        skill.CheckTargets(player, multipleEnemies: [first, second]);

        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(player, multipleEnemies: [first, first]));
    }

    [DataTestMethod]
    [DataRow(TargetType.SingleAlly)]
    [DataRow(TargetType.AllAllies)]
    public void ValidateTargets_AllyTargetsNotSupportedBySkill_ThrowsConfigurationException(TargetType targetType)
    {
        var caster = CreateMonster();
        var ally = CreateMonster();
        var skill = new TestSkill { TargetType = targetType, AllowAllyTargets = false };

        Assert.ThrowsException<InvalidSkillConfigurationException>(() => skill.CheckTargets(caster, ally, [ally]));
    }

    [TestMethod]
    public void ValidateTargets_SingleAlly_RequiresDistinctLivingMonster()
    {
        var caster = CreateMonster();
        var ally = CreateMonster();
        var defeated = CreateMonster();
        defeated.CurrentHealth = 0;
        var skill = new TestSkill { TargetType = TargetType.SingleAlly, AllowAllyTargets = true };

        skill.CheckTargets(caster, ally);

        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(caster));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(caster, caster));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(caster, defeated));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(caster, CreatePlayer()));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(CreatePlayer(), ally));
    }

    [TestMethod]
    public void ValidateTargets_AllAllies_RequiresNonemptyUniqueLivingMonsterCollection()
    {
        var caster = CreateMonster();
        var first = CreateMonster();
        var second = CreateMonster();
        var defeated = CreateMonster();
        defeated.CurrentHealth = -1;
        var skill = new TestSkill { TargetType = TargetType.AllAllies, AllowAllyTargets = true };

        skill.CheckTargets(caster, multipleEnemies: [first, second]);

        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(caster));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(caster, multipleEnemies: []));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(caster, multipleEnemies: [first, first]));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(caster, multipleEnemies: [first, defeated]));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(caster, multipleEnemies: [first, caster]));
        Assert.ThrowsException<InvalidTargetException>(() => skill.CheckTargets(caster, multipleEnemies: [first, CreatePlayer()]));
    }

    // ---------------------------------------------------------------------------
    // Shared resource helpers and clone configuration
    // ---------------------------------------------------------------------------

    [TestMethod]
    public void ConsumeAndRefundPlayerResources_UsesConfiguredCostAndDoesNotExceedMaximum()
    {
        var player = CreatePlayer(resource: 12);
        var skill = new TestSkill { Cost = 5 };

        skill.Spend(player);
        Assert.AreEqual(7, player.Archetype.CurrentResource);

        skill.Refund(player);
        Assert.AreEqual(12, player.Archetype.CurrentResource);

        skill.Refund(player);
        Assert.AreEqual(12, player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void ConsumeAndRefundPlayerResources_NegativeCost_ThrowsWithoutChangingResource()
    {
        var player = CreatePlayer();
        var skill = new TestSkill { Cost = -1 };

        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.Spend(player));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => skill.Refund(player));

        Assert.AreEqual(12, player.Archetype.CurrentResource);
    }

    [TestMethod]
    public void Clone_CopiesSharedConfigurationWithoutPersistedIdentityOrRuntimeState()
    {
        var original = new TestSkill
        {
            Id = 42,
            Name = "Test skill",
            Description = "Test description",
            IsCore = true,
            RequiredLevel = 4,
            MinimumThreatLevel = ThreatLevel.High,
            Cost = 3,
            Power = 45,
            Cooldown = 7,
            ElapsedTime = 8,
            TargetType = TargetType.SingleEnemy,
            SkillType = "TestSkill",
            SkillCategory = SkillCategory.Basic,
            ArchetypeId = 15,
            Archetype = new Archetype(),
            MonsterId = 21,
            Monster = CreateMonster()
        };

        var clone = original.Clone();

        Assert.AreNotSame(original, clone);
        Assert.AreEqual(original.Name, clone.Name);
        Assert.AreEqual(original.Description, clone.Description);
        Assert.AreEqual(original.IsCore, clone.IsCore);
        Assert.AreEqual(original.RequiredLevel, clone.RequiredLevel);
        Assert.AreEqual(original.MinimumThreatLevel, clone.MinimumThreatLevel);
        Assert.AreEqual(original.Cost, clone.Cost);
        Assert.AreEqual(original.Power, clone.Power);
        Assert.AreEqual(original.Cooldown, clone.Cooldown);
        Assert.AreEqual(original.TargetType, clone.TargetType);
        Assert.AreEqual(original.SkillType, clone.SkillType);
        Assert.AreEqual(original.SkillCategory, clone.SkillCategory);
        Assert.AreEqual(0, clone.Id);
        Assert.IsNull(clone.ArchetypeId);
        Assert.IsNull(clone.Archetype);
        Assert.IsNull(clone.MonsterId);
        Assert.IsNull(clone.Monster);
        Assert.AreEqual(0, clone.ElapsedTime);

        clone.InitializeSkill(4);
        clone.Reset();

        Assert.AreEqual(0, clone.ElapsedTime);
        Assert.AreEqual(8, original.ElapsedTime);
        Assert.IsFalse(original.IsOnCooldown);
    }
}