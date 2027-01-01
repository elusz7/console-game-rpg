using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Rules;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameTests.Unit.ConsoleGameEntities.Models.Rules;

[TestClass]
public class SkillDefinitionRulesTests
{
    #region Factory and Identity

    [TestMethod]
    [DataRow(SkillType.MartialSkill, typeof(MartialSkill), SkillCategory.Basic)]
    [DataRow(SkillType.MagicSkill, typeof(MagicSkill), SkillCategory.Basic)]
    [DataRow(SkillType.SupportSkill, typeof(SupportSkill), SkillCategory.Support)]
    [DataRow(SkillType.UltimateSkill, typeof(UltimateSkill), SkillCategory.Ultimate)]
    [DataRow(SkillType.BossSkill, typeof(BossSkill), SkillCategory.Ultimate)]
    public void Create_ReturnsCorrectConcreteTypeAndClassification(SkillType type, Type concreteType, SkillCategory category)
    {
        var skill = SkillDefinitionRules.Create(type);

        Assert.AreEqual(concreteType, skill.GetType());
        Assert.AreEqual(type, SkillDefinitionRules.GetSkillType(skill));
        Assert.AreEqual(type.ToString(), skill.SkillType);
        Assert.AreEqual(type.ToString(), SkillDefinitionRules.GetDiscriminator(skill));
        Assert.AreEqual(category, skill.SkillCategory);
        Assert.AreEqual(category, SkillDefinitionRules.GetCategory(type));
        Assert.IsFalse(skill.IsCore);
        Assert.AreEqual(0, skill.Id);
        Assert.IsFalse(SkillDefinitionRules.HasOwner(skill));
        Assert.IsNull(SkillDefinitionRules.GetIdentityError(skill));
        Assert.IsNotNull(SkillDefinitionRules.GetDefinitionError(skill), "A factory draft is not a complete definition.");
    }

    [TestMethod]
    [DataRow(SkillType.MartialSkill, DamageType.Martial, 0)]
    [DataRow(SkillType.MagicSkill, DamageType.Magical, 0)]
    [DataRow(SkillType.UltimateSkill, DamageType.Hybrid, 1)]
    [DataRow(SkillType.BossSkill, DamageType.Hybrid, 1)]
    public void Create_DamageSkill_UsesSafeDefaults(SkillType type, DamageType damageType, int cooldown)
    {
        var skill = (DamageSkill)SkillDefinitionRules.Create(type);

        Assert.AreEqual(TargetType.SingleEnemy, skill.TargetType);
        Assert.AreEqual(damageType, skill.DamageType);
        Assert.AreEqual(cooldown, skill.Cooldown);
        if (type == SkillType.BossSkill)
            Assert.AreEqual(ThreatLevel.Boss, skill.MinimumThreatLevel);
        else
            Assert.IsNull(skill.MinimumThreatLevel);
    }

    [TestMethod]
    public void Create_SupportSkill_DefaultsToInstantSelfHealing()
    {
        var skill = (SupportSkill)SkillDefinitionRules.Create(SkillType.SupportSkill);

        Assert.AreEqual(TargetType.Self, skill.TargetType);
        Assert.AreEqual(StatType.Health, skill.StatAffected);
        Assert.AreEqual(SupportEffectType.Boost, skill.SupportEffect);
        Assert.AreEqual(0, skill.Duration);
        Assert.IsNull(skill.MinimumThreatLevel);
    }

    [TestMethod]
    public void Create_MultipleDrafts_ReturnsIndependentInstances()
    {
        var first = SkillDefinitionRules.Create(SkillType.MartialSkill);
        var second = SkillDefinitionRules.Create(SkillType.MartialSkill);

        first.Name = "Changed";
        first.Power = 42;
        first.IsCore = true;

        Assert.AreNotSame(first, second);
        Assert.AreNotEqual(first.Name, second.Name);
        Assert.AreNotEqual(first.Power, second.Power);
        Assert.IsFalse(second.IsCore);
    }

