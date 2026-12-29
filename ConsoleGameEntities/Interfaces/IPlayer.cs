using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Entities;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using ConsoleGameEntities.Models.Items;

namespace ConsoleGameEntities.Interfaces;

public interface IPlayer : ITargetable
{
    int Id { get; set; }
    string Name { get; set; }
    int CurrentHealth { get; set; }
    int MaxHealth { get; set; }
    int Level { get; set; }
    Inventory Inventory { get; set; }
    Archetype Archetype { get; set; }
    AttackResolutionResult Attack(ITargetable target);
    void Equip(Item item);
    void Unequip(Item item);
    void LevelUp();
    
    Room? CurrentRoom { get; set; }

    PlayerDamageModifiers GetDamageModifiers(ElementType? element);
}