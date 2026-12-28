using ConsoleGame.Diagnostics.Profiling;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Caching;

/// <summary>
/// Stores reference data shared across diagnostic service scopes.
/// Cached definitions must never be used directly as mutable runtime entities.
/// Monster definitions returned from this cache must be treated as read-only.
/// </summary>
public sealed class DiagnosticReferenceDataCache
{
    private readonly Dictionary<int, Skill[]> _unassignedSkillsByMaxLevel = new();

    private readonly Dictionary<(int Level, ThreatLevel Threat), Monster[]> _monstersByMaxLevelAndThreat = new();

    private readonly Dictionary<int, Monster[]> _nonBossMonstersByMaxLevel = new();

    #region Skill Templates

    public List<Skill> GetUnassignedSkillsByMaxLevel(int level, Func<int, List<Skill>> load)
    {
        ArgumentNullException.ThrowIfNull(load);

        if (_unassignedSkillsByMaxLevel.TryGetValue(level, out var cached))
        {
            DiagnosticProfiler.Add(ProfileCount.MonsterSkillTemplateCacheHits);
            return CloneSkills(cached);
        }

        DiagnosticProfiler.Add(ProfileCount.MonsterSkillTemplateCacheMisses);

        var loaded = load(level);

        // Keep cached definitions independent of the originating DbContext.
        cached = loaded.Select(skill => skill.Clone()).ToArray();

        _unassignedSkillsByMaxLevel.Add(level, cached);

        return CloneSkills(cached);
    }

    private static List<Skill> CloneSkills(Skill[] definitions)
    {
        var result = new List<Skill>(definitions.Length);

        foreach (var definition in definitions)
            result.Add(definition.Clone());

        return result;
    }

    #endregion

    #region Monster Templates

    public List<Monster> GetMonstersByMaxLevelAndThreatLevel(int level, ThreatLevel threat, Func<int, ThreatLevel, List<Monster>> load)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentNullException.ThrowIfNull(load);

        var key = (level, threat);

        if (_monstersByMaxLevelAndThreat.TryGetValue(key, out var cached))
        {
            DiagnosticProfiler.Add(ProfileCount.MonsterTemplateCacheHits);
            return new List<Monster>(cached);
        }

        DiagnosticProfiler.Add(ProfileCount.MonsterTemplateCacheMisses);

        // Preserve the original DAO result ordering.
        cached = load(level, threat).ToArray();

        _monstersByMaxLevelAndThreat.Add(key, cached);

        return new List<Monster>(cached);
    }

    public List<Monster> GetNonBossMonstersByMaxLevel(int level, Func<int, List<Monster>> load)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        ArgumentNullException.ThrowIfNull(load);

        if (_nonBossMonstersByMaxLevel.TryGetValue(level, out var cached))
        {
            DiagnosticProfiler.Add(ProfileCount.MonsterTemplateCacheHits);
            return new List<Monster>(cached);
        }

        DiagnosticProfiler.Add(ProfileCount.MonsterTemplateCacheMisses);

        // Preserve the original DAO result ordering.
        cached = load(level).ToArray();

        _nonBossMonstersByMaxLevel.Add(level, cached);

        return new List<Monster>(cached);
    }

    #endregion

    #region Cache Invalidation

    public void ClearSkillTemplates()
    {
        _unassignedSkillsByMaxLevel.Clear();
    }

    public void ClearMonsterTemplates()
    {
        _monstersByMaxLevelAndThreat.Clear();
        _nonBossMonstersByMaxLevel.Clear();
    }

    public void Clear()
    {
        ClearSkillTemplates();
        ClearMonsterTemplates();
    }

    #endregion
}