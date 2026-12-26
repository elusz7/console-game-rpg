using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Skills;

namespace ConsoleGameEntities.Models.Combat;

public sealed record SupportSkillSelection(
    SupportSkill Skill,
    IReadOnlyList<ITargetable> Targets,
    decimal EstimatedBenefit);