using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Reporting;
using ConsoleGame.GameDao.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using Microsoft.Extensions.DependencyInjection;
using static ConsoleGame.Diagnostics.Sampling.DiagnosticElementalCombatHelper;
using static ConsoleGame.Diagnostics.Reporting.ElementalCombatReporter;
using static ConsoleGame.Diagnostics.Validation.ElementalCombatValidator;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics;

public static class ElementalCombatDiagnostic
{
    private const decimal ValidationTolerance = 0.000001M;

    private const decimal VulnerabilityMultiplier = 1.5M;
    private const decimal ResilienceMultiplier = 0.5M;

    private const int MinimumRuneTier = 1;
    private const int MaximumRuneTier = 3;

    private static readonly string[] Relations = ["Neutral", "Vulnerable", "Resilient", "Dodged"];

    #region Diagnostic Orchestration

    public static void ElementalCombatDiagnosticLoop(IServiceProvider services, int iterations = 100,
        int maximumLevel = 20, int selectionSeed = 42, Action<string>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        if (maximumLevel is < 1 or > 30)
            throw new ArgumentOutOfRangeException(nameof(maximumLevel));

        using var scope = services.CreateScope();

        var provider = scope.ServiceProvider;

        var archetype = GetReferenceArchetype(provider);

        var runes = provider.GetRequiredService<IRecipeDao>().GetAllRecipes()
            .Select(r => r.Rune)
            .DistinctBy(r => r.Id)
            .OrderBy(r => r.Element)
            .ThenBy(r => r.Rarity)
            .ThenBy(r => r.Id)
            .ToList();

        var weapons = runes.OfType<WeaponRune>().ToList();
        var armor = runes.OfType<ArmorRune>().ToList();

        ValidateRuneDefinitions(weapons, armor);

        progress?.Invoke("[ElementalCombat] Running preliminary registration, lifecycle and status effect audits...");

        RunPreliminaryAudits(archetype, weapons, selectionSeed);

        PrintHeader(iterations, maximumLevel, selectionSeed, archetype.Name);

        Console.WriteLine(
            "Registration, repeated actual hits, independent element stacking, lethal interruption, boss transitions, cleanup and support overlap probes: PASSED");

        progress?.Invoke("[ElementalCombat] Preliminary audits passed.");

        var levels = new[] { 1, 5, 10, 15, 20, 25, 30, maximumLevel }
            .Where(level => level <= maximumLevel)
            .Distinct()
            .Order()
            .ToArray();

        var elements = Enum.GetValues<ElementType>();

        var threats = Enum.GetValues<ThreatLevel>()
            .Where(threat => threat != ThreatLevel.Low)
            .ToArray();

        var totalConfigurations = CalculateConfigurationCount(levels, elements, threats, weapons, armor);

        var reportInterval = Math.Max(1, totalConfigurations / 100);

        var reporter = new DiagnosticProgressReporter("ElementalCombat", totalConfigurations, progress, reportInterval);

        Console.WriteLine("Sampled levels: " + string.Join(", ", levels));

        reporter.Report(
            $"{levels.Length} sampled levels | {weapons.Count} weapon runes | {armor.Count} armor runes | {totalConfigurations:N0} configurations");

        foreach (var level in levels)
        {
            Console.WriteLine($"\n================ LEVEL {level:D2} ================");

            RunOutgoingProfiles(archetype, weapons, level, iterations, selectionSeed, reporter);

            RunIncomingProfiles(archetype, armor, elements, threats, level, iterations, selectionSeed, reporter);

            RunForcedStatusProfiles(archetype, weapons, level, selectionSeed, reporter);

            Console.WriteLine($"Level {level}: validation PASSED");

            reporter.Report($"Level {level:D2} completed and passed validation.");
        }

        if (reporter.Completed != reporter.Total)
        {
            throw new InvalidOperationException(
                $"Elemental combat configuration count mismatch. Expected {reporter.Total}, completed {reporter.Completed}.");
        }

        PrintFooter();

        reporter.Report(
            $"All {reporter.Completed:N0} elemental combat configurations completed and passed validation.");
    }

    #endregion

    #region Initialization

    private static Archetype GetReferenceArchetype(IServiceProvider provider)
    {
        var archetypes = provider.GetRequiredService<IArchetypeDao>().GetAllArchetypes()
            .Where(a => a.IsCore)
            .OrderBy(a => a.Name)
            .ToList();

        return archetypes.FirstOrDefault(a => a.ArchetypeType == ArchetypeType.Martial)
               ?? archetypes.FirstOrDefault()
               ?? throw new InvalidOperationException("No core archetypes.");
    }

