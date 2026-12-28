using ConsoleGame.Diagnostics.Random;
using ConsoleGame.Diagnostics.Combat;
using ConsoleGameEntities.Models.Items;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Progression;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

namespace ConsoleGame.Diagnostics.Validation;

public static class CombatEnduranceValidator
{
    public static void ValidateStats(CombatEnduranceStats[] rows, int iterations,
        EquipmentProgressionPolicy progressionPolicy = EquipmentProgressionPolicy.Benchmark,
        AdaptiveProgressionOptions? adaptiveOptions = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(iterations);

        if (rows.Length < 2)
            throw new ArgumentException("Expected at least one diagnostic floor.", nameof(rows));

        if (!Enum.IsDefined(progressionPolicy))
            throw new ArgumentOutOfRangeException(nameof(progressionPolicy));

        for (var level = 1; level < rows.Length; level++)
        {
            var s = rows[level];
            s.ValidateEquipmentInvestmentAccounting();
            var focused = progressionPolicy == EquipmentProgressionPolicy.Adaptive &&
                          adaptiveOptions?.IsEquipmentFocused == true;
            Require(s.EquipmentFocusedVisits == (focused ? s.MerchantVisits : 0), $"Floor {level}",
                "EquipmentFocused visits do not match selected strategy.");
            foreach (var failure in s.EncounterFailures)
            {
                Require(failure.RecentEquipmentInvestments.Count <= 12, $"Floor {level}",
                    "Investment history exceeds bound.");
                Require(focused || failure.RecentEquipmentInvestments.Count == 0, $"Floor {level}",
                    "Investment history recorded outside EquipmentFocused.");
                foreach (var decision in failure.RecentEquipmentInvestments)
                    Require(decision.Floor > 0 && decision.Floor <= level && decision.ActualSpend >= 0M &&
                            decision.ActualSaleRevenue >= 0M &&
                            (decision.Executed || (decision.ActualSpend == 0M && decision.ActualSaleRevenue == 0M)),
                        $"Floor {level}", "Invalid investment history transaction.");
            }

            var outcomes = (long)s.Cleared + s.Deaths + s.Timeouts + s.Stalls;

            if (s.Reached < 0 || s.Cleared < 0 || s.Deaths < 0 || s.Timeouts < 0 || s.Stalls < 0)
                throw new InvalidOperationException($"Floor {level}: Negative campaign outcome counts.");

            var expectedReached = level == 1 ? iterations : rows[level - 1].Cleared;

            if (s.Reached != expectedReached)
                throw new InvalidOperationException(
                    $"Floor {level}: Expected {expectedReached} campaigns, but recorded {s.Reached}.");

            if (s.Reached != outcomes)
                throw new InvalidOperationException(
                    $"Floor {level}: {s.Reached} campaigns reached, but {outcomes} outcomes recorded.");

            if (s.CurseDeaths > s.Deaths)
                throw new InvalidOperationException($"Floor {level}: Curse deaths exceed total deaths.");

            if (s.OutOfCombatDeaths > s.Deaths)
                throw new InvalidOperationException($"Floor {level}: Out-of-combat deaths exceed total deaths.");

            if (s.DeathWithoutHealing > s.Deaths)
                throw new InvalidOperationException($"Floor {level}: Deaths without healing exceed total deaths.");

            if (s.DeathBeforeFirstAction > s.Deaths)
                throw new InvalidOperationException($"Floor {level}: Early deaths exceed total deaths.");

            if (s.WonEncounters > s.Encounters)
                throw new InvalidOperationException($"Floor {level}: Encounter wins exceed attempts.");

            if (s.BossWins > s.BossAttempts)
                throw new InvalidOperationException($"Floor {level}: Boss wins exceed attempts.");

            if (s.EnchantmentAttempts != s.EnchantmentSuccesses + s.EnchantmentFailures)
                throw new InvalidOperationException($"Floor {level}: Enchantment outcomes do not reconcile.");

            if (progressionPolicy == EquipmentProgressionPolicy.Benchmark && s.EnchantmentAttempts > s.Reached)
                throw new InvalidOperationException($"Floor {level}: More than one enchantment attempt per campaign.");

            if (s.EnchantmentCost < 0 || s.FailedEnchantmentCost < 0 || s.FailedEnchantmentCost > s.EnchantmentCost)
                throw new InvalidOperationException($"Floor {level}: Invalid enchantment costs.");

            if (s.EnchantmentLevelsGained != s.EnchantmentSuccesses)
                throw new InvalidOperationException($"Floor {level}: Enchantment level gains do not match successes.");

            if (s.EnchantmentAttackGained < s.EnchantmentSuccesses)
                throw new InvalidOperationException(
                    $"Floor {level}: Successful enchantments did not increase attack power.");

            if (s.EnchantedWeaponObservations > s.WeaponObservations)
                throw new InvalidOperationException(
                    $"Floor {level}: Enchanted weapon observations exceed weapon observations.");

            if (s.WeaponObservations > s.Encounters)
                throw new InvalidOperationException($"Floor {level}: Weapon observations exceed encounters.");

            // Monster progression
            if (s.MonstersDefeated < 0 || s.MonstersDefeated > s.MonstersGenerated)
                throw new InvalidOperationException($"Floor {level}: Invalid defeated monster count.");

            if (s.EncountersWithoutHealthSupplies > s.Encounters)
                throw new InvalidOperationException(
                    $"Floor {level}: Encounters without healing exceed total encounters.");

            // Encounter threat totals
            if (s.EncounterAttempts.Values.Sum() != s.Encounters)
                throw new InvalidOperationException($"Floor {level}: Encounter attempts by threat do not reconcile.");

            if (s.EncounterVictories.Values.Sum() != s.WonEncounters)
                throw new InvalidOperationException($"Floor {level}: Encounter victories by threat do not reconcile.");

            if (s.EncounterDeaths.Values.Sum() + s.OutOfCombatDeaths != s.Deaths)
                throw new InvalidOperationException($"Floor {level}: Encounter deaths do not reconcile.");

            // Encounter outcomes
            if (s.WonEncounters + s.EncounterDeaths.Values.Sum() + s.Stalls + s.Timeouts != s.Encounters)
                throw new InvalidOperationException($"Floor {level}: Encounter outcomes do not reconcile.");

            foreach (var threat in Enum.GetValues<ThreatLevel>())
            {
                var attempts = s.EncounterAttempts.GetValueOrDefault(threat);
                var wins = s.EncounterVictories.GetValueOrDefault(threat);
                var deaths = s.EncounterDeaths.GetValueOrDefault(threat);

                if (wins + deaths > attempts)
                    throw new InvalidOperationException($"Floor {level}: {threat} encounter outcomes exceed attempts.");
            }

            // Death-state measurements
            if (s.GoldAtDeath < 0)
                throw new InvalidOperationException($"Floor {level}: Negative gold at death.");

            if (s.HealthChargesAtDeath < 0 || s.RepairChargesAtDeath < 0 || s.ResourceChargesAtDeath < 0)
                throw new InvalidOperationException($"Floor {level}: Negative consumable charges at death.");

            if (s.Deaths == 0 && (s.GoldAtDeath != 0 || s.HealthChargesAtDeath != 0 ||
                                  s.RepairChargesAtDeath != 0 || s.ResourceChargesAtDeath != 0))
                throw new InvalidOperationException($"Floor {level}: Death statistics recorded without any deaths.");

            if (s.HealthChargesAtDeath < s.Deaths - s.DeathWithoutHealing)
                throw new InvalidOperationException($"Floor {level}: Remaining health charges do not reconcile.");

            if (s.ArmorEnchantAttempts != s.ArmorEnchantSuccesses + s.ArmorEnchantFailures ||
                s.ArmorEnchantCost < s.ArmorFailedEnchantCost || s.ArmorFailedEnchantCost < 0 ||
                s.ArmorDefenseGained < s.ArmorEnchantSuccesses || s.ArmorResistanceGained < s.ArmorEnchantSuccesses)
                throw new InvalidOperationException($"Floor {level}: Armor enchantment totals do not reconcile.");

            if (progressionPolicy == EquipmentProgressionPolicy.Adaptive && s.StartingGold + s.Income - s.Supplies -
                s.Equipment - s.EnchantmentCost - s.ArmorEnchantCost != s.EndGold)
                throw new InvalidOperationException($"Floor {level}: Adaptive gold flow does not reconcile.");

            ValidateRecoveryStats(s, level);
            ValidateCombatStats(s, level);
            ValidateRuneStats(s, level, progressionPolicy);

            ValidateHealthPurchasingStats(s, level, progressionPolicy);
            ValidateHealthSupplyObservations(s, level, progressionPolicy);

            ValidateBossPreparationStats(s, level);

            ValidateRepairSupplyObservations(s, level);
            ValidateRepairPurchasingStats(s, level, progressionPolicy);
            ValidateEmergencyRepairPurchasingStats(s, level, progressionPolicy);

            ValidateConsumableReplacementEconomy(s, level, progressionPolicy);
            ValidateEquipmentMaintenanceStats(s, level, progressionPolicy);
            ValidateMerchantReadiness(s, level, progressionPolicy);
            ValidateEncounterFailureStats(s, level, iterations);
        }
    }

