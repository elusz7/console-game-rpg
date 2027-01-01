using ConsoleGame.Diagnostics.Random;
using ConsoleGame.Diagnostics.Models;
using ConsoleGame.Diagnostics.Models.Results;
using ConsoleGame.Diagnostics.Models.Stats;
using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Models;
using ConsoleGame.Services.Interfaces;
using ConsoleGameEntities.Interfaces;
using ConsoleGameEntities.Interfaces.Capabilities;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.PlayableCharacters.Inventories;
using ConsoleGameEntities.Models.Items;
using ConsoleGameEntities.Models.Runes;
using ConsoleGameEntities.Models.Runes.Recipes;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Progression;

public static class DiagnosticRuneProgressionHelper
{
    public static Rune GiftRuneStarterPack(Player p, Floor floor, List<Recipe> recipes, IRandomProvider random,
        CombatEnduranceStats s, bool traceCombat, CombatEnduranceRunState? state = null)
    {
        using var starterEvent = state?.BeginEvent(DiagnosticRandomDomain.StarterRuneSelection, floor.Level, 0);
        if (floor.Merchant.HasReceivedStarterPack)
            throw new InvalidOperationException("Diagnostic player has already received a starter pack.");

        var commonRecipes = recipes.Where(r => r.Rune.Rarity == RarityLevel.Common).ToList();

        if (commonRecipes.Count == 0)
            throw new InvalidOperationException("No Common rune recipes available for starter pack.");

        var rune = commonRecipes[random.Next(commonRecipes.Count)].Rune;

        var availableRecipes = commonRecipes.ToList();
        var selectedRecipes = new List<Recipe>();

        while (selectedRecipes.Count < 3 && availableRecipes.Count > 0)
        {
            var index = random.Next(availableRecipes.Count);

            selectedRecipes.Add(availableRecipes[index]);
            availableRecipes.RemoveAt(index);
        }

        var ingredients = selectedRecipes.SelectMany(r => r.Ingredients)
            .Select(ri => ri.Ingredient).DistinctBy(i => i.Id).ToList();

        // Validate all inventory increases before awarding the starter pack.
        var existingRune = p.Inventory.Runes.SingleOrDefault(ir => ir.RuneId == rune.Id && ir.Tier == 1);

        if (existingRune != null)
            _ = checked(existingRune.Quantity + 1);

        foreach (var existingIngredient in ingredients
                     .Select(ingredient =>
                         p.Inventory.Ingredients.SingleOrDefault(ii => ii.IngredientId == ingredient.Id))
                     .OfType<InventoryIngredient>())
        {
            _ = checked(existingIngredient.Quantity + 1);
        }

        // Award the rune.
        p.AddRune(rune, 1);

        s.RecordGiftedRune(rune.Element, rune is WeaponRune);

        // Award the unique ingredients.
        foreach (var ingredient in ingredients)
        {
            p.AddIngredient(ingredient, 1);
            s.IngredientsGifted++;
        }

        floor.Merchant.HasReceivedStarterPack = true;
        state?.WorldFingerprints?.Record(DiagnosticRandomDomain.StarterRuneSelection, new
        {
            RuneId = rune.Id, rune.Element, rune.RuneType,
            Recipes = selectedRecipes.Select(r => r.Id).ToArray(),
            Ingredients = ingredients.Select(i => i.Id).OrderBy(id => id).ToArray()
        }, floor.Level, 0);

        if (!traceCombat)
        {
            return rune;
        }

        Console.WriteLine($"STARTER RUNE: {rune.Name}, Tier 1, {rune.Element}, {rune.RuneType}");
        Console.WriteLine($"STARTER INGREDIENTS: {string.Join(", ", ingredients.Select(i => i.Name))}");
        return rune;
    }

