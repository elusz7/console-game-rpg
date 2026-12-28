using Microsoft.EntityFrameworkCore.Migrations;
using static ConsoleGameEntities.Models.Entities.ModelEnums;

#nullable disable

namespace ConsoleGameEntities.Migrations;

public partial class ExpandArchetypeSkillSeedData : Migration
{
    private const int FirstSkillId = 533;
    private const int LastSkillId = 630;

    private static readonly string[] SkillColumns =
    [
        "Id", "ArchetypeId", "MonsterId", "Name", "Description",
        "RequiredLevel", "Cost", "Power", "Cooldown",
        "TargetType", "SkillType", "SkillCategory", "DamageType",
        "Duration", "StatAffected", "SupportEffect", "IsCore", "MinimumThreatLevel"
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Do not overwrite custom skills occupying any of the reserved seed IDs.
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM dbo.Skills WHERE Id BETWEEN 533 AND 630)
                THROW 50001, 'New archetype skill seed IDs 533-630 are already in use.', 1;
            """);

        migrationBuilder.Sql("SET IDENTITY_INSERT Skills ON;");

        migrationBuilder.InsertData(
            table: "Skills",
            columns: SkillColumns,
            values: new object[,]
            {
                // Guardian (ArchetypeId 6)
                { 533, 6, null, "Palisade Strike", "Deliver a controlled physical strike from a secure stance.", 1, 1, 115, 2, (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 534, 6, null, "Iron Bastion", "Brace yourself to strengthen your physical defense.", 1, 2, 30, 5, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Defense, (int)SupportEffectType.Boost, true, null },
                { 535, 6, null, "Rampart Sweep", "Sweep through surrounding enemies with a heavy weapon arc.", 2, 3, 75, 3, (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 536, 6, null, "Unbreakable Will", "Steel your will against hostile magic.", 3, 2, 30, 5, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Resistance, (int)SupportEffectType.Boost, true, null },
                { 537, 6, null, "Citadel Blow", "Bring your weapon down in a deliberate crushing strike.", 4, 3, 145, 3, (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 538, 6, null, "Break Their Courage", "Undermine an enemy's physical offensive strength.", 5, 3, 30, 5, (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Attack, (int)SupportEffectType.Reduce, true, null },
                { 539, 6, null, "Fortify the Flesh", "Recover a portion of your maximum health through sheer endurance.", 6, 4, 25, 6, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 0, (int)StatType.Health, (int)SupportEffectType.Boost, true, null },
                { 540, 6, null, "Adamant Impact", "Deliver a heavy physical impact against one opponent.", 8, 4, 180, 4, (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 541, 6, null, "Bastion's Judgment", "Gather your strength for a decisive martial strike.", 10, 8, 255, 7, (int)TargetType.SingleEnemy, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Martial, null, null, null, true, null },
                { 542, 6, null, "Aegis of Iron", "Reinforce your physical defenses for a short time.", 12, 5, 45, 7, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Defense, (int)SupportEffectType.Boost, true, null },
                { 543, 6, null, "Hold the Line", "Suppress the physical offensive strength of surrounding enemies.", 14, 5, 30, 6, (int)TargetType.AllEnemies, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Attack, (int)SupportEffectType.Reduce, true, null },
                { 544, 6, null, "Fortress Hammer", "Deliver a powerful measured blow against a single enemy.", 16, 6, 205, 4, (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 545, 6, null, "Siege Sweep", "Drive back surrounding enemies with a broad physical attack.", 18, 6, 125, 4, (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 546, 6, null, "Last Bastion", "Unleash a sweeping martial assault against every enemy.", 20, 11, 175, 9, (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Martial, null, null, null, true, null },

                // Necromancer (ArchetypeId 7)
                { 547, 7, null, "Grave Spark", "Hurl a focused pulse of grave magic at one enemy.", 1, 1, 115, 2, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 548, 7, null, "Withering Curse", "Weaken the physical offensive strength of one enemy.", 1, 2, 25, 5, (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Attack, (int)SupportEffectType.Reduce, true, null },
                { 549, 7, null, "Bone Shards", "Conjure spectral bone fragments that strike surrounding enemies.", 2, 3, 85, 3, (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 550, 7, null, "Soul Fracture", "Erode the magical resistance of an enemy.", 3, 3, 30, 5, (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Resistance, (int)SupportEffectType.Reduce, true, null },
                { 551, 7, null, "Crypt Lance", "Hurl a concentrated lance of necrotic magic.", 4, 3, 155, 3, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 552, 7, null, "Grave Renewal", "Restore a portion of your maximum health using stored essence.", 5, 3, 20, 5, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 0, (int)StatType.Health, (int)SupportEffectType.Boost, true, null },
                { 553, 7, null, "Pall of Silence", "Diminish an enemy's magical offensive strength.", 6, 3, 35, 5, (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Magic, (int)SupportEffectType.Reduce, true, null },
                { 554, 7, null, "Sepulchral Pulse", "Release an intense pulse of grave energy against one enemy.", 8, 5, 190, 4, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 555, 7, null, "Requiem of the Dead", "Flood the battlefield with a wave of necromantic energy.", 10, 9, 185, 7, (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Magical, null, null, null, true, null },
                { 556, 7, null, "Funeral Mantle", "Wrap yourself in a ward that strengthens magical resistance.", 12, 4, 40, 6, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Resistance, (int)SupportEffectType.Boost, true, null },
                { 557, 7, null, "Wasting Plague", "Weaken the magical resistance of surrounding enemies.", 14, 5, 30, 6, (int)TargetType.AllEnemies, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Resistance, (int)SupportEffectType.Reduce, true, null },
                { 558, 7, null, "Grave Obliteration", "Concentrate grave magic into a devastating single-target attack.", 16, 7, 235, 5, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 559, 7, null, "Crypt Eruption", "Release an eruption of necrotic force against all enemies.", 18, 8, 150, 5, (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 560, 7, null, "Sovereign of Ash", "Focus accumulated essence into one overwhelming magical strike.", 20, 14, 310, 9, (int)TargetType.SingleEnemy, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Magical, null, null, null, true, null },

                // Chronomancer (ArchetypeId 8)
                { 561, 8, null, "Momentary Bolt", "Strike a single enemy with concentrated temporal energy.", 1, 1, 110, 2, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 562, 8, null, "Temporal Acceleration", "Accelerate your movements to increase speed.", 1, 2, 30, 4, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 2, (int)StatType.Speed, (int)SupportEffectType.Boost, true, null },
                { 563, 8, null, "Time Ripple", "Send a ripple of temporal energy through surrounding enemies.", 2, 3, 80, 3, (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 564, 8, null, "Temporal Fracture", "Strike a single enemy with fractured temporal energy.", 3, 3, 145, 3, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 565, 8, null, "Clockwork Bind", "Slow the movements of one enemy.", 4, 2, 35, 5, (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Speed, (int)SupportEffectType.Reduce, true, null },
                { 566, 8, null, "Borrowed Moment", "Brace within a brief temporal ward to strengthen physical defense.", 5, 3, 25, 5, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 2, (int)StatType.Defense, (int)SupportEffectType.Boost, true, null },
                { 567, 8, null, "Paradox Pulse", "Release a burst of unstable temporal energy against all enemies.", 6, 4, 105, 4, (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 568, 8, null, "Epoch Lance", "Focus temporal energy into a powerful single-target lance.", 8, 4, 175, 3, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 569, 8, null, "Hourglass Collapse", "Collapse a pocket of temporal energy against one opponent.", 10, 8, 255, 7, (int)TargetType.SingleEnemy, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Magical, null, null, null, true, null },
                { 570, 8, null, "Chronal Overdrive", "Accelerate your movements for a short period.", 12, 4, 45, 6, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Speed, (int)SupportEffectType.Boost, true, null },
                { 571, 8, null, "Stolen Seconds", "Slow the movements of every surrounding enemy.", 14, 5, 30, 6, (int)TargetType.AllEnemies, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Speed, (int)SupportEffectType.Reduce, true, null },
                { 572, 8, null, "Rift of Ages", "Unleash a focused rupture of temporal magic.", 16, 6, 215, 4, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 573, 8, null, "Converging Timelines", "Release converging waves of magical energy against every enemy.", 18, 6, 130, 4, (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 574, 8, null, "Temporal Collapse", "Collapse a wave of temporal energy across the battlefield.", 20, 11, 185, 8, (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Magical, null, null, null, true, null },

                // Spellblade (ArchetypeId 9)
                { 575, 9, null, "Runic Cut", "Deliver a practiced physical cut with your weapon.", 1, 1, 120, 2, (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 576, 9, null, "Runic Empowerment", "Empower your physical attacks with a rune of strength.", 1, 2, 25, 5, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Attack, (int)SupportEffectType.Boost, true, null },
                { 577, 9, null, "Aether Wave", "Sweep magical energy across surrounding enemies.", 2, 3, 85, 3, (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 578, 9, null, "Arcane Needle", "Launch a focused needle of magical energy.", 3, 2, 145, 2, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 579, 9, null, "Serrated Arc", "Deliver a forceful physical strike against one enemy.", 4, 3, 160, 3, (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 580, 9, null, "Arcane Resonance", "Attune your magic to amplify spell damage.", 5, 3, 25, 5, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Magic, (int)SupportEffectType.Boost, true, null },
                { 581, 9, null, "Silver Crescent", "Strike surrounding enemies with a sweeping physical attack.", 6, 4, 105, 4, (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 582, 9, null, "Aether Lance", "Hurl a concentrated lance of arcane energy.", 8, 5, 190, 4, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 583, 9, null, "Twinfold Tempest", "Combine martial and magical force in a wave against every enemy.", 10, 9, 160, 7, (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Hybrid, null, null, null, true, null },
                { 584, 9, null, "Runic Ward", "Strengthen your resistance with a protective rune.", 12, 4, 30, 6, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Resistance, (int)SupportEffectType.Boost, true, null },
                { 585, 9, null, "Spellbreak Sigil", "Weaken the magical resistance of one enemy.", 14, 3, 35, 5, (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Resistance, (int)SupportEffectType.Reduce, true, null },
                { 586, 9, null, "Edge of Aether", "Deliver a powerful physical weapon strike.", 16, 7, 225, 4, (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 587, 9, null, "Astral Crescent", "Release a broad crescent of arcane energy.", 18, 8, 145, 5, (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 588, 9, null, "Convergence Blade", "Focus physical and magical power into one decisive attack.", 20, 13, 280, 9, (int)TargetType.SingleEnemy, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Hybrid, null, null, null, true, null },

                // Warden (ArchetypeId 10)
                { 589, 10, null, "Thornlash", "Deliver a forceful physical strike inspired by thorned branches.", 1, 1, 115, 2, (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 590, 10, null, "Barkskin", "Harden your skin with a ward that increases physical defense.", 1, 2, 25, 5, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Defense, (int)SupportEffectType.Boost, true, null },
                { 591, 10, null, "Briar Burst", "Summon a burst of magical briars against surrounding enemies.", 2, 3, 80, 3, (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 592, 10, null, "Spirit Ward", "Strengthen your magical resistance with a guardian spirit.", 3, 2, 30, 5, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Resistance, (int)SupportEffectType.Boost, true, null },
                { 593, 10, null, "Wildwood Strike", "Strike a single opponent with deliberate physical force.", 4, 3, 145, 3, (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 594, 10, null, "Nature's Renewal", "Draw upon natural energy to restore a portion of your maximum health.", 5, 3, 25, 5, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 0, (int)StatType.Health, (int)SupportEffectType.Boost, true, null },
                { 595, 10, null, "Entangling Roots", "Hinder a single enemy's movement with magical roots.", 6, 3, 35, 5, (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Speed, (int)SupportEffectType.Reduce, true, null },
                { 596, 10, null, "Wildheart Lance", "Hurl a lance of concentrated natural magic.", 8, 4, 170, 3, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 597, 10, null, "Wrath of the Wild", "Release combined physical and magical force against all enemies.", 10, 8, 155, 7, (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Hybrid, null, null, null, true, null },
                { 598, 10, null, "Ancient Grove", "Strengthen your defenses through the endurance of ancient trees.", 12, 4, 40, 6, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Defense, (int)SupportEffectType.Boost, true, null },
                { 599, 10, null, "Spirit Shelter", "Envelop yourself in a protective spiritual ward.", 14, 5, 40, 6, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Resistance, (int)SupportEffectType.Boost, true, null },
                { 600, 10, null, "Deepwood Renewal", "Restore a substantial portion of your maximum health.", 16, 5, 35, 7, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 0, (int)StatType.Health, (int)SupportEffectType.Boost, true, null },
                { 601, 10, null, "Grove Cleave", "Deliver a broad sweeping physical attack against every enemy.", 18, 6, 125, 4, (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 602, 10, null, "Heart of the Wildwood", "Gather physical and magical force into one powerful strike.", 20, 11, 255, 9, (int)TargetType.SingleEnemy, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Hybrid, null, null, null, true, null },

                // Inquisitor (ArchetypeId 11)
                { 603, 11, null, "Judicator's Edge", "Deliver a deliberate physical strike against one enemy.", 1, 1, 120, 2, (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 604, 11, null, "Mark of Doubt", "Weaken the physical defenses of a single enemy.", 1, 2, 25, 4, (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 2, (int)StatType.Defense, (int)SupportEffectType.Reduce, true, null },
                { 605, 11, null, "Censure Bolt", "Direct a concentrated beam of divine magic at one enemy.", 2, 2, 135, 2, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 606, 11, null, "Shatter Faith", "Undermine the magical resistance of one enemy.", 3, 2, 25, 4, (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 2, (int)StatType.Resistance, (int)SupportEffectType.Reduce, true, null },
                { 607, 11, null, "Tribunal Sweep", "Sweep your weapon through surrounding enemies.", 4, 3, 85, 3, (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 608, 11, null, "Seal of Rebuke", "Suppress an enemy's magical offensive strength.", 5, 3, 35, 5, (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Magic, (int)SupportEffectType.Reduce, true, null },
                { 609, 11, null, "Penance Ray", "Concentrate divine magic into a targeted beam.", 6, 4, 165, 3, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 610, 11, null, "Gavel of Iron", "Deliver a heavy physical strike against a single enemy.", 8, 5, 190, 4, (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 611, 11, null, "Binding Verdict", "Combine physical and magical force into a decisive judgment.", 10, 8, 250, 7, (int)TargetType.SingleEnemy, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Hybrid, null, null, null, true, null },
                { 612, 11, null, "Edict of Weakness", "Suppress the physical offensive strength of surrounding enemies.", 12, 4, 25, 6, (int)TargetType.AllEnemies, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Attack, (int)SupportEffectType.Reduce, true, null },
                { 613, 11, null, "Broken Wards", "Weaken the magical resistance of every surrounding enemy.", 14, 5, 30, 6, (int)TargetType.AllEnemies, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Resistance, (int)SupportEffectType.Reduce, true, null },
                { 614, 11, null, "Purging Sentence", "Release a concentrated strike of divine magic.", 16, 6, 220, 4, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 615, 11, null, "Tribunal Radiance", "Release a wave of divine magic against surrounding enemies.", 18, 7, 140, 4, (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 616, 11, null, "Final Verdict", "Unleash a wave of combined physical and magical judgment.", 20, 12, 175, 9, (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Hybrid, null, null, null, true, null },

                // Dervish (ArchetypeId 12)
                { 617, 12, null, "Quick Crescent", "Deliver a quick physical strike using fluid footwork.", 1, 1, 110, 2, (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 618, 12, null, "Whirling Steps", "Increase speed through practiced dancing footwork.", 1, 2, 30, 4, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 2, (int)StatType.Speed, (int)SupportEffectType.Boost, true, null },
                { 619, 12, null, "Gale Ribbon", "Release a ribbon of windlike magic across all enemies.", 2, 3, 80, 3, (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 620, 12, null, "Flowing Cut", "Execute a fluid physical strike.", 3, 2, 140, 2, (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 621, 12, null, "Disrupting Rhythm", "Disrupt the movement of one enemy.", 4, 2, 30, 4, (int)TargetType.SingleEnemy, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 2, (int)StatType.Speed, (int)SupportEffectType.Reduce, true, null },
                { 622, 12, null, "Wind Cadence", "Direct a focused pulse of magical force at one enemy.", 5, 3, 155, 3, (int)TargetType.SingleEnemy, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 623, 12, null, "Spiral Sweep", "Turn through a sweeping physical attack against every enemy.", 6, 4, 105, 3, (int)TargetType.AllEnemies, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 624, 12, null, "Flowing Stance", "Adopt a fluid stance that temporarily strengthens physical defense.", 8, 3, 30, 5, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 2, (int)StatType.Defense, (int)SupportEffectType.Boost, true, null },
                { 625, 12, null, "Dance of Elements", "Combine physical and magical force in a sweeping dance.", 10, 8, 155, 7, (int)TargetType.AllEnemies, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Hybrid, null, null, null, true, null },
                { 626, 12, null, "Stormfoot Rhythm", "Increase movement speed with a rapid rhythm.", 12, 4, 50, 6, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 3, (int)StatType.Speed, (int)SupportEffectType.Boost, true, null },
                { 627, 12, null, "Sirocco Veil", "Surround yourself with a magical ward that strengthens resistance.", 14, 3, 30, 5, (int)TargetType.Self, SkillType.SupportSkill.ToString(), (int)SkillCategory.Support, null, 2, (int)StatType.Resistance, (int)SupportEffectType.Boost, true, null },
                { 628, 12, null, "Cyclone Pierce", "Deliver a powerful physical strike from a spinning movement.", 16, 5, 205, 4, (int)TargetType.SingleEnemy, SkillType.MartialSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Martial, null, null, null, true, null },
                { 629, 12, null, "Tempest Ribbon", "Release a sweeping ribbon of magical force against surrounding enemies.", 18, 6, 135, 4, (int)TargetType.AllEnemies, SkillType.MagicSkill.ToString(), (int)SkillCategory.Basic, (int)DamageType.Magical, null, null, null, true, null },
                { 630, 12, null, "Unbroken Spiral", "Focus a whirling combination of physical and magical force into one strike.", 20, 10, 260, 8, (int)TargetType.SingleEnemy, SkillType.UltimateSkill.ToString(), (int)SkillCategory.Ultimate, (int)DamageType.Hybrid, null, null, null, true, null },

            });

        migrationBuilder.Sql("SET IDENTITY_INSERT Skills OFF;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        for (var id = FirstSkillId; id <= LastSkillId; id++)
            migrationBuilder.DeleteData(table: "Skills", keyColumn: "Id", keyValue: id);
    }
}