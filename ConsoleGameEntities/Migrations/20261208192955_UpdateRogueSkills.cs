using Microsoft.EntityFrameworkCore.Migrations;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    public partial class UpdateRogueSkills : Migration
    {
        private static readonly int[] OldSkillIds =
        [
            5, 6, 15, 16, 27, 28, 29, 42, 43, 44, 59,
            60, 61, 62, 77, 78, 79, 92, 93, 94, 103, 108
        ];

        private static readonly int[] NewSkillIds =
        [
            241, 242, 243, 244, 245, 246, 247,
            248, 249, 250, 251, 252, 253, 254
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
                        241, 3, null, "Opportunistic Strike", "Deliver a quick and efficient strike at an opening in the enemy's defenses.",
                        1, 1, 120, 1,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        242, 3, null, "Quickstep", "Lighten your movements and increase your Speed through practiced footwork.",
                        1, 2, 35, 4,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        2, (int)StatType.Speed, (int)SupportEffectType.Boost, true
                    },
                    {
                        243, 3, null, "Expose Weakness", "Identify vulnerabilities in the enemy's defenses and leave them exposed to subsequent attacks.",
                        2, 2, 25, 4,
                        (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        2, (int)StatType.Defense, (int)SupportEffectType.Reduce, true
                    },
                    {
                        244, 3, null, "Blade Flurry", "Execute a rapid series of sweeping strikes against every surrounding enemy.",
                        3, 3, 80, 3,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        245, 3, null, "Precision Strike", "Deliver a carefully aimed attack with exceptional accuracy and control.",
                        4, 2, 150, 3,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        246, 3, null, "Hamstring", "Target the enemy's mobility, temporarily reducing their Speed.",
                        5, 3, 35, 5,
                        (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Speed, (int)SupportEffectType.Reduce, true
                    },
                    {
                        247, 3, null, "Heightened Reflexes", "Sharpen your reactions and move with extraordinary agility.",
                        6, 4, 50, 6,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        2, (int)StatType.Speed, (int)SupportEffectType.Boost, true
                    },
                    {
                        248, 3, null, "Lethal Precision", "Exploit your knowledge of enemy vulnerabilities to deliver a devastatingly precise attack.",
                        8, 4, 180, 3,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        249, 3, null, "Shadow Execution", "Unleash a perfectly coordinated sequence of lethal strikes against a single opponent.",
                        10, 7, 275, 6,
                        (int)TargetType.SingleEnemy, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        250, 3, null, "Assassin's Focus", "Enter a state of intense concentration, increasing the effectiveness of your physical attacks.",
                        12, 4, 30, 5,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        2, (int)StatType.Attack, (int)SupportEffectType.Boost, true
                    },
                    {
                        251, 3, null, "Sabotage", "Employ a series of disruptive tactics that weaken the physical defenses of every enemy.",
                        14, 4, 25, 5,
                        (int)TargetType.AllEnemies, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Defense, (int)SupportEffectType.Reduce, true
                    },
                    {
                        252, 3, null, "Deathstroke", "Execute an exceptionally precise and powerful strike against a single enemy.",
                        16, 6, 220, 4,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        253, 3, null, "Whirling Blades", "Move through the battlefield in a rapid succession of strikes against every enemy.",
                        18, 6, 135, 4,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        254, 3, null, "Dance of Death", "Unleash a breathtaking display of speed and martial precision, striking every enemy in rapid succession.",
                        20, 10, 190, 8,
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
                        5, 3, null, "Quick Stab", "A lightning-fast strike aimed at weak points.",
                        1, 3, 8, 3,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        6, 3, null, "Smoke Blade", "Strike and vanish in the same breath.",
                        1, 3, 12, 3,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        15, 3, null, "Shadow Dance", "A blur of movement and blades.",
                        3, 10, 33, 8,
                        (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Hybrid,
                        null, null, null, true
                    },
                    {
                        16, 3, null, "Smoke Bomb", "A cloud of smoke obscures enemy vision.",
                        2, 3, 3, 4,
                        (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        2, (int)StatType.Speed, (int)SupportEffectType.Reduce, true
                    },
                    {
                        27, 3, null, "Backstab", "Slip past your enemy's defenses and stab!",
                        3, 5, 27, 4,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        28, 3, null, "Shadowstrike", "Strike with the power of the shadows.",
                        3, 6, 31, 4,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        29, 3, null, "Evasion", "Move your feet faster, don't get hit!",
                        3, 5, 5, 7,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Defense, (int)SupportEffectType.Boost, true
                    },
                    {
                        42, 3, null, "Fan of Knives", "Throw of flurry of knives in all directions. Where did they even come from?",
                        4, 8, 40, 6,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        43, 3, null, "Bleeding Strike", "Target a spot that's going to hurt. A lot.",
                        5, 9, 45, 6,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        44, 3, null, "Ambush", "Leap with surprising agility to surprise your foes.",
                        6, 11, 55, 8,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        59, 3, null, "Death Blossom", "Spin through enemies, blades flying like petals.",
                        6, 12, 60, 9,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        60, 3, null, "Throatpiercer", "A ruthless critical strike aimed at vital spots.",
                        7, 14, 70, 10,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        61, 3, null, "Adrenaline Surge", "Focus your energy to increase Speed sharply.",
                        4, 7, 7, 9,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        4, (int)StatType.Speed, (int)SupportEffectType.Boost, true
                    },
                    {
                        62, 3, null, "Crippling Poison", "Coat your blades in poison that lowers enemy’s Speed.",
                        5, 9, 9, 12,
                        (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Speed, (int)SupportEffectType.Reduce, true
                    },
                    {
                        77, 3, null, "Blackout Strike", "A quick blow to a pressure point, aimed to disorient.",
                        7, 13, 65, 9,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        78, 3, null, "Vanish", "Slip into the shadows, increasing Speed sharply.",
                        6, 11, 11, 14,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Speed, (int)SupportEffectType.Boost, true
                    },
                    {
                        79, 3, null, "Saboteur's Trick", "Apply dirty fighting tricks to reduce enemy Attack.",
                        7, 13, 13, 17,
                        (int)TargetType.AllEnemies, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Attack, (int)SupportEffectType.Reduce, true
                    },
                    {
                        92, 3, null, "Blade Fan", "A flurry of blades hits multiple targets.",
                        7, 14, 70, 10,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        93, 3, null, "Eviscerate", "A swift strike to vital organs for major damage.",
                        8, 15, 75, 11,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        94, 3, null, "Crippling Dust", "A thrown powder that slows your enemy's movements.",
                        9, 17, 17, 22,
                        (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Speed, (int)SupportEffectType.Reduce, true
                    },
                    {
                        103, 3, null, "Death Lotus", "A deadly spinning flurry of blades.",
                        9, 17, 85, 12,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        108, 3, null, "Night Reaper", "Unleash a precise, lethal combo on a single target.",
                        10, 20, 100, 14,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    }
                });

            migrationBuilder.Sql("SET IDENTITY_INSERT Skills OFF;");
        }
    }
}