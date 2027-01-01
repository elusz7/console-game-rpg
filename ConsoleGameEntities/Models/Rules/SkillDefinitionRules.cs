using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Rules;

/// <summary>
/// Shared rules for administrative skill definitions, independent of UI,
/// persistence providers and runtime combat state.
/// </summary>
public static class SkillDefinitionRules
{
    #region Identity and Factory

    /// <summary>
    /// Creates a draft with the appropriate CLR type and its fixed classification.
    /// Callers must still supply the required definition values before persistence.
    /// </summary>
    public static Skill Create(SkillType type)
    {
        Skill skill = type switch
        {
            SkillType.MartialSkill => new MartialSkill(),
            SkillType.MagicSkill => new MagicSkill(),
            SkillType.SupportSkill => new SupportSkill(),
            SkillType.UltimateSkill => new UltimateSkill(),
            SkillType.BossSkill => new BossSkill(),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported skill type.")
        };

        skill.SkillType = GetDiscriminator(skill);
        skill.SkillCategory = GetCategory(type);
        skill.IsCore = false;

        // Establish safe type-specific defaults, but never manufacture a valid
        // name, power, required level or timed support duration.
        switch (skill)
        {
            case MartialSkill martial:
                martial.DamageType = DamageType.Martial;
                martial.TargetType = TargetType.SingleEnemy;
                break;
            case MagicSkill magic:
                magic.DamageType = DamageType.Magical;
                magic.TargetType = TargetType.SingleEnemy;
                break;
            case UltimateSkill ultimate:
                ultimate.DamageType = DamageType.Hybrid;
                ultimate.TargetType = TargetType.SingleEnemy;
                ultimate.Cooldown = 1;
                break;
            case BossSkill boss:
                boss.DamageType = DamageType.Hybrid;
                boss.TargetType = TargetType.SingleEnemy;
                boss.MinimumThreatLevel = ThreatLevel.Boss;
                boss.Cooldown = 1;
                break;
            case SupportSkill support:
                support.TargetType = TargetType.Self;
                support.StatAffected = StatType.Health;
                support.SupportEffect = SupportEffectType.Boost;
                support.Duration = 0;
                break;
        }

        return skill;
    }

    // Type patterns support EF Core proxies and avoid using GetType().Name.
    public static SkillType GetSkillType(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        return skill switch
        {
            BossSkill => SkillType.BossSkill,
            UltimateSkill => SkillType.UltimateSkill,
            SupportSkill => SkillType.SupportSkill,
            MartialSkill => SkillType.MartialSkill,
            MagicSkill => SkillType.MagicSkill,
            _ => throw new InvalidOperationException("Unsupported concrete skill definition type.")
        };
    }

    public static string GetDiscriminator(Skill skill) => GetSkillType(skill).ToString();

    public static SkillCategory GetCategory(SkillType type) => type switch
    {
        SkillType.MartialSkill or SkillType.MagicSkill => SkillCategory.Basic,
        SkillType.SupportSkill => SkillCategory.Support,
        SkillType.UltimateSkill or SkillType.BossSkill => SkillCategory.Ultimate,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported skill type.")
    };

    /// <summary>
    /// Missing discriminator is accepted only when explicitly allowing a new
    /// EF entity to receive its mapped discriminator on insertion.
    /// An incorrect populated discriminator is never accepted.
    /// </summary>
    public static string? GetIdentityError(Skill skill, bool allowUnsetDiscriminator = false)
    {
        ArgumentNullException.ThrowIfNull(skill);

        SkillType type = GetSkillType(skill);

        if (skill.SkillCategory != GetCategory(type))
            return "The skill category does not match its concrete class.";

        if (allowUnsetDiscriminator && string.IsNullOrEmpty(skill.SkillType))
            return null;

        if (!string.Equals(skill.SkillType, GetDiscriminator(skill), StringComparison.Ordinal))
            return "The skill discriminator does not match its concrete class.";

        return null;
    }

    #endregion

    #region Available Configuration

    public static TargetType[] GetAllowedTargets(SkillType type) => type switch
    {
        SkillType.BossSkill => [TargetType.SingleEnemy],
        SkillType.SupportSkill => Enum.GetValues<TargetType>(),
        SkillType.MartialSkill or SkillType.MagicSkill or SkillType.UltimateSkill =>
            [TargetType.SingleEnemy, TargetType.AllEnemies],
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported skill type.")
    };

