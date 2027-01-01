using ConsoleGame.Diagnostics.Combat;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Models;
using ConsoleGameEntities.Exceptions.Items;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticEquipmentHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticConsumableHelper;
using static ConsoleGame.Diagnostics.Progression.DiagnosticHealthSupplyHelper;
using PurchaseRestriction = ConsoleGame.Diagnostics.Progression.DiagnosticRepairSupplyHelper.PurchaseRestriction;
using static ConsoleGame.Diagnostics.Progression.DiagnosticMerchantHelper;
using static ConsoleGame.Diagnostics.Reporting.CombatEnduranceReporter;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Progression;

public static class DiagnosticAdaptiveMerchantHelper
{
    private sealed record Upgrade(Item Item, bool Enchant, decimal Gain, decimal Price, int Slot);

    private static int Slot(Item item) => item is Armor armor ? 1 + (int)armor.ArmorType : 0;

    private static decimal Score(Item item) =>
        item switch { Weapon w => GetWeaponScore(w), Armor a => GetArmorScore(a), _ => 0 };

    private static bool Usable(Player p, Item item) => item switch
    {
        Weapon w => Compatible(p, w),
        Armor a => a.Durability > 0 && a.RequiredLevel <= p.Level,
        _ => false
    };

    // Compatibility wrapper for existing callers; production distributions are centralized.
    public static decimal ExpectedEnchantmentGain(Item item) => item is Weapon or Armor ? DiagnosticEnchantmentHelper.GetForecast(item).ExpectedTotalGain : 0M;

