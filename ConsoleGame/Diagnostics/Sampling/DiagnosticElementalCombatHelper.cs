using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Helpers.CombatHelpers;
using ConsoleGameEntities.Helpers;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.Combat;
using ConsoleGameEntities.Models.Combat.ActiveEffects;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Skills;
using static ConsoleGame.Diagnostics.Combat.DiagnosticBossPhaseHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Sampling;

public static class DiagnosticElementalCombatHelper
{
    private const int SafeHealth = 1000000;
    private const decimal ValidationTolerance = 0.000001M;

    #region Controlled Random Provider

    public sealed class ProbeRandom(int seed, bool dodge = false) : IRandomProvider
    {
        private readonly System.Random _random = new(seed);

        public bool ForceDodge { get; set; } = dodge;
        public bool SampleStatus { get; set; }

        public int Next() => _random.Next();
        public int Next(int maxValue) => _random.Next(maxValue);
        public int Next(int minValue, int maxValue) => _random.Next(minValue, maxValue);

        public double NextDouble() => SampleStatus ? _random.NextDouble() : ForceDodge ? 0.0 : 0.999999;
    }

    #endregion

    #region Synthetic Entity Construction

    public static Player NewPlayer(Archetype template, int level, ProbeRandom random)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        var player = new Player(random)
        {
            Name = "Elemental player",
            ArchetypeId = template.Id,
            Archetype = template.CreateRuntimeArchetype(1)
        };

        player.Initialize();

        while (player.Level < level)
            player.LevelUp();

        player.Inventory.Capacity = 1000000M;
        player.MaxHealth = player.CurrentHealth = SafeHealth;
        player.DodgeChance = 0.33M;

