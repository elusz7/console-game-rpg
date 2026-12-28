using Microsoft.EntityFrameworkCore.Migrations;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

#nullable disable

namespace ConsoleGameEntities.Migrations;

/// <inheritdoc />
public partial class ExpandItemSeedData : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.InsertData(
            table: "Items",
            columns: new[]
            {
                "Name", "Description", "Value", "Durability", "Weight",
                "RequiredLevel", "ItemType", "AttackPower", "DamageType",
                "IsCore", "Equipped"
            },
            values: new object[,]
            {
                // Level 11
                {
                    "Runeforged Greatsword",
                    "A broad blade etched with intricate runes, forged for powerful sweeping cuts.", 158.34M, 8, 16.50M,
                    11, ItemType.Weapon.ToString(), 68, (int)DamageType.Martial, true, false
                },
                {
                    "Glyphblade", "A balanced sword etched with intricate runes, crafted for swift strikes.", 165.14M,
                    7, 15.40M, 11, ItemType.Weapon.ToString(), 73, (int)DamageType.Martial, true, false
                },
                {
                    "Runic Sabre", "A slender blade etched with intricate runes, designed for precise attacks.",
                    173.64M, 7, 14.20M, 11, ItemType.Weapon.ToString(), 78, (int)DamageType.Martial, true, false
                },
                {
                    "Glyphbound Pike", "A long spear etched with intricate runes, with a finely honed point.", 188.94M,
                    6, 17.00M, 11, ItemType.Weapon.ToString(), 88, (int)DamageType.Martial, true, false
                },
                {
                    "Runesteel Halberd",
                    "A reinforced polearm etched with intricate runes, built for reach and control.", 183.84M, 7,
                    17.50M, 11, ItemType.Weapon.ToString(), 84, (int)DamageType.Martial, true, false
                },
                {
                    "Wardens Glaive", "A curved polearm etched with intricate runes, suited to sweeping strikes.",
                    168.54M, 7, 16.90M, 11, ItemType.Weapon.ToString(), 75, (int)DamageType.Martial, true, false
                },
                {
                    "Runebreaker Axe", "A heavy axe etched with intricate runes, with a broad cutting edge.", 180.44M,
                    7, 18.20M, 11, ItemType.Weapon.ToString(), 82, (int)DamageType.Martial, true, false
                },
                {
                    "Glyphhammer", "A massive hammer etched with intricate runes, balanced around its weighted head.",
                    173.64M, 3, 18.70M, 11, ItemType.Weapon.ToString(), 82, (int)DamageType.Martial, true, false
                },
                {
                    "Runestone Mace", "A reinforced mace etched with intricate runes, with a dense striking head.",
                    185.54M, 6, 17.80M, 11, ItemType.Weapon.ToString(), 86, (int)DamageType.Martial, true, false
                },
                {
                    "Runic Longbow", "A tall bow etched with intricate runes, with strong and flexible limbs.", 160.04M,
                    5, 16.00M, 11, ItemType.Weapon.ToString(), 72, (int)DamageType.Martial, true, false
                },
                {
                    "Glyphwood Recurve", "A compact bow etched with intricate runes, shaped for a smooth draw.",
                    182.14M, 5, 15.60M, 11, ItemType.Weapon.ToString(), 85, (int)DamageType.Martial, true, false
                },
                {
                    "Runesteel Crossbow",
                    "A sturdy crossbow etched with intricate runes, fitted with a precise mechanism.", 166.84M, 3,
                    17.20M, 11, ItemType.Weapon.ToString(), 78, (int)DamageType.Martial, true, false
                },
                {
                    "Wand of Inscription", "A slender wand etched with intricate runes, made to focus magical energy.",
                    166.84M, 3, 13.70M, 11, ItemType.Weapon.ToString(), 78, (int)DamageType.Magical, true, false
                },
                {
                    "Rod of Binding", "A polished rod etched with intricate runes, crafted as a magical conduit.",
                    195.74M, 3, 14.70M, 11, ItemType.Weapon.ToString(), 95, (int)DamageType.Magical, true, false
                },
                {
                    "Scepter of Wards", "An ornate scepter etched with intricate runes, crowned with a luminous stone.",
                    158.34M, 6, 15.60M, 11, ItemType.Weapon.ToString(), 70, (int)DamageType.Magical, true, false
                },
                {
                    "Runebound Staff", "A long staff etched with intricate runes, designed to channel magic.", 190.64M,
                    3, 16.80M, 11, ItemType.Weapon.ToString(), 92, (int)DamageType.Magical, true, false
                },
                {
                    "Orb of Glyphs", "A smooth orb etched with intricate runes, held as a focus for spellcasting.",
                    156.64M, 3, 14.90M, 11, ItemType.Weapon.ToString(), 72, (int)DamageType.Magical, true, false
                },
                // Level 13
                {
                    "Frostfire Blade",
                    "A broad blade inlaid with elemental crystals, forged for powerful sweeping cuts.", 225.55M, 7,
                    18.20M, 13, ItemType.Weapon.ToString(), 105, (int)DamageType.Martial, true, false
                },
                {
                    "Ember Sabre", "A balanced sword inlaid with elemental crystals, crafted for swift strikes.",
                    225.55M, 6, 17.10M, 13, ItemType.Weapon.ToString(), 106, (int)DamageType.Martial, true, false
                },
                {
                    "Glacial Rapier", "A slender blade inlaid with elemental crystals, designed for precise attacks.",
                    213.65M, 8, 15.90M, 13, ItemType.Weapon.ToString(), 97, (int)DamageType.Martial, true, false
                },
                {
                    "Tempest Spear", "A long spear inlaid with elemental crystals, with a finely honed point.", 234.05M,
                    7, 18.70M, 13, ItemType.Weapon.ToString(), 110, (int)DamageType.Martial, true, false
                },
                {
                    "Tidal Trident",
                    "A reinforced polearm inlaid with elemental crystals, built for reach and control.", 218.75M, 4,
                    19.20M, 13, ItemType.Weapon.ToString(), 104, (int)DamageType.Martial, true, false
                },
                {
                    "Thunder Glaive", "A curved polearm inlaid with elemental crystals, suited to sweeping strikes.",
                    232.35M, 4, 18.60M, 13, ItemType.Weapon.ToString(), 112, (int)DamageType.Martial, true, false
                },
                {
                    "Volcanic Axe", "A heavy axe inlaid with elemental crystals, with a broad cutting edge.", 189.85M,
                    7, 19.90M, 13, ItemType.Weapon.ToString(), 84, (int)DamageType.Martial, true, false
                },
                {
                    "Earthshaker Maul",
                    "A massive hammer inlaid with elemental crystals, balanced around its weighted head.", 215.35M, 4,
                    20.40M, 13, ItemType.Weapon.ToString(), 102, (int)DamageType.Martial, true, false
                },
                {
                    "Frostbound Mace", "A reinforced mace inlaid with elemental crystals, with a dense striking head.",
                    188.15M, 4, 19.50M, 13, ItemType.Weapon.ToString(), 86, (int)DamageType.Martial, true, false
                },
                {
                    "Gale Longbow", "A tall bow inlaid with elemental crystals, with strong and flexible limbs.",
                    227.25M, 4, 17.70M, 13, ItemType.Weapon.ToString(), 109, (int)DamageType.Martial, true, false
                },
                {
                    "Emberwood Bow", "A compact bow inlaid with elemental crystals, shaped for a smooth draw.", 232.35M,
                    3, 17.30M, 13, ItemType.Weapon.ToString(), 113, (int)DamageType.Martial, true, false
                },
                {
                    "Stormglass Crossbow",
                    "A sturdy crossbow inlaid with elemental crystals, fitted with a precise mechanism.", 230.65M, 8,
                    18.90M, 13, ItemType.Weapon.ToString(), 107, (int)DamageType.Martial, true, false
                },
                {
                    "Wand of Cinders", "A slender wand inlaid with elemental crystals, made to focus magical energy.",
                    222.15M, 3, 15.40M, 13, ItemType.Weapon.ToString(), 107, (int)DamageType.Magical, true, false
                },
                {
                    "Rod of Rime", "A polished rod inlaid with elemental crystals, crafted as a magical conduit.",
                    242.55M, 6, 16.40M, 13, ItemType.Weapon.ToString(), 116, (int)DamageType.Magical, true, false
                },
                {
                    "Scepter of Tides",
                    "An ornate scepter inlaid with elemental crystals, crowned with a luminous stone.", 228.95M, 3,
                    17.30M, 13, ItemType.Weapon.ToString(), 111, (int)DamageType.Magical, true, false
                },
                {
                    "Staff of the Tempest", "A long staff inlaid with elemental crystals, designed to channel magic.",
                    232.35M, 6, 18.50M, 13, ItemType.Weapon.ToString(), 110, (int)DamageType.Magical, true, false
                },
                {
                    "Orb of Confluence",
                    "A smooth orb inlaid with elemental crystals, held as a focus for spellcasting.", 217.05M, 6,
                    16.60M, 13, ItemType.Weapon.ToString(), 101, (int)DamageType.Magical, true, false
                },
                // Level 15
                {
                    "Phoenix Talon",
                    "A broad blade fashioned from legendary beast materials, forged for powerful sweeping cuts.",
                    262.28M, 6, 19.90M, 15, ItemType.Weapon.ToString(), 124, (int)DamageType.Martial, true, false
                },
                {
                    "Dragonfang Sword",
                    "A balanced sword fashioned from legendary beast materials, crafted for swift strikes.", 201.08M, 4,
                    18.80M, 15, ItemType.Weapon.ToString(), 90, (int)DamageType.Martial, true, false
                },
                {
                    "Griffin Claw",
                    "A slender blade fashioned from legendary beast materials, designed for precise attacks.", 209.58M,
                    4, 17.60M, 15, ItemType.Weapon.ToString(), 95, (int)DamageType.Martial, true, false
                },
                {
                    "Leviathan Harpoon",
                    "A long spear fashioned from legendary beast materials, with a finely honed point.", 248.68M, 3,
                    20.40M, 15, ItemType.Weapon.ToString(), 119, (int)DamageType.Martial, true, false
                },
                {
                    "Hydra Pike",
                    "A reinforced polearm fashioned from legendary beast materials, built for reach and control.",
                    252.08M, 6, 20.90M, 15, ItemType.Weapon.ToString(), 118, (int)DamageType.Martial, true, false
                },
                {
                    "Wyvern Halberd",
                    "A curved polearm fashioned from legendary beast materials, suited to sweeping strikes.", 272.48M,
                    3, 20.30M, 15, ItemType.Weapon.ToString(), 133, (int)DamageType.Martial, true, false
                },
                {
                    "Behemoth Axe", "A heavy axe fashioned from legendary beast materials, with a broad cutting edge.",
                    277.58M, 8, 21.60M, 15, ItemType.Weapon.ToString(), 131, (int)DamageType.Martial, true, false
                },
                {
                    "Titan Maul",
                    "A massive hammer fashioned from legendary beast materials, balanced around its weighted head.",
                    216.38M, 5, 22.10M, 15, ItemType.Weapon.ToString(), 98, (int)DamageType.Martial, true, false
                },
                {
                    "Basilisk Mace",
                    "A reinforced mace fashioned from legendary beast materials, with a dense striking head.", 235.08M,
                    6, 21.20M, 15, ItemType.Weapon.ToString(), 108, (int)DamageType.Martial, true, false
                },
                {
                    "Griffin Wingbow",
                    "A tall bow fashioned from legendary beast materials, with strong and flexible limbs.", 246.98M, 6,
                    19.40M, 15, ItemType.Weapon.ToString(), 115, (int)DamageType.Martial, true, false
                },
                {
                    "Phoenix Recurve",
                    "A compact bow fashioned from legendary beast materials, shaped for a smooth draw.", 219.78M, 5,
                    19.00M, 15, ItemType.Weapon.ToString(), 100, (int)DamageType.Martial, true, false
                },
                {
                    "Dragonbone Crossbow",
                    "A sturdy crossbow fashioned from legendary beast materials, fitted with a precise mechanism.",
                    252.08M, 6, 20.60M, 15, ItemType.Weapon.ToString(), 118, (int)DamageType.Martial, true, false
                },
                {
                    "Wand of the Phoenix",
                    "A slender wand fashioned from legendary beast materials, made to focus magical energy.", 235.08M,
                    5, 17.10M, 15, ItemType.Weapon.ToString(), 109, (int)DamageType.Magical, true, false
                },
                {
                    "Rod of the Hydra",
                    "A polished rod fashioned from legendary beast materials, crafted as a magical conduit.", 211.28M,
                    8, 18.10M, 15, ItemType.Weapon.ToString(), 92, (int)DamageType.Magical, true, false
                },
                {
                    "Scepter of the Sphinx",
                    "An ornate scepter fashioned from legendary beast materials, crowned with a luminous stone.",
                    221.48M, 3, 19.00M, 15, ItemType.Weapon.ToString(), 103, (int)DamageType.Magical, true, false
                },
                {
                    "Staff of the World Tree",
                    "A long staff fashioned from legendary beast materials, designed to channel magic.", 275.88M, 5,
                    20.20M, 15, ItemType.Weapon.ToString(), 133, (int)DamageType.Magical, true, false
                },
                {
                    "Orb of the Chimera",
                    "A smooth orb fashioned from legendary beast materials, held as a focus for spellcasting.", 214.68M,
                    6, 18.30M, 15, ItemType.Weapon.ToString(), 96, (int)DamageType.Magical, true, false
                },
                // Level 17
                {
                    "Astral Reaver",
                    "A broad blade flecked with shimmering star-metal, forged for powerful sweeping cuts.", 237.90M, 6,
                    21.60M, 17, ItemType.Weapon.ToString(), 106, (int)DamageType.Martial, true, false
                },
                {
                    "Comet Sabre", "A balanced sword flecked with shimmering star-metal, crafted for swift strikes.",
                    285.50M, 6, 20.50M, 17, ItemType.Weapon.ToString(), 134, (int)DamageType.Martial, true, false
                },
                {
                    "Moonsteel Rapier",
                    "A slender blade flecked with shimmering star-metal, designed for precise attacks.", 302.50M, 6,
                    19.30M, 17, ItemType.Weapon.ToString(), 144, (int)DamageType.Martial, true, false
                },
                {
                    "Meteor Lance", "A long spear flecked with shimmering star-metal, with a finely honed point.",
                    244.70M, 3, 22.10M, 17, ItemType.Weapon.ToString(), 113, (int)DamageType.Martial, true, false
                },
                {
                    "Nebula Glaive",
                    "A reinforced polearm flecked with shimmering star-metal, built for reach and control.", 300.80M, 6,
                    22.60M, 17, ItemType.Weapon.ToString(), 143, (int)DamageType.Martial, true, false
                },
                {
                    "Eclipse Halberd",
                    "A curved polearm flecked with shimmering star-metal, suited to sweeping strikes.", 236.20M, 5,
                    22.00M, 17, ItemType.Weapon.ToString(), 106, (int)DamageType.Martial, true, false
                },
                {
                    "Starfall Axe", "A heavy axe flecked with shimmering star-metal, with a broad cutting edge.",
                    239.60M, 3, 23.30M, 17, ItemType.Weapon.ToString(), 110, (int)DamageType.Martial, true, false
                },
                {
                    "Meteorite Maul",
                    "A massive hammer flecked with shimmering star-metal, balanced around its weighted head.", 273.60M,
                    4, 23.80M, 17, ItemType.Weapon.ToString(), 129, (int)DamageType.Martial, true, false
                },
                {
                    "Voidiron Mace",
                    "A reinforced mace flecked with shimmering star-metal, with a dense striking head.", 278.70M, 5,
                    22.90M, 17, ItemType.Weapon.ToString(), 131, (int)DamageType.Martial, true, false
                },
                {
                    "Constellation Bow",
                    "A tall bow flecked with shimmering star-metal, with strong and flexible limbs.", 246.40M, 3,
                    21.10M, 17, ItemType.Weapon.ToString(), 114, (int)DamageType.Martial, true, false
                },
                {
                    "Moonshadow Recurve", "A compact bow flecked with shimmering star-metal, shaped for a smooth draw.",
                    283.80M, 7, 20.70M, 17, ItemType.Weapon.ToString(), 132, (int)DamageType.Martial, true, false
                },
                {
                    "Starlight Crossbow",
                    "A sturdy crossbow flecked with shimmering star-metal, fitted with a precise mechanism.", 241.30M,
                    8, 22.30M, 17, ItemType.Weapon.ToString(), 106, (int)DamageType.Martial, true, false
                },
                {
                    "Wand of the Zenith",
                    "A slender wand flecked with shimmering star-metal, made to focus magical energy.", 300.80M, 6,
                    18.80M, 17, ItemType.Weapon.ToString(), 143, (int)DamageType.Magical, true, false
                },
                {
                    "Rod of the Pulsar",
                    "A polished rod flecked with shimmering star-metal, crafted as a magical conduit.", 249.80M, 8,
                    19.80M, 17, ItemType.Weapon.ToString(), 111, (int)DamageType.Magical, true, false
                },
                {
                    "Scepter of the Eclipse",
                    "An ornate scepter flecked with shimmering star-metal, crowned with a luminous stone.", 266.80M, 3,
                    20.70M, 17, ItemType.Weapon.ToString(), 126, (int)DamageType.Magical, true, false
                },
                {
                    "Staff of the Firmament",
                    "A long staff flecked with shimmering star-metal, designed to channel magic.", 302.50M, 7, 21.90M,
                    17, ItemType.Weapon.ToString(), 143, (int)DamageType.Magical, true, false
                },
                {
                    "Orb of the Cosmos",
                    "A smooth orb flecked with shimmering star-metal, held as a focus for spellcasting.", 297.40M, 5,
                    20.00M, 17, ItemType.Weapon.ToString(), 142, (int)DamageType.Magical, true, false
                },
                // Level 19
                {
                    "Eternity's Edge",
                    "A broad blade adorned with ancient celestial sigils, forged for powerful sweeping cuts.", 313.93M,
                    3, 23.30M, 19, ItemType.Weapon.ToString(), 150, (int)DamageType.Martial, true, false
                },
                {
                    "Dawnbringer Blade",
                    "A balanced sword adorned with ancient celestial sigils, crafted for swift strikes.", 322.43M, 7,
                    22.20M, 19, ItemType.Weapon.ToString(), 151, (int)DamageType.Martial, true, false
                },
                {
                    "Abyssal Rapier",
                    "A slender blade adorned with ancient celestial sigils, designed for precise attacks.", 283.33M, 5,
                    21.00M, 19, ItemType.Weapon.ToString(), 130, (int)DamageType.Martial, true, false
                },
                {
                    "Spear of the First Dawn",
                    "A long spear adorned with ancient celestial sigils, with a finely honed point.", 281.63M, 4,
                    23.80M, 19, ItemType.Weapon.ToString(), 130, (int)DamageType.Martial, true, false
                },
                {
                    "Oblivion Trident",
                    "A reinforced polearm adorned with ancient celestial sigils, built for reach and control.", 293.53M,
                    7, 24.30M, 19, ItemType.Weapon.ToString(), 134, (int)DamageType.Martial, true, false
                },
                {
                    "Celestial Judgment Glaive",
                    "A curved polearm adorned with ancient celestial sigils, suited to sweeping strikes.", 254.43M, 3,
                    23.70M, 19, ItemType.Weapon.ToString(), 115, (int)DamageType.Martial, true, false
                },
                {
                    "Worldcleaver Axe", "A heavy axe adorned with ancient celestial sigils, with a broad cutting edge.",
                    325.83M, 5, 25.00M, 19, ItemType.Weapon.ToString(), 155, (int)DamageType.Martial, true, false
                },
                {
                    "Hammer of Genesis",
                    "A massive hammer adorned with ancient celestial sigils, balanced around its weighted head.",
                    261.23M, 4, 25.50M, 19, ItemType.Weapon.ToString(), 118, (int)DamageType.Martial, true, false
                },
                {
                    "Mace of the Last Dusk",
                    "A reinforced mace adorned with ancient celestial sigils, with a dense striking head.", 285.03M, 4,
                    24.60M, 19, ItemType.Weapon.ToString(), 132, (int)DamageType.Martial, true, false
                },
                {
                    "Bow of Infinite Horizons",
                    "A tall bow adorned with ancient celestial sigils, with strong and flexible limbs.", 308.83M, 7,
                    22.80M, 19, ItemType.Weapon.ToString(), 143, (int)DamageType.Martial, true, false
                },
                {
                    "Seraphic Recurve",
                    "A compact bow adorned with ancient celestial sigils, shaped for a smooth draw.", 273.13M, 7,
                    22.40M, 19, ItemType.Weapon.ToString(), 122, (int)DamageType.Martial, true, false
                },
                {
                    "Crossbow of the Abyss",
                    "A sturdy crossbow adorned with ancient celestial sigils, fitted with a precise mechanism.",
                    342.83M, 5, 24.00M, 19, ItemType.Weapon.ToString(), 165, (int)DamageType.Martial, true, false
                },
                {
                    "Wand of Creation",
                    "A slender wand adorned with ancient celestial sigils, made to focus magical energy.", 346.23M, 7,
                    20.50M, 19, ItemType.Weapon.ToString(), 165, (int)DamageType.Magical, true, false
                },
                {
                    "Rod of Oblivion",
                    "A polished rod adorned with ancient celestial sigils, crafted as a magical conduit.", 315.63M, 5,
                    21.50M, 19, ItemType.Weapon.ToString(), 149, (int)DamageType.Magical, true, false
                },
                {
                    "Scepter of Eternity",
                    "An ornate scepter adorned with ancient celestial sigils, crowned with a luminous stone.", 339.43M,
                    8, 22.40M, 19, ItemType.Weapon.ToString(), 160, (int)DamageType.Magical, true, false
                },
                {
                    "Staff of the Eternal",
                    "A long staff adorned with ancient celestial sigils, designed to channel magic.", 293.53M, 8,
                    23.60M, 19, ItemType.Weapon.ToString(), 133, (int)DamageType.Magical, true, false
                },
                {
                    "Orb of the First Light",
                    "A smooth orb adorned with ancient celestial sigils, held as a focus for spellcasting.", 341.13M, 8,
                    21.70M, 19, ItemType.Weapon.ToString(), 161, (int)DamageType.Magical, true, false
                },
            });

        migrationBuilder.InsertData(
            table: "Items",
            columns: new[]
            {
                "Name", "Description", "Value", "Durability", "Weight",
                "RequiredLevel", "ItemType", "DefensePower", "Resistance",
                "ArmorType", "IsCore", "Equipped"
            },
            values: new object[,]
            {
                // ============================
                // Level 11 - Runeforged Armor
                // ============================

                // Arms
                {
                    "Runesteel Gauntlets",
                    "Heavy steel gauntlets engraved with protective runes that reinforce their metal plating.",
                    96.24M, 7, 23.65M, 11, ItemType.Armor.ToString(),
                    53, 16, (int)ArmorType.Arms, true, false
                },

                {
                    "Glyphbound Bracers",
                    "Bracers inscribed with intricate glyphs that shimmer with protective magical energy.",
                    93.64M, 5, 23.15M, 11, ItemType.Armor.ToString(),
                    19, 51, (int)ArmorType.Arms, true, false
                },

                // Chest
                {
                    "Runeforged Breastplate",
                    "A reinforced breastplate forged from runesteel and etched with ancient defensive inscriptions.",
                    104.34M, 8, 24.00M, 11, ItemType.Armor.ToString(),
                    57, 20, (int)ArmorType.Chest, true, false
                },

                {
                    "Runebound Vestments",
                    "Layered vestments woven with enchanted threads that form a network of protective runes.",
                    99.34M, 6, 23.20M, 11, ItemType.Armor.ToString(),
                    22, 53, (int)ArmorType.Chest, true, false
                },

                // Head
                {
                    "Helm of the Runekeeper",
                    "A sturdy helm adorned with ancient symbols of protection and endurance.",
                    92.14M, 6, 23.55M, 11, ItemType.Armor.ToString(),
                    50, 16, (int)ArmorType.Head, true, false
                },

                {
                    "Crown of Warding",
                    "An ornate crown engraved with interlocking glyphs that radiate a faint magical aura.",
                    94.44M, 5, 23.05M, 11, ItemType.Armor.ToString(),
                    15, 56, (int)ArmorType.Head, true, false
                },

                // Legs
                {
                    "Runesteel Greaves",
                    "Segmented leg armor reinforced with runic inscriptions and durable steel plates.",
                    99.44M, 7, 23.80M, 11, ItemType.Armor.ToString(),
                    55, 18, (int)ArmorType.Legs, true, false
                },

                {
                    "Glyphwoven Leggings",
                    "Flexible leggings embroidered with glowing symbols of magical protection.",
                    98.54M, 6, 23.30M, 11, ItemType.Armor.ToString(),
                    20, 54, (int)ArmorType.Legs, true, false
                },

                // ============================
                // Level 13 - Elemental Armor
                // ============================

                // Arms
                {
                    "Volcanic Gauntlets",
                    "Dark stone and metal gauntlets streaked with glowing veins resembling molten lava.",
                    112.65M, 7, 27.65M, 13, ItemType.Armor.ToString(),
                    62, 20, (int)ArmorType.Arms, true, false
                },

                {
                    "Tempest Bracers",
                    "Silver bracers set with elemental crystals that crackle with restrained storm energy.",
                    109.25M, 5, 27.15M, 13, ItemType.Armor.ToString(),
                    22, 60, (int)ArmorType.Arms, true, false
                },

                // Chest
                {
                    "Obsidian Plate Armor",
                    "Thick overlapping plates of polished obsidian reinforced with enchanted metal.",
                    121.55M, 8, 28.00M, 13, ItemType.Armor.ToString(),
                    68, 23, (int)ArmorType.Chest, true, false
                },

                {
                    "Frostfire Robes",
                    "Enchanted robes woven from fibers that shimmer with alternating frost and flame.",
                    115.75M, 6, 27.20M, 13, ItemType.Armor.ToString(),
                    26, 62, (int)ArmorType.Chest, true, false
                },

                // Head
                {
                    "Earthguard Helm",
                    "A heavy helmet crafted from stone-infused steel with a rugged crystalline surface.",
                    107.75M, 6, 27.55M, 13, ItemType.Armor.ToString(),
                    58, 20, (int)ArmorType.Head, true, false
                },

                {
                    "Circlet of Confluence",
                    "A delicate circlet set with crystals representing the convergence of elemental forces.",
                    110.85M, 5, 27.05M, 13, ItemType.Armor.ToString(),
                    18, 66, (int)ArmorType.Head, true, false
                },

                // Legs
                {
                    "Glacial Greaves",
                    "Reinforced greaves fashioned from crystalline ice and enchanted steel.",
                    115.85M, 7, 27.80M, 13, ItemType.Armor.ToString(),
                    65, 21, (int)ArmorType.Legs, true, false
                },

                {
                    "Tidewoven Leggings",
                    "Flowing enchanted leggings with shifting patterns reminiscent of ocean currents.",
                    114.95M, 6, 27.30M, 13, ItemType.Armor.ToString(),
                    23, 64, (int)ArmorType.Legs, true, false
                },

                // ============================
                // Level 15 - Mythical Armor
                // ============================

                // Arms
                {
                    "Titanforged Gauntlets",
                    "Massive gauntlets crafted in the likeness of armor once worn by legendary titans.",
                    128.38M, 7, 31.65M, 15, ItemType.Armor.ToString(),
                    72, 22, (int)ArmorType.Arms, true, false
                },

                {
                    "Phoenix Feather Bracers",
                    "Ornate bracers decorated with brilliant feathers from a mythical phoenix.",
                    125.78M, 5, 31.15M, 15, ItemType.Armor.ToString(),
                    26, 69, (int)ArmorType.Arms, true, false
                },

                // Chest
                {
                    "Leviathan Scale Armor",
                    "Overlapping scales harvested from a legendary sea creature and fashioned into formidable armor.",
                    138.88M, 8, 32.00M, 15, ItemType.Armor.ToString(),
                    78, 27, (int)ArmorType.Chest, true, false
                },

                {
                    "Vestments of the World Tree",
                    "Ancient vestments woven from enchanted fibers said to originate from the World Tree.",
                    133.08M, 6, 31.20M, 15, ItemType.Armor.ToString(),
                    30, 72, (int)ArmorType.Chest, true, false
                },

                // Head
                {
                    "Helm of the Behemoth",
                    "A formidable horned helmet carved from the hardened bones of a colossal beast.",
                    123.48M, 6, 31.55M, 15, ItemType.Armor.ToString(),
                    68, 22, (int)ArmorType.Head, true, false
                },

                {
                    "Crown of the Sphinx",
                    "A golden crown decorated with ancient symbols of wisdom and forgotten magic.",
                    127.38M, 5, 31.05M, 15, ItemType.Armor.ToString(),
                    21, 76, (int)ArmorType.Head, true, false
                },

                // Legs
                {
                    "Wyvernscale Greaves",
                    "Durable leg armor fashioned from overlapping scales of a mighty wyvern.",
                    132.38M, 7, 31.80M, 15, ItemType.Armor.ToString(),
                    75, 24, (int)ArmorType.Legs, true, false
                },

                {
                    "Griffinplume Leggings",
                    "Enchanted leggings lined with shimmering feathers from a legendary griffin.",
                    132.28M, 6, 31.30M, 15, ItemType.Armor.ToString(),
                    27, 74, (int)ArmorType.Legs, true, false
                },

                // ============================
                // Level 17 - Astral Armor
                // ============================

                // Arms
                {
                    "Meteorite Gauntlets",
                    "Heavy gauntlets forged from metal recovered from fallen stars.",
                    145.80M, 7, 35.65M, 17, ItemType.Armor.ToString(),
                    82, 26, (int)ArmorType.Arms, true, false
                },

                {
                    "Nebula Bracers",
                    "Translucent bracers containing swirling patterns resembling distant nebulae.",
                    141.60M, 5, 35.15M, 17, ItemType.Armor.ToString(),
                    29, 78, (int)ArmorType.Arms, true, false
                },

                // Chest
                {
                    "Starforged Plate Armor",
                    "Brilliant metallic armor forged from celestial ore and polished to a mirrorlike finish.",
                    156.30M, 8, 36.00M, 17, ItemType.Armor.ToString(),
                    88, 31, (int)ArmorType.Chest, true, false
                },

                {
                    "Robes of the Firmament",
                    "Dark flowing robes adorned with countless points of light resembling the night sky.",
                    150.50M, 6, 35.20M, 17, ItemType.Armor.ToString(),
                    34, 82, (int)ArmorType.Chest, true, false
                },

                // Head
                {
                    "Moonsteel Helm",
                    "A polished helmet fashioned from pale celestial metal that reflects a silvery glow.",
                    139.30M, 6, 35.55M, 17, ItemType.Armor.ToString(),
                    76, 26, (int)ArmorType.Head, true, false
                },

                {
                    "Crown of the Eclipse",
                    "A mysterious crown bearing a dark gemstone surrounded by a luminous golden ring.",
                    144.80M, 5, 35.05M, 17, ItemType.Armor.ToString(),
                    24, 87, (int)ArmorType.Head, true, false
                },

                // Legs
                {
                    "Voidiron Greaves",
                    "Dense leg armor forged from dark celestial metal that seems to absorb surrounding light.",
                    149.00M, 7, 35.80M, 17, ItemType.Armor.ToString(),
                    85, 27, (int)ArmorType.Legs, true, false
                },

                {
                    "Constellation Leggings",
                    "Enchanted leggings embroidered with shimmering patterns of distant constellations.",
                    148.90M, 6, 35.30M, 17, ItemType.Armor.ToString(),
                    31, 83, (int)ArmorType.Legs, true, false
                },

                // ============================
                // Level 19 - Divine and Abyssal Armor
                // ============================

                // Arms
                {
                    "Gauntlets of Genesis",
                    "Magnificent gauntlets forged from radiant metal said to predate the mortal world.",
                    160.93M, 7, 39.65M, 19, ItemType.Armor.ToString(),
                    91, 28, (int)ArmorType.Arms, true, false
                },

                {
                    "Bracers of Oblivion",
                    "Blackened bracers etched with mysterious inscriptions that pulse with otherworldly energy.",
                    157.53M, 5, 39.15M, 19, ItemType.Armor.ToString(),
                    32, 87, (int)ArmorType.Arms, true, false
                },

                // Chest
                {
                    "Aegis of the Eternal",
                    "An imposing suit of radiant armor crafted from metal believed to endure beyond the ages.",
                    173.83M, 8, 40.00M, 19, ItemType.Armor.ToString(),
                    99, 34, (int)ArmorType.Chest, true, false
                },

                {
                    "Vestments of the First Light",
                    "Magnificent vestments woven from luminous threads that glow with primordial radiance.",
                    167.23M, 6, 39.20M, 19, ItemType.Armor.ToString(),
                    38, 91, (int)ArmorType.Chest, true, false
                },

                // Head
                {
                    "Helm of Divine Judgment",
                    "A magnificent golden helm crowned with sharp radiant crests and intricate celestial designs.",
                    155.23M, 6, 39.55M, 19, ItemType.Armor.ToString(),
                    86, 28, (int)ArmorType.Head, true, false
                },

                {
                    "Crown of Eternity",
                    "An exquisite crown set with a gemstone whose depths appear endless.",
                    161.53M, 5, 39.05M, 19, ItemType.Armor.ToString(),
                    27, 97, (int)ArmorType.Head, true, false
                },

                // Legs
                {
                    "Greaves of the Last Dawn",
                    "Radiant leg armor adorned with golden inscriptions depicting the final sunrise.",
                    165.73M, 7, 39.80M, 19, ItemType.Armor.ToString(),
                    95, 30, (int)ArmorType.Legs, true, false
                },

                {
                    "Abyssal Leggings",
                    "Dark enchanted leggings woven from mysterious fibers that seem to vanish into shadow.",
                    165.63M, 6, 39.30M, 19, ItemType.Armor.ToString(),
                    34, 93, (int)ArmorType.Legs, true, false
                }
            });

        migrationBuilder.InsertData(
            table: "Items",
            columns: new[]
            {
                "Name", "Description", "Value", "Durability", "Weight",
                "RequiredLevel", "ItemType", "IsCore"
            },
            values: new object[,]
            {
                // ============================
                // Level 11 - Runeforged Valuables
                // ============================

                {
                    "Runic Amethyst Brooch",
                    "A deep violet amethyst surrounded by silver runes of forgotten origin.",
                    59.34M, 2, 3.15M, 11, ItemType.Valuable.ToString(), true
                },

                {
                    "Glyphbound Citrine Pendant",
                    "A golden citrine suspended within a delicate frame of interlocking glyphs.",
                    64.67M, 2, 3.42M, 11, ItemType.Valuable.ToString(), true
                },

                {
                    "Runesteel Ring with Peridot",
                    "A polished runesteel band crowned with a brilliant olive-green peridot.",
                    68.47M, 2, 2.85M, 11, ItemType.Valuable.ToString(), true
                },

                {
                    "Engraved Labradorite Talisman",
                    "An engraved stone that flashes blue and green whenever tilted toward the light.",
                    72.27M, 2, 4.12M, 11, ItemType.Valuable.ToString(), true
                },

                {
                    "Sapphire Runestone",
                    "A rich blue sapphire carved with tiny symbols that follow its crystalline facets.",
                    76.08M, 2, 3.65M, 11, ItemType.Valuable.ToString(), true
                },

                {
                    "Glyphwoven Garnet Choker",
                    "A fine silver necklace set with crimson garnets and intricate runic patterns.",
                    79.12M, 2, 4.20M, 11, ItemType.Valuable.ToString(), true
                },

                {
                    "Runebound Aquamarine Bracelet",
                    "Pale blue aquamarines linked together by bands of engraved white gold.",
                    82.92M, 2, 3.92M, 11, ItemType.Valuable.ToString(), true
                },

                {
                    "Runic Emerald Signet",
                    "A golden signet ring bearing a flawless emerald engraved with an ancient seal.",
                    87.49M, 2, 2.76M, 11, ItemType.Valuable.ToString(), true
                },

                {
                    "Runeforged Topaz Diadem",
                    "An elaborate diadem of engraved metal crowned with golden topaz gemstones.",
                    89.77M, 2, 4.75M, 11, ItemType.Valuable.ToString(), true
                },

                {
                    "Diamond Seal of the Runekeeper",
                    "A finely cut diamond mounted upon a ceremonial seal covered in minute inscriptions.",
                    92.05M, 2, 4.55M, 11, ItemType.Valuable.ToString(), true
                },

                // ============================
                // Level 13 - Elemental Valuables
                // ============================

                {
                    "Glacial Blue Topaz",
                    "An exceptionally clear blue topaz resembling a fragment of frozen glacial water.",
                    71.65M, 2, 3.10M, 13, ItemType.Valuable.ToString(), true
                },

                {
                    "Volcanic Obsidian Cameo",
                    "A polished obsidian carving surrounded by a delicate border of reddish gold.",
                    78.08M, 2, 3.82M, 13, ItemType.Valuable.ToString(), true
                },

                {
                    "Tempest Tanzanite Pendant",
                    "A violet-blue tanzanite whose changing colors resemble the gathering of a storm.",
                    82.67M, 2, 3.46M, 13, ItemType.Valuable.ToString(), true
                },

                {
                    "Emberheart Carnelian",
                    "A translucent orange-red carnelian polished into the shape of a flickering flame.",
                    87.26M, 2, 3.28M, 13, ItemType.Valuable.ToString(), true
                },

                {
                    "Tidal Aquamarine Necklace",
                    "Graduated aquamarine gemstones arranged along a silver chain resembling flowing water.",
                    91.85M, 2, 4.35M, 13, ItemType.Valuable.ToString(), true
                },

                {
                    "Earthbound Malachite Idol",
                    "A miniature idol carved from malachite with intricate bands of dark and light green.",
                    95.53M, 2, 4.84M, 13, ItemType.Valuable.ToString(), true
                },

                {
                    "Frostfire Tourmaline Ring",
                    "A two-colored tourmaline displaying icy blue and fiery pink within a platinum setting.",
                    100.12M, 2, 2.95M, 13, ItemType.Valuable.ToString(), true
                },

                {
                    "Stormglass Alexandrite",
                    "A faceted alexandrite shifting from green to reddish purple under changing light.",
                    105.63M, 2, 3.58M, 13, ItemType.Valuable.ToString(), true
                },

                {
                    "Prismatic Opal",
                    "A magnificent opal displaying brilliant flashes of nearly every color of the rainbow.",
                    108.39M, 2, 4.02M, 13, ItemType.Valuable.ToString(), true
                },

                {
                    "Elemental Crown of Confluence",
                    "A golden crown decorated with ruby, sapphire, emerald, topaz, amethyst and diamond.",
                    111.14M, 2, 4.96M, 13, ItemType.Valuable.ToString(), true
                },

                // ============================
                // Level 15 - Mythical Valuables
                // ============================

                {
                    "Griffin's Eye Chrysoberyl",
                    "A golden-green cat's-eye chrysoberyl with a luminous band resembling a griffin's pupil.",
                    84.34M, 2, 3.24M, 15, ItemType.Valuable.ToString(), true
                },

                {
                    "Wyvernscale Jade Pendant",
                    "Deep green jade carved into the overlapping scales of a mythical wyvern.",
                    91.91M, 2, 3.74M, 15, ItemType.Valuable.ToString(), true
                },

                {
                    "Sphinx's Lapis Lazuli Amulet",
                    "A deep blue amulet decorated with golden flecks and the likeness of an ancient sphinx.",
                    97.31M, 2, 4.18M, 15, ItemType.Valuable.ToString(), true
                },

                {
                    "Leviathan Pearl",
                    "An unusually large iridescent pearl rumored to have come from a legendary sea creature.",
                    102.72M, 2, 4.52M, 15, ItemType.Valuable.ToString(), true
                },

                {
                    "Phoenix Ember Jewel",
                    "A vivid orange spessartine garnet cut into the shape of a rising phoenix.",
                    108.13M, 2, 3.86M, 15, ItemType.Valuable.ToString(), true
                },

                {
                    "Dragonblood Spinel Ring",
                    "A brilliant blood-red spinel mounted between two sculpted golden dragon claws.",
                    112.45M, 2, 3.05M, 15, ItemType.Valuable.ToString(), true
                },

                {
                    "Morganite Blossom of the World Tree",
                    "A delicate pink morganite carved into a blossom and framed by golden branches.",
                    117.86M, 2, 4.27M, 15, ItemType.Valuable.ToString(), true
                },

                {
                    "Hydra's Emerald Medallion",
                    "A ceremonial medallion bearing seven emerald-eyed serpent heads.",
                    124.35M, 2, 4.70M, 15, ItemType.Valuable.ToString(), true
                },

                {
                    "Titan's Golden Beryl Torque",
                    "A thick golden necklace decorated with exceptionally large heliodor gemstones.",
                    127.59M, 2, 4.88M, 15, ItemType.Valuable.ToString(), true
                },

                {
                    "Diadem of the Chimera",
                    "A royal diadem combining crimson rubies, golden sapphires and violet amethysts.",
                    130.83M, 2, 4.95M, 15, ItemType.Valuable.ToString(), true
                },

                // ============================
                // Level 17 - Astral Valuables
                // ============================

                {
                    "Moonshadow Moonstone",
                    "A translucent moonstone with a silvery glow that drifts beneath its polished surface.",
                    97.37M, 2, 3.18M, 17, ItemType.Valuable.ToString(), true
                },

                {
                    "Comet-Trail Iolite Pendant",
                    "A violet-blue iolite suspended from a sweeping silver setting resembling a comet's tail.",
                    106.11M, 2, 3.52M, 17, ItemType.Valuable.ToString(), true
                },

                {
                    "Nebula Rhodolite Brooch",
                    "A raspberry-purple garnet surrounded by tiny diamonds arranged like distant stars.",
                    112.36M, 2, 3.90M, 17, ItemType.Valuable.ToString(), true
                },

                {
                    "Astral Star Sapphire",
                    "A deep blue cabochon sapphire displaying a luminous six-rayed star across its surface.",
                    118.60M, 2, 3.72M, 17, ItemType.Valuable.ToString(), true
                },

                {
                    "Eclipse Black Diamond Ring",
                    "A black diamond encircled by a thin halo of polished yellow gold.",
                    124.84M, 2, 2.94M, 17, ItemType.Valuable.ToString(), true
                },

                {
                    "Celestial Sunstone Medallion",
                    "A golden-orange sunstone filled with shimmering inclusions resembling scattered starlight.",
                    129.83M, 2, 4.08M, 17, ItemType.Valuable.ToString(), true
                },

                {
                    "Constellation Tanzanite Necklace",
                    "An intricate necklace connecting violet-blue tanzanites in the shapes of ancient constellations.",
                    136.07M, 2, 4.56M, 17, ItemType.Valuable.ToString(), true
                },

                {
                    "Voidbound Black Opal",
                    "An extraordinary black opal whose brilliant flashes resemble stars against a dark sky.",
                    143.57M, 2, 4.12M, 17, ItemType.Valuable.ToString(), true
                },

                {
                    "Fragment of a Fallen Star",
                    "A rare meteorite fragment containing polished crystals of golden-green peridot.",
                    147.31M, 2, 4.73M, 17, ItemType.Valuable.ToString(), true
                },

                {
                    "Diadem of the Firmament",
                    "A platinum diadem bearing diamonds, moonstones and star sapphires in a celestial pattern.",
                    151.06M, 2, 4.92M, 17, ItemType.Valuable.ToString(), true
                },

                // ============================
                // Level 19 - Divine and Abyssal Valuables
                // ============================

                {
                    "Seraphic White Sapphire",
                    "A perfectly clear white sapphire cut into the likeness of six radiant wings.",
                    110.72M, 2, 3.26M, 19, ItemType.Valuable.ToString(), true
                },

                {
                    "Abyssal Onyx Reliquary",
                    "An intricately carved black onyx reliquary decorated with delicate platinum filigree.",
                    120.66M, 2, 4.65M, 19, ItemType.Valuable.ToString(), true
                },

                {
                    "Padparadscha of the First Dawn",
                    "An exceptionally rare pink-orange sapphire whose colors recall the first light of sunrise.",
                    127.76M, 2, 3.54M, 19, ItemType.Valuable.ToString(), true
                },

                {
                    "Oblivion Alexandrite Talisman",
                    "A large alexandrite framed by dark metal, changing from deep green to blood-red.",
                    134.85M, 2, 4.16M, 19, ItemType.Valuable.ToString(), true
                },

                {
                    "Divine Imperial Topaz",
                    "A magnificent golden-orange imperial topaz with subtle flashes of rose-colored light.",
                    141.95M, 2, 3.82M, 19, ItemType.Valuable.ToString(), true
                },

                {
                    "Eternal Paraiba Tourmaline",
                    "A remarkable neon-blue tourmaline mounted within an elaborate setting of white gold.",
                    147.63M, 2, 3.68M, 19, ItemType.Valuable.ToString(), true
                },

                {
                    "Ruby of Divine Judgment",
                    "A flawless crimson ruby surrounded by diamonds arranged in the shape of a radiant sun.",
                    154.73M, 2, 4.32M, 19, ItemType.Valuable.ToString(), true
                },

                {
                    "Abyssal Crown of Black Diamonds",
                    "An imposing platinum crown set with black diamonds and deep crimson spinels.",
                    163.24M, 2, 4.85M, 19, ItemType.Valuable.ToString(), true
                },

                {
                    "Emerald of Eternal Genesis",
                    "An extraordinary emerald of vivid green, enclosed within a sculpture of golden roots.",
                    167.50M, 2, 4.48M, 19, ItemType.Valuable.ToString(), true
                },

                {
                    "Heart of Creation",
                    "An enormous heart-shaped pink diamond surrounded by gemstones representing the six elements.",
                    171.76M, 2, 4.98M, 19, ItemType.Valuable.ToString(), true
                }
            });

        migrationBuilder.InsertData(
            table: "Items",
            columns: new[]
            {
                "Name", "Description", "Value", "Durability", "Weight",
                "RequiredLevel", "ItemType", "Power", "ConsumableType",
                "IsCore"
            },
            values: new object[,]
            {
                // ============================
                // Level 9 - Superior Consumables
                // ============================

                {
                    "Potion of Superior Healing",
                    "A medium vial of deep red liquid sealed with an ornate gold topper.",
                    108.87M, 3, 5.00M, 9, ItemType.Consumable.ToString(),
                    35, (int)ConsumableType.Health, true
                },

                {
                    "Potion of Superior Durability",
                    "A medium vial of shimmering blue liquid sealed with an ornate gold topper.",
                    58.27M, 3, 5.00M, 9, ItemType.Consumable.ToString(),
                    13, (int)ConsumableType.Durability, true
                },

                {
                    "Potion of Superior Restoration",
                    "A medium vial of vibrant green liquid sealed with an ornate gold topper.",
                    88.17M, 3, 5.00M, 9, ItemType.Consumable.ToString(),
                    26, (int)ConsumableType.Resource, true
                },

                // ============================
                // Level 11 - Grand Consumables
                // ============================

                {
                    "Potion of Grand Healing",
                    "A crystalline vial of rich red liquid etched with intricate runes and sealed with a sapphire topper.",
                    133.14M, 3, 6.00M, 11, ItemType.Consumable.ToString(),
                    43, (int)ConsumableType.Health, true
                },

                {
                    "Potion of Grand Durability",
                    "A crystalline vial of metallic blue liquid etched with runes and sealed with a sapphire topper.",
                    71.04M, 3, 6.00M, 11, ItemType.Consumable.ToString(),
                    16, (int)ConsumableType.Durability, true
                },

                {
                    "Potion of Grand Restoration",
                    "A crystalline vial of luminous green liquid etched with runes and sealed with a sapphire topper.",
                    107.84M, 3, 6.00M, 11, ItemType.Consumable.ToString(),
                    32, (int)ConsumableType.Resource, true
                },

                // ============================
                // Level 13 - Exalted Consumables
                // ============================

                {
                    "Potion of Exalted Healing",
                    "An enchanted glass vial containing crimson liquid that swirls like gentle flames, sealed with a ruby topper.",
                    157.55M, 3, 7.00M, 13, ItemType.Consumable.ToString(),
                    51, (int)ConsumableType.Health, true
                },

                {
                    "Potion of Exalted Durability",
                    "An enchanted glass vial containing brilliant blue liquid that glistens like crystalline ice, sealed with a ruby topper.",
                    83.95M, 3, 7.00M, 13, ItemType.Consumable.ToString(),
                    19, (int)ConsumableType.Durability, true
                },

                {
                    "Potion of Exalted Restoration",
                    "An enchanted glass vial containing emerald-green liquid that ripples with elemental energy, sealed with a ruby topper.",
                    127.65M, 3, 7.00M, 13, ItemType.Consumable.ToString(),
                    38, (int)ConsumableType.Resource, true
                },

                // ============================
                // Level 15 - Mythic Consumables
                // ============================

                {
                    "Potion of Mythic Healing",
                    "An ornate vial of radiant red liquid containing shimmering flecks reminiscent of phoenix feathers.",
                    182.08M, 3, 8.00M, 15, ItemType.Consumable.ToString(),
                    59, (int)ConsumableType.Health, true
                },

                {
                    "Potion of Mythic Durability",
                    "An ornate vial of sapphire-blue liquid containing tiny fragments resembling leviathan scales.",
                    96.98M, 3, 8.00M, 15, ItemType.Consumable.ToString(),
                    22, (int)ConsumableType.Durability, true
                },

                {
                    "Potion of Mythic Restoration",
                    "An ornate vial of verdant liquid containing golden flecks said to originate from the World Tree.",
                    147.58M, 3, 8.00M, 15, ItemType.Consumable.ToString(),
                    44, (int)ConsumableType.Resource, true
                },

                // ============================
                // Level 17 - Celestial Consumables
                // ============================

                {
                    "Potion of Celestial Healing",
                    "A starforged crystal vial containing brilliant crimson liquid illuminated by tiny points of starlight.",
                    206.70M, 3, 9.00M, 17, ItemType.Consumable.ToString(),
                    67, (int)ConsumableType.Health, true
                },

                {
                    "Potion of Celestial Durability",
                    "A starforged crystal vial containing silvery-blue liquid with swirling patterns resembling distant nebulae.",
                    110.10M, 3, 9.00M, 17, ItemType.Consumable.ToString(),
                    25, (int)ConsumableType.Durability, true
                },

                {
                    "Potion of Celestial Restoration",
                    "A starforged crystal vial containing luminous green liquid that shimmers like a celestial aurora.",
                    167.60M, 3, 9.00M, 17, ItemType.Consumable.ToString(),
                    50, (int)ConsumableType.Resource, true
                },

                // ============================
                // Level 19 - Divine Consumables
                // ============================

                {
                    "Potion of Divine Healing",
                    "A flawless crystal vial containing radiant scarlet liquid streaked with golden light and sealed with a diamond topper.",
                    231.43M, 3, 10.00M, 19, ItemType.Consumable.ToString(),
                    75, (int)ConsumableType.Health, true
                },

                {
                    "Potion of Divine Durability",
                    "A flawless crystal vial containing luminous azure liquid resembling molten celestial metal, sealed with a diamond topper.",
                    123.33M, 3, 10.00M, 19, ItemType.Consumable.ToString(),
                    28, (int)ConsumableType.Durability, true
                },

                {
                    "Potion of Divine Restoration",
                    "A flawless crystal vial containing radiant emerald liquid infused with shimmering golden light and sealed with a diamond topper.",
                    187.73M, 3, 10.00M, 19, ItemType.Consumable.ToString(),
                    56, (int)ConsumableType.Resource, true
                }
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(@"
                DELETE FROM [Items]
                WHERE [IsCore] = 1
                  AND [ItemType] = 'Weapon'
                  AND [RequiredLevel] IN (11, 13, 15, 17, 19)
                  AND [InventoryId] IS NULL
                  AND [MonsterId] IS NULL
                  AND [Name] IN (
                    N'Runeforged Greatsword',
                    N'Glyphblade',
                    N'Runic Sabre',
                    N'Glyphbound Pike',
                    N'Runesteel Halberd',
                    N'Wardens Glaive',
                    N'Runebreaker Axe',
                    N'Glyphhammer',
                    N'Runestone Mace',
                    N'Runic Longbow',
                    N'Glyphwood Recurve',
                    N'Runesteel Crossbow',
                    N'Wand of Inscription',
                    N'Rod of Binding',
                    N'Scepter of Wards',
                    N'Runebound Staff',
                    N'Orb of Glyphs',
                    N'Frostfire Blade',
                    N'Ember Sabre',
                    N'Glacial Rapier',
                    N'Tempest Spear',
                    N'Tidal Trident',
                    N'Thunder Glaive',
                    N'Volcanic Axe',
                    N'Earthshaker Maul',
                    N'Frostbound Mace',
                    N'Gale Longbow',
                    N'Emberwood Bow',
                    N'Stormglass Crossbow',
                    N'Wand of Cinders',
                    N'Rod of Rime',
                    N'Scepter of Tides',
                    N'Staff of the Tempest',
                    N'Orb of Confluence',
                    N'Phoenix Talon',
                    N'Dragonfang Sword',
                    N'Griffin Claw',
                    N'Leviathan Harpoon',
                    N'Hydra Pike',
                    N'Wyvern Halberd',
                    N'Behemoth Axe',
                    N'Titan Maul',
                    N'Basilisk Mace',
                    N'Griffin Wingbow',
                    N'Phoenix Recurve',
                    N'Dragonbone Crossbow',
                    N'Wand of the Phoenix',
                    N'Rod of the Hydra',
                    N'Scepter of the Sphinx',
                    N'Staff of the World Tree',
                    N'Orb of the Chimera',
                    N'Astral Reaver',
                    N'Comet Sabre',
                    N'Moonsteel Rapier',
                    N'Meteor Lance',
                    N'Nebula Glaive',
                    N'Eclipse Halberd',
                    N'Starfall Axe',
                    N'Meteorite Maul',
                    N'Voidiron Mace',
                    N'Constellation Bow',
                    N'Moonshadow Recurve',
                    N'Starlight Crossbow',
                    N'Wand of the Zenith',
                    N'Rod of the Pulsar',
                    N'Scepter of the Eclipse',
                    N'Staff of the Firmament',
                    N'Orb of the Cosmos',
                    N'Eternity''s Edge',
                    N'Dawnbringer Blade',
                    N'Abyssal Rapier',
                    N'Spear of the First Dawn',
                    N'Oblivion Trident',
                    N'Celestial Judgment Glaive',
                    N'Worldcleaver Axe',
                    N'Hammer of Genesis',
                    N'Mace of the Last Dusk',
                    N'Bow of Infinite Horizons',
                    N'Seraphic Recurve',
                    N'Crossbow of the Abyss',
                    N'Wand of Creation',
                    N'Rod of Oblivion',
                    N'Scepter of Eternity',
                    N'Staff of the Eternal',
                    N'Orb of the First Light'
                  );");

        migrationBuilder.Sql(@"
        DELETE FROM Items
        WHERE IsCore = 1
            AND ItemType = 'Armor'
            AND Name IN
            (
                -- Level 11
                N'Runesteel Gauntlets',
                N'Glyphbound Bracers',
                N'Runeforged Breastplate',
                N'Runebound Vestments',
                N'Helm of the Runekeeper',
                N'Crown of Warding',
                N'Runesteel Greaves',
                N'Glyphwoven Leggings',

                -- Level 13
                N'Volcanic Gauntlets',
                N'Tempest Bracers',
                N'Obsidian Plate Armor',
                N'Frostfire Robes',
                N'Earthguard Helm',
                N'Circlet of Confluence',
                N'Glacial Greaves',
                N'Tidewoven Leggings',

                -- Level 15
                N'Titanforged Gauntlets',
                N'Phoenix Feather Bracers',
                N'Leviathan Scale Armor',
                N'Vestments of the World Tree',
                N'Helm of the Behemoth',
                N'Crown of the Sphinx',
                N'Wyvernscale Greaves',
                N'Griffinplume Leggings',

                -- Level 17
                N'Meteorite Gauntlets',
                N'Nebula Bracers',
                N'Starforged Plate Armor',
                N'Robes of the Firmament',
                N'Moonsteel Helm',
                N'Crown of the Eclipse',
                N'Voidiron Greaves',
                N'Constellation Leggings',

                -- Level 19
                N'Gauntlets of Genesis',
                N'Bracers of Oblivion',
                N'Aegis of the Eternal',
                N'Vestments of the First Light',
                N'Helm of Divine Judgment',
                N'Crown of Eternity',
                N'Greaves of the Last Dawn',
                N'Abyssal Leggings'
            );");

        migrationBuilder.Sql(@"
    DELETE FROM Items
    WHERE IsCore = 1
        AND ItemType = 'Valuable'
        AND RequiredLevel IN (11, 13, 15, 17, 19)
        AND Name IN
        (
            -- Level 11
            N'Runic Amethyst Brooch',
            N'Glyphbound Citrine Pendant',
            N'Runesteel Ring with Peridot',
            N'Engraved Labradorite Talisman',
            N'Sapphire Runestone',
            N'Glyphwoven Garnet Choker',
            N'Runebound Aquamarine Bracelet',
            N'Runic Emerald Signet',
            N'Runeforged Topaz Diadem',
            N'Diamond Seal of the Runekeeper',

            -- Level 13
            N'Glacial Blue Topaz',
            N'Volcanic Obsidian Cameo',
            N'Tempest Tanzanite Pendant',
            N'Emberheart Carnelian',
            N'Tidal Aquamarine Necklace',
            N'Earthbound Malachite Idol',
            N'Frostfire Tourmaline Ring',
            N'Stormglass Alexandrite',
            N'Prismatic Opal',
            N'Elemental Crown of Confluence',

            -- Level 15
            N'Griffin''s Eye Chrysoberyl',
            N'Wyvernscale Jade Pendant',
            N'Sphinx''s Lapis Lazuli Amulet',
            N'Leviathan Pearl',
            N'Phoenix Ember Jewel',
            N'Dragonblood Spinel Ring',
            N'Morganite Blossom of the World Tree',
            N'Hydra''s Emerald Medallion',
            N'Titan''s Golden Beryl Torque',
            N'Diadem of the Chimera',

            -- Level 17
            N'Moonshadow Moonstone',
            N'Comet-Trail Iolite Pendant',
            N'Nebula Rhodolite Brooch',
            N'Astral Star Sapphire',
            N'Eclipse Black Diamond Ring',
            N'Celestial Sunstone Medallion',
            N'Constellation Tanzanite Necklace',
            N'Voidbound Black Opal',
            N'Fragment of a Fallen Star',
            N'Diadem of the Firmament',

            -- Level 19
            N'Seraphic White Sapphire',
            N'Abyssal Onyx Reliquary',
            N'Padparadscha of the First Dawn',
            N'Oblivion Alexandrite Talisman',
            N'Divine Imperial Topaz',
            N'Eternal Paraiba Tourmaline',
            N'Ruby of Divine Judgment',
            N'Abyssal Crown of Black Diamonds',
            N'Emerald of Eternal Genesis',
            N'Heart of Creation'
        );");

        migrationBuilder.Sql(@"
    DELETE FROM Items
    WHERE IsCore = 1
        AND ItemType = 'Consumable'
        AND RequiredLevel IN (9, 11, 13, 15, 17, 19)
        AND Name IN
        (
            -- Level 9
            N'Potion of Superior Healing',
            N'Potion of Superior Durability',
            N'Potion of Superior Restoration',

            -- Level 11
            N'Potion of Grand Healing',
            N'Potion of Grand Durability',
            N'Potion of Grand Restoration',

            -- Level 13
            N'Potion of Exalted Healing',
            N'Potion of Exalted Durability',
            N'Potion of Exalted Restoration',

            -- Level 15
            N'Potion of Mythic Healing',
            N'Potion of Mythic Durability',
            N'Potion of Mythic Restoration',

            -- Level 17
            N'Potion of Celestial Healing',
            N'Potion of Celestial Durability',
            N'Potion of Celestial Restoration',

            -- Level 19
            N'Potion of Divine Healing',
            N'Potion of Divine Durability',
            N'Potion of Divine Restoration'
        );");
    }
}