    private static void ValidateRuneStats(CombatEnduranceStats s, int level,
        EquipmentProgressionPolicy progressionPolicy)
    {
        if (level == 1 && s.StarterRunesGifted != s.Reached)
            throw new InvalidOperationException($"Floor {level}: Not every player received a starter rune.");

        // Starter pack
        if (s.StarterRunesGifted != s.StarterWeaponRunes + s.StarterArmorRunes)
            throw new InvalidOperationException($"Floor {level}: Starter rune types do not reconcile.");

        if (s.GiftedRunesByElement.Values.Sum() != s.StarterRunesGifted)
            throw new InvalidOperationException($"Floor {level}: Starter rune elements do not reconcile.");

        if (level > 1 && s.StarterRunesGifted > 0)
            throw new InvalidOperationException($"Floor {level}: Starter runes awarded after floor 1.");

        if (s.StarterRunesGifted > s.Reached)
            throw new InvalidOperationException($"Floor {level}: Too many starter runes awarded.");

        // Crafting and fusion
        if (progressionPolicy == EquipmentProgressionPolicy.Benchmark && s.RunesCrafted > s.Reached)
            throw new InvalidOperationException($"Floor {level}: More than one rune crafted per campaign.");

        if (s.CraftedRunesByRarity.Values.Sum() != s.RunesCrafted)
            throw new InvalidOperationException($"Floor {level}: Crafted rune rarities do not reconcile.");

        if (s.FusedRunesByRarity.Values.Sum() != s.RunesFused)
            throw new InvalidOperationException($"Floor {level}: Fused rune rarities do not reconcile.");

        if (s.RuneCraftsAssistedByTransmutation > s.RunesCrafted)
            throw new InvalidOperationException($"Floor {level}: Assisted crafts exceed total crafts.");

        if (s.RuneCraftsAssistedByTransmutation > s.EssenceTransmutations)
            throw new InvalidOperationException($"Floor {level}: Assisted crafts exceed transmutation operations.");

        // Ingredient loot
        if (s.MonstersLootedForIngredients > s.MonstersDefeated)
            throw new InvalidOperationException($"Floor {level}: More monsters looted than defeated.");

        // Combat observations
        if (s.EncountersWithWeaponRune > s.Encounters || s.EncountersWithArmorRune > s.Encounters)
            throw new InvalidOperationException($"Floor {level}: Rune-equipped encounters exceed total encounters.");

        if (s.WeaponRuneObservations != s.EncountersWithWeaponRune)
            throw new InvalidOperationException($"Floor {level}: Weapon rune observations do not reconcile.");

        if (s.WeaponRuneObservations > s.WeaponObservations)
            throw new InvalidOperationException(
                $"Floor {level}: Rune observations exceed equipped weapon observations.");

        if (s.ArmorRuneObservations < s.EncountersWithArmorRune)
            throw new InvalidOperationException($"Floor {level}: Armor rune observations do not reconcile.");

        if (s.ElementalDamageDealt < 0 || s.ElementalDamageDealt > s.DamageDealt)
            throw new InvalidOperationException($"Floor {level}: Invalid elemental damage total.");

        // Rune equipment and losses
        if (s.RunesReplaced > s.WeaponRunesEquipped + s.ArmorRunesEquipped)
            throw new InvalidOperationException($"Floor {level}: Rune replacements exceed equipment operations.");

        if (s.RunedWeaponsBroken > s.WeaponBreaks || s.RunedArmorBroken > s.ArmorBreaks)
            throw new InvalidOperationException($"Floor {level}: Runed equipment breakages exceed total breakages.");

        // Ownership
        if (s.PlayersWithWeaponRune > s.Reached || s.PlayersWithArmorRune > s.Reached)
            throw new InvalidOperationException($"Floor {level}: Rune owners exceed campaigns reaching the floor.");

        if (s.PlayersWithBothRuneTypes > Math.Min(s.PlayersWithWeaponRune, s.PlayersWithArmorRune))
            throw new InvalidOperationException(
                $"Floor {level}: Dual rune ownership exceeds individual rune ownership.");

        if (s.PlayersWithWeaponRune + s.PlayersWithArmorRune - s.PlayersWithBothRuneTypes > s.Reached)
            throw new InvalidOperationException($"Floor {level}: Rune ownership totals do not reconcile.");

        // Inventory quantities
        if (s.StartingRuneQuantity < 0 || s.EndingRuneQuantity < 0)
            throw new InvalidOperationException($"Floor {level}: Invalid rune inventory quantity.");

        if (s.StartingIngredientQuantity < 0 || s.EndingIngredientQuantity < 0)
            throw new InvalidOperationException($"Floor {level}: Invalid ingredient inventory quantity.");

        if (s.EndingUnequippedRuneQuantity < 0 || s.EndingUnequippedRuneQuantity > s.EndingRuneQuantity)
            throw new InvalidOperationException($"Floor {level}: Invalid unequipped rune quantity.");

        // Rune conservation
        var expectedRunes = s.StartingRuneQuantity + s.StarterRunesGifted + s.RunesCrafted
                            - 2L * s.RunesFused - s.RunesReplaced - s.RunesSold;

        if (expectedRunes != s.EndingRuneQuantity)
            throw new InvalidOperationException(
                $"Floor {level}: Rune inventory does not reconcile. Expected={expectedRunes}, Actual={s.EndingRuneQuantity}.");

        // Ingredient conservation
        var expectedIngredients = s.StartingIngredientQuantity + s.IngredientsGifted + s.IngredientsLooted
                                  - s.IngredientsConsumed - 4L * s.EssenceTransmutations;

        if (expectedIngredients != s.EndingIngredientQuantity)
            throw new InvalidOperationException(
                $"Floor {level}: Ingredient inventory does not reconcile. Expected={expectedIngredients}, Actual={s.EndingIngredientQuantity}.");
    }

    private static void ValidateCombatStats(CombatEnduranceStats s, int level)
    {
        try
        {
            s.ValidateCombatAccounting();
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException($"Floor {level}: Combat accounting failed.", ex);
        }

        var combatDeaths = s.Deaths - s.OutOfCombatDeaths;

        if (s.OutgoingDoT.LethalTicks > s.MonstersDefeated)
            throw new InvalidOperationException($"Floor {level}: DoT kills exceed defeated monsters.");

        if (s.IncomingDoT.LethalTicks > combatDeaths)
            throw new InvalidOperationException($"Floor {level}: Lethal incoming DoT ticks exceed combat deaths.");

        if (s.TotalElementalDamageDealt > s.TotalDamageDealt)
            throw new InvalidOperationException($"Floor {level}: Elemental damage exceeds total recorded damage.");

        if (s.AttributedPlayerDeaths + s.UnattributedPlayerDeaths != combatDeaths)
            throw new InvalidOperationException($"Floor {level}: Combat death attribution does not reconcile.");

        if (s.OneRoundVictories < 0 || s.OneRoundVictories > s.WonEncounters ||
            s.DamageFreeVictories < 0 || s.DamageFreeVictories > s.WonEncounters)
        {
            throw new InvalidOperationException($"Floor {level}: Combat victory observations do not reconcile.");
        }

        if (s.OneHitKills < 0 || s.OneHitKills > s.DirectHitKills ||
            s.DirectHitKills < 0 || s.DotKills < 0 ||
            (long)s.DirectHitKills + s.DotKills > s.DiagnosticMonstersKilled)
        {
            throw new InvalidOperationException($"Floor {level}: Combat kill observations do not reconcile.");
        }

        if (s.DiagnosticMonstersKilled < 0 || s.DiagnosticMonstersKilled > s.MonstersDefeated)
            throw new InvalidOperationException($"Floor {level}: Diagnostic monster defeats do not reconcile.");

        if (s.MonstersDefeatedBeforeFirstAction < 0 ||
            s.MonstersDefeatedBeforeFirstAction > s.DiagnosticMonstersKilled)
        {
            throw new InvalidOperationException($"Floor {level}: Invalid monsters defeated before first action count.");
        }

        if (s.EnemyTurnsPreventedByDefeat !=
            (long)s.ScheduledEnemyTurnsSkipped + s.EnemyActionsPreventedByDefeat)
        {
            throw new InvalidOperationException($"Floor {level}: Prevented enemy turns do not reconcile.");
        }
    }

    private static void ValidateRecoveryStats(CombatEnduranceStats s, int level)
    {
        try
        {
            s.ValidateHealing();
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidOperationException($"Floor {level}: Invalid healing accounting.", ex);
        }

        long[] quantities =
        [
            s.HealthRestoredByResting,
            s.DurabilityRestored,
            s.RepairPowerWasted,
            s.ResourceRestored,
            s.ResourcePowerWasted,
            s.HealthLost
        ];

        if (quantities.Any(n => n < 0))
            throw new InvalidOperationException($"Floor {level}: Negative recovery statistics.");

        if (s.RepairUses < 0 || s.ResourceUses < 0)
            throw new InvalidOperationException($"Floor {level}: Negative consumable usage counts.");

        if (s.RepairUses == 0 && (s.DurabilityRestored != 0 || s.RepairPowerWasted != 0))
            throw new InvalidOperationException($"Floor {level}: Repair restoration recorded without consumable use.");

        if (s.ResourceUses == 0 && (s.ResourceRestored != 0 || s.ResourcePowerWasted != 0))
            throw new InvalidOperationException(
                $"Floor {level}: Resource restoration recorded without consumable use.");
    }

