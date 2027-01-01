using ConsoleGame.GameDao.Interfaces;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.PlayableCharacters;

namespace ConsoleGame.Services;

public class MonsterScalingProfileService(IArchetypeDao archetypeDao, MonsterScalingOptions options) : IMonsterScalingProfileService
{
    private readonly IArchetypeDao _archetypeDao = archetypeDao ?? throw new ArgumentNullException(nameof(archetypeDao));
    private readonly MonsterScalingOptions _options = ValidateOptions(options);

    private static MonsterScalingOptions ValidateOptions(MonsterScalingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        options.Validate();

        return options;
    }

    public MonsterScalingProfile CreateProfile(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);

        return CreateProfileAtLevel(player, player.Level);
    }

    public MonsterScalingProfile CreateProfileAtLevel(Player player, int targetLevel)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetLevel);

        var individual = MonsterScalingProfileHelper.FromPlayerAtLevel(player, targetLevel);

        return NormalizeProfile(individual, targetLevel);
    }

    public MonsterScalingProfile CreateProfileFromTemplate(Archetype archetype, int targetLevel)
    {
        ArgumentNullException.ThrowIfNull(archetype);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetLevel);

        var individual = MonsterScalingProfileHelper.FromArchetypeTemplate(archetype, targetLevel);

        return NormalizeProfile(individual, targetLevel);
    }

    public MonsterScalingProfile CreateSharedProfile(int targetLevel)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetLevel);

        var archetypes = _archetypeDao.GetAllArchetypes();

        return MonsterScalingProfileHelper.FromArchetypeTemplates(archetypes, targetLevel);
    }

    private MonsterScalingProfile NormalizeProfile(MonsterScalingProfile individual, int targetLevel)
    {
        // Preserve original scaling without requiring a database query.
        if (_options.ArchetypeWeight == 1.0M)
            return individual;

        var shared = CreateSharedProfile(targetLevel);

        return MonsterScalingProfileNormalizer.Normalize(individual, shared, _options.ArchetypeWeight);
    }
}