    public static void Shop(Player p, Floor floor, CombatPolicy policy, CombatEnduranceStats s,
        AdaptiveProgressionOptions options, HashSet<Weapon> enchantedWeapons, bool traceCombat, int? estimatedBasicAttacksRequired = null, EncounterPreparationContext? preparationContext = null, EquipmentInvestmentContext? investmentContext = null, Action<EquipmentInvestmentDecisionSnapshot>? onInvestmentDecision = null)
    {
        using var profileMerchantVisit = DiagnosticProfiler.Measure(ProfileArea.MerchantVisit, allocations: true);
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(floor);
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (!Enum.IsDefined(policy)) throw new ArgumentOutOfRangeException(nameof(policy));
        if (estimatedBasicAttacksRequired is < 0) throw new ArgumentOutOfRangeException(nameof(estimatedBasicAttacksRequired));

        var healthPlanning = preparationContext?.Health;
        estimatedBasicAttacksRequired ??= preparationContext?.EstimatedBasicAttacksRequired;
        var focused = options.IsEquipmentFocused;
        var context = focused ? investmentContext ?? EquipmentInvestmentContext.CreateDefault(p, preparationContext?.ExpectedFloor, preparationContext?.PreparingForBoss ?? false) : null;
        s.MerchantVisits++;
        if (focused) s.EquipmentFocusedVisits++;
        var backupThreshold = GetBackupThreshold(policy, options);
        var initialReadiness = GetEquipmentReadiness(p, policy, options, estimatedBasicAttacksRequired);
        s.RecordMerchantEntryReadiness(initialReadiness);
        TraceReadiness("ENTRY", initialReadiness, p, traceCombat);
        var targetDurability = initialReadiness.TargetBasicAttackCapacity;
        var visitScores = context == null ? null : new DiagnosticEquipmentScoreContext(p, context);
        DiagnosticMerchantInvestmentContext? investments = null;
        if (context != null)
        {
            using var profile = DiagnosticProfiler.Measure(ProfileArea.MerchantInvestmentContextCreate, allocations: true);
            investments = new DiagnosticMerchantInvestmentContext(p, context, policy, options, targetDurability);
        }
        void EquipForVisit(bool recordUpgrades = false)
        {
            if (context == null) EquipBest(p, s, policy, options.RepairThreshold, recordUpgrades);
            else EquipBest(p, s, policy, options.RepairThreshold, context, visitScores!, recordUpgrades);
        }
        decimal VisitScore(Item item) => context == null ? Score(item) : item switch
        {
            Weapon w => visitScores!.GetWeaponScore(w),
            Armor a => visitScores!.GetArmorScore(a),
            _ => 0M
        };

        // Observe exit readiness even if equipping cursed loot terminates the visit. Do not
        // invent normal merchant supply observations for an interrupted transaction sequence.
        try
        {
            EquipForVisit();
            if (traceCombat && context != null) Console.WriteLine($"EQUIPMENT FOCUSED CONTEXT: {context.Source}, samples {context.Samples.Count}, carried wear target {targetDurability}");

            var keep = new HashSet<Item>(ReferenceEqualityComparer.Instance);
            if (context == null)
            {
                // ReserveFirst: preserve the original runed and temporarily displaced spare policy.
                keep.UnionWith(p.Inventory.Items
                    .Where(i => i is IEquippable { EquippedRune: not null } e && !e.IsEquipped() && Usable(p, i))
                    .Where(i => !p.Equipment.OfType<Item>().Any(e => Slot(e) == Slot(i) && Score(i) < Score(e) * 0.75M))
                    .GroupBy(Slot).Select(g => g.OrderByDescending(Score).ThenByDescending(i => i.Durability).First()));
                s.RetainedRunedSpareObservations += keep.Count;
                foreach (var item in p.Inventory.Items.Where(i => i is IEquippable e && !e.IsEquipped() && Usable(p, i))
                             .GroupBy(Slot).Select(g => g.OrderByDescending(Score).ThenByDescending(i => i.Durability).First()))
                {
                    var current = p.Equipment.OfType<Item>().FirstOrDefault(e => Slot(e) == Slot(item) && Usable(p, e));
                    if (current != null && Score(item) > Score(current)) keep.Add(item);
                }
                var retained = GetBackupWeapon(p, backupThreshold);
                var retentionReadiness = GetEquipmentReadiness(p, policy, options, estimatedBasicAttacksRequired);
                if (retained != null && (options.RetainUsableBackup || retentionReadiness.PrimaryDurability < retentionReadiness.TargetBasicAttackCapacity))
                {
                    keep.Add(retained);
                    s.BackupWeaponRetentionVisits++;
                    if (traceCombat) Console.WriteLine($"ADAPTIVE KEEP BACKUP: {retained.Name}, durability {retained.Durability}, score {GetWeaponScore(retained)}");
                }
            }
            else
            {
                // Retain at most one strongest useful displaced item per slot, plus the best
                // durability spare when its coverage is actually needed. Selling spare equipment
                // is real production liquidation, never a speculative credit against a purchase.
                visitScores!.Refresh();
                keep.UnionWith(p.Inventory.Items.Where(i => i is IEquippable e && !e.IsEquipped() &&
                        ShouldRetainSpare(p, i, context, policy, options, targetDurability, visitScores))
                    .GroupBy(Slot).Select(g => g.OrderByDescending(VisitScore).ThenByDescending(i => i.Durability).First()));
                var backup = GetBackupWeapon(p, backupThreshold);
                if (backup != null && ShouldRetainSpare(p, backup, context, policy, options, targetDurability, visitScores)) keep.Add(backup);
                if (keep.Any(i => i is Weapon)) s.BackupWeaponRetentionVisits++;
                s.RetainedRunedSpareObservations += keep.Count(i => i is IEquippable { EquippedRune: not null });
            }

            foreach (var item in p.Inventory.Items.Where(i => i is Valuable || i is IEquippable e && !e.IsEquipped()).ToList())
            {
                if (keep.Contains(item))
                {
                    if (traceCombat) Console.WriteLine($"ADAPTIVE KEEP EQUIPMENT: {item.Name}, durability {item.Durability}, score {Score(item):F2}");
                    continue;
                }

                if (focused)
                {
                    DiagnosticEquipmentTransactionHelper.SellUnequipped(p, item, s, traceCombat, spareWeapon: item is Weapon w && Compatible(p, w));
                    continue;
                }
                var before = p.AvailableGold();
                var runed = item is IEquippable { EquippedRune: not null };
                p.Sell(item);
                var revenue = p.AvailableGold() - before;
                s.Income += revenue;
                s.SaleRevenue += revenue;
                if (runed) s.RunesSold++;
                if (traceCombat) Console.WriteLine($"ADAPTIVE SELL: {item.Name}, durability {item.Durability}, usable {Usable(p, item)}, revenue {revenue:F2}, reason {(item is Valuable ? "valuable" : "unprotected spare")}");
            }

            var stock = floor.Merchant.GetMerchantItems().ToList();
            var knownOffers = stock.ToHashSet(ReferenceEqualityComparer.Instance);
            var purchasedSlots = new HashSet<int>();
            var equipped = p.Equipment.OfType<Item>().Where(i => Usable(p, i)).ToList();
            RecordStockOpportunities(p, stock, s);
            if (focused)
            {
                var compatible = stock.OfType<Weapon>().Where(w => Compatible(p, w)).ToList();
                if (compatible.Count == 0) s.EquipmentInvestmentNoCompatibleWeaponVisits++;
                else
                {
                    if (!compatible.Any(w => w.RequiredLevel >= p.Level)) s.EquipmentInvestmentNoCurrentLevelWeaponVisits++;
                    var affordable = compatible.Where(w => w.GetBuyPrice() >= 0M && w.GetBuyPrice() <= p.AvailableGold()).ToList();
                    if (affordable.Count == 0) s.EquipmentInvestmentNoAffordableWeaponVisits++;
                    else if (!affordable.Any(w => w.Weight <= p.Inventory.Capacity - p.Inventory.GetCarryingWeight())) s.EquipmentInvestmentNoFittingWeaponVisits++;
                    investments!.Refresh();
                    var meaningful = compatible.Where(w => investments.EvaluatePurchase(w) != null).ToList();
                    if (meaningful.Count == 0) s.EquipmentInvestmentNoImprovingWeaponVisits++;
                    else if (!meaningful.Any(w => w.GetBuyPrice() <= p.AvailableGold() && w.Weight <= p.Inventory.Capacity - p.Inventory.GetCarryingWeight()))
                        s.EquipmentInvestmentNoExecutableImprovingWeaponVisits++;
                }
            }

            // Observe entry emergency deficits before any purchases. Preserve the existing metric's scope:
            // uncovered critical equipped durability, not the absence of an equipped weapon.
            if (policy != CombatPolicy.BasicOnly)
            {
                var emergencyShortfall = DiagnosticRepairSupplyHelper.GetEmergencyRepairShortfall(p, options.RepairThreshold);
                s.EmergencyRepairShortfallAtEntry += emergencyShortfall;
                if (emergencyShortfall > 0) s.EmergencyRepairShortageVisits++;
            }

            bool Fits(Item i) => i.Weight <= p.Inventory.Capacity - p.Inventory.GetCarryingWeight();
            bool Affordable(Item i) => i.GetBuyPrice() >= 0M && i.GetBuyPrice() <= p.AvailableGold();
            decimal preferredSupplyGoldFloor = 0M;
            decimal OrdinarySupplyBudget() => Math.Max(0M, p.AvailableGold() - (focused ? preferredSupplyGoldFloor : GetWeaponGoldReserve(p, options)));

            void TraceOffer(Item item, string phase, string reason)
            {
                if (traceCombat) Console.WriteLine($"ADAPTIVE OFFER {phase}: {item.Name}, price {item.GetBuyPrice():F2}, gold {p.AvailableGold():F2}, free capacity {p.Inventory.Capacity - p.Inventory.GetCarryingWeight()}, reason {reason}");
            }

            // Restore a missing primary before spending on supplies or upgrades. Prefer an affordable
            // healthy weapon, then a cheaper usable stopgap if no healthy weapon fits the budget.
            // This is a readiness purchase, not a backup purchase or a discretionary weapon upgrade.
            if (GetEquippedWeapon(p) == null)
            {
                var candidates = stock.OfType<Weapon>().Where(w => Compatible(p, w)).ToList();
                foreach (var candidate in candidates.Where(w => !Affordable(w) || !Fits(w)))
                    TraceOffer(candidate, "MISSING WEAPON", !Affordable(candidate) ? "budget" : "capacity");

                foreach (var candidate in candidates.Where(w => Affordable(w) && Fits(w))
                             .OrderByDescending(w => w.Durability > backupThreshold).ThenBy(w => w.GetBuyPrice())
                             .ThenByDescending(w => w.Durability).ThenByDescending(GetWeaponScore).ThenBy(w => w.Id))
                {
                    if (!Buy(p, floor, candidate, s, stock)) { TraceOffer(candidate, "MISSING WEAPON", "transaction rejected"); continue; }
                    purchasedSlots.Add(0);
                    RecordPurchaseGain(candidate, null, s);
                    EquipForVisit();
                    TraceOffer(candidate, "MISSING WEAPON", "purchased");
                    break;
                }

                if (GetEquippedWeapon(p) == null && traceCombat) Console.WriteLine("ADAPTIVE READINESS GAP: no usable primary weapon after affordable compatible offers were considered.");
            }

            // Failed transactions are never re-added from live stock. Both policies reconsider
            // supply restocks; only EquipmentFocused reconsiders equipment in its bounded loop.
            bool RefreshSupplyOffers()
            {
                var added = false;
                foreach (var item in floor.Merchant.GetMerchantItems().OfType<Consumable>())
                {
                    if (!knownOffers.Add(item)) continue;
                    stock.Add(item);
                    TraceOffer(item, "RESTOCK", "new supply offer");
                    added = true;
                }
                return added;
            }

            bool HealthBeforeInvestment(HealthPreparationSnapshot health)
            {
                if (!focused) return health.HasEmergencyShortage;
                if (health.HasActionableBurstShortage) return true;
                if (!health.Reserve.HasEmergencyShortage) return false;
                investments!.Refresh();
                var projection = investments.GetBaseline();
                return p.CurrentHealth < p.MaxHealth * 0.5M || projection.WorstSampleHealthLoss >= p.CurrentHealth * options.EquipmentEmergencyHealthLossRatio;
            }

            void PurchaseSupplies(bool emergencyOnly, bool minimumOnly = false)
            {
                using var profileSupplyPlanning = DiagnosticProfiler.Measure(ProfileArea.SupplyPlanning, allocations: true);
                if (policy == CombatPolicy.BasicOnly) return;
                RefreshSupplyOffers();
                for (var pass = 0; pass < options.MaxSupplyPurchasePasses; pass++)
                {
                    using var supplyPassProfile = DiagnosticProfiler.Measure(ProfileArea.SupplyPass, allocations: true);
                    var purchased = false;
                    foreach (var item in stock.OfType<Consumable>().Where(c => c.ConsumableType is ConsumableType.Health or ConsumableType.Durability)
                                 .OrderBy(c => c.ConsumableType == ConsumableType.Health ? 0 : 1).ThenByDescending(c => c.Power).ThenBy(c => c.GetBuyPrice()).ToList())
                    {
                        var success = false;
                        if (item.ConsumableType == ConsumableType.Health)
                        {
                            var health = GetHealthPreparationSnapshot(p, healthPlanning);
                            var budget = emergencyOnly || minimumOnly || health.HasEmergencyShortage ? p.AvailableGold() : OrdinarySupplyBudget();
                            if (emergencyOnly ? HealthBeforeInvestment(health) : health.HasPurchasableDeficiency)
                            {
                                if (minimumOnly && !health.HasEmergencyShortage && health.Reserve.Charges >= options.MinimumHealthChargesBeforeEquipment)
                                {
                                    if (ShouldBuyHealthConsumable(p, item, budget, healthPlanning)) s.HealthQualityOffersDeferred++;
                                }
                                else success = TryPurchaseHealthSupply(p, floor, item, s, stock, budget, traceCombat, healthPlanning, emergencyOnly: health.HasEmergencyShortage,
                                    minimumChargesOnly: minimumOnly ? options.MinimumHealthChargesBeforeEquipment : null);
                            }
                        }
                        else
                        {
                            var repair = DiagnosticRepairSupplyHelper.GetRepairSupplySnapshot(p, options.RepairThreshold);
                            if (emergencyOnly ? repair.HasEmergencyRepairShortage : !repair.HasAdequateReserve || repair.HasEmergencyRepairShortage)
                                success = TryPurchaseRepairSupply(p, floor, item, s, stock,
                                    emergencyOnly || minimumOnly || repair.HasEmergencyRepairShortage ? p.AvailableGold() : OrdinarySupplyBudget(),
                                    options, traceCombat, healthPlanning, emergencyOnly: repair.HasEmergencyRepairShortage, minimumOnly: minimumOnly);
                        }
                        purchased |= success;
                        if (!success && stock.Contains(item)) TraceOffer(item, emergencyOnly ? "EMERGENCY SUPPLY" : "RESERVE SUPPLY", "not eligible under current reserve/budget/capacity policy");
                    }
                    var added = RefreshSupplyOffers();
                    if (!purchased && !added) break;
                    if (emergencyOnly && !HealthBeforeInvestment(GetHealthPreparationSnapshot(p, healthPlanning)) && !DiagnosticRepairSupplyHelper.NeedsEmergencyRepairSupply(p, options.RepairThreshold)) break;
                }
            }

            if (focused && policy != CombatPolicy.BasicOnly)
            {
                var health = GetHealthPreparationSnapshot(p, healthPlanning);
                if (health.HasEmergencyShortage && !HealthBeforeInvestment(health)) s.EquipmentInvestmentEmergencyHealthDeferrals++;
            }
            PurchaseSupplies(emergencyOnly: true);
            EquipForVisit();

            // A separate experimental strategy shares the same real merchant, production
            // transactions and supply caps, but competes permanent investments before ordinary
            // reserves and discretionary backup purchases. Reuse quotes only while their combat
            // and equipment inputs remain unchanged; all execution eligibility remains live.
            if (focused)
            {
                var attempts = new Dictionary<Item, int>(ReferenceEqualityComparer.Instance);
                var purchasesBySlot = new Dictionary<int, int>();
                foreach (var slot in purchasedSlots) purchasesBySlot[slot] = 1;
                var purchasesMade = purchasedSlots.Count;
                var paidAttempts = 0;
                var lowDurabilityDeferred = new HashSet<Item>(ReferenceEqualityComparer.Instance);
                void RefreshEquipmentOffers()
                {
                    foreach (var item in floor.Merchant.GetMerchantItems().Where(i => i is Weapon or Armor))
                    {
                        if (!knownOffers.Add(item)) continue;
                        stock.Add(item);
                        s.EquipmentInvestmentRestockOffers++;
                        TraceOffer(item, "EQUIPMENT RESTOCK", "new offer; evaluate effectiveness before spending");
                    }
                }
                void RecordInvestment(EquipmentInvestmentCandidate choice)
                {
                    s.EquipmentInvestmentExpectedUtility += choice.ExpectedUtilityGain;
                    s.EquipmentInvestmentRiskAdjustedUtility += choice.RiskAdjustedUtilityGain;
                    s.EquipmentInvestmentExpectedAttackGain += choice.ExpectedAttackGain;
                    s.EquipmentInvestmentExpectedDefenseGain += choice.ExpectedDefenseGain;
                    s.EquipmentInvestmentExpectedResistanceGain += choice.ExpectedResistanceGain;
                    s.EquipmentInvestmentExpectedEffectiveDefenseGain += choice.ExpectedEffectiveDefenseGain;
                    s.EquipmentInvestmentExpectedEffectiveResistanceGain += choice.ExpectedEffectiveResistanceGain;
                    s.EquipmentInvestmentPrimaryDurabilityDelta += choice.PrimaryDurabilityDelta;
                }
                RefreshEquipmentOffers();
                while (p.CurrentHealth > 0)
                {
                    using var investmentPassProfile = DiagnosticProfiler.Measure(ProfileArea.InvestmentPass, allocations: true);
                    investments!.Refresh();
                    var choices = new List<EquipmentInvestmentCandidate>();
                    if (purchasesMade < options.MaxEquipmentPurchasesPerVisit)
                    {
                        foreach (var item in stock.Where(i => Usable(p, i) && Affordable(i) && Fits(i) &&
                                     purchasesBySlot.GetValueOrDefault(Slot(i)) < options.MaxEquipmentPurchasesPerSlot))
                        {
                            var purchase = investments.EvaluatePurchase(item);
                            if (purchase != null) choices.Add(purchase);
                        }
                    }
                    if (paidAttempts < options.MaxPaidAttemptsPerVisit)
                    {
                        foreach (var item in p.Equipment.OfType<Item>().Where(i => Usable(p, i) && i is IEnchantable &&
                                     i.RequiredLevel < p.Level && attempts.GetValueOrDefault(i) < options.MaxAttemptsPerItem))
                        {
                            var price = ((IEnchantable)item).GetEnchantmentPrice();
                            if (price <= 0M || price > p.AvailableGold()) continue;
                            // Enchantment does not repair durability. Require the item to be healthy
                            // or have a useful single-charge restoration path; never count that path as free.
                            if (item.Durability <= 1 || !CanRestoreAboveThreshold(p, item, options.RepairThreshold, policy))
                            {
                                if (lowDurabilityDeferred.Add(item)) s.EquipmentInvestmentLowDurabilityDeferrals++;
                                continue;
                            }
                            var enchant = investments.EvaluateEnchantment(item);
                            if (enchant != null) choices.Add(enchant);
                        }
                    }
                    var choice = choices.OrderByDescending(x => x.PriorityScore).ThenByDescending(x => x.RiskAdjustedUtilityGain)
                        .ThenBy(x => x.GrossCost).ThenBy(x => Slot(x.Item)).ThenBy(x => x.InvestmentType).ThenBy(x => x.Item.Id).FirstOrDefault();
                    if (choice == null) break;
                    if (traceCombat) Console.WriteLine($"EQUIPMENT FOCUSED CHOICE: {choice.InvestmentType} {choice.Item.Name}, gross {choice.GrossCost:F2}, resale {choice.ExpectedSaleRevenue:F2}, expected ATK/DEF/RES {choice.ExpectedAttackGain:F2}/{choice.ExpectedDefenseGain:F2}/{choice.ExpectedResistanceGain:F2}, effective DEF/RES {choice.ExpectedEffectiveDefenseGain:F2}/{choice.ExpectedEffectiveResistanceGain:F2}, utility {choice.ExpectedUtilityGain:F4}, lower quartile {choice.LowerQuartileUtilityGain:F4}, adjusted {choice.RiskAdjustedUtilityGain:F4}, priority {choice.PriorityScore:F4}");
                    var before = GetEquipmentReadiness(p, policy, options, estimatedBasicAttacksRequired);
                    var goldBeforeInvestment = p.AvailableGold();
                    var attackBefore = (choice.Item as Weapon)?.AttackPower ?? 0;
                    var defenseBefore = (choice.Item as Armor)?.DefensePower ?? 0;
                    var resistanceBefore = (choice.Item as Armor)?.Resistance ?? 0;
                    var levelBefore = choice.Item.RequiredLevel;
                    void ObserveInvestment(bool executed, decimal spend, decimal sale, int attack, int defense, int resistance, string reason)
                    {
                        onInvestmentDecision?.Invoke(new EquipmentInvestmentDecisionSnapshot(p.Level, choice.Item.Name, choice.InvestmentType.ToString(),
                            executed, choice.GrossCost, choice.ExpectedSaleRevenue, spend, sale, choice.ExpectedAttackGain,
                            choice.ExpectedDefenseGain, choice.ExpectedResistanceGain, attack, defense, resistance,
                            choice.ExpectedUtilityGain, choice.RiskAdjustedUtilityGain, reason));
                    }
                    if (choice.InvestmentType == EquipmentInvestmentType.Enchant)
                    {
                        if (choices.Any(x => x.InvestmentType == EquipmentInvestmentType.Purchase && Slot(x.Item) == Slot(choice.Item))) s.EnchantsOverPurchase++;
                        paidAttempts++;
                        attempts[choice.Item] = attempts.GetValueOrDefault(choice.Item) + 1;
                        Enchant(p, choice.Item, s, enchantedWeapons, traceCombat);
                        ObserveInvestment(true, goldBeforeInvestment - p.AvailableGold(), 0M,
                            ((choice.Item as Weapon)?.AttackPower ?? 0) - attackBefore,
                            ((choice.Item as Armor)?.DefensePower ?? 0) - defenseBefore,
                            ((choice.Item as Armor)?.Resistance ?? 0) - resistanceBefore,
                            choice.Item.RequiredLevel > levelBefore ? "Highest ranked investment; enchantment succeeded" : "Highest ranked investment; paid enchantment failed");
                        s.EquipmentInvestmentEnchantments++;
                        RecordInvestment(choice);
                        EquipForVisit();
                    }
                    else
                    {
                        var comparedEnchant = choices.Any(x => x.InvestmentType == EquipmentInvestmentType.Enchant && Slot(x.Item) == Slot(choice.Item));
                        var purchase = DiagnosticEquipmentTransactionHelper.TryPurchase(p, floor, choice, context!, policy, options, targetDurability, s, stock, traceCombat, investments);
                        if (!purchase.Purchased)
                        {
                            ObserveInvestment(false, 0M, 0M, 0, 0, 0, "Selected purchase rejected by transaction validation");
                            continue;
                        }
                        ObserveInvestment(true, purchase.GrossSpend, purchase.SaleRevenue,
                            ((choice.Item as Weapon)?.AttackPower ?? 0) - ((choice.DisplacedItem as Weapon)?.AttackPower ?? 0),
                            ((choice.Item as Armor)?.DefensePower ?? 0) - ((choice.DisplacedItem as Armor)?.DefensePower ?? 0),
                            ((choice.Item as Armor)?.Resistance ?? 0) - ((choice.DisplacedItem as Armor)?.Resistance ?? 0),
                            "Highest ranked permanent investment; purchase equipped");
                        if (comparedEnchant) s.PurchasesOverEnchant++;
                        purchasesMade++;
                        var slot = Slot(choice.Item);
                        purchasesBySlot[slot] = purchasesBySlot.GetValueOrDefault(slot) + 1;
                        RecordInvestment(choice);
                        RefreshEquipmentOffers();
                    }
                    var after = GetEquipmentReadiness(p, policy, options, estimatedBasicAttacksRequired);
                    if (before.HasWeaponReadinessGap && !after.HasWeaponReadinessGap) s.EquipmentInvestmentWearGapsResolved++;
                    // Reevaluate actual stats after each roll. Do not keep spending from a stale
                    // expected-gain projection or disregard new emergency deficits.
                    if (policy != CombatPolicy.BasicOnly && (HealthBeforeInvestment(GetHealthPreparationSnapshot(p, healthPlanning)) ||
                            DiagnosticRepairSupplyHelper.NeedsEmergencyRepairSupply(p, options.RepairThreshold)))
                        PurchaseSupplies(emergencyOnly: true);
                }
            }

            // Purchase at most one backup per visit when the primary plus retained spare cannot
            // cover the planning target without assuming that any repair action will be available.
            var readiness = GetEquipmentReadiness(p, policy, options, estimatedBasicAttacksRequired);
            if (readiness.HasUsableWeapon && readiness.HasWeaponReadinessGap)
            {
                var candidates = stock.OfType<Weapon>().Where(w => Compatible(p, w)).ToList();
                foreach (var candidate in candidates.Where(w => !Affordable(w) || !Fits(w) || w.Durability <= readiness.BackupDurability))
                    TraceOffer(candidate, "BACKUP", !Affordable(candidate) ? "budget" : !Fits(candidate) ? "capacity" : "no additional carried durability");

                foreach (var backup in candidates.Where(w => Affordable(w) && Fits(w) && w.Durability > readiness.BackupDurability)
                             .OrderByDescending(w => Math.Min(readiness.TargetBasicAttackCapacity, (long)readiness.PrimaryDurability + w.Durability))
                             .ThenByDescending(w => w.Durability > backupThreshold).ThenBy(w => w.GetBuyPrice())
                             .ThenByDescending(GetWeaponScore).ThenByDescending(w => w.Durability).ThenBy(w => w.Id))
                {
                    var goldBeforeBackup = p.AvailableGold();
                    if (!Buy(p, floor, backup, s, stock)) { TraceOffer(backup, "BACKUP", "transaction rejected"); continue; }
                    s.BackupWeaponPurchases++;
                    s.BackupWeaponSpend += goldBeforeBackup - p.AvailableGold();
                    TraceOffer(backup, "BACKUP", "purchased");
                    EquipForVisit(recordUpgrades: true);
                    break;
                }
            }

            if (!focused)
            {
                // Fill vacant armor slots before discretionary weapon or armor enchantment spending.
                // Only buy compatible/usable, affordable offers; do not borrow from future gold.
                bool IsVacantArmor(Armor a) => !GetEquippedArmor(p).Any(e => e.ArmorType == a.ArmorType);
                foreach (var candidate in stock.OfType<Armor>().Where(a => Usable(p, a) && IsVacantArmor(a) && (!Affordable(a) || !Fits(a))))
                    TraceOffer(candidate, "VACANT ARMOR", !Affordable(candidate) ? "budget" : "capacity");

                while (true)
                {
                    var candidate = stock.OfType<Armor>().Where(a => Usable(p, a) && IsVacantArmor(a) && Affordable(a) && Fits(a) && Score(a) > 0M && !purchasedSlots.Contains(Slot(a)))
                        .OrderByDescending(a => Score(a) * Score(a) / Math.Max(1M, a.GetBuyPrice())).ThenBy(a => a.GetBuyPrice()).ThenBy(a => a.Id).FirstOrDefault();
                    if (candidate == null) break;
                    if (!Buy(p, floor, candidate, s, stock)) { TraceOffer(candidate, "VACANT ARMOR", "transaction rejected"); continue; }
                    purchasedSlots.Add(Slot(candidate));
                    RecordPurchaseGain(candidate, null, s);
                    EquipForVisit();
                    TraceOffer(candidate, "VACANT ARMOR", "purchased");
                }

                // Acquire minimum charge readiness before equipment, not every reserve power improvement.
                PurchaseSupplies(emergencyOnly: false, minimumOnly: true);
                equipped = p.Equipment.OfType<Item>().Where(i => Usable(p, i)).ToList();
                s.UnaffordablePurchases += stock.Count(i => Usable(p, i) && i.GetBuyPrice() > p.AvailableGold() &&
                    Score(i) > equipped.Where(e => Slot(e) == Slot(i)).Select(Score).DefaultIfEmpty(0).Max());
                var attempts = new Dictionary<Item, int>(ReferenceEqualityComparer.Instance);
                var paid = 0;

                // Each iteration consumes an offer or a bounded paid attempt. Compare all affordable
                // candidates by the same gain/cost heuristic, without a blanket weapon-first ordering.
                while (true)
                {
                    equipped = p.Equipment.OfType<Item>().Where(i => Usable(p, i)).ToList();
                    var purchases = stock.Where(i => Usable(p, i) && !purchasedSlots.Contains(Slot(i)) && Affordable(i) && Fits(i))
                        .Select(i => new Upgrade(i, false, Score(i) - equipped.Where(e => Slot(e) == Slot(i)).Select(Score).DefaultIfEmpty(0).Max(), i.GetBuyPrice(), Slot(i)))
                        .Where(x => x.Gain > 0M).ToList();
                    var enchants = paid >= options.MaxPaidAttemptsPerVisit ? new List<Upgrade>() : equipped
                        .Where(i => i is IEnchantable && i.RequiredLevel < p.Level && i.Durability > 0 && attempts.GetValueOrDefault(i) < options.MaxAttemptsPerItem)
                        .Select(i => new Upgrade(i, true, ExpectedEnchantmentGain(i), ((IEnchantable)i).GetEnchantmentPrice(), Slot(i)))
                        .Where(x => x.Price > 0M && x.Price <= p.AvailableGold() && x.Gain > 0M).ToList();

                    var weaponReserve = GetWeaponGoldReserve(p, options);
                    var discretionaryGold = Math.Max(0M, p.AvailableGold() - weaponReserve);
                    var choices = purchases.Concat(enchants).Where(x => x.Slot == 0 || !equipped.Any(e => Slot(e) == x.Slot) || x.Price <= discretionaryGold).ToList();
                    var choice = choices.OrderByDescending(x => !equipped.Any(e => Slot(e) == x.Slot))
                        .ThenByDescending(x => x.Gain * x.Gain / Math.Max(1M, x.Price)).ThenByDescending(x => x.Gain)
                        .ThenBy(x => x.Price).ThenBy(x => x.Slot).ThenByDescending(x => x.Enchant).ThenBy(x => x.Item.Id).FirstOrDefault();
                    if (choice == null) break;
                    if (traceCombat) Console.WriteLine($"ADAPTIVE UPGRADE CHOICE: {choice.Item.Name}, enchant {choice.Enchant}, gain {choice.Gain:F2}, price {choice.Price:F2}, weapon reserve {weaponReserve:F2}");

                    var purchasedEquipment = false;
                    if (choice.Enchant)
                    {
                        if (purchases.Any(x => x.Slot == choice.Slot)) s.EnchantsOverPurchase++;
                        attempts[choice.Item] = attempts.GetValueOrDefault(choice.Item) + 1;
                        paid++;
                        Enchant(p, choice.Item, s, enchantedWeapons, traceCombat);
                    }
                    else
                    {
                        if (enchants.Any(x => x.Slot == choice.Slot)) s.PurchasesOverEnchant++;
                        var previous = equipped.FirstOrDefault(e => Slot(e) == choice.Slot);
                        if (Buy(p, floor, choice.Item, s, stock))
                        {
                            purchasedEquipment = true;
                            purchasedSlots.Add(choice.Slot);
                            RecordPurchaseGain(choice.Item, previous, s);
                        }
                    }
                    EquipForVisit(recordUpgrades: purchasedEquipment);
                }

            }
            else
            {
                // Replenish minimum reserves only after the competitive investment/backup phase.
                PurchaseSupplies(emergencyOnly: false, minimumOnly: true);
                // Narrow exception: an empty repair reserve, foreseeable wear, no actionable
                // affordable health offer, no remaining affordable durable replacement. Keep the
                // existing cap and production purchase eligibility; never allow a paid exchange.
                if (policy != CombatPolicy.BasicOnly && options.AllowInitialRepairReserveException)
                {
                    var repair = DiagnosticRepairSupplyHelper.GetRepairSupplySnapshot(p, options.RepairThreshold);
                    var health = GetHealthPreparationSnapshot(p, healthPlanning);
                    var currentReadiness = GetEquipmentReadiness(p, policy, options, estimatedBasicAttacksRequired);
                    var worn = (currentReadiness.HasUsableWeapon && currentReadiness.PrimaryDurability <= Math.Min(Item.MAX_DURABILITY - 1L, (long)targetDurability * 2L)) || repair.CriticalEquipmentCount > 0;
                    if (repair.Charges == 0 && health.Reserve.HasEmergencyShortage && worn)
                    {
                        var healthOffer = stock.OfType<Consumable>().Any(c => c.ConsumableType == ConsumableType.Health && ShouldBuyHealthConsumable(p, c, p.AvailableGold(), healthPlanning, emergencyOnly: true));
                        investments!.Refresh();
                        var equipmentAlternative = stock.Where(i => Usable(p, i) && Affordable(i) && Fits(i)).Any(i =>
                        {
                            var investment = investments.EvaluatePurchase(i);
                            return investment != null && (investment.PrimaryDurabilityDelta > 0 || investment.DisplacedItem is Armor old && old.Durability <= options.RepairThreshold && i.Durability > old.Durability);
                        });
                        if (!healthOffer && !equipmentAlternative)
                        {
                            foreach (var item in stock.OfType<Consumable>().Where(c => c.ConsumableType == ConsumableType.Durability && c.Durability <= options.HealthDeficientRepairChargeCap)
                                         .OrderByDescending(c => c.Power).ThenBy(c => c.GetBuyPrice()).ToList())
                                if (TryPurchaseRepairSupply(p, floor, item, s, stock, p.AvailableGold(), options, traceCombat, healthPlanning,
                                        minimumOnly: true, allowInitialRepairReserve: true)) break;
                        }
                    }
                }
            }

            // A fixed per-visit savings floor prevents repeated ordinary quality purchases from
            // consuming all gold intended for future permanent upgrades. True emergencies can
            // use available gold; the floor never restricts a permanent investment.
            if (focused)
            {
                preferredSupplyGoldFloor = p.AvailableGold() * options.PreferredSupplySavingsFraction;
                s.EquipmentInvestmentPreferredSupplyGoldFloor += preferredSupplyGoldFloor;
                if (traceCombat) Console.WriteLine($"EQUIPMENT FOCUSED ORDINARY SUPPLY SAVINGS FLOOR: {preferredSupplyGoldFloor:F2} G");
            }
            // Equipment purchases can create new repair reserve needs. Give those deficiencies a
            // bounded final opportunity, then consider resource and nonessential supply upgrades.
            PurchaseSupplies(emergencyOnly: false);
            if (policy != CombatPolicy.BasicOnly)
            {
                foreach (var item in stock.OfType<Consumable>().OrderBy(c => c.ConsumableType switch
                             { ConsumableType.Health => 0, ConsumableType.Durability => 1, ConsumableType.Resource => 2, _ => 3 })
                             .ThenByDescending(c => c.Power).ToList())
                {
                    var discretionaryGold = OrdinarySupplyBudget();
                    if (item.ConsumableType == ConsumableType.Health)
                    {
                        var emergency = NeedsEmergencyHealthSupply(p, healthPlanning);
                        TryPurchaseHealthSupply(p, floor, item, s, stock, emergency ? p.AvailableGold() : discretionaryGold, traceCombat, healthPlanning, emergencyOnly: emergency);
                    }
                    else if (item.ConsumableType == ConsumableType.Durability)
                    {
                        var emergency = DiagnosticRepairSupplyHelper.NeedsEmergencyRepairSupply(p, options.RepairThreshold);
                        TryPurchaseRepairSupply(p, floor, item, s, stock, emergency ? p.AvailableGold() : discretionaryGold, options, traceCombat, healthPlanning, emergencyOnly: emergency);
                    }
                    else if (item.ConsumableType == ConsumableType.Resource && ShouldBuyConsumable(p, item, policy) && item.GetBuyPrice() <= discretionaryGold)
                        Buy(p, floor, item, s, stock);
                }

                RefreshSupplyOffers();
                RecordHealthSupplyAdequacy(p, s, traceCombat);
                s.RecordHealthPreparationObservation(GetHealthPreparationSnapshot(p, healthPlanning));
                RecordEmergencyRepairShortage(p, s, options.RepairThreshold, traceCombat);
                RecordRepairSupplyShortages(p, stock, s, options, healthPlanning, OrdinarySupplyBudget(), traceCombat);
            }

        }
        finally
        {
            var finalReadiness = GetEquipmentReadiness(p, policy, options, estimatedBasicAttacksRequired);
            s.RecordMerchantExitReadiness(finalReadiness);
            TraceReadiness("EXIT", finalReadiness, p, traceCombat);
            s.UnspentGoldAtVisitEnd += p.AvailableGold();
            ClearActions(p, [], traceCombat);
        }
    }

