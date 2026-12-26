using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Combat.ActiveEffects;

public class ActiveEffectManager
{
    private const decimal MaximumSupportBoostRatio = 1.00M;
    private const decimal MaximumSupportReductionRatio = 0.60M;

    private long _nextEffectId = 1;
    private readonly List<ActiveEffect> _activeEffects = [];
    private readonly IReadOnlyList<ActiveEffect> _readOnlyActiveEffects;

    public ActiveEffectManager()
    {
        _readOnlyActiveEffects = _activeEffects.AsReadOnly();
    }

    public IReadOnlyList<ActiveEffect> ActiveEffects => _readOnlyActiveEffects;

    public ActiveEffectRegisterResult Register(ActiveEffect effect)
    {
        ValidateEffect(effect);

        var existingEffect = GetByIdentityKey(effect.EffectIdentityKey);

        if (existingEffect != null && ReferenceEquals(existingEffect, effect))
        {
            return new ActiveEffectRegisterResult(existingEffect, RegistrationStatus.Retained);
        }

        if (effect.EffectId != 0)
            throw new InvalidOperationException(
                "An effect that has already been registered cannot be registered again.");

        if (existingEffect != null)
        {
            var status = UpdateEffect(existingEffect, effect);
            return new ActiveEffectRegisterResult(existingEffect, status);
        }

        var newStatus = AddNewEffect(effect);
        return new ActiveEffectRegisterResult(effect, newStatus);
    }

    public ActiveEffect? GetById(long effectId)
    {
        foreach (var effect in _activeEffects)
        {
            if (effect.EffectId == effectId)
                return effect;
        }

        return null;
    }

    public ActiveEffect? GetByIdentityKey(ActiveEffectIdentityKey identityKey)
    {
        ArgumentNullException.ThrowIfNull(identityKey);

        foreach (var effect in _activeEffects)
        {
            if (effect.EffectIdentityKey == identityKey)
                return effect;
        }

        return null;
    }

    public List<ActiveEffect> GetByType(ActiveEffectType type)
    {
        var results = new List<ActiveEffect>();

        foreach (var effect in _activeEffects)
        {
            if (effect.EffectType == type)
                results.Add(effect);
        }

        return results;
    }

    public List<ActiveEffect> GetBySourceSkill(ISkill source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var results = new List<ActiveEffect>();

        foreach (var effect in _activeEffects)
        {
            if (ReferenceEquals(effect.SourceSkill, source))
                results.Add(effect);
        }

        return results;
    }

    public bool HasEffectFromSkill(ISkill source)
    {
        ArgumentNullException.ThrowIfNull(source);

        foreach (var effect in _activeEffects)
        {
            if (ReferenceEquals(effect.SourceSkill, source))
                return true;
        }

        return false;
    }

    public ActiveEffectRemovalResult RemoveById(long effectId)
    {
        var effect = GetById(effectId);

        if (effect == null)
            return new ActiveEffectRemovalResult([]);

        _activeEffects.Remove(effect);

        return new ActiveEffectRemovalResult([effect]);
    }

    public ActiveEffectRemovalResult RemoveByIdentityKey(
        ActiveEffectIdentityKey identityKey)
    {
        var effect = GetByIdentityKey(identityKey);

        if (effect == null)
            return new ActiveEffectRemovalResult([]);

        _activeEffects.Remove(effect);

        return new ActiveEffectRemovalResult([effect]);
    }

    private static void ValidateEffect(ActiveEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);

        if (effect.Duration <= 0)
            throw new ArgumentOutOfRangeException(nameof(effect));

