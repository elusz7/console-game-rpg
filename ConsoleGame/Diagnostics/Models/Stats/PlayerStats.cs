using ConsoleGameEntities.Models.PlayableCharacters;
using ConsoleGameEntities.Models.Items;
using static ConsoleGame.Diagnostics.Progression.DiagnosticLoadoutHelper;
using static ConsoleGameEntities.Models.Enums.ModelEnums;
using static ConsoleGame.Diagnostics.Models.DiagnosticStatisticsHelper;

using Metric = ConsoleGame.Diagnostics.Models.DiagnosticMetric;

namespace ConsoleGame.Diagnostics.Models.Stats;

public sealed class PlayerStats
    {
        public readonly Metric HP = new(),
            Attack = new(),
            Magic = new(),
            Defense = new(),
            Resistance = new(),
            Speed = new(),
            Dodge = new();

        public readonly Metric Resource = new(),
            Recovery = new(),
            AtkBonus = new(),
            MagBonus = new(),
            DefBonus = new(),
            ResBonus = new();

        public readonly Metric WeaponLevel = new(),
            WeaponPower = new(),
            ArmorLevel = new(),
            Slots = new(),
            WeaponRunePower = new(),
            ArmorRunes = new();

        public readonly Metric EnchantedItems = new(),
            EnchantmentCost = new(),
            SourceWeaponLevel = new(),
            RuneTier = new();

        public readonly Dictionary<string, int> RuneDistribution = new();

        public void Add(Player p, Loadout gear)
        {
            var w = gear.Weapon;
            HP.Add(p.MaxHealth);
            Attack.Add(p.GetStat(StatType.Attack));
            Magic.Add(p.GetStat(StatType.Magic));
            Defense.Add(p.GetStat(StatType.Defense));
            Resistance.Add(p.GetStat(StatType.Resistance));
            Speed.Add(p.GetStat(StatType.Speed));
            Dodge.Add(100 * p.GetEffectiveDodgeChance());
            Resource.Add(p.Archetype.MaxResource);
            Recovery.Add(p.Archetype.RecoveryRate);
            AtkBonus.Add(p.Archetype.AttackBonus);
            MagBonus.Add(p.Archetype.MagicBonus);
            DefBonus.Add(p.Archetype.DefenseBonus);
            ResBonus.Add(p.Archetype.ResistanceBonus);
            WeaponLevel.Add(w.RequiredLevel);
            WeaponPower.Add(w.AttackPower);
            SourceWeaponLevel.Add(gear.SourceWeaponLevel);
            var armor = gear.Items.OfType<Armor>().ToList();
            Slots.Add(armor.Count);
            if (armor.Count > 0) ArmorLevel.Add((decimal)armor.Average(a => a.RequiredLevel));
            WeaponRunePower.Add(w.GetEquippedRuneElementalPower());
            ArmorRunes.Add(armor.Count(a => a.RuneEquipped()));
            EnchantedItems.Add(gear.EnchantedCount);
            EnchantmentCost.Add(gear.EnchantCost);
            if (w.EquippedRune is { } rune)
            {
                RuneTier.Add(rune.Tier);
                Increment(RuneDistribution,
                    $"{rune.InventoryRune.Rune.Element}/{rune.InventoryRune.Rune.Rarity}/T{rune.Tier}");
            }
        }
    }