    private static void ValidateRuneDefinitions(IReadOnlyCollection<WeaponRune> weapons,
        IReadOnlyCollection<ArmorRune> armor)
    {
        if (weapons.Count == 0 || armor.Count == 0)
            throw new InvalidOperationException("Missing recipe-linked weapon or armor rune definitions.");

        if (weapons.Any(r => r.Power <= 0) || armor.Any(r => r.Power <= 0))
            throw new InvalidOperationException("Recipe-linked rune definitions contain invalid power.");

        if (weapons.Any(r => r.Duration <= 0))
            throw new InvalidOperationException("Weapon rune definitions contain invalid duration.");

        foreach (var rune in weapons)
        {
            var chance = (decimal)rune.StatusEffectChance;

            if (chance is < 0M or > 100M)
            {
                throw new InvalidOperationException(
                    $"Weapon rune {rune.Id} contains an invalid status application probability.");
            }
        }

        foreach (var element in Enum.GetValues<ElementType>())
        {
            if (!weapons.Any(r => r.Element == element))
                throw new InvalidOperationException($"Missing weapon rune element {element}.");

            if (!armor.Any(r => r.Element == element))
                throw new InvalidOperationException($"Missing armor rune element {element}.");
        }

        foreach (var rune in weapons)
        {
            for (var tier = MinimumRuneTier; tier <= MaximumRuneTier; tier++)
            {
                if (rune.Use(tier) <= 0)
                    throw new InvalidOperationException($"Invalid weapon rune power: rune {rune.Id}, tier {tier}.");
            }
        }

        foreach (var rune in armor)
        {
            for (var tier = MinimumRuneTier; tier <= MaximumRuneTier; tier++)
            {
                if (rune.Use(tier) <= 0)
                    throw new InvalidOperationException($"Invalid armor rune power: rune {rune.Id}, tier {tier}.");
            }
        }
    }

    private static int CalculateConfigurationCount(IReadOnlyCollection<int> levels,
        IReadOnlyCollection<ElementType> elements, IReadOnlyCollection<ThreatLevel> threats,
        IReadOnlyCollection<WeaponRune> weapons, IReadOnlyCollection<ArmorRune> armor)
    {
        var tierCount = MaximumRuneTier - MinimumRuneTier + 1;

        checked
        {
            // Every weapon rune, tier and elemental interaction.
            var outgoingConfigurations = weapons.Count * tierCount * Relations.Length;

            // Three baseline profiles per element/threat:
            // Unruned, Dodged and FourNonmatching.
            // Each matching armor rune/tier contributes OneMatching and FourMatching.
            var incomingConfigurations = elements.Sum(element =>
                threats.Count * (3 + armor.Count(r => r.Element == element) * tierCount * 2));

            // Forced status on the player and a synthetic monster.
            var statusConfigurations = weapons.Count * tierCount * 2;

            var configurationsPerLevel = outgoingConfigurations + incomingConfigurations + statusConfigurations;

            return levels.Count * configurationsPerLevel;
        }
    }

    #endregion

    #region Preliminary Audits

    private static void RunPreliminaryAudits(Archetype archetype, IReadOnlyCollection<WeaponRune> weapons,
        int selectionSeed)
    {
        foreach (var element in Enum.GetValues<ElementType>())
        {
            AuditRegistration(element, true);
            AuditRegistration(element, false);
        }

        AuditLifecycle(archetype, selectionSeed);

        AuditSupportOverlap();

        foreach (var rune in weapons.GroupBy(r => r.Element).Select(group => group.First()))
            AuditRepeatedHits(archetype, rune, selectionSeed);
    }

    #endregion

    #region Outgoing Elemental Profiles

    private static void RunOutgoingProfiles(Archetype archetype, IReadOnlyCollection<WeaponRune> weapons,
        int level, int iterations, int selectionSeed, DiagnosticProgressReporter reporter)
    {
        Console.WriteLine("\nOUTGOING — WEAPON RUNES (all recipe-linked definitions, tiers 1–3)");

        PrintTableHeader();

        foreach (var rune in weapons)
        {
            for (var tier = MinimumRuneTier; tier <= MaximumRuneTier; tier++)
            {
                var rng = new ProbeRandom(selectionSeed);

                var player = NewPlayer(archetype, level, rng);

                var weapon = EquipWeapon(player, rng, rune, tier);

                foreach (var relation in Relations)
                {
                    var profile = $"{rune.Id}/{rune.Element}/{rune.Rarity}/T{tier}/{relation}";

                    var row = new ElementalCombatStats();

                    var targetRandom = new ProbeRandom(selectionSeed, relation == "Dodged");

                    for (var i = 0; i < iterations; i++)
                        ObserveWeapon(player, weapon, rune, level, relation, targetRandom, row);

                    ValidateOutgoingProfile(profile, row, weapon, rune, tier, relation, iterations);

                    PrintRow(profile, row, (decimal)rune.StatusEffectChance);

                    reporter.Advance(
                        $"L{level:D2} | Outgoing | {rune.Element} | {rune.Rarity} | T{tier} | {relation}");
                }
            }
        }
    }

