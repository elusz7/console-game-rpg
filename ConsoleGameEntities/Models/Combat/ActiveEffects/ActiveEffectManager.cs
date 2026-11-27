using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGameEntities.Models.Combat.ActiveEffects;

public class ActiveEffectManager
{
    private long _nextEffectId = 1;
    private readonly List<ActiveEffect> _activeEffects = [];

    public IReadOnlyList<ActiveEffect> ActiveEffects =>
        _activeEffects.AsReadOnly();

    public ActiveEffectRegisterResult Register(ActiveEffect effect)
    {
        ValidateEffect(effect);

        var existingEffect = GetByIdentityKey(effect.EffectIdentityKey);

        if (existingEffect != null && ReferenceEquals(existingEffect, effect))
        {
            return new ActiveEffectRegisterResult(existingEffect, RegistrationStatus.Retained);
        }

        if (effect.EffectId != 0)
            throw new InvalidOperationException("An effect that has already been registered cannot be registered again.");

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
        return ActiveEffects.FirstOrDefault(ae => ae.EffectId == effectId);
    }

    public ActiveEffect? GetByIdentityKey(ActiveEffectIdentityKey identityKey)
    {
        ArgumentNullException.ThrowIfNull(identityKey);
        
        return ActiveEffects.FirstOrDefault(ae => ae.EffectIdentityKey == identityKey);
    }

    public List<ActiveEffect> GetByType(ActiveEffectType type)
    {
        return [.. ActiveEffects.Where(ae => ae.EffectType == type)];
    }