    private static void TraceReadiness(string stage, EquipmentReadinessSnapshot snapshot, Player p, bool traceCombat)
    {
        if (!traceCombat) return;
        Console.WriteLine($"ADAPTIVE READINESS {stage}: primary {snapshot.PrimaryDurability}, backup {snapshot.BackupDurability}, compatible spares {snapshot.CompatibleBackupCount}, forecast {snapshot.EstimatedBasicAttacksRequired?.ToString() ?? "not supplied"}, target {snapshot.TargetBasicAttackCapacity}, carried durability {snapshot.CarriedBasicAttackCapacity}, uncovered wear {snapshot.UncoveredBasicAttacksWithoutRepair}, potential single repair {snapshot.PotentialSingleChargeWeaponRepair}, vacant armor {snapshot.VacantArmorSlots}, critical armor {snapshot.CriticalArmorCount}, broken inventory gear {snapshot.BrokenCompatibleInventoryCount}, gold {p.AvailableGold():F2}");
    }

    internal static void RecordStockOpportunities(Player p, IEnumerable<Item> stock, CombatEnduranceStats s)
    {
        var candidates = stock.Where(i => Usable(p, i)).ToList();
        var equipped = p.Equipment.OfType<Item>().Where(i => Usable(p, i)).ToList();

        bool HasSuperior(int slot) => candidates.Any(i =>
            Slot(i) == slot && Score(i) > equipped.Where(e => Slot(e) == slot).Select(Score).DefaultIfEmpty(0).Max());

        if (!HasSuperior(0)) s.NoSuperiorWeaponVisits++;
        foreach (var candidate in candidates)
        {
            if (!equipped.Any(e => Slot(e) == Slot(candidate) && Score(e) >= Score(candidate))) continue;
            if (candidate is Weapon) s.NonImprovingWeaponOffers++;
            else if (candidate is Armor) s.NonImprovingArmorOffers++;
        }

        foreach (var type in Enum.GetValues<ArmorType>())
            if (!HasSuperior(1 + (int)type))
                s.NoSuperiorArmorVisits[type] = s.NoSuperiorArmorVisits.GetValueOrDefault(type) + 1;
    }