        return player;
    }

    public static Monster NewMonster(int level, ProbeRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        return new Monster(random)
        {
            Name = "Elemental target",
            Level = level,
            MaxHealth = SafeHealth,
            CurrentHealth = SafeHealth,
            AttackPower = 20M + 3M * level,
            DefensePower = level,
            Resistance = level,
            AggressionLevel = level,
            DamageType = DamageType.Martial,
            DodgeChance = 0.33M,
            ThreatLevel = ThreatLevel.High
        };
    }

    #endregion

    #region Synthetic Equipment

    public static Weapon EquipWeapon(Player p, ProbeRandom random, WeaponRune? rune = null, int tier = 1)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(random);

        ValidateRuneTier(tier);

        var weapon = new Weapon(random)
        {
            Name = "Elemental test weapon",
            ItemType = "Weapon",
            RequiredLevel = p.Level,
            AttackPower = checked(20 + p.Level * 3),
            DamageType = DamageType.Hybrid,
            Durability = Item.MAX_DURABILITY,
            Weight = 1,
            Value = 1
        };

        p.Inventory.AddItem(weapon);
        p.Equip(weapon);

        if (rune != null)
        {
            p.AddRune(rune, tier);

            var inventoryRune = p.GetRune(rune.Id, tier)
                ?? throw new InvalidOperationException("Weapon rune was not added to inventory.");

            p.EquipRune(weapon, inventoryRune);
        }

        return weapon;
    }

    public static void EquipArmor(Player p, ProbeRandom random, ArmorRune? rune, int tier, int count)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(random);

        ValidateRuneTier(tier);

        var slots = Enum.GetValues<ArmorType>();

        if (count < 0 || count > slots.Length)
            throw new ArgumentOutOfRangeException(nameof(count));

        foreach (var slot in slots.Take(count))
        {
            var armor = new Armor(random)
            {
                Name = $"Elemental armor {slot}",
                ItemType = "Armor",
                RequiredLevel = p.Level,
                DefensePower = p.Level,
                Resistance = p.Level,
                ArmorType = slot,
                Durability = Item.MAX_DURABILITY,
                Weight = 1,
                Value = 1
            };

            p.Inventory.AddItem(armor);
            p.Equip(armor);

            if (rune == null)
                continue;

            p.AddRune(rune, tier);

            var inventoryRune = p.GetRune(rune.Id, tier)
                ?? throw new InvalidOperationException("Armor rune was not added to inventory.");

            p.EquipRune(armor, inventoryRune);
        }
    }

    private static void ValidateRuneTier(int tier)
    {
        if (tier is < 1 or > 3)
            throw new ArgumentOutOfRangeException(nameof(tier));
    }

    private static void RestoreEquipmentDurability(Player player)
    {
        foreach (var item in player.Equipment.OfType<Item>())
            item.Durability = Item.MAX_DURABILITY;
    }

    #endregion

    #region Single-Hit Sampling

    public static void ObserveWeapon(Player player, Weapon weapon, WeaponRune rune, int level, string relation,
        ProbeRandom targetRandom, ElementalCombatStats stats)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(rune);
        ArgumentNullException.ThrowIfNull(targetRandom);
        ArgumentNullException.ThrowIfNull(stats);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        if (relation is not ("Neutral" or "Vulnerable" or "Resilient" or "Dodged"))
            throw new ArgumentOutOfRangeException(nameof(relation));

        weapon.Durability = Item.MAX_DURABILITY;

        player.CurrentHealth = player.MaxHealth;
        player.ActiveEffectManager.ClearAll();
        player.ClearActionItems();

        var target = NewMonster(level, targetRandom);

        if (relation == "Vulnerable")
            target.Vulnerability = rune.Element;

        if (relation == "Resilient")
            target.Resilience = rune.Element;

        var openingHealth = target.CurrentHealth;

        try
        {
            var hit = player.Attack(target);

            ObserveEffects(target, hit, openingHealth, stats);
        }
        finally
        {
            target.ActiveEffectManager.ClearAll();
            target.ClearActionItems();
            player.ClearActionItems();
        }
    }

    public static void ObserveMonster(Monster attacker, Player player, ElementalCombatStats stats)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(stats);

        player.CurrentHealth = player.MaxHealth;
        player.ActiveEffectManager.ClearAll();

        attacker.CurrentHealth = attacker.MaxHealth;
        attacker.ActiveEffectManager.ClearAll();

        RestoreEquipmentDurability(player);

        player.ClearActionItems();
        attacker.ClearActionItems();

        var openingHealth = player.CurrentHealth;

        try
        {
            var hit = attacker.MakeBasicAttack(player);

            ObserveEffects(player, hit, openingHealth, stats);
        }
        finally
        {
            player.ActiveEffectManager.ClearAll();

            player.ClearActionItems();
            attacker.ClearActionItems();
        }
    }

    private static void ObserveEffects(ITargetable target, AttackResolutionResult hit, int startHealth,
        ElementalCombatStats stats)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(hit);
        ArgumentNullException.ThrowIfNull(stats);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(startHealth);

        var manager = target.ActiveEffectManager;

        var dot = manager.GetByType(ActiveEffectType.ElementalDamageOverTime).SingleOrDefault();
        var status = manager.GetByType(ActiveEffectType.ElementalStatus).SingleOrDefault();

        ValidateApplicationGate(hit, dot, status);

        var dotDuration = dot?.RemainingDuration ?? 0;
        var statusDuration = status?.RemainingDuration ?? 0;

        // Preserve the original registration measurements independently of
        // subsequent duration changes or removal from the effect manager.
        var registeredDot = SnapshotEffect(dot);
        var registeredStatus = SnapshotEffect(status);

        var directHealthRemoved = (long)startHealth - Math.Max(0, Health(target));
        var resolvedDirectDamage = (long)hit.FinalStandardDamage + hit.FinalElementalDamage;

        if (directHealthRemoved < 0 || directHealthRemoved > resolvedDirectDamage)
            throw new InvalidOperationException("Single-hit direct health accounting failed.");

        if (Health(target) > 0 && directHealthRemoved != resolvedDirectDamage)
            throw new InvalidOperationException("Nonlethal direct damage does not reconcile with HP removal.");

        decimal? benefit = status == null
            ? null
            : StatusMagnitude(target, ((ElementalStatusEffectKey)status.EffectIdentityKey).StatusType);

        var ticks = new List<DoTEffectResult>();

        var duration = Math.Max(dotDuration, statusDuration);

        try
        {
            for (var turn = 0; turn < duration && Health(target) > 0; turn++)
            {
                var healthBefore = Math.Max(0, Health(target));

                var result = manager.ProcessDoTTicks(target);

                foreach (var tick in result.EffectResults)
                {
                    ValidateTickObservation(tick);

                    if (dot != null && tick.EffectId != dot.EffectId)
                        throw new InvalidOperationException("Single-hit DoT identity changed during processing.");

                    ticks.Add(tick);
                }

                var healthAfter = Math.Max(0, Health(target));

                var expectedLoss = result.EffectResults.Sum(tick => (long)tick.ActualHealthRemoved);
                var observedLoss = (long)healthBefore - healthAfter;

                if (expectedLoss != observedLoss)
                    throw new InvalidOperationException("Single-hit DoT processing does not reconcile with observed HP loss.");

                if (result.EffectResults.Any(tick => tick.TargetDied))
                    break;

                manager.TickTurnBased();
            }

            var remainingHealth = Health(target);
            var survived = remainingHealth > 0;

            if (survived && manager.ActiveEffects.Count != 0)
                throw new InvalidOperationException("Single-hit effects failed to expire.");

            if (survived && ticks.Count != dotDuration)
            {
                throw new InvalidOperationException(
                    $"Unexpected single-hit DoT duration. Expected {dotDuration}, observed {ticks.Count}.");
            }

            if (ticks.Count > dotDuration)
                throw new InvalidOperationException("Processed DoT ticks exceed registered duration.");

            var removed = checked((int)((long)startHealth - Math.Max(0, remainingHealth)));

            var totalResolvedDamage = (decimal)resolvedDirectDamage + ticks.Sum(tick => (decimal)tick.FinalDamage);

            var totalActualDamage = (decimal)directHealthRemoved + ticks.Sum(tick => (decimal)tick.ActualHealthRemoved);

            if (removed != totalActualDamage)
                throw new InvalidOperationException("Single-hit actual HP loss does not reconcile.");

            if (survived && removed != totalResolvedDamage)
                throw new InvalidOperationException("Nonlethal single-hit resolved damage does not reconcile.");

            if (survived && ticks.Any(tick => tick.Overkill != 0))
                throw new InvalidOperationException("Nonlethal single-hit profile produced DoT overkill.");

            stats.Add(hit, registeredDot, registeredStatus, ticks, removed, benefit, !survived);
        }
        finally
        {
            manager.ClearAll();
        }
    }

    private static void ValidateApplicationGate(AttackResolutionResult hit, ActiveEffect? dot, ActiveEffect? status)
    {
        var eligible = !hit.IsDodged && hit.FinalElementalDamage > 0;

        if ((dot != null) != eligible)
            throw new InvalidOperationException("Elemental DoT registered outside the qualifying hit gate.");

        if (status != null && !eligible)
            throw new InvalidOperationException("Elemental status registered outside the qualifying hit gate.");

        if (hit.IsDodged && (hit.FinalStandardDamage != 0 || hit.FinalElementalDamage != 0))
            throw new InvalidOperationException("Dodged attack resolved positive damage.");

        ValidateRegisteredEffect(dot);
        ValidateRegisteredEffect(status);
    }

    private static void ValidateRegisteredEffect(ActiveEffect? effect)
    {
        if (effect == null)
            return;

        if (effect.Power < 0M || effect.Duration <= 0 || effect.RemainingDuration <= 0)
            throw new InvalidOperationException("Invalid registered elemental effect.");

        if (effect.RemainingDuration != effect.Duration)
            throw new InvalidOperationException("New elemental effect has an unexpected remaining duration.");
    }

    private static ActiveEffect? SnapshotEffect(ActiveEffect? effect)
    {
        if (effect == null)
            return null;

        return new ActiveEffect(effect.EffectType, effect.EffectIdentityKey, effect.Power, effect.Duration,
            sourceCaster: effect.SourceCaster);
    }

    #endregion

    #region Damage Observation Validation

    private static void ValidateTickObservation(DoTEffectResult tick)
    {
        ArgumentNullException.ThrowIfNull(tick);

        if (tick.InitialDamage < 0M || tick.MitigatedDamage < 0M || tick.FinalDamage < 0)
            throw new InvalidOperationException("Negative DoT damage observation.");

        if (tick.DamagePrevented < 0M || tick.DamageAmplified < 0M)
            throw new InvalidOperationException("Negative DoT prevention or amplification.");

        if (tick.DamagePrevented > tick.InitialDamage + ValidationTolerance)
            throw new InvalidOperationException("DoT prevention exceeds raw damage.");

        ValidateEqual(
            tick.InitialDamage - tick.DamagePrevented + tick.DamageAmplified,
            tick.MitigatedDamage,
            "DoT mitigation conservation failed.");

        ValidateEqual(
            tick.MitigatedDamage + tick.RoundingAdjustment,
            tick.FinalDamage,
            "DoT rounding conservation failed.");

        if (Math.Abs(tick.RoundingAdjustment) > 0.5M + ValidationTolerance)
            throw new InvalidOperationException("DoT rounding adjustment exceeds possible rounding.");

        if (tick.FinalDamage != RoundExpectedDamage(tick.MitigatedDamage))
            throw new InvalidOperationException("DoT final damage does not match expected rounding.");

        if (!tick.HasHealthAccounting)
            throw new InvalidOperationException("Production DoT tick is missing health accounting.");

        if (tick.ActualHealthRemoved < 0 || tick.Overkill < 0)
            throw new InvalidOperationException("Negative DoT health accounting.");

        if ((decimal)tick.ActualHealthRemoved + tick.Overkill != tick.FinalDamage)
            throw new InvalidOperationException("DoT health conservation failed.");

        if (tick.TargetHealthBefore is not { } healthBefore || tick.TargetHealthAfter is not { } healthAfter)
            throw new InvalidOperationException("DoT tick is missing health snapshots.");

        var expectedRemoved = Math.Min(Math.Max(0, healthBefore), tick.FinalDamage);

        if (tick.ActualHealthRemoved != expectedRemoved)
            throw new InvalidOperationException("DoT actual HP removal does not reconcile.");

        if ((long)Math.Max(0, healthBefore) - Math.Max(0, healthAfter) != tick.ActualHealthRemoved)
            throw new InvalidOperationException("DoT health snapshots do not reconcile.");

        if (tick.TargetDied && healthAfter > 0)
            throw new InvalidOperationException("Lethal DoT tick left positive target health.");

        if (tick.TargetDied && tick.BossPhaseTransitioned)
            throw new InvalidOperationException("DoT tick classified as both lethal and phase-ending.");

        if ((tick.TargetDied || tick.BossPhaseTransitioned) && tick.FinalDamage == 0)
            throw new InvalidOperationException("Zero-damage DoT tick caused death or phase transition.");
    }

    private static void ValidateExpectedTick(DoTEffectResult tick, decimal raw, decimal mitigated)
    {
        ValidateTickObservation(tick);

        ValidateEqual(raw, tick.InitialDamage, "Unexpected raw DoT damage.");

        ValidateEqual(mitigated, tick.MitigatedDamage, "Unexpected mitigated DoT damage.");

        ValidateEqual(
            Math.Max(0M, raw - mitigated),
            tick.DamagePrevented,
            "Unexpected DoT prevention.");

        ValidateEqual(
            Math.Max(0M, mitigated - raw),
            tick.DamageAmplified,
            "Unexpected DoT amplification.");

        var final = RoundExpectedDamage(mitigated);

        ValidateEqual(final, tick.FinalDamage, "Unexpected final DoT damage.");

        ValidateEqual(
            final - mitigated,
            tick.RoundingAdjustment,
            "Unexpected DoT rounding adjustment.");
    }

    private static int RoundExpectedDamage(decimal damage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(damage);

        return checked((int)Math.Round(damage, MidpointRounding.AwayFromZero));
    }

    private static void ValidateEqual(decimal expected, decimal observed, string message)
    {
        if (Math.Abs(expected - observed) > ValidationTolerance)
        {
            throw new InvalidOperationException(
                $"{message} Expected={expected}, observed={observed}.");
        }
    }

    #endregion

    #region Entity and Status Measurements

    private static int Health(ITargetable target) => target switch
    {
        Player p => p.CurrentHealth,
        Monster m => m.CurrentHealth,
        _ => throw new InvalidOperationException("Unsupported elemental target.")
    };

    private static int MaximumHealth(ITargetable target) => target switch
    {
        Player p => p.MaxHealth,
        Monster m => m.MaxHealth,
        _ => throw new InvalidOperationException("Unsupported elemental target.")
    };

    private static void SetHealth(ITargetable target, int health)
    {
        switch (target)
        {
            case Player player:
                player.CurrentHealth = health;
                break;

            case Monster monster:
                monster.CurrentHealth = health;
                break;

            default:
                throw new InvalidOperationException("Unsupported elemental target.");
        }
    }

    private static decimal StatusMagnitude(ITargetable target, ElementalStatusEffectType status) => status switch
    {
        ElementalStatusEffectType.Charred => target.GetBaseStat(StatType.Defense) - target.GetStat(StatType.Defense),
        ElementalStatusEffectType.Shocked => target.GetBaseStat(StatType.Resistance) - target.GetStat(StatType.Resistance),
        ElementalStatusEffectType.Snared => target.GetBaseStat(StatType.Speed) - target.GetStat(StatType.Speed),
        ElementalStatusEffectType.Frozen => target.ActiveEffectManager.GetHealingReduction(),
        ElementalStatusEffectType.Blinded => target.ActiveEffectManager.GetIncomingDamageIncrease(),
        ElementalStatusEffectType.Corrupted => target.ActiveEffectManager.GetOutgoingDamageDecrease(),
        _ => throw new ArgumentOutOfRangeException(nameof(status))
    };

    #endregion

    #region Effect Construction

    public static ActiveEffect Dot(ElementType element, decimal power, int duration, ITargetable? source = null)
    {
        ValidateEffectArguments(element, power, duration);

        return new ActiveEffect(ActiveEffectType.ElementalDamageOverTime, new ElementalDamageOverTimeEffectKey(element),
            power, duration, sourceCaster: source);
    }

    public static ActiveEffect Status(ElementType element, decimal power, int duration, ITargetable? source = null)
    {
        ValidateEffectArguments(element, power, duration);

        return new ActiveEffect(ActiveEffectType.ElementalStatus, new ElementalStatusEffectKey(GetStatusEffectType(element)),
            power, duration, sourceCaster: source);
    }

    private static void ValidateEffectArguments(ElementType element, decimal power, int duration)
    {
        if (!Enum.IsDefined(element))
            throw new ArgumentOutOfRangeException(nameof(element));

        ArgumentOutOfRangeException.ThrowIfNegative(power);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(duration);
    }

    #endregion

    #region Effect Registration Audit

    public static void AuditRegistration(ElementType element, bool dot)
    {
        var manager = new ActiveEffectManager();

        var firstSource = new Monster { Name = "Original effect source" };
        var secondSource = new Monster { Name = "Alternative effect source" };

        ActiveEffect New(decimal power, int duration, ITargetable source)
            => dot ? Dot(element, power, duration, source) : Status(element, power, duration, source);

        var first = manager.Register(New(4.25M, 3, firstSource));

        if (first.Registration != RegistrationStatus.Registered)
            throw new InvalidOperationException("Initial effect registration failed.");

        if (!ReferenceEquals(first.Effect.SourceCaster, firstSource))
            throw new InvalidOperationException("Initial effect ownership was not preserved.");

        ValidateEqual(4.25M, first.Effect.Power, "Initial effect power lost decimal precision.");

        if (first.Effect.RemainingDuration != 3 || manager.ActiveEffects.Count != 1)
            throw new InvalidOperationException("Initial effect duration or identity is invalid.");

        var id = first.Effect.EffectId;

        Check(4.25M, 2, secondSource, RegistrationStatus.Refreshed, 4.25M, 2, firstSource);

        Check(4.10M, 5, secondSource, dot ? RegistrationStatus.RejectedWeaker : RegistrationStatus.Retained,
            4.25M, 2, firstSource);

        Check(4.50M, 4, secondSource, RegistrationStatus.Strengthened, 4.50M, 4, secondSource);

        Check(4.50M, 3, firstSource, RegistrationStatus.Refreshed, 4.50M, 3, secondSource);

        Check(4.40M, 6, firstSource, dot ? RegistrationStatus.RejectedWeaker : RegistrationStatus.Retained,
            4.50M, 3, secondSource);

        manager.ClearAll();

        if (manager.ActiveEffects.Count != 0)
            throw new InvalidOperationException("Registration audit cleanup failed.");

        void Check(decimal power, int duration, ITargetable source, RegistrationStatus expected,
            decimal resultingPower, int resultingDuration, ITargetable expectedSource)
        {
            var result = manager.Register(New(power, duration, source));

            if (result.Registration != expected ||
                result.Effect.EffectId != id ||
                result.Effect.Power != resultingPower ||
                result.Effect.RemainingDuration != resultingDuration ||
                manager.ActiveEffects.Count != 1 ||
                !ReferenceEquals(result.Effect.SourceCaster, expectedSource))
            {
                throw new InvalidOperationException(
                    $"{element}/{dot}: unexpected registration behavior {result.Registration}.");
            }
        }
    }

    #endregion

    #region Effect Lifecycle Audits

    public static void AuditLifecycle(Archetype archetype, int seed)
    {
        ArgumentNullException.ThrowIfNull(archetype);

        var rng = new ProbeRandom(seed);

        var player = NewPlayer(archetype, 1, rng);
        var target = NewMonster(1, rng);

        AuditIndependentEffects(player, target);
        AuditLethalInterruption(player, target);
        AuditEncounterCleanup(player, target);

        AuditBossTransitions(player, rng);
    }

    private static void AuditIndependentEffects(Player player, Monster target)
    {
        var manager = target.ActiveEffectManager;

        manager.Register(Dot(ElementType.Fire, 4.25M, 2, player));
        manager.Register(Dot(ElementType.Ice, 6.50M, 3, player));
        manager.Register(Status(ElementType.Nature, 3.75M, 2, player));

        var openingHealth = target.CurrentHealth;

        var first = manager.ProcessDoTTicks(target);

        if (first.EffectResults.Count != 2)
            throw new InvalidOperationException("Independent elemental DoT effects did not both tick.");

        var fire = first.EffectResults.Single(tick => tick.Element == ElementType.Fire);
        var ice = first.EffectResults.Single(tick => tick.Element == ElementType.Ice);

        ValidateExpectedTick(fire, 4.25M, 4.25M);
        ValidateExpectedTick(ice, 6.50M, 6.50M);

        if (fire.FinalDamage != 4 || ice.FinalDamage != 7)
            throw new InvalidOperationException("Independent fractional DoT rounding failed.");

        if (fire.RoundingAdjustment != -0.25M || ice.RoundingAdjustment != 0.50M)
            throw new InvalidOperationException("Independent DoT rounding adjustments are incorrect.");

        if (first.EffectResults.Sum(tick => (long)tick.FinalDamage) != 11L)
            throw new InvalidOperationException("Independent elemental DoT damage did not reconcile.");

        if (openingHealth - target.CurrentHealth != 11)
            throw new InvalidOperationException("Independent elemental DoT HP removal did not reconcile.");

        if (first.EffectResults.Any(tick => tick.TargetDied || tick.BossPhaseTransitioned))
            throw new InvalidOperationException("Independent effect audit unexpectedly terminated its target.");

        if (first.EffectResults.Any(tick => !ReferenceEquals(tick.SourceCaster, player)))
            throw new InvalidOperationException("Independent elemental DoT source attribution failed.");

        if (manager.GetByType(ActiveEffectType.ElementalStatus).Single().RemainingDuration != 2)
            throw new InvalidOperationException("DoT processing unexpectedly advanced status duration.");

        manager.TickTurnBased();

        if (manager.GetByType(ActiveEffectType.ElementalStatus).Single().RemainingDuration != 1)
            throw new InvalidOperationException("Status timing failed.");
    }

    private static void AuditLethalInterruption(Player player, Monster target)
    {
        var manager = target.ActiveEffectManager;

        target.CurrentHealth = 1;

        var second = manager.ProcessDoTTicks(target);

        if (second.EffectResults.Count != 1)
            throw new InvalidOperationException("DoT processing continued after lethal damage.");

        var lethal = second.EffectResults.Single();

        ValidateExpectedTick(lethal, 4.25M, 4.25M);

        if (!lethal.TargetDied || lethal.BossPhaseTransitioned)
            throw new InvalidOperationException("Lethal DoT classification failed.");

        if (lethal.Element != ElementType.Fire ||
            lethal.TargetHealthBefore != 1 ||
            lethal.ActualHealthRemoved != 1 ||
            lethal.Overkill != 3)
        {
            throw new InvalidOperationException("Lethal DoT health accounting failed.");
        }

        if (!ReferenceEquals(lethal.SourceCaster, player))
            throw new InvalidOperationException("Lethal DoT source attribution failed.");

        if (target.CurrentHealth > 0)
            throw new InvalidOperationException("Lethal DoT did not defeat its target.");

        var remaining = manager.GetByType(ActiveEffectType.ElementalDamageOverTime).Single();

        if (remaining.RemainingDuration != 2 ||
            remaining.EffectIdentityKey is not ElementalDamageOverTimeEffectKey key ||
            key.Element != ElementType.Ice)
        {
            throw new InvalidOperationException("Unprocessed DoT lost duration after lethal interruption.");
        }
    }

    private static void AuditEncounterCleanup(Player player, Monster target)
    {
        var manager = target.ActiveEffectManager;

        player.ActiveEffectManager.Register(Dot(ElementType.Fire, 3M, 3, target));

        CombatCleanUp.CleanupDeadMonster(target, player, new[] { target });

        if (manager.ActiveEffects.Count != 0)
            throw new InvalidOperationException("Defeated monster effects were not removed.");

        if (player.ActiveEffectManager.ActiveEffects.Count != 1)
            throw new InvalidOperationException("Death cleanup unexpectedly removed surviving elemental effects.");

        var survivingEffect = player.ActiveEffectManager.GetByType(ActiveEffectType.ElementalDamageOverTime).Single();

        if (!ReferenceEquals(survivingEffect.SourceCaster, target))
            throw new InvalidOperationException("Posthumous DoT lost its original source attribution.");

        if (survivingEffect.RemainingDuration != 3)
            throw new InvalidOperationException("Posthumous DoT unexpectedly lost duration during cleanup.");

        CombatCleanUp.CleanupEncounter(player, new[] { target });

        if (player.ActiveEffectManager.ActiveEffects.Count != 0)
            throw new InvalidOperationException("Encounter cleanup failed.");
    }

    private static void AuditBossTransitions(Player player, ProbeRandom rng)
    {
        var boss = new BossMonster(rng)
        {
            Name = "Phase probe",
            Level = 1,
            CurrentHealth = 1,
            MaxHealth = 10,
            AttackPower = 10M,
            DamageType = DamageType.Martial
        };

        var manager = boss.ActiveEffectManager;

        manager.Register(Dot(ElementType.Fire, 100M, MAXIMUM_PHASES, player));
        manager.Register(Status(ElementType.Ice, 2M, MAXIMUM_PHASES, player));

        var originalDot = manager.GetByType(ActiveEffectType.ElementalDamageOverTime).Single();

        var phaseTransitions = 0;
        var lethalTicks = 0;

        for (var phase = 1; phase <= MAXIMUM_PHASES; phase++)
        {
            var openingHealth = boss.CurrentHealth;

            var result = manager.ProcessDoTTicks(boss);

            if (result.EffectResults.Count != 1)
                throw new InvalidOperationException("Boss phase probe produced an unexpected DoT tick count.");

            var tick = result.EffectResults.Single();

            ValidateExpectedTick(tick, 100M, 100M);

            var finalPhase = phase == MAXIMUM_PHASES;
            var expectedPhase = Math.Min(phase + 1, MAXIMUM_PHASES);

            if (tick.TargetDied != finalPhase ||
                tick.BossPhaseTransitioned != !finalPhase ||
                boss.CurrentPhase != expectedPhase)
            {
                throw new InvalidOperationException($"Boss DoT transition failed during phase {phase}.");
            }

            if (tick.BossPhaseBefore != phase || tick.BossPhaseAfter != expectedPhase)
                throw new InvalidOperationException("Boss DoT phase metadata does not reconcile.");

            if (tick.EffectId != originalDot.EffectId || !ReferenceEquals(tick.SourceCaster, player))
                throw new InvalidOperationException("Boss phase transition changed DoT identity or source.");

            if (tick.TargetHealthBefore != openingHealth)
                throw new InvalidOperationException("Boss DoT opening health metadata does not reconcile.");

            if (tick.ActualHealthRemoved != openingHealth)
                throw new InvalidOperationException("Boss phase-ending DoT did not remove the phase's remaining health.");

            if (tick.Overkill != 100L - openingHealth)
                throw new InvalidOperationException("Boss phase-ending DoT overkill does not reconcile.");

            if (tick.BossPhaseTransitioned)
                phaseTransitions++;

            if (tick.TargetDied)
                lethalTicks++;

            if (manager.GetByType(ActiveEffectType.ElementalStatus).Count != 1)
                throw new InvalidOperationException("Boss phase cleared elemental status unexpectedly.");

            if (finalPhase)
            {
                if (boss.CurrentHealth > 0)
                    throw new InvalidOperationException("Final boss phase remained alive after lethal damage.");

                continue;
            }

            if (boss.CurrentHealth <= 0)
                throw new InvalidOperationException("Intermediate boss phase did not restore living health.");

            var survivingDot = manager.GetByType(ActiveEffectType.ElementalDamageOverTime).Single();

            if (survivingDot.EffectId != originalDot.EffectId ||
                survivingDot.RemainingDuration != MAXIMUM_PHASES - phase)
            {
                throw new InvalidOperationException("Boss phase transition changed DoT identity or remaining duration.");
            }

            manager.TickTurnBased();
        }

        if (phaseTransitions != MAXIMUM_PHASES - 1 || lethalTicks != 1)
            throw new InvalidOperationException("Boss phase transition and lethal tick counts do not reconcile.");

        if (manager.GetByType(ActiveEffectType.ElementalDamageOverTime).Count != 0)
            throw new InvalidOperationException("Boss DoT did not expire after processing all phases.");

        CombatCleanUp.CleanupDeadMonster(boss, player, new[] { boss });

        if (manager.ActiveEffects.Count != 0)
            throw new InvalidOperationException("Boss probe effects were not removed.");
    }

    #endregion

    #region Repeated-Hit Audit

    public static void AuditRepeatedHits(Archetype archetype, WeaponRune rune, int seed)
    {
        ArgumentNullException.ThrowIfNull(archetype);
        ArgumentNullException.ThrowIfNull(rune);

        if (rune.Duration <= 0)
            throw new InvalidOperationException("Repeated-hit audit requires a positive rune duration.");

        var rng = new ProbeRandom(seed);

        var player = NewPlayer(archetype, 1, rng);
        var weapon = EquipWeapon(player, rng, rune, 1);

        var target = NewMonster(1, rng);
        var manager = target.ActiveEffectManager;

        var openingHealth = target.CurrentHealth;

        try
        {
            var first = player.Attack(target);

            if (first.IsDodged || first.FinalElementalDamage <= 0)
                throw new InvalidOperationException("Initial neutral rune hit failed.");

            var original = manager.GetByType(ActiveEffectType.ElementalDamageOverTime).Single();

            var originalPower = original.Power;
            var originalId = original.EffectId;

            ValidateEqual(
                weapon.GetEquippedRuneDoT().dotDamage,
                originalPower,
                "Initial rune DoT power does not reconcile.");

            if (original.RemainingDuration != rune.Duration)
                throw new InvalidOperationException("Initial rune DoT duration does not reconcile.");

            if (!ReferenceEquals(original.SourceCaster, player))
                throw new InvalidOperationException("Initial rune DoT source attribution failed.");

            var firstTick = manager.ProcessDoTTicks(target);

            if (firstTick.EffectResults.Count != 1)
                throw new InvalidOperationException("Initial repeated-hit DoT processing failed.");

            var initialTick = firstTick.EffectResults.Single();

            ValidateExpectedTick(initialTick, originalPower, originalPower);

            if (initialTick.EffectId != originalId || !ReferenceEquals(initialTick.SourceCaster, player))
                throw new InvalidOperationException("Initial repeated-hit DoT identity or source changed.");

            manager.TickTurnBased();

            weapon.Durability = Item.MAX_DURABILITY;

            var second = player.Attack(target);

            var refreshed = manager.GetByType(ActiveEffectType.ElementalDamageOverTime).Single();

            if (second.IsDodged || second.FinalElementalDamage <= 0 ||
                refreshed.RemainingDuration != rune.Duration)
            {
                throw new InvalidOperationException("Repeated landed rune hit failed to refresh DoT.");
            }

            ValidateEqual(
                weapon.GetEquippedRuneDoT().dotDamage,
                refreshed.Power,
                "Refreshed rune DoT power does not reconcile.");

            if (rune.Duration > 1 &&
                (refreshed.EffectId != originalId || !ReferenceEquals(original, refreshed)))
            {
                throw new InvalidOperationException("Repeated rune hit replaced an existing DoT identity.");
            }

            if (!ReferenceEquals(refreshed.SourceCaster, player))
                throw new InvalidOperationException("Refreshed rune DoT source attribution failed.");

            var refreshedPower = refreshed.Power;
            var refreshedId = refreshed.EffectId;

            long damage = initialTick.FinalDamage;
            long actualDotDamage = initialTick.ActualHealthRemoved;
            long tickCount = 1;

            decimal rawDamage = initialTick.InitialDamage;
            decimal mitigatedDamage = initialTick.MitigatedDamage;
            decimal rounding = initialTick.RoundingAdjustment;

            for (var i = 0; i < rune.Duration; i++)
            {
                var tickResult = manager.ProcessDoTTicks(target);

                if (tickResult.EffectResults.Count != 1)
                    throw new InvalidOperationException("Refreshed DoT produced an unexpected tick count.");

                var tick = tickResult.EffectResults.Single();

                ValidateExpectedTick(tick, refreshedPower, refreshedPower);

                if (tick.EffectId != refreshedId || !ReferenceEquals(tick.SourceCaster, player))
                    throw new InvalidOperationException("Refreshed rune DoT identity or source changed.");

                if (tick.TargetDied || tick.BossPhaseTransitioned || tick.Overkill != 0)
                    throw new InvalidOperationException("Repeated-hit audit produced unexpected terminal damage.");

                checked
                {
                    damage += tick.FinalDamage;
                    actualDotDamage += tick.ActualHealthRemoved;
                    tickCount++;

                    rawDamage += tick.InitialDamage;
                    mitigatedDamage += tick.MitigatedDamage;
                    rounding += tick.RoundingAdjustment;
                }

                manager.TickTurnBased();
            }

            var expectedFirstTickDamage = RoundExpectedDamage(originalPower);
            var expectedRefreshedTickDamage = RoundExpectedDamage(refreshedPower);

            var expectedDamage = (long)expectedFirstTickDamage + (long)expectedRefreshedTickDamage * rune.Duration;
            var expectedTickCount = rune.Duration + 1L;

            var expectedRaw = originalPower + refreshedPower * rune.Duration;
            var expectedRounding = expectedDamage - expectedRaw;

            if (manager.GetByType(ActiveEffectType.ElementalDamageOverTime).Count != 0 ||
                damage != expectedDamage ||
                tickCount != expectedTickCount)
            {
                throw new InvalidOperationException("Repeated-hit DoT duration or damage did not reconcile.");
            }

            ValidateEqual(expectedRaw, rawDamage, "Repeated-hit raw DoT damage did not reconcile.");

            ValidateEqual(expectedRaw, mitigatedDamage, "Repeated-hit mitigated DoT damage did not reconcile.");

            ValidateEqual(expectedRounding, rounding, "Repeated-hit DoT rounding did not reconcile.");

            if (actualDotDamage != damage)
                throw new InvalidOperationException("Repeated-hit actual DoT damage does not reconcile.");

            var directDamage = (long)first.FinalStandardDamage + first.FinalElementalDamage +
                               second.FinalStandardDamage + second.FinalElementalDamage;

            var actualHealthRemoved = (long)openingHealth - Math.Max(0, target.CurrentHealth);

            if (actualHealthRemoved != directDamage + actualDotDamage)
                throw new InvalidOperationException("Repeated-hit total HP removal did not reconcile.");

            Console.WriteLine(
                $"Repeated hit {rune.Element}/{rune.Rarity}: 2 landed hits, {tickCount} ticks, raw DoT={rawDamage:F2}, mitigated DoT={mitigatedDamage:F2}, rounding={rounding:+0.00;-0.00;0.00}, resolved DoT={damage}, actual DoT HP={actualDotDamage}; refresh verified.");
        }
        finally
        {
            manager.ClearAll();
            player.ClearActionItems();
            target.ClearActionItems();
        }
    }

    #endregion

    #region Forced Status Probes

    // Forced status application isolates effect strength from the random proc gate.
    public static (decimal Baseline, decimal Afflicted, decimal Expired) MeasureStatus(
        ITargetable target, Player player, ElementType element, decimal power, int duration, int level,
        ProbeRandom random)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(random);

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);

        ValidateEffectArguments(element, power, duration);

        var manager = target.ActiveEffectManager;
        var status = GetStatusEffectType(element);

        var requested = 20M + level * 3M;

        manager.ClearAll();

        try
        {
            var baseline = Measure();

            var baselineMagnitude = StatusMagnitude(target, status);

            ValidateEqual(0M, baselineMagnitude, "Forced status probe started with an existing modifier.");

            var registration = manager.Register(Status(element, power, duration));

            if (registration.Registration != RegistrationStatus.Registered)
                throw new InvalidOperationException($"{status}: forced status registration failed.");

            var registered = registration.Effect;

            ValidateEqual(power, registered.Power, $"{status}: registered status power does not reconcile.");

            if (registered.RemainingDuration != duration)
                throw new InvalidOperationException($"{status}: registered duration does not reconcile.");

            var afflicted = Measure();

            var afflictedMagnitude = StatusMagnitude(target, status);

            ValidateStatusImpact(status, baseline, afflicted, afflictedMagnitude);

            for (var turn = 0; turn < duration; turn++)
            {
                var current = manager.GetByType(ActiveEffectType.ElementalStatus).Single();

                var expectedRemaining = duration - turn;

                if (current.EffectId != registered.EffectId ||
                    current.RemainingDuration != expectedRemaining)
                {
                    throw new InvalidOperationException($"{status}: unexpected status duration or identity.");
                }

                manager.TickTurnBased();
            }

            if (manager.ActiveEffects.Count != 0)
                throw new InvalidOperationException($"{status}: forced status failed to expire.");

            var expired = Measure();

            ValidateEqual(baseline, expired, $"{status}: baseline was not restored after expiration.");

            ValidateEqual(0M, StatusMagnitude(target, status), $"{status}: effective modifier remained after expiration.");

            return (baseline, afflicted, expired);
        }
        finally
        {
            manager.ClearAll();

            ResetMeasurementState();

            player.ClearActionItems();
        }

        void ResetMeasurementState()
        {
            SetHealth(target, MaximumHealth(target));

            if (target is Player p)
                RestoreEquipmentDurability(p);

            target.ClearActionItems();
        }

        decimal Measure()
        {
            ResetMeasurementState();

            switch (status)
            {
                case ElementalStatusEffectType.Charred:
                    return target.GetStat(StatType.Defense);

                case ElementalStatusEffectType.Shocked:
                    return target.GetStat(StatType.Resistance);

                case ElementalStatusEffectType.Snared:
                    return target.GetStat(StatType.Speed);

                case ElementalStatusEffectType.Frozen:
                {
                    var maximumHealth = MaximumHealth(target);
                    var openingHealth = Math.Max(1, maximumHealth / 2);

                    SetHealth(target, openingHealth);

                    target.Heal(requested);

                    var restored = Health(target) - openingHealth;

                    if (restored < 0 || Health(target) > maximumHealth)
                        throw new InvalidOperationException("Forced healing probe produced invalid HP restoration.");

                    return restored;
                }

                case ElementalStatusEffectType.Blinded:
                {
                    var openingHealth = Health(target);

                    var hit = target.TakeDamage(new AttackDamage(requested, DamageType.Martial, requested, ElementType.Fire));

                    var resolved = (long)hit.FinalStandardDamage + hit.FinalElementalDamage;

                    var actual = (long)openingHealth - Math.Max(0, Health(target));

                    if (actual != resolved)
                        throw new InvalidOperationException("Forced incoming damage probe did not reconcile.");

                    return resolved;
                }

                case ElementalStatusEffectType.Corrupted:
                {
                    if (target is Monster monster)
                    {
                        var attack = monster.CreateBasicAttackDamage();

                        return attack.StandardDamage + attack.ElementalDamage;
                    }

                    var victim = NewMonster(level, random);

                    try
                    {
                        var result = player.Attack(victim);

                        return result.IncomingStandardDamage + result.IncomingElementalDamage;
                    }
                    finally
                    {
                        victim.ActiveEffectManager.ClearAll();
                        victim.ClearActionItems();
                        player.ClearActionItems();
                    }
                }

                default:
                    throw new ArgumentOutOfRangeException(nameof(element));
            }
        }
    }

    private static void ValidateStatusImpact(ElementalStatusEffectType status, decimal baseline,
        decimal afflicted, decimal magnitude)
    {
        if (baseline < 0M || afflicted < 0M || magnitude < 0M)
            throw new InvalidOperationException($"{status}: invalid forced status measurement.");

        if (status == ElementalStatusEffectType.Blinded)
        {
            if (afflicted < baseline)
                throw new InvalidOperationException("Blinded unexpectedly reduced incoming damage.");

            return;
        }

        if (afflicted > baseline)
            throw new InvalidOperationException($"{status}: status changed its measurement in the wrong direction.");

        switch (status)
        {
            case ElementalStatusEffectType.Charred:
            case ElementalStatusEffectType.Shocked:
            case ElementalStatusEffectType.Snared:

                ValidateEqual(
                    baseline - afflicted,
                    magnitude,
                    $"{status}: effective stat reduction does not match observed status magnitude.");

                break;

            case ElementalStatusEffectType.Frozen:
            case ElementalStatusEffectType.Corrupted:

                // Healing and damage may be affected by rounding or stat floors.
                // Validate direction here without assuming an undocumented power formula.
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(status));
        }
    }

    #endregion

    #region Support and Elemental Effect Overlap

    public static void AuditSupportOverlap()
    {
        var manager = new ActiveEffectManager();

        var first = new SupportSkill
        {
            Name = "Defense boost A",
            StatAffected = StatType.Defense,
            SupportEffect = SupportEffectType.Boost
        };

        var second = new SupportSkill
        {
            Name = "Defense boost B",
            StatAffected = StatType.Defense,
            SupportEffect = SupportEffectType.Boost
        };

        const decimal baseDefense = 20.50M;
        const decimal firstPower = 15.25M;
        const decimal secondPower = 15.50M;
        const decimal charredPower = 5.25M;

        manager.Register(new ActiveEffect(ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(first), firstPower, 2, sourceSkill: first));

        ValidateEqual(
            firstPower,
            manager.GetStatModifier(StatType.Defense, baseDefense),
            "Initial fractional support modifier did not reconcile.");

        var round = manager.CaptureRoundBasedEffects();

        manager.Register(new ActiveEffect(ActiveEffectType.SupportStatModifier,
            new SupportSkillEffectKey(second), secondPower, 2, sourceSkill: second));

        ValidateEqual(
            20.50M,
            manager.GetStatModifier(StatType.Defense, baseDefense),
            "Combined support modifiers did not respect the expected cap.");

        manager.Register(Status(ElementType.Fire, charredPower, 2));

        ValidateEqual(
            15.25M,
            manager.GetStatModifier(StatType.Defense, baseDefense),
            "Support cap plus Charred did not reconcile.");

        manager.TickRoundBased(round);

        if (manager.GetBySourceSkill(first).Single().RemainingDuration != 1 ||
            manager.GetBySourceSkill(second).Single().RemainingDuration != 2 ||
            manager.GetByType(ActiveEffectType.ElementalStatus).Single().RemainingDuration != 2)
        {
            throw new InvalidOperationException("Support round snapshot timing failed.");
        }

        ValidateEqual(
            15.25M,
            manager.GetStatModifier(StatType.Defense, baseDefense),
            "Round-based duration advancement unexpectedly changed modifier strength.");

        manager.TickTurnBased();

        if (manager.GetBySourceSkill(first).Single().RemainingDuration != 1 ||
            manager.GetBySourceSkill(second).Single().RemainingDuration != 2 ||
            manager.GetByType(ActiveEffectType.ElementalStatus).Single().RemainingDuration != 1)
        {
            throw new InvalidOperationException("Turn-based status tick changed support duration.");
        }

        manager.TickTurnBased();

        if (manager.GetByType(ActiveEffectType.ElementalStatus).Count != 0)
            throw new InvalidOperationException("Charred status did not expire.");

        ValidateEqual(
            20.50M,
            manager.GetStatModifier(StatType.Defense, baseDefense),
            "Support modifier was not restored after Charred expiration.");

        var nextRound = manager.CaptureRoundBasedEffects();

        manager.TickRoundBased(nextRound);

        if (manager.GetBySourceSkill(first).Count() != 0 ||
            manager.GetBySourceSkill(second).Single().RemainingDuration != 1)
        {
            throw new InvalidOperationException("Support expiration timing failed.");
        }

        ValidateEqual(
            secondPower,
            manager.GetStatModifier(StatType.Defense, baseDefense),
            "Remaining support modifier did not reconcile after partial expiration.");

        manager.TickRoundBased(manager.CaptureRoundBasedEffects());

        if (manager.ActiveEffects.Count != 0)
            throw new InvalidOperationException("Support effects failed to expire.");

        ValidateEqual(
            0M,
            manager.GetStatModifier(StatType.Defense, baseDefense),
            "Support modifier remained after all effects expired.");
    }

    #endregion
}