    private static void ValidateBossPreparationStats(CombatEnduranceStats s, int level)
    {
        var results = s.BossPreparationResults;

        if (results.Count != s.BossAttempts)
            throw new InvalidOperationException(
                $"Floor {level}: Boss preparation count does not reconcile. Expected={s.BossAttempts}, Actual={results.Count}.");

        if (results.Any(r => !Enum.IsDefined(r.Outcome)))
            throw new InvalidOperationException($"Floor {level}: Invalid boss preparation outcome.");

        var victories = results.Count(r => r.Outcome == EncounterOutcome.Victory);
        var deaths = results.Count(r => r.Outcome == EncounterOutcome.Death);
        var stalls = results.Count(r => r.Outcome.IsStall());
        var timeouts = results.Count(r => r.Outcome == EncounterOutcome.Timeout);

        if (victories != s.BossWins)
            throw new InvalidOperationException(
                $"Floor {level}: Boss preparation victories do not reconcile. Expected={s.BossWins}, Actual={victories}.");

        if (deaths > s.Deaths - s.OutOfCombatDeaths)
            throw new InvalidOperationException($"Floor {level}: Boss preparation deaths exceed total combat deaths.");

        if (stalls > s.Stalls)
            throw new InvalidOperationException($"Floor {level}: Boss preparation stalls exceed total stalls.");

        if (timeouts > s.Timeouts)
            throw new InvalidOperationException($"Floor {level}: Boss preparation timeouts exceed total timeouts.");

        if (victories + deaths + stalls + timeouts != results.Count)
            throw new InvalidOperationException($"Floor {level}: Boss preparation outcomes do not reconcile.");

        if (results.Distinct(ReferenceEqualityComparer.Instance).Count() != results.Count)
            throw new InvalidOperationException($"Floor {level}: Duplicate boss preparation result references.");

        foreach (var result in results)
        {
            var entry = result.Entry;
            var player = entry.Player;
            var boss = entry.Boss;
            var skills = entry.Skills;

            var context = $"Floor {level}, {player.Archetype}, boss {boss.Name}";

            try
            {
                result.Validate();
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException($"{context}: Invalid boss preparation result.", ex);
            }

            // Player entry state
            if (player.Level != level)
                throw new InvalidOperationException($"{context}: Player level does not match the diagnostic floor.");

            if (player.MaxHealth <= 0 || player.CurrentHealth <= 0 || player.CurrentHealth > player.MaxHealth)
                throw new InvalidOperationException($"{context}: Invalid player health at boss entry.");

            if (player.MaxResource < 0 || player.CurrentResource < 0 || player.CurrentResource > player.MaxResource)
                throw new InvalidOperationException($"{context}: Invalid player resource at boss entry.");

            if (player.CurrentResource != player.MaxResource)
                throw new InvalidOperationException(
                    $"{context}: Player resource was not fully restored before boss entry.");

            if (player.Gold < 0)
                throw new InvalidOperationException($"{context}: Negative gold at boss entry.");

            if (player.DodgeChance is < 0M or > 1M)
                throw new InvalidOperationException($"{context}: Invalid player dodge chance.");

            if (player.Attack < 0M || player.Magic < 0M || player.Defense < 0M ||
                player.Resistance < 0M || player.Speed < 0M)
            {
                throw new InvalidOperationException($"{context}: Negative player combat statistics.");
            }

            if (player.ActiveEffectCount < 0)
                throw new InvalidOperationException($"{context}: Negative active effect count.");

            // Boss entry state
            if (boss.Level != level)
                throw new InvalidOperationException($"{context}: Boss level does not match the diagnostic floor.");

            if (boss.MaxHealth <= 0 || boss.CurrentHealth <= 0 || boss.CurrentHealth > boss.MaxHealth)
                throw new InvalidOperationException($"{context}: Invalid boss health at encounter entry.");

            if (boss.AttackPower < 0M || boss.Defense < 0M ||
                boss.Resistance < 0M || boss.Speed < 0M ||
                boss.ElementalPower < 0)
            {
                throw new InvalidOperationException($"{context}: Negative boss combat statistics.");
            }

            if (boss.CurrentPhase != 1)
                throw new InvalidOperationException($"{context}: Boss encounter did not start in phase one.");

            // Threat assessment
            if (entry.Threat.EstimatedIncomingDamage < 0 || entry.Threat.DesiredHealth < 0)
                throw new InvalidOperationException($"{context}: Negative threat assessment quantities.");

            // Skill readiness
            if (skills.EligibleSkills < 0 || skills.ReadySkills < 0 || skills.SkillsOnCooldown < 0 ||
                skills.UnaffordableSkills < 0 || skills.EligibleUltimates < 0 || skills.ReadyUltimates < 0)
                throw new InvalidOperationException($"{context}: Negative skill readiness counts.");

            if (skills.EligibleSkills != skills.ReadySkills + skills.SkillsOnCooldown + skills.UnaffordableSkills)
                throw new InvalidOperationException($"{context}: Eligible skill classifications do not reconcile.");

            if (skills.EligibleUltimates > skills.EligibleSkills)
                throw new InvalidOperationException($"{context}: Eligible ultimates exceed eligible skills.");

            if (skills.ReadyUltimates > skills.EligibleUltimates || skills.ReadyUltimates > skills.ReadySkills)
                throw new InvalidOperationException($"{context}: Ready ultimate counts do not reconcile.");

            // Equipment observations
            if (entry.Armor.Select(a => a.ArmorType).Distinct().Count() != entry.Armor.Count)
                throw new InvalidOperationException($"{context}: Duplicate equipped armor slot observations.");

            if (entry.Weapon is { } weapon)
            {
                if (weapon.RequiredLevel <= 0 || weapon.AttackPower < 0 || weapon.Durability < 0 ||
                    weapon.EquipmentScore < 0)
                    throw new InvalidOperationException($"{context}: Invalid equipped weapon observation.");

                ValidateRune(weapon.Rune, context);
            }

            foreach (var armor in entry.Armor)
            {
                if (armor.RequiredLevel <= 0 || armor.Defense < 0 || armor.Resistance < 0 || armor.Durability < 0 ||
                    armor.EquipmentScore < 0)
                    throw new InvalidOperationException($"{context}: Invalid equipped armor observation.");

                ValidateRune(armor.Rune, context);
            }

            // Health supply observations
            Require(entry.HealthSupplies.MaxHealth == player.MaxHealth, context,
                "Entry health supply maximum health does not reconcile with player snapshot.");

            ValidateHealthSupplySnapshot(entry.HealthSupplies, context, "entry");
            ValidateHealthSupplySnapshot(result.ExitHealthSupplies, context, "exit");

            if (entry.HealthSupplies.HighestEffectivePower > player.MaxHealth)
                throw new InvalidOperationException(
                    $"{context}: Effective healing exceeds maximum player health at entry.");

            Require(result.EndingPlayerHealth <= result.ExitHealthSupplies.MaxHealth, context,
                "Ending player health exceeds maximum health at exit.");

            // Health consumable conservation
            var expectedCharges = entry.HealthSupplies.Charges - result.HealthChargesConsumed;

            if (expectedCharges != result.ExitHealthSupplies.Charges)
                throw new InvalidOperationException(
                    $"{context}: Boss encounter health charges do not reconcile. Expected={expectedCharges}, Actual={result.ExitHealthSupplies.Charges}.");

            var expectedPower = entry.HealthSupplies.PotentialPower - result.HealthPowerConsumed;

            if (expectedPower != result.ExitHealthSupplies.PotentialPower)
                throw new InvalidOperationException(
                    $"{context}: Boss encounter healing potential does not reconcile. Expected={expectedPower}, Actual={result.ExitHealthSupplies.PotentialPower}.");

            if (result.ExitHealthSupplies.ItemCount > entry.HealthSupplies.ItemCount)
                throw new InvalidOperationException($"{context}: Health consumable items increased during combat.");

            if (result.ExitHealthSupplies.HighestPower > entry.HealthSupplies.HighestPower)
                throw new InvalidOperationException($"{context}: Raw health consumable power increased during combat.");

            // Ending state and outcome
            if (result.EndingPlayerHealth < 0 || result.EndingBossHealth < 0)
                throw new InvalidOperationException($"{context}: Negative ending health.");

            if (result.Outcome == EncounterOutcome.Victory && result.EndingBossHealth != 0)
                throw new InvalidOperationException($"{context}: Boss victory recorded with a living boss.");

            if (result is { Outcome: EncounterOutcome.Victory, EndingPlayerHealth: <= 0 })
                throw new InvalidOperationException($"{context}: Boss victory recorded with a defeated player.");

            if (result.Outcome == EncounterOutcome.Death && result.EndingPlayerHealth != 0)
                throw new InvalidOperationException(
                    $"{context}: Boss death outcome recorded with positive player health.");
        }

        // Boss-specific observations must be subsets of floor-wide recovery statistics.
        if (results.Sum(r => (long)r.HealthChargesConsumed) > s.HealthUses)
            throw new InvalidOperationException(
                $"Floor {level}: Boss encounter health charges exceed floor-wide usage.");

        if (results.Sum(r => r.HealthRestoredByConsumables) > s.HealthRestoredByConsumables)
            throw new InvalidOperationException(
                $"Floor {level}: Boss encounter healing exceeds floor-wide consumable healing.");

        if (results.Sum(r => r.HealthPowerWasted) > s.HealthPowerWasted)
            throw new InvalidOperationException(
                $"Floor {level}: Boss encounter wasted healing exceeds floor-wide waste.");

        if (results.Sum(r => r.HealthPowerPreventedByEffects) > s.HealthPowerPreventedByEffects)
            throw new InvalidOperationException(
                $"Floor {level}: Boss encounter prevented healing exceeds floor-wide prevented healing.");

        if (results.Sum(r => r.HealthPowerLostToOverhealing) > s.HealthPowerLostToOverhealing)
            throw new InvalidOperationException(
                $"Floor {level}: Boss encounter overhealing exceeds floor-wide overhealing.");

        if (results.Sum(r => r.HealthPowerRequested) > s.HealthPowerRequested)
            throw new InvalidOperationException(
                $"Floor {level}: Boss encounter requested healing exceeds floor-wide requested healing.");


        static void ValidateRune(RunePreparationSnapshot? rune, string context)
        {
            if (rune == null) return;

            if (rune.Tier is < 1 or > 3 || rune.EffectivePower < 0)
                throw new InvalidOperationException($"{context}: Invalid equipped rune observation.");
        }
    }

    private static void ValidateHealthPurchasingStats(CombatEnduranceStats s, int level,
        EquipmentProgressionPolicy progressionPolicy)
    {
        if (s.HealthPurchases < 0 || s.HealthSupplyUpgrades < 0 || s.HealthConsumablesSold < 0 ||
            s.HealthReplacementFailures < 0 || s.HealthChargesSold < 0 ||
            s.HealthPotentialPowerSold < 0 || s.HealthConsumableSaleRevenue < 0)
            throw new InvalidOperationException($"Floor {level}: Negative health purchasing statistics.");

        if (s.HealthSupplyUpgrades > s.HealthPurchases)
            throw new InvalidOperationException($"Floor {level}: Health supply upgrades exceed health purchases.");

        if (s.HealthConsumablesSold > s.HealthSupplyUpgrades)
            throw new InvalidOperationException(
                $"Floor {level}: Successful health replacements exceed health supply upgrades.");

        if (s.HealthReplacementFailures > s.RejectedPurchases)
            throw new InvalidOperationException(
                $"Floor {level}: Failed health replacements exceed rejected purchases.");

        if (s.HealthConsumableSaleRevenue > s.SaleRevenue)
            throw new InvalidOperationException(
                $"Floor {level}: Health consumable sale revenue exceeds total sale revenue.");

        if (s.HealthChargesSold < s.HealthConsumablesSold)
            throw new InvalidOperationException($"Floor {level}: Sold health consumable charges do not reconcile.");

        if (s.HealthPotentialPowerSold < s.HealthChargesSold)
            throw new InvalidOperationException(
                $"Floor {level}: Sold health consumable healing potential does not reconcile.");

        if (s.HealthConsumablesSold == 0 &&
            (s.HealthChargesSold != 0 || s.HealthPotentialPowerSold != 0 || s.HealthConsumableSaleRevenue != 0))
            throw new InvalidOperationException(
                $"Floor {level}: Health consumable sale statistics recorded without sales.");

        if (progressionPolicy == EquipmentProgressionPolicy.Benchmark &&
            (s.HealthSupplyUpgrades != 0 || s.HealthConsumablesSold != 0 ||
             s.HealthReplacementFailures != 0 || s.HealthChargesSold != 0 ||
             s.HealthPotentialPowerSold != 0 || s.HealthConsumableSaleRevenue != 0))
            throw new InvalidOperationException(
                $"Floor {level}: Adaptive health purchasing statistics recorded during Benchmark progression.");
    }