    public static RuneProgressionState CreateRuneProgressionState(Rune starterRune, IRandomProvider randomProvider,
        bool traceCombat)
    {
        ArgumentNullException.ThrowIfNull(starterRune);
        ArgumentNullException.ThrowIfNull(randomProvider);

        var alternatives = Enum.GetValues<ElementType>().Where(e => e != starterRune.Element).ToArray();
        var secondaryElement = alternatives[randomProvider.Next(alternatives.Length)];

        var progression = new RuneProgressionState
        {
            WeaponElement = starterRune is WeaponRune ? starterRune.Element : secondaryElement,
            ArmorElement = starterRune is ArmorRune ? starterRune.Element : secondaryElement,
            PreferWeapon = starterRune is ArmorRune
        };

        if (traceCombat)
            Console.WriteLine(
                $"RUNE SPECIALIZATION: Weapon {progression.WeaponElement}, Armor {progression.ArmorElement}");

        return progression;
    }

    private static int GetRunePower(InventoryRune rune) => rune.Rune.Use(rune.Tier);
    private static int GetRunePower(EquippedRune? rune) => rune?.GetElementalPower() ?? 0;

    private static bool IsRuneUpgrade(InventoryRune candidate, EquippedRune? current)
    {
        if (current == null) return true;

        var candidatePower = GetRunePower(candidate);
        var currentPower = GetRunePower(current);

        return candidatePower > currentPower ||
               (candidatePower == currentPower && candidate.Rune.Rarity > current.InventoryRune.Rune.Rarity);
    }