    internal static void RecordPurchaseGain(Item item, Item? previous, CombatEnduranceStats s)
    {
        if (item is Weapon weapon)
            s.WeaponPurchaseAttackGain += weapon.AttackPower - ((previous as Weapon)?.AttackPower ?? 0);
        else if (item is Armor armor)
        {
            s.ArmorPurchaseDefenseGain += armor.DefensePower - ((previous as Armor)?.DefensePower ?? 0);
            s.ArmorPurchaseResistanceGain += armor.Resistance - ((previous as Armor)?.Resistance ?? 0);
        }
    }

    private static bool TryPurchaseHealthSupply(Player p, Floor floor, Consumable candidate, CombatEnduranceStats s,
        List<Item> stock, decimal spendingLimit, bool traceCombat, HealthSupplyPlanningContext? context = null, bool emergencyOnly = false, int? minimumChargesOnly = null)
    {
        using var profileHealthPurchase = DiagnosticProfiler.Measure(ProfileArea.HealthPurchase, allocations: true);
        if (!stock.Contains(candidate)) return false;

        var supplies = GetHealthSupplies(p);
        var strongest = supplies.OrderByDescending(c => UsefulHealingPower(p, c)).FirstOrDefault();
        var improvesPeak = strongest != null && IsMeaningfulUpgrade(p, strongest, candidate);

        if (CanPurchaseDirectly(p, candidate, spendingLimit, context, emergencyOnly, minimumChargesOnly))
        {
            if (!Buy(p, floor, candidate, s, stock)) return false;

            if (improvesPeak) s.HealthSupplyUpgrades++;

            if (traceCombat)
                Console.WriteLine(
                    $"ADAPTIVE HEALTH PURCHASE: {candidate.Name}, power {candidate.Power}, charges {candidate.Durability}");

            return true;
        }

        var replacement = FindReplacementCandidate(p, candidate, spendingLimit, context, emergencyOnly, minimumChargesOnly);
        if (replacement == null)
        {
            if (minimumChargesOnly.HasValue && !emergencyOnly && ShouldBuyHealthConsumable(p, candidate, spendingLimit, context)) s.HealthQualityOffersDeferred++;
            return false;
        }

        var before = p.AvailableGold();
        var originalIndex = p.Inventory.Items.IndexOf(replacement);
        var soldCharges = replacement.Durability;
        var soldPower = PotentialPower(replacement);
        var soldUsefulPower = UsefulPotentialPower(p, replacement);

        // Keep stock and accounting unchanged until the exchange succeeds.
        p.Sell(replacement);
        var revenue = p.AvailableGold() - before;
        var beforePurchase = p.AvailableGold();

        try
        {
            p.Buy(candidate);
        }
        catch (ItemPurchaseException)
        {
            // Production Buy leaves gold unchanged when AddItem rejects a purchase.
            p.Inventory.AddItem(replacement);

            // Preserve inventory ordering, which can affect tie-breaking in combat.
            p.Inventory.Items.Remove(replacement);
            p.Inventory.Items.Insert(originalIndex, replacement);
            p.Inventory.Gold = before;

            s.RejectedPurchases++;
            s.HealthReplacementFailures++;

            stock.Remove(candidate); // Do not retry a rejected offer this visit.

            if (traceCombat)
                Console.WriteLine(
                    $"ADAPTIVE HEALTH REPLACEMENT REJECTED: {candidate.Name}; restored {replacement.Name}");

            return false;
        }

        var purchaseCost = beforePurchase - p.AvailableGold();
        var netCost = purchaseCost - revenue;
        var usefulPowerGained = UsefulPotentialPower(p, candidate) - soldUsefulPower;

        s.Income += revenue;
        s.SaleRevenue += revenue;
        s.HealthConsumableSaleRevenue += revenue;
        s.HealthConsumablesSold++;
        s.HealthChargesSold += soldCharges;
        s.HealthPotentialPowerSold += soldPower;
        s.HealthSupplyUpgrades++;

        s.HealthSupplyReplacements++;
        s.HealthSupplyReplacementNetCost += netCost;
        s.HealthSupplyReplacementPowerGained += usefulPowerGained;

        RecordPurchase(candidate, s);
        s.Supplies += purchaseCost;

        stock.Remove(candidate);
        floor.Merchant.RemoveMerchantItem(candidate);
        using (DiagnosticProfiler.Measure(ProfileArea.MerchantRestock, allocations: true))
            DiagnosticMerchantHelper.RestockPurchasedItem(floor, candidate);

        if (traceCombat)
            Console.WriteLine(
                $"ADAPTIVE HEALTH REPLACEMENT: {replacement.Name} ({replacement.Power} x {soldCharges}) -> {candidate.Name} ({candidate.Power} x {candidate.Durability}), sale {revenue:F2}, net cost {netCost:F2}, useful power gained {usefulPowerGained}");

        return true;
    }

