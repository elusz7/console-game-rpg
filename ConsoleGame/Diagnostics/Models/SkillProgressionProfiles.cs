using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

public readonly record struct SkillProgressionKey(string Archetype, GearProfile Gear, string Skill, string Kind,
    int Unlock, int Power, int Cost, int Cooldown, TargetType Target, string Detail, ThreatLevel Threat, int Enemies, int MissingPercent);

public readonly record struct SkillStackingKey(string Archetype, GearProfile Gear, string First, string Second, StatType Stat,
    SupportEffectType Effect, ThreatLevel Threat);

public enum SkillProbeOutcome { Activated, NoApplicableTarget, Suppressed }
