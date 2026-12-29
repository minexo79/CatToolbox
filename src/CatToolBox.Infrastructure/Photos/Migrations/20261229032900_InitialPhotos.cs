using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CatToolBox.Infrastructure.Photos.Migrations
{
    /// <inheritdoc />
    public partial class InitialPhotos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Moves",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    BatchId = table.Column<Guid>(type: "TEXT", nullable: false),
                    UnitId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Source = table.Column<string>(type: "TEXT", nullable: false),
                    Target = table.Column<string>(type: "TEXT", nullable: false),
                    State = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    At = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Moves", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Photos",
                columns: table => new
                {
                    Path = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    Length = table.Column<long>(type: "INTEGER", nullable: false),
                    ModifiedUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    CapturedLocal = table.Column<DateTime>(type: "TEXT", nullable: false),
                    DateUncertain = table.Column<bool>(type: "INTEGER", nullable: false),
                    Camera = table.Column<string>(type: "TEXT", nullable: false),
                    Sharpness = table.Column<double>(type: "REAL", nullable: true),
                    Unanalyzable = table.Column<bool>(type: "INTEGER", nullable: false),
                    Mark = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    ReviewBatch = table.Column<Guid>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Photos", x => x.Path);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Moves_BatchId",
                table: "Moves",
                column: "BatchId");

            migrationBuilder.CreateIndex(
                name: "IX_Moves_State",
                table: "Moves",
                column: "State");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Moves");

            migrationBuilder.DropTable(
                name: "Photos");
        }
    }
}
