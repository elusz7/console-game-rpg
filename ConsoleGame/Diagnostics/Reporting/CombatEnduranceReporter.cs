using ConsoleGame.Diagnostics.Random;
using ConsoleGame.Diagnostics.Validation;
using System.Globalization;
using ConsoleGame.Diagnostics.Combat;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Progression;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Monsters;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticRecoveryHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using ConsoleGame.Diagnostics.Models.Stats.Monsters;

namespace ConsoleGame.Diagnostics.Reporting;

public static class CombatEnduranceReporter
{
    public static void PrintSharedWorldEvents(int archetypeId, CombatPolicy policy,
        EquipmentProgressionPolicy progression,
        AdaptivePurchasingStrategy strategy, IReadOnlyList<DiagnosticWorldFingerprintResult> events)
    {
        ArgumentNullException.ThrowIfNull(events);

        var uniqueEvents = events.Select(e => (e.Scenario, e.EventIdentity)).Distinct().Count();
        var sharedObservations = events.Count(e => e.Scope == DiagnosticWorldFingerprintScope.SharedWorld);
        var archetypeSpecificObservations =
            events.Count(e => e.Scope == DiagnosticWorldFingerprintScope.ArchetypeSpecific);

        Console.WriteLine(
            $"SHARED WORLD | ArchetypeId={archetypeId} | Policy={policy} | Progression={progression} | Strategy={(progression == EquipmentProgressionPolicy.Adaptive ? strategy.ToString() : "N/A")} | Events={uniqueEvents} | Observations={events.Count} | SharedObservations={sharedObservations} | ArchetypeSpecificObservations={archetypeSpecificObservations}");

        foreach (var observation in events)
            DiagnosticWorldFingerprintHelper.WriteResult(Console.Out, observation);
    }

    public static void PrintSharedWorldValidation(SharedWorldValidationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var status = result.HasPairedSharedObservations
            ? "PASSED"
            : result.HasPairedArchetypeSpecificObservations
                ? "ARCHETYPE-SPECIFIC MATCHES ONLY"
                : result.ComparedEventSeeds > 0
                    ? "SEED MATCHES ONLY"
                    : "NO PAIRED EVENTS";

        Console.WriteLine();
        Console.WriteLine("SHARED-WORLD VALIDATION");
        Console.WriteLine(new string('-', 100));

        Console.WriteLine($"Shared-world validation: {status}");
        Console.WriteLine($"Simulations validated: {result.Simulations:N0}");
        Console.WriteLine($"Unique generation events: {result.UniqueEvents:N0}");
        Console.WriteLine($"Matching repeated event seeds: {result.ComparedEventSeeds:N0}");
        Console.WriteLine($"Total unique fingerprint observations: {result.UniqueObservations:N0}");
        Console.WriteLine($"Total matching repeated observations: {result.ComparedEvents:N0}");
        Console.WriteLine($"Total unpaired observations: {result.UnpairedObservations:N0}");

        Console.WriteLine();
        Console.WriteLine("Shared content:");
        Console.WriteLine($"  Unique observations: {result.UniqueSharedObservations:N0}");
        Console.WriteLine($"  Matching repeated observations: {result.ComparedSharedObservations:N0}");
        Console.WriteLine($"  Unpaired observations: {result.UnpairedSharedObservations:N0}");

        Console.WriteLine();
        Console.WriteLine("Archetype-specific content:");
        Console.WriteLine($"  Unique observations: {result.UniqueArchetypeSpecificObservations:N0}");
        Console.WriteLine($"  Matching repeated observations: {result.ComparedArchetypeSpecificObservations:N0}");
        Console.WriteLine($"  Unpaired observations: {result.UnpairedArchetypeSpecificObservations:N0}");

        Console.WriteLine();
        Console.WriteLine("Validation interpretation:");
        Console.WriteLine("  Event seed matches establish common deterministic generation inputs.");
        Console.WriteLine("  Shared fingerprints validate content expected to remain equivalent.");
        Console.WriteLine("  Archetype-specific fingerprints validate repeatability within equivalent configurations.");
        Console.WriteLine("  Nonzero archetype scaling may produce different monster statistics.");
        Console.WriteLine(
            "  Adventure population composition may vary because production generation uses scaled monster statistics.");
        Console.WriteLine("  Conditional events and different survival lengths may produce unpaired observations.");
        Console.WriteLine("  Unpaired observations do not independently indicate validation failures.");
        Console.WriteLine("  Matching event seeds alone do not establish identical generated content.");
        Console.WriteLine();
    }

    public static void PrintHeader(int iterations, int maximumLevel, AdventureMode adventureMode,
        EquipmentProgressionPolicy progressionPolicy = EquipmentProgressionPolicy.Benchmark,
        AdaptiveProgressionOptions? adaptiveOptions = null)
    {
        Console.WriteLine("================ COMBAT ENDURANCE DIAGNOSTIC ================");
        Console.WriteLine($"Adventure mode: {adventureMode}");
        if (progressionPolicy == EquipmentProgressionPolicy.Adaptive)
            Console.WriteLine(
                $"Adaptive purchasing strategy: {adaptiveOptions?.PurchasingStrategy ?? AdaptivePurchasingStrategy.ReserveFirst}");
        Console.WriteLine(
            $"Campaigns per archetype/policy: {iterations:N0}; floors: 1-{maximumLevel}; round limit: {DiagnosticCombatSimulator.MAXIMUM_ROUNDS}");

        Console.WriteLine();
        Console.WriteLine("COMBAT AND RECOVERY");
        Console.WriteLine("Rest policy: Between encounters.");
        Console.WriteLine("Resource power fully recovered before each encounter.");
        Console.WriteLine("Combat-only consumables; real floor generation; no persistence.");
        Console.WriteLine("Entrance and merchant assumed safely accessible between encounters.");
        Console.WriteLine("Rooms visited in ascending threat order, then living monster count.");
        Console.WriteLine("Targets selected by lowest current health.");
        Console.WriteLine("Skill damage previews use production percentage-based calculations.");
        Console.WriteLine("Support skills and consumables permit a follow-up basic attack.");
        Console.WriteLine("Elemental damage-over-time: Enabled through production combat processing.");
        Console.WriteLine("DoT damage, mitigation, amplification and lethal ticks are tracked separately.");
        Console.WriteLine(
            "Combat calculations preserve decimal precision until final damage or restoration is applied.");
        Console.WriteLine("Resolved damage and actual restored HP are integer quantities.");
        Console.WriteLine(
            "Healing tracks requested power, prevention, overhealing, signed rounding and actual restoration.");
        Console.WriteLine("Rounding adjustments are recorded separately from wasted healing power.");
        Console.WriteLine("Resolved damage may include overkill; actual HP damage excludes overkill.");
        Console.WriteLine("Monster strategy observations distinguish attack attempts from support activations.");
        Console.WriteLine("Combat death attribution distinguishes direct attacks, DoT and posthumous DoT.");

        Console.WriteLine();
        Console.WriteLine("EQUIPMENT AND ENCHANTMENT");
        var focused = progressionPolicy == EquipmentProgressionPolicy.Adaptive &&
                      adaptiveOptions?.IsEquipmentFocused == true;
        if (focused)
        {
            Console.WriteLine(
                "Equipment selection uses contextual outgoing damage and marginal whole-loadout mitigation; observed enemies and public profile samples only.");
            Console.WriteLine(
                "The investment model estimates basic-attack exposure, not a full skill/DoT combat simulation.");
        }
        else
        {
            Console.WriteLine("Weapon selection considers standard attack and attached rune power.");
            Console.WriteLine("Armor selection considers standard mitigation and 50% of attached rune power.");
        }

        Console.WriteLine("Equal equipment scores favor non-critical durability, then currently equipped equipment.");
        Console.WriteLine($"Equipment progression policy: {progressionPolicy}");
        if (progressionPolicy == EquipmentProgressionPolicy.Adaptive)
        {
            Console.WriteLine(
                "Adaptive: safe merchant visits at floor entry and after victories; compare current gear, purchases and expected enchantment gains; paid weapon and armor enchantments.");
            Console.WriteLine(
                "Adaptive BasicOnly does not purchase combat supplies; Basic/Skills use power-aware health and repair purchasing; existing resource purchasing rules are retained.");

            Console.WriteLine();
            Console.WriteLine("ADAPTIVE HEALTH SUPPLY POLICY");
            Console.WriteLine(
                $"Emergency health reserve: {DiagnosticHealthSupplyHelper.EmergencyHealthCharges} charges.");
            Console.WriteLine($"Preferred health reserve: {DiagnosticHealthSupplyHelper.TargetHealthCharges} charges.");
            Console.WriteLine(
                $"Target peak useful healing: {DiagnosticHealthSupplyHelper.TargetPeakPowerRatio:P0} of maximum health.");
            Console.WriteLine(
                $"Target total useful healing potential: {DiagnosticHealthSupplyHelper.TargetReservePowerRatio:P0} of maximum health.");
            Console.WriteLine(
                "Ordinary health purchases above the preferred charge target must improve an existing reserve deficiency.");
            Console.WriteLine(
                "Ordinary paid health replacements must reduce a reserve deficiency without worsening another.");
            Console.WriteLine(
                "Normal health upgrades require at least two additional useful healing power and a 25% relative improvement.");
            Console.WriteLine(
                "Emergency health transactions may bypass normal upgrade requirements when they improve actionable health deficiencies.");
            Console.WriteLine(
                "Health preparation considers general reserve adequacy and threat-relative single-charge restoration.");
            Console.WriteLine(
                "Health replacements preserve minimum charge availability and must not worsen existing reserve deficiencies.");
            Console.WriteLine(
                "Emergency replacements may exchange surplus total healing potential for stronger individual restoration.");
            Console.WriteLine(
                "Adequate general reserves permit paid replacements when actionable burst coverage improves.");
            Console.WriteLine(
                "Bursts exceeding maximum survivable health are reported separately and do not independently justify additional healing purchases.");

            Console.WriteLine();
            Console.WriteLine("ADAPTIVE REPAIR SUPPLY POLICY");
            Console.WriteLine(
                $"Preferred repair charges: {DiagnosticRepairSupplyHelper.MinimumRepairCharges}, or {DiagnosticRepairSupplyHelper.PreferredRepairCharges} when repairable equipped gear is critical.");
            Console.WriteLine(
                "Repair reserve power accounts for repairable equipped items and their critical durability deficits.");
            Console.WriteLine("Useful repair power is capped at maximum equipment durability minus one.");
            Console.WriteLine(
                "Normal repair upgrades require at least two additional useful restoration power and a 25% relative improvement; emergency coverage improvements bypass this peak upgrade test.");
            Console.WriteLine(
                "Repair replacements preserve minimum charge availability and useful restoration potential.");
            Console.WriteLine(
                "Normal paid repair replacements must reduce at least one reserve deficiency without worsening another; emergency replacements must improve uncovered critical coverage.");
            Console.WriteLine(
                "Adequate normal repair reserves permit only free or profitable normal replacements; emergency coverage is evaluated separately.");
            Console.WriteLine(
                "Emergency repair shortages occur when existing supplies cannot cover critical equipment durability deficits under the coverage estimate.");
            Console.WriteLine("Emergency repair coverage uses greedy allocation of available repair charges.");
            Console.WriteLine("Emergency repair transactions must improve projected emergency coverage.");
            Console.WriteLine("Broken equipment cannot be repaired; reserve targets exclude broken items.");
            Console.WriteLine(
                "Adaptive repair purchasing caps (configured options below) apply to projected charges; loot is unrestricted and over-cap non-increasing exchanges remain possible.");
            Console.WriteLine(
                "With emergency health charge shortage, only emergency repairs or non-increasing free/profitable exchanges are considered; paid ordinary repair replacements are blocked during actionable health deficiencies.");
            if (focused && adaptiveOptions?.AllowInitialRepairReserveException == true)
                Console.WriteLine(
                    "EquipmentFocused permits a narrow initial repair reserve exception when no affordable eligible health or suitable equipment alternative exists, subject to the health-deficient cap.");
            Console.WriteLine(
                "Emergency repair transactions must reduce uncovered critical deficits and respect the emergency charge cap (except non-increasing exchanges).");
            Console.WriteLine(focused
                ? "Ordinary minimum replenishment follows permanent investment and necessary backup purchasing. Preferred reserve targets remain unchanged for reporting."
                : "Before equipment progression, ordinary repair replenishment targets three charges subject to the applicable cap; health replenishment targets the configured minimum. Preferred reserve targets remain unchanged for later purchases and reporting.");

            Console.WriteLine();
            Console.WriteLine("ADAPTIVE MERCHANT PRIORITIES");
            if (focused)
            {
                Console.WriteLine(
                    "Missing primary acquisition, credible emergency supply needs, then competing permanent equipment investments.");
                Console.WriteLine(
                    "Weapon and armor purchases/enchantments compete on risk-adjusted projected combat benefit, durability and executable net cost.");
                Console.WriteLine(
                    "Buy first, equip, then sell eligible displaced equipment; gross affordability and capacity are required.");
                Console.WriteLine(
                    "Equipment restocks are reconsidered within bounded transaction limits; necessary backups and minimum ordinary reserves follow permanent investments.");
                Console.WriteLine(
                    "Preferred reserve and discretionary purchases respect a per-visit savings floor instead of a level-based weapon gold reserve.");
                Console.WriteLine(
                    "Investment planning uses up to 24 previous enemy samples within two floors, blended equally with the public envelope when available; no future enemy previews.");
            }
            else
            {
                Console.WriteLine(
                    "Missing primary weapon acquisition precedes emergency supplies; emergency supplies precede discretionary equipment progression.");
                Console.WriteLine("Backup weapon acquisition precedes discretionary equipment progression.");
                Console.WriteLine(
                    "Vacant armor slots and minimum charge replenishment precede equipment upgrades; ordinary reserve quality improvements and remaining preferred charges follow equipment.");
                Console.WriteLine(
                    "Supply deficiencies are reconsidered after permanent equipment progression, followed by discretionary supply purchases.");
                Console.WriteLine("Discretionary consumable priority: health, durability, resource.");
                Console.WriteLine(
                    "Discretionary armor and consumable purchasing respects a conditional weapon gold reserve; emergency supply purchases and weapon options can use available gold.");
                Console.WriteLine(
                    "New consumable restocks may be reconsidered within bounded purchase passes; equipment restocks wait until the next visit.");
            }

            Console.WriteLine();
            Console.WriteLine("ADAPTIVE EQUIPMENT MAINTENANCE");
            Console.WriteLine(
                "Healthy alternatives may replace endangered equipment; imminent weapon breakage relaxes the normal alternative score cutoff.");
            Console.WriteLine(
                $"Minimum alternative score ratio: {DiagnosticEquipmentHelper.MinimumSafeAlternativeScoreRatio:P0}.");
            Console.WriteLine(
                focused
                    ? "Backup retention and liquidation consider projected wear and the relative effectiveness of the spare; repair availability is not assumed."
                    : "Existing usable backups are retained by default; backup purchases consider carried durability without assuming timely repairs.");
            Console.WriteLine(
                "Critical weapon and armor repairs precede discretionary maintenance; ThreatAware emergencies suppress discretionary repair fallback.");

            Console.WriteLine();
            Console.WriteLine("ADAPTIVE RUNE PROGRESSION");
            Console.WriteLine(
                "All elements, all equipped slots, multiple useful crafts; effective power must increase for replacement; fuse unequipped surplus only.");
            if (focused)
                Console.WriteLine(
                    "Armor rune placement also evaluates the marginal reduction in elemental damage across the equipped loadout.");

            return;
        }

        Console.WriteLine("Weapon enchanting uses actual available gold, with at most one paid attempt per floor.");
        Console.WriteLine("Enchanting prioritizes usable equipped weapons below player level.");

        Console.WriteLine();
        Console.WriteLine("RUNE PROGRESSION");
        Console.WriteLine("Starter pack follows production merchant selection rules.");
        Console.WriteLine("Rune strategy: Dual-element specialization.");
        Console.WriteLine("Specialization initialized from the gifted starter rune.");
        Console.WriteLine("Weapon and armor elements are distinct and fixed throughout the campaign.");
        Console.WriteLine("Rune type preference alternates after successful crafting.");
        Console.WriteLine("Alternative rune type fallback enabled.");
        Console.WriteLine("Highest achievable rarity preferred; rarity downgrades disabled.");
        Console.WriteLine("Maximum one crafted rune per floor.");
        Console.WriteLine("Recipe-driven essence transmutation enabled.");
        Console.WriteLine("Automatic fusion uses unequipped copies only.");
        Console.WriteLine("Tier-dependent fusion reserve targets: 3, 9 and 27 equivalent Tier 1 copies.");
        Console.WriteLine("One primary runed armor piece; spare copies reserved for progression.");
        Console.WriteLine("Runes are equipped outside combat.");
    }

    public static void RecordProgressionEquipment(CombatEnduranceRunState state, CombatEnduranceStats s)
    {
        var p = state.Player;
        var previous = state.PreviousFloorEquipment;
        var current = new Dictionary<Item, int>(ReferenceEqualityComparer.Instance);
        s.EndCapacity += p.Inventory.Capacity;
        s.EndCarryingWeight += p.Inventory.GetCarryingWeight();
        foreach (var item in p.Equipment.OfType<Item>())
        {
            var rune = (item as IEquippable)?.EquippedRune;
            var consecutive = previous.GetValueOrDefault(item) + 1;
            current[item] = consecutive;
            s.EquipmentRetentionFloors += consecutive;
            s.EquipmentRetentionFloorSamples++;
            if (item is Weapon)
            {
                s.WeaponRetentionFloors += consecutive;
                s.WeaponRetentionFloorSamples++;
            }

            s.EndEquippedSlots++;
            if (rune != null) s.EndRunedSlots++;
            var power = item switch
            {
                Weapon w => $"ATK={w.AttackPower}",
                Armor a => $"{a.ArmorType} DEF={a.DefensePower} RES={a.Resistance}", _ => ""
            };
            var key =
                $"{item.Name} L{item.RequiredLevel} {power} DUR={item.Durability} | Rune: {(rune == null ? "None" : $"{rune.InventoryRune.Rune.Element} {rune.InventoryRune.Rune.Rarity} T{rune.Tier} power={rune.GetElementalPower()}")}";
            s.EndEquipmentSnapshots[key] = s.EndEquipmentSnapshots.GetValueOrDefault(key) + 1;
        }

        previous.Clear();
        foreach (var (item, floors) in current) previous[item] = floors;
    }

