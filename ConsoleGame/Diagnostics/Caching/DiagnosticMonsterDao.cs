using ConsoleGame.GameDao;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Models.Monsters;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Caching;

/// <summary>
/// Diagnostic-only decorator for MonsterDao.
/// Caches monster definitions used during runtime monster generation.
/// Cached definitions must be treated as read-only.
/// </summary>
public sealed class DiagnosticMonsterDao(MonsterDao inner, DiagnosticReferenceDataCache cache) : IMonsterDao
{
    private readonly MonsterDao _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private readonly DiagnosticReferenceDataCache _cache = cache ?? throw new ArgumentNullException(nameof(cache));

    public void AddMonster(Monster monster)
    {
        _inner.AddMonster(monster);
        _cache.ClearMonsterTemplates();
    }

    public void UpdateMonster(Monster monster)
    {
        _inner.UpdateMonster(monster);
        _cache.ClearMonsterTemplates();
    }

    public void DeleteMonster(Monster monster)
    {
        _inner.DeleteMonster(monster);
        _cache.ClearMonsterTemplates();
        _cache.ClearSkillTemplates();
    }

    public List<Monster> GetAllMonsters() => _inner.GetAllMonsters();

    public List<Monster> GetMonstersByName(string name) => _inner.GetMonstersByName(name);

    public List<Monster> GetAllNonCoreMonsters() => _inner.GetAllNonCoreMonsters();

    public List<Monster> GetMonstersByThreatLevel(ThreatLevel threatLevel) => _inner.GetMonstersByThreatLevel(threatLevel);

    public List<Monster> GetMonstersByDamageType(DamageType damageType) => _inner.GetMonstersByDamageType(damageType);

    public List<Monster> GetNonBossMonstersByMaxLevel(int level)
    {
        return _cache.GetNonBossMonstersByMaxLevel(level, _inner.GetNonBossMonstersByMaxLevel);
    }

    public List<Monster> GetMonstersByMaxLevelAndThreatLevel(int level, ThreatLevel threatLevel)
    {
        return _cache.GetMonstersByMaxLevelAndThreatLevel(level, threatLevel, _inner.GetMonstersByMaxLevelAndThreatLevel);
    }

    public List<Monster> GetMonstersByMaxLevelAndFamily(int level, CreatureFamily family)
    {
        return _inner.GetMonstersByMaxLevelAndFamily(level, family);
    }

    public List<Monster> GetMonstersByMaxLevelAndMythos(int level, MythosType mythos)
    {
        return _inner.GetMonstersByMaxLevelAndMythos(level, mythos);
    }

    public List<MythosType> GetEligibleDungeonMythos(int level)
    {
        return _inner.GetEligibleDungeonMythos(level);
    }

    public List<CreatureFamily> GetEligibleDungeonFamilies(int level)
    {
        return _inner.GetEligibleDungeonFamilies(level);
    }
}