    private static void ValidateRepairSupplyObservations(CombatEnduranceStats s, int level)
    {
        long[] quantities =
        [
            s.RepairSupplyObservations, s.AdequateRepairReserveObservations,
            s.EncountersWithoutRepairSupplies, s.EncountersWithInsufficientRepairReserve,
            s.EncountersWithCriticalEquipment, s.EncountersWithBrokenEquipment,
            s.ObservedRepairCharges, s.ObservedRepairPotentialPower, s.ObservedRepairUsefulPotentialPower,
            s.ObservedRepairTargetReservePower, s.ObservedRepairTargetCharges,
            s.ObservedRepairReserveShortfall, s.ObservedRepairChargeShortfall,
            s.EncountersWithoutUsableWeapon, s.EncountersWithCompatibleBackup,
            s.EncountersWithoutWeaponOrBackup, s.EncountersWithAdequateRepairButNoWeapon,
            s.EncountersWithEmergencyRepairShortage, s.EncountersWithBrokenEquippedEquipment,
            s.ObservedEmergencyRepairShortfall, s.ObservedCompatibleBackupCount,
            s.ObservedBrokenInventoryEquipmentCount, s.ObservedBrokenEquippedEquipmentCount
        ];
        var context = $"Floor {level}";
        Require(quantities.All(n => n >= 0), context, "Negative repair reserve observations.");
        Require(s.RepairSupplyObservations == s.Encounters, context,
            "Repair supply observation count does not reconcile.");
        Require(
            (long)s.AdequateRepairReserveObservations + s.EncountersWithInsufficientRepairReserve ==
            s.RepairSupplyObservations,
            context, "Repair reserve classifications do not reconcile.");
        Require(s.EncountersWithoutRepairSupplies <= s.RepairSupplyObservations &&
                s.EncountersWithCriticalEquipment <= s.RepairSupplyObservations &&
                s.EncountersWithBrokenEquipment <= s.RepairSupplyObservations,
            context, "Repair encounter classifications exceed observations.");
        Require(s.ObservedRepairCharges >= s.RepairSupplyObservations - s.EncountersWithoutRepairSupplies,
            context, "Observed repair charges do not reconcile with supply availability.");
        Require(
            s.ObservedRepairUsefulPotentialPower >= s.ObservedRepairCharges &&
            s.ObservedRepairUsefulPotentialPower <= s.ObservedRepairPotentialPower,
            context, "Invalid observed repair restoration capacity.");
        Require(
            s.ObservedRepairReserveShortfall <= s.ObservedRepairTargetReservePower &&
            s.ObservedRepairChargeShortfall <= s.ObservedRepairTargetCharges,
            context, "Repair shortfalls exceed reserve targets.");
        Require(s.ObservedRepairReserveShortfall >=
                Math.Max(0L, s.ObservedRepairTargetReservePower - s.ObservedRepairUsefulPotentialPower) &&
                s.ObservedRepairChargeShortfall >=
                Math.Max(0L, s.ObservedRepairTargetCharges - s.ObservedRepairCharges),
            context, "Observed repair shortfalls are below the aggregate minimum.");
        Require(
            (s.EncountersWithInsufficientRepairReserve == 0) ==
            (s.ObservedRepairReserveShortfall == 0 && s.ObservedRepairChargeShortfall == 0),
            context, "Repair shortfalls do not reconcile with reserve classifications.");
        Require(
            s.ObservedRepairReserveShortfall + s.ObservedRepairChargeShortfall >=
            s.EncountersWithInsufficientRepairReserve,
            context, "Too little recorded shortfall for insufficient reserve observations.");
        var samples = s.RepairSupplyObservations;
        Require(s.EncountersWithoutUsableWeapon <= samples && s.EncountersWithCompatibleBackup <= samples &&
                s.EncountersWithoutWeaponOrBackup <= s.EncountersWithoutUsableWeapon &&
                s.EncountersWithoutWeaponOrBackup <= samples - s.EncountersWithCompatibleBackup &&
                s.EncountersWithoutWeaponOrBackup >=
                Math.Max(0, s.EncountersWithoutUsableWeapon - s.EncountersWithCompatibleBackup) &&
                s.EncountersWithAdequateRepairButNoWeapon <= Math.Min(s.EncountersWithoutUsableWeapon,
                    s.AdequateRepairReserveObservations) &&
                s.EncountersWithEmergencyRepairShortage <= s.EncountersWithCriticalEquipment &&
                s.EncountersWithBrokenEquippedEquipment <= samples,
            context, "Invalid encounter equipment readiness classifications.");
        Require(s.ObservedEmergencyRepairShortfall >= s.EncountersWithEmergencyRepairShortage &&
                (s.ObservedEmergencyRepairShortfall == 0) == (s.EncountersWithEmergencyRepairShortage == 0) &&
                s.ObservedCompatibleBackupCount >= s.EncountersWithCompatibleBackup &&
                (s.ObservedCompatibleBackupCount == 0) == (s.EncountersWithCompatibleBackup == 0) &&
                s.ObservedBrokenInventoryEquipmentCount >= s.EncountersWithBrokenEquipment &&
                (s.ObservedBrokenInventoryEquipmentCount == 0) == (s.EncountersWithBrokenEquipment == 0) &&
                s.ObservedBrokenEquippedEquipmentCount >= s.EncountersWithBrokenEquippedEquipment &&
                (s.ObservedBrokenEquippedEquipmentCount == 0) == (s.EncountersWithBrokenEquippedEquipment == 0),
            context, "Equipment readiness quantities do not reconcile with encounter observations.");
        if (s.RepairSupplyObservations == 0)
            Require(quantities.All(n => n == 0), context, "Repair reserve quantities recorded without observations.");
    }

    private static void ValidateRepairPurchasingStats(CombatEnduranceStats s, int level,
        EquipmentProgressionPolicy progressionPolicy)
    {
        var context = $"Floor {level}";
        long[] adaptiveQuantities =
        [
            s.RepairSupplyUpgrades, s.RepairConsumablesSold, s.RepairReplacementFailures,
            s.RepairChargesSold, s.RepairPotentialPowerSold, s.RepairUsefulPotentialPowerSold,
            s.RepairSupplyPurchaseAttempts, s.RepairSupplyPurchaseFailures, s.RepairSupplyUnaffordable,
            s.RepairSupplyCapacityRejected, s.RepairSupplyNoUsefulOffers, s.RepairSupplyReserveSatisfied,
            s.RepairPolicyBlockedOffers, s.RepairChargeCapBlockedOffers, s.RepairEmergencyHealthBlockedOffers,
            s.RepairPaidReplacementBlockedOffers, s.RepairQualityOffersDeferred, s.HealthQualityOffersDeferred,
            s.RepairPolicyBlockedExitVisits
        ];
        Require(s.RepairPurchases >= 0 && s.RepairConsumableSaleRevenue >= 0 && adaptiveQuantities.All(n => n >= 0),
            context, "Negative repair purchasing statistics.");
        Require(s.RepairSupplyUpgrades == s.RepairConsumablesSold && s.RepairSupplyUpgrades <= s.RepairPurchases,
            context, "Successful repair replacements do not reconcile.");
        Require(
            s.RepairReplacementFailures <= s.RepairSupplyPurchaseFailures &&
            s.RepairSupplyPurchaseFailures <= s.RepairSupplyPurchaseAttempts,
            context, "Repair purchase failure counts do not reconcile.");
        Require(s.RepairReplacementFailures <= s.RejectedPurchases, context,
            "Repair replacement failures exceed rejected purchases.");
        Require(s.RepairChargesSold >= s.RepairConsumablesSold &&
                s.RepairUsefulPotentialPowerSold >= s.RepairChargesSold &&
                s.RepairUsefulPotentialPowerSold <= s.RepairPotentialPowerSold,
            context, "Sold repair consumable capacity does not reconcile.");
        Require(s.RepairConsumableSaleRevenue + s.HealthConsumableSaleRevenue <= s.SaleRevenue,
            context, "Combined consumable sale revenue exceeds total sale revenue.");
        if (s.RepairConsumablesSold == 0)
            Require(
                s.RepairChargesSold == 0 && s.RepairPotentialPowerSold == 0 && s.RepairUsefulPotentialPowerSold == 0 &&
                s.RepairConsumableSaleRevenue == 0,
                context, "Repair sale quantities recorded without sales.");

        if (progressionPolicy == EquipmentProgressionPolicy.Benchmark)
        {
            Require(adaptiveQuantities.All(n => n == 0) && s.RepairConsumableSaleRevenue == 0,
                context, "Adaptive repair purchasing statistics recorded during Benchmark progression.");
            return;
        }

        long[] policyReasons =
        [
            s.RepairChargeCapBlockedOffers, s.RepairEmergencyHealthBlockedOffers,
            s.RepairPaidReplacementBlockedOffers, s.RepairQualityOffersDeferred
        ];
        Require(policyReasons.All(n => n <= s.RepairPolicyBlockedOffers) &&
                policyReasons.Sum() >= s.RepairPolicyBlockedOffers &&
                s.RepairPolicyBlockedExitVisits <= s.MerchantVisits,
            context, "Adaptive repair purchase restriction accounting does not reconcile.");
        Require((long)s.RepairPurchases + s.RepairSupplyPurchaseFailures == s.RepairSupplyPurchaseAttempts,
            context, "Adaptive repair purchase attempts do not reconcile.");
        // Budget and capacity may overlap; no useful offers and satisfied reserves are mutually exclusive with both.
        var classifiedVisits = (long)s.RepairSupplyReserveSatisfied + s.RepairSupplyNoUsefulOffers;
        Require(
            classifiedVisits + Math.Max(s.RepairSupplyUnaffordable, s.RepairSupplyCapacityRejected) <= s.MerchantVisits,
            context, "Repair shortage classifications exceed merchant visits.");
    }

    private static void ValidateMerchantReadiness(CombatEnduranceStats s, int level,
        EquipmentProgressionPolicy progressionPolicy)
    {
        var context = $"Floor {level}";
        var entry = s.MerchantEntryReadiness;
        var exit = s.MerchantExitReadiness;
        // Both zero is supported until the merchant call sites are wired. Once enabled,
        // require exactly one sample at each stage per visit, never partially recorded data.
        var expectedSamples = progressionPolicy == EquipmentProgressionPolicy.Adaptive ? s.MerchantVisits : 0;

        Require(entry.Samples == expectedSamples && exit.Samples == expectedSamples,
            context, "Merchant readiness samples do not reconcile with visits.");
        if (progressionPolicy == EquipmentProgressionPolicy.Benchmark)
            Require(entry.Samples == 0 && exit.Samples == 0, context,
                "Adaptive merchant readiness recorded in Benchmark.");

        ValidateStage(entry, "entry");
        ValidateStage(exit, "exit");

        void ValidateStage(EquipmentReadinessObservations o, string stage)
        {
            var label = $"{context}, merchant readiness {stage}";
            long[] quantities =
            [
                o.Samples, o.ForecastSamples, o.MissingWeapon, o.WithBackup, o.MissingWeaponAndBackup,
                o.ReadinessGaps, o.WearShortfallObservations, o.PrimaryDurability, o.BackupDurability,
                o.CompatibleBackupCount, o.TargetBasicAttackCapacity, o.UncoveredBasicAttacks,
                o.PotentialSingleChargeRepair, o.VacantArmorSlots, o.CriticalArmorCount, o.BrokenInventoryCount
            ];
            Require(quantities.All(n => n >= 0), label, "Negative readiness quantities.");
            Require(o.ForecastSamples <= o.Samples && o.MissingWeapon <= o.Samples && o.WithBackup <= o.Samples &&
                    o.MissingWeaponAndBackup <= Math.Min(o.MissingWeapon, o.Samples - o.WithBackup) &&
                    o.MissingWeaponAndBackup >= Math.Max(0L, o.MissingWeapon - o.WithBackup) &&
                    o.ReadinessGaps <= o.Samples &&
                    o.ReadinessGaps >= Math.Max(o.MissingWeapon, o.WearShortfallObservations) &&
                    o.ReadinessGaps <= o.MissingWeapon + o.WearShortfallObservations,
                label, "Invalid readiness classifications.");
            Require(o.TargetBasicAttackCapacity >= o.Samples &&
                    o.UncoveredBasicAttacks <= o.TargetBasicAttackCapacity &&
                    o.UncoveredBasicAttacks >=
                    Math.Max(0L, o.TargetBasicAttackCapacity - o.CarriedBasicAttackCapacity) &&
                    o.UncoveredBasicAttacks >= o.WearShortfallObservations &&
                    (o.UncoveredBasicAttacks == 0) == (o.WearShortfallObservations == 0),
                label, "Invalid carried durability coverage.");
            Require(o.PrimaryDurability >= o.Samples - o.MissingWeapon &&
                    o.PrimaryDurability <= (o.Samples - o.MissingWeapon) * Item.MAX_DURABILITY &&
                    o.BackupDurability >= o.WithBackup && o.BackupDurability <= o.WithBackup * Item.MAX_DURABILITY &&
                    o.CompatibleBackupCount >= o.WithBackup && (o.CompatibleBackupCount == 0) == (o.WithBackup == 0) &&
                    o.PotentialSingleChargeRepair <= (o.Samples - o.MissingWeapon) * (Item.MAX_DURABILITY - 1),
                label, "Invalid equipment availability or repair potential.");
            if (o.Samples == 0)
                Require(quantities.All(n => n == 0), label, "Readiness totals recorded without samples.");
        }
    }