    private static bool TryCraftRune(Player p, ICraftingService craftingService, List<Recipe> recipes,
        List<Ingredient> ingredients, RuneProgressionState progression, RuneProgressionResult result, bool traceCombat, DiagnosticRuneRecipeCatalog? catalog = null)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.RuneRecipeSearch, allocations: true);
        if (progression.CraftedThisFloor) return false;

        var inventory = new DiagnosticRuneInventorySnapshot(p.Inventory.Runes);
        var preparation = new DiagnosticRecipePreparationContext(p, catalog ?? new DiagnosticRuneRecipeCatalog(recipes, ingredients));
        var candidates = recipes.Where(r => IsEligibleRuneRecipe(r, progression, inventory))
            .OrderByDescending(r => (r.Rune is WeaponRune) == progression.PreferWeapon)
            .ThenByDescending(r => r.Rune.Rarity)
            .ThenBy(r => r.Id)
            .ToList();

        foreach (var recipe in candidates)
        {
            if (!preparation.CanPrepareRecipe(recipe, out var transmutationPlan))
                continue;

            foreach (var ingredientId in transmutationPlan)
            {
                using (DiagnosticProfiler.Measure(ProfileArea.RuneTransmutationTransaction, allocations: true))
                    craftingService.TransmuteEssence(p, ingredientId);
                DiagnosticProfiler.Add(ProfileCount.RuneTransmutationTransactions);

                result.RecordTransmutation();

                if (traceCombat)
                    Console.WriteLine($"ESSENCE TRANSMUTATION: Ingredient ID {ingredientId}");
            }

            var ingredientsBefore = p.Inventory.Ingredients.Sum(i => (long)i.Quantity);

            using (DiagnosticProfiler.Measure(ProfileArea.RuneCraftTransaction, allocations: true))
                craftingService.CraftRune(p, recipe.Id);
            DiagnosticProfiler.Add(ProfileCount.RuneCraftTransactions);

            var ingredientsAfter = p.Inventory.Ingredients.Sum(i => (long)i.Quantity);

            result.RecordCraft(recipe.Rune, checked((int)(ingredientsBefore - ingredientsAfter)));

            progression.CraftedThisFloor = true;
            progression.PreferWeapon = recipe.Rune is not WeaponRune;

            if (traceCombat)
                Console.WriteLine(
                    $"RUNE CRAFTED: {recipe.Rune.Name}, Tier 1, {recipe.Rune.Rarity}, Transmutations: {transmutationPlan.Count}");

            return true;
        }

        return false;
    }

    public static bool IsEligibleRuneRecipe(Player p, Recipe recipe, RuneProgressionState progression)
    {
        if (!MatchesSpecialization(recipe.Rune, progression)) return false;
        return IsEligibleRuneRecipe(recipe, progression, new DiagnosticRuneInventorySnapshot(p.Inventory.Runes));
    }

    private static bool IsEligibleRuneRecipe(Recipe recipe, RuneProgressionState progression, DiagnosticRuneInventorySnapshot inventory)
    {
        var rune = recipe.Rune;
        if (!MatchesSpecialization(rune, progression)) return false;
        if (inventory.OwnsHigherRarity(rune)) return false;

        var (highestEquippedTier, availableEquivalentCopies) = inventory.GetSpecializedAvailability(rune);

        var targetEquivalentCopies = highestEquippedTier switch
        {
            0 => 3,
            1 => 3,
            2 => 9,
            3 when rune.Rarity != RarityLevel.Mythic => 27,
            _ => 0
        };

        return availableEquivalentCopies < targetEquivalentCopies;
    }

    private static int GetTierEquivalent(int tier) => DiagnosticRuneInventorySnapshot.GetTierEquivalent(tier);

    private static void FuseAvailableRunes(Player p, ICraftingService craftingService,
        RuneProgressionState progression, RuneProgressionResult result, bool traceCombat)
    {
        while (true)
        {
            var rune = p.GetFuseableRunes()
                .Where(r => MatchesSpecialization(r.Rune, progression))
                .Where(r => r.GetNumberOfUnequippedCopies() >= 3)
                .OrderByDescending(r => r.Rune.Rarity)
                .ThenByDescending(r => r.Tier)
                .ThenBy(r => r.RuneId)
                .FirstOrDefault();

            if (rune == null) break;

            var name = rune.Rune.Name;
            var tier = rune.Tier;
            var resultingRarity = tier == 3 ? rune.Rune.Rarity + 1 : rune.Rune.Rarity;
            var resultingTier = tier == 3 ? 1 : tier + 1;

            using (DiagnosticProfiler.Measure(ProfileArea.RuneFusionTransaction, allocations: true))
                craftingService.FuseRune(p, rune.RuneId, tier);
            DiagnosticProfiler.Add(ProfileCount.RuneFusionTransactions);

            result.RecordFusion(resultingRarity);

            if (traceCombat)
                Console.WriteLine($"RUNE FUSED: {name}, Tier {tier} -> {resultingRarity}, Tier {resultingTier}");
        }
    }

    private static void EquipBestRunes(Player p, RuneProgressionState progression, CombatEnduranceStats s,
        bool traceCombat)
    {
        var weapon = p.Equipment.OfType<Weapon>().FirstOrDefault(w => DiagnosticEquipmentHelper.Compatible(p, w));

        if (weapon != null) TryEquipBestRune(p, weapon, true, progression, s, traceCombat);

        var armor = p.Equipment.OfType<Armor>()
            .Where(a => a.Durability > 0 && a.RequiredLevel <= p.Level)
            .ToList();

        var runedArmor = armor.Where(a => a.EquippedRune != null)
            .OrderByDescending(a => GetRunePower(a.EquippedRune))
            .ThenByDescending(a => a.Durability)
            .FirstOrDefault();

        if (runedArmor != null)
        {
            TryEquipBestRune(p, runedArmor, false, progression, s, traceCombat);
            return;
        }

        var unrunedArmor = armor.OrderByDescending(DiagnosticEquipmentHelper.GetArmorScore)
            .ThenByDescending(a => a.Durability)
            .FirstOrDefault();

        if (unrunedArmor != null) TryEquipBestRune(p, unrunedArmor, false, progression, s, traceCombat);
    }

    private static void TryEquipBestRune(Player p, IEquippable equipment, bool weaponRune,
        RuneProgressionState progression, CombatEnduranceStats s, bool traceCombat)
    {
        var currentRune = equipment.EquippedRune;

        var candidate = p.Inventory.Runes
            .Where(r => r.GetNumberOfUnequippedCopies() > 0)
            .Where(r => weaponRune ? r.Rune is WeaponRune : r.Rune is ArmorRune)
            .Where(r => MatchesSpecialization(r.Rune, progression))
            .Where(r => IsRuneUpgrade(r, currentRune))
            .OrderByDescending(GetRunePower)
            .ThenByDescending(r => r.Rune.Rarity)
            .ThenByDescending(r => r.Tier)
            .ThenBy(r => r.RuneId)
            .FirstOrDefault();

        if (candidate == null) return;

        var previousRuneName = currentRune?.InventoryRune.Rune.Name;

        using (DiagnosticProfiler.Measure(ProfileArea.RuneEquipTransaction, allocations: true))
            p.EquipRune(equipment, candidate);
        DiagnosticProfiler.Add(ProfileCount.RuneEquipTransactions);

        if (weaponRune)
            s.WeaponRunesEquipped++;
        else
            s.ArmorRunesEquipped++;

        if (currentRune != null)
            s.RunesReplaced++;

        if (traceCombat && equipment is Item item)
        {
            Console.WriteLine($"RUNE EQUIPPED: {candidate.Rune.Name}, Tier {candidate.Tier}, onto {item.Name}");

            if (previousRuneName != null)
                Console.WriteLine($"RUNE DESTROYED THROUGH REPLACEMENT: {previousRuneName}");
        }
    }

    public static void ManageRuneProgression(Player p, ICraftingService craftingService,
        List<Recipe> recipes, List<Ingredient> ingredients, RuneProgressionState progression,
        CombatEnduranceStats s, bool traceCombat) => ManageRuneProgression(p, craftingService, recipes, ingredients, progression, s, traceCombat, null);

    internal static void ManageRuneProgression(Player p, ICraftingService craftingService,
        List<Recipe> recipes, List<Ingredient> ingredients, RuneProgressionState progression,
        CombatEnduranceStats s, bool traceCombat, DiagnosticRuneRecipeCatalog? catalog)
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.RuneSpecializedProgression, allocations: true);
        if (p.CurrentHealth <= 0) return;

        var result = ManageRuneAcquisition(p, craftingService, recipes, ingredients, progression, traceCombat, fuseBeforeCrafting: true, catalog: catalog);

        s.RecordRuneProgression(result);

        EquipBestRunes(p, progression, s, traceCombat);
    }

    public static void ManageAdaptiveRunes(Player p, ICraftingService craftingService, List<Recipe> recipes,
        List<Ingredient> ingredients,
        CombatEnduranceStats s, AdaptiveProgressionOptions options, bool traceCombat, EquipmentInvestmentContext? investmentContext = null) =>
        ManageAdaptiveRunes(p, craftingService, recipes, ingredients, s, options, traceCombat, investmentContext, null);

    internal static void ManageAdaptiveRunes(Player p, ICraftingService craftingService, List<Recipe> recipes,
        List<Ingredient> ingredients, CombatEnduranceStats s, AdaptiveProgressionOptions options, bool traceCombat,
        EquipmentInvestmentContext? investmentContext, DiagnosticRuneRecipeCatalog? catalog)
    {
        using var profileRuneProgression = DiagnosticProfiler.Measure(ProfileArea.RuneProgression, allocations: true);
        if (p.CurrentHealth <= 0) return;

        var equipment = p.Equipment.OfType<Item>()
            .Where(i => i.Durability > 0 && i.RequiredLevel <= p.Level && i is Weapon or Armor)
            .OfType<IEquippable>().ToList();

        bool Matches(IEquippable item, Rune rune) => item is Weapon ? rune is WeaponRune : rune is ArmorRune;

        var focused = options.IsEquipmentFocused && investmentContext != null;
        // The context lives only for this operation; candidate scores are valid until
        // an equipped rune changes. Non-contextual strategies never allocate it.
        DiagnosticRuneUtilityContext? runeUtility = null;
        if (focused)
        {
            using var profile = DiagnosticProfiler.Measure(ProfileArea.RuneUtilityContextBuild, allocations: true);
            runeUtility = new DiagnosticRuneUtilityContext(equipment, investmentContext!);
        }

        // Reused scratch set, populated once per item evaluation. No equipment mutation
        // occurs inside a candidate scan; the next scan observes the live loadout again.
        var otherArmorElements = new HashSet<ElementType>();
        void CaptureOtherArmorElements(IEquippable item)
        {
            otherArmorElements.Clear();
            if (focused || item is not Armor) return;
            foreach (var other in equipment)
            {
                if (ReferenceEquals(other, item) || other is not Armor || other.EquippedRune is not { } equipped) continue;
                otherArmorElements.Add(equipped.InventoryRune.Rune.Element);
            }
        }

        decimal Utility(IEquippable item, ElementType element, int power)
        {
            if (focused && item is Armor) return runeUtility!.GetMarginalArmorUtilityForPower((Armor)item, element, power);
            var diversity = item is Armor && !otherArmorElements.Contains(element) ? 0.25M : 0M;
            return power + diversity;
        }

        (int Tier, decimal Gain) GetUsefulTarget(IEquippable item, Rune rune, bool hasRune, int currentPower)
        {
            if (!Matches(item, rune)) return default;
            for (var tier = 1; tier <= 3; tier++)
            {
                var power = rune.Use(tier);
                if (hasRune && power <= currentPower) continue;
                var utility = Utility(item, rune.Element, power);
                if (focused && item is Armor && utility <= 0M) continue;
                return (tier, utility - (focused && item is Armor ? 0M : currentPower));
            }
            return default;
        }

        var remainingEquipment = new List<IEquippable>(equipment.Count);
        InventoryRune? BestAvailable(IEquippable item, out decimal bestUtility)
        {
            InventoryRune? best = null;
            bestUtility = 0M;
            var current = item.EquippedRune;
            var currentPower = GetRunePower(current);
            CaptureOtherArmorElements(item);
            RarityLevel bestRarity = default;
            foreach (var rune in p.Inventory.Runes)
            {
                if (rune.GetNumberOfUnequippedCopies() <= 0) continue;
                var definition = rune.Rune;
                if (!Matches(item, definition)) continue;
                var power = definition.Use(rune.Tier);
                if (current != null && power <= currentPower) continue;
                var utility = Utility(item, definition.Element, power);
                if (focused && item is Armor && utility <= 0M) continue;
                if (best != null)
                {
                    var order = utility.CompareTo(bestUtility);
                    if (order == 0) order = ((int)definition.Rarity).CompareTo((int)bestRarity);
                    if (order == 0) order = rune.Tier.CompareTo(best.Tier);
                    if (order == 0) order = best.RuneId.CompareTo(rune.RuneId);
                    if (order <= 0) continue;
                }
                best = rune;
                bestRarity = definition.Rarity;
                bestUtility = utility;
            }
            return best;
        }

        void EquipAvailable()
        {
            using var profile = DiagnosticProfiler.Measure(ProfileArea.RuneEquipPass, allocations: true);
            // Recompute the marginal armor value after each placement because other runes change
            // total resilience. Keep weapon priority and existing strictly stronger replacement rule.
            remainingEquipment.Clear();
            remainingEquipment.AddRange(equipment);
            while (remainingEquipment.Count > 0)
            {
                IEquippable item;
                InventoryRune? candidate;
                using (DiagnosticProfiler.Measure(ProfileArea.RuneEquipmentRanking, allocations: true))
                {
                    var bestIndex = 0;
                    decimal bestRankUtility = 0M;
                    InventoryRune? bestCandidate = null;
                    for (var index = 0; index < remainingEquipment.Count; index++)
                    {
                        var entry = remainingEquipment[index];
                        var previous = remainingEquipment[bestIndex];
                        var order = index == 0 ? -1 : (entry.EquippedRune != null).CompareTo(previous.EquippedRune != null);
                        if (order == 0) order = (previous is Weapon).CompareTo(entry is Weapon);
                        if (order > 0) continue;

                        // Only evaluate utility for a contender that can win the earlier keys.
                        InventoryRune? rankedCandidate = null;
                        var rankUtility = 0M;
                        if (focused && entry is Armor)
                            rankedCandidate = BestAvailable(entry, out rankUtility);
                        if (order == 0) order = bestRankUtility.CompareTo(rankUtility);
                        if (order >= 0) continue;
                        bestIndex = index;
                        bestRankUtility = rankUtility;
                        bestCandidate = rankedCandidate;
                    }
                    item = remainingEquipment[bestIndex];
                    remainingEquipment.RemoveAt(bestIndex);
                    candidate = focused && item is Armor ? bestCandidate : BestAvailable(item, out _);
                }

                if (candidate == null) continue;

                var replacement = item.EquippedRune != null;

                using (DiagnosticProfiler.Measure(ProfileArea.RuneEquipTransaction, allocations: true))
                    p.EquipRune(item, candidate);
                DiagnosticProfiler.Add(ProfileCount.RuneEquipTransactions);

                // Equipping or replacing a rune can change whole-loadout resilience.
                // Crafting/fusing unequipped copies alone does not change utility.
                runeUtility?.Invalidate();

                if (item is Weapon)
                    s.WeaponRunesEquipped++;
                else
                    s.ArmorRunesEquipped++;

                if (replacement)
                    s.RunesReplaced++;

                if (traceCombat)
                    Console.WriteLine($"ADAPTIVE RUNE: {candidate.Rune.Name} T{candidate.Tier} on {((Item)item).Name}");
            }
        }

        void FuseSurplus()
        {
            using var profile = DiagnosticProfiler.Measure(ProfileArea.RuneFusionPass, allocations: true);
            while (true)
            {
                var rune = p.GetFuseableRunes()
                    .Where(r => r.GetNumberOfUnequippedCopies() >= 3)
                    .OrderBy(r => r.RuneId)
                    .ThenBy(r => r.Tier)
                    .FirstOrDefault();

                if (rune == null) break;

                var name = rune.Rune.Name;
                var tier = rune.Tier;
                var rarity = tier == 3 ? rune.Rune.Rarity + 1 : rune.Rune.Rarity;
                var resultingTier = tier == 3 ? 1 : tier + 1;

                var before = p.Inventory.Runes.Sum(r => (long)r.Quantity);

                using (DiagnosticProfiler.Measure(ProfileArea.RuneFusionTransaction, allocations: true))
                    craftingService.FuseRune(p, rune.RuneId, tier);
                DiagnosticProfiler.Add(ProfileCount.RuneFusionTransactions);

                if (p.Inventory.Runes.Sum(r => (long)r.Quantity) != before - 2)
                    throw new InvalidOperationException("Adaptive fusion must consume three copies and award one.");

                var result = new RuneProgressionResult();
                result.RecordFusion(rarity);
                s.RecordRuneProgression(result);

                if (traceCombat)
                    Console.WriteLine($"ADAPTIVE FUSION: {name} T{tier} -> {rarity} T{resultingTier}");
            }
        }

        // Use existing inventory before spending additional ingredients.
        EquipAvailable();
        FuseSurplus();
        EquipAvailable();

        catalog ??= new DiagnosticRuneRecipeCatalog(recipes, ingredients);
        var preparation = new DiagnosticRecipePreparationContext(p, catalog);
        var candidates = new List<DiagnosticRuneCraftCandidate>();
        // Reference definitions are stable for this operation. Capture the virtual Rune
        // navigation once per recipe, instead of repeatedly traversing it per item/pass.
        var weaponRecipes = catalog.WeaponRecipes.Select(r => (Recipe: r, Rune: r.Rune)).ToArray();
        var armorRecipes = catalog.ArmorRecipes.Select(r => (Recipe: r, Rune: r.Rune)).ToArray();

        for (var craft = 0; craft < options.MaxCraftsPerOperation; craft++)
        {
            using var profile = DiagnosticProfiler.Measure(ProfileArea.RuneCraftPass, allocations: true);
            var inventory = new DiagnosticRuneInventorySnapshot(p.Inventory.Runes, includeSpecialization: false);
            candidates.Clear();
            using (DiagnosticProfiler.Measure(ProfileArea.RuneCandidateBuild, allocations: true))
            {
                long requests = 0;
                foreach (var item in equipment)
                {
                    var current = item.EquippedRune;
                    var currentPower = GetRunePower(current);
                    CaptureOtherArmorElements(item);
                    foreach (var (recipe, rune) in item is Weapon ? weaponRecipes : armorRecipes)
                    {
                        requests++;
                        var (targetTier, gain) = GetUsefulTarget(item, rune, current != null, currentPower);
                        if (targetTier == 0 || gain <= 0M) continue;
                        var remaining = Math.Max(0L, GetTierEquivalent(targetTier) - inventory.GetAvailableEquivalentCopies(rune.Id, targetTier));
                        if (remaining == 0) continue;
                        candidates.Add(new DiagnosticRuneCraftCandidate(item, recipe, targetTier, remaining, gain, candidates.Count, current != null, rune.Rarity));
                    }
                }
                DiagnosticProfiler.Add(ProfileCount.RuneCandidateRequests, requests);
                DiagnosticProfiler.Add(ProfileCount.RuneCandidatesEligible, candidates.Count);
            }
            using (DiagnosticProfiler.Measure(ProfileArea.RuneCandidateRanking, allocations: true))
                candidates.Sort(DiagnosticRuneCraftCandidate.Order);
            DiagnosticProfiler.Add(ProfileCount.RuneCandidatesRanked, candidates.Count);

            var crafted = false;

            foreach (var candidate in candidates)
            {
                if (!preparation.CanPrepareRecipe(candidate.Recipe, out var plan))
                    continue;

                var result = new RuneProgressionResult();

                foreach (var id in plan)
                {
                    using (DiagnosticProfiler.Measure(ProfileArea.RuneTransmutationTransaction, allocations: true))
                        craftingService.TransmuteEssence(p, id);
                    DiagnosticProfiler.Add(ProfileCount.RuneTransmutationTransactions);
                    result.RecordTransmutation();

                    if (traceCombat)
                        Console.WriteLine($"ADAPTIVE TRANSMUTATION: Ingredient ID {id}");
                }

                var before = p.Inventory.Ingredients.Sum(i => (long)i.Quantity);

                using (DiagnosticProfiler.Measure(ProfileArea.RuneCraftTransaction, allocations: true))
                    craftingService.CraftRune(p, candidate.Recipe.Id);
                DiagnosticProfiler.Add(ProfileCount.RuneCraftTransactions);

                var after = p.Inventory.Ingredients.Sum(i => (long)i.Quantity);

                result.RecordCraft(candidate.Recipe.Rune, checked((int)(before - after)));
                s.RecordRuneProgression(result);

                if (traceCombat)
                {
                    Console.WriteLine($"ADAPTIVE CRAFT: {candidate.Recipe.Rune.Name} T1");
                    Console.WriteLine(
                        $"ADAPTIVE TARGET: {((Item)candidate.Item).Name}, Target tier: {candidate.TargetTier}, Remaining equivalent copies before craft: {candidate.RemainingCopies}");
                }

                if (candidate.TargetTier == 1)
                    EquipAvailable();

                FuseSurplus();
                EquipAvailable();

                // The next pass must observe all ingredient and rune mutations.
                preparation.RefreshInventory();
                crafted = true;
                break;
            }

            if (!crafted) break;
        }

        FuseSurplus();
        EquipAvailable();
    }

    public static bool MatchesSpecialization(Rune rune, RuneProgressionState progression)
    {
        return rune switch
        {
            WeaponRune => rune.Element == progression.WeaponElement,
            ArmorRune => rune.Element == progression.ArmorElement,
            _ => false
        };
    }

    public static int GetIngredientQuantity(Player p, int ingredientId)
    {
        return p.Inventory.Ingredients.Where(i => i.IngredientId == ingredientId).Sum(i => i.Quantity);
    }

    public static bool IsRecipeAffordable(Player p, Recipe recipe)
    {
        return recipe.Ingredients.All(i => GetIngredientQuantity(p, i.IngredientId) >= i.Quantity);
    }

    public static List<Recipe> GetSpecializedRecipes(IEnumerable<Recipe> recipes, RuneProgressionState progression)
    {
        return recipes.Where(r => MatchesSpecialization(r.Rune, progression)).ToList();
    }

    public static void RecordRuneState(Player p, CombatEnduranceStats s)
    {
        var weapon = p.Equipment.OfType<Weapon>().FirstOrDefault(w => DiagnosticEquipmentHelper.Compatible(p, w));

        if (weapon?.EquippedRune is { } weaponRune)
        {
            s.EncountersWithWeaponRune++;
            s.WeaponRuneObservations++;
            s.WeaponRunePower += weaponRune.GetElementalPower();
            s.WeaponRuneTiers += weaponRune.Tier;
        }

        var armorRunes = p.Equipment.OfType<Armor>()
            .Where(a => a.Durability > 0 && a.EquippedRune != null)
            .Select(a => a.EquippedRune!).ToList();

        if (armorRunes.Count > 0)
            s.EncountersWithArmorRune++;

        foreach (var rune in armorRunes)
        {
            s.ArmorRuneObservations++;
            s.ArmorRunePower += rune.GetElementalPower();
            s.ArmorRuneTiers += rune.Tier;
        }
    }

    public static void RecordRuneInventory(Player p, CombatEnduranceStats s)
    {
        var ownedRunes = p.Inventory.Runes.Where(r => r.Quantity > 0).ToList();

        s.EndingRuneQuantity += ownedRunes.Sum(r => (long)r.Quantity);
        s.EndingUnequippedRuneQuantity += ownedRunes.Sum(r => (long)r.GetNumberOfUnequippedCopies());

        var hasWeaponRune = ownedRunes.Any(r => r.Rune is WeaponRune);
        var hasArmorRune = ownedRunes.Any(r => r.Rune is ArmorRune);

        if (hasWeaponRune)
            s.PlayersWithWeaponRune++;

        if (hasArmorRune)
            s.PlayersWithArmorRune++;

        if (hasWeaponRune && hasArmorRune)
            s.PlayersWithBothRuneTypes++;
    }

    public static RuneProgressionResult ManageRuneAcquisition(Player p, ICraftingService craftingService,
        List<Recipe> recipes, List<Ingredient> ingredients, RuneProgressionState progression,
        bool traceCombat = false, bool fuseBeforeCrafting = true) =>
        ManageRuneAcquisition(p, craftingService, recipes, ingredients, progression, traceCombat, fuseBeforeCrafting, null);

    internal static RuneProgressionResult ManageRuneAcquisition(Player p, ICraftingService craftingService,
        List<Recipe> recipes, List<Ingredient> ingredients, RuneProgressionState progression,
        bool traceCombat, bool fuseBeforeCrafting, DiagnosticRuneRecipeCatalog? catalog)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(craftingService);
        ArgumentNullException.ThrowIfNull(recipes);
        ArgumentNullException.ThrowIfNull(ingredients);
        ArgumentNullException.ThrowIfNull(progression);

        var result = new RuneProgressionResult();

        if (fuseBeforeCrafting)
            FuseAvailableRunes(p, craftingService, progression, result, traceCombat);

        if (!progression.CraftedThisFloor)
            TryCraftRune(p, craftingService, recipes, ingredients, progression, result, traceCombat, catalog);

        FuseAvailableRunes(p, craftingService, progression, result, traceCombat);

        result.Validate();

        return result;
    }
}