    [TestMethod]
    public void Create_UnsupportedType_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => SkillDefinitionRules.Create((SkillType)99));
    }

    [TestMethod]
    public void GetSkillType_DerivedConcreteSkill_RecognizesBaseClassification()
    {
        var skill = new DerivedMartialSkill { SkillType = nameof(MartialSkill), SkillCategory = SkillCategory.Basic };

        Assert.AreEqual(SkillType.MartialSkill, SkillDefinitionRules.GetSkillType(skill));
        Assert.AreEqual(nameof(MartialSkill), SkillDefinitionRules.GetDiscriminator(skill));
        Assert.IsNull(SkillDefinitionRules.GetIdentityError(skill));
    }

    [TestMethod]
    public void GetSkillType_UnsupportedConcreteSkill_ThrowsInvalidOperationException()
    {
        Assert.ThrowsException<InvalidOperationException>(() => SkillDefinitionRules.GetSkillType(new UnsupportedSkill()));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    public void GetIdentityError_UnsetDiscriminator_AllowedOnlyWhenExplicitlyRequested(string? discriminator)
    {
        var skill = ValidSkill();
        skill.SkillType = discriminator!;

        Assert.AreEqual("The skill discriminator does not match its concrete class.", SkillDefinitionRules.GetIdentityError(skill));
        Assert.IsNull(SkillDefinitionRules.GetIdentityError(skill, allowUnsetDiscriminator: true));

        Assert.ThrowsException<InvalidOperationException>(() => SkillDefinitionRules.ValidateForPersistence(skill));
        SkillDefinitionRules.ValidateForPersistence(skill, allowUnsetDiscriminator: true);

        Assert.AreEqual(discriminator, skill.SkillType, "Validation must not populate the discriminator.");
    }

    [TestMethod]
    [DataRow("MagicSkill")]
    [DataRow("martialskill")]
    [DataRow(" ")]
    public void GetIdentityError_IncorrectDiscriminator_RejectedEvenOnCreation(string discriminator)
    {
        var skill = ValidSkill();
        skill.SkillType = discriminator;

        Assert.AreEqual("The skill discriminator does not match its concrete class.",
            SkillDefinitionRules.GetIdentityError(skill, allowUnsetDiscriminator: true));
        Assert.ThrowsException<InvalidOperationException>(() => SkillDefinitionRules.ValidateForPersistence(skill, allowUnsetDiscriminator: true));
    }

    [TestMethod]
    [DataRow(SkillCategory.Support)]
    [DataRow(SkillCategory.Ultimate)]
    [DataRow((SkillCategory)99)]
    public void GetIdentityError_IncorrectCategory_IsRejected(SkillCategory category)
    {
        var skill = ValidSkill();
        skill.SkillCategory = category;

        Assert.AreEqual("The skill category does not match its concrete class.", SkillDefinitionRules.GetIdentityError(skill));
        Assert.ThrowsException<InvalidOperationException>(() => SkillDefinitionRules.ValidateForPersistence(skill, allowUnsetDiscriminator: true));
        Assert.AreEqual(category, skill.SkillCategory);
    }

    #endregion

    #region Available Configuration

    [TestMethod]
    [DataRow(SkillType.MartialSkill)]
    [DataRow(SkillType.MagicSkill)]
    [DataRow(SkillType.UltimateSkill)]
    public void GetAllowedTargets_StandardDamageSkills_AllowSingleAndAllEnemies(SkillType type)
    {
        CollectionAssert.AreEqual(new[] { TargetType.SingleEnemy, TargetType.AllEnemies }, SkillDefinitionRules.GetAllowedTargets(type));
    }

    [TestMethod]
    public void GetAllowedTargets_BossAndSupportSkills_ExposeCorrectChoices()
    {
        CollectionAssert.AreEqual(new[] { TargetType.SingleEnemy }, SkillDefinitionRules.GetAllowedTargets(SkillType.BossSkill));
        CollectionAssert.AreEqual(Enum.GetValues<TargetType>(), SkillDefinitionRules.GetAllowedTargets(SkillType.SupportSkill));
    }

    [TestMethod]
    public void GetAllowedDamageTypes_ReturnsCorrectChoicesForEverySkillType()
    {
        CollectionAssert.AreEqual(new[] { DamageType.Martial, DamageType.Hybrid }, SkillDefinitionRules.GetAllowedDamageTypes(SkillType.MartialSkill));
        CollectionAssert.AreEqual(new[] { DamageType.Magical }, SkillDefinitionRules.GetAllowedDamageTypes(SkillType.MagicSkill));
        CollectionAssert.AreEqual(Enum.GetValues<DamageType>(), SkillDefinitionRules.GetAllowedDamageTypes(SkillType.UltimateSkill));
        CollectionAssert.AreEqual(Enum.GetValues<DamageType>(), SkillDefinitionRules.GetAllowedDamageTypes(SkillType.BossSkill));
        Assert.AreEqual(0, SkillDefinitionRules.GetAllowedDamageTypes(SkillType.SupportSkill).Length);
    }

    [TestMethod]
    [DataRow(TargetType.Self, SupportEffectType.Boost)]
    [DataRow(TargetType.SingleAlly, SupportEffectType.Boost)]
    [DataRow(TargetType.AllAllies, SupportEffectType.Boost)]
    [DataRow(TargetType.SingleEnemy, SupportEffectType.Reduce)]
    [DataRow(TargetType.AllEnemies, SupportEffectType.Reduce)]
    public void GetSupportEffect_UsesTargetDirection(TargetType target, SupportEffectType expected)
    {
        Assert.AreEqual(expected, SkillDefinitionRules.GetSupportEffect(target));

        var expectedStats = expected == SupportEffectType.Boost
            ? Enum.GetValues<StatType>()
            : new[] { StatType.Attack, StatType.Magic, StatType.Defense, StatType.Resistance, StatType.Speed };

        CollectionAssert.AreEqual(expectedStats, SkillDefinitionRules.GetAllowedSupportStats(target));
    }

    [TestMethod]
    [DataRow(SkillType.MartialSkill, null, 0)]
    [DataRow(SkillType.MagicSkill, null, 0)]
    [DataRow(SkillType.UltimateSkill, null, 1)]
    [DataRow(SkillType.BossSkill, null, 1)]
    [DataRow(SkillType.SupportSkill, StatType.Health, 0)]
    [DataRow(SkillType.SupportSkill, StatType.Attack, 2)]
    [DataRow(SkillType.SupportSkill, StatType.Magic, 2)]
    [DataRow(SkillType.SupportSkill, StatType.Defense, 2)]
    [DataRow(SkillType.SupportSkill, StatType.Resistance, 2)]
    [DataRow(SkillType.SupportSkill, StatType.Speed, 2)]
    [DataRow(SkillType.SupportSkill, null, 2)]
    public void GetMinimumCooldown_ReturnsTypeSpecificMinimum(SkillType type, StatType? stat, int expected)
    {
        Assert.AreEqual(expected, SkillDefinitionRules.GetMinimumCooldown(type, stat));
    }

    [TestMethod]
    public void AvailableConfiguration_InvalidEnums_ThrowArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => SkillDefinitionRules.GetCategory((SkillType)99));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => SkillDefinitionRules.GetAllowedTargets((SkillType)99));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => SkillDefinitionRules.GetAllowedDamageTypes((SkillType)99));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => SkillDefinitionRules.GetMinimumCooldown((SkillType)99, null));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => SkillDefinitionRules.GetSupportEffect((TargetType)99));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => SkillDefinitionRules.GetAllowedSupportStats((TargetType)99));
    }

    #endregion

    #region Threat Restrictions

    [TestMethod]
    [DataRow(SkillType.MartialSkill, TargetType.SingleEnemy, null)]
    [DataRow(SkillType.MagicSkill, TargetType.AllEnemies, null)]
    [DataRow(SkillType.UltimateSkill, TargetType.SingleEnemy, null)]
    [DataRow(SkillType.SupportSkill, TargetType.Self, null)]
    [DataRow(SkillType.SupportSkill, TargetType.SingleAlly, ThreatLevel.Low)]
    [DataRow(SkillType.SupportSkill, TargetType.AllAllies, ThreatLevel.High)]
    [DataRow(SkillType.BossSkill, TargetType.SingleEnemy, ThreatLevel.Boss)]
    public void GetRequiredMonsterThreat_ReturnsTargetAndTypeMinimum(SkillType type, TargetType target, ThreatLevel? expected)
    {
        Assert.AreEqual(expected, SkillDefinitionRules.GetRequiredMonsterThreat(type, target));
    }

    [TestMethod]
    [DataRow(SkillType.MartialSkill, TargetType.Self)]
    [DataRow(SkillType.BossSkill, TargetType.AllEnemies)]
    [DataRow(SkillType.SupportSkill, (TargetType)99)]
    public void GetRequiredMonsterThreat_IncompatibleTarget_Throws(SkillType type, TargetType target)
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => SkillDefinitionRules.GetRequiredMonsterThreat(type, target));
        Assert.ThrowsException<ArgumentOutOfRangeException>(() => SkillDefinitionRules.GetAllowedThreatRestrictions(type, target));
    }

    [TestMethod]
    public void GetAllowedThreatRestrictions_ReturnsCorrectOrderedOptions()
    {
        ThreatLevel?[] unrestricted = [null, ThreatLevel.Low, ThreatLevel.Medium, ThreatLevel.High, ThreatLevel.Elite, ThreatLevel.Boss];
        ThreatLevel?[] ally = [ThreatLevel.Low, ThreatLevel.Medium, ThreatLevel.High, ThreatLevel.Elite, ThreatLevel.Boss];
        ThreatLevel?[] allAllies = [ThreatLevel.High, ThreatLevel.Elite, ThreatLevel.Boss];
        ThreatLevel?[] ultimate = [null, ThreatLevel.Elite, ThreatLevel.Boss];

        CollectionAssert.AreEqual(unrestricted, SkillDefinitionRules.GetAllowedThreatRestrictions(SkillType.MartialSkill, TargetType.SingleEnemy));
        CollectionAssert.AreEqual(unrestricted, SkillDefinitionRules.GetAllowedThreatRestrictions(SkillType.MagicSkill, TargetType.SingleEnemy));
        CollectionAssert.AreEqual(unrestricted, SkillDefinitionRules.GetAllowedThreatRestrictions(SkillType.SupportSkill, TargetType.Self));
        CollectionAssert.AreEqual(unrestricted, SkillDefinitionRules.GetAllowedThreatRestrictions(SkillType.SupportSkill, TargetType.SingleEnemy));
        CollectionAssert.AreEqual(ally, SkillDefinitionRules.GetAllowedThreatRestrictions(SkillType.SupportSkill, TargetType.SingleAlly));
        CollectionAssert.AreEqual(allAllies, SkillDefinitionRules.GetAllowedThreatRestrictions(SkillType.SupportSkill, TargetType.AllAllies));
        CollectionAssert.AreEqual(ultimate, SkillDefinitionRules.GetAllowedThreatRestrictions(SkillType.UltimateSkill, TargetType.SingleEnemy));
        CollectionAssert.AreEqual(new ThreatLevel?[] { ThreatLevel.Boss }, SkillDefinitionRules.GetAllowedThreatRestrictions(SkillType.BossSkill, TargetType.SingleEnemy));
    }

    [TestMethod]
    [DataRow(SkillType.MartialSkill)]
    [DataRow(SkillType.MagicSkill)]
    [DataRow(SkillType.SupportSkill)]
    [DataRow(SkillType.UltimateSkill)]
    public void GetAllowedThreatRestrictions_AllEnemies_OnlyAllowsNoRestriction(SkillType type)
    {
        CollectionAssert.AreEqual(new ThreatLevel?[] { null }, SkillDefinitionRules.GetAllowedThreatRestrictions(type, TargetType.AllEnemies));
    }

    [TestMethod]
    [DataRow(SkillType.MartialSkill, TargetType.SingleEnemy, null, null)]
    [DataRow(SkillType.MartialSkill, TargetType.SingleEnemy, ThreatLevel.Medium, ThreatLevel.Medium)]
    [DataRow(SkillType.MagicSkill, TargetType.AllEnemies, ThreatLevel.High, null)]
    [DataRow(SkillType.SupportSkill, TargetType.SingleAlly, null, ThreatLevel.Low)]
    [DataRow(SkillType.SupportSkill, TargetType.AllAllies, null, ThreatLevel.High)]
    [DataRow(SkillType.SupportSkill, TargetType.AllAllies, ThreatLevel.Low, ThreatLevel.High)]
    [DataRow(SkillType.SupportSkill, TargetType.AllAllies, ThreatLevel.Boss, ThreatLevel.Boss)]
    [DataRow(SkillType.UltimateSkill, TargetType.SingleEnemy, null, null)]
    [DataRow(SkillType.UltimateSkill, TargetType.SingleEnemy, ThreatLevel.Low, ThreatLevel.Elite)]
    [DataRow(SkillType.UltimateSkill, TargetType.SingleEnemy, ThreatLevel.High, ThreatLevel.Elite)]
    [DataRow(SkillType.UltimateSkill, TargetType.SingleEnemy, ThreatLevel.Boss, ThreatLevel.Boss)]
    [DataRow(SkillType.BossSkill, TargetType.SingleEnemy, null, ThreatLevel.Boss)]
    [DataRow(SkillType.BossSkill, TargetType.SingleEnemy, ThreatLevel.Elite, ThreatLevel.Boss)]
    public void NormalizeThreat_PreservesOrRepairsRestriction(SkillType type, TargetType target, ThreatLevel? original, ThreatLevel? expected)
    {
        Assert.AreEqual(expected, SkillDefinitionRules.NormalizeThreat(type, target, original));
    }

    [TestMethod]
    public void NormalizeThreat_UndefinedThreat_ThrowsArgumentOutOfRangeException()
    {
        Assert.ThrowsException<ArgumentOutOfRangeException>(() =>
            SkillDefinitionRules.NormalizeThreat(SkillType.MartialSkill, TargetType.SingleEnemy, (ThreatLevel)99));
    }

    #endregion

    #region Scalar Definition Validation

    [TestMethod]
    [DataRow(SkillType.MartialSkill)]
    [DataRow(SkillType.MagicSkill)]
    [DataRow(SkillType.SupportSkill)]
    [DataRow(SkillType.UltimateSkill)]
    [DataRow(SkillType.BossSkill)]
    public void ValidateForPersistence_ValidUnassignedDefinition_AcceptsEverySkillType(SkillType type)
    {
        AssertValid(ValidSkill(type));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" \t ")]
    public void GetDefinitionError_BlankNameOrDescription_IsRejected(string? text)
    {
        var missingName = ValidSkill();
        missingName.Name = text!;
        AssertInvalidDefinition(missingName, "Skill name and description cannot be empty.");

        var missingDescription = ValidSkill();
        missingDescription.Description = text!;
        AssertInvalidDefinition(missingDescription, "Skill name and description cannot be empty.");
    }

    [TestMethod]
    [DataRow("RequiredLevel", 0, "Required level must be at least 1.")]
    [DataRow("RequiredLevel", -1, "Required level must be at least 1.")]
    [DataRow("Power", 0, "Skill power must be positive.")]
    [DataRow("Power", -1, "Skill power must be positive.")]
    [DataRow("Cost", -1, "Resource cost cannot be negative.")]
    [DataRow("Cooldown", -1, "Cooldown is below the minimum allowed for this skill type.")]
    public void GetDefinitionError_InvalidNumericValues_AreRejected(string field, int value, string error)
    {
        var skill = ValidSkill();
        switch (field)
        {
            case "RequiredLevel": skill.RequiredLevel = value; break;
            case "Power": skill.Power = value; break;
            case "Cost": skill.Cost = value; break;
            case "Cooldown": skill.Cooldown = value; break;
            default: throw new AssertFailedException($"Unexpected field {field}.");
        }

        AssertInvalidDefinition(skill, error);
    }

    [TestMethod]
    public void ValidateForPersistence_NumericBoundaries_AcceptsMinimumAndLargeValues()
    {
        var skill = ValidSkill();
        skill.RequiredLevel = 1;
        skill.Power = 1;
        skill.Cost = 0;
        skill.Cooldown = 0;
        AssertValid(skill);

        // Administrative rules do not impose arbitrary game-balance caps.
        skill.RequiredLevel = int.MaxValue;
        skill.Power = int.MaxValue;
        skill.Cost = int.MaxValue;
        skill.Cooldown = int.MaxValue;
        AssertValid(skill);
    }

    [TestMethod]
    [DataRow(SkillType.MartialSkill, TargetType.Self)]
    [DataRow(SkillType.MagicSkill, TargetType.SingleAlly)]
    [DataRow(SkillType.UltimateSkill, TargetType.AllAllies)]
    [DataRow(SkillType.BossSkill, TargetType.AllEnemies)]
    [DataRow(SkillType.SupportSkill, (TargetType)99)]
    public void GetDefinitionError_IncompatibleTarget_IsRejected(SkillType type, TargetType target)
    {
        var skill = ValidSkill(type);
        skill.TargetType = target;

        AssertInvalidDefinition(skill, "Invalid target for this skill type.");
    }

    [TestMethod]
    public void GetDefinitionError_UndefinedMinimumThreat_IsRejected()
    {
        var skill = ValidSkill();
        skill.MinimumThreatLevel = (ThreatLevel)99;

        AssertInvalidDefinition(skill, "Invalid minimum threat level.");
    }

    [TestMethod]
    [DataRow(SkillType.MartialSkill, TargetType.AllEnemies, ThreatLevel.Low)]
    [DataRow(SkillType.SupportSkill, TargetType.SingleAlly, null)]
    [DataRow(SkillType.SupportSkill, TargetType.AllAllies, ThreatLevel.Medium)]
    [DataRow(SkillType.UltimateSkill, TargetType.SingleEnemy, ThreatLevel.High)]
    [DataRow(SkillType.BossSkill, TargetType.SingleEnemy, null)]
    [DataRow(SkillType.BossSkill, TargetType.SingleEnemy, ThreatLevel.Elite)]
    public void GetDefinitionError_IncompatibleThreatRestriction_IsRejectedWithoutRepair(SkillType type, TargetType target, ThreatLevel? threat)
    {
        var skill = ValidSkill(type);
        skill.TargetType = target;
        skill.MinimumThreatLevel = threat;

        AssertInvalidDefinition(skill, "The minimum threat restriction is incompatible with the skill target or type.");
        Assert.AreEqual(target, skill.TargetType);
        Assert.AreEqual(threat, skill.MinimumThreatLevel);
    }

    [TestMethod]
    [DataRow(SkillType.UltimateSkill)]
    [DataRow(SkillType.BossSkill)]
    public void GetDefinitionError_ChargeUpSkillWithZeroCooldown_IsRejected(SkillType type)
    {
        var skill = ValidSkill(type);
        skill.Cooldown = 0;

        AssertInvalidDefinition(skill, "Cooldown is below the minimum allowed for this skill type.");
    }

    [TestMethod]
    [DataRow(SkillType.MartialSkill, DamageType.Martial)]
    [DataRow(SkillType.MartialSkill, DamageType.Hybrid)]
    [DataRow(SkillType.MagicSkill, DamageType.Magical)]
    [DataRow(SkillType.UltimateSkill, DamageType.Martial)]
    [DataRow(SkillType.UltimateSkill, DamageType.Magical)]
    [DataRow(SkillType.UltimateSkill, DamageType.Hybrid)]
    [DataRow(SkillType.BossSkill, DamageType.Martial)]
    [DataRow(SkillType.BossSkill, DamageType.Magical)]
    [DataRow(SkillType.BossSkill, DamageType.Hybrid)]
    public void ValidateForPersistence_CompatibleDamageType_IsAccepted(SkillType type, DamageType damage)
    {
        var skill = (DamageSkill)ValidSkill(type);
        skill.DamageType = damage;

        AssertValid(skill);
    }

    [TestMethod]
    [DataRow(SkillType.MartialSkill, DamageType.Magical)]
    [DataRow(SkillType.MagicSkill, DamageType.Martial)]
    [DataRow(SkillType.MagicSkill, DamageType.Hybrid)]
    public void GetDefinitionError_IncompatibleDamageType_IsRejected(SkillType type, DamageType damage)
    {
        var skill = (DamageSkill)ValidSkill(type);
        skill.DamageType = damage;

        AssertInvalidDefinition(skill, "The damage type must match the skill class.");
    }

    [TestMethod]
    public void GetDefinitionError_UnknownDamageType_IsRejected()
    {
        var skill = (DamageSkill)ValidSkill();
        skill.DamageType = (DamageType)99;

        AssertInvalidDefinition(skill, "Invalid damage type.");
    }

    #endregion

    #region Support Definitions

    [TestMethod]
    [DataRow(TargetType.Self, null)]
    [DataRow(TargetType.SingleAlly, ThreatLevel.Low)]
    [DataRow(TargetType.AllAllies, ThreatLevel.High)]
    public void ValidateForPersistence_InstantFriendlyHealing_IsAccepted(TargetType target, ThreatLevel? threat)
    {
        var skill = (SupportSkill)ValidSkill(SkillType.SupportSkill);
        skill.TargetType = target;
        skill.MinimumThreatLevel = threat;
        skill.Cooldown = 0;
        skill.Power = 150;
        AssertValid(skill);
    }

    [TestMethod]
    [DataRow(TargetType.SingleEnemy)]
    [DataRow(TargetType.AllEnemies)]
    public void GetDefinitionError_HealthReduction_IsRejected(TargetType target)
    {
        var skill = (SupportSkill)ValidSkill(SkillType.SupportSkill);
        skill.TargetType = target;
        skill.SupportEffect = SupportEffectType.Reduce;

        AssertInvalidDefinition(skill, "Healing must restore health to a friendly target and have zero duration.");
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(1)]
    public void GetDefinitionError_HealingWithNonzeroDuration_IsRejected(int duration)
    {
        var skill = (SupportSkill)ValidSkill(SkillType.SupportSkill);
        skill.Duration = duration;

        AssertInvalidDefinition(skill, "Healing must restore health to a friendly target and have zero duration.");
    }

    [TestMethod]
    [DataRow(TargetType.Self, SupportEffectType.Reduce)]
    [DataRow(TargetType.SingleEnemy, SupportEffectType.Boost)]
    [DataRow(TargetType.AllEnemies, SupportEffectType.Boost)]
    [DataRow(TargetType.Self, (SupportEffectType)99)]
    public void GetDefinitionError_SupportEffectDoesNotMatchTarget_IsRejected(TargetType target, SupportEffectType effect)
    {
        var skill = TimedSupport();
        skill.TargetType = target;
        skill.SupportEffect = effect;

        AssertInvalidDefinition(skill, "The support effect does not match its target.");
    }

    [TestMethod]
    public void GetDefinitionError_UnknownSupportStat_IsRejected()
    {
        var skill = TimedSupport();
        skill.StatAffected = (StatType)99;

        AssertInvalidDefinition(skill, "Invalid support stat.");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void GetDefinitionError_TimedSupportCooldownBelowTwo_IsRejected(int cooldown)
    {
        var skill = TimedSupport();
        skill.Cooldown = cooldown;

        AssertInvalidDefinition(skill, "Cooldown is below the minimum allowed for this skill type.");
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(0)]
    [DataRow(3)]
    [DataRow(4)]
    public void GetDefinitionError_TimedSupportDurationOutsideCooldown_IsRejected(int duration)
    {
        var skill = TimedSupport();
        skill.Cooldown = 3;
        skill.Duration = duration;

        AssertInvalidDefinition(skill, "Timed support requires a positive duration shorter than cooldown.");
    }

    [TestMethod]
    [DataRow(StatType.Attack)]
    [DataRow(StatType.Magic)]
    [DataRow(StatType.Defense)]
    [DataRow(StatType.Resistance)]
    [DataRow(StatType.Speed)]
    public void ValidateForPersistence_AllTimedStats_AllowFriendlyBoostAndEnemyReduction(StatType stat)
    {
        var skill = TimedSupport();
        skill.StatAffected = stat;
        skill.Cooldown = 2;
        skill.Duration = 1;
        AssertValid(skill);

        skill.TargetType = TargetType.SingleEnemy;
        skill.SupportEffect = SupportEffectType.Reduce;
        AssertValid(skill);
    }

    [TestMethod]
    [DataRow(TargetType.SingleAlly, ThreatLevel.Low, SupportEffectType.Boost)]
    [DataRow(TargetType.AllAllies, ThreatLevel.High, SupportEffectType.Boost)]
    [DataRow(TargetType.AllEnemies, null, SupportEffectType.Reduce)]
    public void ValidateForPersistence_TimedSupport_ValidGroupAndAllyTargetsAreAccepted(TargetType target, ThreatLevel? threat, SupportEffectType effect)
    {
        var skill = TimedSupport();
        skill.TargetType = target;
        skill.MinimumThreatLevel = threat;
        skill.SupportEffect = effect;

        AssertValid(skill);
    }

    #endregion

    #region Ownership Structure

    [TestMethod]
    public void Ownership_UnassignedSkill_HasNoOwner()
    {
        var skill = ValidSkill();
        Assert.IsFalse(SkillDefinitionRules.HasOwner(skill));
        Assert.IsNull(SkillDefinitionRules.GetOwnershipError(skill));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Ownership_ForeignKeyOnly_IsValidWithoutLoadedNavigation(bool archetypeOwner)
    {
        var skill = ValidSkill();
        if (archetypeOwner)
            skill.ArchetypeId = 10;
        else
            skill.MonsterId = 10;

        Assert.IsTrue(SkillDefinitionRules.HasOwner(skill));
        Assert.IsNull(SkillDefinitionRules.GetOwnershipError(skill));
        AssertValid(skill); // Existence and compatibility require the persisted DAO lookup.
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Ownership_NavigationOnlyOrMatchingForeignKey_IsValid(bool archetypeOwner)
    {
        var skill = ValidSkill();
        if (archetypeOwner)
            skill.Archetype = ArchetypeOwner();
        else
            skill.Monster = MonsterOwner();

        Assert.IsTrue(SkillDefinitionRules.HasOwner(skill));
        AssertValid(skill);

        if (archetypeOwner)
            skill.ArchetypeId = skill.Archetype!.Id;
        else
            skill.MonsterId = skill.Monster!.Id;

        AssertValid(skill);
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void Ownership_BothOwnerKinds_AreRejectedUsingAnyFkOrNavigationCombination(bool archetypeFk, bool monsterFk)
    {
        var skill = ValidSkill();
        if (archetypeFk)
            skill.ArchetypeId = 10;
        else
            skill.Archetype = ArchetypeOwner();

        if (monsterFk)
            skill.MonsterId = 20;
        else
            skill.Monster = MonsterOwner();

        Assert.IsTrue(SkillDefinitionRules.HasOwner(skill));
        AssertInvalidOwnership(skill, "A skill cannot belong to both an archetype and a monster.");
    }

    [TestMethod]
    [DataRow(true, 0)]
    [DataRow(true, -1)]
    [DataRow(false, 0)]
    [DataRow(false, -1)]
    public void Ownership_NonPositiveForeignKey_IsRejected(bool archetypeOwner, int id)
    {
        var skill = ValidSkill();
        if (archetypeOwner)
            skill.ArchetypeId = id;
        else
            skill.MonsterId = id;

        Assert.IsTrue(SkillDefinitionRules.HasOwner(skill));
        AssertInvalidOwnership(skill, "Assigned skill owner IDs must be positive.");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void Ownership_UnpersistedNavigation_IsRejected(int id)
    {
        var archetypeSkill = ValidSkill();
        archetypeSkill.Archetype = ArchetypeOwner(id: id);
        AssertInvalidOwnership(archetypeSkill, "The skill's archetype reference does not match a persisted owner.");

        var monsterSkill = ValidSkill();
        monsterSkill.Monster = MonsterOwner(id: id);
        AssertInvalidOwnership(monsterSkill, "The skill's monster reference does not match a persisted owner.");
    }

    [TestMethod]
    public void Ownership_MismatchingForeignKeyAndNavigation_IsRejected()
    {
        var archetypeSkill = ValidSkill();
        archetypeSkill.ArchetypeId = 12;
        archetypeSkill.Archetype = ArchetypeOwner(id: 10);
        AssertInvalidOwnership(archetypeSkill, "The skill's archetype reference does not match a persisted owner.");

        var monsterSkill = ValidSkill();
        monsterSkill.MonsterId = 22;
        monsterSkill.Monster = MonsterOwner(id: 20);
        AssertInvalidOwnership(monsterSkill, "The skill's monster reference does not match a persisted owner.");
    }

    #endregion

    #region Caster and Owner Compatibility

    [TestMethod]
    [DataRow(SkillType.MartialSkill, TargetType.SingleEnemy, null, true, true)]
    [DataRow(SkillType.MagicSkill, TargetType.AllEnemies, null, true, false)]
    [DataRow(SkillType.SupportSkill, TargetType.Self, null, true, true)]
    [DataRow(SkillType.SupportSkill, TargetType.SingleAlly, ThreatLevel.Low, false, true)]
    [DataRow(SkillType.SupportSkill, TargetType.AllAllies, ThreatLevel.High, false, true)]
    [DataRow(SkillType.UltimateSkill, TargetType.SingleEnemy, null, true, true)]
    [DataRow(SkillType.UltimateSkill, TargetType.SingleEnemy, ThreatLevel.Elite, false, true)]
    [DataRow(SkillType.BossSkill, TargetType.SingleEnemy, ThreatLevel.Boss, false, true)]
    [DataRow(SkillType.MartialSkill, TargetType.SingleEnemy, ThreatLevel.Low, false, true)]
    public void CasterEligibility_ReflectsTargetAndThreatRestrictions(SkillType type, TargetType target, ThreatLevel? threat, bool player, bool monster)
    {
        var skill = ValidSkill(type);
        skill.TargetType = target;
        skill.MinimumThreatLevel = threat;

        AssertValid(skill);
        Assert.AreEqual(player, SkillDefinitionRules.CanBePlayerSkill(skill));
        Assert.AreEqual(monster, SkillDefinitionRules.CanBeMonsterSkill(skill));
    }

    [TestMethod]
    public void GetOwnerError_NoOwner_IsAllowed_ButTwoOwnersAreRejected()
    {
        var skill = ValidSkill();

        Assert.IsNull(SkillDefinitionRules.GetOwnerError(skill, null, null));
        Assert.AreEqual("A skill cannot belong to both an archetype and a monster.",
            SkillDefinitionRules.GetOwnerError(skill, ArchetypeOwner(), MonsterOwner()));
    }

    [TestMethod]
    [DataRow(DamageType.Martial, ArchetypeType.Martial, true)]
    [DataRow(DamageType.Martial, ArchetypeType.Magical, false)]
    [DataRow(DamageType.Martial, ArchetypeType.Hybrid, true)]
    [DataRow(DamageType.Magical, ArchetypeType.Martial, false)]
    [DataRow(DamageType.Magical, ArchetypeType.Magical, true)]
    [DataRow(DamageType.Magical, ArchetypeType.Hybrid, true)]
    [DataRow(DamageType.Hybrid, ArchetypeType.Martial, true)]
    [DataRow(DamageType.Hybrid, ArchetypeType.Magical, true)]
    [DataRow(DamageType.Hybrid, ArchetypeType.Hybrid, true)]
    public void GetOwnerError_ArchetypeDamageCompatibility(DamageType damage, ArchetypeType type, bool compatible)
    {
        var skill = (DamageSkill)ValidSkill(SkillType.UltimateSkill);
        skill.DamageType = damage;
        var owner = ArchetypeOwner(type);
        AssertOwnerCompatibility(skill, owner, null, compatible ? null : "The damage type is incompatible with this archetype.");
    }

    [TestMethod]
    [DataRow(DamageType.Martial, DamageType.Martial, true)]
    [DataRow(DamageType.Martial, DamageType.Magical, false)]
    [DataRow(DamageType.Martial, DamageType.Hybrid, true)]
    [DataRow(DamageType.Magical, DamageType.Martial, false)]
    [DataRow(DamageType.Magical, DamageType.Magical, true)]
    [DataRow(DamageType.Magical, DamageType.Hybrid, true)]
    [DataRow(DamageType.Hybrid, DamageType.Martial, true)]
    [DataRow(DamageType.Hybrid, DamageType.Magical, true)]
    [DataRow(DamageType.Hybrid, DamageType.Hybrid, true)]
    public void GetOwnerError_MonsterDamageCompatibility(DamageType damage, DamageType ownerDamage, bool compatible)
    {
        var skill = (DamageSkill)ValidSkill(SkillType.UltimateSkill);
        skill.DamageType = damage;
        var owner = MonsterOwner(ThreatLevel.Elite, ownerDamage);

        AssertOwnerCompatibility(skill, null, owner, compatible ? null : "The damage type is incompatible with this monster.");
    }

    [TestMethod]
    [DataRow(SkillType.BossSkill, TargetType.SingleEnemy, ThreatLevel.Boss)]
    [DataRow(SkillType.MartialSkill, TargetType.SingleEnemy, ThreatLevel.Low)]
    [DataRow(SkillType.SupportSkill, TargetType.SingleAlly, ThreatLevel.Low)]
    [DataRow(SkillType.SupportSkill, TargetType.AllAllies, ThreatLevel.High)]
    public void GetOwnerError_MonsterOnlySkill_CannotBeAssignedToArchetype(SkillType type, TargetType target, ThreatLevel threat)
    {
        var skill = ValidSkill(type);
        skill.TargetType = target;
        skill.MinimumThreatLevel = threat;

        AssertValid(skill);
        AssertOwnerCompatibility(skill, ArchetypeOwner(), null, "This skill is restricted to monster casters.");
    }

    [TestMethod]
    public void GetOwnerError_AllEnemySkill_CannotBeAssignedToMonster()
    {
        var skill = ValidSkill();
        skill.TargetType = TargetType.AllEnemies;

        AssertOwnerCompatibility(skill, null, MonsterOwner(), "Monsters cannot use skills targeting all enemies.");
    }

    [TestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    [DataRow(ThreatLevel.Elite)]
    public void GetOwnerError_BossSkill_RequiresBossMonster(ThreatLevel threat)
    {
        AssertOwnerCompatibility(ValidSkill(SkillType.BossSkill), null, MonsterOwner(threat), "Boss skills require a boss monster.");
    }

    [TestMethod]
    public void GetOwnerError_BossSkill_AcceptsBossMonster()
    {
        AssertOwnerCompatibility(ValidSkill(SkillType.BossSkill), null, MonsterOwner(ThreatLevel.Boss), null);
    }

    [TestMethod]
    [DataRow(ThreatLevel.Low)]
    [DataRow(ThreatLevel.Medium)]
    [DataRow(ThreatLevel.High)]
    public void GetOwnerError_MonsterUltimate_RejectsOrdinaryMonsters(ThreatLevel threat)
    {
        AssertOwnerCompatibility(ValidSkill(SkillType.UltimateSkill), null, MonsterOwner(threat), "Monster ultimate skills require an elite or boss monster.");
    }

    [TestMethod]
    [DataRow(ThreatLevel.Elite)]
    [DataRow(ThreatLevel.Boss)]
    public void GetOwnerError_MonsterUltimate_AcceptsEliteAndBoss(ThreatLevel threat)
    {
        AssertOwnerCompatibility(ValidSkill(SkillType.UltimateSkill), null, MonsterOwner(threat), null);
    }

    [TestMethod]
    [DataRow(ThreatLevel.Low, false)]
    [DataRow(ThreatLevel.Medium, false)]
    [DataRow(ThreatLevel.High, true)]
    [DataRow(ThreatLevel.Elite, true)]
    [DataRow(ThreatLevel.Boss, true)]
    public void GetOwnerError_MinimumThreat_RequiresEqualOrHigherThreat(ThreatLevel threat, bool compatible)
    {
        var skill = ValidSkill();
        skill.MinimumThreatLevel = ThreatLevel.High;

        AssertOwnerCompatibility(skill, null, MonsterOwner(threat), compatible ? null : "The monster does not meet the skill's minimum threat level.");
    }

    [TestMethod]
    public void GetOwnerError_AllAllySkill_RejectsLowThreatEvenWithoutExplicitMinimum()
    {
        // Exercise the independent owner guard on an incomplete/legacy definition.
        var skill = (SupportSkill)ValidSkill(SkillType.SupportSkill);
        skill.TargetType = TargetType.AllAllies;
        skill.MinimumThreatLevel = null;

        AssertOwnerCompatibility(skill, null, MonsterOwner(ThreatLevel.Medium), "All-ally skills require at least High threat.");
    }

    [TestMethod]
    public void GetOwnerError_WrongMonsterSubtypeOrInvalidEnums_AreRejected()
    {
        var skill = ValidSkill();

        var wrongSubtype = MonsterOwner();
        wrongSubtype.ThreatLevel = ThreatLevel.Boss;
        AssertOwnerCompatibility(skill, null, wrongSubtype, "The monster has invalid classification.");

        var wrongThreat = MonsterOwner();
        wrongThreat.ThreatLevel = (ThreatLevel)99;
        AssertOwnerCompatibility(skill, null, wrongThreat, "The monster has invalid classification.");

        var wrongDamage = MonsterOwner();
        wrongDamage.DamageType = (DamageType)99;
        AssertOwnerCompatibility(skill, null, wrongDamage, "The monster has invalid classification.");

        AssertOwnerCompatibility(skill, ArchetypeOwner((ArchetypeType)99), null, "The archetype has an invalid type.");
    }

    [TestMethod]
    public void GetOwnerError_SupportSkills_DoNotRequireMatchingDamageType()
    {
        var skill = TimedSupport();

        AssertOwnerCompatibility(skill, ArchetypeOwner(ArchetypeType.Martial), null, null);
        AssertOwnerCompatibility(skill, ArchetypeOwner(ArchetypeType.Magical), null, null);
        AssertOwnerCompatibility(skill, null, MonsterOwner(damage: DamageType.Martial), null);
        AssertOwnerCompatibility(skill, null, MonsterOwner(damage: DamageType.Magical), null);
    }

    [TestMethod]
    public void GetOwnerError_HigherRequiredLevelAndCost_DoNotPreventDefinitionAssignment()
    {
        var skill = ValidSkill();
        skill.RequiredLevel = 50;
        skill.Cost = 100;

        var monster = MonsterOwner();
        monster.Level = 1;
        var archetype = ArchetypeOwner();

        AssertOwnerCompatibility(skill, null, monster, null);
        AssertOwnerCompatibility(skill, archetype, null, null);
    }

    [TestMethod]
    public void ValidateForPersistence_LoadedIncompatibleOwner_IsRejected()
    {
        var skill = ValidSkill();
        skill.Archetype = ArchetypeOwner(ArchetypeType.Magical);
        skill.ArchetypeId = skill.Archetype.Id;

        Assert.IsNull(SkillDefinitionRules.GetDefinitionError(skill));
        Assert.IsNull(SkillDefinitionRules.GetOwnershipError(skill));

        var exception = Assert.ThrowsException<InvalidOperationException>(() => SkillDefinitionRules.ValidateForPersistence(skill));
        Assert.AreEqual("The damage type is incompatible with this archetype.", exception.Message);
    }

    #endregion

    #region Administrative Protection

    [TestMethod]
    public void ValidateForPersistence_CoreDefinition_IsValidButAdministrativeChangesAreBlocked()
    {
        var skill = ValidSkill();
        skill.IsCore = true;
        skill.Archetype = ArchetypeOwner(isCore: true);
        skill.ArchetypeId = skill.Archetype.Id;

        // Scalar and relationship validity are distinct from authorization.
        AssertValid(skill);
        Assert.IsNull(SkillDefinitionRules.GetOwnerError(skill, skill.Archetype, null));
        Assert.AreEqual("Core game skills cannot be modified.", SkillDefinitionRules.GetAdministrativeOwnerError(skill, skill.Archetype, null));
        Assert.ThrowsException<InvalidOperationException>(() => SkillDefinitionRules.ValidateAdministrativeOwner(skill, skill.Archetype, null));
        Assert.IsTrue(skill.IsCore);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void GetAdministrativeOwnerError_CoreOwner_IsRejectedEvenWhenCompatible(bool archetypeOwner)
    {
        var skill = ValidSkill();
        var archetype = archetypeOwner ? ArchetypeOwner(isCore: true) : null;
        var monster = archetypeOwner ? null : MonsterOwner(isCore: true);

        Assert.IsNull(SkillDefinitionRules.GetOwnerError(skill, archetype, monster));
        Assert.AreEqual("Core definitions cannot receive skill assignment changes.",
            SkillDefinitionRules.GetAdministrativeOwnerError(skill, archetype, monster));
        Assert.ThrowsException<InvalidOperationException>(() => SkillDefinitionRules.ValidateAdministrativeOwner(skill, archetype, monster));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    public void GetAdministrativeOwnerError_NonPersistedOwner_IsRejected(int id)
    {
        var skill = ValidSkill();

        Assert.AreEqual("The selected owner must be a persisted definition.",
            SkillDefinitionRules.GetAdministrativeOwnerError(skill, ArchetypeOwner(id: id), null));
        Assert.AreEqual("The selected owner must be a persisted definition.",
            SkillDefinitionRules.GetAdministrativeOwnerError(skill, null, MonsterOwner(id: id)));
    }

    [TestMethod]
    public void ValidateAdministrativeOwner_CustomCompatibleOwnerOrNoOwner_IsAllowed()
    {
        var skill = ValidSkill();
        SkillDefinitionRules.ValidateAdministrativeOwner(skill, null, null);
        SkillDefinitionRules.ValidateAdministrativeOwner(skill, ArchetypeOwner(), null);
        SkillDefinitionRules.ValidateAdministrativeOwner(skill, null, MonsterOwner());

        Assert.IsFalse(SkillDefinitionRules.HasOwner(skill), "Compatibility checks must not assign a skill.");
    }

    [TestMethod]
    public void ValidateAdministrativeOwner_IncompatibleCustomOwner_IsRejected()
    {
        var skill = ValidSkill();
        var owner = ArchetypeOwner(ArchetypeType.Magical);

        var exception = Assert.ThrowsException<InvalidOperationException>(() => SkillDefinitionRules.ValidateAdministrativeOwner(skill, owner, null));
        Assert.AreEqual("The damage type is incompatible with this archetype.", exception.Message);
        Assert.IsFalse(SkillDefinitionRules.HasOwner(skill));
    }

    #endregion

    #region NonMutation and Null Arguments

    [TestMethod]
    public void ValidateForPersistence_DoesNotModifyRuntimeStateOrRelationships()
    {
        var skill = (BossSkill)ValidSkill(SkillType.BossSkill);
        var boss = MonsterOwner(ThreatLevel.Boss);
        skill.Id = 42;
        skill.Monster = boss;
        skill.MonsterId = boss.Id;
        skill.ElapsedTime = 8;
        skill.Phase = 2;
        boss.Skills.Add(skill);

        SkillDefinitionRules.ValidateForPersistence(skill);
        SkillDefinitionRules.ValidateOwner(skill, null, boss);
        SkillDefinitionRules.ValidateAdministrativeOwner(skill, null, boss);

        Assert.AreEqual(42, skill.Id);
        Assert.AreEqual(8, skill.ElapsedTime);
        Assert.AreEqual(2, skill.Phase);
        Assert.AreSame(boss, skill.Monster);
        Assert.AreEqual(boss.Id, skill.MonsterId);
        Assert.AreSame(skill, boss.Skills.Single());
        Assert.IsNull(skill.ArchetypeId);
        Assert.IsNull(skill.Archetype);
    }

    [TestMethod]
    public void AllSkillValidationEntryPoints_NullSkill_ThrowArgumentNullException()
    {
        Assert.ThrowsException<ArgumentNullException>(() => SkillDefinitionRules.GetSkillType(null!));
        Assert.ThrowsException<ArgumentNullException>(() => SkillDefinitionRules.GetDiscriminator(null!));
        Assert.ThrowsException<ArgumentNullException>(() => SkillDefinitionRules.GetIdentityError(null!));
        Assert.ThrowsException<ArgumentNullException>(() => SkillDefinitionRules.GetDefinitionError(null!));
        Assert.ThrowsException<ArgumentNullException>(() => SkillDefinitionRules.GetOwnershipError(null!));
        Assert.ThrowsException<ArgumentNullException>(() => SkillDefinitionRules.HasOwner(null!));
        Assert.ThrowsException<ArgumentNullException>(() => SkillDefinitionRules.ValidateForPersistence(null!));
        Assert.ThrowsException<ArgumentNullException>(() => SkillDefinitionRules.CanBePlayerSkill(null!));
        Assert.ThrowsException<ArgumentNullException>(() => SkillDefinitionRules.CanBeMonsterSkill(null!));
        Assert.ThrowsException<ArgumentNullException>(() => SkillDefinitionRules.GetOwnerError(null!, null, null));
        Assert.ThrowsException<ArgumentNullException>(() => SkillDefinitionRules.GetAdministrativeOwnerError(null!, null, null));
        Assert.ThrowsException<ArgumentNullException>(() => SkillDefinitionRules.ValidateOwner(null!, null, null));
        Assert.ThrowsException<ArgumentNullException>(() => SkillDefinitionRules.ValidateAdministrativeOwner(null!, null, null));
    }

    #endregion

    #region Helpers

    // Explicitly construct valid definitions rather than depending on the factory being tested.
    private static Skill ValidSkill(SkillType type = SkillType.MartialSkill)
    {
        Skill skill = type switch
        {
            SkillType.MartialSkill => new MartialSkill { DamageType = DamageType.Martial },
            SkillType.MagicSkill => new MagicSkill { DamageType = DamageType.Magical },
            SkillType.SupportSkill => new SupportSkill { StatAffected = StatType.Health, SupportEffect = SupportEffectType.Boost, Duration = 0 },
            SkillType.UltimateSkill => new UltimateSkill { DamageType = DamageType.Hybrid },
            SkillType.BossSkill => new BossSkill { DamageType = DamageType.Hybrid },
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        skill.SkillType = type.ToString();
        skill.SkillCategory = type switch
        {
            SkillType.SupportSkill => SkillCategory.Support,
            SkillType.UltimateSkill or SkillType.BossSkill => SkillCategory.Ultimate,
            _ => SkillCategory.Basic
        };
        skill.Name = "Test Skill";
        skill.Description = "A valid test definition.";
        skill.RequiredLevel = 1;
        skill.Power = 100;
        skill.Cost = 3;
        skill.Cooldown = 3;
        skill.TargetType = type == SkillType.SupportSkill ? TargetType.Self : TargetType.SingleEnemy;
        skill.MinimumThreatLevel = type == SkillType.BossSkill ? ThreatLevel.Boss : null;
        return skill;
    }

    private static SupportSkill TimedSupport()
    {
        var skill = (SupportSkill)ValidSkill(SkillType.SupportSkill);
        skill.StatAffected = StatType.Defense;
        skill.Duration = 1;
        return skill;
    }

    private static Archetype ArchetypeOwner(ArchetypeType type = ArchetypeType.Hybrid, int id = 10, bool isCore = false)
    {
        return new Archetype(20, 2)
        {
            Id = id, Name = "Test Archetype", ArchetypeType = type, IsCore = isCore
        };
    }

    private static Monster MonsterOwner(ThreatLevel threat = ThreatLevel.Low, DamageType damage = DamageType.Hybrid, int id = 20, bool isCore = false)
    {
        Monster monster = threat switch
        {
            ThreatLevel.Elite => new EliteMonster(),
            ThreatLevel.Boss => new BossMonster(),
            _ => new Monster()
        };
        monster.Id = id;
        monster.Name = "Test Monster";
        monster.Level = 1;
        monster.ThreatLevel = threat;
        monster.DamageType = damage;
        monster.IsCore = isCore;
        return monster;
    }

    private static void AssertValid(Skill skill)
    {
        Assert.IsNull(SkillDefinitionRules.GetIdentityError(skill));
        Assert.IsNull(SkillDefinitionRules.GetDefinitionError(skill));
        Assert.IsNull(SkillDefinitionRules.GetOwnershipError(skill));
        SkillDefinitionRules.ValidateForPersistence(skill);
    }

    private static void AssertInvalidDefinition(Skill skill, string expected)
    {
        Assert.AreEqual(expected, SkillDefinitionRules.GetDefinitionError(skill));
        var exception = Assert.ThrowsException<InvalidOperationException>(() => SkillDefinitionRules.ValidateForPersistence(skill));
        Assert.AreEqual(expected, exception.Message);
    }

    private static void AssertInvalidOwnership(Skill skill, string expected)
    {
        Assert.AreEqual(expected, SkillDefinitionRules.GetOwnershipError(skill));
        var exception = Assert.ThrowsException<InvalidOperationException>(() => SkillDefinitionRules.ValidateForPersistence(skill));
        Assert.AreEqual(expected, exception.Message);
    }

    private static void AssertOwnerCompatibility(Skill skill, Archetype? archetype, Monster? monster, string? expected)
    {
        Assert.AreEqual(expected, SkillDefinitionRules.GetOwnerError(skill, archetype, monster));
        if (expected == null)
            SkillDefinitionRules.ValidateOwner(skill, archetype, monster);
        else
            Assert.AreEqual(expected, Assert.ThrowsException<InvalidOperationException>(() => SkillDefinitionRules.ValidateOwner(skill, archetype, monster)).Message);
    }

    private sealed class DerivedMartialSkill : MartialSkill
    {
    }

    private sealed class UnsupportedSkill : Skill
    {
        public override SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null)
            => throw new NotSupportedException();

        public override Skill Clone() => new UnsupportedSkill();
    }

    #endregion
}