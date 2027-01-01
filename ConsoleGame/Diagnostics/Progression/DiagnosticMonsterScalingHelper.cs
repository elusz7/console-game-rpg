using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.PlayableCharacters;

namespace ConsoleGame.Diagnostics.Progression;

public static class DiagnosticMonsterScalingHelper
{
    public static MonsterScalingProfile CreateReferenceProfile(IEnumerable<Archetype> archetypes, int level)
    {
        return MonsterScalingProfileHelper.FromArchetypeTemplates(archetypes, level);
    }
}