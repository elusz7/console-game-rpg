using ConsoleGame.Diagnostics.Profiling;
using ConsoleGame.Diagnostics.Progression;
using ConsoleGameEntities.Interfaces.ItemCapabilities;
using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using static ConsoleGameEntities.Models.Enums.ModelEnums;

namespace ConsoleGame.Diagnostics.Models;

/// <summary>
/// Visit-local cache of hypothetical investment quotes, including rejected (null) quotes.
/// Call Refresh before every read-only candidate batch and after any intervening mutation
/// before requesting another quote. Gold, capacity, stock membership, repair eligibility
/// and attempt limits are deliberately evaluated by the merchant, not cached here.
/// Cached quotes must never bypass actual transaction validation.
/// </summary>
public sealed class DiagnosticMerchantInvestmentContext
{
    private readonly Player _player;
    private readonly EquipmentInvestmentContext _context;
    private readonly CombatPolicy _policy;
    private readonly AdaptiveProgressionOptions _options;
    private readonly int _targetDurability;
    private readonly Dictionary<Item, QuoteEntry> _purchases = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Item, QuoteEntry> _enchantments = new(ReferenceEqualityComparer.Instance);
    private DiagnosticLoadoutAssessmentContext? _assessment;
    private PlayerValues? _playerValues;
    private readonly List<GearEntry> _equipped = new();
    private readonly List<GearEntry> _carried = new();
    private readonly List<GearEntry> _nextEquipped = new();
    private readonly List<GearEntry> _nextCarried = new();

    private readonly record struct PlayerValues(int Level, int MaxHealth, ArchetypeType Type, decimal Attack, decimal Magic, decimal Defense, decimal Resistance);
    private readonly record struct GearValues(int Slot, int Level, int Durability, int Attack, int Defense, int Resistance, DamageType? DamageType,
        ElementType? Element, int RunePower, decimal BuyPrice, decimal SellPrice, decimal EnchantmentPrice, decimal Weight,
        bool Equipped, bool HasInventory, bool HasMonster);
    private readonly record struct GearEntry(Item Item, GearValues Values);
    private readonly record struct QuoteEntry(GearValues Values, EquipmentInvestmentCandidate? Quote);

    public DiagnosticMerchantInvestmentContext(Player player, EquipmentInvestmentContext context, CombatPolicy policy, AdaptiveProgressionOptions options, int targetDurability)
    {
        _player = player ?? throw new ArgumentNullException(nameof(player));
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _policy = policy;
        _targetDurability = targetDurability;
    }

    private static GearValues Capture(Item item)
    {
        var weapon = item as Weapon;
        var armor = item as Armor;
        var equippable = item as IEquippable;
        return new GearValues(DiagnosticEquipmentInvestmentHelper.GetSlot(item), item.RequiredLevel, item.Durability,
            weapon?.AttackPower ?? 0, armor?.DefensePower ?? 0, armor?.Resistance ?? 0, weapon?.DamageType,
            equippable?.EquippedRune?.InventoryRune.Rune.Element, weapon?.GetEquippedRuneElementalPower() ?? armor?.GetEquippedRuneElementalPower() ?? 0,
            item.GetBuyPrice(), item.GetSellPrice(), item is IEnchantable enchantable ? enchantable.GetEnchantmentPrice() : 0M,
            item.Weight, equippable?.IsEquipped() ?? false, item.Inventory != null, item.Monster != null);
    }

    private static bool Matches(List<GearEntry> previous, List<GearEntry> current)
    {
        if (previous.Count != current.Count) return false;
        for (var i = 0; i < previous.Count; i++)
            if (!ReferenceEquals(previous[i].Item, current[i].Item) || previous[i].Values != current[i].Values) return false;
        return true;
    }

