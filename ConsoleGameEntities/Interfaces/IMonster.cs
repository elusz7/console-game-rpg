using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Interfaces;

public interface IMonster : ITargetable, ILootable, IElemental
{
    int Id { get; set; }
    string Name { get; set; }
    string Description { get; set; }
    int Level { get; set; }
    int CurrentHealth { get; set; }
    int MaxHealth { get; set; }
    string MonsterType { get; set; }
    bool IsCore {get; set;}

    decimal AggressionLevel { get; set; } //same as speed for player
    decimal DefensePower { get; set; } //defense power of monster
    decimal AttackPower { get; set; } //attack power of monster
    decimal Resistance { get; set; } //resistance to damage
    
    DamageType DamageType { get; set; }
    ThreatLevel ThreatLevel { get; set; }
    MonsterBehaviorType BehaviorType { get; }

    List<Skill> Skills { get; set; }
    Item? Treasure { get; set; }
    Room? Room { get; set; }

    AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies);
    
    Item? Loot();
    void SetLoot(Item item);

    AttackDamage CreateBasicAttackDamage(decimal multiplier = 1.0M);
    AttackResolutionResult MakeBasicAttack(IPlayer target, decimal multiplier = 1.0M);
    bool MoreMartialDamageTaken();
}