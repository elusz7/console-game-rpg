using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Data;
using ConsoleGameEntities.Models.Entities;
using Microsoft.EntityFrameworkCore;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.GameDao;

public class ArchetypeDao(GameContext context) : IArchetypeDao
{
    private readonly GameContext _context = context;

    public void AddArchetype(Archetype archetype)
    {
        _context.Archetypes.Add(archetype);
        _context.SaveChanges();
    }

    public void UpdateArchetype(Archetype archetype)
    {
        _context.Archetypes.Update(archetype);
        _context.SaveChanges();
    }

    public void DeleteArchetype(Archetype archetype)
    {
        ArgumentNullException.ThrowIfNull(archetype);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(archetype.Id);

        var dbArchetype = _context.Archetypes.Find(archetype.Id)
                          ?? throw new InvalidOperationException($"Archetype {archetype.Id} could not be found.");

        if (dbArchetype.IsCore)
            throw new InvalidOperationException("Core archetype can't be deleted");

        if (_context.Players.Any(p => p.ArchetypeId == dbArchetype.Id))
            throw new InvalidOperationException("An archetype assigned to a player cannot be deleted.");

        try
        {
            _context.Archetypes.Remove(dbArchetype);
            _context.SaveChanges();
        }
        catch
        {
            _context.ChangeTracker.Clear();
            throw;
        }
    }

    public List<Archetype> GetArchetypesByType(ArchetypeType archetypeType)
    {
        return _context.Archetypes
            .Include(a => a.Skills)
            .Where(a => a.ArchetypeType == archetypeType)
            .ToList();
    }

    public List<Archetype> GetAllArchetypes()
    {
        return _context.Archetypes
            .Include(a => a.Skills)
            .ToList();
    }

    public List<Archetype> GetAllNonCoreArchetypes()
    {
        return _context.Archetypes
            .Include(a => a.Skills)
            .Where(a => !a.IsCore)
            .ToList();
    }
}