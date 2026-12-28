using Microsoft.EntityFrameworkCore.Migrations;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    public partial class UpdateBruiserSkills : Migration
    {
        private static readonly int[] OldSkillIds =
        [
            3, 4, 13, 14, 24, 25, 26, 39, 40, 41, 55,
            56, 57, 58, 74, 75, 76, 89, 90, 91, 102, 107
        ];

        private static readonly int[] NewSkillIds =
        [
            213, 214, 215, 216, 217, 218, 219,
            220, 221, 222, 223, 224, 225, 226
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
                        213, 2, null, "Brutal Strike", "Deliver a forceful strike that overwhelms the enemy through raw physical strength.",
                        1, 1, 125, 2,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        214, 2, null, "Battle Fury", "Channel rising aggression into increased physical strength.",
                        1, 2, 25, 5,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        2, (int)StatType.Attack, (int)SupportEffectType.Boost, true
                    },
                    {
                        215, 2, null, "Cleave", "Swing your weapon in a wide arc, striking every enemy.",
                        2, 3, 85, 3,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        216, 2, null, "Crushing Blow", "Deliver a devastating blow backed by your full physical strength.",
                        3, 3, 165, 3,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        217, 2, null, "Sunder Armor", "Strike at weaknesses in the enemy's defenses, leaving them exposed.",
                        4, 3, 30, 5,
                        (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Defense, (int)SupportEffectType.Reduce, true
                    },
                    {
                        218, 2, null, "Second Wind", "Draw upon your physical endurance to recover from accumulated injuries.",
                        5, 4, 25, 6,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        0, (int)StatType.Health, (int)SupportEffectType.Boost, true
                    },
                    {
                        219, 2, null, "Rampage", "Unleash a relentless series of sweeping attacks against every enemy.",
                        6, 5, 115, 4,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        220, 2, null, "Savage Assault", "Channel your aggression into a particularly vicious attack.",
                        8, 5, 195, 4,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        221, 2, null, "Cataclysmic Smash", "Gather tremendous physical force into a single devastating strike.",
                        10, 8, 290, 7,
                        (int)TargetType.SingleEnemy, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        222, 2, null, "Blood Frenzy", "Enter a violent frenzy, temporarily amplifying your physical strength.",
                        12, 5, 45, 7,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        2, (int)StatType.Attack, (int)SupportEffectType.Boost, true
                    },
                    {
                        223, 2, null, "Intimidating Roar", "Release a threatening roar that undermines the physical offensive strength of surrounding enemies.",
                        14, 5, 25, 6,
                        (int)TargetType.AllEnemies, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        2, (int)StatType.Attack, (int)SupportEffectType.Reduce, true
                    },
                    {
                        224, 2, null, "Executioner's Strike", "Deliver an exceptionally powerful strike intended to finish a dangerous opponent.",
                        16, 8, 240, 5,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        225, 2, null, "Earthshatter", "Unleash a massive sweeping impact that devastates surrounding enemies.",
                        18, 9, 155, 5,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        226, 2, null, "Unbridled Carnage", "Unleash your full destructive potential in an overwhelming assault against every enemy.",
                        20, 13, 205, 9,
                        (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Martial,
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
                        3, 2, null, "Gut Punch", "A brutal strike to wind the enemy.",
                        1, 3, 9, 3,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        4, 2, null, "Rampage Swing", "Wild, reckless overhead strike.",
                        1, 3, 13, 3,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        13, 2, null, "Earthshatter Slam", "Uses sheer force to disrupt the battlefield.",
                        3, 10, 33, 8,
                        (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Hybrid,
                        null, null, null, true
                    },
                    {
                        14, 2, null, "Intimidating Roar", "A loud cry that makes enemies hesitate.",
                        2, 3, 3, 4,
                        (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        2, (int)StatType.Attack, (int)SupportEffectType.Reduce, true
                    },
                    {
                        24, 2, null, "Ground Slam", "Stomp your foot and shake the ground",
                        3, 5, 26, 4,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        25, 2, null, "Rampaging Charge", "Wind up, close your eyes, and charge.",
                        3, 6, 29, 4,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        26, 2, null, "Unstoppable Fury", "Feel emotions. Channel emotions.",
                        3, 5, 5, 7,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Speed, (int)SupportEffectType.Boost, true
                    },
                    {
                        39, 2, null, "Savage Uppercut", "A brutal upward punch",
                        5, 9, 45, 6,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        40, 2, null, "Brutal Lunge", "Charge at a foe with reckless abandon.",
                        5, 10, 49, 7,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        41, 2, null, "Bonecrusher", "A heavy strike aimed at breaking bones and armor alike.",
                        5, 11, 54, 8,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        55, 2, null, "Bonequake Slam", "Crush the ground and crack bones with raw force.",
                        8, 15, 75, 11,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        56, 2, null, "Fury Breaker", "Focus all your strength into a single armor-breaking punch.",
                        7, 13, 65, 9,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        57, 2, null, "Iron Skin", "Harden your body, greatly boosting your Defense.",
                        4, 7, 7, 9,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        4, (int)StatType.Defense, (int)SupportEffectType.Boost, true
                    },
                    {
                        58, 2, null, "Staggering Roar", "A guttural yell that weakens enemy Speed.",
                        5, 9, 9, 12,
                        (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Speed, (int)SupportEffectType.Reduce, true
                    },
                    {
                        74, 2, null, "Juggernaut Slam", "A powerful, ground-shaking charge that flattens enemies.",
                        8, 15, 75, 11,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        75, 2, null, "Brutal Intimidation", "Frighten enemies into weakness, reducing their Defense.",
                        6, 11, 11, 14,
                        (int)TargetType.AllEnemies, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Defense, (int)SupportEffectType.Reduce, true
                    },
                    {
                        76, 2, null, "Grounded Strength", "Focus inward to boost Attack slightly.",
                        7, 13, 13, 17,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Attack, (int)SupportEffectType.Boost, true
                    },
                    {
                        89, 2, null, "Skullbreaker", "A bone-crunching blow aimed at disabling the enemy.",
                        8, 15, 75, 11,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        90, 2, null, "Spiked Collision", "Slam enemies with brutal force, causing splash damage.",
                        7, 14, 70, 10,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        91, 2, null, "War Frenzy", "Go into a frenzy, increasing your Attack greatly.",
                        9, 17, 17, 22,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Attack, (int)SupportEffectType.Boost, true
                    },
                    {
                        102, 2, null, "Earthshatter", "A ground-shaking slam that damages and dazes.",
                        9, 17, 85, 12,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        107, 2, null, "Colossus Crush", "Slam with titanic force, obliterating armor and flesh.",
                        10, 20, 100, 14,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    }
                });

            migrationBuilder.Sql("SET IDENTITY_INSERT Skills OFF;");
        }
    }
}