using Microsoft.EntityFrameworkCore.Migrations;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    public partial class UpdateWarriorSkills : Migration
    {
        private static readonly int[] OldSkillIds =
        [
            1, 2, 11, 12, 21, 22, 23, 36, 37, 38, 51,
            52, 53, 54, 71, 72, 73, 86, 87, 88, 101, 106
        ];

        private static readonly int[] NewSkillIds =
        [
            227, 228, 229, 230, 231, 232, 233,
            234, 235, 236, 237, 238, 239, 240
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
                        227, 1, null, "Disciplined Strike", "Deliver a controlled and deliberate strike using practiced martial technique.",
                        1, 1, 120, 2,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        228, 1, null, "Guarded Stance", "Adopt a defensive combat stance to strengthen your physical protection.",
                        1, 2, 25, 5,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Defense, (int)SupportEffectType.Boost, true
                    },
                    {
                        229, 1, null, "Sweeping Advance", "Advance with a broad sweeping attack that strikes every enemy.",
                        2, 3, 80, 3,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        230, 1, null, "Disarm", "Disrupt the enemy's fighting technique, reducing their physical offensive strength.",
                        3, 3, 30, 5,
                        (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Attack, (int)SupportEffectType.Reduce, true
                    },
                    {
                        231, 1, null, "Resolute Strike", "Deliver a powerful and carefully executed martial attack.",
                        4, 3, 150, 3,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        232, 1, null, "Steadfast Resolve", "Strengthen your resolve to better withstand hostile magical attacks.",
                        5, 3, 30, 5,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Resistance, (int)SupportEffectType.Boost, true
                    },
                    {
                        233, 1, null, "Battlefield Recovery", "Regain your composure and draw upon your endurance to recover from injuries.",
                        6, 3, 20, 5,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        0, (int)StatType.Health, (int)SupportEffectType.Boost, true
                    },
                    {
                        234, 1, null, "Iron Bulwark", "Assume an exceptionally resilient defensive posture to withstand powerful physical attacks.",
                        8, 5, 45, 6,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        2, (int)StatType.Defense, (int)SupportEffectType.Boost, true
                    },
                    {
                        235, 1, null, "Vanguard's Onslaught", "Execute a devastating sequence of martial attacks against every enemy.",
                        10, 8, 180, 7,
                        (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        236, 1, null, "Martial Discipline", "Focus years of combat training into a temporary increase in offensive strength.",
                        12, 4, 25, 6,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Attack, (int)SupportEffectType.Boost, true
                    },
                    {
                        237, 1, null, "Suppressive Presence", "Dominate the battlefield with an imposing presence that weakens the physical attacks of surrounding enemies.",
                        14, 5, 30, 6,
                        (int)TargetType.AllEnemies, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Attack, (int)SupportEffectType.Reduce, true
                    },
                    {
                        238, 1, null, "Unyielding Assault", "Deliver a relentless and expertly executed assault against a single opponent.",
                        16, 6, 200, 4,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        239, 1, null, "Steel Tempest", "Unleash a disciplined sequence of sweeping attacks against all surrounding enemies.",
                        18, 7, 130, 4,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        240, 1, null, "Champion's Triumph", "Channel the full mastery of your martial training into one overwhelming strike.",
                        20, 12, 280, 9,
                        (int)TargetType.SingleEnemy, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Martial,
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
                        1, 1, null, "Power Slash", "A heavy swing aimed at breaking defenses.",
                        1, 3, 10, 3,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        2, 1, null, "Staggering Blow", "A powerful hit that leaves enemies reeling.",
                        1, 3, 12, 3,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        11, 1, null, "Whirlwind Strike", "A spinning attack that clears a path through enemies.",
                        3, 10, 33, 8,
                        (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Hybrid,
                        null, null, null, true
                    },
                    {
                        12, 1, null, "Battle Cry", "A fearsome roar that inspires and boosts your Attack.",
                        2, 3, 3, 4,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        2, (int)StatType.Attack, (int)SupportEffectType.Boost, true
                    },
                    {
                        21, 1, null, "Slashing Wind", "The sword cuts through the wind and strikes all enemies.",
                        2, 5, 24, 3,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        22, 1, null, "Cleaving Strike", "Wind up and swing. You'll hit somebody.",
                        3, 6, 32, 5,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        23, 1, null, "Defender's Stance", "Plant your feet like a tree.",
                        3, 5, 5, 7,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Defense, (int)SupportEffectType.Boost, true
                    },
                    {
                        36, 1, null, "Iron Tempest", "Your blades move fast like a tempest.",
                        4, 8, 40, 6,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        37, 1, null, "Blade Rush", "Dash through enemies, slicing each in your path",
                        5, 10, 50, 7,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        38, 1, null, "Punishing Blow", "A crushing attack",
                        5, 9, 45, 6,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        51, 1, null, "Titan Cleave", "Deliver a devastating wide swing that shatters defenses.",
                        7, 14, 70, 10,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        52, 1, null, "Executioner’s Strike", "A brutal blow aimed to finish weakened foes.",
                        8, 15, 75, 11,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        53, 1, null, "Warrior’s Cry", "Let out a mighty roar, boosting your Attack.",
                        4, 7, 7, 9,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        4, (int)StatType.Attack, (int)SupportEffectType.Boost, true
                    },
                    {
                        54, 1, null, "Threatening Stance", "Reduce enemy Attack with an intimidating posture.",
                        5, 9, 9, 12,
                        (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Attack, (int)SupportEffectType.Reduce, true
                    },
                    {
                        71, 1, null, "Crushing Arc", "A heavy swing aimed to break multiple enemies at once.",
                        7, 14, 70, 10,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        72, 1, null, "Rallying Cry", "Inspire yourself with battle fury, boosting your Attack.",
                        6, 11, 11, 14,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Attack, (int)SupportEffectType.Boost, true
                    },
                    {
                        73, 1, null, "Stone Focus", "Center your stance, increasing your Defense significantly.",
                        7, 13, 13, 17,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Defense, (int)SupportEffectType.Boost, true
                    },
                    {
                        86, 1, null, "Thunder Cleave", "A massive sweeping strike infused with thunderous force.",
                        8, 15, 75, 11,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        87, 1, null, "Precision Slam", "A perfectly timed strike delivered with crushing force.",
                        7, 14, 70, 10,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        88, 1, null, "Unyielding Will", "Strengthen your resolve, raising Resistance.",
                        9, 17, 17, 22,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Resistance, (int)SupportEffectType.Boost, true
                    },
                    {
                        101, 1, null, "Meteor Crash", "Leap and strike the ground with explosive force.",
                        9, 17, 85, 12,
                        (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    },
                    {
                        106, 1, null, "Dragon’s End", "Channel all strength into a devastating final blow.",
                        10, 20, 100, 14,
                        (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial,
                        null, null, null, true
                    }
                });

            migrationBuilder.Sql("SET IDENTITY_INSERT Skills OFF;");
        }
    }
}