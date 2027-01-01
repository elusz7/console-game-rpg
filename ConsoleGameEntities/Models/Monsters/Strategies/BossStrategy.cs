using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.PlayableCharacters;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters.Strategies;

public class BossStrategy(IMonsterSkillSelector skillSelector, IRandomProvider randomProvider) : DefaultStrategy(skillSelector)
{
    private readonly IRandomProvider _random = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    protected override decimal BasicAttackMultiplier => 1.0M;

    private static readonly StatType[] SupportStats =
    [
        .. Enum.GetValues<StatType>()
            .Where(stat => stat != StatType.Health)
    ];

    public BossStrategy(IMonsterSkillSelector skillSelector) : this(skillSelector, new RandomProvider())
    {
    }

    public override AttackResolutionResult ExecuteAttack(MonsterCombatContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var monster = context.Caster;
        var target = context.Target;

        ArgumentNullException.ThrowIfNull(monster);
        ArgumentNullException.ThrowIfNull(target);

        var bossSkill = SkillSelector.GetStrongestBossSkill(monster, target);

        if (bossSkill is { IsReady: true })
            return ExecuteDamageSkill(bossSkill, monster, target);

        var ultimateSkill = SkillSelector.GetUltimateSkill(monster, target);

        if (ultimateSkill is { IsReady: true })
            return ExecuteDamageSkill(ultimateSkill, monster, target);

        return TryHeal(monster, target, 0.30M)
               ?? TryAllyHeal(context, 0.60M)
               ?? TryRandomSupport(context)
               ?? TryDamageSkill(monster, target)
               ?? TryHeal(monster, target, 0.65M)
               ?? monster.MakeBasicAttack(target, GetBasicAttackMultiplier(monster));
    }

    private AttackResolutionResult? TryRandomSupport(MonsterCombatContext context)
    {
        var monster = context.Caster;
        var target = context.Target;

        var candidates = new List<SupportSkillSelection>();

        foreach (var stat in SupportStats)
        {
            var buff = SkillSelector.GetBuffSkill(monster, stat);

            if (buff != null)
                candidates.Add(new SupportSkillSelection(buff, [monster], 0));

            var debuff = SkillSelector.GetDebuffSkill(monster, target, stat);

            if (debuff != null)
                candidates.Add(new SupportSkillSelection(debuff, [target], 0));

            var allyBuff = SkillSelector.GetAllyBuffSkill(context, stat);

            if (allyBuff != null)
                candidates.Add(allyBuff);
        }

        if (candidates.Count == 0)
            return null;

        var selection = candidates[_random.Next(candidates.Count)];

        return selection.Skill.TargetType switch
        {
            TargetType.Self or TargetType.SingleEnemy => ExecuteSupportSkill(selection.Skill, monster, target),

            TargetType.SingleAlly or TargetType.AllAllies => ExecuteAllySupportSkill(selection, context),

            _ => throw new InvalidOperationException("Unsupported boss support target.")
        };
    }
}