    // A number of existing basic monster skills use MartialSkill with Hybrid
    // damage. Ultimate/Boss damage types are not tied to their concrete classes.
    public static DamageType[] GetAllowedDamageTypes(SkillType type) => type switch
    {
        SkillType.MartialSkill => [DamageType.Martial, DamageType.Hybrid],
        SkillType.MagicSkill => [DamageType.Magical],
        SkillType.UltimateSkill or SkillType.BossSkill => Enum.GetValues<DamageType>(),
        SkillType.SupportSkill => [],
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported skill type.")
    };

    public static SupportEffectType GetSupportEffect(TargetType target) => target switch
    {
        TargetType.Self or TargetType.SingleAlly or TargetType.AllAllies => SupportEffectType.Boost,
        TargetType.SingleEnemy or TargetType.AllEnemies => SupportEffectType.Reduce,
        _ => throw new ArgumentOutOfRangeException(nameof(target), target, "Unsupported target.")
    };

    public static StatType[] GetAllowedSupportStats(TargetType target)
    {
        var effect = GetSupportEffect(target);
        return Enum.GetValues<StatType>()
            .Where(stat => effect == SupportEffectType.Boost || stat != StatType.Health)
            .ToArray();
    }

    // These are administrative minimums: timed effects must expire before
    // reuse, and ultimate/boss skills must retain a positive charge-up time.
    public static int GetMinimumCooldown(SkillType type, StatType? stat) => type switch
    {
        SkillType.SupportSkill when stat != StatType.Health => 2,
        SkillType.UltimateSkill or SkillType.BossSkill => 1,
        SkillType.MartialSkill or SkillType.MagicSkill or SkillType.SupportSkill => 0,
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Unsupported skill type.")
    };

    public static ThreatLevel? GetRequiredMonsterThreat(SkillType type, TargetType target)
    {
        if (!GetAllowedTargets(type).Contains(target))
            throw new ArgumentOutOfRangeException(nameof(target), target, "Target is incompatible with this skill type.");

        return type == SkillType.BossSkill ? ThreatLevel.Boss :
            target == TargetType.AllAllies ? ThreatLevel.High :
            target == TargetType.SingleAlly ? ThreatLevel.Low : null;
    }

    /// <summary>
    /// Returns selectable restrictions. Null means no explicit monster threat
    /// restriction; the skill's type and targets can still restrict its casters.
    /// </summary>
    public static ThreatLevel?[] GetAllowedThreatRestrictions(SkillType type, TargetType target)
    {
        var required = GetRequiredMonsterThreat(type, target);

        if (type == SkillType.BossSkill)
            return [ThreatLevel.Boss];
        if (target == TargetType.AllEnemies)
            return [null];

        int minimum = required.HasValue ? (int)required.Value : (int)ThreatLevel.Low;
        if (type == SkillType.UltimateSkill)
            minimum = Math.Max(minimum, (int)ThreatLevel.Elite);

        var options = new List<ThreatLevel?>();
        if (!required.HasValue)
            options.Add(null);

        options.AddRange(Enum.GetValues<ThreatLevel>()
            .Where(threat => (int)threat >= minimum)
            .Select(threat => (ThreatLevel?)threat));

        return options.ToArray();
    }

    /// <summary>
    /// Used only while staging an interactive edit, not during persistence.
    /// Retains a legal existing restriction or selects the minimum required
    /// by the new targeting configuration.
    /// </summary>
    public static ThreatLevel? NormalizeThreat(SkillType type, TargetType target, ThreatLevel? threat)
    {
        var options = GetAllowedThreatRestrictions(type, target);

        if (threat.HasValue && !Enum.IsDefined(threat.Value))
            throw new ArgumentOutOfRangeException(nameof(threat), threat, "Invalid minimum threat level.");

        if (options.Contains(threat))
            return threat;

        if (type == SkillType.BossSkill)
            return ThreatLevel.Boss;
        if (target == TargetType.AllEnemies)
            return null;

        // For an explicitly monster-restricted ultimate, upgrade an outdated
        // Low/Medium/High restriction instead of silently making it player-usable.
        if (type == SkillType.UltimateSkill && threat.HasValue)
            return ThreatLevel.Elite;

        return options.First();
    }

    #endregion

    #region Definition Validation

