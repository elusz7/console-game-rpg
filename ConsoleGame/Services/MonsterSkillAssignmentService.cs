using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Services;

public class MonsterSkillAssignmentService(IRandomProvider randomProvider, ILogger<MonsterSkillAssignmentService> logger) : IMonsterSkillAssignmentService
{
    private readonly IRandomProvider _random = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));
    private readonly ILogger<MonsterSkillAssignmentService> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

    private const int MaximumSelfHealingSkills = 1;
    private const int MaximumGroupHealingSkills = 1;
    private const int BurstDamagePowerThreshold = 175;
    private const int UltimateAssignmentChance = 75;

    private enum AssignmentCategory
    {
        Damage,
        SelfBuff,
        Debuff,
        AllyBuff,
        SelfHealing,
        AllyHealing
    }

    private readonly record struct SkillBudget(
        int MinimumRegularSkills,
        int MaximumRegularSkills,
        int MaximumUltimateSkills,
        int MinimumBossSkills,
        int MaximumBossSkills);

    private readonly record struct SkillWeights(
        int Damage,
        int SelfBuff,
        int Debuff,
        int AllyBuff,
        int SelfHealing,
        int AllyHealing)
    {
        public int GetWeight(AssignmentCategory category)
        {
            return category switch
            {
                AssignmentCategory.Damage => Damage,
                AssignmentCategory.SelfBuff => SelfBuff,
                AssignmentCategory.Debuff => Debuff,
                AssignmentCategory.AllyBuff => AllyBuff,
                AssignmentCategory.SelfHealing => SelfHealing,
                AssignmentCategory.AllyHealing => AllyHealing,
                _ => 0
            };
        }
    }

    private static readonly AssignmentCategory[] AssignmentCategories = Enum.GetValues<AssignmentCategory>();

    #region Public Assignment Entry Point

    public void AssignSkills(Monster monster, IEnumerable<Skill> availableSkills)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(availableSkills);

        ValidateMonster(monster);

        var budget = GetSkillBudget(monster.ThreatLevel);
        var weights = GetSkillWeights(monster.BehaviorType);

        var eligibleSkills = new List<Skill>();

        using (DiagnosticProfiler.Measure(ProfileArea.MonsterSkillEligibility))
        {
            foreach (var skill in availableSkills)
            {
                if (skill == null)
                    continue;

                if (!MeetsRequirements(monster, skill))
                    continue;

                if (!IsValidMonsterSkill(monster, skill))
                    continue;

                eligibleSkills.Add(skill);
            }
        }

        var regularTarget = RollInclusive(budget.MinimumRegularSkills, budget.MaximumRegularSkills);

        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug(
                "Monster skill assignment requested. Monster: {MonsterName}, Level: {Level}, Threat: {ThreatLevel}, Behavior: {Behavior}, Damage type: {DamageType}, Regular target: {RegularTarget}, Eligible skills: {EligibleCount}",
                monster.Name, monster.Level, monster.ThreatLevel, monster.BehaviorType, monster.DamageType, regularTarget, eligibleSkills.Count);
        }

        var assignedSkills = new List<Skill>(regularTarget + budget.MaximumUltimateSkills + budget.MaximumBossSkills);

        using (DiagnosticProfiler.Measure(ProfileArea.MonsterSkillSelection))
        {
            AssignBossSkills(monster, eligibleSkills, assignedSkills, budget);
            AssignUltimateSkills(monster, eligibleSkills, assignedSkills, budget);
            AssignRegularSkills(monster, eligibleSkills, assignedSkills, regularTarget, weights);
        }

        // Clone and initialize all selected skills before replacing the loadout.
        List<Skill> initializedSkills;

        using (DiagnosticProfiler.Measure(ProfileArea.MonsterSkillMaterialization))
        {
            initializedSkills = new List<Skill>(assignedSkills.Count);

            foreach (var skill in assignedSkills)
                initializedSkills.Add(CloneAndInitializeSkill(monster, skill));
        }

        monster.Skills = initializedSkills;

        LogAssignmentResult(monster, regularTarget);
    }

    #endregion

    #region Threat-Based Skill Budgets

    private static SkillBudget GetSkillBudget(ThreatLevel threatLevel)
    {
        return threatLevel switch
        {
            ThreatLevel.Low => new SkillBudget(0, 1, 0, 0, 0),
            ThreatLevel.Medium => new SkillBudget(1, 3, 0, 0, 0),
            ThreatLevel.High => new SkillBudget(3, 5, 0, 0, 0),
            ThreatLevel.Elite => new SkillBudget(5, 7, 1, 0, 0),
            ThreatLevel.Boss => new SkillBudget(7, 9, 1, 1, 3),
            _ => throw new ArgumentOutOfRangeException(nameof(threatLevel))
        };
    }

    #endregion

    #region Strategy-Based Category Preferences

    private static SkillWeights GetSkillWeights(MonsterBehaviorType behavior)
    {
        // Damage, SelfBuff, Debuff, AllyBuff, SelfHealing, AllyHealing

        return behavior switch
        {
            MonsterBehaviorType.Berserker => new SkillWeights(10, 0, 0, 0, 0, 0),
            MonsterBehaviorType.Assassin => new SkillWeights(8, 4, 4, 0, 0, 0),
            MonsterBehaviorType.Offensive => new SkillWeights(8, 5, 4, 4, 2, 1),
            MonsterBehaviorType.Defensive => new SkillWeights(4, 6, 5, 3, 6, 3),
            MonsterBehaviorType.Cautious => new SkillWeights(3, 5, 6, 5, 4, 5),
            MonsterBehaviorType.Cunning => new SkillWeights(6, 4, 5, 4, 3, 3),
            MonsterBehaviorType.Guardian => new SkillWeights(3, 4, 4, 7, 3, 8),
            MonsterBehaviorType.Commander => new SkillWeights(4, 3, 3, 10, 0, 5),
            MonsterBehaviorType.Disruptor => new SkillWeights(5, 0, 10, 0, 0, 0),
            MonsterBehaviorType.Tactician => new SkillWeights(5, 5, 5, 5, 5, 5),
            MonsterBehaviorType.Boss => new SkillWeights(6, 4, 4, 4, 4, 4),
            _ => new SkillWeights(6, 3, 3, 3, 2, 2)
        };
    }

    #endregion

    #region Regular Skill Assignment

    private void AssignRegularSkills(Monster monster, List<Skill> eligibleSkills, List<Skill> assignedSkills, int targetCount, SkillWeights weights)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.MonsterSkillRegularAssignment);

        if (targetCount == 0)
            return;

        var regularPool = new List<Skill>();

        foreach (var skill in eligibleSkills)
        {
            if (IsRegularSkill(skill) && IsCompatibleWithBehavior(monster, skill, weights))
                regularPool.Add(skill);
        }

        var assignedCount = 0;

        // Ensure monsters with multiple skill slots have at least one
        // regular damage skill whenever a suitable one is available.
        if (targetCount >= 2)
        {
            var damageCandidates = GetAssignableSkills(monster, regularPool, assignedSkills)
                .OfType<DamageSkill>()
                .Cast<Skill>()
                .ToList();

            var damageSkill = SelectWeightedSkill(monster, damageCandidates);

            if (damageSkill != null)
            {
                assignedSkills.Add(damageSkill);
                assignedCount++;
            }
        }

        while (assignedCount < targetCount)
        {
            var candidates = GetAssignableSkills(monster, regularPool, assignedSkills);

            var categories = AssignmentCategories
                .Where(category => weights.GetWeight(category) > 0)
                .Select(category => new
                {
                    Category = category,
                    Weight = weights.GetWeight(category),
                    Skills = candidates.Where(skill => GetAssignmentCategory(skill) == category).ToList()
                })
                .Where(category => category.Skills.Count > 0)
                .ToList();

            if (categories.Count == 0)
                break;

            var selectedCategory = SelectWeighted(categories, category => category.Weight);

            if (selectedCategory == null)
                break;

            var selectedSkill = SelectWeightedSkill(monster, selectedCategory.Skills);

            if (selectedSkill == null)
                break;

            assignedSkills.Add(selectedSkill);
            assignedCount++;
        }

        if (assignedCount < targetCount && _logger.IsEnabled(LogLevel.Trace))
        {
            _logger.LogTrace(
                "Monster regular skill assignment below target. Monster: {MonsterName}, Requested: {Requested}, Assigned: {Assigned}",
                monster.Name, targetCount, assignedCount);
        }
    }

    #endregion

    #region Boss Signature Skill Assignment

    private void AssignBossSkills(Monster monster, List<Skill> eligibleSkills, List<Skill> assignedSkills, SkillBudget budget)
    {
        if (monster is not BossMonster || budget.MaximumBossSkills == 0)
            return;

        using var timing = DiagnosticProfiler.Measure(ProfileArea.MonsterSkillBossAssignment);

        var targetCount = RollInclusive(budget.MinimumBossSkills, budget.MaximumBossSkills);

        for (var i = 0; i < targetCount; i++)
        {
            var candidates = GetAssignableSkills(monster, eligibleSkills, assignedSkills)
                .OfType<BossSkill>()
                .Cast<Skill>()
                .ToList();

            // Prefer signature skills specifically assigned to this boss.
            var dedicatedSkills = candidates
                .Where(skill => skill.MonsterId.HasValue && skill.MonsterId.Value == monster.Id)
                .ToList();

            var selectionPool = dedicatedSkills.Count > 0 ? dedicatedSkills : candidates;

            var selectedSkill = SelectWeightedSkill(monster, selectionPool);

            if (selectedSkill == null)
                break;

            assignedSkills.Add(selectedSkill);
        }
    }

    #endregion

    #region Ultimate Skill Assignment

    private void AssignUltimateSkills(Monster monster, List<Skill> eligibleSkills, List<Skill> assignedSkills, SkillBudget budget)
    {
        if (monster is not (EliteMonster or BossMonster) || budget.MaximumUltimateSkills == 0)
            return;

        using var timing = DiagnosticProfiler.Measure(ProfileArea.MonsterSkillUltimateAssignment);

        var candidates = GetAssignableSkills(monster, eligibleSkills, assignedSkills)
            .OfType<UltimateSkill>()
            .Cast<Skill>()
            .ToList();

        if (candidates.Count == 0)
            return;

        if (_random.Next(100) >= UltimateAssignmentChance)
            return;

        var selectedSkill = SelectWeightedSkill(monster, candidates);

        if (selectedSkill != null)
            assignedSkills.Add(selectedSkill);
    }

    #endregion

    #region Skill Eligibility

    private static bool MeetsRequirements(Monster monster, Skill skill)
    {
        if (skill.RequiredLevel > monster.Level)
            return false;

        if (skill.ArchetypeId.HasValue)
            return false;

        if (skill.MonsterId.HasValue && skill.MonsterId.Value != monster.Id)
            return false;

        if (skill.MinimumThreatLevel.HasValue)
        {
            if (!Enum.IsDefined(skill.MinimumThreatLevel.Value))
                return false;

            if ((int)monster.ThreatLevel < (int)skill.MinimumThreatLevel.Value)
                return false;
        }

        return true;
    }

    private static bool IsValidMonsterSkill(Monster monster, Skill skill)
    {
        if (string.IsNullOrWhiteSpace(skill.Name))
            return false;

        if (skill.RequiredLevel <= 0 || skill.Power <= 0 || skill.Cooldown < 0 || skill.Cost < 0)
            return false;

        if (!Enum.IsDefined(skill.TargetType) || !Enum.IsDefined(skill.SkillCategory))
            return false;

        return skill switch
        {
            BossSkill bossSkill => monster is BossMonster &&
                                   bossSkill.SkillCategory == SkillCategory.Ultimate &&
                                   IsValidDamageSkill(bossSkill),

            UltimateSkill ultimateSkill => monster is (EliteMonster or BossMonster) &&
                                           ultimateSkill.SkillCategory == SkillCategory.Ultimate &&
                                           IsValidDamageSkill(ultimateSkill),

            DamageSkill damageSkill => damageSkill.SkillCategory == SkillCategory.Basic &&
                                       IsValidDamageSkill(damageSkill),

            SupportSkill supportSkill => IsValidSupportSkill(monster, supportSkill),

            _ => false
        };
    }

    private static bool IsValidDamageSkill(DamageSkill skill)
    {
        return skill.TargetType == TargetType.SingleEnemy && Enum.IsDefined(skill.DamageType);
    }

    private static bool IsValidSupportSkill(Monster monster, SupportSkill skill)
    {
        if (skill.SkillCategory != SkillCategory.Support)
            return false;

        if (!Enum.IsDefined(skill.StatAffected) || !Enum.IsDefined(skill.SupportEffect))
            return false;

        if (skill.StatAffected == StatType.Health)
        {
            if (skill.SupportEffect != SupportEffectType.Boost || skill.Duration != 0)
                return false;
        }
        else if (skill.Duration <= 0 || skill.Duration >= skill.Cooldown)
        {
            return false;
        }

        if (skill.TargetType == TargetType.AllAllies && (int)monster.ThreatLevel < (int)ThreatLevel.High)
            return false;

        return skill.TargetType switch
        {
            TargetType.Self => skill.SupportEffect == SupportEffectType.Boost,

            TargetType.SingleEnemy => skill.SupportEffect == SupportEffectType.Reduce &&
                                      skill.StatAffected != StatType.Health,

            TargetType.SingleAlly => skill.SupportEffect == SupportEffectType.Boost,
            TargetType.AllAllies => skill.SupportEffect == SupportEffectType.Boost,

            _ => false
        };
    }

    private static bool IsRegularSkill(Skill skill)
    {
        return skill switch
        {
            BossSkill => false,
            UltimateSkill => false,
            DamageSkill => skill.SkillCategory == SkillCategory.Basic,
            SupportSkill => skill.SkillCategory == SkillCategory.Support,
            _ => false
        };
    }

    #endregion

    #region Behavior Compatibility

    private static bool IsCompatibleWithBehavior(Monster monster, Skill skill, SkillWeights weights)
    {
        if (skill is DamageSkill)
            return true;

        if (skill is not SupportSkill support)
            return false;

        var category = GetAssignmentCategory(support);

        if (!category.HasValue || weights.GetWeight(category.Value) == 0)
            return false;

        return monster.BehaviorType switch
        {
            MonsterBehaviorType.Berserker => false,
            MonsterBehaviorType.Assassin => IsAssassinSupportSkill(monster, support),
            MonsterBehaviorType.Offensive => IsOffensiveSupportSkill(monster, support),
            MonsterBehaviorType.Defensive => IsDefensiveSupportSkill(support),
            MonsterBehaviorType.Cautious => IsCautiousSupportSkill(support),
            MonsterBehaviorType.Cunning => IsCunningSupportSkill(monster, support),
            MonsterBehaviorType.Guardian => IsGuardianSupportSkill(support),
            MonsterBehaviorType.Commander => IsCommanderSupportSkill(monster, support),
            MonsterBehaviorType.Disruptor => support.SupportEffect == SupportEffectType.Reduce,
            _ => true
        };
    }

    private static bool IsCautiousSupportSkill(SupportSkill skill)
    {
        return skill.TargetType switch
        {
            TargetType.Self => skill.StatAffected is StatType.Defense or StatType.Resistance or StatType.Health,

            TargetType.SingleEnemy => skill.StatAffected is StatType.Attack or StatType.Magic or StatType.Defense
                or StatType.Resistance or StatType.Speed,

            TargetType.SingleAlly or TargetType.AllAllies => true,

            _ => false
        };
    }

    private static bool IsCunningSupportSkill(Monster monster, SupportSkill skill)
    {
        return skill.TargetType switch
        {
            TargetType.Self => skill.StatAffected == StatType.Health ||
                               IsNaturalOffensiveStat(monster, skill.StatAffected),

            TargetType.SingleEnemy => skill.StatAffected is StatType.Attack or StatType.Magic or StatType.Speed ||
                                      IsNaturalMitigationStat(monster, skill.StatAffected),

            TargetType.SingleAlly or TargetType.AllAllies => true,

            _ => false
        };
    }

    private static bool IsAssassinSupportSkill(Monster monster, SupportSkill skill)
    {
        return skill.TargetType switch
        {
            TargetType.Self => IsNaturalOffensiveStat(monster, skill.StatAffected) ||
                               skill.StatAffected == StatType.Speed,

            TargetType.SingleEnemy => IsNaturalMitigationStat(monster, skill.StatAffected) ||
                                      skill.StatAffected == StatType.Speed,

            _ => false
        };
    }

    private static bool IsOffensiveSupportSkill(Monster monster, SupportSkill skill)
    {
        return skill.TargetType switch
        {
            TargetType.Self => skill.StatAffected == StatType.Health ||
                               IsNaturalOffensiveStat(monster, skill.StatAffected),

            TargetType.SingleEnemy => IsNaturalMitigationStat(monster, skill.StatAffected),

            TargetType.SingleAlly or TargetType.AllAllies => skill.StatAffected is StatType.Attack or StatType.Magic
                or StatType.Speed or StatType.Health,

            _ => false
        };
    }

    private static bool IsDefensiveSupportSkill(SupportSkill skill)
    {
        return skill.TargetType switch
        {
            TargetType.Self => skill.StatAffected is StatType.Defense or StatType.Resistance or StatType.Health,

            TargetType.SingleEnemy => skill.StatAffected is StatType.Attack or StatType.Magic,

            TargetType.SingleAlly or TargetType.AllAllies => skill.StatAffected is StatType.Defense
                or StatType.Resistance or StatType.Health,

            _ => false
        };
    }

    private static bool IsGuardianSupportSkill(SupportSkill skill)
    {
        return IsDefensiveSupportSkill(skill);
    }

    private static bool IsCommanderSupportSkill(Monster monster, SupportSkill skill)
    {
        return skill.TargetType switch
        {
            TargetType.Self => IsNaturalOffensiveStat(monster, skill.StatAffected),

            TargetType.SingleEnemy => IsNaturalMitigationStat(monster, skill.StatAffected),

            TargetType.SingleAlly or TargetType.AllAllies => true,

            _ => false
        };
    }

    private static bool IsNaturalOffensiveStat(Monster monster, StatType stat)
    {
        return monster.DamageType switch
        {
            DamageType.Martial => stat == StatType.Attack,
            DamageType.Magical => stat == StatType.Magic,
            DamageType.Hybrid => stat is StatType.Attack or StatType.Magic,
            _ => false
        };
    }

    private static bool IsNaturalMitigationStat(Monster monster, StatType stat)
    {
        return monster.DamageType switch
        {
            DamageType.Martial => stat == StatType.Defense,
            DamageType.Magical => stat == StatType.Resistance,
            DamageType.Hybrid => stat is StatType.Defense or StatType.Resistance,
            _ => false
        };
    }

    #endregion

    #region Assignment Category Classification

    private static AssignmentCategory? GetAssignmentCategory(Skill skill)
    {
        if (skill is BossSkill or UltimateSkill)
            return null;

        if (skill is DamageSkill)
            return AssignmentCategory.Damage;

        if (skill is not SupportSkill support)
            return null;

        if (support.StatAffected == StatType.Health)
        {
            return support.TargetType switch
            {
                TargetType.Self => AssignmentCategory.SelfHealing,
                TargetType.SingleAlly or TargetType.AllAllies => AssignmentCategory.AllyHealing,
                _ => null
            };
        }

        return support.TargetType switch
        {
            TargetType.Self => AssignmentCategory.SelfBuff,
            TargetType.SingleEnemy => AssignmentCategory.Debuff,
            TargetType.SingleAlly or TargetType.AllAllies => AssignmentCategory.AllyBuff,
            _ => null
        };
    }

    #endregion

    #region Loadout Restrictions

    private static List<Skill> GetAssignableSkills(Monster monster, List<Skill> candidates, List<Skill> assignedSkills)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.MonsterSkillCandidateFiltering);

        var result = new List<Skill>();

        foreach (var skill in candidates)
        {
            if (ContainsDuplicateSkill(assignedSkills, skill))
                continue;

            if (!CanAddSkill(monster, assignedSkills, skill))
                continue;

            result.Add(skill);
        }

        return result;
    }

    private static bool ContainsDuplicateSkill(List<Skill> assignedSkills, Skill candidate)
    {
        foreach (var skill in assignedSkills)
        {
            if (ReferenceEquals(skill, candidate))
                return true;

            if (skill.Id > 0 && candidate.Id > 0 && skill.Id == candidate.Id)
                return true;

            if (string.Equals(skill.Name, candidate.Name, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool CanAddSkill(Monster monster, List<Skill> assignedSkills, Skill candidate)
    {
        if (candidate is BossSkill or UltimateSkill)
            return true;

        if (candidate is DamageSkill damageSkill)
            return CanAddDamageSkill(monster, assignedSkills, damageSkill);

        if (candidate is SupportSkill supportSkill)
            return CanAddSupportSkill(monster, assignedSkills, supportSkill);

        return false;
    }

    private static bool CanAddDamageSkill(Monster monster, List<Skill> assignedSkills, DamageSkill candidate)
    {
        if (candidate.Power < BurstDamagePowerThreshold)
            return true;

        var maximumBurstSkills = monster is EliteMonster or BossMonster ? 2 : 1;

        var currentBurstCount = 0;

        foreach (var skill in assignedSkills)
        {
            if (skill is not DamageSkill damageSkill || !IsRegularSkill(skill))
                continue;

            if (damageSkill.Power < BurstDamagePowerThreshold)
                continue;

            currentBurstCount++;

            if (currentBurstCount >= maximumBurstSkills)
                return false;
        }

        return true;
    }

    private static bool CanAddSupportSkill(Monster monster, List<Skill> assignedSkills, SupportSkill candidate)
    {
        if (candidate.StatAffected == StatType.Health)
            return CanAddHealingSkill(monster, assignedSkills, candidate);

        var maximumGroupBuffs = monster is EliteMonster or BossMonster ? 2 : 1;
        var groupBuffCount = 0;

        foreach (var skill in assignedSkills)
        {
            if (skill is not SupportSkill supportSkill)
                continue;

            if (candidate.TargetType == TargetType.AllAllies &&
                supportSkill.TargetType == TargetType.AllAllies &&
                supportSkill.StatAffected != StatType.Health)
            {
                groupBuffCount++;

                if (groupBuffCount >= maximumGroupBuffs)
                    return false;
            }

            // Prevent redundant skills modifying the same stat through
            // the same target type and support effect.
            if (supportSkill.StatAffected == candidate.StatAffected &&
                supportSkill.TargetType == candidate.TargetType &&
                supportSkill.SupportEffect == candidate.SupportEffect)
            {
                return false;
            }
        }

        return true;
    }

    private static bool CanAddHealingSkill(Monster monster, List<Skill> assignedSkills, SupportSkill candidate)
    {
        var maximumHealingSkills = monster is EliteMonster or BossMonster ? 2 : 1;

        var healingCount = 0;
        var matchingTargetCount = 0;

        foreach (var skill in assignedSkills)
        {
            if (skill is not SupportSkill supportSkill || supportSkill.StatAffected != StatType.Health)
                continue;

            healingCount++;

            if (healingCount >= maximumHealingSkills)
                return false;

            if (supportSkill.TargetType == candidate.TargetType)
                matchingTargetCount++;
        }

        return candidate.TargetType switch
        {
            TargetType.Self => matchingTargetCount < MaximumSelfHealingSkills,
            TargetType.AllAllies => matchingTargetCount < MaximumGroupHealingSkills,
            _ => matchingTargetCount == 0
        };
    }

    #endregion

    #region Individual Skill Weighting

    private Skill? SelectWeightedSkill(Monster monster, List<Skill> candidates)
    {
        return SelectWeighted(candidates, skill => CalculateSkillWeight(monster, skill));
    }

    private static int CalculateSkillWeight(Monster monster, Skill skill)
    {
        var weight = skill switch
        {
            DamageSkill damageSkill => GetDamageTypeWeight(monster.DamageType, damageSkill.DamageType),
            SupportSkill supportSkill => GetSupportSkillWeight(monster, supportSkill),
            _ => 0
        };

        if (weight <= 0)
            return 0;

        // Monster-specific definitions are preferred but not guaranteed.
        if (skill.MonsterId.HasValue && skill.MonsterId.Value == monster.Id)
            weight *= 3;

        return weight;
    }

    private static int GetDamageTypeWeight(DamageType monsterDamageType, DamageType skillDamageType)
    {
        return monsterDamageType switch
        {
            DamageType.Martial => skillDamageType switch
            {
                DamageType.Martial => 8,
                DamageType.Magical => 1,
                DamageType.Hybrid => 2,
                _ => 0
            },

            DamageType.Magical => skillDamageType switch
            {
                DamageType.Martial => 1,
                DamageType.Magical => 8,
                DamageType.Hybrid => 2,
                _ => 0
            },

            DamageType.Hybrid => skillDamageType switch
            {
                DamageType.Martial => 3,
                DamageType.Magical => 3,
                DamageType.Hybrid => 6,
                _ => 0
            },

            _ => 0
        };
    }

    private static int GetSupportSkillWeight(Monster monster, SupportSkill skill)
    {
        return monster.BehaviorType switch
        {
            MonsterBehaviorType.Assassin => GetAssassinSupportWeight(monster, skill),
            MonsterBehaviorType.Offensive => GetOffensiveSupportWeight(skill),
            MonsterBehaviorType.Defensive => GetDefensiveSupportWeight(skill),
            MonsterBehaviorType.Cautious => GetCautiousSupportWeight(skill),
            MonsterBehaviorType.Cunning => GetCunningSupportWeight(skill),
            MonsterBehaviorType.Guardian => GetGuardianSupportWeight(skill),
            MonsterBehaviorType.Commander => GetCommanderSupportWeight(skill),
            MonsterBehaviorType.Disruptor => GetDisruptorSupportWeight(skill),
            _ => 4
        };
    }

    private static int GetAssassinSupportWeight(Monster monster, SupportSkill skill)
    {
        if (skill.TargetType == TargetType.SingleEnemy && IsNaturalMitigationStat(monster, skill.StatAffected))
            return 8;

        if (skill.TargetType == TargetType.Self && IsNaturalOffensiveStat(monster, skill.StatAffected))
            return 6;

        return 3;
    }

    private static int GetOffensiveSupportWeight(SupportSkill skill)
    {
        return skill.StatAffected switch
        {
            StatType.Attack or StatType.Magic => 8,
            StatType.Defense or StatType.Resistance => 6,
            StatType.Speed => 3,
            StatType.Health => 2,
            _ => 0
        };
    }

    private static int GetDefensiveSupportWeight(SupportSkill skill)
    {
        return skill.StatAffected switch
        {
            StatType.Defense or StatType.Resistance => 8,
            StatType.Attack or StatType.Magic => 6,
            StatType.Health => 6,
            _ => 2
        };
    }

    private static int GetCautiousSupportWeight(SupportSkill skill)
    {
        if (skill.TargetType == TargetType.SingleEnemy)
        {
            return skill.StatAffected switch
            {
                StatType.Attack or StatType.Magic => 8,
                StatType.Speed => 6,
                StatType.Defense or StatType.Resistance => 3,
                _ => 0
            };
        }

        return skill.StatAffected switch
        {
            StatType.Defense or StatType.Resistance => 8,
            StatType.Health => 7,
            StatType.Speed => 4,
            StatType.Attack or StatType.Magic => 3,
            _ => 0
        };
    }

    private static int GetGuardianSupportWeight(SupportSkill skill)
    {
        if (skill is { StatAffected: StatType.Health, TargetType: TargetType.SingleAlly or TargetType.AllAllies })
            return 10;

        return skill.StatAffected is StatType.Defense or StatType.Resistance ? 8 : 4;
    }

    private static int GetCommanderSupportWeight(SupportSkill skill)
    {
        return skill.TargetType switch
        {
            TargetType.AllAllies => 10,
            TargetType.SingleAlly => 6,
            _ => 3
        };
    }

    private static int GetCunningSupportWeight(SupportSkill skill)
    {
        if (skill.TargetType == TargetType.SingleEnemy)
        {
            return skill.StatAffected switch
            {
                StatType.Attack or StatType.Magic => 8,
                StatType.Defense or StatType.Resistance => 7,
                StatType.Speed => 4,
                _ => 0
            };
        }

        return skill.StatAffected switch
        {
            StatType.Attack or StatType.Magic => 7,
            StatType.Health => 6,
            StatType.Speed => 5,
            StatType.Defense or StatType.Resistance => 3,
            _ => 0
        };
    }

    private static int GetDisruptorSupportWeight(SupportSkill skill)
    {
        return skill.StatAffected switch
        {
            StatType.Attack or StatType.Magic => 8,
            StatType.Speed => 6,
            StatType.Defense or StatType.Resistance => 4,
            _ => 0
        };
    }

    #endregion

    #region Weighted Random Selection

    private T? SelectWeighted<T>(IReadOnlyList<T> candidates, Func<T, int> weightSelector) where T : class
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.MonsterSkillWeightedSelection);

        if (candidates.Count == 0)
            return null;

        // Small candidate pools use stack memory. Larger pools use
        // a single array instead of allocating an object per candidate.
        Span<int> weights = candidates.Count <= 128
            ? stackalloc int[candidates.Count]
            : new int[candidates.Count];

        var totalWeight = 0;

        for (var i = 0; i < candidates.Count; i++)
        {
            var weight = weightSelector(candidates[i]);

            weights[i] = Math.Max(0, weight);

            totalWeight = checked(totalWeight + weights[i]);
        }

        if (totalWeight == 0)
            return null;

        var roll = _random.Next(totalWeight);

        for (var i = 0; i < candidates.Count; i++)
        {
            var weight = weights[i];

            if (weight == 0)
                continue;

            if (roll < weight)
                return candidates[i];

            roll -= weight;
        }

        throw new InvalidOperationException("Weighted skill selection failed.");
    }

    private int RollInclusive(int minimum, int maximum)
    {
        if (minimum == maximum)
            return minimum;

        return _random.Next(minimum, checked(maximum + 1));
    }

    #endregion

    #region Skill Initialization

    private static Skill CloneAndInitializeSkill(Monster monster, Skill definition)
    {
        var skill = definition.Clone();

        skill.InitializeSkill(monster.Level);

        return skill;
    }

    #endregion

    #region Monster Validation

    private static void ValidateMonster(Monster monster)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(monster.Level);

        if (!Enum.IsDefined(monster.ThreatLevel))
            throw new ArgumentOutOfRangeException(nameof(monster), "Invalid monster threat level.");

        if (!Enum.IsDefined(monster.DamageType))
            throw new ArgumentOutOfRangeException(nameof(monster), "Invalid monster damage type.");

        if (!Enum.IsDefined(monster.BehaviorType))
            throw new ArgumentOutOfRangeException(nameof(monster), "Invalid monster behavior type.");

        if ((monster is BossMonster) != (monster.ThreatLevel == ThreatLevel.Boss))
            throw new InvalidOperationException("Boss monster type and threat level must agree.");

        if ((monster is EliteMonster) != (monster.ThreatLevel == ThreatLevel.Elite))
            throw new InvalidOperationException("Elite monster type and threat level must agree.");

        if ((monster is BossMonster) != (monster.BehaviorType == MonsterBehaviorType.Boss))
            throw new InvalidOperationException("Boss monster type and behavior must agree.");
    }

    #endregion

    #region Structured Logging

    private void LogAssignmentResult(Monster monster, int regularTarget)
    {
        using var timing = DiagnosticProfiler.Measure(ProfileArea.MonsterSkillAssignmentLogging);

        var debugEnabled = _logger.IsEnabled(LogLevel.Debug);
        var warningEnabled = _logger.IsEnabled(LogLevel.Warning);
        var traceEnabled = _logger.IsEnabled(LogLevel.Trace);

        if (!debugEnabled && !warningEnabled && !traceEnabled)
            return;

        if (debugEnabled)
        {
            var regularSkills = 0;
            var damageSkills = 0;
            var supportSkills = 0;
            var ultimateSkills = 0;
            var bossSkills = 0;

            foreach (var skill in monster.Skills)
            {
                if (IsRegularSkill(skill))
                {
                    regularSkills++;

                    if (skill is DamageSkill)
                        damageSkills++;
                }

                if (skill is SupportSkill)
                    supportSkills++;

                if (skill is UltimateSkill)
                    ultimateSkills++;

                if (skill is BossSkill)
                    bossSkills++;
            }

            _logger.LogDebug(
                "Monster skill assignment completed. Monster: {MonsterName}, Level: {Level}, Threat: {ThreatLevel}, Behavior: {Behavior}, Requested regular skills: {RegularTarget}, Assigned regular skills: {RegularCount}, Damage skills: {DamageCount}, Support skills: {SupportCount}, Ultimate skills: {UltimateCount}, Boss skills: {BossCount}",
                monster.Name, monster.Level, monster.ThreatLevel, monster.BehaviorType, regularTarget, regularSkills, damageSkills, supportSkills, ultimateSkills, bossSkills);
        }

        if (warningEnabled && monster is BossMonster && !monster.Skills.Any(skill => skill is BossSkill))
        {
            _logger.LogWarning(
                "Boss monster received no eligible signature skills. Monster: {MonsterName}, Level: {Level}",
                monster.Name, monster.Level);
        }

        if (traceEnabled)
        {
            foreach (var skill in monster.Skills)
            {
                _logger.LogTrace(
                    "Monster skill assigned. Monster: {MonsterName}, Skill: {SkillName}, Skill type: {SkillType}, Category: {Category}, Power: {Power}, Cooldown: {Cooldown}, Required level: {RequiredLevel}, Minimum threat: {MinimumThreatLevel}, Target type: {TargetType}",
                    monster.Name, skill.Name, skill.GetType().Name, skill.SkillCategory, skill.Power, skill.Cooldown, skill.RequiredLevel, skill.MinimumThreatLevel, skill.TargetType);
            }
        }
    }

    #endregion
}