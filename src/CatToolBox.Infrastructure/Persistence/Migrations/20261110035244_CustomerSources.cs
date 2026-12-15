using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CatToolBox.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CustomerSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CustomerSourceId",
                table: "Todos",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CustomerSources",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false, collation: "NOCASE"),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    IsDefault = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerSources", x => x.Id);
                });

            // Carry the old fixed SourceLabel values over into the new editable list (fixed ids, see
            // DefaultCustomerSources). Only when some todo used a label; a fresh database is seeded by
            // DatabaseInitializer in the user's language instead.
            migrationBuilder.Sql(@"
INSERT INTO CustomerSources (Id, Name, SortOrder, IsDefault)
SELECT Id, Name, SortOrder, 1 FROM (
    SELECT '5C1B8F2E-0000-4000-8000-000000000001' AS Id, 'LINE' AS Name, 0 AS SortOrder
    UNION ALL SELECT '5C1B8F2E-0000-4000-8000-000000000002', 'Phone', 1
    UNION ALL SELECT '5C1B8F2E-0000-4000-8000-000000000003', 'Email', 2
    UNION ALL SELECT '5C1B8F2E-0000-4000-8000-000000000004', 'Other', 3
) WHERE EXISTS (SELECT 1 FROM Todos WHERE SourceLabel IS NOT NULL);");

            migrationBuilder.Sql(@"
UPDATE Todos SET CustomerSourceId = CASE SourceLabel
    WHEN 'Line'  THEN '5C1B8F2E-0000-4000-8000-000000000001'
    WHEN 'Phone' THEN '5C1B8F2E-0000-4000-8000-000000000002'
    WHEN 'Email' THEN '5C1B8F2E-0000-4000-8000-000000000003'
    WHEN 'Other' THEN '5C1B8F2E-0000-4000-8000-000000000004'
END
WHERE SourceLabel IS NOT NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_Todos_CustomerSourceId",
                table: "Todos",
                column: "CustomerSourceId");

            migrationBuilder.CreateIndex(
                name: "IX_CustomerSources_Name",
                table: "CustomerSources",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Todos_CustomerSources_CustomerSourceId",
                table: "Todos",
                column: "CustomerSourceId",
                principalTable: "CustomerSources",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.DropColumn(
                name: "SourceLabel",
                table: "Todos");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Todos_CustomerSources_CustomerSourceId",
                table: "Todos");

            migrationBuilder.DropTable(
                name: "CustomerSources");

            migrationBuilder.DropIndex(
                name: "IX_Todos_CustomerSourceId",
                table: "Todos");

            migrationBuilder.DropColumn(
                name: "CustomerSourceId",
                table: "Todos");

            migrationBuilder.AddColumn<string>(
                name: "SourceLabel",
                table: "Todos",
                type: "TEXT",
                maxLength: 20,
                nullable: true);
        }
    }
}
