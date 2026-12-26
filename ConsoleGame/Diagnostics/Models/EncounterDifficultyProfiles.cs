using static ConsoleGameEntities.Models.Entities.ModelEnums;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;

namespace ConsoleGame.Diagnostics.Models;

public enum EncounterSupplyProfile { None, Limited, Stocked }
public enum EncounterStartingCondition { Fresh, Depleted }
public readonly record struct EncounterConfiguration(string Archetype, GearProfile Gear, CombatPolicy Policy, EncounterSupplyProfile Supplies, EncounterStartingCondition Condition);
public readonly record struct EncounterGroup(string Source, ThreatLevel Threat, int Size, string Composition);