    public List<ActiveEffect> GetBySourceSkill(ISkill source)
    {
        ArgumentNullException.ThrowIfNull(source);

        return [.. _activeEffects.Where(
            ae => ReferenceEquals(ae.SourceSkill, source))];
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
        switch (existingEffect.EffectType)
        {
            case ActiveEffectType.ElementalStatus:
                return UpdateElementalStatus(existingEffect, newEffect);

            case ActiveEffectType.ElementalDamageOverTime:
                return UpdateElementalDamageOverTime(existingEffect, newEffect);

            case ActiveEffectType.SupportStatModifier:
                return RegistrationStatus.RejectedDuplicate;

            default:
                throw new ArgumentOutOfRangeException(
                    nameof(existingEffect), "Effect Type is Invalid.");
        }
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

    private static RegistrationStatus UpdateElementalStatus(ActiveEffect existingEffect, ActiveEffect newEffect)
    {
        /*
         *  Category	        Stronger	                Equal	            Weaker
            Elemental status	Refresh Power and Duration	Refresh Duration	Retain existing
         */
        if (newEffect.Power > existingEffect.Power)
        {
            existingEffect.Refresh(newEffect.Power, newEffect.Duration);
            return RegistrationStatus.Strengthened;
        }

        if (newEffect.Power == existingEffect.Power)
        {
            existingEffect.Refresh(existingEffect.Power, newEffect.Duration);
            return RegistrationStatus.Refreshed;
        }

        return RegistrationStatus.Retained;
    }
    
    private static RegistrationStatus UpdateElementalDamageOverTime(ActiveEffect existingEffect, ActiveEffect newEffect)
    {
        /*
         *  Category	    Stronger	                Equal	            Weaker
            Elemental DOT	Refresh Power and Duration	Refresh Duration	Rejected
         */
        if (newEffect.Power > existingEffect.Power)
        {
            existingEffect.Refresh(newEffect.Power, newEffect.Duration);
            return RegistrationStatus.Strengthened;
        }

        if (newEffect.Power == existingEffect.Power)
        {
            existingEffect.Refresh(existingEffect.Power, newEffect.Duration);
            return RegistrationStatus.Refreshed;
        }

        return RegistrationStatus.RejectedWeaker;
    }

    public ActiveEffectRemovalResult ClearBySource(ITargetable sourceCaster)
    {
        ArgumentNullException.ThrowIfNull(sourceCaster);

        var effectsToRemove = _activeEffects.Where(ae => ReferenceEquals(ae.SourceCaster, sourceCaster)).ToList();

        foreach (var effect in effectsToRemove)
            _activeEffects.Remove(effect);
        
        return new ActiveEffectRemovalResult(effectsToRemove);
    }

    public ActiveEffectRemovalResult ClearBySource(ISkill sourceSkill)
    {
        ArgumentNullException.ThrowIfNull(sourceSkill);

        var effectsToRemove = _activeEffects.Where(ae => ReferenceEquals(ae.SourceSkill, sourceSkill)).ToList();

        foreach (var effect in effectsToRemove)
            _activeEffects.Remove(effect);
        
        return new ActiveEffectRemovalResult(effectsToRemove);
    }

    public ActiveEffectRemovalResult ClearBySource(IRune sourceInstance)
    {
        ArgumentNullException.ThrowIfNull(sourceInstance);

        var effectsToRemove = _activeEffects.Where(ae => ReferenceEquals(ae.SourceRune, sourceInstance)).ToList();

        foreach (var effect in effectsToRemove)
            _activeEffects.Remove(effect);
        
        return new ActiveEffectRemovalResult(effectsToRemove);
    }

    public ActiveEffectRemovalResult ClearSupportSkillEffectsBySourceCaster(ITargetable sourceCaster)
    {
        ArgumentNullException.ThrowIfNull(sourceCaster);

        var effectsToRemove = _activeEffects.Where(ae => ReferenceEquals(ae.SourceCaster, sourceCaster)
                                                         && ae.EffectType == ActiveEffectType.SupportStatModifier)
            .ToList();
        
        foreach (var effect in effectsToRemove)
            _activeEffects.Remove(effect);
        
        return new ActiveEffectRemovalResult(effectsToRemove);
    }

    public ActiveEffectRemovalResult ClearAll()
    {
        var effectsToRemove = _activeEffects.ToList();

        _activeEffects.Clear();

        return new ActiveEffectRemovalResult(effectsToRemove);
    }

    public int GetStatModifier(StatType stat)
    {
        if (stat == StatType.Defense)
        {
            return checked(GetElementalStatusModifier(ElementalStatusEffectType.Charred) + GetSkillStatModifier(StatType.Defense));
        }

        if (stat == StatType.Resistance)
        {
            return checked(GetElementalStatusModifier(ElementalStatusEffectType.Shocked) + GetSkillStatModifier(StatType.Resistance));
        }

        if (stat == StatType.Speed)
        {
            return checked(GetElementalStatusModifier(ElementalStatusEffectType.Snared) + GetSkillStatModifier(StatType.Speed));
        }

        if (stat == StatType.Attack)
        {
            return GetSkillStatModifier(StatType.Attack);
        }

        if (stat == StatType.Magic)
        {
            return GetSkillStatModifier(StatType.Magic);
        }

        return 0;
    }
    
    private int GetSkillStatModifier(StatType statAffected)
    {
        var modifier = 0;

        foreach (var effect in _activeEffects)
        {
            if (effect.EffectType != ActiveEffectType.SupportStatModifier ||
                effect.EffectIdentityKey is not SupportSkillEffectKey key ||
                key.SourceSkill is not SupportSkill skill ||
                skill.StatAffected != statAffected)
            {
                continue;
            }

            switch (skill.SupportEffect)
            {
                case SupportEffectType.Boost:
                    modifier = checked(modifier + effect.Power);
                    break;

                case SupportEffectType.Reduce:
                    modifier = checked(modifier - effect.Power);
                    break;
            }
        }

        return modifier;
    }

    public int GetHealingReduction()
    {
        return _activeEffects
            .Where(ae => ae.EffectType == ActiveEffectType.ElementalStatus
                         && ((ElementalStatusEffectKey)ae.EffectIdentityKey).StatusType
                         == ElementalStatusEffectType.Frozen)
            .Sum(ae => ae.Power);
    }

    public int GetIncomingDamageIncrease()
    {
        return _activeEffects
            .Where(ae => ae.EffectType == ActiveEffectType.ElementalStatus
                         && ((ElementalStatusEffectKey)ae.EffectIdentityKey).StatusType
                         == ElementalStatusEffectType.Blinded)
            .Sum(ae => ae.Power);
    }
    
    public int GetOutgoingDamageDecrease()
    {
        return _activeEffects
            .Where(ae => ae.EffectType == ActiveEffectType.ElementalStatus
                         && ((ElementalStatusEffectKey)ae.EffectIdentityKey).StatusType
                         == ElementalStatusEffectType.Corrupted)
            .Sum(ae => ae.Power);
    }

    private int GetElementalStatusModifier(ElementalStatusEffectType elementalStatus)
    {
        return _activeEffects
            .Where(ae => ae.EffectType == ActiveEffectType.ElementalStatus
                         && ((ElementalStatusEffectKey)ae.EffectIdentityKey).StatusType == elementalStatus)
            .Sum(ae => -ae.Power);
    }
    
    public ActiveEffectTickResult TickTurnBased()
    {
        var effectsToProcess = _activeEffects
            .Where(ae => ae.EffectType != ActiveEffectType.ElementalDamageOverTime)
            .ToList();

        var processedEffects = new List<ActiveEffect>();
        var expiredEffects = new List<ActiveEffect>();

        foreach (var effect in effectsToProcess)
        {
            effect.DecrementRemainingDuration();
            processedEffects.Add(effect);

            if (effect.RemainingDuration == 0)
            {
                expiredEffects.Add(effect);
                RemoveById(effect.EffectId);
            }
        }

        return new ActiveEffectTickResult(processedEffects, expiredEffects);
    }

    public ActiveEffectDoTDamageResults ProcessDoTTicks(ITargetable affectedTarget)
    {
        ArgumentNullException.ThrowIfNull(affectedTarget);
        
        var effectsToProcess = _activeEffects
            .Where(ae => ae.EffectType == ActiveEffectType.ElementalDamageOverTime)
            .ToList();

        var results = new List<DoTEffectResult>();
        var processedEffects = new List<ActiveEffect>();
        var expiredEffects = new List<ActiveEffect>();
        
        foreach (var effect in effectsToProcess)
        {
            var element = ((ElementalDamageOverTimeEffectKey)effect.EffectIdentityKey).Element;

            var dotResult = affectedTarget.ApplyElementalDamage(effect.Power, element);
            results.Add(dotResult);
            
            effect.DecrementRemainingDuration();
            processedEffects.Add(effect);

            if (effect.RemainingDuration == 0)
            {
                expiredEffects.Add(effect);
                RemoveById(effect.EffectId);
            }

            if (dotResult.TargetDied)
                break;
        }

        return new ActiveEffectDoTDamageResults(results, processedEffects, expiredEffects);


    }
}