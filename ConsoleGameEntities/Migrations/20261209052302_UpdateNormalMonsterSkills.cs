using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations;

public partial class UpdateNormalMonsterSkills : Migration
{
    private static readonly (int Id, int OldPower, int NewPower)[] SkillUpdates =
    [
        // Level 1
        (283, 105, 105), // Flame Dart
        (284, 105, 80),  // Runed Claw
        (285, 105, 105), // Swift Strike

        // Level 2
        (303, 110, 110), // Frostbite
        (304, 110, 110), // Arcane Bolt
        (305, 105, 85),  // Hexed Fang
        (306, 110, 110), // Gut Rake
        (307, 110, 110), // Shield Bash

        // Level 3
        (319, 115, 115), // Fireball
        (320, 115, 115), // Ash Spark
        (321, 105, 90),  // Spirit Lash
        (322, 115, 115), // Claw Swipe
        (323, 115, 115), // Skull Tap

        // Level 4
        (331, 120, 115), // Hex Needle
        (332, 120, 115), // Wind Burst
        (333, 110, 90),  // Witchblade
        (334, 120, 115), // Tail Lash
        (335, 120, 115), // Power Strike

        // Level 5
        (336, 125, 120), // Thunder Coil
        (337, 125, 120), // Shadow Lance
        (338, 115, 95),  // Ember Talon
        (339, 125, 120), // Rending Bite
        (340, 125, 120), // Brutal Uppercut

        // Level 6
        (358, 130, 120), // Void Pulse
        (359, 120, 95),  // Storm Fang
        (360, 130, 120), // Horn Jab

        // Level 7
        (361, 130, 120), // Cinder Shot
        (362, 135, 125), // Spirit Needle
        (363, 125, 95),  // Shadow Mirage
        (364, 130, 120), // Bone Crack
        (365, 135, 125), // Hooked Talon

        // Level 8
        (371, 135, 120), // Glacial Shard
        (372, 140, 125), // Witchfire
        (373, 130, 100), // Frost Maul
        (374, 135, 120), // Feral Lunge
        (375, 140, 125), // Iron Maul

        // Level 9
        (376, 140, 125), // Lightning Surge
        (377, 145, 130), // Arcane Fury
        (378, 135, 100), // Runic Impalement
        (379, 140, 125), // Razor Snap
        (380, 145, 130), // Spine Ripper

        // Level 10
        (399, 145, 130), // Grave Bolt
        (400, 140, 100), // Phantom Rend
        (401, 145, 130), // Hammer Fist

        // Level 11
        (418, 150, 125), // Storm Orb
        (419, 155, 130), // Foxfire Burst
        (420, 140, 100), // Astral Claw
        (421, 150, 125), // Vicious Pounce
        (422, 155, 130), // Tusk Thrust

        // Level 12
        (427, 155, 130), // Howl of Dread
        (428, 160, 135), // Necrotic Blast
        (429, 145, 105), // Blazing Tusk
        (430, 155, 130), // Jagged Rend
        (431, 160, 135), // Crusher Kick

        // Level 13
        (436, 160, 130), // Moonfire
        (437, 165, 135), // Abyssal Ray
        (438, 150, 105), // Void Cleaver
        (439, 160, 130), // Bloodied Claw
        (440, 165, 135), // Ruthless Hack

        // Level 14
        (447, 165, 130), // Spectral Spear
        (448, 170, 135), // Void Blast
        (449, 155, 105), // Soulpiercer
        (450, 165, 130), // Fang Barrage
        (451, 170, 135), // Siege Blow

        // Level 15
        (466, 170, 135), // Meteor Storm
        (467, 160, 110), // Thunder Maul
        (468, 170, 135), // Wrecking Charge

        // Level 16
        (473, 175, 135), // Dark Convergence
        (474, 175, 135), // Eclipse Beam
        (475, 165, 110), // Nightfall Fang
        (476, 175, 135), // Shattering Grip
        (477, 175, 135), // Void Fang

        // Level 17
        (482, 180, 140), // Sanguine Vortex
        (483, 180, 140), // Frozen Comet
        (484, 170, 110), // Gravefire Slash
        (485, 180, 140), // Gore Hammer
        (486, 180, 140), // Titanic Slam

        // Level 18
        (495, 185, 140), // Astral Ruin
        (496, 185, 140), // Black Star
        (497, 175, 115), // Chaos Talon
        (498, 185, 140), // Ruinous Cleaver
        (499, 185, 140), // Dread Talon

        // Level 19
        (506, 190, 145), // Nether Flare
        (507, 190, 145), // Soul Tempest
        (508, 180, 115), // Starforged Rend
        (509, 190, 145), // Mountain Breaker
        (510, 190, 145), // Savage Rupture

        // Level 20
        (514, 195, 145), // Doom Nova
        (515, 185, 115), // Riftbreaker
        (516, 195, 145)  // Worldrend
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var (id, oldPower, newPower) in SkillUpdates)
        {
            if (oldPower == newPower)
                continue;

            migrationBuilder.UpdateData(table: "Skills", keyColumn: "Id", keyValue: id, column: "Power", value: newPower);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var (id, oldPower, newPower) in SkillUpdates)
        {
            if (oldPower == newPower)
                continue;

            migrationBuilder.UpdateData(table: "Skills", keyColumn: "Id", keyValue: id, column: "Power", value: oldPower);
        }
    }
}