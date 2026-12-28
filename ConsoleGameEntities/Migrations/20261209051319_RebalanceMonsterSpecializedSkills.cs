using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations;

public partial class RebalanceMonsterSpecializedSkills : Migration
{
    private static readonly (int Id, int OldPower, int NewPower)[] SkillUpdates =
    [
        // Monster ultimates
        (368, 190, 120),
        (369, 200, 150),
        (370, 200, 150),
        (412, 205, 125),
        (413, 215, 155),
        (414, 215, 155),
        (441, 220, 125),
        (442, 230, 160),
        (443, 230, 160),
        (479, 240, 130),
        (480, 250, 165),
        (481, 250, 165),
        (530, 265, 135),
        (531, 275, 170),
        (532, 275, 170),

        // Boss signatures
        (393, 215, 125),
        (394, 220, 130),
        (395, 225, 155),
        (396, 230, 160),
        (397, 225, 155),
        (398, 230, 160),

        (415, 230, 130),
        (416, 240, 160),
        (417, 240, 160),

        (424, 235, 130),
        (425, 245, 165),
        (426, 245, 165),

        (433, 240, 135),
        (434, 250, 165),
        (435, 250, 165),

        (444, 250, 135),
        (445, 260, 170),
        (446, 260, 170),

        (463, 260, 140),
        (464, 270, 170),
        (465, 270, 170),

        (470, 270, 140),
        (471, 280, 175),
        (472, 280, 175),

        (492, 280, 140),
        (493, 290, 175),
        (494, 290, 175),

        (511, 290, 145),
        (512, 300, 180),
        (513, 300, 180)
    ];

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var (id, _, newPower) in SkillUpdates)
            migrationBuilder.UpdateData(table: "Skills", keyColumn: "Id", keyValue: id, column: "Power", value: newPower);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var (id, oldPower, _) in SkillUpdates)
            migrationBuilder.UpdateData(table: "Skills", keyColumn: "Id", keyValue: id, column: "Power", value: oldPower);
    }
}