    private static void PrintProgressionDetails(CombatEnduranceStats[] rows)
    {
        Console.WriteLine(
            "\nEQUIPMENT PROGRESSION DETAILS (counts and gold totals across runs reaching each floor; snapshots include deaths)");
        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;
            Console.WriteLine(
                $"L{level:D2} Visits={s.MerchantVisits}; no superior weapon={s.NoSuperiorWeaponVisits}; no superior armor: {string.Join(", ", s.NoSuperiorArmorVisits.Select(x => $"{x.Key}={x.Value}"))}");
            Console.WriteLine(
                $"  Purchase over enchant={s.PurchasesOverEnchant}; enchant over purchase={s.EnchantsOverPurchase}; equipment spend={s.Equipment:F2}; sales={s.SaleRevenue:F2}; weapon/armor enchant spend={s.EnchantmentCost:F2}/{s.ArmorEnchantCost:F2}");
            Console.WriteLine(
                $"  Non-improving weapon/armor offers={s.NonImprovingWeaponOffers}/{s.NonImprovingArmorOffers}; purchased ATK/DEF/RES delta={s.WeaponPurchaseAttackGain}/{s.ArmorPurchaseDefenseGain}/{s.ArmorPurchaseResistanceGain}");
            Console.WriteLine(
                $"  Armor attempts/success/failure={s.ArmorEnchantAttempts}/{s.ArmorEnchantSuccesses}/{s.ArmorEnchantFailures}; DEF/RES gain={s.ArmorDefenseGained}/{s.ArmorResistanceGained}; failed cost={s.ArmorFailedEnchantCost:F2}");
            Console.WriteLine(
                $"  Runed slots={s.EndRunedSlots}/{s.EndEquippedSlots}; retained runed spare observations={s.RetainedRunedSpareObservations}; carrying weight/capacity={Ratio(s.EndCarryingWeight, s.Reached)}/{Ratio(s.EndCapacity, s.Reached)} (mean)");
            Console.WriteLine(
                $"  Opening/income (including sales)/end gold={s.StartingGold:F2}/{s.Income:F2}/{s.EndGold:F2}; unspent gold at visit end (sum of observations)={s.UnspentGoldAtVisitEnd:F2}");
            Console.WriteLine(
                $"  Consecutive floor-end retention, mean weapon/all items={Ratio(s.WeaponRetentionFloors, s.WeaponRetentionFloorSamples)}/{Ratio(s.EquipmentRetentionFloors, s.EquipmentRetentionFloorSamples)}");
            foreach (var (snapshot, count) in s.EndEquipmentSnapshots.OrderBy(x => x.Key,
                         StringComparer.OrdinalIgnoreCase))
                Console.WriteLine($"    {count}x {snapshot}");
        }
    }

    public static void PrintCombatState(Player p, IEnumerable<Monster> monsters)
    {
        Console.WriteLine(
            $"PLAYER: {p.Archetype.Name} L{p.Level} | HP {p.CurrentHealth}/{p.MaxHealth} | Resource {p.Archetype.CurrentResource}/{p.Archetype.MaxResource} | Gold {p.AvailableGold():F2}");
        Console.WriteLine(
            $"Attack {p.GetStat(StatType.Attack)} | Magic {p.GetStat(StatType.Magic)} | Defense {p.GetStat(StatType.Defense)} | Resistance {p.GetStat(StatType.Resistance)} | Speed {p.GetStat(StatType.Speed)} | Dodge {p.GetEffectiveDodgeChance():P2}");
        foreach (var item in p.Equipment.OfType<Item>())
        {
            var stats = item switch
            {
                Weapon w => $"Attack {w.AttackPower}, {w.DamageType}",
                Armor a => $"Defense {a.DefensePower}, Resistance {a.Resistance}",
                _ => ""
            };
            Console.WriteLine($"  {item.Name}: durability {item.Durability}/{Item.MAX_DURABILITY}, {stats}");
            if (item is IEquippable { EquippedRune: { } rune })
            {
                Console.WriteLine(
                    $"    Rune: {rune.InventoryRune.Rune.Name}, Tier {rune.Tier}, Element {rune.InventoryRune.Rune.Element}, Power {rune.GetElementalPower()}");
            }
        }

        foreach (var c in p.Inventory.Items.OfType<Consumable>())
            Console.WriteLine($"  {c.Name}: Power {c.Power}, Charges {c.Durability}");

        Console.WriteLine($"Ingredients: {p.Inventory.Ingredients.Sum(i => i.Quantity)}");
        Console.WriteLine($"Runes: {p.Inventory.Runes.Sum(r => r.Quantity)}");

        foreach (var rune in p.Inventory.Runes.Where(r => r.Quantity > 0))
        {
            Console.WriteLine(
                $"  {rune.Rune.Name}: Tier {rune.Tier}, Owned {rune.Quantity}, Available {rune.GetNumberOfUnequippedCopies()}");
        }

        foreach (var m in monsters)
            Console.WriteLine(
                $"  {m.Name} ({m.ThreatLevel}): HP {m.CurrentHealth}, Attack {m.AttackPower}, Defense {m.DefensePower}, Resistance {m.Resistance}, Speed {m.GetStat(StatType.Speed)}");
    }

    public static void ClearActions(Player p, IEnumerable<Monster> monsters, bool traceCombat)
    {
        var monsterList = monsters.ToList();

        if (traceCombat)
        {
            foreach (var action in p.ActionItems.Concat(monsterList.SelectMany(m => m.ActionItems)).OrderBy(a => a.Key))
                Console.WriteLine($"    {action.Value}");
        }

        p.ClearActionItems();

        foreach (var monster in monsterList)
            monster.ClearActionItems();
    }

    public static void Print(string name, CombatPolicy policy, CombatEnduranceStats[] rows, int iterations,
        EquipmentProgressionPolicy progressionPolicy = EquipmentProgressionPolicy.Benchmark,
        bool reportProgressionDetails = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        if (rows.Length < 2)
            throw new ArgumentException("Expected at least one diagnostic floor.", nameof(rows));

        Console.WriteLine(
            $"\n{name.ToUpperInvariant()} / {policy} — completed {rows[^1].Cleared}/{iterations} ({Pct(rows[^1].Cleared, iterations, "F1")}%)");

        PrintCombatProgression(rows);
        PrintCombatObservations(rows);
        PrintCombatEconomy(rows);

        PrintHealthRecovery(rows);
        PrintHealingAccounting(rows);
        PrintConsumableEfficiency(rows);

        PrintRepairSupplyAdequacy(rows, policy);
        PrintEncounterEquipmentReadiness(rows);
        PrintEncounterDeaths(rows);
        PrintCombatDeathAttribution(rows);

        PrintDamageComposition(rows);
        PrintDoTProgression(rows);
        PrintDoTElementProgression(rows);
        PrintMonsterStrategyProgression(rows);

        PrintWeaponEnchantmentProgression(rows);
        PrintInvestmentAccounting(rows);
        PrintEquippedWeaponProgression(rows);

        PrintIngredientProgression(rows);
        PrintRuneProgression(rows);
        PrintRuneCombatProgression(rows);
        PrintRuneRarityProgression(rows);
        PrintRuneOwnershipProgression(rows);

        PrintMonsterProgression(rows);
        PrintEncounterThreatProgression(rows);
        PrintMerchantProgression(rows);
        PrintDeathProgression(rows);
        PrintBossPreparation(rows);

        if (progressionPolicy == EquipmentProgressionPolicy.Adaptive)
        {
            PrintAdaptiveHealthPurchasing(rows);
            PrintHealthSupplyAdequacy(rows, policy);
            PrintAdaptiveRepairPurchasing(rows, policy);
            PrintEmergencyRepairPurchasing(rows, policy);
            PrintConsumableReplacementEconomy(rows, policy);

            if (policy != CombatPolicy.BasicOnly)
                PrintConsumableSpendingBreakdown(rows);

            PrintEquipmentMaintenance(rows);
            PrintMerchantEquipmentReadiness(rows);
            Console.WriteLine("\nADAPTIVE SUPPLY PURCHASE RESTRICTIONS");
            Console.WriteLine(
                "Offer evaluations may repeat across phases; rejection reasons may overlap. Exit visits count once per visit.");
            for (var level = 1; level < rows.Length; level++)
            {
                var r = rows[level];
                Console.WriteLine(
                    $"L{level:D2}: blocked repair offers={r.RepairPolicyBlockedOffers}; charge cap={r.RepairChargeCapBlockedOffers}; emergency health={r.RepairEmergencyHealthBlockedOffers}; paid replacement={r.RepairPaidReplacementBlockedOffers}; repair quality deferred={r.RepairQualityOffersDeferred}; health quality deferred={r.HealthQualityOffersDeferred}; policy-blocked exit visits={r.RepairPolicyBlockedExitVisits}");
            }

            Console.WriteLine(
                $"Totals: blocked repair offers={rows.Sum(r => r.RepairPolicyBlockedOffers)}; charge cap={rows.Sum(r => r.RepairChargeCapBlockedOffers)}; emergency health={rows.Sum(r => r.RepairEmergencyHealthBlockedOffers)}; paid replacement={rows.Sum(r => r.RepairPaidReplacementBlockedOffers)}; repair quality deferred={rows.Sum(r => r.RepairQualityOffersDeferred)}; health quality deferred={rows.Sum(r => r.HealthQualityOffersDeferred)}; policy-blocked exit visits={rows.Sum(r => r.RepairPolicyBlockedExitVisits)}");
        }

        Console.WriteLine("\nWEAPONLESS COMBAT AND CONTEXTUAL HEALTH PREPARATION");
        Console.WriteLine(
            "Stalls include weaponless stalls; unarmed basic attempts remain a separate historical counter.");
        for (var level = 1; level < rows.Length; level++)
        {
            var w = rows[level];
            Console.WriteLine(
                $"L{level:D2}: samples={w.WeaponlessObservationSamples}; unarmed entries={w.WeaponlessEncounterEntries}; weaponless encounters={w.WeaponlessEncounters}; periods={w.WeaponlessGracePeriodsStarted}; grace rounds={w.WeaponlessRounds}; longest={w.LongestWeaponlessGracePeriod}; turns={w.WeaponlessPlayerTurns}; damage/support skills={w.WeaponlessDamageSkillActivations}/{w.WeaponlessSupportActivations}; recoveries={w.WeaponlessRecoveries}; victories={w.WeaponlessVictories}; weaponless stalls={w.WeaponlessStalls}; unarmed basic attempts={w.NoWeaponBasicAttempts}");
            Console.WriteLine(
                $"  Health planning samples={w.HealthPreparationSamples}; burst covered={w.HealthBurstCoveredVisits}; actionable shortages={w.HealthBurstShortageVisits}; unsurvivable={w.HealthUnsurvivableBurstVisits}; actionable shortfall HP={w.HealthBurstRestorationShortfall:F2}");
        }

        Console.WriteLine(
            $"Totals: weaponless stalls={rows.Sum(w => w.WeaponlessStalls)}; weaponless victories={rows.Sum(w => w.WeaponlessVictories)}; recoveries={rows.Sum(w => w.WeaponlessRecoveries)}; grace rounds={rows.Sum(w => w.WeaponlessRounds)}");
        PrintEncounterFailures(rows);

        if (reportProgressionDetails || progressionPolicy == EquipmentProgressionPolicy.Adaptive)
            PrintProgressionDetails(rows);

        Console.WriteLine();
        Console.WriteLine("END OF ARCHETYPE/POLICY REPORT");
        Console.WriteLine("================================================================");
    }

    private static void PrintInvestmentAccounting(CombatEnduranceStats[] rows)
    {
        Console.WriteLine("\nENCHANTMENT FORECAST AND EQUIPMENT INVESTMENT ACCOUNTING");
        Console.WriteLine(
            "Forecast samples are actual paid attempts; utility is a projection, not measured combat benefit. Availability categories may overlap; gross and resale are subsets of existing economy totals.");
        PrintMetric("WeaponEnchantmentForecastSamples", r => r.WeaponEnchantmentForecastSamples);
        PrintMetric("ArmorEnchantmentForecastSamples", r => r.ArmorEnchantmentForecastSamples);
        PrintMetric("ExpectedWeaponEnchantmentAttackGain", r => r.ExpectedWeaponEnchantmentAttackGain);
        PrintMetric("ForecastRealizedWeaponAttackGain", r => r.ForecastRealizedWeaponAttackGain);
        PrintMetric("ExpectedArmorEnchantmentDefenseGain", r => r.ExpectedArmorEnchantmentDefenseGain);
        PrintMetric("ForecastRealizedArmorDefenseGain", r => r.ForecastRealizedArmorDefenseGain);
        PrintMetric("ExpectedArmorEnchantmentResistanceGain", r => r.ExpectedArmorEnchantmentResistanceGain);
        PrintMetric("ForecastRealizedArmorResistanceGain", r => r.ForecastRealizedArmorResistanceGain);
        PrintMetric("ExpectedWeaponEnchantmentFailures", r => r.ExpectedWeaponEnchantmentFailures);
        PrintMetric("WeaponEnchantmentForecastFailures", r => r.WeaponEnchantmentForecastFailures);
        PrintMetric("ExpectedArmorEnchantmentFailures", r => r.ExpectedArmorEnchantmentFailures);
        PrintMetric("ArmorEnchantmentForecastFailures", r => r.ArmorEnchantmentForecastFailures);
        PrintMetric("WeaponEnchantmentsBelowSuccessfulQuartile", r => r.WeaponEnchantmentsBelowSuccessfulQuartile);
        PrintMetric("ArmorEnchantmentsBelowSuccessfulQuartile", r => r.ArmorEnchantmentsBelowSuccessfulQuartile);
        PrintMetric("WeaponEnchantmentAttackForecastDelta", r => r.WeaponEnchantmentAttackForecastDelta);
        PrintMetric("ArmorEnchantmentDefenseForecastDelta", r => r.ArmorEnchantmentDefenseForecastDelta);
        PrintMetric("ArmorEnchantmentResistanceForecastDelta", r => r.ArmorEnchantmentResistanceForecastDelta);
        PrintMetric("EquipmentFocusedVisits", r => r.EquipmentFocusedVisits);
        PrintMetric("EquipmentInvestmentPurchases", r => r.EquipmentInvestmentPurchases);
        PrintMetric("EquipmentInvestmentEnchantments", r => r.EquipmentInvestmentEnchantments);
        PrintMetric("EquipmentInvestmentReplacements", r => r.EquipmentInvestmentReplacements);
        PrintMetric("EquipmentInvestmentReplacementSales", r => r.EquipmentInvestmentReplacementSales);
        PrintMetric("EquipmentInvestmentRestockOffers", r => r.EquipmentInvestmentRestockOffers);
        PrintMetric("EquipmentFocusedSpareWeaponSales", r => r.EquipmentFocusedSpareWeaponSales);
        PrintMetric("EquipmentFocusedSpareWeaponRevenue", r => r.EquipmentFocusedSpareWeaponRevenue);
        PrintMetric("EquipmentReplacementGrossSpend", r => r.EquipmentReplacementGrossSpend);
        PrintMetric("EquipmentReplacementSaleRevenue", r => r.EquipmentReplacementSaleRevenue);
        PrintMetric("EquipmentReplacementNetSpend", r => r.EquipmentReplacementNetSpend);
        PrintMetric("EquipmentInvestmentWearGapsResolved", r => r.EquipmentInvestmentWearGapsResolved);
        PrintMetric("EquipmentInvestmentLowDurabilityDeferrals", r => r.EquipmentInvestmentLowDurabilityDeferrals);
        PrintMetric("EquipmentInvestmentInitialRepairPurchases", r => r.EquipmentInvestmentInitialRepairPurchases);
        PrintMetric("EquipmentInvestmentEmergencyHealthDeferrals", r => r.EquipmentInvestmentEmergencyHealthDeferrals);
        PrintMetric("EquipmentInvestmentNoAffordableWeaponVisits", r => r.EquipmentInvestmentNoAffordableWeaponVisits);
        PrintMetric("EquipmentInvestmentNoCompatibleWeaponVisits", r => r.EquipmentInvestmentNoCompatibleWeaponVisits);
        PrintMetric("EquipmentInvestmentNoCurrentLevelWeaponVisits",
            r => r.EquipmentInvestmentNoCurrentLevelWeaponVisits);
        PrintMetric("EquipmentInvestmentNoFittingWeaponVisits", r => r.EquipmentInvestmentNoFittingWeaponVisits);
        PrintMetric("EquipmentInvestmentNoImprovingWeaponVisits", r => r.EquipmentInvestmentNoImprovingWeaponVisits);
        PrintMetric("EquipmentInvestmentNoExecutableImprovingWeaponVisits",
            r => r.EquipmentInvestmentNoExecutableImprovingWeaponVisits);
        PrintMetric("EquipmentInvestmentExpectedUtility", r => r.EquipmentInvestmentExpectedUtility);
        PrintMetric("EquipmentInvestmentRiskAdjustedUtility", r => r.EquipmentInvestmentRiskAdjustedUtility);
        PrintMetric("EquipmentInvestmentPreferredSupplyGoldFloor", r => r.EquipmentInvestmentPreferredSupplyGoldFloor);
        PrintMetric("EquipmentInvestmentExpectedAttackGain", r => r.EquipmentInvestmentExpectedAttackGain);
        PrintMetric("EquipmentInvestmentExpectedDefenseGain", r => r.EquipmentInvestmentExpectedDefenseGain);
        PrintMetric("EquipmentInvestmentExpectedResistanceGain", r => r.EquipmentInvestmentExpectedResistanceGain);
        PrintMetric("EquipmentInvestmentExpectedEffectiveDefenseGain",
            r => r.EquipmentInvestmentExpectedEffectiveDefenseGain);
        PrintMetric("EquipmentInvestmentExpectedEffectiveResistanceGain",
            r => r.EquipmentInvestmentExpectedEffectiveResistanceGain);
        PrintMetric("EquipmentInvestmentPrimaryDurabilityDelta", r => r.EquipmentInvestmentPrimaryDurabilityDelta);

        void PrintMetric(string label, Func<CombatEnduranceStats, decimal> value)
        {
            Console.WriteLine($"{label}: total={rows.Skip(1).Sum(value):F2}; " +
                              string.Join(" | ", rows.Skip(1).Select((r, i) => $"L{i + 1:D2}={value(r):F2}")));
        }
    }

    private static void PrintConsumableReplacementEconomy(CombatEnduranceStats[] rows, CombatPolicy policy)
    {
        Console.WriteLine("\nADAPTIVE CONSUMABLE REPLACEMENT ECONOMY");

        if (policy == CombatPolicy.BasicOnly)
        {
            Console.WriteLine("Not applicable: BasicOnly does not purchase combat supplies.");
            return;
        }

        Console.WriteLine(
            "Floor Type       Purchases Replacements Replacement%   NetCost   PowerGained   Gold/Repl   Power/Repl   Gold/Power");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            PrintRow(level, "Health", s.HealthPurchases, s.HealthSupplyReplacements,
                s.HealthSupplyReplacementNetCost, s.HealthSupplyReplacementPowerGained);

            PrintRow(level, "Repair", s.RepairPurchases, s.RepairSupplyReplacements,
                s.RepairSupplyReplacementNetCost, s.RepairSupplyReplacementPowerGained);
        }

        Console.WriteLine("\nCUMULATIVE CONSUMABLE REPLACEMENT ECONOMY");
        Console.WriteLine(
            "Type       Purchases Replacements Replacement%   NetCost   PowerGained   Gold/Repl   Power/Repl   Gold/Power");

        var healthPurchases = rows.Sum(s => (long)s.HealthPurchases);
        var healthReplacements = rows.Sum(s => (long)s.HealthSupplyReplacements);
        var healthNetCost = rows.Sum(s => s.HealthSupplyReplacementNetCost);
        var healthPowerGained = rows.Sum(s => s.HealthSupplyReplacementPowerGained);

        var repairPurchases = rows.Sum(s => (long)s.RepairPurchases);
        var repairReplacements = rows.Sum(s => (long)s.RepairSupplyReplacements);
        var repairNetCost = rows.Sum(s => s.RepairSupplyReplacementNetCost);
        var repairPowerGained = rows.Sum(s => s.RepairSupplyReplacementPowerGained);

        PrintTotal("Health", healthPurchases, healthReplacements, healthNetCost, healthPowerGained);
        PrintTotal("Repair", repairPurchases, repairReplacements, repairNetCost, repairPowerGained);
        PrintTotal("Combined", healthPurchases + repairPurchases, healthReplacements + repairReplacements,
            healthNetCost + repairNetCost, healthPowerGained + repairPowerGained);

        Console.WriteLine();
        Console.WriteLine("Purchases and replacements are aggregate counts, not consumable charges.");
        Console.WriteLine("Replacement% = completed replacements divided by successful purchases.");
        Console.WriteLine("NetCost = replacement purchase expenditure minus revenue from replaced consumables.");
        Console.WriteLine(
            "PowerGained = signed net useful potential restoration change; emergency health replacements may trade surplus total power for stronger charges.");
        Console.WriteLine("Gold/Repl = average net expenditure per completed replacement.");
        Console.WriteLine("Power/Repl = average additional useful potential power per completed replacement.");
        Console.WriteLine("Gold/Power = net expenditure per additional useful potential restoration point.");
        Console.WriteLine(
            "Combined power combines healing and durability restoration points, which are not directly equivalent in combat value.");
        Console.WriteLine("Negative net cost indicates profitable exchanges.");
        Console.WriteLine(
            "Replacement costs are already represented in Supplies and Income; do not deduct them again.");
        Console.WriteLine("Cumulative ratios use pooled totals across all floors, including unsuccessful campaigns.");
        Console.WriteLine("'-' indicates no applicable denominator.");

        static string DecimalRatio(decimal numerator, long denominator)
        {
            return denominator > 0
                ? (numerator / denominator).ToString("F2", CultureInfo.InvariantCulture)
                : "-";
        }

        static void PrintRow(int level, string type, long purchases, long replacements, decimal netCost,
            long powerGained)
        {
            Console.WriteLine(
                $"{level,5} {type,-10} {purchases,9} {replacements,12} {Pct(replacements, purchases, "F1"),12} {netCost,9:F2} {powerGained,13} {DecimalRatio(netCost, replacements),11} {Ratio(powerGained, replacements),12} {DecimalRatio(netCost, powerGained),12}");
        }

        static void PrintTotal(string type, long purchases, long replacements, decimal netCost, long powerGained)
        {
            Console.WriteLine(
                $"{type,-10} {purchases,9} {replacements,12} {Pct(replacements, purchases, "F1"),12} {netCost,9:F2} {powerGained,13} {DecimalRatio(netCost, replacements),11} {Ratio(powerGained, replacements),12} {DecimalRatio(netCost, powerGained),12}");
        }
    }

    private static void PrintConsumableSpendingBreakdown(CombatEnduranceStats[] rows)
    {
        Console.WriteLine("\nADAPTIVE CONSUMABLE SPENDING BREAKDOWN");
        Console.WriteLine(
            "Floor  GrossSupplies   SaleRevenue   NetSupplies   HealthRepl   RepairRepl   TotalRepl   OtherSpend   ReplShare%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            var saleRevenue = s.HealthConsumableSaleRevenue + s.RepairConsumableSaleRevenue;
            var netSupplies = s.Supplies - saleRevenue;

            var healthReplacementCost = s.HealthSupplyReplacementNetCost;
            var repairReplacementCost = s.RepairSupplyReplacementNetCost;
            var totalReplacementCost = healthReplacementCost + repairReplacementCost;
            var otherSpending = netSupplies - totalReplacementCost;

            decimal Avg(decimal value) => value / s.Reached;

            var replacementShare = netSupplies > 0
                ? (100M * totalReplacementCost / netSupplies).ToString("F1", CultureInfo.InvariantCulture)
                : "-";

            Console.WriteLine(
                $"{level,5} {Avg(s.Supplies),14:F2} {Avg(saleRevenue),13:F2} {Avg(netSupplies),13:F2} {Avg(healthReplacementCost),12:F2} {Avg(repairReplacementCost),12:F2} {Avg(totalReplacementCost),11:F2} {Avg(otherSpending),12:F2} {replacementShare,12}");
        }

        Console.WriteLine("\nCUMULATIVE CONSUMABLE SPENDING");

        var reached = rows.Length > 1 ? rows[1].Reached : 0;

        var grossSupplies = rows.Sum(s => s.Supplies);
        var totalSaleRevenue = rows.Sum(s => s.HealthConsumableSaleRevenue + s.RepairConsumableSaleRevenue);
        var totalNetSupplies = grossSupplies - totalSaleRevenue;
        var totalHealthReplacement = rows.Sum(s => s.HealthSupplyReplacementNetCost);
        var totalRepairReplacement = rows.Sum(s => s.RepairSupplyReplacementNetCost);
        var totalReplacement = totalHealthReplacement + totalRepairReplacement;
        var totalOtherSpending = totalNetSupplies - totalReplacement;

        PrintTotal("Gross consumable expenditure", grossSupplies);
        PrintTotal("Consumable replacement sale revenue", totalSaleRevenue);
        PrintTotal("Net consumable expenditure", totalNetSupplies);
        PrintTotal("Health replacement net expenditure", totalHealthReplacement);
        PrintTotal("Repair replacement net expenditure", totalRepairReplacement);
        PrintTotal("Combined replacement net expenditure", totalReplacement);
        PrintTotal("Other consumable net expenditure", totalOtherSpending);

        Console.WriteLine(
            $"Replacement share of net supply spending: {(totalNetSupplies > 0 ? (100M * totalReplacement / totalNetSupplies).ToString("F1", CultureInfo.InvariantCulture) + "%" : "-")}");

        Console.WriteLine();
        Console.WriteLine("Per-floor monetary values are averages per campaign reaching the floor.");
        Console.WriteLine("Cumulative values include all floors and all started campaigns.");
        Console.WriteLine("SaleRevenue includes recorded health and repair consumable sales.");
        Console.WriteLine("NetSupplies = gross supply expenditure minus recorded consumable sale revenue.");
        Console.WriteLine("TotalRepl = combined net health and repair replacement expenditure.");
        Console.WriteLine("OtherSpend = net supply expenditure excluding recorded replacement expenditure.");
        Console.WriteLine("ReplShare% = replacement net expenditure divided by net supply expenditure.");
        Console.WriteLine(
            "These values are analytical breakdowns of existing income and expenditure, not additional transactions.");

        void PrintTotal(string label, decimal value)
        {
            var average = reached > 0
                ? (value / reached).ToString("F2", CultureInfo.InvariantCulture)
                : "-";

            Console.WriteLine($"{label,-42} Total={value,12:F2}  Per started run={average,10}");
        }
    }

    private static void PrintCombatProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("COMBAT AND FLOOR PROGRESSION");
        Console.WriteLine(
            "Floor  Reach Clear  Death Timeout Stall  Rounds  Basic Skills Ult  Heal Fix Res  WBreak ABreak  BossWin/Try");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            decimal Avg(decimal n) => n / s.Reached;

            Console.WriteLine(
                $"{level,5} {s.Reached,6} {s.Cleared,5} {s.Deaths,6} {s.Timeouts,7} {s.Stalls,5} {Avg(s.Rounds),7:F1} {Avg(s.Attacks),6:F1} {Avg(s.Skills),6:F1} {Avg(s.Ultimates),4:F1} {Avg(s.HealthUses),5:F1} {Avg(s.RepairUses),4:F1} {Avg(s.ResourceUses),4:F1} {Avg(s.WeaponBreaks),7:F2} {Avg(s.ArmorBreaks),7:F2} {s.BossWins}/{s.BossAttempts}");
        }

        Console.WriteLine("Reach, Clear, Death, Timeout and Stall are aggregate campaign counts.");
        Console.WriteLine(
            "Combat activity, consumable usage and equipment breakages are averages per campaign reaching the floor.");
        Console.WriteLine("BossWin/Try = total successful boss encounters divided by total boss encounter attempts.");
    }

    private static void PrintCombatObservations(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("COMBAT INITIATIVE AND ACTION OBSERVATIONS");
        Console.WriteLine(
            "Floor  PlayerFirstRound%  PlayerFirstEncounter%  Ties  AvgPlayer/MonsterSpeed  OneHitKills  OneRoundWins  DamageFreeWins  DefeatedBeforeAction  Skipped/Action/CombinedPrevented  EnemyTurns/Encounter  EnemyAttempts/Undodged/Dodged  PlayerDodges  BasicAttacks/Kill  DirectHit/DoTKills");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            var turnsPerEncounter = Ratio(s.ExecutedEnemyTurns, s.ObservedCombatEncounters);
            var attacksPerKill = Ratio(s.Attacks, s.DiagnosticMonstersKilled);

            var meanPlayerSpeed = Ratio(s.PlayerEffectiveSpeedTotal, s.PlayerEffectiveSpeedSamples);
            var meanMonsterSpeed = Ratio(s.MonsterEffectiveSpeedTotal, s.MonsterEffectiveSpeedSamples);

            Console.WriteLine(
                $"{level,5} {Pct(s.PlayerFirstRounds, s.InitiativeRounds, "F1"),18} {Pct(s.PlayerFirstEncounters, s.ObservedCombatEncounters, "F1"),23} {s.InitiativeTies,5} {meanPlayerSpeed,8}/{meanMonsterSpeed,-8} {s.OneHitKills,12} {s.OneRoundVictories,13} {s.DamageFreeVictories,15} {s.MonstersDefeatedBeforeFirstAction,22} {s.ScheduledEnemyTurnsSkipped}/{s.EnemyActionsPreventedByDefeat}/{s.EnemyTurnsPreventedByDefeat,8} {turnsPerEncounter,21} {s.EnemyAttackAttempts}/{s.EnemyAttacksLanded}/{s.DodgedEnemyAttacks} {s.DodgedPlayerAttacks,12} {attacksPerKill,18} {s.DirectHitKills}/{s.DotKills}");
        }

        Console.WriteLine(
            "Player-first round = first scheduled turn is the player; player-first encounter uses the first round only. Ties are player/monster equal-speed pairs per round.");
        Console.WriteLine(
            "Mean player speed samples once per scheduled round; mean monster speed samples once per scheduled monster turn.");
        Console.WriteLine(
            "One-hit kill = one direct player action kills a target at full HP. One-round wins are victories completed in one combat round.");
        Console.WriteLine(
            "Damage-free victory means no HP was lost during the encounter, even if a damaged player was healed later. Defeated-before-action counts monsters defeated before their first recorded action.");
        Console.WriteLine(
            "Skipped turns count scheduled turns skipped after a previous defeat; action-prevented counts turns entered but ended before the monster action, such as a lethal DoT. Combined prevented is their sum.");
        Console.WriteLine(
            "Executed enemy turns count turns entered, including turns where DoT kills the monster before its attack; attack attempts are counted separately.");
        Console.WriteLine(
            "Enemy attempts/not-dodged/dodged separates enemy attack attempts from attacks not dodged; not-dodged does not imply positive HP damage. PlayerDodges counts player attack results avoided by monsters, including skill attacks. BasicAttacks/Kill is total basic attacks divided by diagnostic-observed monsters killed.");
        Console.WriteLine(
            "DirectHitKills counts monsters killed during player actions; DoTKills counts observed lethal outgoing DoT ticks.");
    }

    private static void PrintCombatEconomy(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("COMBAT AND ECONOMIC ENDURANCE");
        Console.WriteLine(
            "Floor  Clear%  HP lost  HP restored  Dur restored  Direct dmg  Gold in  Supplies  Gear  Enchant  Net flow  End gold  Reject  NoWpn  Unaffordable");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            decimal Avg(decimal n) => n / s.Reached;
            decimal Gold(decimal n) => n / s.Reached;

            Console.WriteLine(
                $"{level,5} {PercentageValue(s.Cleared, s.Reached),6:F1} {Avg(s.HealthLost),8:F1} {Avg(s.HealthRestored),12:F1} {Avg(s.DurabilityRestored),13:F1} {Avg(s.DamageDealt),11:F1} {Gold(s.Income),8:F2} {Gold(s.Supplies),9:F2} {Gold(s.Equipment),6:F2} {Gold(s.EnchantmentCost + s.ArmorEnchantCost),8:F2} {Gold(s.Income - s.Supplies - s.Equipment - s.EnchantmentCost - s.ArmorEnchantCost),9:F2} {Gold(s.EndGold),9:F2} {Avg(s.RejectedLoot),6:F1} {Avg(s.NoWeaponTurns),6:F1} {Avg(s.UnaffordableSkills),8:F1}");
        }

        Console.WriteLine("Averages use all campaigns reaching each floor, including failures.");
        Console.WriteLine("Clear% = percentage of campaigns reaching the floor that successfully cleared it.");
        Console.WriteLine("HP restored includes combat consumables and healing skills, excluding entrance resting.");
        Console.WriteLine("Gold in includes sales, boss rewards and next-level rewards; starting gold excluded.");
        Console.WriteLine("Net flow = income minus supply, equipment and enchantment expenditure.");
        Console.WriteLine("Direct damage excludes DoT.");
        Console.WriteLine("Reject = rejected loot acquisitions.");
        Console.WriteLine(
            "NoWpn = unarmed basic attack attempts (historical counter); not all weaponless player actions.");
        Console.WriteLine("Unaffordable = unaffordable skill observations.");
    }

    private static void PrintHealthRecovery(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("HEALTH RECOVERY AND ENTRANCE RESTING");
        Console.WriteLine(
            "Floor  HP lost  ConsumableHP  SkillHP  CombatHP  RestHP  TotalHP  Rests  Consumable%  Skill%  Rest%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            decimal Avg(decimal n) => n / s.Reached;

            var totalRestored = s.HealthRestored + s.HealthRestoredByResting;

            Console.WriteLine(
                $"{level,5} {Avg(s.HealthLost),8:F1} {Avg(s.HealthRestoredByConsumables),13:F1} {Avg(s.HealthRestoredBySkills),8:F1} {Avg(s.HealthRestored),9:F1} {Avg(s.HealthRestoredByResting),7:F1} {Avg(totalRestored),8:F1} {Avg(s.RestCount),6:F1} {Pct(s.HealthRestoredByConsumables, totalRestored, "F1"),12} {Pct(s.HealthRestoredBySkills, totalRestored, "F1"),7} {Pct(s.HealthRestoredByResting, totalRestored, "F1"),6}");
        }

        Console.WriteLine("Health recovery values are averages per campaign reaching the floor.");
        Console.WriteLine("CombatHP = consumable healing plus skill healing.");
        Console.WriteLine("TotalHP = combat healing plus entrance resting.");
        Console.WriteLine("Recovery percentages describe each source's share of total healing.");
        Console.WriteLine("Level-up healing is excluded.");
    }

    private static void PrintEncounterDeaths(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("ENCOUNTER DEATHS AND SKILL EFFICIENCY");
        Console.WriteLine(
            "Floor  Encounters Won  EarlyDeath NoHealDeath CurseDeaths NonCombat SkillsSkipped  Deaths by encounter threat");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            var deaths = string.Join(", ", s.EncounterDeaths.OrderBy(x => x.Key).Select(x => $"{x.Key}: {x.Value}"));

            Console.WriteLine(
                $"{level,5} {s.Encounters,11} {s.WonEncounters,3} {s.DeathBeforeFirstAction,11} {s.DeathWithoutHealing,11} {s.CurseDeaths,11} {s.OutOfCombatDeaths,9} {s.InferiorSkillsSkipped,13}  {deaths}");
        }

        Console.WriteLine("All values are aggregate counts.");
        Console.WriteLine("EarlyDeath = recorded deaths before completing the first combat action.");
        Console.WriteLine("NoHealDeath = no healing charges remaining at death.");
        Console.WriteLine("CurseDeaths = deaths classified as fatal equipment curses.");
        Console.WriteLine("NonCombat = deaths occurring outside combat.");
        Console.WriteLine(
            "SkillsSkipped = damage skills skipped because estimated damage did not exceed basic attack damage.");
        Console.WriteLine("Death classifications may overlap and are subsets of total deaths.");
        Console.WriteLine("Threat = highest living enemy threat at encounter start.");
    }

    private static void PrintWeaponEnchantmentProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("WEAPON ENCHANTMENT PROGRESSION");
        Console.WriteLine(
            "Floor  Attempts Success Failed Success% NoGold LowDur  Avg cost  Failed cost  ATK gain  Lvl gain");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            var successRate = PercentageValue(s.EnchantmentSuccesses, s.EnchantmentAttempts);
            var averageAttackGain = SafeRatio(s.EnchantmentAttackGained, s.EnchantmentSuccesses);
            var averageLevelGain = SafeRatio(s.EnchantmentLevelsGained, s.EnchantmentSuccesses);

            Console.WriteLine(
                $"{level,5} {s.EnchantmentAttempts,9} {s.EnchantmentSuccesses,7} {s.EnchantmentFailures,6} {successRate,8:F1} {s.EnchantmentUnaffordable,6} {s.EnchantmentLowDurability,6} {s.EnchantmentCost / s.Reached,9:F2} {s.FailedEnchantmentCost / s.Reached,12:F2} {averageAttackGain,9:F1} {averageLevelGain,9:F1}");
        }

        Console.WriteLine("Attempts, successes, failures and skips are aggregate counts.");
        Console.WriteLine("Success% = successful enchantments divided by enchantment attempts.");
        Console.WriteLine("Avg cost = total enchantment expenditure per campaign reaching the floor.");
        Console.WriteLine("Failed cost = failed enchantment expenditure per campaign reaching the floor.");
        Console.WriteLine("ATK gain and Lvl gain are averages per successful enchantment.");
        Console.WriteLine("NoGold and LowDur count skipped opportunities; a player may have multiple skips per floor.");
    }

    private static void PrintEquippedWeaponProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("EQUIPPED WEAPON PROGRESSION AT ENCOUNTER START");
        Console.WriteLine("Floor  Samples  Weapon%  WeaponLvl  Attack  Durability  LevelGap  Enchanted%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            decimal WeaponAverage(decimal value) => SafeRatio(value, s.WeaponObservations);

            var weaponPercentage = PercentageValue(s.WeaponObservations, s.Encounters);
            var enchantedPercentage = PercentageValue(s.EnchantedWeaponObservations, s.WeaponObservations);

            Console.WriteLine(
                $"{level,5} {s.WeaponObservations,8} {weaponPercentage,8:F1} {WeaponAverage(s.EquippedWeaponLevel),10:F1} {WeaponAverage(s.EquippedWeaponAttack),7:F1} {WeaponAverage(s.EquippedWeaponDurability),11:F1} {WeaponAverage(s.WeaponLevelDeficit),9:F1} {enchantedPercentage,11:F1}");
        }

        Console.WriteLine(
            "Weapon statistics are encounter-weighted and exclude encounters starting without a usable weapon.");
        Console.WriteLine("Samples = encounters starting with a usable equipped weapon.");
        Console.WriteLine("Weapon% = percentage of encounter starts with a usable equipped weapon.");
        Console.WriteLine("WeaponLvl = average equipped weapon required level.");
        Console.WriteLine("Attack = average equipped weapon attack power, excluding archetype bonuses.");
        Console.WriteLine("Durability = average equipped weapon durability.");
        Console.WriteLine("LevelGap = player level minus equipped weapon level.");
        Console.WriteLine("Enchanted% = percentage of weapon observations involving a previously enchanted weapon.");
    }

    private static void PrintIngredientProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("INGREDIENT ACQUISITION AND PROGRESSION");
        Console.WriteLine("Floor  Gifted  Looted  Consumed  MonstersLooted  Transmutations  End ingredients");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            decimal Avg(decimal n) => n / s.Reached;

            Console.WriteLine(
                $"{level,5} {Avg(s.IngredientsGifted),7:F2} {Avg(s.IngredientsLooted),7:F2} {Avg(s.IngredientsConsumed),9:F2} {Avg(s.MonstersLootedForIngredients),15:F2} {Avg(s.EssenceTransmutations),15:F2} {Avg(s.EndingIngredientQuantity),16:F2}");
        }

        Console.WriteLine("All values are averages per campaign reaching the floor.");
        Console.WriteLine("Consumed represents ingredients used in rune crafting.");
        Console.WriteLine("Transmutations represents 5:1 essence conversion operations.");
        Console.WriteLine(
            "MonstersLooted includes monsters whose ingredient collection was processed, even if no drops succeeded.");
    }

    private static void PrintRuneProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("RUNE ACQUISITION AND PROGRESSION");
        Console.WriteLine("Floor  Gifted  Crafted  Fused  WEquips  AEquips  Replaced  Sold  End runes");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            Console.WriteLine(
                $"{level,5} {s.StarterRunesGifted,7} {s.RunesCrafted,8} {s.RunesFused,6} {s.WeaponRunesEquipped,8} {s.ArmorRunesEquipped,8} {s.RunesReplaced,9} {s.RunesSold,5} {(decimal)s.EndingRuneQuantity / s.Reached,10:F2}");
        }

        Console.WriteLine("Acquisition, fusion, equipment and loss statistics are aggregate counts.");
        Console.WriteLine("End runes = average owned rune quantity, including equipped copies.");
        Console.WriteLine("Replaced runes are consumed by the replacement operation.");
        Console.WriteLine("Sold runes are consumed through equipment sales.");
    }

    private static void PrintRuneCombatProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("EQUIPPED RUNE COMBAT PROGRESSION");
        Console.WriteLine(
            "Floor  WRune%  ARune%  WPower  APower  WTier  ATier  Armor slots  Elem dmg  Elem%  WBreakRune ABreakRune");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            decimal WeaponAvg(decimal n) => SafeRatio(n, s.WeaponRuneObservations);
            decimal ArmorAvg(decimal n) => SafeRatio(n, s.ArmorRuneObservations);

            var weaponPercentage = PercentageValue(s.EncountersWithWeaponRune, s.Encounters);
            var armorPercentage = PercentageValue(s.EncountersWithArmorRune, s.Encounters);

            var armorSlots = SafeRatio(s.ArmorRuneObservations, s.Encounters);
            var elementalPercentage = PercentageValue(s.ElementalDamageDealt, s.DamageDealt);

            Console.WriteLine(
                $"{level,5} {weaponPercentage,7:F1} {armorPercentage,7:F1} {WeaponAvg(s.WeaponRunePower),7:F2} {ArmorAvg(s.ArmorRunePower),7:F2} {WeaponAvg(s.WeaponRuneTiers),6:F2} {ArmorAvg(s.ArmorRuneTiers),6:F2} {armorSlots,12:F2} {(decimal)s.ElementalDamageDealt / s.Reached,9:F1} {elementalPercentage,6:F1} {s.RunedWeaponsBroken,11} {s.RunedArmorBroken,10}");
        }

        Console.WriteLine("WRune% and ARune% = encounters starting with at least one applicable equipped rune.");
        Console.WriteLine("Rune power and tier averages include equipped rune observations only.");
        Console.WriteLine("Armor slots = average number of runed armor pieces per encounter.");
        Console.WriteLine("Elem dmg = average direct elemental damage per campaign reaching the floor.");
        Console.WriteLine("Elem% = elemental share of recorded direct damage, excluding DoT.");
        Console.WriteLine("WBreakRune and ABreakRune count broken equipment with attached runes.");
    }

    private static void PrintRuneRarityProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("STARTER RUNE DISTRIBUTION");

        var weaponStarters = rows.Sum(s => s.StarterWeaponRunes);
        var armorStarters = rows.Sum(s => s.StarterArmorRunes);
        var totalStarters = weaponStarters + armorStarters;

        Console.WriteLine($"Starter runes: {totalStarters}");
        Console.WriteLine($"Weapon runes: {weaponStarters}");
        Console.WriteLine($"Armor runes: {armorStarters}");

        foreach (var element in Enum.GetValues<ElementType>())
        {
            var count = rows.Sum(s => s.GiftedRunesByElement.GetValueOrDefault(element));

            Console.WriteLine($"{element,-12} {count,6}");
        }

        Console.WriteLine();
        Console.WriteLine("CRAFTED AND FUSED RUNES BY RARITY");
        Console.WriteLine("Floor  Rarity       Crafted  Fused");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            foreach (var rarity in Enum.GetValues<RarityLevel>())
            {
                var crafted = s.CraftedRunesByRarity.GetValueOrDefault(rarity);
                var fused = s.FusedRunesByRarity.GetValueOrDefault(rarity);

                if (crafted == 0 && fused == 0) continue;

                Console.WriteLine($"{level,5} {rarity,-12} {crafted,8} {fused,6}");
            }
        }

        Console.WriteLine("Fused rarity refers to the resulting rune, not the consumed rune.");
    }

    private static void PrintRuneOwnershipProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("RUNE OWNERSHIP AND FUSION RESERVES");
        Console.WriteLine("Floor  Weapon%  Armor%  Both%  Owned  Equipped  Available  Assisted crafts  Assisted%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            var weaponPercentage = PercentageValue(s.PlayersWithWeaponRune, s.Reached);
            var armorPercentage = PercentageValue(s.PlayersWithArmorRune, s.Reached);
            var bothPercentage = PercentageValue(s.PlayersWithBothRuneTypes, s.Reached);

            var averageOwned = SafeRatio(s.EndingRuneQuantity, s.Reached);
            var averageAvailable = SafeRatio(s.EndingUnequippedRuneQuantity, s.Reached);
            var averageEquipped = SafeRatio(s.EndingRuneQuantity - s.EndingUnequippedRuneQuantity, s.Reached);

            var assistedPercentage = PercentageValue(s.RuneCraftsAssistedByTransmutation, s.RunesCrafted);

            Console.WriteLine(
                $"{level,5} {weaponPercentage,8:F1} {armorPercentage,7:F1} {bothPercentage,6:F1} {averageOwned,6:F2} {averageEquipped,9:F2} {averageAvailable,10:F2} {s.RuneCraftsAssistedByTransmutation,16} {assistedPercentage,10:F1}");
        }

        Console.WriteLine("Ownership percentages include equipped and unequipped rune copies.");
        Console.WriteLine("Ownership measurements are recorded at the end of each floor attempt, including failures.");
        Console.WriteLine("Owned, Equipped and Available are average quantities per campaign reaching the floor.");
        Console.WriteLine("Available represents unequipped rune copies.");
        Console.WriteLine(
            "Equipped includes runes attached to equipment, even if that equipment is not currently worn.");
        Console.WriteLine("Assisted crafts = successful crafts requiring essence transmutation.");
        Console.WriteLine("Assisted% = percentage of successful crafts requiring transmutation.");
    }

    private static void PrintMonsterProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("MONSTER AND ENCOUNTER PROGRESSION");
        Console.WriteLine("Floor  Generated Defeated  Kill%  Encounters Won  Win%  NoHealStart  NoHeal%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            var killPercentage = PercentageValue(s.MonstersDefeated, s.MonstersGenerated);
            var winPercentage = PercentageValue(s.WonEncounters, s.Encounters);
            var noHealPercentage = PercentageValue(s.EncountersWithoutHealthSupplies, s.Encounters);

            Console.WriteLine(
                $"{level,5} {s.MonstersGenerated,10} {s.MonstersDefeated,8} {killPercentage,6:F1} {s.Encounters,11} {s.WonEncounters,3} {winPercentage,6:F1} {s.EncountersWithoutHealthSupplies,12} {noHealPercentage,8:F1}");
        }

        Console.WriteLine("Generated and Defeated include all campaigns reaching each floor.");
        Console.WriteLine("Defeated includes monsters killed during unsuccessful encounters.");
        Console.WriteLine("Kill% = defeated monsters divided by generated monsters.");
        Console.WriteLine("NoHealStart = encounters started without health consumable charges.");
    }

    private static void PrintEncounterThreatProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("ENCOUNTER OUTCOMES BY THREAT");
        Console.WriteLine("Floor  Threat      Attempts Wins Deaths Other  Win%  Death%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            foreach (var threat in Enum.GetValues<ThreatLevel>())
            {
                var attempts = s.EncounterAttempts.GetValueOrDefault(threat);
                if (attempts == 0) continue;

                var wins = s.EncounterVictories.GetValueOrDefault(threat);
                var deaths = s.EncounterDeaths.GetValueOrDefault(threat);
                var other = attempts - wins - deaths;

                var winPercentage = PercentageValue(wins, attempts);
                var deathPercentage = PercentageValue(deaths, attempts);

                Console.WriteLine(
                    $"{level,5} {threat,-10} {attempts,8} {wins,4} {deaths,6} {other,5} {winPercentage,6:F1} {deathPercentage,7:F1}");
            }
        }

        Console.WriteLine("Threat = highest living enemy threat at encounter start.");
        Console.WriteLine("Other = stalls and timeouts.");
        Console.WriteLine("Out-of-combat deaths are excluded.");
    }

    private static void PrintMerchantProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("MERCHANT AND EQUIPMENT ACQUISITION");
        Console.WriteLine("Floor  Visits Weapons Armor Health Repair Resource  WUpgrades AUpgrades NoGold Rejected");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            decimal Avg(decimal n) => n / s.Reached;

            Console.WriteLine(
                $"{level,5} {Avg(s.MerchantVisits),7:F1} {Avg(s.WeaponPurchases),7:F2} {Avg(s.ArmorPurchases),5:F2} {Avg(s.HealthPurchases),6:F2} {Avg(s.RepairPurchases),6:F2} {Avg(s.ResourcePurchases),8:F2} {Avg(s.WeaponUpgrades),10:F2} {Avg(s.ArmorUpgrades),9:F2} {Avg(s.UnaffordablePurchases),6:F2} {Avg(s.RejectedPurchases),8:F2}");
        }

        Console.WriteLine("All values are averages per campaign reaching the floor.");
        Console.WriteLine("Purchase counts represent items, not individual consumable charges.");
        Console.WriteLine("Upgrades represent increases in rune-aware equipment scores through purchases or loot.");
        Console.WriteLine(
            "Initial equipment, empty-slot fills, rune attachment and enchantments are excluded from upgrades.");
        Console.WriteLine("NoGold = desired purchase opportunities skipped due to insufficient gold.");
        Console.WriteLine("Rejected = purchase attempts rejected by ItemPurchaseException.");
    }

    private static void PrintDeathProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("PLAYER STATE AT DEATH");
        Console.WriteLine(
            "Floor  Deaths  Avg gold  Health charges  Repair charges  Resource charges  NoHeal%  EarlyDeath%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Deaths == 0) continue;

            decimal Avg(decimal n) => n / s.Deaths;

            var noHealPercentage = PercentageValue(s.DeathWithoutHealing, s.Deaths);
            var earlyDeathPercentage = PercentageValue(s.DeathBeforeFirstAction, s.Deaths);

            Console.WriteLine(
                $"{level,5} {s.Deaths,6} {s.GoldAtDeath / s.Deaths,9:F2} {Avg(s.HealthChargesAtDeath),15:F2} {Avg(s.RepairChargesAtDeath),15:F2} {Avg(s.ResourceChargesAtDeath),17:F2} {noHealPercentage,8:F1} {earlyDeathPercentage,12:F1}");
        }

        Console.WriteLine("Averages include only players dying on the specified floor.");
        Console.WriteLine("Timeouts, stalls and successful clears are excluded.");
        Console.WriteLine("NoHeal% = percentage of deaths with no remaining health consumable charges.");
    }

    private static void PrintBossPreparation(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("BOSS ENCOUNTER PREPARATION");

        if (!rows.Any(s => s.BossPreparationResults.Count > 0))
        {
            Console.WriteLine("No boss encounters recorded.");
            return;
        }

        Console.WriteLine("Entry observations are captured after preparation and resource restoration, before combat.");
        Console.WriteLine(
            "Exit observations are captured before combat cleanup, loot collection, resting and merchant activity.");
        Console.WriteLine("All averages are conditional on the encounter outcome.");
        Console.WriteLine("'-' indicates no applicable observations.");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];

            if (s.BossPreparationResults.Count == 0) continue;

            var results = s.BossPreparationResults;

            var victories = results.Where(r => r.Outcome == EncounterOutcome.Victory).ToArray();
            var deaths = results.Where(r => r.Outcome == EncounterOutcome.Death).ToArray();
            var stalls = results.Where(r => r.Outcome.IsStall()).ToArray();
            var timeouts = results.Where(r => r.Outcome == EncounterOutcome.Timeout).ToArray();

            Console.WriteLine();
            Console.WriteLine($"FLOOR {level:D2}");
            Console.WriteLine(new string('-', 100));
            Console.WriteLine(
                $"Attempts={results.Count}; victories={victories.Length}; deaths={deaths.Length}; stalls={stalls.Length}; timeouts={timeouts.Length}");
            Console.WriteLine($"Boss victory rate: {Pct(victories.Length, results.Count)}%");

            Console.WriteLine();
            Console.WriteLine("PLAYER PREPARATION AT BOSS ENTRY");
            PrintPreparationHeader();

            PrintMetric("Current health", r => r.Entry.Player.CurrentHealth);
            PrintMetric("Maximum health", r => r.Entry.Player.MaxHealth);
            PrintMetric("Starting health %", r => r.Entry.Player.HealthPercentage);
            PrintMetric("Current resource", r => r.Entry.Player.CurrentResource);
            PrintMetric("Maximum resource", r => r.Entry.Player.MaxResource);
            PrintMetric("Starting resource %", r => r.Entry.Player.ResourcePercentage);
            PrintMetric("Available gold", r => r.Entry.Player.Gold);
            PrintMetric("Attack", r => r.Entry.Player.Attack);
            PrintMetric("Magic", r => r.Entry.Player.Magic);
            PrintMetric("Defense", r => r.Entry.Player.Defense);
            PrintMetric("Resistance", r => r.Entry.Player.Resistance);
            PrintMetric("Speed", r => r.Entry.Player.Speed);
            PrintMetric("Dodge chance %", r => r.Entry.Player.DodgeChance * 100);
            PrintMetric("Active effects", r => r.Entry.Player.ActiveEffectCount);

            Console.WriteLine();
            Console.WriteLine("EQUIPMENT AT BOSS ENTRY");
            PrintPreparationHeader();

            PrintMetric("Weapon equipped %", r => r.Entry.Weapon != null ? 100 : 0);
            PrintMetric("Usable weapon %",
                r => r.Entry.Weapon is { Durability: > 0 } w && w.RequiredLevel <= r.Entry.Player.Level ? 100 : 0);
            PrintMetric("Weapon level", r => r.Entry.Weapon?.RequiredLevel);
            PrintMetric("Weapon attack power", r => r.Entry.Weapon?.AttackPower);
            PrintMetric("Weapon durability", r => r.Entry.Weapon?.Durability);
            PrintMetric("Weapon equipment score", r => r.Entry.Weapon?.EquipmentScore);
            PrintMetric("Weapon rune equipped %", r => r.Entry.Weapon?.Rune != null ? 100 : 0);
            PrintMetric("Weapon rune power", r => r.Entry.Weapon?.Rune?.EffectivePower);
            PrintMetric("Weapon rune tier", r => r.Entry.Weapon?.Rune?.Tier);

            PrintMetric("Equipped armor pieces", r => r.Entry.Armor.Count);
            PrintMetric("Usable armor pieces",
                r => r.Entry.Armor.Count(a => a.Durability > 0 && a.RequiredLevel <= r.Entry.Player.Level));
            PrintMetric("Total armor defense", r => r.Entry.Armor.Sum(a => a.Defense));
            PrintMetric("Total armor resistance", r => r.Entry.Armor.Sum(a => a.Resistance));
            PrintMetric("Total armor durability", r => r.Entry.Armor.Sum(a => a.Durability));
            PrintMetric("Average armor level",
                r => r.Entry.Armor.Count > 0 ? r.Entry.Armor.Average(a => (decimal)a.RequiredLevel) : null);

            PrintMetric("Average armor durability",
                r => r.Entry.Armor.Count > 0 ? r.Entry.Armor.Average(a => (decimal)a.Durability) : null);
            PrintMetric("Total armor equipment score", r => r.Entry.Armor.Sum(a => a.EquipmentScore));
            PrintMetric("Runed armor pieces", r => r.Entry.Armor.Count(a => a.Rune != null));
            PrintMetric("Total armor rune power", r => r.Entry.Armor.Sum(a => a.Rune?.EffectivePower ?? 0));

            Console.WriteLine();
            Console.WriteLine("HEALTH SUPPLIES AT BOSS ENTRY");
            PrintPreparationHeader();

            PrintMetric("Health consumable items", r => r.Entry.HealthSupplies.ItemCount);
            PrintMetric("Remaining health charges", r => r.Entry.HealthSupplies.Charges);
            PrintMetric("Total potential healing", r => r.Entry.HealthSupplies.PotentialPower);
            PrintMetric("Highest healing power", r => r.Entry.HealthSupplies.HighestPower);
            PrintMetric("Lowest healing power", r => r.Entry.HealthSupplies.LowestPower);
            PrintMetric("Highest effective healing", r => r.Entry.HealthSupplies.HighestEffectivePower);
            PrintMetric("Average power per charge", r => r.Entry.HealthSupplies.AveragePowerPerCharge);
            PrintMetric("No usable health supplies %", r => r.Entry.HealthSupplies.Charges == 0 ? 100 : 0);

            PrintMetric("Useful healing potential", r => r.Entry.HealthSupplies.UsefulPotentialPower);
            PrintMetric("Highest useful healing", r => r.Entry.HealthSupplies.HighestUsefulPower);
            PrintMetric("Useful power per charge", r => r.Entry.HealthSupplies.AverageUsefulPowerPerCharge);

            PrintMetric("Target healing charges", r => r.Entry.HealthSupplies.TargetCharges);
            PrintMetric("Target peak healing power", r => r.Entry.HealthSupplies.TargetPeakPower);
            PrintMetric("Target healing reserve", r => r.Entry.HealthSupplies.TargetReservePower);

            PrintMetric("Health charge shortfall", r => r.Entry.HealthSupplies.ChargeShortfall);
            PrintMetric("Peak healing shortfall", r => r.Entry.HealthSupplies.PeakPowerShortfall);
            PrintMetric("Healing reserve shortfall", r => r.Entry.HealthSupplies.ReserveShortfall);

            PrintMetric("Adequate health reserve %", r => r.Entry.HealthSupplies.HasAdequateReserve ? 100 : 0);
            PrintMetric("Emergency health shortage %", r => r.Entry.HealthSupplies.HasEmergencyShortage ? 100 : 0);

            PrintMetric("Highest useful healing / max HP %",
                r => r.Entry.Player.MaxHealth > 0
                    ? 100.0M * r.Entry.HealthSupplies.HighestUsefulPower / r.Entry.Player.MaxHealth
                    : null);

            PrintMetric("Highest effective healing / max HP %",
                r => r.Entry.Player.MaxHealth > 0
                    ? 100.0M * r.Entry.HealthSupplies.HighestEffectivePower / r.Entry.Player.MaxHealth
                    : null);

            Console.WriteLine();
            Console.WriteLine("SKILL READINESS AT BOSS ENTRY");
            PrintPreparationHeader();

            PrintMetric("Eligible skills", r => r.Entry.Skills.EligibleSkills);
            PrintMetric("Ready skills", r => r.Entry.Skills.ReadySkills);
            PrintMetric("Skills on cooldown", r => r.Entry.Skills.SkillsOnCooldown);
            PrintMetric("Unaffordable skills", r => r.Entry.Skills.UnaffordableSkills);
            PrintMetric("Eligible ultimates", r => r.Entry.Skills.EligibleUltimates);
            PrintMetric("Ready ultimates", r => r.Entry.Skills.ReadyUltimates);

            PrintMetric("Any eligible ultimate ready %",
                r => r.Entry.Skills.EligibleUltimates > 0
                    ? (r.Entry.Skills.ReadyUltimates > 0 ? 100M : 0M)
                    : null);

            PrintAggregate("Eligible ultimate readiness %",
                group => Pct(group.Sum(r => (long)r.Entry.Skills.ReadyUltimates),
                    group.Sum(r => (long)r.Entry.Skills.EligibleUltimates)));

            Console.WriteLine();
            Console.WriteLine("BOSS STRENGTH AND ESTIMATED THREAT");
            PrintPreparationHeader();

            PrintMetric("Opening boss health", r => r.Entry.Boss.CurrentHealth);
            PrintMetric("Maximum boss health", r => r.Entry.Boss.MaxHealth);
            PrintMetric("Boss attack power", r => r.Entry.Boss.AttackPower);
            PrintMetric("Boss defense", r => r.Entry.Boss.Defense);
            PrintMetric("Boss resistance", r => r.Entry.Boss.Resistance);
            PrintMetric("Boss speed", r => r.Entry.Boss.Speed);
            PrintMetric("Boss elemental power", r => r.Entry.Boss.ElementalPower);
            PrintMetric("Estimated incoming damage", r => r.Entry.Threat.EstimatedIncomingDamage);
            PrintMetric("Desired player health", r => r.Entry.Threat.DesiredHealth);
            PrintMetric("Dangerous opening threat %", r => r.Entry.Threat.IsDangerous ? 100 : 0);
            PrintMetric("Incoming damage / max HP %",
                r => r.Entry.Player.MaxHealth > 0
                    ? 100.0M * r.Entry.Threat.EstimatedIncomingDamage / r.Entry.Player.MaxHealth
                    : null);

            Console.WriteLine();
            Console.WriteLine("BOSS ENCOUNTER HEALING PERFORMANCE");
            PrintPreparationHeader();

            PrintMetric("Health charges consumed", r => r.HealthChargesConsumed);

            PrintMetric("Requested healing power", r => r.HealthPowerRequested);
            PrintMetric("Healing prevented by effects", r => r.HealthPowerPreventedByEffects);
            PrintMetric("Healing power after prevention", r => r.HealthPowerAfterPrevention);
            PrintMetric("Healing lost to overhealing", r => r.HealthPowerLostToOverhealing);
            PrintMetric("Total wasted healing power", r => r.HealthPowerWasted);
            PrintMetric("Applicable healing power", r => r.HealthPowerApplicable);
            PrintMetric("Signed rounding adjustment", r => r.HealthRoundingAdjustment);
            PrintMetric("Actual consumable healing", r => r.HealthRestoredByConsumables);

            PrintAggregate("HP restored per consumed charge",
                group => Ratio(group.Sum(r => r.HealthRestoredByConsumables),
                    group.Sum(r => (long)r.HealthChargesConsumed)));

            PrintAggregate("Requested power per consumed charge",
                group => Ratio(group.Sum(r => r.HealthPowerRequested),
                    group.Sum(r => (long)r.HealthChargesConsumed)));

            PrintAggregate("Wasted power per consumed charge",
                group => Ratio(group.Sum(r => r.HealthPowerWasted),
                    group.Sum(r => (long)r.HealthChargesConsumed)));

            PrintAggregate("Healing efficiency %",
                group => Pct(group.Sum(r => r.HealthRestoredByConsumables),
                    group.Sum(r => r.HealthPowerRequested)));

            PrintAggregate("Healing prevention %",
                group => Pct(group.Sum(r => r.HealthPowerPreventedByEffects),
                    group.Sum(r => r.HealthPowerRequested)));

            PrintAggregate("Overhealing %",
                group => Pct(group.Sum(r => r.HealthPowerLostToOverhealing),
                    group.Sum(r => r.HealthPowerRequested)));

            PrintAggregate("Healing waste %",
                group => Pct(group.Sum(r => r.HealthPowerWasted),
                    group.Sum(r => r.HealthPowerRequested)));

            Console.WriteLine();
            Console.WriteLine("STATE AT BOSS ENCOUNTER END");
            PrintPreparationHeader();

            PrintMetric("Ending player health", r => r.EndingPlayerHealth);
            PrintMetric("Ending player health %", r => r.EndingPlayerHealthPercentage);
            PrintMetric("Ending boss health", r => r.EndingBossHealth);
            PrintMetric("Remaining health items", r => r.ExitHealthSupplies.ItemCount);
            PrintMetric("Remaining health charges", r => r.ExitHealthSupplies.Charges);
            PrintMetric("Remaining healing potential", r => r.ExitHealthSupplies.PotentialPower);
            PrintMetric("Highest remaining healing power", r => r.ExitHealthSupplies.HighestPower);
            PrintMetric("Highest remaining effective power", r => r.ExitHealthSupplies.HighestEffectivePower);
            PrintMetric("Remaining power per charge", r => r.ExitHealthSupplies.AveragePowerPerCharge);
            PrintMetric("Remaining health supplies %", r => r.HasRemainingHealthSupplies ? 100 : 0);

            Console.WriteLine();
            Console.WriteLine("BOSS DEATH SUPPLY CLASSIFICATION");

            if (deaths.Length == 0)
                Console.WriteLine("No boss encounter deaths recorded.");
            else
            {
                var withSupplies = deaths.Count(r => r.HasRemainingHealthSupplies);
                var withoutSupplies = deaths.Length - withSupplies;

                Console.WriteLine(
                    $"Deaths with remaining health supplies: {withSupplies}/{deaths.Length} ({Pct(withSupplies, deaths.Length)}%)");
                Console.WriteLine(
                    $"Deaths without health supplies: {withoutSupplies}/{deaths.Length} ({Pct(withoutSupplies, deaths.Length)}%)");
                Console.WriteLine(
                    $"Average remaining health charges at death: {deaths.Average(r => (decimal)r.ExitHealthSupplies.Charges):F2}");

                Console.WriteLine(
                    $"Average remaining healing potential at death: {deaths.Average(r => (decimal)r.ExitHealthSupplies.PotentialPower):F2}");

                Console.WriteLine(
                    $"Average strongest remaining potion at death: {deaths.Average(r => (decimal)r.ExitHealthSupplies.HighestPower):F2}");
            }

            foreach (var group in results.Where(r => r.Entry.ContextualReadiness != null).GroupBy(r => r.Outcome))
            {
                var observations = group.Select(r => r.Entry.ContextualReadiness!).ToArray();
                Console.WriteLine(
                    $"Contextual boss readiness {group.Key}: samples={observations.Length}; full-HP survivable={observations.Count(o => o.CanSurviveAtFullHealth)}; reference heal covers threat={observations.Count(o => o.CoversReferenceThreatWithBestHeal)}; weapon gaps={observations.Count(o => o.Equipment.HasWeaponReadinessGap)}; mean reference shortfall={observations.Average(o => o.ReferenceRestorationShortfall):F2}");
            }

            PrintBossPreparationDistributions(results);

            void PrintMetric(string label, Func<BossPreparationResult, decimal?> selector, string format = "F2")
            {
                string Mean(BossPreparationResult[] group)
                {
                    var values = group.Select(selector).Where(v => v.HasValue).Select(v => v!.Value).ToArray();

                    return values.Length > 0 ? values.Average().ToString(format, CultureInfo.InvariantCulture) : "-";
                }

                Console.WriteLine(
                    $"{label,-40} {Mean(victories),12} {Mean(deaths),12} {Mean(stalls),12} {Mean(timeouts),12}");
            }

            void PrintAggregate(string label, Func<BossPreparationResult[], string> selector)
            {
                string Value(BossPreparationResult[] group) => group.Length > 0 ? selector(group) : "-";

                Console.WriteLine(
                    $"{label,-40} {Value(victories),12} {Value(deaths),12} {Value(stalls),12} {Value(timeouts),12}");
            }
        }

        Console.WriteLine();
        Console.WriteLine("Weapon-specific averages exclude encounters without an equipped weapon.");
        Console.WriteLine("Weapon rune averages exclude encounters without an equipped weapon rune.");
        Console.WriteLine(
            "Armor totals include all recorded equipped armor pieces; usable armor counts exclude broken or level-ineligible pieces.");
        Console.WriteLine(
            "Average power per charge is the mean of encounter-level charge-weighted inventory averages.");
        Console.WriteLine(
            "Consumed power per charge and healing efficiency use pooled totals within each outcome group.");
        Console.WriteLine("Any eligible ultimate ready % excludes encounters without an eligible ultimate.");
        Console.WriteLine("Eligible ultimate readiness % uses pooled ready and eligible ultimate skill counts.");
        Console.WriteLine(
            "Estimated incoming damage uses the existing diagnostic threat assessment, not actual future damage.");
        Console.WriteLine("Ending boss health is absolute HP because boss maximum health changes between phases.");
    }

    private static void PrintPreparationHeader()
    {
        Console.WriteLine($"{"Metric",-40} {"Victory",12} {"Death",12} {"Stall",12} {"Timeout",12}");
        Console.WriteLine(new string('-', 92));
    }

    private static void PrintBossPreparationDistributions(IReadOnlyCollection<BossPreparationResult> results)
    {
        PrintDistribution("BOSS DAMAGE TYPE DISTRIBUTION", r => r.Entry.Boss.DamageType.ToString());

        PrintDistribution("BOSS IDENTITY DISTRIBUTION", r => r.Entry.Boss.Name);

        PrintDistribution("BOSS ELEMENTAL ATTACK DISTRIBUTION", r => r.Entry.Boss.AttackElement?.ToString() ?? "None");

        PrintDistribution("BOSS ELEMENTAL VULNERABILITY DISTRIBUTION",
            r => r.Entry.Boss.Vulnerability?.ToString() ?? "None");

        PrintDistribution("BOSS ELEMENTAL RESILIENCE DISTRIBUTION", r => r.Entry.Boss.Resilience?.ToString() ?? "None");

        PrintDistribution("EQUIPPED WEAPON DISTRIBUTION", r => r.Entry.Weapon?.Name ?? "None");

        PrintDistribution("WEAPON RUNE ELEMENT DISTRIBUTION", r => r.Entry.Weapon?.Rune?.Element.ToString() ?? "None");

        foreach (var armorType in Enum.GetValues<ArmorType>())
        {
            PrintDistribution($"EQUIPPED ARMOR DISTRIBUTION — {armorType}", r =>
            {
                var armor = r.Entry.Armor.FirstOrDefault(a => a.ArmorType == armorType);

                return armor?.Name ?? "None";
            });

            PrintDistribution($"ARMOR RUNE ELEMENT DISTRIBUTION — {armorType}", r =>
            {
                var armor = r.Entry.Armor.FirstOrDefault(a => a.ArmorType == armorType);

                return armor?.Rune?.Element.ToString() ?? "None";
            });
        }

        void PrintDistribution(string heading, Func<BossPreparationResult, string> selector)
        {
            Console.WriteLine();
            Console.WriteLine(heading);
            Console.WriteLine(
                $"{"Category",-48} {"Attempts",8} {"Wins",6} {"Deaths",7} {"Stalls",7} {"Timeouts",9} {"Win%",8}");

            foreach (var group in results.GroupBy(selector).OrderByDescending(g => g.Count())
                         .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                var attempts = group.Count();
                var wins = group.Count(r => r.Outcome == EncounterOutcome.Victory);
                var deaths = group.Count(r => r.Outcome == EncounterOutcome.Death);
                var stalls = group.Count(r => r.Outcome.IsStall());
                var timeouts = group.Count(r => r.Outcome == EncounterOutcome.Timeout);

                Console.WriteLine(
                    $"{group.Key,-48} {attempts,8} {wins,6} {deaths,7} {stalls,7} {timeouts,9} {Pct(wins, attempts, "F1"),8}");
            }
        }
    }

    private static void PrintAdaptiveHealthPurchasing(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("ADAPTIVE HEALTH CONSUMABLE PURCHASING");
        Console.WriteLine(
            "Floor   Visits Purchases Upgrades    Sold ChargesSold PotentialSold  SaleRevenue  FailedRepl");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];

            if (s.Reached == 0) continue;

            Console.WriteLine(
                $"{level,5} {s.MerchantVisits,8} {s.HealthPurchases,9} {s.HealthSupplyUpgrades,8} {s.HealthConsumablesSold,7} {s.HealthChargesSold,11} {s.HealthPotentialPowerSold,13} {s.HealthConsumableSaleRevenue,12:F2} {s.HealthReplacementFailures,11}");
        }

        Console.WriteLine();
        Console.WriteLine("ADAPTIVE HEALTH PURCHASING EFFICIENCY");
        Console.WriteLine(
            "Floor  Purchases/Run Upgrades/Run Sales/Run Upgrade% Charges/Sale Power/Sale Gold/Sale ReplSuccess%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];

            if (s.Reached == 0) continue;

            decimal Avg(decimal value) => value / s.Reached;

            var averageSaleRevenue = s.HealthConsumablesSold > 0
                ? (s.HealthConsumableSaleRevenue / s.HealthConsumablesSold).ToString("F2", CultureInfo.InvariantCulture)
                : "-";

            var replacementAttempts = (long)s.HealthSupplyReplacements + s.HealthReplacementFailures;

            Console.WriteLine(
                $"{level,5} {Avg(s.HealthPurchases),14:F2} {Avg(s.HealthSupplyUpgrades),12:F2} {Avg(s.HealthConsumablesSold),9:F2} {Pct(s.HealthSupplyUpgrades, s.HealthPurchases, "F1"),8} {Ratio(s.HealthChargesSold, s.HealthConsumablesSold),12} {Ratio(s.HealthPotentialPowerSold, s.HealthConsumablesSold),10} {averageSaleRevenue,9} {Pct(s.HealthSupplyReplacements, replacementAttempts, "F1"),12}");
        }

        Console.WriteLine(
            "Visits, purchases, upgrades, sales and failed replacements are aggregate counts in the first table.");
        Console.WriteLine("Purchases count consumable items, not individual charges.");
        Console.WriteLine(
            "Upgrades include successful peak-healing improvements and replacements of inferior supplies.");
        Console.WriteLine("ChargesSold = remaining charges removed through successful health consumable sales.");
        Console.WriteLine("PotentialSold = raw healing power multiplied by remaining charges on sold consumables.");
        Console.WriteLine(
            "SaleRevenue is included in existing total sale revenue and income; it is not additional income.");
        Console.WriteLine("FailedRepl = replacement purchases rejected and rolled back.");
        Console.WriteLine("Per-run averages use all campaigns reaching the floor, including failures.");
        Console.WriteLine("Upgrade% = successful health upgrades divided by health purchases.");
        Console.WriteLine("Replacement success rate = completed replacements divided by all replacement attempts.");
        Console.WriteLine("Merchant statistics include both pre-encounter and post-victory visits.");
        Console.WriteLine("'-' indicates no applicable observations.");
    }

    private static void PrintRepairSupplyAdequacy(CombatEnduranceStats[] rows, CombatPolicy policy)
    {
        Console.WriteLine("\nREPAIR SUPPLY ADEQUACY AT ENCOUNTER START");
        Console.WriteLine("Floor  Samples Adequate Insufficient Adequate% NoSupplies Critical Broken");
        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;
            Console.WriteLine(
                $"{level,5} {s.RepairSupplyObservations,8} {s.AdequateRepairReserveObservations,8} {s.EncountersWithInsufficientRepairReserve,12} {Pct(s.AdequateRepairReserveObservations, s.RepairSupplyObservations, "F1"),9} {s.EncountersWithoutRepairSupplies,10} {s.EncountersWithCriticalEquipment,8} {s.EncountersWithBrokenEquipment,6}");
        }

        Console.WriteLine("\nREPAIR RESTORATION RESERVE OBSERVATIONS");
        Console.WriteLine(
            "Floor  AvgCharges TargetCharges ChargeShortfall RawPower UsefulPower TargetPower PowerShortfall");
        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;
            string Avg(long value) => Ratio(value, s.RepairSupplyObservations);
            Console.WriteLine(
                $"{level,5} {Avg(s.ObservedRepairCharges),11} {Avg(s.ObservedRepairTargetCharges),13} {Avg(s.ObservedRepairChargeShortfall),15} {Avg(s.ObservedRepairPotentialPower),8} {Avg(s.ObservedRepairUsefulPotentialPower),11} {Avg(s.ObservedRepairTargetReservePower),11} {Avg(s.ObservedRepairReserveShortfall),14}");
        }

        Console.WriteLine(
            "Samples count encounter-entry observations, not campaigns. All reserve averages use those observations.");
        Console.WriteLine("Adequate requires both the charge target and useful restoration reserve to be met.");
        Console.WriteLine(
            "Critical counts encounters with critical equipped gear; Broken counts encounters with broken compatible, level-eligible inventory gear (changed from equipped-only accounting). Classifications may overlap.");
        Console.WriteLine(
            "UsefulPower caps each charge at the maximum repairable durability deficit; it is not guaranteed actual restoration.");
        Console.WriteLine(
            "Shortfalls are averaged per encounter, including zero shortfalls; they are not differences between pooled averages.");
        if (policy == CombatPolicy.BasicOnly)
            Console.WriteLine(
                "BasicOnly: repair reserve observations are descriptive only; this policy does not use repair supplies.");
        Console.WriteLine("'-' indicates no applicable observations.");
    }

    private static void PrintEncounterEquipmentReadiness(CombatEnduranceStats[] rows)
    {
        Console.WriteLine("\nEQUIPMENT READINESS AT ENCOUNTER START");
        Console.WriteLine(
            "Floor Samples MissingWeapon WithBackup Neither AdequateRepairButUnarmed EmergencyShortage AvgDeficit BrokenInventory BrokenEquipped AvgBackups");
        foreach (var (s, level) in rows.Select((s, level) => (s, level)).Where(x => x.level > 0 && x.s.Reached > 0))
            Console.WriteLine(
                $"{level,5} {s.RepairSupplyObservations,7} {s.EncountersWithoutUsableWeapon,13} {s.EncountersWithCompatibleBackup,10} {s.EncountersWithoutWeaponOrBackup,7} {s.EncountersWithAdequateRepairButNoWeapon,23} {s.EncountersWithEmergencyRepairShortage,17} {Ratio(s.ObservedEmergencyRepairShortfall, s.RepairSupplyObservations),10} {s.EncountersWithBrokenEquipment,15} {s.EncountersWithBrokenEquippedEquipment,14} {Ratio(s.ObservedCompatibleBackupCount, s.RepairSupplyObservations),10}");

        var samples = rows.Sum(s => (long)s.RepairSupplyObservations);
        var missing = rows.Sum(s => (long)s.EncountersWithoutUsableWeapon);
        Console.WriteLine(
            $"Encounter-entry samples: {samples:N0}; missing usable weapon: {missing:N0} ({Pct(missing, samples, "F2")}%)");
        Console.WriteLine(
            $"Missing usable weapon and backup: {rows.Sum(s => (long)s.EncountersWithoutWeaponOrBackup):N0}");
        Console.WriteLine(
            $"Adequate repair reserve but missing usable weapon: {rows.Sum(s => (long)s.EncountersWithAdequateRepairButNoWeapon):N0}");
        Console.WriteLine(
            $"Emergency shortage entries: {rows.Sum(s => (long)s.EncountersWithEmergencyRepairShortage):N0}; total uncovered durability: {rows.Sum(s => s.ObservedEmergencyRepairShortfall):N0}");
        Console.WriteLine(
            $"Broken inventory item observations: {rows.Sum(s => s.ObservedBrokenInventoryEquipmentCount):N0}; broken equipped item observations: {rows.Sum(s => s.ObservedBrokenEquippedEquipmentCount):N0}");
        Console.WriteLine(
            "Counts are encounter observations, not unique items or players. Repair adequacy does not guarantee weapon readiness or timely repairs.");
    }

    private static void PrintMerchantEquipmentReadiness(CombatEnduranceStats[] rows)
    {
        Console.WriteLine("\nADAPTIVE MERCHANT EQUIPMENT READINESS");
        if (rows.All(s => s.MerchantEntryReadiness.Samples == 0 && s.MerchantExitReadiness.Samples == 0))
        {
            Console.WriteLine("Not recorded: merchant readiness observation hooks have not been called.");
            return;
        }

        Console.WriteLine(
            "Floor Stage Samples Forecast MissingWeapon WithBackup Neither Gap WearShortfall AvgPrimary AvgBackup AvgTarget AvgUncovered AvgRepairPotential AvgVacantArmor AvgCriticalArmor AvgBrokenInventory");
        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;
            PrintRow(level, "Entry", s.MerchantEntryReadiness);
            PrintRow(level, "Exit", s.MerchantExitReadiness);
        }

        PrintTotals("Entry", rows.Select(s => s.MerchantEntryReadiness));
        PrintTotals("Exit", rows.Select(s => s.MerchantExitReadiness));
        Console.WriteLine(
            "Gap includes missing weapon or carried durability below planning target. Repair potential is not counted as carried durability.");
        Console.WriteLine(
            "Forecast counts supplied wear forecasts; other samples use the configured planning floor. Entry/exit differences are net changes, not paired shortage resolutions.");

        static void PrintRow(int level, string stage, EquipmentReadinessObservations o)
        {
            string Avg(long value) => Ratio(value, o.Samples);
            Console.WriteLine(
                $"{level,5} {stage,5} {o.Samples,7} {o.ForecastSamples,8} {o.MissingWeapon,13} {o.WithBackup,10} {o.MissingWeaponAndBackup,7} {o.ReadinessGaps,5} {o.WearShortfallObservations,13} {Avg(o.PrimaryDurability),10} {Avg(o.BackupDurability),9} {Avg(o.TargetBasicAttackCapacity),9} {Avg(o.UncoveredBasicAttacks),12} {Avg(o.PotentialSingleChargeRepair),18} {Avg(o.VacantArmorSlots),14} {Avg(o.CriticalArmorCount),16} {Avg(o.BrokenInventoryCount),18}");
        }

        static void PrintTotals(string stage, IEnumerable<EquipmentReadinessObservations> observations)
        {
            var values = observations.ToArray();
            var samples = values.Sum(o => o.Samples);
            var missing = values.Sum(o => o.MissingWeapon);
            var gaps = values.Sum(o => o.ReadinessGaps);
            Console.WriteLine(
                $"{stage}: samples={samples:N0}, missing weapon={missing:N0} ({Pct(missing, samples, "F2")}%), readiness gaps={gaps:N0} ({Pct(gaps, samples, "F2")}%), mean uncovered wear={Ratio(values.Sum(o => o.UncoveredBasicAttacks), samples)}");
        }
    }

    private static void PrintAdaptiveRepairPurchasing(CombatEnduranceStats[] rows, CombatPolicy policy)
    {
        Console.WriteLine("\nREPAIR SUPPLY PURCHASING AND REPLACEMENT");
        if (policy == CombatPolicy.BasicOnly)
        {
            Console.WriteLine("Not applicable: BasicOnly does not purchase repair supplies.");
            return;
        }

        Console.WriteLine(
            "Floor  Visits Attempts Purchases Failures Replacements FailedRepl ChargesSold RawPowerSold UsefulPowerSold SaleRevenue Success% ReplSuccess%");
        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;
            Console.WriteLine(
                $"{level,5} {s.MerchantVisits,7} {s.RepairSupplyPurchaseAttempts,8} {s.RepairPurchases,9} {s.RepairSupplyPurchaseFailures,8} {s.RepairSupplyReplacements,12} {s.RepairReplacementFailures,10} {s.RepairChargesSold,11} {s.RepairPotentialPowerSold,12} {s.RepairUsefulPotentialPowerSold,15} {s.RepairConsumableSaleRevenue,11:F2} {Pct(s.RepairPurchases, s.RepairSupplyPurchaseAttempts, "F1"),8} {Pct(s.RepairSupplyReplacements, (long)s.RepairSupplyReplacements + s.RepairReplacementFailures, "F1"),12}");
        }

        Console.WriteLine("Counts and revenue are aggregate totals; purchases count items, not charges.");
        Console.WriteLine(
            "Replacements count completed exchanges only. Failed replacements are included in purchase failures.");
        Console.WriteLine("SaleRevenue is already included in Income and SaleRevenue; do not add it again.");
        Console.WriteLine("Replacement success rate uses completed sales plus failed exchanges as its denominator.");

        Console.WriteLine("\nREPAIR SUPPLY SHORTAGE CLASSIFICATIONS");
        Console.WriteLine("Floor  Visits Satisfied Satisfied% NoUsefulOffers BudgetBlocked CapacityBlocked");
        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;
            Console.WriteLine(
                $"{level,5} {s.MerchantVisits,7} {s.RepairSupplyReserveSatisfied,9} {Pct(s.RepairSupplyReserveSatisfied, s.MerchantVisits, "F1"),10} {s.RepairSupplyNoUsefulOffers,14} {s.RepairSupplyUnaffordable,13} {s.RepairSupplyCapacityRejected,15}");
        }

        Console.WriteLine(
            "Shortage classifications are end-of-visit observations using remaining local stock and discretionary budget.");
        Console.WriteLine(
            "Budget and capacity restrictions can overlap; classifications need not cover every unsatisfied visit.");
        Console.WriteLine(
            "NoUsefulOffers includes visits without an eligible remaining offer, not necessarily merchants with no repair stock.");
        Console.WriteLine(
            "New consumable restocks may be reconsidered in bounded passes; equipment restocks remain deferred.");
    }

    private static void PrintEquipmentMaintenance(CombatEnduranceStats[] rows)
    {
        Console.WriteLine("\nADAPTIVE EQUIPMENT MAINTENANCE");
        Console.WriteLine(
            "Floor CriticalW CriticalA PreventiveW PreventiveA RepairUses WSwitch ASwitch WSlotFill ASlotFill WBreak ABreak NoWpn");
        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;
            Console.WriteLine(
                $"{level,5} {s.CriticalWeaponRepairUses,9} {s.CriticalArmorRepairUses,9} {s.PreventiveWeaponRepairUses,11} {s.PreventiveArmorRepairUses,11} {s.RepairUses,10} {s.MaintenanceWeaponSwitches,7} {s.MaintenanceArmorSwitches,7} {s.MaintenanceWeaponSlotFills,9} {s.MaintenanceArmorSlotFills,9} {s.WeaponBreaks,6} {s.ArmorBreaks,6} {s.NoWeaponTurns,5}");
        }

        Console.WriteLine(
            "All counts are floor totals. Critical repairs occur at or below the configured threshold; preventive repairs occur above it.");
        Console.WriteLine(
            "Repair categories count consumed charges in maintenance-aware decisions only; RepairUses includes all repair charges.");
        Console.WriteLine(
            "Switches count successful equip operations selecting a safer alternative to the strongest eligible item, not repeated selection evaluations.");
        Console.WriteLine(
            "Slot fills count maintenance-aware equip operations filling an unusable or empty slot, including initial acquisition; they are not exclusively breakage recoveries.");
        Console.WriteLine(
            "Breakages and unarmed basic attempts use existing combat counters; no avoided-breakage estimate is inferred.");

        Console.WriteLine("\nADAPTIVE BACKUP WEAPON ACQUISITION AND RETENTION");
        Console.WriteLine(
            "Floor Visits RetentionVisits BackupPurchases BackupSpend AllWeaponPurchases BackupPurchase% WBreak/Run ABreak/Run NoWpn/Run");
        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;
            Console.WriteLine(
                $"{level,5} {s.MerchantVisits,6} {s.BackupWeaponRetentionVisits,15} {s.BackupWeaponPurchases,15} {s.BackupWeaponSpend,11:F2} {s.WeaponPurchases,18} {Pct(s.BackupWeaponPurchases, s.WeaponPurchases, "F1"),15} {Ratio(s.WeaponBreaks, s.Reached),10} {Ratio(s.ArmorBreaks, s.Reached),10} {Ratio(s.NoWeaponTurns, s.Reached),9}");
        }

        Console.WriteLine(
            "RetentionVisits counts merchant visits protecting a compatible spare through the explicit backup rule.");
        Console.WriteLine(
            "BackupPurchases counts successful purchases through the backup acquisition path, even if the purchased weapon becomes equipped immediately.");
        Console.WriteLine("BackupSpend is included in Equipment expenditure; do not add it again.");
        Console.WriteLine("Per-run rates use campaigns reaching each floor, including failures.");
    }

    private static void PrintEncounterFailures(CombatEnduranceStats[] rows)
    {
        Console.WriteLine("\nDETAILED ENCOUNTER FAILURE SNAPSHOTS");
        var failures = rows.SelectMany(s => s.EncounterFailures).OrderBy(f => f.Floor).ThenBy(f => f.Iteration)
            .ToArray();
        Console.WriteLine(
            $"Captured failures={failures.Length}; deaths={failures.Count(f => f.Outcome == EncounterOutcome.Death)}; stalls={failures.Count(f => f.Outcome.IsStall())}; timeouts={failures.Count(f => f.Outcome == EncounterOutcome.Timeout)}");
        if (failures.Length == 0) return;
        Console.WriteLine(
            "Entry and exit states are captured before combat and before cleanup respectively. Out-of-combat deaths are excluded.");
        Console.WriteLine(
            "Recent action state is sampled when messages are collected, not necessarily at the exact action instant.");
        Console.WriteLine(
            "Monster skill affordability is not assessed against a resource pool; cooldown readiness does not imply level eligibility.");
        foreach (var f in failures)
        {
            Console.WriteLine(
                $"\nITERATION {f.Iteration} | FLOOR {f.Floor:D2} | {f.Entry.Player.Archetype} | {f.CombatPolicy}/{f.DecisionPolicy} | {f.EncounterThreat} | {f.Outcome} | Rounds={f.Rounds}");
            PrintFailureState("ENTRY", f.Entry);
            PrintFailureState("EXIT", f.Exit);
            if (f.DiagnosticDetails is { } details)
            {
                Console.WriteLine(
                    $"  READINESS: entry/exit usable weapon={details.Entry.Equipment.HasUsableWeapon}/{details.Exit.Equipment.HasUsableWeapon}; carried durability={details.Entry.Equipment.CarriedBasicAttackCapacity}/{details.Exit.Equipment.CarriedBasicAttackCapacity}; healing shortfall={details.Entry.HealthShortfallAfterBestHeal}/{details.Exit.HealthShortfallAfterBestHeal}");
                Console.WriteLine(
                    $"  THREAT: last pre-action round={details.LastPreActionThreatRound}; incoming={details.LastPreActionThreat?.IncomingDamage}; last action round={details.LastThreatRound}; incoming={details.LastActionThreat?.IncomingDamage}");
                if (details.Weaponless is { } w)
                    Console.WriteLine(
                        $"  WEAPONLESS: entry={w.EnteredWithoutUsableWeapon}; first round={w.FirstWeaponlessRound}; periods={w.GracePeriodsStarted}; completed grace rounds={w.CompletedWeaponlessGraceRounds}; consecutive={w.ConsecutiveWeaponlessGraceRounds}/{w.GraceRoundLimit}; turns={w.WeaponlessPlayerTurns}; damage/support skills={w.UnarmedDamageSkillActivations}/{w.UnarmedSupportActivations}; recoveries={w.WeaponRecoveries}; exhausted={w.GracePeriodExhausted}");
            }

            var a = f.Activity;
            Console.WriteLine(
                $"  ACTIVITY: direct damage={a.DirectDamage}; DoT={a.DamageOverTime}; HP lost={a.HealthLost}; consumable healing={a.HealthRestoredByConsumables}; skill healing={a.HealthRestoredBySkills}; durability restored={a.DurabilityRestored}");
            Console.WriteLine(
                $"  Charges used health/repair/resource={a.HealthChargesUsed}/{a.RepairChargesUsed}/{a.ResourceChargesUsed}; breaks weapon/armor={a.WeaponBreakages}/{a.ArmorBreakages}; unarmed basic attempts={a.WeaponlessActions}; monsters defeated={a.MonstersDefeated}");
            if (f.InvestmentPlanningSource != null)
                Console.WriteLine($"  INVESTMENT PLANNING: {f.InvestmentPlanningSource}");
            if (f.RecentEquipmentInvestments.Count > 0)
            {
                Console.WriteLine($"  RECENT PERMANENT INVESTMENT DECISIONS ({f.RecentEquipmentInvestments.Count}):");
                foreach (var d in f.RecentEquipmentInvestments)
                    Console.WriteLine(
                        $"    L{d.Floor:D2} {d.InvestmentType} {d.ItemName}; executed={d.Executed}; quote={d.QuotedCost:F2}; projected resale={d.ProjectedSaleRevenue:F2}; actual spend/sale={d.ActualSpend:F2}/{d.ActualSaleRevenue:F2}; expected ATK/DEF/RES={d.ExpectedAttackGain:F2}/{d.ExpectedDefenseGain:F2}/{d.ExpectedResistanceGain:F2}; actual raw deltas={d.ActualAttackGain}/{d.ActualDefenseGain}/{d.ActualResistanceGain}; utility={d.ExpectedUtility:F4}, risk-adjusted={d.AdjustedUtility:F4}; {d.Reason}");
            }

            Console.WriteLine($"  RECENT ACTIONS ({f.RecentActions.Count}):");
            foreach (var action in f.RecentActions)
                Console.WriteLine(
                    $"    R{action.Round:D3} {action.Actor}: {action.Action}{(action.Target == null ? "" : $" -> {action.Target}")}; HP={action.PlayerHealth}; resource={action.PlayerResource}; weapon durability={action.WeaponDurability?.ToString() ?? "None"}{(action.Detail == null ? "" : $"; {action.Detail}")}");
        }
    }

    private static void PrintFailureState(string heading, EncounterFailureStateSnapshot state)
    {
        var p = state.Player;
        Console.WriteLine(
            $"  {heading}: HP={p.CurrentHealth}/{p.MaxHealth}; resource={p.CurrentResource}/{p.MaxResource}; gold={p.Gold:F2}; ATK={p.Attack}; MAG={p.Magic}; DEF={p.Defense}; RES={p.Resistance}; SPD={p.Speed}; dodge={p.DodgeChance:P2}");

        string Rune(RunePreparationSnapshot? rune) => rune == null
            ? "None"
            : $"{rune.Name} ({rune.Element}, T{rune.Tier}, power={rune.EffectivePower})";

        string Weapon(WeaponPreparationSnapshot w) =>
            $"{w.Name} L{w.RequiredLevel}, ATK={w.AttackPower}, damage={w.DamageType}, DUR={w.Durability}, score={w.EquipmentScore:F2}, rune={Rune(w.Rune)}";

        Console.WriteLine($"    Weapon: {(state.Weapon == null ? "None" : Weapon(state.Weapon))}");
        foreach (var armor in state.Armor)
            Console.WriteLine(
                $"    Armor: {armor.Name} ({armor.ArmorType}) L{armor.RequiredLevel}, DEF={armor.Defense}, RES={armor.Resistance}, DUR={armor.Durability}, score={armor.EquipmentScore:F2}, rune={Rune(armor.Rune)}");
        Console.WriteLine($"    Compatible backup weapons: {state.BackupWeapons.Count}");
        foreach (var backup in state.BackupWeapons) Console.WriteLine($"      {Weapon(backup)}");
        var h = state.HealthSupplies;
        Console.WriteLine(
            $"    Health supplies: items={h.ItemCount}, charges={h.Charges}/{h.TargetCharges}, raw power={h.PotentialPower}, useful power={h.UsefulPotentialPower}/{h.TargetReservePower}, lowest/highest raw power={h.LowestPower}/{h.HighestPower}, highest useful={h.HighestUsefulPower}/{h.TargetPeakPower}, highest effective={h.HighestEffectivePower}");
        Console.WriteLine(
            $"    Health reserve: charge shortfall={h.ChargeShortfall}, peak shortfall={h.PeakPowerShortfall}, reserve shortfall={h.ReserveShortfall}, adequate={h.HasAdequateReserve}, emergency={h.HasEmergencyShortage}");

        var r = state.RepairSupplies;
        Console.WriteLine(
            $"    Weapon readiness: usable weapon={r.HasUsableWeapon}, usable compatible backups={r.UsableCompatibleBackupCount}, emergency repair shortfall={r.EmergencyRepairShortfall}");
        Console.WriteLine(
            $"    Repair supplies: items={r.ItemCount}, charges={r.Charges}/{r.TargetCharges}, raw power={r.PotentialPower}, useful power={r.UsefulPotentialPower}/{r.TargetReservePower}, highest useful={r.HighestUsefulPower}, lowest/highest raw power={r.LowestPower}/{r.HighestPower}, charge shortfall={r.ChargeShortfall}, reserve shortfall={r.ReserveShortfall}");
        Console.WriteLine(
            $"    Equipment: repairable={r.RepairableEquipmentCount}, critical={r.CriticalEquipmentCount}, broken inventory={r.BrokenEquipmentCount}, broken equipped={r.BrokenEquippedEquipmentCount}, missing durability={r.MissingDurability}");
        Console.WriteLine(
            $"    Skill readiness: eligible={state.Skills.EligibleSkills}, ready={state.Skills.ReadySkills}, cooldown={state.Skills.SkillsOnCooldown}, unaffordable={state.Skills.UnaffordableSkills}, ready ultimates={state.Skills.ReadyUltimates}/{state.Skills.EligibleUltimates}");
        PrintSkills(state.PlayerSkills, true);
        PrintEffects(state.PlayerEffects);
        Console.WriteLine($"    Monsters alive={state.Monsters.Count(m => m.IsAlive)}/{state.Monsters.Count}");
        foreach (var m in state.Monsters)
        {
            Console.WriteLine(
                $"      {m.Name} L{m.Level} ({m.Threat}): HP={m.CurrentHealth}/{m.MaxHealth}, ATK={m.AttackPower}, DEF={m.Defense}, RES={m.Resistance}, SPD={m.Speed}, damage={m.DamageType}, element={m.AttackElement?.ToString() ?? "None"}, elemental power={m.ElementalPower}, vulnerability={m.Vulnerability?.ToString() ?? "None"}, resilience={m.Resilience?.ToString() ?? "None"}");
            PrintSkills(m.Skills, false);
            PrintEffects(m.Effects);
        }

        static void PrintSkills(IEnumerable<EncounterSkillSnapshot> skills, bool player)
        {
            foreach (var skill in skills)
                Console.WriteLine(
                    $"        Skill: {skill.Name} L{skill.RequiredLevel}, cost={skill.Cost}, cooldown={skill.Cooldown}, cooldown ready={skill.IsReady}, affordable={(player ? skill.IsAffordable.ToString() : "N/A")}");
        }

        static void PrintEffects(IEnumerable<EncounterEffectSnapshot> effects)
        {
            foreach (var effect in effects)
                Console.WriteLine($"        Effect: {effect.Name}, remaining={effect.RemainingDuration}");
        }
    }

    public static void RecordDeathState(Player p, CombatEnduranceStats s)
    {
        s.GoldAtDeath += p.AvailableGold();

        var healthCharges = Charges(p, ConsumableType.Health);
        var repairCharges = Charges(p, ConsumableType.Durability);
        var resourceCharges = Charges(p, ConsumableType.Resource);

        s.HealthChargesAtDeath += healthCharges;
        s.RepairChargesAtDeath += repairCharges;
        s.ResourceChargesAtDeath += resourceCharges;

        if (healthCharges == 0)
            s.DeathWithoutHealing++;
    }

    public static void IncrementThreatCount(Dictionary<ThreatLevel, int> counts, ThreatLevel threat)
    {
        Increment(counts, threat);
    }

    private static void PrintConsumableEfficiency(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("COMBAT CONSUMABLE EFFICIENCY");
        Console.WriteLine(
            "Floor Type       Uses    Requested    Restored      Waste    Prevented      Excess    Rounding   Efficiency%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            PrintRow(level, "Health", s.HealthUses, s.HealthPowerRequested,
                s.HealthRestoredByConsumables, s.HealthPowerWasted,
                s.HealthPowerPreventedByEffects, s.HealthPowerLostToOverhealing,
                s.HealthRoundingAdjustment, s.Reached);

            PrintRow(level, "Repair", s.RepairUses, (decimal)s.DurabilityRestored + s.RepairPowerWasted,
                s.DurabilityRestored, s.RepairPowerWasted, 0M,
                s.RepairPowerWasted, 0M, s.Reached);

            PrintRow(level, "Resource", s.ResourceUses, (decimal)s.ResourceRestored + s.ResourcePowerWasted,
                s.ResourceRestored, s.ResourcePowerWasted, 0M,
                s.ResourcePowerWasted, 0M, s.Reached);
        }

        Console.WriteLine("All restoration quantities and usage counts are averages per campaign reaching the floor.");
        Console.WriteLine("Requested = nominal restoration power consumed.");
        Console.WriteLine("Prevented = healing power prevented by active effects.");
        Console.WriteLine("Excess = restoration exceeding the available deficit.");
        Console.WriteLine("Waste = prevented power plus excess power.");
        Console.WriteLine("Rounding = signed adjustment between applicable power and actual integer restoration.");
        Console.WriteLine("Restored = requested - prevented - excess + rounding.");
        Console.WriteLine("Efficiency% = actual restoration divided by requested restoration power.");
        Console.WriteLine("Health consumable statistics exclude healing skills and resting.");
        Console.WriteLine("Repair and resource restoration do not currently use fractional healing modifiers.");
        Console.WriteLine("'-' indicates no applicable requested power.");

        static void PrintRow(int level, string type, int uses, decimal requested, long restored,
            decimal wasted, decimal prevented, decimal excess, decimal rounding, int reached)
        {
            decimal Avg(decimal n) => n / reached;

            Console.WriteLine(
                $"{level,5} {type,-10} {Avg(uses),7:F1} {Avg(requested),12:F2} {Avg(restored),11:F2} {Avg(wasted),10:F2} {Avg(prevented),12:F2} {Avg(excess),11:F2} {Avg(rounding),11:+0.00;-0.00;0.00} {Pct(restored, requested, "F1"),13}");
        }
    }

    private static void PrintHealingAccounting(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("COMBAT HEALING POWER ACCOUNTING");
        Console.WriteLine(
            "Floor Source        Requested   Prevented   Overhealing       Waste   Applicable    Rounding    Restored   Efficiency%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            PrintRow(level, "Consumable", s.HealthPowerRequested,
                s.HealthPowerPreventedByEffects, s.HealthPowerLostToOverhealing,
                s.HealthRoundingAdjustment, s.HealthRestoredByConsumables, s.Reached);

            PrintRow(level, "Skill", s.SkillHealingRequested,
                s.SkillHealingPreventedByEffects, s.SkillHealingLostToOverhealing,
                s.SkillHealingRoundingAdjustment, s.HealthRestoredBySkills, s.Reached);

            PrintRow(level, "Combined", s.TotalCombatHealingRequested,
                s.TotalCombatHealingPrevented, s.TotalCombatOverhealing,
                s.TotalCombatHealingRoundingAdjustment, s.HealthRestored, s.Reached);
        }

        Console.WriteLine();
        Console.WriteLine("CUMULATIVE COMBAT HEALING");

        Console.WriteLine(
            "Source          Requested      Prevented    Overhealing         Waste     Applicable      Rounding       Restored   Efficiency%");

        PrintTotal("Consumable",
            rows.Sum(s => s.HealthPowerRequested),
            rows.Sum(s => s.HealthPowerPreventedByEffects),
            rows.Sum(s => s.HealthPowerLostToOverhealing),
            rows.Sum(s => s.HealthRoundingAdjustment),
            rows.Sum(s => s.HealthRestoredByConsumables));

        PrintTotal("Skill",
            rows.Sum(s => s.SkillHealingRequested),
            rows.Sum(s => s.SkillHealingPreventedByEffects),
            rows.Sum(s => s.SkillHealingLostToOverhealing),
            rows.Sum(s => s.SkillHealingRoundingAdjustment),
            rows.Sum(s => s.HealthRestoredBySkills));

        PrintTotal("Combined",
            rows.Sum(s => s.TotalCombatHealingRequested),
            rows.Sum(s => s.TotalCombatHealingPrevented),
            rows.Sum(s => s.TotalCombatOverhealing),
            rows.Sum(s => s.TotalCombatHealingRoundingAdjustment),
            rows.Sum(s => s.HealthRestored));

        Console.WriteLine();
        Console.WriteLine("Per-floor quantities are averages per campaign reaching the floor.");
        Console.WriteLine("Cumulative quantities are aggregate totals across all floors and campaigns.");
        Console.WriteLine("Applicable = requested - prevented - overhealing.");
        Console.WriteLine("Restored = applicable + signed rounding adjustment.");
        Console.WriteLine("Efficiency uses pooled restored HP divided by pooled requested healing power.");
        Console.WriteLine("Efficiency may exceed 100% due to upward rounding.");
        Console.WriteLine("Entrance resting and level-up recovery are excluded.");
        Console.WriteLine("'-' indicates no applicable denominator.");

        static void PrintRow(int level, string source, decimal requested, decimal prevented,
            decimal overhealing, decimal rounding, long restored, int reached)
        {
            decimal Avg(decimal n) => n / reached;

            var waste = prevented + overhealing;
            var applicable = requested - waste;

            Console.WriteLine(
                $"{level,5} {source,-12} {Avg(requested),11:F2} {Avg(prevented),11:F2} {Avg(overhealing),13:F2} {Avg(waste),11:F2} {Avg(applicable),12:F2} {Avg(rounding),11:+0.00;-0.00;0.00} {Avg(restored),11:F2} {Pct(restored, requested, "F1"),13}");
        }

        static void PrintTotal(string source, decimal requested, decimal prevented,
            decimal overhealing, decimal rounding, long restored)
        {
            var waste = prevented + overhealing;
            var applicable = requested - waste;

            Console.WriteLine(
                $"{source,-12} {requested,14:N2} {prevented,14:N2} {overhealing,14:N2} {waste,13:N2} {applicable,14:N2} {rounding,13:+0.00;-0.00;0.00} {restored,14:N0} {Pct(restored, requested, "F1"),13}");
        }
    }

    private static void PrintDoTProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("DAMAGE-OVER-TIME PROGRESSION");
        Console.WriteLine(
            "Floor Direction     Ticks   RawDamage   Prevented   Amplified   Mitigated    Rounding   FinalDamage");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            PrintDamageRow(level, "Outgoing", s.OutgoingDoT, s.Reached);
            PrintDamageRow(level, "Incoming", s.IncomingDoT, s.Reached);
        }

        Console.WriteLine();
        Console.WriteLine("DAMAGE-OVER-TIME EFFECTIVENESS");
        Console.WriteLine(
            "Floor Direction    DamagingTicks   ZeroTicks   ZeroTick%   LethalTicks   PhaseTransitions   Dmg/Tick   Dmg/DamagingTick");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            PrintEffectivenessRow(level, "Outgoing", s.OutgoingDoT);
            PrintEffectivenessRow(level, "Incoming", s.IncomingDoT);
        }

        Console.WriteLine();
        Console.WriteLine("DAMAGE-OVER-TIME HEALTH ACCOUNTING");
        Console.WriteLine(
            "Floor Direction    FinalDamage   AccountedDamage   ActualHPRemoved   Overkill   Overkill%   Accounting%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            PrintHealthRow(level, "Outgoing", s.OutgoingDoT, s.Reached);
            PrintHealthRow(level, "Incoming", s.IncomingDoT, s.Reached);
        }

        Console.WriteLine();
        Console.WriteLine("CUMULATIVE DAMAGE-OVER-TIME");

        var outgoing = new DoTCombatStats();
        var incoming = new DoTCombatStats();

        foreach (var s in rows.Skip(1))
        {
            outgoing.Merge(s.OutgoingDoT);
            incoming.Merge(s.IncomingDoT);
        }

        PrintTotal("Outgoing", outgoing);
        PrintTotal("Incoming", incoming);

        Console.WriteLine();
        Console.WriteLine(
            "Damage progression and health accounting quantities are averages per campaign reaching the floor.");
        Console.WriteLine("Effectiveness tick counts and phase transitions are aggregate counts.");
        Console.WriteLine("Mitigated = raw damage - prevented damage + amplified damage.");
        Console.WriteLine("FinalDamage = mitigated damage + signed rounding adjustment.");
        Console.WriteLine("AccountedDamage = actual HP removed + overkill.");
        Console.WriteLine("Accounting% = ticks with complete health metadata divided by observed ticks.");
        Console.WriteLine("Overkill% uses health-accounted damage as its denominator.");
        Console.WriteLine("Intermediate boss phase transitions are not kills.");
        Console.WriteLine("Cumulative ratios use pooled observations across all floors.");
        Console.WriteLine("'-' indicates no applicable denominator.");

        static void PrintDamageRow(int level, string direction, DoTCombatStats dots, int reached)
        {
            decimal Avg(decimal n) => n / reached;

            Console.WriteLine(
                $"{level,5} {direction,-10} {Avg(dots.Ticks),8:F2} {Avg(dots.RawDamage),11:F2} {Avg(dots.DamagePrevented),11:F2} {Avg(dots.DamageAmplified),11:F2} {Avg(dots.MitigatedDamage),11:F2} {Avg(dots.RoundingAdjustment),11:+0.00;-0.00;0.00} {Avg(dots.FinalDamage),13:F2}");
        }

        static void PrintEffectivenessRow(int level, string direction, DoTCombatStats dots)
        {
            Console.WriteLine(
                $"{level,5} {direction,-10} {dots.DamagingTicks,14} {dots.ZeroDamageTicks,11} {Pct(dots.ZeroDamageTicks, dots.Ticks, "F1"),11} {dots.LethalTicks,13} {dots.BossPhaseTransitions,18} {Ratio(dots.FinalDamage, dots.Ticks),10} {Ratio(dots.FinalDamage, dots.DamagingTicks),17}");
        }

        static void PrintHealthRow(int level, string direction, DoTCombatStats dots, int reached)
        {
            decimal Avg(decimal n) => n / reached;

            Console.WriteLine(
                $"{level,5} {direction,-10} {Avg(dots.FinalDamage),13:F2} {Avg(dots.HealthAccountedDamage),17:F2} {Avg(dots.ActualHealthRemoved),17:F2} {Avg(dots.Overkill),10:F2} {Pct(dots.Overkill, dots.HealthAccountedDamage, "F1"),11} {Pct(dots.HealthAccountedTicks, dots.Ticks, "F1"),13}");
        }

        static void PrintTotal(string direction, DoTCombatStats dots)
        {
            Console.WriteLine();
            Console.WriteLine($"  {direction}:");

            Console.WriteLine(
                $"    Ticks={dots.Ticks:N0}; damaging={dots.DamagingTicks:N0}; zero={dots.ZeroDamageTicks:N0}; lethal={dots.LethalTicks:N0}; phase transitions={dots.BossPhaseTransitions:N0}");

            Console.WriteLine(
                $"    Raw={dots.RawDamage:N2}; prevented={dots.DamagePrevented:N2}; amplified={dots.DamageAmplified:N2}; mitigated={dots.MitigatedDamage:N2}");

            Console.WriteLine(
                $"    Rounding={dots.RoundingAdjustment:+0.00;-0.00;0.00}; final={dots.FinalDamage:N0}; actual HP removed={dots.ActualHealthRemoved:N0}; overkill={dots.Overkill:N0}");

            Console.WriteLine(
                $"    Mean damage per tick={Ratio(dots.FinalDamage, dots.Ticks)}; prevention%={Pct(dots.DamagePrevented, dots.RawDamage)}; amplification%={Pct(dots.DamageAmplified, dots.RawDamage)}");

            Console.WriteLine(
                $"    Health accounting%={Pct(dots.HealthAccountedTicks, dots.Ticks)}; overkill%={Pct(dots.Overkill, dots.HealthAccountedDamage)}");

            Console.WriteLine("    Ticks by element: " + FormatDistribution(dots.TicksByElement));
            Console.WriteLine("    Damage by element: " + FormatDistribution(dots.DamageByElement));
            Console.WriteLine("    Kills by element: " + FormatDistribution(dots.KillsByElement));
        }
    }

    private static void PrintDoTElementProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("DAMAGE-OVER-TIME BY ELEMENT");
        Console.WriteLine("Floor Element       OutTicks   OutDamage   OutKills   InTicks   InDamage   InKills");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            foreach (var element in Enum.GetValues<ElementType>())
            {
                var outTicks = s.OutgoingDoT.TicksByElement.GetValueOrDefault(element);
                var inTicks = s.IncomingDoT.TicksByElement.GetValueOrDefault(element);

                if (outTicks == 0 && inTicks == 0)
                    continue;

                var outDamage = s.OutgoingDoT.DamageByElement.GetValueOrDefault(element);
                var inDamage = s.IncomingDoT.DamageByElement.GetValueOrDefault(element);

                var outKills = s.OutgoingDoT.KillsByElement.GetValueOrDefault(element);
                var inKills = s.IncomingDoT.KillsByElement.GetValueOrDefault(element);

                Console.WriteLine(
                    $"{level,5} {element,-12} {outTicks,10} {outDamage,11:N2} {outKills,10} {inTicks,9} {inDamage,10:N2} {inKills,9}");
            }
        }

        Console.WriteLine("All values are aggregate counts or resolved damage totals.");
    }

    private static void PrintDamageComposition(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("OUTGOING DAMAGE COMPOSITION");
        Console.WriteLine(
            "Floor    Standard   DirectElem    DoTDamage   TotalDamage   Elemental%     DoT%   DoTKills");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            decimal Avg(decimal n) => n / s.Reached;

            var standard = s.DamageDealt - s.ElementalDamageDealt;
            var total = s.TotalDamageDealt;

            Console.WriteLine(
                $"{level,5} {Avg(standard),11:F2} {Avg(s.ElementalDamageDealt),12:F2} {Avg(s.OutgoingDoT.FinalDamage),12:F2} {Avg(total),13:F2} {Pct(s.TotalElementalDamageDealt, total, "F1"),12} {Pct(s.OutgoingDoT.FinalDamage, total, "F1"),8} {s.OutgoingDoT.LethalTicks,10}");
        }

        Console.WriteLine();
        Console.WriteLine("INCOMING ACTUAL HP DAMAGE COMPOSITION");
        Console.WriteLine(
            "Floor   DirectHPDamage   DoTHPDamage   TotalHPDamage   Direct%     DoT%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            decimal Avg(decimal n) => n / s.Reached;

            var direct = s.ActualDirectPlayerHPDamage;
            var dot = s.IncomingDoT.ActualHealthRemoved;
            var total = s.ActualPlayerHPDamage;

            Console.WriteLine(
                $"{level,5} {Avg(direct),16:F2} {Avg(dot),13:F2} {Avg(total),15:F2} {Pct(direct, total, "F1"),9} {Pct(dot, total, "F1"),8}");
        }

        Console.WriteLine();
        Console.WriteLine("Damage quantities are averages per campaign reaching the floor.");
        Console.WriteLine("Outgoing standard and elemental values represent resolved direct attack and skill damage.");
        Console.WriteLine("Outgoing Elemental% includes direct elemental damage and elemental DoT.");
        Console.WriteLine("Outgoing DoT% describes the share of recorded outgoing resolved damage.");
        Console.WriteLine("Resolved outgoing damage may include overkill.");
        Console.WriteLine("Incoming damage represents actual HP removed, excluding overkill.");
        Console.WriteLine("Incoming damage composition excludes health losses outside combat.");
        Console.WriteLine("DoTKills represents aggregate lethal outgoing DoT ticks.");
        Console.WriteLine("'-' indicates no applicable denominator.");
    }

    private static void PrintHealthSupplyAdequacy(CombatEnduranceStats[] rows, CombatPolicy policy)
    {
        Console.WriteLine("\nHEALTH SUPPLY ADEQUACY AT MERCHANT EXIT");

        if (policy == CombatPolicy.BasicOnly)
        {
            Console.WriteLine("Not applicable: BasicOnly does not purchase health supplies.");
            return;
        }

        Console.WriteLine("Floor  Samples Adequate Insufficient Adequate% Emergency Emergency%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            var insufficient = s.HealthSupplyMerchantObservations - s.HealthSupplyReserveSatisfied;

            Console.WriteLine(
                $"{level,5} {s.HealthSupplyMerchantObservations,8} {s.HealthSupplyReserveSatisfied,8} {insufficient,12} {Pct(s.HealthSupplyReserveSatisfied, s.HealthSupplyMerchantObservations, "F1"),9} {s.HealthSupplyEmergencyShortages,9} {Pct(s.HealthSupplyEmergencyShortages, s.HealthSupplyMerchantObservations, "F1"),10}");
        }

        Console.WriteLine("\nHEALTH RESTORATION RESERVE OBSERVATIONS");
        Console.WriteLine(
            "Floor  AvgCharges TargetCharges ChargeShortfall PeakPower TargetPeak PeakShortfall UsefulPower TargetPower PowerShortfall");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            string Avg(long value) => Ratio(value, s.HealthSupplyMerchantObservations);

            Console.WriteLine(
                $"{level,5} {Avg(s.MerchantObservedHealthCharges),11} {Avg(s.MerchantObservedHealthTargetCharges),13} {Avg(s.MerchantObservedHealthChargeShortfall),15} {Avg(s.MerchantObservedHealthPeakPower),9} {Avg(s.MerchantObservedHealthTargetPeakPower),10} {Avg(s.MerchantObservedHealthPeakShortfall),13} {Avg(s.MerchantObservedHealthUsefulPotentialPower),11} {Avg(s.MerchantObservedHealthTargetReservePower),11} {Avg(s.MerchantObservedHealthReserveShortfall),14}");
        }

        Console.WriteLine("Samples count merchant-exit observations, not individual campaigns.");
        Console.WriteLine("Adequate requires all charge, peak power and useful reserve power targets to be met.");
        Console.WriteLine("Emergency indicates fewer than the configured emergency healing charges remain.");
        Console.WriteLine("UsefulPower caps individual healing charges at player maximum health.");
        Console.WriteLine("UsefulPower represents potential healing, not guaranteed actual restoration.");
        Console.WriteLine("Shortfalls are averaged per observation, including zero shortfalls.");
        Console.WriteLine("'-' indicates no applicable observations.");
    }

    private static void PrintEmergencyRepairPurchasing(CombatEnduranceStats[] rows, CombatPolicy policy)
    {
        Console.WriteLine("\nEMERGENCY REPAIR SUPPLY PURCHASING");

        if (policy == CombatPolicy.BasicOnly)
        {
            Console.WriteLine("Not applicable: BasicOnly does not purchase repair supplies.");
            return;
        }

        Console.WriteLine(
            "Floor Visits EntryShortages Entry% Purchases Replacements NetSpend ExitShortages Exit% EntryDeficit ExitDeficit");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            Console.WriteLine(
                $"{level,5} {s.MerchantVisits,6} {s.EmergencyRepairShortageVisits,14} {Pct(s.EmergencyRepairShortageVisits, s.MerchantVisits, "F1"),6} {s.EmergencyRepairPurchases,9} {s.EmergencyRepairReplacements,12} {s.EmergencyRepairNetSpend,8:F2} {s.UnresolvedEmergencyRepairVisits,13} {Pct(s.UnresolvedEmergencyRepairVisits, s.MerchantVisits, "F1"),5} {Ratio(s.EmergencyRepairShortfallAtEntry, s.MerchantVisits),12} {Ratio(s.EmergencyRepairShortfallAtExit, s.MerchantVisits),11}");
        }

        var visits = rows.Sum(s => (long)s.MerchantVisits);
        var entryShortages = rows.Sum(s => (long)s.EmergencyRepairShortageVisits);
        var exitShortages = rows.Sum(s => (long)s.UnresolvedEmergencyRepairVisits);

        var purchases = rows.Sum(s => (long)s.EmergencyRepairPurchases);
        var replacements = rows.Sum(s => (long)s.EmergencyRepairReplacements);
        var totalRepairPurchases = rows.Sum(s => (long)s.RepairPurchases);
        var netSpend = rows.Sum(s => s.EmergencyRepairNetSpend);

        var entryDeficit = rows.Sum(s => s.EmergencyRepairShortfallAtEntry);
        var exitDeficit = rows.Sum(s => s.EmergencyRepairShortfallAtExit);

        Console.WriteLine("\nCUMULATIVE EMERGENCY REPAIR PURCHASING");
        Console.WriteLine($"Merchant visits: {visits:N0}");
        Console.WriteLine($"Entry emergency shortages: {entryShortages:N0} ({Pct(entryShortages, visits, "F1")}%)");
        Console.WriteLine($"Exit emergency shortages: {exitShortages:N0} ({Pct(exitShortages, visits, "F1")}%)");
        Console.WriteLine($"Emergency repair purchases: {purchases:N0}");
        Console.WriteLine($"Emergency repair replacements: {replacements:N0}");
        Console.WriteLine($"Emergency share of repair purchases: {Pct(purchases, totalRepairPurchases, "F1")}%");
        Console.WriteLine($"Emergency repair net expenditure: {netSpend:F2}");
        Console.WriteLine($"Average entry emergency deficit: {Ratio(entryDeficit, visits)}");
        Console.WriteLine($"Average exit emergency deficit: {Ratio(exitDeficit, visits)}");
        Console.WriteLine(
            $"Average net cost per emergency purchase: {(purchases > 0 ? (netSpend / purchases).ToString("F2", CultureInfo.InvariantCulture) : "-")}");

        Console.WriteLine(
            "EntryShortages and ExitShortages count merchant visits with insufficient emergency repair coverage.");
        Console.WriteLine(
            "Purchases count successful transactions using emergency repair eligibility, including later purchasing passes.");
        Console.WriteLine("Replacements are included in Purchases.");
        Console.WriteLine("NetSpend includes direct emergency purchases and net emergency replacement expenditure.");
        Console.WriteLine(
            "EntryDeficit and ExitDeficit are average uncovered emergency durability deficits per merchant visit.");
        Console.WriteLine(
            "Emergency coverage estimates the repair charges needed to restore critical equipment above the repair threshold.");
        Console.WriteLine("Broken equipment is excluded from emergency coverage.");
        Console.WriteLine("Equipment purchases and switches may also affect emergency coverage.");
        Console.WriteLine("Emergency expenditure is already included in existing supply expenditure and sale revenue.");
    }

    private static void PrintCombatDeathAttribution(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("COMBAT DEATH ATTRIBUTION");
        Console.WriteLine(
            "Floor   CombatDeaths   Attributed   Unattributed   Coverage%   Direct   DoT   PosthumousDoT   DoTShare%");

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            if (s.Reached == 0) continue;

            var combatDeaths = (long)s.Deaths - s.OutOfCombatDeaths;

            Console.WriteLine(
                $"{level,5} {combatDeaths,14} {s.AttributedPlayerDeaths,12} {s.UnattributedPlayerDeaths,14} {Pct(s.AttributedPlayerDeaths, combatDeaths, "F1"),11} {s.DirectPlayerDeaths,8} {s.DoTPlayerDeaths,5} {s.PosthumousDoTPlayerDeaths,15} {Pct(s.DoTPlayerDeaths, s.AttributedPlayerDeaths, "F1"),10}");
        }

        Console.WriteLine();
        Console.WriteLine("CUMULATIVE COMBAT DEATH ATTRIBUTION");

        var deaths = rows.Sum(s => (long)s.Deaths);
        var outOfCombatDeaths = rows.Sum(s => (long)s.OutOfCombatDeaths);
        var attributed = rows.Sum(s => s.AttributedPlayerDeaths);
        var unattributed = rows.Sum(s => s.UnattributedPlayerDeaths);

        var direct = rows.Sum(s => s.DirectPlayerDeaths);
        var dot = rows.Sum(s => s.DoTPlayerDeaths);
        var posthumous = rows.Sum(s => s.PosthumousDoTPlayerDeaths);

        var combatDeathCount = deaths - outOfCombatDeaths;

        Console.WriteLine($"Total campaign deaths={deaths:N0}");
        Console.WriteLine($"Out-of-combat deaths={outOfCombatDeaths:N0}");
        Console.WriteLine($"Combat deaths={combatDeathCount:N0}");
        Console.WriteLine($"Attributed combat deaths={attributed:N0}; unattributed={unattributed:N0}");
        Console.WriteLine($"Attribution coverage%={Pct(attributed, combatDeathCount, "F1")}");
        Console.WriteLine($"Attributed direct deaths={direct:N0}; attributed DoT deaths={dot:N0}");
        Console.WriteLine($"Posthumous DoT deaths={posthumous:N0}");
        Console.WriteLine($"DoT share of attributed deaths%={Pct(dot, attributed, "F1")}");
        Console.WriteLine($"Posthumous share of attributed DoT deaths%={Pct(posthumous, dot, "F1")}");

        Console.WriteLine();
        Console.WriteLine("UNATTRIBUTED INCOMING DAMAGE OVER TIME");

        Console.WriteLine($"Ticks={rows.Sum(s => s.UnattributedDoTTicks):N0}");
        Console.WriteLine($"Resolved damage={rows.Sum(s => s.UnattributedDoTDamage):N0}");
        Console.WriteLine($"Actual HP removed={rows.Sum(s => s.UnattributedDoTHPDamage):N0}");

        Console.WriteLine();
        Console.WriteLine("Direct and DoT death classifications describe attributed combat deaths.");
        Console.WriteLine("Posthumous DoT deaths are a subset of attributed DoT deaths.");
        Console.WriteLine(
            "Posthumous means the original effect caster was defeated before its effect caused the player death.");
        Console.WriteLine("Unattributed deaths and unattributed DoT damage are tracked separately.");
        Console.WriteLine("Out-of-combat deaths are excluded from combat attribution coverage.");
    }

    private static void PrintMonsterStrategyProgression(CombatEnduranceStats[] rows)
    {
        Console.WriteLine();
        Console.WriteLine("MONSTER STRATEGY EXPOSURE AND OUTCOMES");
        Console.WriteLine(
            "Floor Behavior          Threat     Encounters Monsters Defeated Survived Defeat% FatalEncounters PlayerDeaths Deaths/100Monsters");

        var cumulative = new Dictionary<MonsterStrategyKey, MonsterStrategyStats>();

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];

            foreach (var (key, stats) in s.StrategyStats.OrderBy(x => x.Key.Threat).ThenBy(x => x.Key.Behavior))
            {
                Get(cumulative, key).Merge(stats);

                Console.WriteLine(
                    $"{level,5} {key.Behavior,-17} {key.Threat,-10} {stats.EncountersPresent,10} {stats.MonstersEncountered,8} {stats.MonstersDefeated,8} {stats.MonstersSurvived,8} {Pct(stats.MonstersDefeated, stats.MonstersEncountered, "F1"),7} {stats.FatalEncountersPresent,15} {stats.PlayerDeathsCaused,12} {Pct(stats.PlayerDeathsCaused, stats.MonstersEncountered),18}");
            }
        }

        Console.WriteLine();
        Console.WriteLine("MONSTER STRATEGY ATTACK EFFECTIVENESS");
        Console.WriteLine(
            "Floor Behavior          Threat     Turns Actions Attempts Landed Dodged Hit% Basic DamageSkill Ultimate Signature");

        for (var level = 1; level < rows.Length; level++)
        {
            foreach (var (key, stats) in rows[level].StrategyStats.OrderBy(x => x.Key.Threat)
                         .ThenBy(x => x.Key.Behavior))
            {
                Console.WriteLine(
                    $"{level,5} {key.Behavior,-17} {key.Threat,-10} {stats.TurnsStarted,5} {stats.ActionsExecuted,7} {stats.AttackAttempts,8} {stats.AttacksLanded,6} {stats.AttacksDodged,6} {Pct(stats.AttacksLanded, stats.AttackAttempts, "F1"),5} {stats.BasicAttacks,5} {stats.DamageSkillsUsed,11} {stats.UltimateSkillsUsed,8} {stats.BossSkillsUsed,9}");
            }
        }

        Console.WriteLine();
        Console.WriteLine("MONSTER STRATEGY DAMAGE AND LETHALITY");
        Console.WriteLine(
            "Floor Behavior          Threat       Standard    Elemental      DoT    ActualHP    DoTHP   Dmg/Monster   DirectKills DoTKills PosthumousKills");

        for (var level = 1; level < rows.Length; level++)
        {
            foreach (var (key, stats) in rows[level].StrategyStats.OrderBy(x => x.Key.Threat)
                         .ThenBy(x => x.Key.Behavior))
            {
                Console.WriteLine(
                    $"{level,5} {key.Behavior,-17} {key.Threat,-10} {stats.StandardDamageDealt,12} {stats.ElementalDamageDealt,12} {stats.DoTDamageDealt,9} {stats.ActualPlayerHPDamage,11} {stats.ActualDoTHPDamage,8} {Ratio(stats.ResolvedDamageDealt, stats.MonstersEncountered),13} {stats.DirectPlayerKills,12} {stats.DoTPlayerKills,8} {stats.PosthumousDoTPlayerKills,15}");
            }
        }

        Console.WriteLine();
        Console.WriteLine("MONSTER STRATEGY SUPPORT ACTIVITY");
        Console.WriteLine(
            "Floor Behavior          Threat     Support Heal Buff Debuff HealTargets BuffTargets DebuffTargets SelfTargets AllyTargets EnemyTargets");

        for (var level = 1; level < rows.Length; level++)
        {
            foreach (var (key, stats) in rows[level].StrategyStats.OrderBy(x => x.Key.Threat)
                         .ThenBy(x => x.Key.Behavior))
            {
                Console.WriteLine(
                    $"{level,5} {key.Behavior,-17} {key.Threat,-10} {stats.SupportSkillsUsed,7} {stats.HealingSkillsUsed,4} {stats.BuffSkillsUsed,4} {stats.DebuffSkillsUsed,6} {stats.HealingTargets,11} {stats.BuffTargets,11} {stats.DebuffTargets,13} {stats.SelfSupportTargets,11} {stats.AllySupportTargets,11} {stats.EnemySupportTargets,12}");
            }
        }

        Console.WriteLine();
        Console.WriteLine("MONSTER STRATEGY SUPPORT EFFECTIVENESS");

        for (var level = 1; level < rows.Length; level++)
        {
            foreach (var (key, stats) in rows[level].StrategyStats.OrderBy(x => x.Key.Threat)
                         .ThenBy(x => x.Key.Behavior))
            {
                if (stats.SupportSkillsUsed == 0) continue;

                Console.WriteLine();
                Console.WriteLine($"  L{level:D2} | {key.Behavior} | {key.Threat}");

                PrintSupport(stats, "    ");
            }
        }

        Console.WriteLine();
        Console.WriteLine("CUMULATIVE MONSTER STRATEGY EFFECTIVENESS");

        if (cumulative.Count == 0)
        {
            Console.WriteLine("No monster strategy observations.");
            return;
        }

        foreach (var (key, stats) in cumulative.OrderBy(x => x.Key.Threat).ThenBy(x => x.Key.Behavior))
        {
            Console.WriteLine();
            Console.WriteLine($"  {key.Behavior} / {key.Threat}");

            Console.WriteLine(
                $"    Encounters={stats.EncountersPresent:N0}; monsters={stats.MonstersEncountered:N0}; defeated={stats.MonstersDefeated:N0}; survived={stats.MonstersSurvived:N0}");

            Console.WriteLine(
                $"    Defeat%={Pct(stats.MonstersDefeated, stats.MonstersEncountered)}; fatal encounter%={Pct(stats.FatalEncountersPresent, stats.EncountersPresent)}");

            Console.WriteLine(
                $"    Player deaths={stats.PlayerDeathsCaused:N0}; direct={stats.DirectPlayerKills:N0}; DoT={stats.DoTPlayerKills:N0}; posthumous DoT={stats.PosthumousDoTPlayerKills:N0}");

            Console.WriteLine(
                $"    Player deaths per 100 exposed monsters={Pct(stats.PlayerDeathsCaused, stats.MonstersEncountered)}");

            Console.WriteLine(
                $"    Turns started={stats.TurnsStarted:N0}; actions executed={stats.ActionsExecuted:N0}; defeated before first action={stats.MonstersDefeatedBeforeFirstAction:N0}");

            Console.WriteLine(
                $"    Attack attempts={stats.AttackAttempts:N0}; landed={stats.AttacksLanded:N0}; dodged={stats.AttacksDodged:N0}; hit%={Pct(stats.AttacksLanded, stats.AttackAttempts)}");

            Console.WriteLine(
                $"    Basic/damage skill/ultimate/signature={stats.BasicAttacks}/{stats.DamageSkillsUsed}/{stats.UltimateSkillsUsed}/{stats.BossSkillsUsed}");

            Console.WriteLine(
                $"    Resolved standard={stats.StandardDamageDealt:N0}; elemental={stats.ElementalDamageDealt:N0}; DoT={stats.DoTDamageDealt:N0}");

            Console.WriteLine(
                $"    Total resolved damage={stats.ResolvedDamageDealt:N0}; actual player HP removed={stats.ActualPlayerHPDamage:N0}");

            Console.WriteLine(
                $"    Resolved damage per monster={Ratio(stats.ResolvedDamageDealt, stats.MonstersEncountered)}");

            Console.WriteLine(
                $"    Actual HP removed per monster={Ratio(stats.ActualPlayerHPDamage, stats.MonstersEncountered)}");

            Console.WriteLine(
                $"    Actual DoT HP removed={stats.ActualDoTHPDamage:N0}; DoT share of actual HP damage%={Pct(stats.ActualDoTHPDamage, stats.ActualPlayerHPDamage)}");

            Console.WriteLine(
                $"    DoT ticks={stats.DoTTicks:N0}; damaging ticks={stats.DamagingDoTTicks:N0}; posthumous ticks={stats.PosthumousDoTTicks:N0}");

            Console.WriteLine(
                $"    Raw DoT={stats.RawDoTDamage:N2}; prevented={stats.DoTDamagePrevented:N2}; amplified={stats.DoTDamageAmplified:N2}; rounding={stats.DoTRoundingAdjustment:+0.00;-0.00;0.00}");

            Console.WriteLine($"    Posthumous DoT damage={stats.PosthumousDoTDamage:N0}");

            if (stats.SupportSkillsUsed > 0)
                PrintSupport(stats, "    ");
        }

        Console.WriteLine();
        Console.WriteLine("Strategy observations are grouped by behavior and threat.");
        Console.WriteLine("Exposure counts represent monsters actually encountered, not all generated monsters.");
        Console.WriteLine("Multiple strategies can be present in the same encounter.");
        Console.WriteLine(
            "FatalEncounters counts encounters involving a strategy in which the player died, regardless of lethal attribution.");
        Console.WriteLine("PlayerDeaths counts deaths attributed to that strategy.");
        Console.WriteLine("Attack attempts and support activations are recorded independently.");
        Console.WriteLine("Resolved damage may include overkill; actual HP removed does not.");
        Console.WriteLine("Cumulative ratios use pooled totals, not averages of floor percentages.");
        Console.WriteLine(
            "Strategy statistics are descriptive and do not independently control for monster level or encounter composition.");

        static void PrintSupport(MonsterStrategyStats stats, string indent)
        {
            Console.WriteLine(
                $"{indent}Support activations={stats.SupportSkillsUsed:N0}; heal/buff/debuff={stats.HealingSkillsUsed}/{stats.BuffSkillsUsed}/{stats.DebuffSkillsUsed}");

            Console.WriteLine(
                $"{indent}Healing/buff/debuff targets={stats.HealingTargets}/{stats.BuffTargets}/{stats.DebuffTargets}");

            Console.WriteLine(
                $"{indent}Self/ally/enemy targets={stats.SelfSupportTargets}/{stats.AllySupportTargets}/{stats.EnemySupportTargets}");

            Console.WriteLine(
                $"{indent}Healing requested={stats.HealingRequested:N2}; prevented={stats.HealingPrevented:N2}; overhealing={stats.HealingOverhealing:N2}");

            Console.WriteLine(
                $"{indent}Healing rounding={stats.HealingRoundingAdjustment:+0.00;-0.00;0.00}; restored={stats.HealingRestored:N0}; efficiency%={Pct(stats.HealingRestored, stats.HealingRequested)}");

            Console.WriteLine(
                $"{indent}Self healing={stats.SelfHealingRestored:N0}; ally healing={stats.AllyHealingRestored:N0}");

            Console.WriteLine(
                $"{indent}Buff requested/applicable/applied={stats.BuffPowerRequested:N2}/{stats.BuffPowerApplicable:N2}/{stats.BuffPowerApplied:N2}");

            Console.WriteLine(
                $"{indent}Debuff requested/applicable/applied={stats.DebuffPowerRequested:N2}/{stats.DebuffPowerApplicable:N2}/{stats.DebuffPowerApplied:N2}");

            Console.WriteLine(
                $"{indent}Buff applicability%={Pct(stats.BuffPowerApplicable, stats.BuffPowerRequested)}; application efficiency%={Pct(stats.BuffPowerApplied, stats.BuffPowerApplicable)}");

            Console.WriteLine(
                $"{indent}Debuff applicability%={Pct(stats.DebuffPowerApplicable, stats.DebuffPowerRequested)}; application efficiency%={Pct(stats.DebuffPowerApplied, stats.DebuffPowerApplicable)}");

            Console.WriteLine(
                $"{indent}Average modifier duration={Ratio(stats.SupportModifierDurationTotal, (decimal)stats.BuffTargets + stats.DebuffTargets)}");

            Console.WriteLine($"{indent}Buff targets by stat: {FormatDistribution(stats.BuffTargetsByStat)}");

            Console.WriteLine($"{indent}Debuff targets by stat: {FormatDistribution(stats.DebuffTargetsByStat)}");

            Console.WriteLine($"{indent}Applied buff power by stat: {FormatDistribution(stats.BuffPowerByStat)}");

            Console.WriteLine($"{indent}Applied debuff power by stat: {FormatDistribution(stats.DebuffPowerByStat)}");
        }
    }
}