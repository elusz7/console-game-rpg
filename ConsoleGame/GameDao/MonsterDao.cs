using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Monsters;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.GameDao;

public class MonsterDao(GameContext context) : IMonsterDao
{
    private readonly GameContext _context = context ?? throw new ArgumentNullException(nameof(context));

    public void AddMonster(Monster monster)
    {
        try
        {
            MonsterDefinitionRules.ValidateForPersistence(monster);
            _context.Monsters.Add(monster);
            _context.SaveChanges();
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    public List<Monster> GetAllMonsters()
    {
        return [.. _context.Monsters];
    }

    public List<Monster> GetMonstersByName(string name)
    {
        return [.. _context.Monsters
            .Where(m => EF.Functions.Like(m.Name, $"%{name}%"))];
    }

    public void UpdateMonster(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(monster.Id);

        try
        {
            MonsterDefinitionRules.ValidateForPersistence(monster);

            // Reject attempts to replace an existing TPH row with another CLR subtype.
            var persistedType = _context.Monsters.AsNoTracking()
                .Where(m => m.Id == monster.Id)
                .Select(m => m.MonsterType)
                .SingleOrDefault();

            if (persistedType == null)
                throw new InvalidOperationException($"Monster {monster.Id} could not be found.");

            if (persistedType != MonsterDefinitionRules.GetDiscriminator(monster))
                throw new InvalidOperationException("An existing monster cannot change its concrete entity type.");

            _context.Monsters.Update(monster);
            _context.SaveChanges();
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    public void DeleteMonster(Monster monster)
    {
        if (monster.IsCore)
            throw new InvalidOperationException("Core game monsters cannot be deleted.");

        _context.Monsters.Remove(monster);
        _context.SaveChanges();
    }

    public List<Monster> GetAllNonCoreMonsters()
    {
        return [.. _context.Monsters.Where(m => !m.IsCore)];
    }

    public List<Monster> GetMonstersByThreatLevel(ThreatLevel threatLevel)
    {
        return [.. _context.Monsters.Where(m => m.ThreatLevel == threatLevel)];
    }

    public List<Monster> GetMonstersByDamageType(DamageType damageType)
    {
        return [.. _context.Monsters.Where(m => m.DamageType == damageType)];
    }

    public List<Monster> GetNonBossMonstersByMaxLevel(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        using var timing = DiagnosticProfiler.Measure(ProfileArea.MonsterNonBossTemplateQuery);

        return [.. _context.Monsters.AsNoTracking().Where(m => m.Level <= level && m.ThreatLevel != ThreatLevel.Boss)];
    }

    public List<Monster> GetMonstersByMaxLevelAndThreatLevel(int level, ThreatLevel threatLevel)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        using var timing = DiagnosticProfiler.Measure(ProfileArea.MonsterThreatTemplateQuery);

        return [.. _context.Monsters.AsNoTracking().Where(m => m.Level <= level && m.ThreatLevel == threatLevel)];
    }
}
