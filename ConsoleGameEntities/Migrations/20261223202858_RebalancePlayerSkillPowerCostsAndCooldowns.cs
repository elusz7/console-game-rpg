using System;
using System.Linq;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations;

public partial class RebalancePlayerSkillPowerCostsAndCooldowns : Migration
{
    // Only Power, Cost and Cooldown are updated. The source values are the
    // effective seed data after all migrations through ExpandArchetypeSkillSeedData.
    // Original Rogue skill 241 and Cleric healing skills 270, 274, 280 include
    // their subsequent adjustments from the earlier rebalance migrations.

    private readonly record struct SkillBalanceChange(
        int SkillId, int ArchetypeId, int RequiredLevel, string Name,
        int OldPower, int OldCost, int OldCooldown,
        int NewPower, int NewCost, int NewCooldown);

    private static readonly SkillBalanceChange[] Changes =
    [
        // ID, ArchetypeId, Unlock level, Name, Old Power/Cost/CD, New Power/Cost/CD
        // Warrior (ArchetypeId 1) - Dependable offensive and defensive tools.
        new(227,  1,  1, "Disciplined Strike"      , 120,  1,  2, 140,  3,  2),
        new(228,  1,  1, "Guarded Stance"          ,  25,  2,  5,  30,  3,  5),
        new(229,  1,  2, "Sweeping Advance"        ,  80,  3,  3, 100,  4,  3),
        new(230,  1,  3, "Disarm"                  ,  30,  3,  5,  35,  4,  5),
        new(231,  1,  4, "Resolute Strike"         , 150,  3,  3, 180,  5,  4),
        new(232,  1,  5, "Steadfast Resolve"       ,  30,  3,  5,  35,  4,  5),
        new(233,  1,  6, "Battlefield Recovery"    ,  20,  3,  5,  25,  5,  6),
        new(234,  1,  8, "Iron Bulwark"            ,  45,  5,  6,  45,  6,  6),
        new(235,  1, 10, "Vanguard's Onslaught"    , 180,  8,  7, 220, 10,  8),
        new(236,  1, 12, "Martial Discipline"      ,  25,  4,  6,  30,  6,  6),
        new(237,  1, 14, "Suppressive Presence"    ,  30,  5,  6,  30,  7,  7),
        new(238,  1, 16, "Unyielding Assault"      , 200,  6,  4, 250, 11,  5),
        new(239,  1, 18, "Steel Tempest"           , 130,  7,  4, 170, 12,  5),
        new(240,  1, 20, "Champion's Triumph"      , 280, 12,  9, 330, 16, 10),

        // Bruiser (ArchetypeId 2) - Costly, high-impact bursts and recovery windows.
        new(213,  2,  1, "Brutal Strike"           , 125,  1,  2, 170,  3,  3),
        new(214,  2,  1, "Battle Fury"             ,  25,  2,  5,  30,  3,  5),
        new(215,  2,  2, "Cleave"                  ,  85,  3,  3, 110,  4,  4),
        new(216,  2,  3, "Crushing Blow"           , 165,  3,  3, 195,  4,  4),
        new(217,  2,  4, "Sunder Armor"            ,  30,  3,  5,  35,  4,  5),
        new(218,  2,  5, "Second Wind"             ,  25,  4,  6,  25,  5,  6),
        new(219,  2,  6, "Rampage"                 , 115,  5,  4, 150,  7,  5),
        new(220,  2,  8, "Savage Assault"          , 195,  5,  4, 235,  7,  5),
        new(221,  2, 10, "Cataclysmic Smash"       , 290,  8,  7, 335,  9,  8),
        new(222,  2, 12, "Blood Frenzy"            ,  45,  5,  7,  45,  7,  7),
        new(223,  2, 14, "Intimidating Roar"       ,  25,  5,  6,  30,  7,  7),
        new(224,  2, 16, "Executioner's Strike"    , 240,  8,  5, 285, 12,  6),
        new(225,  2, 18, "Earthshatter"            , 155,  9,  5, 200, 13,  6),
        new(226,  2, 20, "Unbridled Carnage"       , 205, 13,  9, 255, 15, 10),

        // Rogue (ArchetypeId 3) - Efficient precision, short cycles and tactical debuffs.
        new(241,  3,  1, "Opportunistic Strike"    , 120,  3,  2, 140,  3,  2),
        new(242,  3,  1, "Quickstep"               ,  35,  2,  4,  35,  2,  4),
        new(243,  3,  2, "Expose Weakness"         ,  25,  2,  4,  30,  3,  4),
        new(244,  3,  3, "Blade Flurry"            ,  80,  3,  3, 100,  4,  3),
        new(245,  3,  4, "Precision Strike"        , 150,  2,  3, 175,  4,  3),
        new(246,  3,  5, "Hamstring"               ,  35,  3,  5,  35,  4,  5),
        new(247,  3,  6, "Heightened Reflexes"     ,  50,  4,  6,  50,  5,  6),
        new(248,  3,  8, "Lethal Precision"        , 180,  4,  3, 215,  6,  4),
        new(249,  3, 10, "Shadow Execution"        , 275,  7,  6, 310, 10,  7),
        new(250,  3, 12, "Assassin's Focus"        ,  30,  4,  5,  35,  5,  5),
        new(251,  3, 14, "Sabotage"                ,  25,  4,  5,  30,  6,  6),
        new(252,  3, 16, "Deathstroke"             , 220,  6,  4, 255, 10,  4),
        new(253,  3, 18, "Whirling Blades"         , 135,  6,  4, 170, 11,  5),
        new(254,  3, 20, "Dance of Death"          , 190, 10,  8, 230, 16,  9),

        // Mage (ArchetypeId 4) - High-cost, high-impact spells and area attacks.
        new(255,  4,  1, "Arcane Projectile"       , 130,  2,  2, 165,  4,  3),
        new(256,  4,  1, "Arcane Focus"            ,  30,  3,  5,  35,  4,  5),
        new(257,  4,  2, "Mana Burst"              ,  95,  4,  3, 115,  5,  4),
        new(258,  4,  3, "Spell Lance"             , 175,  4,  3, 210,  6,  4),
        new(259,  4,  4, "Spell Fracture"          ,  35,  3,  5,  40,  5,  5),
        new(260,  4,  5, "Arcane Ward"             ,  35,  4,  5,  35,  5,  5),
        new(261,  4,  6, "Mystic Explosion"        , 125,  6,  4, 150,  8,  5),
        new(262,  4,  8, "Rift Blast"              , 210,  6,  4, 250,  9,  5),
        new(263,  4, 10, "Arcane Cataclysm"        , 200, 10,  7, 240, 15,  9),
        new(264,  4, 12, "Astral Tempest"          , 145,  8,  4, 175, 11,  5),
        new(265,  4, 14, "Disruptive Field"        ,  30,  5,  6,  35,  8,  7),
        new(266,  4, 16, "Reality Break"           , 250,  9,  5, 290, 14,  6),
        new(267,  4, 18, "Dimensional Collapse"    , 170, 10,  5, 205, 16,  6),
        new(268,  4, 20, "Oblivion Ray"            , 350, 16,  9, 380, 24, 11),

        // Cleric (ArchetypeId 5) - Healing specialization with meaningful resource trade-offs.
        new(269,  5,  1, "Sacred Bolt"             , 120,  1,  2, 135,  3,  2),
        new(270,  5,  1, "Mend Wounds"             ,  25,  2,  3,  25,  4,  3),
        new(271,  5,  2, "Radiant Wave"            ,  80,  3,  3, 100,  4,  4),
        new(272,  5,  3, "Divine Protection"       ,  25,  2,  5,  30,  3,  5),
        new(273,  5,  4, "Suppress Malice"         ,  30,  3,  5,  30,  4,  5),
        new(274,  5,  5, "Restoration"             ,  40,  4,  5,  40,  7,  5),
        new(275,  5,  6, "Sanctuary"               ,  35,  3,  5,  35,  5,  5),
        new(276,  5,  8, "Righteous Smite"         , 180,  4,  3, 210,  7,  4),
        new(277,  5, 10, "Divine Judgment"         , 260,  8,  7, 295, 10,  8),
        new(278,  5, 12, "Divine Favor"            ,  30,  4,  6,  35,  6,  6),
        new(279,  5, 14, "Condemnation"            ,  25,  4,  5,  30,  6,  6),
        new(280,  5, 16, "Miraculous Recovery"     ,  55,  7,  7,  55, 12,  7),
        new(281,  5, 18, "Celestial Radiance"      , 130,  6,  4, 165, 11,  5),
        new(282,  5, 20, "Heaven's Wrath"          , 185, 12,  9, 220, 17, 10),

        // Guardian (ArchetypeId 6) - Mitigation and controlled offense; preserve endurance identity.
        new(533,  6,  1, "Palisade Strike"         , 115,  1,  2, 130,  3,  2),
        new(534,  6,  1, "Iron Bastion"            ,  30,  2,  5,  35,  3,  5),
        new(535,  6,  2, "Rampart Sweep"           ,  75,  3,  3,  95,  4,  4),
        new(536,  6,  3, "Unbreakable Will"        ,  30,  2,  5,  35,  3,  5),
        new(537,  6,  4, "Citadel Blow"            , 145,  3,  3, 170,  5,  4),
        new(538,  6,  5, "Break Their Courage"     ,  30,  3,  5,  35,  4,  5),
        new(539,  6,  6, "Fortify the Flesh"       ,  25,  4,  6,  25,  5,  6),
        new(540,  6,  8, "Adamant Impact"          , 180,  4,  4, 215,  6,  5),
        new(541,  6, 10, "Bastion's Judgment"      , 255,  8,  7, 295, 10,  8),
        new(542,  6, 12, "Aegis of Iron"           ,  45,  5,  7,  45,  6,  7),
        new(543,  6, 14, "Hold the Line"           ,  30,  5,  6,  35,  7,  7),
        new(544,  6, 16, "Fortress Hammer"         , 205,  6,  4, 245, 10,  5),
        new(545,  6, 18, "Siege Sweep"             , 125,  6,  4, 160, 11,  5),
        new(546,  6, 20, "Last Bastion"            , 175, 11,  9, 215, 14, 10),

        // Necromancer (ArchetypeId 7) - Curses, focused magic and accessible self-sustain.
        new(547,  7,  1, "Grave Spark"             , 115,  1,  2, 150,  3,  2),
        new(548,  7,  1, "Withering Curse"         ,  25,  2,  5,  30,  3,  5),
        new(549,  7,  2, "Bone Shards"             ,  85,  3,  3, 100,  4,  3),
        new(550,  7,  3, "Soul Fracture"           ,  30,  3,  5,  35,  4,  5),
        new(551,  7,  4, "Crypt Lance"             , 155,  3,  3, 180,  5,  4),
        new(552,  7,  5, "Grave Renewal"           ,  20,  3,  5,  25,  4,  5),
        new(553,  7,  6, "Pall of Silence"         ,  35,  3,  5,  35,  5,  5),
        new(554,  7,  8, "Sepulchral Pulse"        , 190,  5,  4, 220,  7,  4),
        new(555,  7, 10, "Requiem of the Dead"     , 185,  9,  7, 225, 11,  8),
        new(556,  7, 12, "Funeral Mantle"          ,  40,  4,  6,  40,  6,  6),
        new(557,  7, 14, "Wasting Plague"          ,  30,  5,  6,  35,  7,  7),
        new(558,  7, 16, "Grave Obliteration"      , 235,  7,  5, 275, 12,  5),
        new(559,  7, 18, "Crypt Eruption"          , 150,  8,  5, 185, 14,  6),
        new(560,  7, 20, "Sovereign of Ash"        , 310, 14,  9, 350, 20, 10),

        // Chronomancer (ArchetypeId 8) - Tempo control and shorter cycles rather than peak damage.
        new(561,  8,  1, "Momentary Bolt"          , 110,  1,  2, 125,  3,  2),
        new(562,  8,  1, "Temporal Acceleration"   ,  30,  2,  4,  30,  3,  4),
        new(563,  8,  2, "Time Ripple"             ,  80,  3,  3,  95,  4,  3),
        new(564,  8,  3, "Temporal Fracture"       , 145,  3,  3, 165,  4,  3),
        new(565,  8,  4, "Clockwork Bind"          ,  35,  2,  5,  35,  3,  5),
        new(566,  8,  5, "Borrowed Moment"         ,  25,  3,  5,  30,  4,  5),
        new(567,  8,  6, "Paradox Pulse"           , 105,  4,  4, 130,  6,  4),
        new(568,  8,  8, "Epoch Lance"             , 175,  4,  3, 200,  6,  3),
        new(569,  8, 10, "Hourglass Collapse"      , 255,  8,  7, 290, 11,  7),
        new(570,  8, 12, "Chronal Overdrive"       ,  45,  4,  6,  45,  5,  6),
        new(571,  8, 14, "Stolen Seconds"          ,  30,  5,  6,  35,  7,  6),
        new(572,  8, 16, "Rift of Ages"            , 215,  6,  4, 245, 10,  4),
        new(573,  8, 18, "Converging Timelines"    , 130,  6,  4, 165, 11,  4),
        new(574,  8, 20, "Temporal Collapse"       , 185, 11,  8, 215, 16,  9),

        // Spellblade (ArchetypeId 9) - Martial and magical flexibility; hybrid damage reserved for ultimates.
        new(575,  9,  1, "Runic Cut"               , 120,  1,  2, 145,  3,  2),
        new(576,  9,  1, "Runic Empowerment"       ,  25,  2,  5,  30,  3,  5),
        new(577,  9,  2, "Aether Wave"             ,  85,  3,  3, 105,  4,  3),
        new(578,  9,  3, "Arcane Needle"           , 145,  2,  2, 170,  4,  2),
        new(579,  9,  4, "Serrated Arc"            , 160,  3,  3, 190,  5,  4),
        new(580,  9,  5, "Arcane Resonance"        ,  25,  3,  5,  30,  4,  5),
        new(581,  9,  6, "Silver Crescent"         , 105,  4,  4, 130,  6,  4),
        new(582,  9,  8, "Aether Lance"            , 190,  5,  4, 220,  7,  4),
        new(583,  9, 10, "Twinfold Tempest"        , 160,  9,  7, 195, 11,  8),
        new(584,  9, 12, "Runic Ward"              ,  30,  4,  6,  35,  6,  6),
        new(585,  9, 14, "Spellbreak Sigil"        ,  35,  3,  5,  40,  5,  5),
        new(586,  9, 16, "Edge of Aether"          , 225,  7,  4, 265, 12,  5),
        new(587,  9, 18, "Astral Crescent"         , 145,  8,  5, 180, 14,  5),
        new(588,  9, 20, "Convergence Blade"       , 280, 13,  9, 320, 18, 10),

        // Warden (ArchetypeId 10) - Defensive flexibility and restorative utility.
        new(589, 10,  1, "Thornlash"               , 115,  1,  2, 130,  3,  2),
        new(590, 10,  1, "Barkskin"                ,  25,  2,  5,  30,  3,  5),
        new(591, 10,  2, "Briar Burst"             ,  80,  3,  3,  95,  4,  3),
        new(592, 10,  3, "Spirit Ward"             ,  30,  2,  5,  35,  3,  5),
        new(593, 10,  4, "Wildwood Strike"         , 145,  3,  3, 170,  5,  4),
        new(594, 10,  5, "Nature's Renewal"        ,  25,  3,  5,  25,  4,  5),
        new(595, 10,  6, "Entangling Roots"        ,  35,  3,  5,  35,  4,  5),
        new(596, 10,  8, "Wildheart Lance"         , 170,  4,  3, 200,  6,  4),
        new(597, 10, 10, "Wrath of the Wild"       , 155,  8,  7, 190, 10,  8),
        new(598, 10, 12, "Ancient Grove"           ,  40,  4,  6,  40,  6,  6),
        new(599, 10, 14, "Spirit Shelter"          ,  40,  5,  6,  45,  7,  6),
        new(600, 10, 16, "Deepwood Renewal"        ,  35,  5,  7,  35,  8,  7),
        new(601, 10, 18, "Grove Cleave"            , 125,  6,  4, 155, 10,  5),
        new(602, 10, 20, "Heart of the Wildwood"   , 255, 11,  9, 295, 15, 10),

        // Inquisitor (ArchetypeId 11) - Debuff exploitation and focused judgment strikes.
        new(603, 11,  1, "Judicator's Edge"        , 120,  1,  2, 145,  3,  2),
        new(604, 11,  1, "Mark of Doubt"           ,  25,  2,  4,  30,  3,  4),
        new(605, 11,  2, "Censure Bolt"            , 135,  2,  2, 160,  3,  2),
        new(606, 11,  3, "Shatter Faith"           ,  25,  2,  4,  30,  3,  4),
        new(607, 11,  4, "Tribunal Sweep"          ,  85,  3,  3, 105,  5,  4),
        new(608, 11,  5, "Seal of Rebuke"          ,  35,  3,  5,  40,  4,  5),
        new(609, 11,  6, "Penance Ray"             , 165,  4,  3, 195,  6,  4),
        new(610, 11,  8, "Gavel of Iron"           , 190,  5,  4, 225,  7,  5),
        new(611, 11, 10, "Binding Verdict"         , 250,  8,  7, 290, 10,  8),
        new(612, 11, 12, "Edict of Weakness"       ,  25,  4,  6,  30,  6,  6),
        new(613, 11, 14, "Broken Wards"            ,  30,  5,  6,  35,  7,  7),
        new(614, 11, 16, "Purging Sentence"        , 220,  6,  4, 260, 11,  5),
        new(615, 11, 18, "Tribunal Radiance"       , 140,  7,  4, 175, 12,  5),
        new(616, 11, 20, "Final Verdict"           , 175, 12,  9, 210, 16, 10),

        // Dervish (ArchetypeId 12) - Fast, efficient light attacks and costly sweeping finishers.
        new(617, 12,  1, "Quick Crescent"          , 110,  1,  2, 130,  2,  2),
        new(618, 12,  1, "Whirling Steps"          ,  30,  2,  4,  30,  2,  4),
        new(619, 12,  2, "Gale Ribbon"             ,  80,  3,  3,  95,  4,  3),
        new(620, 12,  3, "Flowing Cut"             , 140,  2,  2, 165,  3,  2),
        new(621, 12,  4, "Disrupting Rhythm"       ,  30,  2,  4,  35,  3,  4),
        new(622, 12,  5, "Wind Cadence"            , 155,  3,  3, 180,  5,  3),
        new(623, 12,  6, "Spiral Sweep"            , 105,  4,  3, 130,  6,  3),
        new(624, 12,  8, "Flowing Stance"          ,  30,  3,  5,  35,  4,  5),
        new(625, 12, 10, "Dance of Elements"       , 155,  8,  7, 190, 11,  8),
        new(626, 12, 12, "Stormfoot Rhythm"        ,  50,  4,  6,  50,  5,  6),
        new(627, 12, 14, "Sirocco Veil"            ,  30,  3,  5,  35,  5,  5),
        new(628, 12, 16, "Cyclone Pierce"          , 205,  5,  4, 245,  9,  4),
        new(629, 12, 18, "Tempest Ribbon"          , 135,  6,  4, 170, 11,  4),
        new(630, 12, 20, "Unbroken Spiral"         , 260, 10,  8, 305, 16,  9),
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        ApplyBalance(migrationBuilder, restoreOriginal: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        ApplyBalance(migrationBuilder, restoreOriginal: true);
    }

    private static void ApplyBalance(MigrationBuilder migrationBuilder, bool restoreOriginal)
    {
        ValidateExpectedSeedData(migrationBuilder, restoreOriginal);

        foreach (var change in Changes)
        {
            // Two intentional no-op rows are retained for roster validation.
            if (change.OldPower == change.NewPower &&
                change.OldCost == change.NewCost &&
                change.OldCooldown == change.NewCooldown)
                continue;

            migrationBuilder.UpdateData(
                table: "Skills",
                keyColumns: new[] { "Id", "ArchetypeId" },
                keyValues: new object[] { change.SkillId, change.ArchetypeId },
                columns: new[] { "Power", "Cost", "Cooldown" },
                values: restoreOriginal
                    ? new object[] { change.OldPower, change.OldCost, change.OldCooldown }
                    : new object[] { change.NewPower, change.NewCost, change.NewCooldown });
        }
    }

    private static void ValidateExpectedSeedData(MigrationBuilder migrationBuilder, bool restoreOriginal)
    {
        // SQL Server preflight guard: do not silently skip a missing skill or
        // overwrite a custom skill, changed ownership or unexpected balance values.
        // Validate the original state on Up and the rebalanced state on Down.
        // All SQL values below come exclusively from the immutable migration data.
        var expectedRows = string.Join(",\n", Changes.Select(change =>
        {
            var name = change.Name.Replace("'", "''");
            var power = restoreOriginal ? change.NewPower : change.OldPower;
            var cost = restoreOriginal ? change.NewCost : change.OldCost;
            var cooldown = restoreOriginal ? change.NewCooldown : change.OldCooldown;

            return FormattableString.Invariant($"({change.SkillId}, {change.ArchetypeId}, {change.RequiredLevel}, N'{name}', {power}, {cost}, {cooldown})");
        }));

        migrationBuilder.Sql($"""
            IF EXISTS
            (
                SELECT 1
                FROM (VALUES
                    {expectedRows}
                ) AS expected ([Id], [ArchetypeId], [RequiredLevel], [Name], [Power], [Cost], [Cooldown])
                LEFT JOIN [dbo].[Skills] AS actual ON actual.[Id] = expected.[Id]
                WHERE actual.[Id] IS NULL
                   OR actual.[ArchetypeId] IS NULL
                   OR actual.[ArchetypeId] <> expected.[ArchetypeId]
                   OR actual.[RequiredLevel] <> expected.[RequiredLevel]
                   OR actual.[Name] <> expected.[Name]
                   OR actual.[MonsterId] IS NOT NULL
                   OR actual.[IsCore] <> 1
                   OR actual.[Power] <> expected.[Power]
                   OR actual.[Cost] <> expected.[Cost]
                   OR actual.[Cooldown] <> expected.[Cooldown]
            )
                THROW 50001, 'Player skill seed data does not match the expected balance state. Verify the archetype and skill IDs and prior values before proceeding.', 1;
            """);
    }
}