    private static void ValidateOutgoingProfile(string profile, ElementalCombatStats row, Weapon weapon,
        WeaponRune rune, int tier, string relation, int iterations)
    {
        var dodged = relation == "Dodged";
        var resilient = relation == "Resilient";

        ValidateSingleHit(row, iterations, dodged, resilient);

        var power = (decimal)rune.Use(tier);

        var expectedMitigatedDirect = relation switch
        {
            "Dodged" => 0M,
            "Resilient" => power * ResilienceMultiplier,
            "Vulnerable" => power * VulnerabilityMultiplier,
            "Neutral" => power,
            _ => throw new ArgumentOutOfRangeException(nameof(relation))
        };

        var expectedDirect = RoundExpectedDamage(expectedMitigatedDirect);

        ValidateConstantMeasurement(row.RawDirect, power, iterations, $"{profile}: raw direct elemental damage");

        ValidateConstantMeasurement(row.Direct, expectedDirect, iterations, $"{profile}: resolved direct elemental damage");

        ValidateExpectedEligibility(profile, row, expectedDirect, iterations);

        if (row.DotApplications == 0)
            return;

        var expectedRawTick = (decimal)weapon.GetEquippedRuneDoT().dotDamage;

        // Retain the existing distinction between direct resilience and DoT resilience.
        // Resilient targets completely prevent weapon rune DoT in these profiles.
        var expectedMitigatedTick = relation switch
        {
            "Resilient" => 0M,
            "Vulnerable" => expectedRawTick * VulnerabilityMultiplier,
            "Neutral" => expectedRawTick,
            _ => throw new InvalidOperationException($"Unexpected DoT relation: {relation}.")
        };

        ValidateExpectedDoTDamage(profile, row, expectedRawTick, expectedMitigatedTick);
    }

    #endregion

    #region Incoming Elemental Profiles

    private static void RunIncomingProfiles(Archetype archetype, IReadOnlyCollection<ArmorRune> armor,
        IReadOnlyCollection<ElementType> elements, IReadOnlyCollection<ThreatLevel> threats,
        int level, int iterations, int selectionSeed, DiagnosticProgressReporter reporter)
    {
        Console.WriteLine("\nINCOMING — MONSTER BASIC ATTACKS (controlled threat/power)");

        PrintTableHeader();

        foreach (var element in elements)
        {
            foreach (var threat in threats)
            {
                var chance = GetExpectedMonsterStatusChance(threat);

                RunProfile("Unruned", null, MinimumRuneTier, 0);

                RunProfile("Dodged", null, MinimumRuneTier, 0, true);

                foreach (var rune in armor.Where(r => r.Element == element))
                {
                    for (var tier = MinimumRuneTier; tier <= MaximumRuneTier; tier++)
                    {
                        RunProfile($"{rune.Id}/{rune.Rarity}/T{tier}/OneMatching", rune, tier, 1);

                        RunProfile($"{rune.Id}/{rune.Rarity}/T{tier}/FourMatching", rune, tier, 4);
                    }
                }

                var nonmatching = armor.FirstOrDefault(r => r.Element != element)
                    ?? throw new InvalidOperationException($"Missing nonmatching armor rune for {element}.");

                RunProfile($"{nonmatching.Element}/FourNonmatching", nonmatching, MaximumRuneTier, 4);

                void RunProfile(string profile, ArmorRune? rune, int tier, int matchingSlots, bool dodge = false)
                {
                    var label = $"{element}/{threat}/{profile}";

                    var row = SampleIncomingProfile(archetype, rune, tier, matchingSlots, level,
                        element, threat, iterations, selectionSeed, dodge);

                    ValidateIncomingProfile(label, row, rune, tier, matchingSlots, level, element, dodge, iterations);

                    PrintRow(label, row, chance);

                    reporter.Advance($"L{level:D2} | Incoming | {element} | {threat} | {profile}");
                }
            }
        }
    }