    /// <summary>Establish a stable batch boundary. Consumable-only changes and gold spending do not invalidate combat quotes.</summary>
    public void Refresh()
    {
        using var profile = DiagnosticProfiler.Measure(ProfileArea.MerchantInvestmentStateRefresh, allocations: true);
        var archetype = _player.Archetype;
        var values = new PlayerValues(_player.Level, _player.MaxHealth, archetype.ArchetypeType, archetype.AttackBonus, archetype.MagicBonus, archetype.DefenseBonus, archetype.ResistanceBonus);
        _nextEquipped.Clear();
        _nextCarried.Clear();
        foreach (var item in _player.Equipment)
            if (item is Item gear && gear is (Weapon or Armor)) _nextEquipped.Add(new GearEntry(gear, Capture(gear)));
        foreach (var item in _player.Inventory.Items)
            if (item is Weapon or Armor) _nextCarried.Add(new GearEntry(item, Capture(item)));
        if (_playerValues.HasValue && _playerValues.Value == values && Matches(_equipped, _nextEquipped) && Matches(_carried, _nextCarried))
        {
            DiagnosticProfiler.Add(ProfileCount.MerchantInvestmentStateReuses);
            return;
        }
        Invalidate();
        _playerValues = values;
        _equipped.AddRange(_nextEquipped);
        _carried.AddRange(_nextCarried);
        DiagnosticProfiler.Add(ProfileCount.MerchantInvestmentStateBuilds);
    }

    /// <summary>Discard all hypothetical results before/after a committed equipment mutation.</summary>
    public void Invalidate()
    {
        if (_assessment != null || _purchases.Count != 0 || _enchantments.Count != 0)
            DiagnosticProfiler.Add(ProfileCount.MerchantInvestmentCacheInvalidations);
        _assessment = null;
        _purchases.Clear();
        _enchantments.Clear();
        _playerValues = null;
        _equipped.Clear();
        _carried.Clear();
    }

    private DiagnosticLoadoutAssessmentContext Assessment
    {
        get
        {
            if (!_playerValues.HasValue) Refresh();
            return _assessment ??= new DiagnosticLoadoutAssessmentContext(_player, _context, _targetDurability);
        }
    }

    public EquipmentCombatProjection GetBaseline() => Assessment.GetBaseline();

    public EquipmentInvestmentCandidate? EvaluatePurchase(Item item) => GetQuote(item, false);
    public EquipmentInvestmentCandidate? EvaluateEnchantment(Item item) => GetQuote(item, true);

    private EquipmentInvestmentCandidate? GetQuote(Item item, bool enchantment)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item is not (Weapon or Armor)) return null;
        if (!_playerValues.HasValue) Refresh();
        using var profile = DiagnosticProfiler.Measure(ProfileArea.MerchantInvestmentQuote, allocations: true);
        var cache = enchantment ? _enchantments : _purchases;
        var values = Capture(item);
        if (cache.TryGetValue(item, out var entry))
        {
            if (entry.Values == values)
            {
                DiagnosticProfiler.Add(enchantment ? ProfileCount.EnchantmentQuoteCacheHits : ProfileCount.PurchaseQuoteCacheHits);
                if (entry.Quote == null) DiagnosticProfiler.Add(ProfileCount.RejectedInvestmentQuoteCacheHits);
                return entry.Quote;
            }
            // Offer mutation invalidates its prior projection as well as its complete quote.
            // Conservative full reset also handles a changed equipped enchantment target.
            Invalidate();
            Refresh();
        }
        DiagnosticProfiler.Add(enchantment ? ProfileCount.EnchantmentQuoteCacheMisses : ProfileCount.PurchaseQuoteCacheMisses);
        var quote = enchantment
            ? DiagnosticEquipmentInvestmentHelper.EvaluateEnchantment(_player, item, _context, _options, _targetDurability, Assessment)
            : DiagnosticEquipmentInvestmentHelper.EvaluatePurchase(_player, item, _context, _policy, _options, _targetDurability, Assessment);
        if (enchantment) Assessment.ReleaseEnchantmentProjections(item);
        cache[item] = new QuoteEntry(values, quote);
        return quote;
    }
}
