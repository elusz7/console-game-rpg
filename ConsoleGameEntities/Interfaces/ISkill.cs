using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Interfaces;

public interface ISkill
{
    //basic info
    int Id { get; set; }
    string Name { get; set; }
    string Description { get; set; }
    bool IsCore { get; set; }


    int RequiredLevel { get; set; }
    ThreatLevel? MinimumThreatLevel { get; set; }
    int Cost { get; set; }
    int Power { get; set; }
    int ElapsedTime { get; set; }
    int Cooldown { get; set; }

    TargetType TargetType { get; set; }
    SkillCategory SkillCategory { get; set; }

    //relationship info
    Archetype? Archetype { get; set; }
    Monster? Monster { get; set; }

    void InitializeSkill(int level);
    SkillResolutionResult Activate(ITargetable caster, ITargetable? singleEnemy = null, List<ITargetable>? multipleEnemies = null);
    void UpdateElapsedTime();
    void Reset();
    Skill Clone();
}