    private static ElementalCombatStats SampleIncomingProfile(Archetype archetype, ArmorRune? rune,
        int tier, int matchingSlots, int level, ElementType element, ThreatLevel threat,
        int iterations, int selectionSeed, bool dodge)
    {
        var rng = new ProbeRandom(selectionSeed, dodge);

        var player = NewPlayer(archetype, level, rng);

        EquipArmor(player, rng, rune, tier, matchingSlots);

        FillUnrunedArmorSlots(player, rng, level, matchingSlots);

        // Each profile receives the same initial monster status RNG seed.
        // Fully mitigated attacks may not consume a status proc roll.
        var attacker = NewMonster(level, new ProbeRandom(selectionSeed) { SampleStatus = true });

        attacker.ThreatLevel = threat;
        attacker.AttackElement = attacker.Affinity = element;
        attacker.ElementalPower = level + 2;

        var row = new ElementalCombatStats();

        for (var i = 0; i < iterations; i++)
            ObserveMonster(attacker, player, row);

        return row;
    }

    private static void FillUnrunedArmorSlots(Player player, ProbeRandom rng, int level, int occupiedSlots)
    {
        var slots = Enum.GetValues<ArmorType>();

        if (occupiedSlots < 0 || occupiedSlots > slots.Length)
            throw new ArgumentOutOfRangeException(nameof(occupiedSlots));

        // Preserve identical underlying armor statistics across rune configurations.
        foreach (var slot in slots.Skip(occupiedSlots))
        {
            var item = new Armor(rng)
            {
                Name = $"Unruned {slot}",
                ItemType = "Armor",
                RequiredLevel = level,
                ArmorType = slot,
                DefensePower = level,
                Resistance = level,
                Durability = Item.MAX_DURABILITY,
                Weight = 1,
                Value = 1
            };

            player.Inventory.AddItem(item);
            player.Equip(item);
        }
    }

    private static decimal GetExpectedMonsterStatusChance(ThreatLevel threat)
    {
        return threat switch
        {
            ThreatLevel.Medium => 5M,
            ThreatLevel.High => 10M,
            ThreatLevel.Elite => 20M,
            ThreatLevel.Boss => 30M,
            _ => throw new ArgumentOutOfRangeException(nameof(threat))
        };
    }

    private static void ValidateIncomingProfile(string profile, ElementalCombatStats row, ArmorRune? rune,
        int tier, int matchingSlots, int level, ElementType element, bool dodge, int iterations)
    {
        ValidateSingleHit(row, iterations, dodge);

        var elementalPower = level + 2M;

        var resilience = rune?.Element == element
            ? (decimal)rune.Use(tier) * matchingSlots
            : 0M;

        var expectedMitigatedDirect = dodge
            ? 0M
            : Math.Max(0M, elementalPower - resilience);

        var expectedDirect = RoundExpectedDamage(expectedMitigatedDirect);

        ValidateConstantMeasurement(row.Direct, expectedDirect, iterations, $"{profile}: armor rune direct mitigation");

        ValidateExpectedEligibility(profile, row, expectedDirect, iterations);

        if (row.DotApplications == 0)
            return;

        var expectedRawTick = GetExpectedMonsterRawDoTDamage(elementalPower);

        var expectedMitigatedTick = Math.Max(0M, expectedRawTick - resilience);

        ValidateExpectedDoTDamage(profile, row, expectedRawTick, expectedMitigatedTick);
    }

    private static decimal GetExpectedMonsterRawDoTDamage(decimal elementalPower)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(elementalPower);

