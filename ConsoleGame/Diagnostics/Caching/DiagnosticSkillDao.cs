using ConsoleGame.GameDao;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;

namespace ConsoleGame.Diagnostics.Caching;

/// <summary>
/// Diagnostic-only decorator for SkillDao.
/// Caches frequently requested monster skill definitions while preserving
/// the remaining production DAO operations.
/// </summary>
public sealed class DiagnosticSkillDao(SkillDao inner, DiagnosticReferenceDataCache cache) : ISkillDao
{
    private readonly SkillDao _inner = inner ?? throw new ArgumentNullException(nameof(inner));
    private readonly DiagnosticReferenceDataCache _cache = cache ?? throw new ArgumentNullException(nameof(cache));

    public void AddSkill(Skill skill)
    {
        _inner.AddSkill(skill);
        _cache.ClearSkillTemplates();
    }

    public void UpdateSkill(Skill skill)
    {
        _inner.UpdateSkill(skill);
        _cache.ClearSkillTemplates();
    }

    public void DeleteSkill(Skill skill)
    {
        _inner.DeleteSkill(skill);
        _cache.ClearSkillTemplates();
    }

    public List<Skill> GetAllSkills() => _inner.GetAllSkills();

    public List<Skill> GetSkillsByName(string name) => _inner.GetSkillsByName(name);

    public List<Skill> GetAllNonCoreSkills() => _inner.GetAllNonCoreSkills();

    public List<Archetype> GetArchetypes() => _inner.GetArchetypes();

    public List<Monster> GetMonsters() => _inner.GetMonsters();

    public List<Skill> GetSkillsByLevel(int level) => _inner.GetSkillsByLevel(level);

    public List<Skill> GetSkillsByArchetype(Archetype archetype) => _inner.GetSkillsByArchetype(archetype);

    public List<Skill> GetSkillsByMonster(Monster monster) => _inner.GetSkillsByMonster(monster);

    public List<Skill> GetUnassignedSkills() => _inner.GetUnassignedSkills();

    public List<Skill> GetUnassignedNonCoreSkills() => _inner.GetUnassignedNonCoreSkills();

    public List<Skill> GetAllAssignedNonCoreSkills() => _inner.GetAllAssignedNonCoreSkills();

    public List<Skill> GetUnassignedSkillsByMaxLevel(int level)
    {
        return _cache.GetUnassignedSkillsByMaxLevel(level, _inner.GetUnassignedSkillsByMaxLevel);
    }
}