    private static void ValidateEquipmentMaintenanceStats(CombatEnduranceStats s, int level,
        EquipmentProgressionPolicy progressionPolicy)
    {
        long[] counts =
        [
            s.CriticalWeaponRepairUses, s.CriticalArmorRepairUses,
            s.PreventiveWeaponRepairUses, s.PreventiveArmorRepairUses,
            s.MaintenanceWeaponSwitches, s.MaintenanceArmorSwitches,
            s.MaintenanceWeaponSlotFills, s.MaintenanceArmorSlotFills,
            s.BackupWeaponPurchases, s.BackupWeaponRetentionVisits
        ];

        if (counts.Any(n => n < 0) || s.BackupWeaponSpend < 0)
            throw new InvalidOperationException($"Floor {level}: Negative maintenance statistics.");

        var classifiedRepairs = (long)s.CriticalWeaponRepairUses + s.CriticalArmorRepairUses +
                                s.PreventiveWeaponRepairUses + s.PreventiveArmorRepairUses;
        if (classifiedRepairs > s.RepairUses)
            throw new InvalidOperationException(
                $"Floor {level}: Maintenance repair charges exceed total repair usage.");

        if (s.BackupWeaponPurchases > s.WeaponPurchases || s.BackupWeaponPurchases > s.MerchantVisits ||
            s.BackupWeaponRetentionVisits > s.MerchantVisits)
            throw new InvalidOperationException(
                $"Floor {level}: Backup weapon activity exceeds purchase or visit totals.");

        if (s.BackupWeaponSpend > s.Equipment || (s.BackupWeaponPurchases == 0 && s.BackupWeaponSpend != 0))
            throw new InvalidOperationException($"Floor {level}: Backup weapon expenditure does not reconcile.");

        if (progressionPolicy == EquipmentProgressionPolicy.Benchmark &&
            (counts.Any(n => n != 0) || s.BackupWeaponSpend != 0))
            throw new InvalidOperationException(
                $"Floor {level}: Adaptive maintenance statistics recorded during Benchmark progression.");
    }

    private static void ValidateRepairSupplySnapshot(RepairSupplySnapshot snapshot, string context)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        long[] quantities =
        [
            snapshot.ItemCount, snapshot.Charges, snapshot.PotentialPower, snapshot.UsefulPotentialPower,
            snapshot.HighestPower, snapshot.LowestPower, snapshot.HighestUsefulPower, snapshot.RepairableEquipmentCount,
            snapshot.CriticalEquipmentCount, snapshot.BrokenEquipmentCount, snapshot.MissingDurability,
            snapshot.TargetReservePower, snapshot.TargetCharges, snapshot.BrokenEquippedEquipmentCount,
            snapshot.UsableCompatibleBackupCount, snapshot.EmergencyRepairShortfall
        ];
        Require(quantities.All(n => n >= 0), context, "Negative repair snapshot quantities.");
        Require(snapshot.CriticalEquipmentCount <= snapshot.RepairableEquipmentCount, context,
            "Critical equipment exceeds repairable equipment.");
        Require(snapshot.MissingDurability <= (long)snapshot.RepairableEquipmentCount * (Item.MAX_DURABILITY - 1),
            context, "Invalid repairable durability deficit.");
        Require(snapshot.EmergencyRepairShortfall <= snapshot.MissingDurability &&
                (snapshot.CriticalEquipmentCount > 0 || snapshot.EmergencyRepairShortfall == 0),
            context, "Emergency repair shortfall exceeds current critical repairable equipment deficits.");
        if (snapshot.RepairableEquipmentCount == 0)
            Require(snapshot.TargetReservePower == 0 && snapshot.TargetCharges == 0, context,
                "Reserve required without repairable equipment.");
        else
            Require(snapshot.TargetReservePower > 0 && snapshot.TargetCharges > 0, context,
                "Missing reserve target for repairable equipment.");

        if (snapshot.Charges == 0)
        {
            Require(snapshot.ItemCount == 0 && snapshot.PotentialPower == 0 && snapshot.UsefulPotentialPower == 0 &&
                    snapshot.HighestPower == 0 && snapshot.LowestPower == 0 && snapshot.HighestUsefulPower == 0,
                context, "Repair supply quantities recorded without usable charges.");
            return;
        }

