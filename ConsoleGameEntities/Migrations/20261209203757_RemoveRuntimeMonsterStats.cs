using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ConsoleGameEntities.Migrations
{
    /// <inheritdoc />
    public partial class RemoveRuntimeMonsterStats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Affinity",
                table: "Monsters");

            migrationBuilder.DropColumn(
                name: "AggressionLevel",
                table: "Monsters");

            migrationBuilder.DropColumn(
                name: "AttackElement",
                table: "Monsters");

            migrationBuilder.DropColumn(
                name: "AttackPower",
                table: "Monsters");

            migrationBuilder.DropColumn(
                name: "DefensePower",
                table: "Monsters");

            migrationBuilder.DropColumn(
                name: "ElementalPower",
                table: "Monsters");

            migrationBuilder.DropColumn(
                name: "MaxHealth",
                table: "Monsters");

            migrationBuilder.DropColumn(
                name: "Resilience",
                table: "Monsters");

            migrationBuilder.DropColumn(
                name: "Resistance",
                table: "Monsters");

            migrationBuilder.DropColumn(
                name: "Vulnerability",
                table: "Monsters");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Affinity",
                table: "Monsters",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AggressionLevel",
                table: "Monsters",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "AttackElement",
                table: "Monsters",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AttackPower",
                table: "Monsters",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "DefensePower",
                table: "Monsters",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ElementalPower",
                table: "Monsters",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxHealth",
                table: "Monsters",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Resilience",
                table: "Monsters",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Resistance",
                table: "Monsters",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Vulnerability",
                table: "Monsters",
                type: "int",
                nullable: true);
        }
    }
}