    private static bool TryPurchaseRepairSupply(Player p, Floor floor, Consumable candidate, CombatEnduranceStats s,
        List<Item> stock, decimal spendingLimit, AdaptiveProgressionOptions options, bool traceCombat,
        HealthSupplyPlanningContext? healthPlanning, bool emergencyOnly = false, bool minimumOnly = false, bool allowInitialRepairReserve = false)
    {
        using var profileRepairPurchase = DiagnosticProfiler.Measure(ProfileArea.RepairPurchase, allocations: true);
        if (!stock.Contains(candidate)) return false;
        var repairThreshold = options.RepairThreshold;
        var repair = DiagnosticRepairSupplyHelper.GetRepairSupplySnapshot(p, repairThreshold);
        var health = GetHealthPreparationSnapshot(p, healthPlanning);
        var restrictions = new HashSet<PurchaseRestriction>();
        bool Allowed(Consumable? replacement)
        {
            var restriction = DiagnosticRepairSupplyHelper.GetPurchaseRestriction(repair, health, options, candidate, replacement, emergencyOnly, minimumOnly);
            if (allowInitialRepairReserve)
            {
                if (replacement != null) return false;
                if (restriction == PurchaseRestriction.EmergencyHealth && options.IsEquipmentFocused && options.AllowInitialRepairReserveException &&
                    !emergencyOnly && minimumOnly && repair.Charges == 0 && health.Reserve.HasEmergencyShortage &&
                    candidate.Durability > 0 && candidate.Durability <= options.HealthDeficientRepairChargeCap) return true;
            }
            if (restriction == PurchaseRestriction.None) return true;
            restrictions.Add(restriction);
            return false;
        }

        if (DiagnosticRepairSupplyHelper.CanPurchaseDirectly(p, candidate, repairThreshold, spendingLimit, emergencyOnly: emergencyOnly, transactionAllowed: Allowed))
        {
            var goldBeforePurchase = p.AvailableGold();

            s.RepairSupplyPurchaseAttempts++;

            if (!Buy(p, floor, candidate, s, stock))
            {
                s.RepairSupplyPurchaseFailures++;
                return false;
            }

            var directPurchaseCost = goldBeforePurchase - p.AvailableGold();
            if (allowInitialRepairReserve) s.EquipmentInvestmentInitialRepairPurchases++;

            if (emergencyOnly)
            {
                s.EmergencyRepairPurchases++;
                s.EmergencyRepairNetSpend += directPurchaseCost;
            }

            if (traceCombat)
                Console.WriteLine(
                    $"ADAPTIVE {(emergencyOnly ? "EMERGENCY " : "")}REPAIR PURCHASE: {candidate.Name}, power {candidate.Power}, charges {candidate.Durability}, cost {directPurchaseCost:F2}");

            return true;
        }

        var replacement =
            DiagnosticRepairSupplyHelper.FindReplacementCandidate(p, candidate, spendingLimit, repairThreshold, emergencyOnly: emergencyOnly, transactionAllowed: Allowed);

        if (replacement == null)
        {
            // Count blocked offer evaluations, not unique offers or visits. Alternatives can
            // fail different restrictions, so reason counts can overlap.
            if (restrictions.Count > 0)
            {
                s.RepairPolicyBlockedOffers++;
                if (restrictions.Contains(PurchaseRestriction.ChargeCap)) s.RepairChargeCapBlockedOffers++;
                if (restrictions.Contains(PurchaseRestriction.EmergencyHealth)) s.RepairEmergencyHealthBlockedOffers++;
                if (restrictions.Contains(PurchaseRestriction.PaidWhileHealthDeficient)) s.RepairPaidReplacementBlockedOffers++;
                if (restrictions.Contains(PurchaseRestriction.MinimumReserveOnly)) s.RepairQualityOffersDeferred++;
                if (traceCombat) Console.WriteLine($"ADAPTIVE REPAIR POLICY BLOCK: {candidate.Name}, charges {candidate.Durability}, current {repair.Charges}, reasons {string.Join(", ", restrictions)}");
            }
            return false;
        }

        if (emergencyOnly &&
            !DiagnosticRepairSupplyHelper.ImprovesEmergencyRepairCoverage(p, candidate, repairThreshold, replacement))
            return false;

        var before = p.AvailableGold();
        var originalIndex = p.Inventory.Items.IndexOf(replacement);
        var soldCharges = replacement.Durability;
        var soldPower = PotentialPower(replacement);
        var soldUsefulPower = DiagnosticRepairSupplyHelper.UsefulPotentialPower(replacement);

        // Commit accounting only after both transactions succeed.
        p.Sell(replacement);
        var revenue = p.AvailableGold() - before;
        var beforePurchase = p.AvailableGold();

        s.RepairSupplyPurchaseAttempts++;

        try
        {
            p.Buy(candidate);
        }
        catch (ItemPurchaseException)
        {
            // Restore the original inventory and gold state.
            p.Inventory.AddItem(replacement);
            p.Inventory.Items.Remove(replacement);
            p.Inventory.Items.Insert(originalIndex, replacement);
            p.Inventory.Gold = before;

            s.RejectedPurchases++;
            s.RepairSupplyPurchaseFailures++;
            s.RepairReplacementFailures++;

            stock.Remove(candidate);

            if (traceCombat)
                Console.WriteLine(
                    $"ADAPTIVE REPAIR REPLACEMENT REJECTED: {candidate.Name}; restored {replacement.Name}");

            return false;
        }

        var purchaseCost = beforePurchase - p.AvailableGold();
        var netCost = purchaseCost - revenue;
        var usefulPowerGained = DiagnosticRepairSupplyHelper.UsefulPotentialPower(candidate) - soldUsefulPower;

        s.Income += revenue;
        s.SaleRevenue += revenue;
        s.RepairConsumableSaleRevenue += revenue;
        s.RepairConsumablesSold++;
        s.RepairChargesSold += soldCharges;
        s.RepairPotentialPowerSold += soldPower;
        s.RepairUsefulPotentialPowerSold += soldUsefulPower;
        s.RepairSupplyUpgrades++;

        s.RepairSupplyReplacements++;
        s.RepairSupplyReplacementNetCost += netCost;
        s.RepairSupplyReplacementPowerGained += usefulPowerGained;

        if (emergencyOnly)
        {
            s.EmergencyRepairPurchases++;
            s.EmergencyRepairReplacements++;
            s.EmergencyRepairNetSpend += netCost;
        }

        RecordPurchase(candidate, s);
        s.Supplies += purchaseCost;

        stock.Remove(candidate);
        floor.Merchant.RemoveMerchantItem(candidate);
        using (DiagnosticProfiler.Measure(ProfileArea.MerchantRestock, allocations: true))
            DiagnosticMerchantHelper.RestockPurchasedItem(floor, candidate);

        if (traceCombat)
            Console.WriteLine(
                $"ADAPTIVE {(emergencyOnly ? "EMERGENCY " : "")}REPAIR REPLACEMENT: {replacement.Name} ({replacement.Power} x {soldCharges}) -> {candidate.Name} ({candidate.Power} x {candidate.Durability}), sale {revenue:F2}, net cost {netCost:F2}, useful power gained {usefulPowerGained}");

        return true;
    }