        Require(
            snapshot.ItemCount > 0 && snapshot.ItemCount <= snapshot.Charges && snapshot.LowestPower > 0 &&
            snapshot.HighestPower >= snapshot.LowestPower,
            context, "Invalid repair supply item count or power range.");
        Require(
            snapshot.PotentialPower >= (long)snapshot.LowestPower * snapshot.Charges &&
            snapshot.PotentialPower <= (long)snapshot.HighestPower * snapshot.Charges,
            context, "Raw repair potential falls outside the recorded power range.");
        var maxUseful = Math.Min(snapshot.HighestPower, Item.MAX_DURABILITY - 1);
        var minUseful = Math.Min(snapshot.LowestPower, Item.MAX_DURABILITY - 1);
        Require(snapshot.HighestUsefulPower == maxUseful &&
                snapshot.UsefulPotentialPower >= (long)minUseful * snapshot.Charges &&
                snapshot.UsefulPotentialPower <= (long)maxUseful * snapshot.Charges &&
                snapshot.UsefulPotentialPower <= snapshot.PotentialPower,
            context, "Invalid useful repair potential.");
        if (snapshot.ItemCount == 1)
            Require(snapshot.LowestPower == snapshot.HighestPower &&
                    snapshot.PotentialPower == (long)snapshot.HighestPower * snapshot.Charges &&
                    snapshot.UsefulPotentialPower == (long)maxUseful * snapshot.Charges, context,
                "Single repair consumable quantities do not reconcile.");
    }

    private static void ValidateEncounterFailureStats(CombatEnduranceStats s, int level, int iterations)
    {
        var failures = s.EncounterFailures;
        var context = $"Floor {level}";
        Require(s.WeaponlessObservationSamples == s.Encounters &&
                s.WeaponlessEncounterEntries <= s.WeaponlessEncounters &&
                s.WeaponlessEncounters <= s.WeaponlessObservationSamples &&
                s.WeaponlessVictories <= s.WonEncounters && s.WeaponlessVictories <= s.WeaponlessEncounters &&
                s.WeaponlessStalls <= s.Stalls && s.WeaponlessStalls <= s.WeaponlessEncounters &&
                s.WeaponlessRecoveries <= s.WeaponlessGracePeriodsStarted && s.WeaponlessRounds <= s.Rounds &&
                s.WeaponlessPlayerTurns <= s.Rounds &&
                s.WeaponlessDamageSkillActivations + s.WeaponlessSupportActivations <= s.WeaponlessPlayerTurns &&
                s.LongestWeaponlessGracePeriod <= s.WeaponlessRounds &&
                failures.Count(f => f.Outcome.IsWeaponlessStall()) == s.WeaponlessStalls,
            context, "Weaponless observations do not reconcile.");
        Require(s.HealthPreparationSamples <= s.MerchantVisits && s.HealthBurstShortageVisits >= 0 &&
                s.HealthBurstCoveredVisits >= 0 && s.HealthUnsurvivableBurstVisits >= 0 &&
                s.HealthBurstShortageVisits + s.HealthBurstCoveredVisits + s.HealthUnsurvivableBurstVisits ==
                s.HealthPreparationSamples &&
                s.HealthBurstRestorationShortfall >= 0M,
            context, "Contextual health preparation observations do not reconcile.");
        Require(failures.All(f => f.IsFailure), context, "Non-failure outcome recorded in failure snapshots.");
        Require(failures.Count(f => f.Outcome == EncounterOutcome.Death) == s.Deaths - s.OutOfCombatDeaths &&
                failures.Count(f => f.Outcome.IsStall()) == s.Stalls &&
                failures.Count(f => f.Outcome == EncounterOutcome.Timeout) == s.Timeouts,
            context, "Encounter failure outcomes do not reconcile.");
        Require(failures.Select(f => f.Iteration).Distinct().Count() == failures.Count, context,
            "Multiple terminal failures recorded for the same iteration and floor.");
        foreach (var threat in Enum.GetValues<ThreatLevel>())
        {
            Require(
                failures.Count(f => f.EncounterThreat == threat && f.Outcome == EncounterOutcome.Death) ==
                s.EncounterDeaths.GetValueOrDefault(threat),
                context, $"{threat} death snapshots do not reconcile.");
            Require(
                failures.Count(f => f.EncounterThreat == threat) == s.EncounterAttempts.GetValueOrDefault(threat) -
                s.EncounterVictories.GetValueOrDefault(threat),
                context, $"{threat} failure snapshots do not reconcile with attempts and victories.");
        }

        foreach (var failure in failures)
        {
            var label = $"Floor {level}, iteration {failure.Iteration}, {failure.Outcome}";
            Require(failure.Floor == level && failure.Iteration >= 1 && failure.Iteration <= iterations, label,
                "Invalid failure identity.");
            Require(
                Enum.IsDefined(failure.CombatPolicy) && Enum.IsDefined(failure.DecisionPolicy) &&
                Enum.IsDefined(failure.EncounterThreat), label, "Invalid failure policy or threat.");
            Require(failure.Rounds >= 0 && failure.Rounds <= DiagnosticCombatSimulator.MAXIMUM_ROUNDS, label,
                "Invalid failure round count.");
            if (failure.Outcome == EncounterOutcome.Timeout)
                Require(failure.Rounds == DiagnosticCombatSimulator.MAXIMUM_ROUNDS, label,
                    "Timeout occurred before the round limit.");
            ValidateFailureState(failure.Entry, level, label + ", entry");
            ValidateFailureState(failure.Exit, level, label + ", exit");
            Require(
                failure.Entry.Player.CurrentHealth > 0 &&
                failure.Entry.Player.CurrentResource == failure.Entry.Player.MaxResource, label,
                "Invalid player entry preparation.");
            var living = failure.Entry.Monsters.Where(m => m.IsAlive).ToArray();
            Require(living.Length > 0 && living.Max(m => m.Threat) == failure.EncounterThreat, label,
                "Entry encounter threat does not reconcile.");
            Require(
                failure.Outcome == EncounterOutcome.Death
                    ? failure.Exit.Player.CurrentHealth == 0
                    : failure.Exit.Player.CurrentHealth > 0 && failure.Exit.Monsters.Any(m => m.IsAlive),
                label, "Failure outcome does not match exit state.");
            var a = failure.Activity;
            long[] activity =
            [
                a.DirectDamage, a.DamageOverTime, a.HealthLost, a.HealthRestoredByConsumables,
                a.HealthRestoredBySkills,
                a.DurabilityRestored, a.HealthChargesUsed, a.RepairChargesUsed, a.ResourceChargesUsed,
                a.WeaponBreakages,
                a.ArmorBreakages, a.WeaponlessActions, a.MonstersDefeated
            ];
            Require(activity.All(n => n >= 0), label, "Negative encounter activity delta.");
            Require(a.MonstersDefeated == living.Length - failure.Exit.Monsters.Count(m => m.IsAlive), label,
                "Encounter monster defeats do not reconcile.");
            var previousRound = 0;
            foreach (var action in failure.RecentActions)
            {
                Require(action.Round >= previousRound && action.Round <= failure.Rounds && action.PlayerHealth >= 0 &&
                        action.PlayerResource >= 0 &&
                        (action.WeaponDurability == null || action.WeaponDurability >= 0), label,
                    "Invalid recent action observation.");
                previousRound = action.Round;
            }
        }

        Require(failures.Sum(f => (long)f.Rounds) <= s.Rounds &&
                failures.Sum(f => f.Activity.DirectDamage) <= s.DamageDealt &&
                failures.Sum(f => f.Activity.DamageOverTime) <= s.OutgoingDoT.FinalDamage &&
                failures.Sum(f => f.Activity.HealthLost) <= s.HealthLost &&
                failures.Sum(f => f.Activity.HealthRestoredByConsumables) <= s.HealthRestoredByConsumables &&
                failures.Sum(f => f.Activity.HealthRestoredBySkills) <= s.HealthRestoredBySkills &&
                failures.Sum(f => f.Activity.DurabilityRestored) <= s.DurabilityRestored &&
                failures.Sum(f => (long)f.Activity.HealthChargesUsed) <= s.HealthUses &&
                failures.Sum(f => (long)f.Activity.RepairChargesUsed) <= s.RepairUses &&
                failures.Sum(f => (long)f.Activity.ResourceChargesUsed) <= s.ResourceUses &&
                failures.Sum(f => (long)f.Activity.WeaponBreakages) <= s.WeaponBreaks &&
                failures.Sum(f => (long)f.Activity.ArmorBreakages) <= s.ArmorBreaks &&
                failures.Sum(f => (long)f.Activity.WeaponlessActions) <= s.NoWeaponTurns &&
                failures.Sum(f => (long)f.Activity.MonstersDefeated) <= s.MonstersDefeated,
            context, "Failure activity exceeds floor-wide statistics.");
    }

    private static void ValidateFailureState(EncounterFailureStateSnapshot state, int level, string context)
    {
        var p = state.Player;
        Require(p.Level == level && p.MaxHealth > 0 && p.CurrentHealth >= 0 && p.CurrentHealth <= p.MaxHealth &&
                p.MaxResource >= 0 && p.CurrentResource >= 0 && p.CurrentResource <= p.MaxResource && p.Gold >= 0 &&
                p.DodgeChance >= 0M && p.DodgeChance <= 0.33M && p.ActiveEffectCount >= 0,
            context, "Invalid player snapshot.");
        Require(p.Attack >= 0M && p.Magic >= 0M && p.Defense >= 0M &&
                p.Resistance >= 0M && p.Speed >= 0M,
            context, "Negative player combat statistics.");
        Require(state.HealthSupplies.MaxHealth == p.MaxHealth, context,
            "Captured health supply maximum health does not reconcile with player snapshot.");

        ValidateHealthSupplySnapshot(state.HealthSupplies, context, "capture");
        ValidateRepairSupplySnapshot(state.RepairSupplies, context);
        Require(state.HealthSupplies.HighestEffectivePower <= p.MaxHealth, context,
            "Effective healing exceeds maximum health.");
        Require(state.Armor.Select(a => a.ArmorType).Distinct().Count() == state.Armor.Count, context,
            "Duplicate equipped armor slots.");
        if (state.Weapon is { } weapon) ValidateWeapon(weapon);
        foreach (var backup in state.BackupWeapons) ValidateWeapon(backup);
        foreach (var armor in state.Armor)
        {
            Require(
                armor.RequiredLevel > 0 && armor.Durability >= 0 && armor.Defense >= 0 && armor.Resistance >= 0 &&
                armor.EquipmentScore >= 0, context, "Invalid armor snapshot.");
            ValidateRune(armor.Rune);
        }

        var skills = state.Skills;
        Require(skills.EligibleSkills >= 0 && skills.ReadySkills >= 0 && skills.SkillsOnCooldown >= 0 &&
                skills.UnaffordableSkills >= 0 &&
                skills.EligibleUltimates >= 0 && skills.ReadyUltimates >= 0 &&
                skills.EligibleSkills ==
                (long)skills.ReadySkills + skills.SkillsOnCooldown + skills.UnaffordableSkills &&
                skills.EligibleUltimates <= skills.EligibleSkills &&
                skills.ReadyUltimates <= Math.Min(skills.EligibleUltimates, skills.ReadySkills),
            context, "Invalid skill readiness snapshot.");
        foreach (var monster in state.Monsters)
            Require(
                monster.Level == level && monster.MaxHealth > 0 && monster.CurrentHealth >= 0 &&
                monster.CurrentHealth <= monster.MaxHealth && Enum.IsDefined(monster.Threat),
                context, "Invalid monster snapshot.");

        void ValidateWeapon(WeaponPreparationSnapshot w)
        {
            Require(w.RequiredLevel > 0 && w.AttackPower >= 0 && w.Durability >= 0 && w.EquipmentScore >= 0,
                context, "Invalid weapon snapshot.");
            ValidateRune(w.Rune);
        }

        void ValidateRune(RunePreparationSnapshot? rune)
        {
            if (rune != null)
                Require(rune.Tier is >= 1 and <= 3 && rune.EffectivePower >= 0, context, "Invalid rune snapshot.");
        }
    }

    private static void Require(bool condition, string context, string message)
    {
        if (!condition) throw new InvalidOperationException($"{context}: {message}");
    }

    private static void ValidateHealthSupplySnapshot(HealthSupplySnapshot snapshot, string context, string stage)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var label = $"{context}, health supplies at {stage}";
        var maxHealth = snapshot.MaxHealth;

        Require(maxHealth > 0, label, "Invalid maximum player health.");

        long[] quantities =
        [
            snapshot.ItemCount, snapshot.Charges,
            snapshot.PotentialPower, snapshot.UsefulPotentialPower,
            snapshot.HighestPower, snapshot.LowestPower,
            snapshot.HighestUsefulPower, snapshot.HighestEffectivePower,
            snapshot.TargetCharges, snapshot.EmergencyCharges,
            snapshot.TargetPeakPower, snapshot.TargetReservePower
        ];

        Require(quantities.All(n => n >= 0), label, "Negative health supply quantities.");

        // Reserve policy targets use maximum health at snapshot capture.
        var expectedPeakPower =
            Math.Max(1, (int)Math.Ceiling(maxHealth * DiagnosticHealthSupplyHelper.TargetPeakPowerRatio));
        var expectedReservePower = Math.Max(1L,
            (long)Math.Ceiling(maxHealth * DiagnosticHealthSupplyHelper.TargetReservePowerRatio));

        Require(snapshot.TargetCharges == DiagnosticHealthSupplyHelper.TargetHealthCharges,
            label, "Invalid preferred health charge target.");

        Require(snapshot.EmergencyCharges == DiagnosticHealthSupplyHelper.EmergencyHealthCharges,
            label, "Invalid emergency health charge target.");

        Require(snapshot.EmergencyCharges > 0 && snapshot.EmergencyCharges <= snapshot.TargetCharges,
            label, "Emergency health charge target exceeds preferred target.");

        Require(snapshot.TargetPeakPower == expectedPeakPower && snapshot.TargetReservePower == expectedReservePower,
            label, $"Health reserve power targets do not reconcile with maximum health. " +
                   $"MaxHealth={maxHealth}, " +
                   $"ExpectedPeak={expectedPeakPower}, ActualPeak={snapshot.TargetPeakPower}, " +
                   $"ExpectedReserve={expectedReservePower}, ActualReserve={snapshot.TargetReservePower}.");

        // Empty inventory observations
        if (snapshot.Charges == 0)
        {
            Require(snapshot.ItemCount == 0 && snapshot.PotentialPower == 0 &&
                    snapshot.UsefulPotentialPower == 0 && snapshot.HighestPower == 0 &&
                    snapshot.LowestPower == 0 && snapshot.HighestUsefulPower == 0 &&
                    snapshot.HighestEffectivePower == 0,
                label, "Health supply quantities recorded without usable charges.");

            return;
        }

        // Inventory and raw healing power
        Require(snapshot.ItemCount > 0 && snapshot.ItemCount <= snapshot.Charges,
            label, "Invalid health consumable item count.");

        Require(snapshot.LowestPower > 0 && snapshot.HighestPower >= snapshot.LowestPower,
            label, "Invalid health consumable power range.");

        var minimumPotential = (long)snapshot.LowestPower * snapshot.Charges;
        var maximumPotential = (long)snapshot.HighestPower * snapshot.Charges;

        Require(snapshot.PotentialPower >= minimumPotential && snapshot.PotentialPower <= maximumPotential,
            label, "Raw healing potential falls outside the recorded power range.");

        // Useful healing power ignores temporary healing reduction effects.
        var minimumUseful = Math.Min(snapshot.LowestPower, maxHealth);
        var maximumUseful = Math.Min(snapshot.HighestPower, maxHealth);

        Require(snapshot.HighestUsefulPower == maximumUseful,
            label, "Highest useful healing power does not reconcile.");

        Require(snapshot.UsefulPotentialPower >= (long)minimumUseful * snapshot.Charges &&
                snapshot.UsefulPotentialPower <= (long)maximumUseful * snapshot.Charges &&
                snapshot.UsefulPotentialPower <= snapshot.PotentialPower,
            label, "Invalid useful healing potential.");

        // Effective healing accounts for active healing reduction effects.
        Require(snapshot.HighestEffectivePower <= snapshot.HighestUsefulPower,
            label, "Effective healing exceeds useful healing power.");

        // Exact reconciliation is possible for a single consumable.
        if (snapshot.ItemCount == 1)
        {
            Require(snapshot.LowestPower == snapshot.HighestPower &&
                    snapshot.PotentialPower == maximumPotential &&
                    snapshot.UsefulPotentialPower == (long)maximumUseful * snapshot.Charges,
                label, "Single health consumable quantities do not reconcile.");
        }
    }

    private static void ValidateHealthSupplyObservations(CombatEnduranceStats s, int level,
        EquipmentProgressionPolicy progressionPolicy)
    {
        var context = $"Floor {level}";

        long[] quantities =
        [
            s.HealthSupplyMerchantObservations,
            s.HealthSupplyReserveSatisfied,
            s.HealthSupplyEmergencyShortages,

            s.MerchantObservedHealthCharges,
            s.MerchantObservedHealthTargetCharges,
            s.MerchantObservedHealthChargeShortfall,

            s.MerchantObservedHealthPeakPower,
            s.MerchantObservedHealthTargetPeakPower,
            s.MerchantObservedHealthPeakShortfall,

            s.MerchantObservedHealthUsefulPotentialPower,
            s.MerchantObservedHealthTargetReservePower,
            s.MerchantObservedHealthReserveShortfall
        ];

        Require(quantities.All(n => n >= 0), context, "Negative health reserve observations.");

        if (progressionPolicy == EquipmentProgressionPolicy.Benchmark)
        {
            Require(quantities.All(n => n == 0), context,
                "Adaptive health reserve observations recorded during Benchmark progression.");

            return;
        }

        var observations = (long)s.HealthSupplyMerchantObservations;
        var insufficient = observations - s.HealthSupplyReserveSatisfied;

        Require(observations <= s.MerchantVisits,
            context, "Health reserve observations exceed merchant visits.");

        Require(s.HealthSupplyReserveSatisfied <= observations &&
                s.HealthSupplyEmergencyShortages <= observations,
            context, "Health reserve classifications exceed observations.");

        // Every emergency shortage must also be an insufficient reserve.
        Require(s.HealthSupplyEmergencyShortages <= insufficient,
            context, "Emergency health shortages exceed insufficient reserve observations.");

        if (observations == 0)
        {
            Require(quantities.All(n => n == 0), context,
                "Health reserve quantities recorded without observations.");

            return;
        }

        // Fixed charge targets must reconcile exactly.
        Require(
            s.MerchantObservedHealthTargetCharges == observations * DiagnosticHealthSupplyHelper.TargetHealthCharges,
            context, "Observed health charge targets do not reconcile.");

        Require(s.MerchantObservedHealthTargetPeakPower >= observations &&
                s.MerchantObservedHealthTargetReservePower >= observations,
            context, "Missing health reserve power targets.");

        // Every usable charge contributes at least one point of useful healing.
        Require(s.MerchantObservedHealthUsefulPotentialPower >= s.MerchantObservedHealthCharges &&
                s.MerchantObservedHealthUsefulPotentialPower >= s.MerchantObservedHealthPeakPower,
            context, "Invalid observed useful healing potential.");

        // Shortfalls cannot exceed their respective targets.
        Require(s.MerchantObservedHealthChargeShortfall <= s.MerchantObservedHealthTargetCharges &&
                s.MerchantObservedHealthPeakShortfall <= s.MerchantObservedHealthTargetPeakPower &&
                s.MerchantObservedHealthReserveShortfall <= s.MerchantObservedHealthTargetReservePower,
            context, "Health reserve shortfalls exceed reserve targets.");

        // Pooled shortfalls cannot be below the difference between pooled totals.
        Require(s.MerchantObservedHealthChargeShortfall >=
                Math.Max(0L, s.MerchantObservedHealthTargetCharges - s.MerchantObservedHealthCharges) &&
                s.MerchantObservedHealthPeakShortfall >=
                Math.Max(0L, s.MerchantObservedHealthTargetPeakPower - s.MerchantObservedHealthPeakPower) &&
                s.MerchantObservedHealthReserveShortfall >=
                Math.Max(0L, s.MerchantObservedHealthTargetReservePower - s.MerchantObservedHealthUsefulPotentialPower),
            context, "Observed health shortfalls are below the aggregate minimum.");

        var totalShortfall = s.MerchantObservedHealthChargeShortfall +
                             s.MerchantObservedHealthPeakShortfall +
                             s.MerchantObservedHealthReserveShortfall;

        Require((insufficient == 0) == (totalShortfall == 0),
            context, "Health shortfalls do not reconcile with reserve classifications.");

        Require(totalShortfall >= insufficient,
            context, "Too little recorded shortfall for insufficient health reserve observations.");

        // Adequate observations must contribute at least the preferred charge target.
        Require(s.MerchantObservedHealthCharges >=
                (long)s.HealthSupplyReserveSatisfied * DiagnosticHealthSupplyHelper.TargetHealthCharges,
            context, "Observed health charges cannot support the recorded adequate reserves.");

        // Non-emergency observations must have at least the emergency charge target.
        Require(s.MerchantObservedHealthCharges >=
                (observations - s.HealthSupplyEmergencyShortages) * DiagnosticHealthSupplyHelper.EmergencyHealthCharges,
            context, "Observed health charges do not reconcile with emergency classifications.");

        // An emergency observation necessarily contributes a minimum charge shortfall.
        var minimumEmergencyShortfall = DiagnosticHealthSupplyHelper.TargetHealthCharges -
            DiagnosticHealthSupplyHelper.EmergencyHealthCharges + 1;

        Require(s.MerchantObservedHealthChargeShortfall >=
                (long)s.HealthSupplyEmergencyShortages * minimumEmergencyShortfall,
            context, "Health charge shortfalls do not reconcile with emergency shortages.");
    }

    private static void ValidateConsumableReplacementEconomy(CombatEnduranceStats s, int level,
        EquipmentProgressionPolicy progressionPolicy)
    {
        var context = $"Floor {level}";

        // Health replacements may trade surplus total restoration for stronger single-charge coverage.
        Require(s.HealthSupplyReplacements >= 0 && s.RepairSupplyReplacements >= 0 &&
                s.RepairSupplyReplacementPowerGained >= 0,
            context, "Negative consumable replacement statistics.");

        // Every successful replacement sells exactly one old consumable.
        Require(s.HealthSupplyReplacements == s.HealthConsumablesSold,
            context, "Health replacement and sale counts do not reconcile.");

        Require(s.RepairSupplyReplacements == s.RepairConsumablesSold,
            context, "Repair replacement and sale counts do not reconcile.");

        // Health upgrades include direct peak improvements as well as replacements.
        Require(s.HealthSupplyReplacements <= s.HealthSupplyUpgrades &&
                s.HealthSupplyReplacements <= s.HealthPurchases,
            context, "Health replacements exceed upgrades or purchases.");

        // Repair upgrades currently count completed replacements only.
        Require(s.RepairSupplyReplacements == s.RepairSupplyUpgrades &&
                s.RepairSupplyReplacements <= s.RepairPurchases,
            context, "Repair replacements do not reconcile with upgrades or purchases.");

        if (s.HealthSupplyReplacements == 0)
        {
            Require(s.HealthSupplyReplacementNetCost == 0 &&
                    s.HealthSupplyReplacementPowerGained == 0,
                context, "Health replacement economy recorded without replacements.");
        }

        if (s.RepairSupplyReplacements == 0)
        {
            Require(s.RepairSupplyReplacementNetCost == 0 &&
                    s.RepairSupplyReplacementPowerGained == 0,
                context, "Repair replacement economy recorded without replacements.");
        }

        // Reconstruct gross replacement purchase expenditure.
        var healthReplacementGrossCost = s.HealthSupplyReplacementNetCost + s.HealthConsumableSaleRevenue;
        var repairReplacementGrossCost = s.RepairSupplyReplacementNetCost + s.RepairConsumableSaleRevenue;

        Require(healthReplacementGrossCost >= 0 && repairReplacementGrossCost >= 0,
            context, "Negative gross consumable replacement expenditure.");

        Require(healthReplacementGrossCost + repairReplacementGrossCost <= s.Supplies,
            context, "Gross replacement expenditure exceeds total supply expenditure.");

        // Net spending outside replacements must be nonnegative under the current accounting model.
        var consumableSaleRevenue = s.HealthConsumableSaleRevenue + s.RepairConsumableSaleRevenue;
        var netSupplyCost = s.Supplies - consumableSaleRevenue;

        var totalReplacementNetCost = s.HealthSupplyReplacementNetCost + s.RepairSupplyReplacementNetCost;
        var otherSupplyCost = netSupplyCost - totalReplacementNetCost;

        Require(otherSupplyCost >= 0,
            context, "Non-replacement supply expenditure is negative.");

        if (progressionPolicy == EquipmentProgressionPolicy.Benchmark)
        {
            Require(s.HealthSupplyReplacements == 0 && s.RepairSupplyReplacements == 0 &&
                    s.HealthSupplyReplacementNetCost == 0 && s.RepairSupplyReplacementNetCost == 0 &&
                    s.HealthSupplyReplacementPowerGained == 0 && s.RepairSupplyReplacementPowerGained == 0,
                context, "Adaptive replacement economy recorded during Benchmark progression.");
        }
    }

    private static void ValidateEmergencyRepairPurchasingStats(CombatEnduranceStats s, int level,
        EquipmentProgressionPolicy progressionPolicy)
    {
        var context = $"Floor {level}";

        long[] quantities =
        [
            s.EmergencyRepairShortageVisits,
            s.EmergencyRepairPurchases,
            s.EmergencyRepairReplacements,
            s.UnresolvedEmergencyRepairVisits,
            s.EmergencyRepairShortfallAtEntry,
            s.EmergencyRepairShortfallAtExit
        ];

        Require(quantities.All(n => n >= 0), context, "Negative emergency repair purchasing statistics.");

        Require(s.EmergencyRepairShortageVisits <= s.MerchantVisits &&
                s.UnresolvedEmergencyRepairVisits <= s.MerchantVisits,
            context, "Emergency repair shortage observations exceed merchant visits.");

        Require(s.EmergencyRepairPurchases <= s.RepairPurchases,
            context, "Emergency repair purchases exceed total repair purchases.");

        Require(s.EmergencyRepairReplacements <= s.EmergencyRepairPurchases &&
                s.EmergencyRepairReplacements <= s.RepairSupplyReplacements,
            context, "Emergency repair replacements exceed purchase or replacement totals.");

        Require(s.EmergencyRepairShortfallAtEntry >= s.EmergencyRepairShortageVisits &&
                s.EmergencyRepairShortfallAtExit >= s.UnresolvedEmergencyRepairVisits,
            context, "Emergency repair shortfalls do not reconcile with shortage observations.");

        Require((s.EmergencyRepairShortfallAtEntry == 0) == (s.EmergencyRepairShortageVisits == 0) &&
                (s.EmergencyRepairShortfallAtExit == 0) == (s.UnresolvedEmergencyRepairVisits == 0),
            context, "Emergency repair shortage classifications do not reconcile.");

        if (s.EmergencyRepairPurchases == 0)
            Require(s.EmergencyRepairNetSpend == 0, context,
                "Emergency repair expenditure recorded without purchases.");

        Require(s.EmergencyRepairNetSpend <= s.Supplies,
            context, "Emergency repair net expenditure exceeds total supply expenditure.");

        if (progressionPolicy == EquipmentProgressionPolicy.Benchmark)
        {
            Require(quantities.All(n => n == 0) && s.EmergencyRepairNetSpend == 0,
                context, "Adaptive emergency repair statistics recorded during Benchmark progression.");
        }
    }
}

