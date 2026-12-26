using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Attributes;

namespace ConsoleGameEntities.Models.Combat.ActiveEffects;

public class ActiveEffect
{
    public long EffectId { get; private set; }

    public ActiveEffectType EffectType { get; }

    public ActiveEffectIdentityKey EffectIdentityKey { get; }

    public decimal Power { get; private set; }

    public int Duration { get; private set; }

    public int RemainingDuration { get; private set; }

    public ITargetable? SourceCaster { get; private set; }

    public ISkill? SourceSkill { get; private set; }

    public IRune? SourceRune { get; private set; }

    public ActiveEffect(
        ActiveEffectType effectType,
        ActiveEffectIdentityKey effectIdentityKey,
        decimal power,
        int duration,
        ITargetable? sourceCaster = null,
        ISkill? sourceSkill = null,
        IRune? sourceRune = null)
    {
        ArgumentNullException.ThrowIfNull(effectIdentityKey);
        
        if (power < 0)
            throw new ArgumentOutOfRangeException(nameof(power));

        if (duration < 0)
            throw new ArgumentOutOfRangeException(nameof(duration));

        ValidateIdentity(effectType, effectIdentityKey);

        EffectType = effectType;
        EffectIdentityKey = effectIdentityKey;
        Power = power;
        Duration = duration;
        RemainingDuration = duration;

        SourceCaster = sourceCaster;
        SourceSkill = sourceSkill;
        SourceRune = sourceRune;
    }

    internal void AssignEffectId(long effectId)
    {
        if (effectId <= 0)
            throw new ArgumentOutOfRangeException(nameof(effectId));

        if (EffectId != 0)
            throw new InvalidOperationException(
                "An effect ID cannot be reassigned.");

        EffectId = effectId;
    }

    internal void Refresh(decimal power, int duration)
    {
        if (power < 0)
            throw new ArgumentOutOfRangeException(nameof(power));

        if (duration <= 0)
            throw new ArgumentOutOfRangeException(nameof(duration));

        Power = power;
        Duration = duration;
        RemainingDuration = duration;
    }
    
    internal void Strengthen(ActiveEffect strongerEffect)
    {
        ArgumentNullException.ThrowIfNull(strongerEffect);

        if (EffectType != strongerEffect.EffectType ||
            EffectIdentityKey != strongerEffect.EffectIdentityKey)
        {
            throw new ArgumentException("The incoming effect must have the same identity as the existing effect.", nameof(strongerEffect));
        }

        if (strongerEffect.Power <= Power)
            throw new ArgumentException("The incoming effect must be stronger than the existing effect.", nameof(strongerEffect));

        Refresh(strongerEffect.Power, strongerEffect.Duration);

        SourceCaster = strongerEffect.SourceCaster;
        SourceSkill = strongerEffect.SourceSkill;
        SourceRune = strongerEffect.SourceRune;
    }

    internal void DecrementRemainingDuration()
    {
        if (RemainingDuration <= 0)
            throw new InvalidOperationException(
                "An expired effect cannot have its duration decremented.");

        RemainingDuration--;
    }

    private static void ValidateIdentity(
        ActiveEffectType effectType,
        ActiveEffectIdentityKey identityKey)
    {
        var isValid = (effectType: effectType, identityKey) switch
        {
            (ActiveEffectType.SupportStatModifier,
                SupportSkillEffectKey) => true,

            (ActiveEffectType.ElementalStatus,
                ElementalStatusEffectKey) => true,

            (ActiveEffectType.ElementalDamageOverTime,
                ElementalDamageOverTimeEffectKey) => true,

            _ => false
        };

        if (!isValid)
            throw new ArgumentException(
                "The identity key does not match the effect type.",
                nameof(identityKey));
    }
}