    private static void RecordHealthSupplyAdequacy(Player p, CombatEnduranceStats s, bool traceCombat)
    {
        var snapshot = DiagnosticHealthSupplyHelper.GetHealthSupplySnapshot(p);

        s.RecordHealthSupplyObservation(snapshot);

        if (traceCombat)
            Console.WriteLine(
                $"ADAPTIVE HEALTH RESERVE: charges {snapshot.Charges}/{snapshot.TargetCharges}, peak power {snapshot.HighestUsefulPower}/{snapshot.TargetPeakPower}, useful power {snapshot.UsefulPotentialPower}/{snapshot.TargetReservePower}, adequate {snapshot.HasAdequateReserve}, emergency {snapshot.HasEmergencyShortage}");
    }

    private static void RecordEmergencyRepairShortage(Player p, CombatEnduranceStats s, int repairThreshold, bool traceCombat)
    {
        var emergencyShortfall = DiagnosticRepairSupplyHelper.GetEmergencyRepairShortfall(p, repairThreshold);

        s.EmergencyRepairShortfallAtExit += emergencyShortfall;

        if (emergencyShortfall > 0)
            s.UnresolvedEmergencyRepairVisits++;

        if (traceCombat)
            Console.WriteLine($"ADAPTIVE EMERGENCY REPAIR RESERVE: uncovered durability deficit {emergencyShortfall}, emergency shortage {emergencyShortfall > 0}");
    }