    /// <summary>
    /// Validates scalar definition fields only. Does not require loaded
    /// relationships, mutate the entity or inspect combat runtime state.
    /// </summary>
    public static string? GetDefinitionError(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        var type = GetSkillType(skill);

        if (string.IsNullOrWhiteSpace(skill.Name) || string.IsNullOrWhiteSpace(skill.Description))
            return "Skill name and description cannot be empty.";

        if (skill.RequiredLevel < 1)
            return "Required level must be at least 1.";
        if (skill.Power < 1)
            return "Skill power must be positive.";
        if (skill.Cost < 0)
            return "Resource cost cannot be negative.";

        if (!GetAllowedTargets(type).Contains(skill.TargetType))
            return "Invalid target for this skill type.";

        if (skill.MinimumThreatLevel.HasValue && !Enum.IsDefined(skill.MinimumThreatLevel.Value))
            return "Invalid minimum threat level.";

        if (!GetAllowedThreatRestrictions(type, skill.TargetType).Contains(skill.MinimumThreatLevel))
            return "The minimum threat restriction is incompatible with the skill target or type.";

        if (skill.Cooldown < GetMinimumCooldown(type, (skill as SupportSkill)?.StatAffected))
            return "Cooldown is below the minimum allowed for this skill type.";

        if (skill is DamageSkill damage)
        {
            if (!Enum.IsDefined(damage.DamageType))
                return "Invalid damage type.";
            if (!GetAllowedDamageTypes(type).Contains(damage.DamageType))
                return "The damage type must match the skill class.";
        }
        else if (skill is SupportSkill support)
        {
            if (!Enum.IsDefined(support.StatAffected))
                return "Invalid support stat.";
            if (!Enum.IsDefined(support.SupportEffect) || support.SupportEffect != GetSupportEffect(skill.TargetType))
                return "The support effect does not match its target.";

            if (support.StatAffected == StatType.Health)
            {
                if (support.SupportEffect != SupportEffectType.Boost || support.Duration != 0)
                    return "Healing must restore health to a friendly target and have zero duration.";
            }
            else if (support.Duration <= 0 || support.Duration >= skill.Cooldown)
            {
                return "Timed support requires a positive duration shorter than cooldown.";
            }
        }

        return null;
    }

    /// <summary>
    /// Validates the single-owner invariant and consistency of any available
    /// navigation references. A foreign key without a loaded navigation is
    /// valid here; the DAO must resolve and verify the referenced owner.
    /// </summary>
    public static string? GetOwnershipError(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        bool hasArchetype = skill.ArchetypeId.HasValue || skill.Archetype != null;
        bool hasMonster = skill.MonsterId.HasValue || skill.Monster != null;

        if (hasArchetype && hasMonster)
            return "A skill cannot belong to both an archetype and a monster.";

        if (skill.ArchetypeId is <= 0 || skill.MonsterId is <= 0)
            return "Assigned skill owner IDs must be positive.";

        if (skill.Archetype is { } archetype &&
            (archetype.Id <= 0 || (skill.ArchetypeId.HasValue && skill.ArchetypeId.Value != archetype.Id)))
            return "The skill's archetype reference does not match a persisted owner.";

        if (skill.Monster is { } monster &&
            (monster.Id <= 0 || (skill.MonsterId.HasValue && skill.MonsterId.Value != monster.Id)))
            return "The skill's monster reference does not match a persisted owner.";

        return null;
    }

    public static bool HasOwner(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        return skill.ArchetypeId.HasValue || skill.Archetype != null ||
               skill.MonsterId.HasValue || skill.Monster != null;
    }

    /// <summary>
    /// Entry point for administrative DAO Add/Update operations.
    /// This does not query the database, change IsCore, apply corrections,
    /// resolve missing navigations or authorize changes to existing rows.
    /// </summary>
    public static void ValidateForPersistence(Skill skill, bool allowUnsetDiscriminator = false)
    {
        ArgumentNullException.ThrowIfNull(skill);

        ThrowIfError(GetIdentityError(skill, allowUnsetDiscriminator));
        ThrowIfError(GetDefinitionError(skill));
        ThrowIfError(GetOwnershipError(skill));

        // Validate loaded owners, where available. The DAO must additionally
        // check the actual persisted owner(s), even if navigations are absent.
        ThrowIfError(GetOwnerError(skill, skill.Archetype, skill.Monster));
    }

    #endregion

