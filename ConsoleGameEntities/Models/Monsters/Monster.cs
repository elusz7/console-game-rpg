using System.ComponentModel.DataAnnotations.Schema;
using ConsoleGameEntities.Exceptions;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Skills;
using ConsoleGameEntities.Models.Entities;
using ConsoleGameEntities.Models.Monsters.Strategies;
using static ConsoleGameEntities.Models.Entities.ModelEnums;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using Microsoft.Extensions.Logging;

namespace ConsoleGameEntities.Models.Monsters;

public class Monster(IRandomProvider randomProvider) : IMonster, IDamageResolverConfigurable
{
    [NotMapped] public ActiveEffectManager ActiveEffectManager { get; } = new();
    private readonly IRandomProvider _random = randomProvider ?? throw new ArgumentNullException(nameof(randomProvider));
    [NotMapped] private DamageResolver _damageResolver = new(randomProvider);
    [NotMapped] public Dictionary<long, string> ActionItems { get; } = new();
    public int Id { get; set; }
    public string Name { get; set; }
    public string Description { get; set; }
    public int Level { get; set; }
    [NotMapped] public int CurrentHealth { get; set; }

    public int MaxHealth { get; set; }
    public ThreatLevel ThreatLevel { get; set; }
    public int AggressionLevel { get; set; }
    [NotMapped] public virtual double DodgeChance { get; set; } = 0.01;
    public string MonsterType { get; set; }
    public bool IsCore { get; set; }

    public ElementType? Affinity { get; set; }
    public ElementType? AttackElement { get; set; }
    public int? ElementalPower { get; set; }
    public ElementType? Vulnerability { get; set; }
    public ElementType? Resilience { get; set; }

    [NotMapped] public bool TreasureLooted { get; set; }
    [NotMapped] public bool IngredientsLooted { get; set; }

    public virtual List<Skill> Skills { get; set; } = [];
    public int? RoomId { get; set; }
    public virtual Room? Room { get; set; }
    public virtual Item? Treasure { get; set; }
    public int DefensePower { get; set; }
    public int AttackPower { get; set; } //base damage for all types
    public DamageType DamageType { get; set; }
    public int Resistance { get; set; }
    [NotMapped] public virtual IMonsterStrategy Strategy { get; set; }

    [NotMapped] private readonly Dictionary<DamageType, int> _damageRecord = new()
    {
        { DamageType.Martial, 0 },
        { DamageType.Magical, 0 }
    };

    public Monster() : this(new RandomProvider())
    {
        
    }
    
    public void ConfigureDamageResolver(ILogger<DamageResolver> logger)
    {
        ArgumentNullException.ThrowIfNull(logger);

        _damageResolver = new DamageResolver(_random, logger);
    }

    public virtual bool MoreMartialDamageTaken() => _damageRecord[DamageType.Martial] > _damageRecord[DamageType.Magical];

    public virtual AttackResolutionResult Attack(IPlayer target)
    {
        return Strategy.ExecuteAttack(this, target);
    }

