using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

public static class ArchetypeProgressionSettings
{
    public const int SUSTAINED_ROUNDS = 200;
    public const int WARMUP_TURNS = 20;
    public const int BURST_BEAM_WIDTH = 24;
    public const decimal EPSILON = 0.000001M;

    public static readonly int[] TargetCounts = [1, 2, 3, 4];
    public static readonly int[] EncounterDurations = [5, 10, 20, 40, SUSTAINED_ROUNDS];
    public static readonly RotationStrategy[] Strategies = Enum.GetValues<RotationStrategy>();
}