    // Observe remaining unmet needs once per visit, not once per offer or purchasing pass.
    private static void RecordRepairSupplyShortages(Player p, List<Item> stock, CombatEnduranceStats s,
        AdaptiveProgressionOptions options, HealthSupplyPlanningContext? healthPlanning, decimal spendingLimit, bool traceCombat)
    {
        using var profileSupplyShortage = DiagnosticProfiler.Measure(ProfileArea.SupplyShortage, allocations: true);
        var repairThreshold = options.RepairThreshold;
        var snapshot = DiagnosticRepairSupplyHelper.GetRepairSupplySnapshot(p, repairThreshold);
        var health = GetHealthPreparationSnapshot(p, healthPlanning);
        bool Allowed(Consumable candidate, Consumable? replacement, bool emergency) =>
            DiagnosticRepairSupplyHelper.GetPurchaseRestriction(snapshot, health, options, candidate, replacement, emergency) == PurchaseRestriction.None;
        if (traceCombat && snapshot.HasEmergencyRepairShortage)
        {
            var emergencyOffers = stock.OfType<Consumable>().Where(DiagnosticRepairSupplyHelper.IsUsableRepairConsumable).ToList();
            foreach (var candidate in emergencyOffers)
            {
                var useful = DiagnosticRepairSupplyHelper.HasPurchaseOpportunity(p, candidate, repairThreshold, p.AvailableGold(), ignoreBudget: true, ignoreCapacity: true, emergencyOnly: true);
                var policyAllowed = useful && DiagnosticRepairSupplyHelper.HasPurchaseOpportunity(p, candidate, repairThreshold, p.AvailableGold(), ignoreBudget: true, ignoreCapacity: true, emergencyOnly: true, transactionAllowed: c => Allowed(candidate, c, true));
                var eligible = DiagnosticRepairSupplyHelper.HasPurchaseOpportunity(p, candidate, repairThreshold, p.AvailableGold(), emergencyOnly: true, transactionAllowed: c => Allowed(candidate, c, true));
                var budgetOnly = policyAllowed && DiagnosticRepairSupplyHelper.HasPurchaseOpportunity(p, candidate, repairThreshold, p.AvailableGold(), ignoreCapacity: true, emergencyOnly: true, transactionAllowed: c => Allowed(candidate, c, true));
                var capacityOnly = policyAllowed && DiagnosticRepairSupplyHelper.HasPurchaseOpportunity(p, candidate, repairThreshold, p.AvailableGold(), ignoreBudget: true, emergencyOnly: true, transactionAllowed: c => Allowed(candidate, c, true));
                Console.WriteLine($"ADAPTIVE EMERGENCY OFFER EXIT: {candidate.Name}, power {candidate.Power}, charges {candidate.Durability}, price {candidate.GetBuyPrice():F2}, coverage improvement {useful}, policy allowed {policyAllowed}, eligible {eligible}, affordable ignoring capacity {budgetOnly}, capacity fits ignoring budget {capacityOnly}");
            }
            if (emergencyOffers.Count == 0) Console.WriteLine("ADAPTIVE EMERGENCY OFFER EXIT: no usable repair offers in the remaining visit stock.");
        }
        if (snapshot.HasAdequateReserve)
        {
            s.RepairSupplyReserveSatisfied++;
            return;
        }

        var usefulOffer = false;
        var unaffordable = false;
        var capacityBlocked = false;
        var policyBlocked = false;
        foreach (var candidate in stock.OfType<Consumable>()
                     .Where(DiagnosticRepairSupplyHelper.IsUsableRepairConsumable))
        {
            if (!DiagnosticRepairSupplyHelper.HasPurchaseOpportunity(p, candidate, repairThreshold, spendingLimit,
                    ignoreBudget: true, ignoreCapacity: true)) continue;
            usefulOffer = true;
            if (!DiagnosticRepairSupplyHelper.HasPurchaseOpportunity(p, candidate, repairThreshold, spendingLimit,
                    ignoreBudget: true, ignoreCapacity: true, transactionAllowed: c => Allowed(candidate, c, false)))
            {
                policyBlocked = true;
                continue;
            }
            if (DiagnosticRepairSupplyHelper.HasPurchaseOpportunity(p, candidate, repairThreshold, spendingLimit, transactionAllowed: c => Allowed(candidate, c, false)))
                continue;

            var affordableWithoutCapacity =
                DiagnosticRepairSupplyHelper.HasPurchaseOpportunity(p, candidate, repairThreshold, spendingLimit,
                    ignoreCapacity: true, transactionAllowed: c => Allowed(candidate, c, false));
            var fitsWithoutBudget = DiagnosticRepairSupplyHelper.HasPurchaseOpportunity(p, candidate, repairThreshold,
                spendingLimit, ignoreBudget: true, transactionAllowed: c => Allowed(candidate, c, false));

            // If neither relaxation suffices, both restrictions must be removed.
            unaffordable |= fitsWithoutBudget || !affordableWithoutCapacity;
            capacityBlocked |= affordableWithoutCapacity || !fitsWithoutBudget;
        }

        if (policyBlocked) s.RepairPolicyBlockedExitVisits++;
        if (!usefulOffer) s.RepairSupplyNoUsefulOffers++;
        if (unaffordable) s.RepairSupplyUnaffordable++;
        if (capacityBlocked) s.RepairSupplyCapacityRejected++;

        if (traceCombat)
            Console.WriteLine(
                $"ADAPTIVE REPAIR SHORTAGE: charges {snapshot.Charges}/{snapshot.TargetCharges}, useful power {snapshot.UsefulPotentialPower}/{snapshot.TargetReservePower}, useful offer {usefulOffer}, budget blocked {unaffordable}, capacity blocked {capacityBlocked}, policy blocked {policyBlocked}");
    }