// Compares common world events while allowing archetype-specific scaling,
// variable Adventure populations, and conditional progression events.
public sealed class SharedWorldValidation
{
    private readonly
        Dictionary<(DiagnosticScenarioKey Scenario, string Identity), (int Seed, DiagnosticRandomDomain Domain, int
            Count)> _eventSeeds = new();

    private readonly
        Dictionary<(DiagnosticScenarioKey Scenario, string Identity, decimal ScalingWeight), (string Fingerprint, int
            Count)> _sharedEvents = new();

    private readonly
        Dictionary<(DiagnosticScenarioKey Scenario, string Identity, int ArchetypeId, decimal ScalingWeight, string
            Configuration), (string Fingerprint, int Count)> _archetypeEvents = new();

    private readonly
        HashSet<(DiagnosticScenarioKey Scenario, int ArchetypeId, CombatPolicy Policy, decimal ScalingWeight, string
            Configuration)> _simulations = new();

    private int _comparedSeeds;
    private int _comparedSharedEvents;
    private int _comparedArchetypeEvents;

    public void Observe(DiagnosticScenarioKey scenario, int archetypeId, CombatPolicy policy,
        IReadOnlyList<DiagnosticWorldFingerprintResult> events, int floorsReached,
        decimal scalingWeight = 0M, string configuration = "default")
    {
        ArgumentNullException.ThrowIfNull(scenario);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(archetypeId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(floorsReached);
        ArgumentException.ThrowIfNullOrWhiteSpace(configuration);

        if (!Enum.IsDefined(policy))
            throw new ArgumentOutOfRangeException(nameof(policy));

        if (scalingWeight is < 0M or > 1M)
            throw new ArgumentOutOfRangeException(nameof(scalingWeight));

        if (!_simulations.Add((scenario, archetypeId, policy, scalingWeight, configuration)))
            throw new InvalidOperationException("Duplicate shared-world simulation identity.");

        var seen = new HashSet<(string Identity, DiagnosticWorldFingerprintScope Scope)>();
        var seenSeeds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var observation in events)
        {
            if (observation.Scenario != scenario ||
                !seen.Add((observation.EventIdentity, observation.Scope)))
                throw new InvalidOperationException("Invalid or repeated shared-world observation.");

            ValidateMetadata(observation, archetypeId, scalingWeight);

            // A generation event can contain both shared and archetype-specific
            // observations. Count its seed only once per simulation.
            ObserveEventSeed(observation, seenSeeds.Add(observation.EventIdentity));

            switch (observation.Scope)
            {
                case DiagnosticWorldFingerprintScope.SharedWorld:
                    ObserveSharedEvent(observation, archetypeId, policy, scalingWeight);
                    break;

                case DiagnosticWorldFingerprintScope.ArchetypeSpecific:
                    ObserveArchetypeEvent(observation, archetypeId, policy, scalingWeight, configuration);
                    break;

                default:
                    throw new InvalidOperationException($"Unsupported fingerprint scope: {observation.Scope}.");
            }
        }

        ValidateFloorCoverage(scenario, seen, floorsReached, scalingWeight);
    }

