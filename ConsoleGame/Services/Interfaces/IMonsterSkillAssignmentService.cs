using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;

namespace ConsoleGame.Services.Interfaces;

public interface IMonsterSkillAssignmentService
{
    void AssignSkills(Monster monster, IEnumerable<Skill> availableSkills);
}