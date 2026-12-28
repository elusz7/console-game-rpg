using Microsoft.EntityFrameworkCore.Migrations;

namespace ConsoleGameEntities.Migrations
{
    public partial class RestoreRoomForeignKeyTrust : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Validate existing room relationships and restore foreign key trust.
            migrationBuilder.Sql("ALTER TABLE dbo.Rooms WITH CHECK CHECK CONSTRAINT ALL;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Intentionally empty. Rolling back should not invalidate trusted constraints.
        }
    }
}