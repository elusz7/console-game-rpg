using System.ComponentModel.DataAnnotations.Schema;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.Combat.Messages;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters.Behaviors;
using ConsoleGameEntities.Models.Monsters.Strategies;
using ConsoleGameEntities.Models.Rooms;
using ConsoleGameEntities.Models.Skills;
using Microsoft.Extensions.Logging;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGameEntities.Models.Monsters;

public class Monster(IRandomProvider randomProvider) : IMonster, IDamageResolverConfigurable
{
    protected readonly IRandomProvider Random = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));

    private readonly MonsterCombatBehavior _combat = new(randomProvider);
    private MonsterStatGenerator? _statGenerator;
    private readonly ActionLogger _actionLogger = new();

    public Monster() : this(new RandomProvider())
    {
    }

    #region Persisted Properties

    public int Id { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public int Level { get; set; }
    public ThreatLevel ThreatLevel { get; set; }
    public string MonsterType { get; set; }
    public MythosType Mythos { get; set; }
    public CreatureFamily CreatureFamily { get; set; }
    public DamageType DamageType { get; set; }
    public bool IsCore { get; set; }

    #endregion

    #region Persisted Relationships

    public virtual List<Skill> Skills { get; set; } = [];

    public int? RoomId { get; set; }
    public virtual Room? Room { get; set; }

    public virtual Item? Treasure { get; set; }

    #endregion

    #region Runtime Combat Properties

    [NotMapped] public int CurrentHealth { get; set; }
    [NotMapped] public int MaxHealth { get; set; }

    [NotMapped] public decimal AttackPower { get; set; }
    [NotMapped] public decimal DefensePower { get; set; }
    [NotMapped] public decimal Resistance { get; set; }
    [NotMapped] public decimal AggressionLevel { get; set; }

    [NotMapped] public virtual decimal DodgeChance { get; set; } = 0.01M;

    [NotMapped] public ActiveEffectManager ActiveEffectManager { get; } = new();
    [NotMapped] public IReadOnlyDictionary<long, string> ActionItems => _actionLogger.ActionItems;

    #endregion

    #region Runtime Elemental Properties

    [NotMapped] public ElementType Affinity { get; set; }
    [NotMapped] public ElementType? AttackElement { get; set; }
    [NotMapped] public int? ElementalPower { get; set; }
    [NotMapped] public ElementType? Vulnerability { get; set; }
    [NotMapped] public ElementType? Resilience { get; set; }

    #endregion

    #region Runtime Encounter Properties

    [NotMapped] public bool TreasureLooted { get; set; }
    [NotMapped] public bool IngredientsLooted { get; set; }

    [NotMapped] public MonsterBehaviorType BehaviorType { get; set; }
    [NotMapped] public IMonsterStrategy Strategy { get; set; }

    #endregion

    #region Statistics

    public decimal GetBaseStat(StatType stat) => MonsterStatCalculator.GetBaseStat(this, stat);

    public virtual decimal GetStat(StatType stat) => MonsterStatCalculator.GetStat(this, stat);

    public decimal GetEffectiveOffensiveStat(DamageType damageType) => MonsterStatCalculator.GetEffectiveOffensiveStat(this, damageType);

    public decimal GetEffectiveDodgeChance() => MonsterStatCalculator.GetEffectiveDodgeChance(this);

    public MonsterDamageModifiers GetDamageModifiers() => MonsterStatCalculator.GetDamageModifiers(this);

    #endregion

    #region Combat

    public void ConfigureDamageResolver(ILogger<DamageResolver> logger) => _combat.ConfigureDamageResolver(logger);

    public virtual AttackResolutionResult Attack(IPlayer target, IReadOnlyList<IMonster> allies)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(allies);

        var context = new MonsterCombatContext(this, target, allies);

        return Strategy.ExecuteAttack(context);
    }

    public AttackResolutionResult MakeBasicAttack(IPlayer target, decimal multiplier = 1.0M)
        => MonsterCombatBehavior.MakeBasicAttack(this, target, ApplyStatusEffect, multiplier);

    public AttackDamage CreateBasicAttackDamage(decimal multiplier = 1.0M)
        => MonsterCombatBehavior.CreateBasicAttackDamage(this, multiplier);

    public virtual AttackResolutionResult TakeDamage(AttackDamage attack)
    {
        var result = _combat.TakeDamage(this, attack);

        if (result.TargetDied)
            HandleDeath();

        return result;
    }

    protected virtual void HandleDeath()
    {
        AddActionItem(CombatActionMessages.MonsterDies(Name));
    }

    public virtual DoTEffectResult ApplyElementalDamage(decimal damage, ElementType element)
        => MonsterCombatBehavior.ApplyElementalDamage(this, damage, element);

    public virtual void Heal(decimal  regainedHealth) => MonsterCombatBehavior.Heal(this, regainedHealth);

    public virtual bool MoreMartialDamageTaken() => _combat.MoreMartialDamageTaken();

    #endregion

    #region Elemental Effects

    protected virtual bool ApplyStatusEffect() => _combat.ApplyStatusEffect(this);

    internal bool ApplyElementalStatusEffect(double roll)
        => MonsterCombatBehavior.ApplyElementalStatusEffect(this, roll);

    #endregion

    #region Strategy Management

    public static IMonsterStrategy GetStrategyFor(MonsterBehaviorType behavior, IMonsterSkillSelector skillSelector)
    {
        ArgumentNullException.ThrowIfNull(skillSelector);

        return behavior switch
        {
            MonsterBehaviorType.Berserker => new BerserkerStrategy(skillSelector),
            MonsterBehaviorType.Cautious => new CautiousStrategy(skillSelector),
            MonsterBehaviorType.Defensive => new DefensiveStrategy(skillSelector),
            MonsterBehaviorType.Offensive => new OffensiveStrategy(skillSelector),
            MonsterBehaviorType.Cunning => new CunningStrategy(skillSelector),
            MonsterBehaviorType.Guardian => new GuardianStrategy(skillSelector),
            MonsterBehaviorType.Assassin => new AssassinStrategy(skillSelector),
            MonsterBehaviorType.Disruptor => new DisruptorStrategy(skillSelector),
            MonsterBehaviorType.Commander => new CommanderStrategy(skillSelector),
            MonsterBehaviorType.Tactician => new TacticianStrategy(skillSelector),
            _ => new DefaultStrategy(skillSelector)
        };
    }

    public virtual void SetStrategy(MonsterBehaviorType behavior, IMonsterSkillSelector skillSelector)
    {
        var strategy = GetStrategyFor(behavior, skillSelector);

        BehaviorType = behavior;
        Strategy = strategy;
    }

    #endregion

    #region Stat Generation

    public virtual void SetLevel(int newLevel, MonsterScalingProfile profile)
        => (_statGenerator ??= new MonsterStatGenerator(Random)).SetLevel(this, newLevel, profile);

    #endregion

    #region Loot Management

    public Item? Loot()
    {
        if (Treasure == null)
            return null;

        var loot = Treasure;

        loot.MonsterId = null;
        loot.Monster = null;
        Treasure = null;

        return loot;
    }

    public void SetLoot(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);

        item.MonsterId = Id;
        item.Monster = this;
        Treasure = item;
    }

    #endregion

    #region Action Logging

    public void ClearActionItems() => _actionLogger.Clear();

    public void AddActionItem(string action) => _actionLogger.Log(action);

    public void AddActionItem(Skill skill)
    {
        ArgumentNullException.ThrowIfNull(skill);

        _actionLogger.Log(CombatActionMessages.MonsterUsesSkill(Name, skill.Name));
    }

    #endregion
}