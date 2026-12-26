using Microsoft.EntityFrameworkCore.Migrations;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    public partial class UpdateClericSkills : Migration
    {
        private static readonly int[] OldSkillIds =
        [
            9, 10, 19, 20, 33, 34, 35, 48, 49, 50, 67,
            68, 69, 70, 83, 84, 85, 98, 99, 100, 105, 110
        ];

        private static readonly int[] NewSkillIds =
        [
            269, 270, 271, 272, 273, 274, 275,
            276, 277, 278, 279, 280, 281, 282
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
                        269, 5, null, "Sacred Bolt", "Release a concentrated bolt of divine energy against a single enemy.",
                        1, 1, 120, 2,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        270, 5, null, "Mend Wounds", "Channel a small measure of divine energy to restore your health.",
                        1, 2, 15, 3,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        0, (int)StatType.Health, (int)SupportEffectType.Boost, true
                    },
                    {
                        271, 5, null, "Radiant Wave", "Release a spreading wave of divine energy that strikes every surrounding enemy.",
                        2, 3, 80, 3,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        272, 5, null, "Divine Protection", "Invoke divine protection to temporarily strengthen your physical defenses.",
                        3, 2, 25, 5,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Defense, (int)SupportEffectType.Boost, true
                    },
                    {
                        273, 5, null, "Suppress Malice", "Channel divine influence to weaken the physical offensive strength of a single enemy.",
                        4, 3, 30, 5,
                        (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Attack, (int)SupportEffectType.Reduce, true
                    },
                    {
                        274, 5, null, "Restoration", "Invoke restorative divine energy to recover a substantial portion of your health.",
                        5, 4, 30, 5,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        0, (int)StatType.Health, (int)SupportEffectType.Boost, true
                    },
                    {
                        275, 5, null, "Sanctuary", "Surround yourself with protective divine energy that strengthens your Resistance to magical attacks.",
                        6, 3, 35, 5,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Resistance, (int)SupportEffectType.Boost, true
                    },
                    {
                        276, 5, null, "Righteous Smite", "Focus divine energy into a powerful strike against a single opponent.",
                        8, 4, 180, 3,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        277, 5, null, "Divine Judgment", "Invoke the overwhelming force of divine judgment against a single enemy.",
                        10, 8, 260, 7,
                        (int)TargetType.SingleEnemy, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        278, 5, null, "Divine Favor", "Draw upon divine favor to temporarily amplify the strength of your magical attacks.",
                        12, 4, 30, 6,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Magic, (int)SupportEffectType.Boost, true
                    },
                    {
                        279, 5, null, "Condemnation", "Invoke divine condemnation to weaken the magical defenses of every surrounding enemy.",
                        14, 4, 25, 5,
                        (int)TargetType.AllEnemies, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Resistance, (int)SupportEffectType.Reduce, true
                    },
                    {
                        280, 5, null, "Miraculous Recovery", "Channel an immense surge of restorative divine energy to recover from severe injuries.",
                        16, 7, 45, 7,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        0, (int)StatType.Health, (int)SupportEffectType.Boost, true
                    },
                    {
                        281, 5, null, "Celestial Radiance", "Release an intense burst of celestial energy that damages every enemy on the battlefield.",
                        18, 6, 130, 4,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        282, 5, null, "Heaven's Wrath", "Invoke the full destructive force of divine power against every surrounding enemy.",
                        20, 12, 185, 9,
                        (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Magical,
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
                        9, 5, null, "Radiant Bolt", "A divine light strikes the foe.",
                        1, 3, 12, 3,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        10, 5, null, "Thunder Hymn", "A burst of holy thunder.",
                        1, 3, 13, 3,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        19, 5, null, "Divine Judgment", "Summon the Wrath of the heavens.",
                        3, 10, 33, 8,
                        (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Hybrid,
                        null, null, null, true
                    },
                    {
                        20, 5, null, "Blessing of Light", "You are blessed by the heavens.",
                        2, 3, 3, 4,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        2, (int)StatType.Health, (int)SupportEffectType.Boost, true
                    },
                    {
                        33, 5, null, "Divine Smite", "Call down your god to vanquish a foe",
                        3, 6, 30, 4,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        34, 5, null, "Holy Light", "A bright light bursts forth from your hands",
                        3, 5, 25, 4,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        35, 5, null, "Sacred Ward", "Divine light emanates from your skin.",
                        3, 5, 5, 7,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        3, (int)StatType.Defense, (int)SupportEffectType.Boost, true
                    },
                    {
                        48, 5, null, "Judgment Flame", "A holy fire that burns all enemies",
                        5, 9, 45, 6,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        49, 5, null, "Heaven's Hammer", "A divine hammer to crush a foe",
                        6, 11, 55, 8,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        50, 5, null, "Blinding Radiance", "Divine light blinds the room. Wear sunglasses next time.",
                        5, 10, 50, 7,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        67, 5, null, "Divine Lance", "Launch a radiant spear that sears with holy fire.",
                        7, 13, 65, 9,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        68, 5, null, "Radiant Pulse", "Send a blinding wave of light through the battlefield.",
                        6, 12, 60, 9,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        69, 5, null, "Holy Guard", "Call divine protection to raise Resistance.",
                        4, 7, 7, 9,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        4, (int)StatType.Resistance, (int)SupportEffectType.Boost, true
                    },
                    {
                        70, 5, null, "Weaken Spirit", "Reduce the enemy’s Magic with divine suppression.",
                        5, 9, 9, 12,
                        (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Magic, (int)SupportEffectType.Reduce, true
                    },
                    {
                        83, 5, null, "Purifying Flame", "Send out cleansing fire that damages the impure.",
                        7, 13, 65, 9,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        84, 5, null, "Divine Endurance", "Call upon holy strength to raise your Defense.",
                        6, 11, 11, 14,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Defense, (int)SupportEffectType.Boost, true
                    },
                    {
                        85, 5, null, "Lightshard Weakening", "Reduce enemy Resistance with light-fused prayers.",
                        7, 13, 13, 17,
                        (int)TargetType.AllEnemies, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Resistance, (int)SupportEffectType.Reduce, true
                    },
                    {
                        98, 5, null, "Sacred Eruption", "Burst of divine light harms all foes.",
                        7, 14, 70, 10,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        99, 5, null, "Judgement Spear", "Hurl a holy spear with devastating force.",
                        8, 15, 75, 11,
                        (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        100, 5, null, "Blessing of Speed", "Call down divine wind to boost Speed.",
                        9, 17, 17, 22,
                        (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null,
                        5, (int)StatType.Speed, (int)SupportEffectType.Boost, true
                    },
                    {
                        105, 5, null, "Beacon Burst", "Radiate divine energy that burns evil.",
                        9, 17, 85, 12,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    },
                    {
                        110, 5, null, "Divine Wrath", "Summon the full might of your god to smite the wicked.",
                        10, 20, 100, 14,
                        (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical,
                        null, null, null, true
                    }
                });

            migrationBuilder.Sql("SET IDENTITY_INSERT Skills OFF;");
        }
    }
}