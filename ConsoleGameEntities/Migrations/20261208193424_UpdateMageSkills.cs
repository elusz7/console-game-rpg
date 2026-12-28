using Microsoft.EntityFrameworkCore.Migrations;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    public partial class UpdateMageSkills : Migration
    {
        private static readonly int[] OldSkillIds =
        [
            7, 8, 17, 18, 30, 31, 32, 45, 46, 47, 63,
            64, 65, 66, 80, 81, 82, 95, 96, 97, 104, 109
        ];

        private static readonly int[] NewSkillIds =
        [
            255, 256, 257, 258, 259, 260, 261,
            262, 263, 264, 265, 266, 267, 268
        ];

        private static readonly string[] SkillColumns =
        [
            "Id", "ArchetypeId", "MonsterId", "Name", "Description",
            "RequiredLevel", "Cost", "Power", "Cooldown",
            "TargetType", "SkillType", "SkillCategory", "DamageType",
            "Duration", "StatAffected", "SupportEffect", "IsCore"
        ];

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var id in OldSkillIds)
            {
                migrationBuilder.DeleteData(table: "Skills", keyColumn: "Id", keyValue: id);
            }

            migrationBuilder.Sql("SET IDENTITY_INSERT Skills ON;");

            migrationBuilder.InsertData(
                table: "Skills",
                columns: SkillColumns,
                values: new object[,]
                {
                    {
                        255, 4, null, "Arcane Projectile", "Launch a concentrated projectile of magical energy at a single enemy.",
                        1, 2, 130, 2,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        256, 4, null, "Arcane Focus", "Concentrate your magical energy to temporarily increase the strength of your spells.",
                        1, 3, 30, 5,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        2, (int)StatType.Magic, (int)SupportEffectType.Boost, true
                    },
                    {
                        257, 4, null, "Mana Burst", "Release a sudden burst of magical energy that strikes every surrounding enemy.",
                        2, 4, 95, 3,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        258, 4, null, "Spell Lance", "Shape concentrated magical energy into a powerful lance and hurl it at your opponent.",
                        3, 4, 175, 3,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        259, 4, null, "Spell Fracture", "Disrupt the magical defenses of a single enemy, leaving them vulnerable to subsequent spells.",
                        4, 3, 35, 5,
                        (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Resistance, (int)SupportEffectType.Reduce, true
                    },
                    {
                        260, 4, null, "Arcane Ward", "Surround yourself with a protective field of magical energy that strengthens your Resistance.",
                        5, 4, 35, 5,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Resistance, (int)SupportEffectType.Boost, true
                    },
                    {
                        261, 4, null, "Mystic Explosion", "Detonate accumulated magical energy in a powerful explosion that damages every enemy.",
                        6, 6, 125, 4,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        262, 4, null, "Rift Blast", "Open a brief magical rift and direct its destructive energy toward a single opponent.",
                        8, 6, 210, 4,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        263, 4, null, "Arcane Cataclysm", "Unleash an overwhelming eruption of raw magical power across the entire battlefield.",
                        10, 10, 200, 7,
                        (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        264, 4, null, "Astral Tempest", "Summon a violent storm of astral energy that engulfs every surrounding enemy.",
                        12, 8, 145, 4,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        265, 4, null, "Disruptive Field", "Distort the magical energies surrounding your enemies, temporarily weakening their Resistance.",
                        14, 5, 30, 6,
                        (int)TargetType.AllEnemies, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Resistance, (int)SupportEffectType.Reduce, true
                    },
                    {
                        266, 4, null, "Reality Break", "Channel immense magical energy into a focused attack that distorts reality around its target.",
                        16, 9, 250, 5,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        267, 4, null, "Dimensional Collapse", "Collapse an unstable pocket of magical energy, releasing devastating force against every enemy.",
                        18, 10, 170, 5,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        268, 4, null, "Oblivion Ray", "Concentrate the full extent of your magical power into a single beam of overwhelming destructive energy.",
                        20, 16, 350, 9,
                        (int)TargetType.SingleEnemy, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Magical,
                        null, null, null, true
                    }
                });

            migrationBuilder.Sql("SET IDENTITY_INSERT Skills OFF;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var id in NewSkillIds)
            {
                migrationBuilder.DeleteData(table: "Skills", keyColumn: "Id", keyValue: id);
            }

            migrationBuilder.Sql("SET IDENTITY_INSERT Skills ON;");

            migrationBuilder.InsertData(
                table: "Skills",
                columns: SkillColumns,
                values: new object[,]
                {
                    {
                        7, 4, null, "Ember Spark", "A focused bolt of flame.",
                        1, 3, 10, 3,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        8, 4, null, "Ice Lance", "A chilling projectile of ice.",
                        1, 3, 14, 3,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        17, 4, null, "Elemental Surge", "The elements leap to your call",
                        3, 10, 33, 8,
                        (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Hybrid,
                        null, null, null, true
                    },
                    {
                        18, 4, null, "Mana Infusion", "The mana in the air is absorbed into your body.",
                        2, 3, 3, 4,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        2, (int)StatType.Magic, (int)SupportEffectType.Boost, true
                    },
                    {
                        30, 4, null, "Flame Wave", "Launch a wave of flame at your enemies",
                        3, 6, 28, 4,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        31, 4, null, "Arcane Missile", "Shoot forth a misslile of magic power.",
                        3, 7, 34, 5,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        32, 4, null, "Arcane Shield", "Magic hardens over you like a second skin.",
                        3, 5, 5, 7,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Resistance, (int)SupportEffectType.Boost, true
                    },
                    {
                        45, 4, null, "Chain Lightning", "Lightning arcs through all enemies",
                        5, 10, 50, 7,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        46, 4, null, "Frostbite", "Ice creeps over an enemy",
                        4, 8, 40, 6,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        47, 4, null, "Arcane Detonation", "Create an arcane explosion",
                        5, 9, 45, 6,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        63, 4, null, "Cataclysm Ray", "Unleash a focused magical beam of destruction.",
                        7, 14, 70, 10,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        64, 4, null, "Voidstorm", "Summon a chaotic storm of arcane energy.",
                        7, 13, 65, 9,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        65, 4, null, "Arcane Shell", "Wrap yourself in magical wards to boost Resistance.",
                        4, 7, 7, 9,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        4, (int)StatType.Resistance, (int)SupportEffectType.Boost, true
                    },
                    {
                        66, 4, null, "Mind Burn", "Temporarily sap a foe’s Magic stat with mental feedback.",
                        5, 9, 9, 12,
                        (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Magic, (int)SupportEffectType.Reduce, true
                    },
                    {
                        80, 4, null, "Comet Shard", "Drop a magical meteor chunk onto a foe with crushing force.",
                        7, 14, 70, 10,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        81, 4, null, "Temporal Haste", "Manipulate time to boost your Speed dramatically.",
                        6, 11, 11, 14,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Speed, (int)SupportEffectType.Boost, true
                    },
                    {
                        82, 4, null, "Spell Leak", "Disrupt enemy flow with magic, lowering their Attack stat.",
                        7, 13, 13, 17,
                        (int)TargetType.AllEnemies, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Attack, (int)SupportEffectType.Reduce, true
                    },
                    {
                        95, 4, null, "Arc Lightning", "Chain lightning arcs between enemies.",
                        7, 14, 70, 10,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        96, 4, null, "Void Pulse", "A pulse of chaotic magic that damages and confuses.",
                        8, 15, 75, 11,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        97, 4, null, "Arcane Barrier", "Erect a shield that raises Resistance.",
                        9, 17, 17, 22,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Resistance, (int)SupportEffectType.Boost, true
                    },
                    {
                        104, 4, null, "Rift Spear", "Summon a spear from another plane to skewer your foe.",
                        9, 17, 85, 12,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        109, 4, null, "Starfall", "Bring down stars to scorch all enemies in radiant fire.",
                        10, 20, 100, 14,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    }
                });

            migrationBuilder.Sql("SET IDENTITY_INSERT Skills OFF;");
        }
    }
}