        return Math.Max(1M, elementalPower / 4M);
    }

    #endregion

    #region Forced Status Profiles

    private static void RunForcedStatusProfiles(Archetype archetype, IReadOnlyCollection<WeaponRune> weapons,
        int level, int selectionSeed, DiagnosticProgressReporter reporter)
    {
        Console.WriteLine(
            "\nFORCED STATUS PROBES | target | rune rarity/tier | status | power | duration | baseline | afflicted | expired");

        foreach (var rune in weapons)
        {
            for (var tier = MinimumRuneTier; tier <= MaximumRuneTier; tier++)
            {
                var rng = new ProbeRandom(selectionSeed);

                var player = NewPlayer(archetype, level, rng);

                var weapon = EquipWeapon(player, rng, rune, tier);

                var power = weapon.GetEquippedRuneStatusEffectPower();

                var target = NewMonster(level, rng);

                target.AttackElement = rune.Element;
                target.ElementalPower = level + 2;

                foreach (var subject in new ITargetable[] { player, target })
                {
                    var result = MeasureStatus(subject, player, rune.Element, power, rune.Duration, level, rng);

                    Console.WriteLine(
                        $"{subject.GetType().Name} | {rune.Element}/{rune.Rarity}/T{tier} | {GetStatusEffectType(rune.Element)} | {power:F2} | {rune.Duration} | {result.Baseline} | {result.Afflicted} | {result.Expired}");

                    reporter.Advance(
                        $"L{level:D2} | Status probe | {subject.GetType().Name} | {rune.Element} | {rune.Rarity} | T{tier}");
                }
            }
        }
    }

    #endregion

    #region Expected Damage Validation

    private static void ValidateExpectedEligibility(string profile, ElementalCombatStats row,
        int expectedDirect, int iterations)
    {
        var expectedEligibleHits = expectedDirect > 0 ? iterations : 0;

        if (row.EligibleHits != expectedEligibleHits)
        {
            throw new InvalidOperationException(
                $"{profile}: elemental eligibility mismatch. Expected {expectedEligibleHits}, observed {row.EligibleHits}.");
        }

        if (row.DotApplications != expectedEligibleHits)
        {
            throw new InvalidOperationException(
                $"{profile}: DoT application mismatch. Expected {expectedEligibleHits}, observed {row.DotApplications}.");
        }

        if (expectedEligibleHits == 0 && row.StatusApplications != 0)
            throw new InvalidOperationException($"{profile}: status applied without eligible elemental damage.");
    }

    private static void ValidateExpectedDoTDamage(string profile, ElementalCombatStats row,
        decimal expectedRaw, decimal expectedMitigated)
    {
        if (expectedRaw < 0M || expectedMitigated < 0M)
            throw new InvalidOperationException($"{profile}: invalid expected DoT damage.");

        var expectedFinal = RoundExpectedDamage(expectedMitigated);

        var expectedPrevented = Math.Max(0M, expectedRaw - expectedMitigated);

        var expectedAmplified = Math.Max(0M, expectedMitigated - expectedRaw);

        var expectedRounding = expectedFinal - expectedMitigated;

        ValidateConstantMeasurement(row.RawDot, expectedRaw, row.Ticks, $"{profile}: raw DoT damage");

        ValidateConstantMeasurement(row.MitigatedDot, expectedMitigated, row.Ticks, $"{profile}: mitigated DoT damage");

        ValidateConstantMeasurement(row.FinalDot, expectedFinal, row.Ticks, $"{profile}: final DoT damage");

        ValidateConstantMeasurement(row.Prevented, expectedPrevented, row.Ticks, $"{profile}: prevented DoT damage");

        ValidateConstantMeasurement(row.Amplified, expectedAmplified, row.Ticks, $"{profile}: amplified DoT damage");

        ValidateConstantMeasurement(row.DotRoundingAdjustment, expectedRounding, row.Ticks, $"{profile}: DoT rounding adjustment");

        var expectedZeroTicks = expectedFinal == 0 ? row.Ticks : 0L;

        if (row.ZeroTicks != expectedZeroTicks)
        {
            throw new InvalidOperationException(
                $"{profile}: zero-damage tick count mismatch. Expected {expectedZeroTicks}, observed {row.ZeroTicks}.");
        }

        if (row.FinalDot.Sum != row.Dot.Sum)
            throw new InvalidOperationException($"{profile}: per-tick and per-sample DoT damage do not reconcile.");

        if (row.DotHealthRemoved != row.FinalDot.Sum)
            throw new InvalidOperationException($"{profile}: resolved DoT damage does not match actual HP removal.");

        if (row.DotOverkill != 0)
            throw new InvalidOperationException($"{profile}: unexpected DoT overkill in synthetic profile.");
    }

    private static void ValidateConstantMeasurement(DiagnosticMetric metric, decimal expected, long expectedCount,
        string description)
    {
        if (metric.Count != expectedCount)
        {
            throw new InvalidOperationException(
                $"{description}: sample count mismatch. Expected {expectedCount}, observed {metric.Count}.");
        }

        if (expectedCount == 0)
        {
            if (metric.Sum != 0M)
                throw new InvalidOperationException($"{description}: measurement total exists without samples.");

            return;
        }

        if (Math.Abs(metric.Minimum - expected) > ValidationTolerance ||
            Math.Abs(metric.Maximum - expected) > ValidationTolerance)
        {
            throw new InvalidOperationException(
                $"{description}: expected {expected}, observed minimum={metric.Minimum}, maximum={metric.Maximum}.");
        }

        var expectedTotal = expected * expectedCount;

        if (Math.Abs(metric.Sum - expectedTotal) > ValidationTolerance)
        {
            throw new InvalidOperationException(
                $"{description}: total mismatch. Expected {expectedTotal}, observed {metric.Sum}.");
        }
    }

    private static int RoundExpectedDamage(decimal damage)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(damage);

        return checked((int)Math.Round(damage, MidpointRounding.AwayFromZero));
    }

    #endregion
}