    private static void ValidateMetadata(DiagnosticWorldFingerprintResult observation, int archetypeId,
        decimal scalingWeight)
    {
        if (observation.FingerprintVersion != DiagnosticWorldFingerprintHelper.Version)
            throw new InvalidOperationException("Unexpected world fingerprint version.");

        if (string.IsNullOrWhiteSpace(observation.EventIdentity) ||
            string.IsNullOrWhiteSpace(observation.Fingerprint))
            throw new InvalidOperationException("Incomplete world fingerprint observation.");

        switch (observation.Scope)
        {
            case DiagnosticWorldFingerprintScope.SharedWorld:
                if (observation.ArchetypeId.HasValue || observation.ScalingWeight.HasValue)
                    throw new InvalidOperationException("Shared observation contains archetype-specific metadata.");
                break;

            case DiagnosticWorldFingerprintScope.ArchetypeSpecific:
                if (observation.ArchetypeId != archetypeId || observation.ScalingWeight != scalingWeight)
                    throw new InvalidOperationException(
                        "Archetype-specific fingerprint metadata does not match the simulation.");
                break;

            default:
                throw new InvalidOperationException($"Unsupported fingerprint scope: {observation.Scope}.");
        }
    }

    private void ObserveEventSeed(DiagnosticWorldFingerprintResult observation, bool firstInSimulation)
    {
        var key = (observation.Scenario, observation.EventIdentity);

        if (_eventSeeds.TryGetValue(key, out var previous))
        {
            if (previous.Seed != observation.EventSeed || previous.Domain != observation.Domain)
                throw new InvalidOperationException(
                    $"Shared-world event seed mismatch: scenario={observation.Scenario}, " +
                    $"event={observation.EventIdentity}, expected={previous.Seed}, actual={observation.EventSeed}.");

            if (firstInSimulation)
            {
                _eventSeeds[key] = (previous.Seed, previous.Domain, checked(previous.Count + 1));
                _comparedSeeds = checked(_comparedSeeds + 1);
            }
        }
        else
        {
            _eventSeeds.Add(key, (observation.EventSeed, observation.Domain, 1));
        }
    }

    private void ObserveSharedEvent(DiagnosticWorldFingerprintResult observation, int archetypeId,
        CombatPolicy policy, decimal scalingWeight)
    {
        var key = (observation.Scenario, observation.EventIdentity, scalingWeight);

        if (_sharedEvents.TryGetValue(key, out var previous))
        {
            if (!StringComparer.Ordinal.Equals(previous.Fingerprint, observation.Fingerprint))
                throw new InvalidOperationException(
                    $"Shared-world content mismatch: scenario={observation.Scenario}, " +
                    $"event={observation.EventIdentity}, archetype={archetypeId}, policy={policy}, " +
                    $"scalingWeight={scalingWeight}, expected={previous.Fingerprint}, actual={observation.Fingerprint}.");

            _sharedEvents[key] = (previous.Fingerprint, checked(previous.Count + 1));
            _comparedSharedEvents = checked(_comparedSharedEvents + 1);
        }
        else
        {
            _sharedEvents.Add(key, (observation.Fingerprint, 1));
        }
    }

    private void ObserveArchetypeEvent(DiagnosticWorldFingerprintResult observation, int archetypeId,
        CombatPolicy policy, decimal scalingWeight, string configuration)
    {
        // Initial generation must remain reproducible across combat policies
        // and purchasing strategies for the same archetype and scaling weight.
        //
        // Conditional progression observations can depend on player state,
        // so compare them only under equivalent simulation configurations.
        var comparisonConfiguration = observation.Domain switch
        {
            DiagnosticRandomDomain.FloorGeneration => "generation",
            DiagnosticRandomDomain.MerchantInitialStock => "generation",
            _ => $"progression:{policy}:{configuration}"
        };

        var key = (observation.Scenario, observation.EventIdentity, archetypeId, scalingWeight,
            comparisonConfiguration);

        if (_archetypeEvents.TryGetValue(key, out var previous))
        {
            if (!StringComparer.Ordinal.Equals(previous.Fingerprint, observation.Fingerprint))
                throw new InvalidOperationException(
                    $"Archetype-specific world mismatch: scenario={observation.Scenario}, " +
                    $"event={observation.EventIdentity}, archetype={archetypeId}, policy={policy}, " +
                    $"scalingWeight={scalingWeight}, configuration={comparisonConfiguration}, " +
                    $"expected={previous.Fingerprint}, actual={observation.Fingerprint}.");

            _archetypeEvents[key] = (previous.Fingerprint, checked(previous.Count + 1));
            _comparedArchetypeEvents = checked(_comparedArchetypeEvents + 1);
        }
        else
        {
            _archetypeEvents.Add(key, (observation.Fingerprint, 1));
        }
    }

    private static void ValidateFloorCoverage(DiagnosticScenarioKey scenario,
        HashSet<(string Identity, DiagnosticWorldFingerprintScope Scope)> seen,
        int floorsReached, decimal scalingWeight)
    {
        var normalized = scalingWeight == 0M;
        var allowsPopulationVariation = !normalized && scenario.AdventureMode == AdventureMode.Adventure;

        for (var floor = 1; floor <= floorsReached; floor++)
        {
            var floorIdentity =
                DiagnosticWorldFingerprintHelper.GetEventIdentity(DiagnosticRandomDomain.FloorGeneration, floor);
            var merchantIdentity =
                DiagnosticWorldFingerprintHelper.GetEventIdentity(DiagnosticRandomDomain.MerchantInitialStock, floor);

            var sharedFloor = seen.Contains((floorIdentity, DiagnosticWorldFingerprintScope.SharedWorld));
            var specificFloor = seen.Contains((floorIdentity, DiagnosticWorldFingerprintScope.ArchetypeSpecific));

            var sharedMerchant = seen.Contains((merchantIdentity, DiagnosticWorldFingerprintScope.SharedWorld));
            var specificMerchant = seen.Contains((merchantIdentity, DiagnosticWorldFingerprintScope.ArchetypeSpecific));

            if (normalized)
            {
                if (!sharedFloor || !sharedMerchant || specificFloor || specificMerchant)
                    throw new InvalidOperationException(
                        $"Normalized shared-world simulation has invalid floor {floor} or merchant observation coverage.");

                continue;
            }

            if (!specificFloor)
                throw new InvalidOperationException(
                    $"Shared-world simulation missing archetype-specific floor {floor} observation.");

            if (!sharedMerchant && !specificMerchant)
                throw new InvalidOperationException(
                    $"Shared-world simulation missing floor {floor} merchant observation.");

            if (!allowsPopulationVariation && !sharedFloor)
                throw new InvalidOperationException(
                    $"Shared-world Campaign simulation missing shared floor {floor} observation.");
        }
    }

    public SharedWorldValidationResult Complete(int expectedSimulations)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(expectedSimulations);

        if (_simulations.Count != expectedSimulations)
            throw new InvalidOperationException(
                $"Shared-world simulation count mismatch. Expected={expectedSimulations}, Actual={_simulations.Count}.");

        var unpairedSharedEvents = _sharedEvents.Values.Count(value => value.Count == 1);
        var unpairedArchetypeEvents = _archetypeEvents.Values.Count(value => value.Count == 1);

        return new SharedWorldValidationResult(
            Simulations: _simulations.Count,
            UniqueEvents: _eventSeeds.Count,
            ComparedEvents: checked(_comparedSharedEvents + _comparedArchetypeEvents),
            UnpairedEvents: _eventSeeds.Values.Count(value => value.Count == 1),
            ComparedEventSeeds: _comparedSeeds,
            UniqueSharedObservations: _sharedEvents.Count,
            ComparedSharedObservations: _comparedSharedEvents,
            UnpairedSharedObservations: unpairedSharedEvents,
            UniqueArchetypeSpecificObservations: _archetypeEvents.Count,
            ComparedArchetypeSpecificObservations: _comparedArchetypeEvents,
            UnpairedArchetypeSpecificObservations: unpairedArchetypeEvents);
    }
}

public sealed record SharedWorldValidationResult(
    int Simulations,
    int UniqueEvents,
    int ComparedEvents,
    int UnpairedEvents,
    int ComparedEventSeeds = 0,
    int UniqueSharedObservations = 0,
    int ComparedSharedObservations = 0,
    int UnpairedSharedObservations = 0,
    int UniqueArchetypeSpecificObservations = 0,
    int ComparedArchetypeSpecificObservations = 0,
    int UnpairedArchetypeSpecificObservations = 0)
{
    public int UniqueObservations => checked(UniqueSharedObservations + UniqueArchetypeSpecificObservations);

    public int UnpairedObservations => checked(UnpairedSharedObservations + UnpairedArchetypeSpecificObservations);

    public bool HasPairedSharedObservations => ComparedSharedObservations > 0;

    public bool HasPairedArchetypeSpecificObservations => ComparedArchetypeSpecificObservations > 0;
}