        if (effect.EffectIdentityKey is SupportSkillEffectKey supportKey &&
            !ReferenceEquals(supportKey.SourceSkill, effect.SourceSkill))
        {
            throw new ArgumentException(
                "The support skill identity must match the effect source skill.",
                nameof(effect));
        }
    }

    private static RegistrationStatus UpdateEffect(ActiveEffect existingEffect, ActiveEffect newEffect)
    {
        return existingEffect.EffectType switch
        {
            ActiveEffectType.ElementalStatus =>
                UpdateElementalEffect(existingEffect, newEffect, RegistrationStatus.Retained),

            ActiveEffectType.ElementalDamageOverTime =>
                UpdateElementalEffect(existingEffect, newEffect, RegistrationStatus.RejectedWeaker),

            ActiveEffectType.SupportStatModifier =>
                RegistrationStatus.RejectedDuplicate,

            _ => throw new ArgumentOutOfRangeException(nameof(existingEffect), "Effect Type is Invalid.")
        };
    }

    private RegistrationStatus AddNewEffect(ActiveEffect newEffect)
    {
        if (newEffect.EffectId != 0)
            throw new InvalidOperationException(
                "An effect that has already been registered cannot be registered again.");

        var nextId = checked(_nextEffectId + 1);

        newEffect.AssignEffectId(_nextEffectId);
        _activeEffects.Add(newEffect);

        _nextEffectId = nextId;

        return RegistrationStatus.Registered;
    }

    public ActiveEffectRemovalResult ClearBySource(ITargetable sourceCaster)
    {
        ArgumentNullException.ThrowIfNull(sourceCaster);

        return RemoveEffects(ae => ReferenceEquals(ae.SourceCaster, sourceCaster));
    }

    public ActiveEffectRemovalResult ClearBySource(ISkill sourceSkill)
    {
        ArgumentNullException.ThrowIfNull(sourceSkill);

        return RemoveEffects(ae => ReferenceEquals(ae.SourceSkill, sourceSkill));
    }

    public ActiveEffectRemovalResult ClearBySource(IRune sourceInstance)
    {
        ArgumentNullException.ThrowIfNull(sourceInstance);

        return RemoveEffects(ae => ReferenceEquals(ae.SourceRune, sourceInstance));
    }

    public ActiveEffectRemovalResult ClearSupportSkillEffectsBySourceCaster(ITargetable sourceCaster)
    {
        ArgumentNullException.ThrowIfNull(sourceCaster);

        return RemoveEffects(ae => ReferenceEquals(ae.SourceCaster, sourceCaster) &&
                                   ae.EffectType == ActiveEffectType.SupportStatModifier);
    }

    public ActiveEffectRemovalResult ClearAll()
    {
        var effectsToRemove = _activeEffects.ToList();

        _activeEffects.Clear();

        return new ActiveEffectRemovalResult(effectsToRemove);
    }

    public decimal GetStatModifier(StatType stat, decimal baseStat)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(baseStat);

        var supportModifier = GetSkillStatModifier(stat, baseStat);

        var elementalModifier = stat switch
        {
            StatType.Defense => GetElementalStatusModifier(ElementalStatusEffectType.Charred),
            StatType.Resistance => GetElementalStatusModifier(ElementalStatusEffectType.Shocked),
            StatType.Speed => GetElementalStatusModifier(ElementalStatusEffectType.Snared),
            _ => 0M
        };

        return supportModifier + elementalModifier;
    }

    private decimal GetSkillStatModifier(StatType statAffected, decimal baseStat)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(baseStat);

        if (statAffected == StatType.Health || baseStat == 0M)
            return 0M;

        var totals = GetSupportModifierTotals(statAffected);

        var maximumBoost = GetMaximumSupportModifier(baseStat, SupportEffectType.Boost);
        var maximumReduction = GetMaximumSupportModifier(baseStat, SupportEffectType.Reduce);

        var effectiveBoost = Math.Min(totals.Boost, maximumBoost);
        var effectiveReduction = Math.Min(totals.Reduction, maximumReduction);

        return effectiveBoost - effectiveReduction;
    }

    #region Elemental Status Modifiers

    public decimal GetHealingReduction()
        => GetElementalStatusPower(ElementalStatusEffectType.Frozen);

    public decimal GetIncomingDamageIncrease()
        => GetElementalStatusPower(ElementalStatusEffectType.Blinded);

    public decimal GetOutgoingDamageDecrease()
        => GetElementalStatusPower(ElementalStatusEffectType.Corrupted);

    private decimal GetElementalStatusModifier(ElementalStatusEffectType elementalStatus)
        => -GetElementalStatusPower(elementalStatus);

    private decimal GetElementalStatusPower(ElementalStatusEffectType elementalStatus)
    {
        decimal total = 0M;

        foreach (var effect in _activeEffects)
        {
            if (effect.EffectType == ActiveEffectType.ElementalStatus &&
                effect.EffectIdentityKey is ElementalStatusEffectKey key &&
                key.StatusType == elementalStatus &&
                effect.RemainingDuration > 0)
            {
                total += effect.Power;
            }
        }

        return total;
    }

    #endregion

    public ActiveEffectTickResult TickTurnBased()
    {
        return TickEffects(ActiveEffectType.ElementalStatus);
    }

    public ActiveEffectTickResult TickRoundBased(IReadOnlySet<long> roundStartEffectIds)
    {
        ArgumentNullException.ThrowIfNull(roundStartEffectIds);

        return TickEffects(ActiveEffectType.SupportStatModifier, roundStartEffectIds);
    }

    private ActiveEffectTickResult TickEffects(ActiveEffectType effectType,
        IReadOnlySet<long>? eligibleEffectIds = null)
    {
        var processedEffects = new List<ActiveEffect>();
        var expiredEffects = new List<ActiveEffect>();

        var index = 0;

        while (index < _activeEffects.Count)
        {
            var effect = _activeEffects[index];

            if (effect.EffectType != effectType ||
                (eligibleEffectIds != null && !eligibleEffectIds.Contains(effect.EffectId)))
            {
                index++;
                continue;
            }

            effect.DecrementRemainingDuration();

            processedEffects.Add(effect);

            if (effect.RemainingDuration == 0)
            {
                expiredEffects.Add(effect);
                _activeEffects.RemoveAt(index);
            }
            else
            {
                index++;
            }
        }

        return new ActiveEffectTickResult(processedEffects, expiredEffects);
    }

    public IReadOnlySet<long> CaptureRoundBasedEffects()
    {
        var snapshot = new HashSet<long>();

        CaptureRoundBasedEffects(snapshot);

        return snapshot;
    }

    public void CaptureRoundBasedEffects(HashSet<long> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        destination.Clear();

        foreach (var effect in _activeEffects)
        {
            if (effect.EffectType == ActiveEffectType.SupportStatModifier)
                destination.Add(effect.EffectId);
        }
    }

    public ActiveEffectDoTDamageResults ProcessDoTTicks(ITargetable affectedTarget)
    {
        ArgumentNullException.ThrowIfNull(affectedTarget);

        var effectsToProcess = _activeEffects
            .Where(ae => ae is { EffectType: ActiveEffectType.ElementalDamageOverTime, RemainingDuration: > 0 })
            .ToList();

        var results = new List<DoTEffectResult>();
        var processedEffects = new List<ActiveEffect>();
        var expiredEffects = new List<ActiveEffect>();

        foreach (var effect in effectsToProcess)
        {
            // An effect may have been removed by a previous combat event.
            if (!ReferenceEquals(GetById(effect.EffectId), effect))
                continue;

            var element = ((ElementalDamageOverTimeEffectKey)effect.EffectIdentityKey).Element;

            // Capture ownership before resolving damage. Stronger effects may
            // replace ownership, while equal-power refreshes retain ownership.
            var effectId = effect.EffectId;
            var sourceCaster = effect.SourceCaster;
            var sourceSkill = effect.SourceSkill;
            var sourceRune = effect.SourceRune;
            var durationBefore = effect.RemainingDuration;

            var dotResult = affectedTarget.ApplyElementalDamage(effect.Power, element);

            effect.DecrementRemainingDuration();

            processedEffects.Add(effect);

            var durationAfter = effect.RemainingDuration;

            if (durationAfter == 0)
            {
                expiredEffects.Add(effect);
                RemoveById(effectId);
            }

            results.Add(dotResult with
            {
                EffectId = effectId,
                SourceCaster = sourceCaster,
                SourceSkill = sourceSkill,
                SourceRune = sourceRune,
                RemainingDurationBefore = durationBefore,
                RemainingDurationAfter = durationAfter
            });

            if (dotResult.TargetDied)
                break;
        }

        return new ActiveEffectDoTDamageResults(results, processedEffects, expiredEffects);
    }

    private (decimal Boost, decimal Reduction) GetSupportModifierTotals(StatType statAffected)
    {
        decimal boost = 0;
        decimal reduction = 0;

        foreach (var effect in _activeEffects)
        {
            if (effect.EffectType != ActiveEffectType.SupportStatModifier ||
                effect.EffectIdentityKey is not SupportSkillEffectKey key ||
                key.SourceSkill is not SupportSkill skill ||
                skill.StatAffected != statAffected ||
                effect.RemainingDuration <= 0)
            {
                continue;
            }

            switch (skill.SupportEffect)
            {
                case SupportEffectType.Boost:
                    boost += effect.Power;
                    break;

                case SupportEffectType.Reduce:
                    reduction += effect.Power;
                    break;
            }
        }

        return (boost, reduction);
    }

    private static decimal GetMaximumSupportModifier(decimal baseStat, SupportEffectType supportEffect)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(baseStat);

        var ratio = supportEffect switch
        {
            SupportEffectType.Boost => MaximumSupportBoostRatio,
            SupportEffectType.Reduce => MaximumSupportReductionRatio,
            _ => throw new ArgumentOutOfRangeException(nameof(supportEffect))
        };

        return baseStat * ratio;
    }

    public decimal GetRemainingSupportModifierCapacity(StatType stat, SupportEffectType supportEffect, decimal baseStat)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(baseStat);

        if (stat == StatType.Health || baseStat == 0M)
            return 0M;

        var totals = GetSupportModifierTotals(stat);
        var maximumModifier = GetMaximumSupportModifier(baseStat, supportEffect);

        var currentModifier = supportEffect switch
        {
            SupportEffectType.Boost => totals.Boost,
            SupportEffectType.Reduce => totals.Reduction,
            _ => throw new ArgumentOutOfRangeException(nameof(supportEffect))
        };

        return Math.Max(0M, maximumModifier - currentModifier);
    }

    public decimal GetApplicableSupportModifier(StatType stat, SupportEffectType supportEffect, decimal baseStat,
        decimal requestedModifier)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(requestedModifier);

        var remainingCapacity = GetRemainingSupportModifierCapacity(stat, supportEffect, baseStat);

        return Math.Min(requestedModifier, remainingCapacity);
    }

    private static RegistrationStatus UpdateElementalEffect(ActiveEffect existingEffect, ActiveEffect newEffect,
        RegistrationStatus weakerEffectStatus)
    {
        if (newEffect.Power > existingEffect.Power)
        {
            existingEffect.Strengthen(newEffect);
            return RegistrationStatus.Strengthened;
        }

        if (newEffect.Power == existingEffect.Power)
        {
            existingEffect.Refresh(existingEffect.Power, newEffect.Duration);
            return RegistrationStatus.Refreshed;
        }

        return weakerEffectStatus;
    }

    private ActiveEffectRemovalResult RemoveEffects(Predicate<ActiveEffect> predicate)
    {
        var effectsToRemove = _activeEffects.FindAll(predicate);

        _activeEffects.RemoveAll(predicate);

        return new ActiveEffectRemovalResult(effectsToRemove);
    }
    
    public void CaptureEffectDurations(List<(long EffectId, int RemainingDuration)> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        destination.Clear();

        foreach (var effect in _activeEffects)
            destination.Add((effect.EffectId, effect.RemainingDuration));
    }
}