    #region Caster and Assignment Compatibility

    public static bool CanBePlayerSkill(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        return skill is not BossSkill && !skill.MinimumThreatLevel.HasValue &&
               skill.TargetType is not (TargetType.SingleAlly or TargetType.AllAllies);
    }

    public static bool CanBeMonsterSkill(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);
        return skill.TargetType is TargetType.Self or TargetType.SingleEnemy or TargetType.SingleAlly or TargetType.AllAllies;
    }

    /// <summary>
    /// Tests compatibility with a proposed owner. Null/null represents a
    /// valid unassigned definition. This is a definition rule, not a runtime
    /// readiness check: a skill may unlock at a later player/monster level.
    /// Core definitions may have valid seeded relationships, so core write
    /// restrictions are enforced separately.
    /// </summary>
    public static string? GetOwnerError(Skill skill, Archetype? archetype, Monster? monster)
    {
        ArgumentNullException.ThrowIfNull(skill);

        if (archetype != null && monster != null)
            return "A skill cannot belong to both an archetype and a monster.";

        if (archetype is not null)
        {
            if (!CanBePlayerSkill(skill))
                return "This skill is restricted to monster casters.";

            if (!Enum.IsDefined(archetype.ArchetypeType))
                return "The archetype has an invalid type.";

            if (skill is DamageSkill damage &&
                ((damage.DamageType == DamageType.Martial && archetype.ArchetypeType == ArchetypeType.Magical) ||
                 (damage.DamageType == DamageType.Magical && archetype.ArchetypeType == ArchetypeType.Martial)))
                return "The damage type is incompatible with this archetype.";
        }

        if (monster is not null)
        {
            if (!CanBeMonsterSkill(skill))
                return "Monsters cannot use skills targeting all enemies.";

            if (!Enum.IsDefined(monster.ThreatLevel) || !Enum.IsDefined(monster.DamageType) ||
                !MonsterDefinitionRules.SupportsThreatLevel(monster, monster.ThreatLevel))
                return "The monster has invalid classification.";

            if (skill is BossSkill && monster is not BossMonster)
                return "Boss skills require a boss monster.";

            if (skill is UltimateSkill && monster is not (EliteMonster or BossMonster))
                return "Monster ultimate skills require an elite or boss monster.";

            if (skill.MinimumThreatLevel.HasValue && (int)monster.ThreatLevel < (int)skill.MinimumThreatLevel.Value)
                return "The monster does not meet the skill's minimum threat level.";

            if (skill.TargetType == TargetType.AllAllies && (int)monster.ThreatLevel < (int)ThreatLevel.High)
                return "All-ally skills require at least High threat.";

            // Preserve the existing administrative restriction on opposite
            // pure damage types. Hybrid owners and Hybrid damage remain valid.
            if (skill is DamageSkill damage &&
                ((damage.DamageType == DamageType.Martial && monster.DamageType == DamageType.Magical) ||
                 (damage.DamageType == DamageType.Magical && monster.DamageType == DamageType.Martial)))
                return "The damage type is incompatible with this monster.";
        }

        return null;
    }

    /// <summary>
    /// Administrative compatibility check for proposed owner changes.
    /// Call after validating the scalar definition and resolving the owner.
    /// Current ownership and persisted core flags must still be checked by the DAO.
    /// </summary>
    public static string? GetAdministrativeOwnerError(Skill skill, Archetype? archetype, Monster? monster)
    {
        ArgumentNullException.ThrowIfNull(skill);

        if (skill.IsCore)
            return "Core game skills cannot be modified.";
        if (archetype?.IsCore == true || monster?.IsCore == true)
            return "Core definitions cannot receive skill assignment changes.";
        if (archetype is { Id: <= 0 } || monster is { Id: <= 0 })
            return "The selected owner must be a persisted definition.";

        return GetOwnerError(skill, archetype, monster);
    }

    public static void ValidateOwner(Skill skill, Archetype? archetype, Monster? monster) =>
        ThrowIfError(GetOwnerError(skill, archetype, monster));

    public static void ValidateAdministrativeOwner(Skill skill, Archetype? archetype, Monster? monster) =>
        ThrowIfError(GetAdministrativeOwnerError(skill, archetype, monster));

    #endregion

    private static void ThrowIfError(string? error)
    {
        if (error != null)
            throw new InvalidOperationException(error);
    }
}