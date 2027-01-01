using ConsoleGameEntities.Models.Monsters;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Rules;

public static class MonsterDefinitionRules
{
    public static Monster Create(ThreatLevel threatLevel)
    {
        Monster monster = threatLevel switch
        {
            ThreatLevel.Low or ThreatLevel.Medium or ThreatLevel.High => new Monster(),
            ThreatLevel.Elite => new EliteMonster(),
            ThreatLevel.Boss => new BossMonster(),
            _ => throw new ArgumentOutOfRangeException(nameof(threatLevel))
        };

        monster.ThreatLevel = threatLevel;
        monster.MonsterType = GetDiscriminator(monster);
        return monster;
    }

    // Type patterns also support EF Core lazy-loading proxies.
    public static string GetDiscriminator(Monster monster) => monster switch
    {
        BossMonster => nameof(BossMonster),
        EliteMonster => nameof(EliteMonster),
        Monster => nameof(Monster),
        _ => throw new ArgumentNullException(nameof(monster))
    };

    public static bool SupportsThreatLevel(Monster monster, ThreatLevel threatLevel) => monster switch
    {
        BossMonster => threatLevel == ThreatLevel.Boss,
        EliteMonster => threatLevel == ThreatLevel.Elite,
        Monster => threatLevel is ThreatLevel.Low or ThreatLevel.Medium or ThreatLevel.High,
        _ => false
    };

    public static void ValidateForPersistence(Monster monster)
    {
        ArgumentNullException.ThrowIfNull(monster);
        if (!SupportsThreatLevel(monster, monster.ThreatLevel))
            throw new InvalidOperationException("Monster threat level must match its concrete entity type.");

        var discriminator = GetDiscriminator(monster);
        if (!string.IsNullOrEmpty(monster.MonsterType) && monster.MonsterType != discriminator)
            throw new InvalidOperationException("The monster discriminator does not match its concrete entity type.");
    }
}
