using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CatToolBox.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Customer source → message source, customer name → note. Hand-written: the scaffolded version dropped and
    /// re-created the source table, which would lose the user's sources. These are renames only; SQLite rewrites the
    /// foreign key in Todos when the referenced table is renamed.
    /// </summary>
    public partial class RenameMessageSourceAndNote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) =>
            Rename(migrationBuilder, "CustomerSources", "MessageSources", "CustomerSourceId", "MessageSourceId", "CustomerName", "Note");

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            Rename(migrationBuilder, "MessageSources", "CustomerSources", "MessageSourceId", "CustomerSourceId", "Note", "CustomerName");

        private static void Rename(MigrationBuilder b, string fromTable, string toTable, string fromKey, string toKey, string fromText, string toText)
        {
            b.DropIndex(name: $"IX_{fromTable}_Name", table: fromTable);
            b.DropIndex(name: $"IX_Todos_{fromKey}", table: "Todos");

            b.RenameTable(name: fromTable, newName: toTable);
            b.RenameColumn(name: fromKey, table: "Todos", newName: toKey);
            b.RenameColumn(name: fromText, table: "Todos", newName: toText);

            b.CreateIndex(name: $"IX_{toTable}_Name", table: toTable, column: "Name", unique: true);
            b.CreateIndex(name: $"IX_Todos_{toKey}", table: "Todos", column: toKey);
        }
    }
}
