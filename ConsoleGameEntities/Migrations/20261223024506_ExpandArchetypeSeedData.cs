using Microsoft.EntityFrameworkCore.Migrations;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    public partial class ExpandArchetypeSeedData : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "Archetypes",
                columns: new[]
                {
                    "Id",
                    "Name",
                    "Description",
                    "ArchetypeType",
                    "IsCore",
                    "HealthBase",
                    "AttackBonus",
                    "AttackMultiplier",
                    "MagicBonus",
                    "MagicMultiplier",
                    "DefenseBonus",
                    "DefenseMultiplier",
                    "ResistanceBonus",
                    "ResistanceMultiplier",
                    "Speed",
                    "SpeedMultiplier",
                    "ResourceName",
                    "MaxResource",
                    "ResourceMultiplier",
                    "RecoveryRate",
                    "RecoveryGrowth"
                },
                values: new object[,]
                {
                    // MARTIAL ARCHETYPES

                    // Guardian - defensive endurance
                    {
                        6,
                        "Guardian",
                        "A walking fortress. Why dodge an attack when you can simply refuse to acknowledge it?",
                        (int)ArchetypeType.Martial,
                        true,
                        12,
                        2M, 1.75M, // Attack
                        0M, 0M,    // Magic
                        4M, 4.00M, // Defense
                        3M, 3.00M, // Resistance
                        1M, 0.25M, // Speed
                        "Fortitude",
                        9, 0.80M, 2, 0.25M
                    },

                    // MAGICAL ARCHETYPES

                    // Necromancer - curses and attrition
                    {
                        7,
                        "Necromancer",
                        "Has a complicated relationship with mortality and an alarming number of dead acquaintances.",
                        (int)ArchetypeType.Magical,
                        true,
                        7,
                        0M, 0M,    // Attack
                        3M, 3.25M, // Magic
                        1M, 1.50M, // Defense
                        3M, 3.25M, // Resistance
                        2M, 0.55M, // Speed
                        "Essence",
                        10, 1.20M, 2, 0.25M
                    },

                    // Chronomancer - initiative and tempo control
                    {
                        8,
                        "Chronomancer",
                        "Never late, occasionally early, and sometimes arrives before deciding to leave.",
                        (int)ArchetypeType.Magical,
                        true,
                        6,
                        0M, 0M,    // Attack
                        2M, 2.75M, // Magic
                        2M, 1.25M, // Defense
                        2M, 2.00M, // Resistance
                        4M, 1.20M, // Speed
                        "Flux",
                        10, 1.00M, 3, 0.20M
                    },

                    // HYBRID ARCHETYPES

                    // Spellblade - offensive versatility
                    {
                        9,
                        "Spellblade",
                        "Couldn't decide between swordsmanship and sorcery, so decided to make that everyone else's problem.",
                        (int)ArchetypeType.Hybrid,
                        true,
                        8,
                        2M, 2.75M, // Attack
                        2M, 2.75M, // Magic
                        2M, 1.75M, // Defense
                        2M, 1.75M, // Resistance
                        3M, 0.85M, // Speed
                        "Aether",
                        10, 1.15M, 2, 0.25M
                    },

                    // Warden - defensive versatility
                    {
                        10,
                        "Warden",
                        "Protector of the natural world. Surprisingly willing to hit things with a large stick.",
                        (int)ArchetypeType.Hybrid,
                        true,
                        11,
                        2M, 1.75M, // Attack
                        2M, 1.75M, // Magic
                        3M, 3.25M, // Defense
                        3M, 3.25M, // Resistance
                        1M, 0.35M, // Speed
                        "Spirit",
                        9, 0.95M, 2, 0.30M
                    },

                    // Inquisitor - tactical debuffs and exploitation
                    {
                        11,
                        "Inquisitor",
                        "Questions everything. Unfortunately, the preferred interrogation tools are steel and divine fire.",
                        (int)ArchetypeType.Hybrid,
                        true,
                        9,
                        3M, 2.50M, // Attack
                        2M, 2.25M, // Magic
                        2M, 2.00M, // Defense
                        3M, 2.75M, // Resistance
                        2M, 0.60M, // Speed
                        "Conviction",
                        8, 1.05M, 2, 0.20M
                    },

                    // Dervish - speed and evasive hybrid combat
                    {
                        12,
                        "Dervish",
                        "Turns battle into a dance. Most opponents are unwilling participants and terrible dance partners.",
                        (int)ArchetypeType.Hybrid,
                        true,
                        8,
                        2M, 2.25M, // Attack
                        2M, 2.25M, // Magic
                        2M, 1.50M, // Defense
                        1M, 1.75M, // Resistance
                        4M, 1.10M, // Speed
                        "Rhythm",
                        10, 1.00M, 2, 0.30M
                    }
                });
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Archetypes",
                keyColumn: "Id",
                keyValues: new object[] { 6, 7, 8, 9, 10, 11, 12 });
        }
    }
}