    private static bool Buy(Player p, Floor floor, Item item, CombatEnduranceStats s, List<Item> stock)
    {
        stock.Remove(item);
        if (item.GetBuyPrice() > p.AvailableGold())
        {
            s.UnaffordablePurchases++;
            return false;
        }

        var before = p.AvailableGold();
        try
        {
            p.Buy(item);
        }
        catch (ItemPurchaseException)
        {
            s.RejectedPurchases++;
            return false;
        }

        RecordPurchase(item, s);
        if (item is Consumable) s.Supplies += before - p.AvailableGold();
        else s.Equipment += before - p.AvailableGold();
        floor.Merchant.RemoveMerchantItem(item);
        using (DiagnosticProfiler.Measure(ProfileArea.MerchantRestock, allocations: true))
            DiagnosticMerchantHelper.RestockPurchasedItem(floor, item);
        return true;
    }

    private static void Enchant(Player p, Item item, CombatEnduranceStats s, HashSet<Weapon> enchantedWeapons,
        bool traceCombat)
    {
        if (item is Weapon weapon)
        {
            var forecast = DiagnosticEnchantmentHelper.GetForecast(weapon);
            var result = DiagnosticEnchantmentHelper.ExecuteWeaponEnchantment(weapon, p.Inventory);
            s.RecordEnchantmentForecast(forecast, result.Succeeded, result.PowerGained, 0, 0);
            if (traceCombat) Console.WriteLine($"WEAPON ENCHANT FORECAST: expected {forecast.ExpectedAttackGain:F2}, paid lower quartile {forecast.PaidLowerQuartile}, actual {result.PowerGained}, failure risk {forecast.FailureProbability:P1}, succeeded {result.Succeeded}");
            s.EnchantmentAttempts++;
            s.EnchantmentCost += result.GoldSpent;
            if (result.Succeeded)
            {
                s.EnchantmentSuccesses++;
                s.EnchantmentAttackGained += result.PowerGained;
                s.EnchantmentLevelsGained += result.LevelsGained;
                enchantedWeapons.Add(weapon);
            }
            else
            {
                s.EnchantmentFailures++;
                s.FailedEnchantmentCost += result.GoldSpent;
            }
        }
        else if (item is Armor armor)
        {
            var forecast = DiagnosticEnchantmentHelper.GetForecast(armor);
            var result = DiagnosticEnchantmentHelper.ExecuteArmorEnchantment(armor, p.Inventory);
            s.RecordEnchantmentForecast(forecast, result.Succeeded, 0, result.DefenseGained, result.ResistanceGained);
            if (traceCombat) Console.WriteLine($"ARMOR ENCHANT FORECAST: expected DEF/RES {forecast.ExpectedDefenseGain:F2}/{forecast.ExpectedResistanceGain:F2}, paid total lower quartile {forecast.PaidLowerQuartile}, actual {result.DefenseGained}/{result.ResistanceGained}, failure risk {forecast.FailureProbability:P1}, succeeded {result.Succeeded}");
            s.ArmorEnchantAttempts++;
            s.ArmorEnchantCost += result.GoldSpent;
            if (result.Succeeded)
            {
                s.ArmorEnchantSuccesses++;
                s.ArmorDefenseGained += result.DefenseGained;
                s.ArmorResistanceGained += result.ResistanceGained;
            }
            else
            {
                s.ArmorEnchantFailures++;
                s.ArmorFailedEnchantCost += result.GoldSpent;
            }
        }

        if (traceCombat)
            Console.WriteLine(
                $"ADAPTIVE ENCHANT: {item.Name}, level {item.RequiredLevel}, gold {p.AvailableGold():F2}");
    }
}