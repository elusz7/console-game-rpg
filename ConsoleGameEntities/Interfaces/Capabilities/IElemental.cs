using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Interfaces.Capabilities;

public interface IElemental
{
    ElementType Affinity { get; set; } //used for ingredient drop calculations
    ElementType? AttackElement { get; set; } //what element they attack with/ingredient drop
    int? ElementalPower { get; set; } //how much elemental damage they deal
    ElementType? Vulnerability { get; set; } //what element they take more damage from
    ElementType? Resilience { get; set; } //what element they take less damage from
}