    public AttackResolutionResult MakeBasicAttack(IPlayer target, double multiplier = 1.0)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (double.IsNaN(multiplier) ||
            double.IsInfinity(multiplier) ||
            multiplier < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(multiplier));
        }
        
        var damage = GetEffectiveDamage(multiplier);

        if (damage.StandardDamage > 0)
        {
            AddActionItem(
                $"{Name} attacks for {damage.StandardDamage} {DamageType} damage!");
        }

        if (damage.ElementalDamage > 0)
        {
            AddActionItem(
                $"{Name} attacks for {damage.ElementalDamage} {AttackElement} damage!");
        }

        var attack = new AttackDamage(
            damage.StandardDamage,
            DamageType,
            damage.ElementalDamage,
            damage.ElementalDamage > 0 ? AttackElement : null);

        var result = target.TakeDamage(attack);

        if (result is { IsDodged: false, FinalElementalDamage: > 0 })
        {
            if (ApplyStatusEffect())
            {
                RegisterElementalStatusEffect(target);
            }

            RegisterElementalDoTEffect(target);
        }

        return result;
    }

    private void RegisterElementalStatusEffect(IPlayer target)
    {
        var statusDuration = ThreatLevel switch
        {
            ThreatLevel.Medium => 2,
            ThreatLevel.High => 3,
            ThreatLevel.Elite => 4,
            ThreatLevel.Boss => 6,
            _ => 0 //by now, threat level should be clearly defined, so this is just a throwaway value
        };

        var statusPower = ThreatLevel switch
        {
            ThreatLevel.Medium => 3,
            ThreatLevel.High => 4,
            ThreatLevel.Elite => 5,
            ThreatLevel.Boss => 7,
            _ => 0 //by now, threat level should be clearly defined, so this is just a throwaway value
        };

        var statusEffect = new ActiveEffect(ActiveEffectType.ElementalStatus,
            new ElementalStatusEffectKey(GetStatusEffectType(AttackElement!.Value)), statusPower,
            statusDuration, sourceCaster: this);

        var statusResult = target.ActiveEffectManager.Register(statusEffect);

        if (statusResult.Registration == RegistrationStatus.Registered)
        {
            AddActionItem($"Primordial {GetStatusEffectType(AttackElement.Value)} energy saps your strength after the attack.");
        }
        else if (statusResult.Registration == RegistrationStatus.Strengthened)
        {
            AddActionItem($"The primordial {GetStatusEffectType(AttackElement.Value)} energy sapping your strength surges with power");
        }
    }

    private void RegisterElementalDoTEffect(IPlayer target)
    {
        var dotPower = (int)Math.Max(1L, ((long)ElementalPower!.Value + 3) / 4);

        var elementalDoTEffect = new ActiveEffect(ActiveEffectType.ElementalDamageOverTime,
            new ElementalDamageOverTimeEffectKey(AttackElement!.Value), dotPower, 3, sourceCaster: this);

        var dotResult = target.ActiveEffectManager.Register(elementalDoTEffect);
        if (dotResult.Registration == RegistrationStatus.Registered)
        {
            AddActionItem($"Primordial {GetElementDotType(AttackElement.Value)} energy lingers after the attack.");
        }
        else if (dotResult.Registration == RegistrationStatus.Strengthened)
        {
            AddActionItem($"The primordial {GetElementDotType(AttackElement.Value)} energy clinging to you surges with power");
        }
    }
    
    private (int StandardDamage, int ElementalDamage) GetEffectiveDamage(double multiplier = 1.0)
    {
        var scaledDamage = Math.Round(
            GetStat(StatType.Attack) * multiplier,
            MidpointRounding.AwayFromZero);

        if (scaledDamage > int.MaxValue)
            throw new OverflowException("Monster attack damage exceeds the supported range.");

        var standardDamage = (int)scaledDamage;

        var corruptedModifier = ActiveEffectManager.GetOutgoingDamageDecrease();

        var effectiveStandardDamage = (int)Math.Clamp(
            (long)standardDamage - corruptedModifier,
            0L,
            int.MaxValue);

        var effectiveElementalDamage = (int)Math.Clamp(
            (long)(ElementalPower ?? 0) - corruptedModifier,
            0L,
            int.MaxValue);

        if (effectiveStandardDamage == 0 && effectiveElementalDamage == 0)
        {
            throw new AttackException($"{Name}'s attack has been completely suppressed!");
        }

        return (effectiveStandardDamage, effectiveElementalDamage);
    }

    public virtual DoTEffectResult ApplyElementalDamage(int damage, ElementType element)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(damage);

        long actualDamage = damage;

        if (Resilience != null && element == Resilience)
        {
            actualDamage = 0;
        }
        else if (Vulnerability != null && element == Vulnerability)
        {
            actualDamage = (long)Math.Round(
                damage * 1.5,
                MidpointRounding.AwayFromZero);
        }

        // DoTEffectResult expects int damage.
        var finalDamage = (int)Math.Min(int.MaxValue, actualDamage);

        // Prevent health subtraction from overflowing.
        CurrentHealth = (int)Math.Max(
            int.MinValue,
            (long)CurrentHealth - finalDamage);

        var died = CurrentHealth <= 0;

        AddActionItem(finalDamage > 0
            ? $"A {GetElementDotType(element)} hits {Name} for {finalDamage}!"
            : $"{Name} resists the {GetElementDotType(element)} effect!");

        return new DoTEffectResult(damage, finalDamage, element, died);
    }
    
    protected virtual bool ApplyStatusEffect()
    {
        return ApplyElementalStatusEffect(_random.NextDouble());
    }

    internal bool ApplyElementalStatusEffect(double roll)
    {
        if (double.IsNaN(roll) || roll < 0.0 || roll >= 1.0)
            throw new ArgumentOutOfRangeException(nameof(roll));

        var chance = ThreatLevel switch
        {
            ThreatLevel.Low => 0.0,
            ThreatLevel.Medium => 5.0,
            ThreatLevel.High => 10.0,
            ThreatLevel.Elite => 20.0,
            ThreatLevel.Boss => 30.0,
            _ => throw new AttackException("Invalid Threat Level for monster")
        };

        return roll < chance / 100.0;
    }

    public static IMonsterStrategy GetStrategyFor(MonsterBehaviorType behavior, IMonsterSkillSelector skillSelector)
    {
        return behavior switch
        {
            MonsterBehaviorType.Berserker => new BerserkerStrategy(skillSelector),
            MonsterBehaviorType.Cautious => new CautiousStrategy(skillSelector),
            MonsterBehaviorType.Defensive => new DefensiveStrategy(skillSelector),
            MonsterBehaviorType.Offensive => new OffensiveStrategy(skillSelector),
            MonsterBehaviorType.Cunning => new CunningStrategy(skillSelector),
            _ => new DefaultStrategy(skillSelector)
        };
    }

    public virtual void SetLevel(int newLevel)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(newLevel);

        if (Level != newLevel)
        {
            int attackMin, attackMax;
            int defenseMin, defenseMax;
            int resistMin, resistMax;
            int healthMin, healthMax;
            int speedMin, speedMax;

            checked
            {
                switch (ThreatLevel)
                {
                    case ThreatLevel.Medium:
                        attackMin = newLevel * 3;
                        attackMax = newLevel * 6;
                        defenseMin = newLevel * 2;
                        defenseMax = newLevel * 4;
                        resistMin = newLevel * 2;
                        resistMax = newLevel * 4;
                        healthMin = newLevel * 8;
                        healthMax = newLevel * 12;
                        speedMin = 2;
                        speedMax = 4;
                        break;

                    case ThreatLevel.High:
                        attackMin = newLevel * 5;
                        attackMax = newLevel * 8;
                        defenseMin = newLevel * 3;
                        defenseMax = newLevel * 6;
                        resistMin = newLevel * 3;
                        resistMax = newLevel * 6;
                        healthMin = newLevel * 12;
                        healthMax = newLevel * 18;
                        speedMin = 3;
                        speedMax = 6;
                        break;

                    case ThreatLevel.Elite:
                        attackMin = newLevel * 6;
                        attackMax = newLevel * 10;
                        defenseMin = newLevel * 4;
                        defenseMax = newLevel * 7;
                        resistMin = newLevel * 4;
                        resistMax = newLevel * 7;
                        healthMin = newLevel * 18;
                        healthMax = newLevel * 25;
                        speedMin = 4;
                        speedMax = 7;
                        break;

                    case ThreatLevel.Boss:
                        attackMin = newLevel * 8;
                        attackMax = newLevel * 12;
                        defenseMin = newLevel * 5;
                        defenseMax = newLevel * 9;
                        resistMin = newLevel * 5;
                        resistMax = newLevel * 9;
                        healthMin = newLevel * 25;
                        healthMax = newLevel * 35;
                        speedMin = 5;
                        speedMax = 9;
                        break;

                    default:
                        attackMin = newLevel * 2;
                        attackMax = newLevel * 4;
                        defenseMin = newLevel;
                        defenseMax = newLevel * 2;
                        resistMin = newLevel;
                        resistMax = newLevel * 2;
                        healthMin = newLevel * 5;
                        healthMax = newLevel * 8;
                        speedMin = 1;
                        speedMax = 3;
                        break;
                }

                // Validate inclusive upper bounds before rolling.
                attackMax = checked(attackMax + 1);
                defenseMax = checked(defenseMax + 1);
                resistMax = checked(resistMax + 1);
                healthMax = checked(healthMax + 1);
                speedMax = checked(speedMax + 1);
            }

            // Generate all stats before modifying the monster.
            var newAttack = _random.Next(attackMin, attackMax);
            var newDefense = _random.Next(defenseMin, defenseMax);
            var newResistance = _random.Next(resistMin, resistMax);
            var newSpeed = _random.Next(speedMin, speedMax);
            var newMaxHealth = _random.Next(healthMin, healthMax);

            // All calculations succeeded. Apply the changes.
            Level = newLevel;
            AttackPower = newAttack;
            DefensePower = newDefense;
            Resistance = newResistance;
            AggressionLevel = newSpeed;
            MaxHealth = newMaxHealth;
        }

        // Preserve existing behavior even if the level hasn't changed.
        CurrentHealth = MaxHealth;
        DodgeChance = 0.002 * newLevel;
    }

    public virtual AttackResolutionResult TakeDamage(AttackDamage attack)
    {
        var modifiers = new MonsterDamageModifiers(
            GetStat(StatType.Defense),
            GetStat(StatType.Resistance),
            Resilience,
            Vulnerability
        );

        var blindedBonus = CalculateBlindedBonus(
            attack.StandardDamage,
            attack.ElementalDamage);

        // Prevent overflow when applying Blinded damage bonuses.
        var updatedAttack = attack with
        {
            StandardDamage = checked(
                attack.StandardDamage + blindedBonus.StandardBonus),

            ElementalDamage = checked(
                attack.ElementalDamage + blindedBonus.ElementalBonus)
        };

        var result = _damageResolver.ResolveMonsterDamage(
            updatedAttack,
            modifiers,
            DodgeChance + (GetStat(StatType.Speed) * 0.01));

        if (result.IsDodged)
        {
            AddActionItem($"{Name} dodged the attack and took no damage!");
            return result;
        }

        // Calculate damage safely before modifying health.
        var totalDamage =
            (long)result.FinalStandardDamage +
            result.FinalElementalDamage;

        var newHealth = (int)Math.Max(
            int.MinValue,
            (long)CurrentHealth - totalDamage);

        // Calculate damage record changes before modifying state.
        var damageType = result.StandardDamageType;

        int? newDamageCount = damageType switch
        {
            DamageType.Martial => checked(
                _damageRecord[DamageType.Martial] + 1),

            DamageType.Magical => checked(
                _damageRecord[DamageType.Magical] + 1),

            _ => null
        };

        // All calculations succeeded. Apply changes.
        if (newDamageCount.HasValue)
        {
            _damageRecord[damageType] = newDamageCount.Value;
        }

        // Preserve combat messages.
        AddActionItem(
            $"{Name} takes {result.FinalStandardDamage} damage!");

        if (result.FinalElementalDamage != 0)
        {
            AddActionItem(
                $"{Name} takes {result.FinalElementalDamage} " +
                $"{result.Element} damage!");
        }

        if (result.IncomingElementalDamage != 0 &&
            result.FinalElementalDamage == 0)
        {
            AddActionItem(
                $"{Name} shrugs off the {result.Element} damage!");
        }

        CurrentHealth = newHealth;

        if (CurrentHealth <= 0)
        {
            AddActionItem($"{Name} is now dead.");
            return result with { TargetDied = true };
        }

        return result;
    }

    private (int StandardBonus, int ElementalBonus) CalculateBlindedBonus(int standardDamage, int elementalDamage)
    {
        var blindedBonus = ActiveEffectManager.GetIncomingDamageIncrease();

        var standardBlindedBonus = 0;
        var elementalBlindedBonus = 0;

        var hasStandardDamage = standardDamage > 0;
        var hasElementalDamage = elementalDamage > 0;

        if (hasStandardDamage && hasElementalDamage)
        {
            standardBlindedBonus = (int)(((long)blindedBonus + 1) / 2);
            elementalBlindedBonus = blindedBonus / 2;
        }
        else if (hasStandardDamage)
        {
            standardBlindedBonus = blindedBonus;
        }
        else if (hasElementalDamage)
        {
            elementalBlindedBonus = blindedBonus;
        }

        return (standardBlindedBonus, elementalBlindedBonus);
    }

    public virtual void Heal(int regainedHealth)
    {
        if (regainedHealth < 0)
            throw new ArgumentOutOfRangeException(
                nameof(regainedHealth),
                "Healing amount cannot be negative.");

        var frozenReduction = ActiveEffectManager.GetHealingReduction();
        
        var actualHealing = Math.Max(
            0L,
            (long)regainedHealth - frozenReduction);

        var availableHealth = Math.Max(
            0L,
            (long)MaxHealth - CurrentHealth);

        var healedAmount = Math.Min(actualHealing, availableHealth);

        CurrentHealth = (int)Math.Min(
            int.MaxValue,
            (long)CurrentHealth + healedAmount);

        AddActionItem($"{Name} heals for {healedAmount} health!");
    }

    public virtual int GetStat(StatType stat)
    {
        static int ApplyModifier(int baseStat, long modifier)
        {
            return (int)Math.Clamp((long)baseStat + modifier, 0L, int.MaxValue);
        }

        // Health doesn't require damage type validation.
        if (stat == StatType.Health)
            return CurrentHealth;

        var damageBoost = DamageType switch
        {
            DamageType.Martial => ActiveEffectManager.GetStatModifier(StatType.Attack),
            DamageType.Magical => ActiveEffectManager.GetStatModifier(StatType.Magic),
            DamageType.Hybrid => (long)Math.Round(
                ((long)ActiveEffectManager.GetStatModifier(StatType.Attack) + 
                 ActiveEffectManager.GetStatModifier(StatType.Magic)) / 2.0, 
                MidpointRounding.ToEven),
            _ => throw new InvalidDataException(
                "Damage Type not properly mapped to an enum")
        };

        return stat switch
        {
            StatType.Defense => ApplyModifier(DefensePower, ActiveEffectManager.GetStatModifier(StatType.Defense)),
            StatType.Speed => ApplyModifier(AggressionLevel, ActiveEffectManager.GetStatModifier(StatType.Speed)),
            StatType.Attack or StatType.Magic => ApplyModifier(AttackPower, damageBoost),
            StatType.Resistance => ApplyModifier(Resistance, ActiveEffectManager.GetStatModifier(StatType.Resistance)),
            _ => throw new StatTypeException("Monster Get Stat")
        };
    }

    public void ClearActionItems()
    {
        ActionItems.Clear();
    }

    public void AddActionItem(string action)
    {
        long key = DateTime.Now.Ticks;
        while (ActionItems.ContainsKey(key)) key++;

        ActionItems.Add(key, action);
    }

    public void AddActionItem(Skill skill)
    {
        long key = DateTime.Now.Ticks;
        while (ActionItems.ContainsKey(key)) key++;

        ActionItems.Add(key, $"{Name} uses {skill.Name}!");
    }

    public Item? Loot()
    {
        if (Treasure == null)
            return null;

        var loot = Treasure;

        loot.MonsterId = null; // Remove the item from the monster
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
}