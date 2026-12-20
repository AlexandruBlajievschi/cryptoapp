using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace backend.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261220131148_AddDefaultWatchlists : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Watchlists",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                UserId = table.Column<string>(type: "text", nullable: false),
                Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                IsDefault = table.Column<bool>(type: "boolean", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Watchlists", x => x.Id);
                table.ForeignKey(
                    name: "FK_Watchlists_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "WatchlistItems",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                WatchlistId = table.Column<int>(type: "integer", nullable: false),
                CmcCoinId = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WatchlistItems", x => x.Id);
                table.ForeignKey(
                    name: "FK_WatchlistItems_Watchlists_WatchlistId",
                    column: x => x.WatchlistId,
                    principalTable: "Watchlists",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_WatchlistItems_WatchlistId_CmcCoinId",
            table: "WatchlistItems",
            columns: new[] { "WatchlistId", "CmcCoinId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Watchlists_UserId",
            table: "Watchlists",
            column: "UserId",
            unique: true,
            filter: "\"IsDefault\"");

        // The new table is empty. Provision accounts created before this migration.
        migrationBuilder.Sql("""
            INSERT INTO "Watchlists" ("UserId", "Name", "IsDefault")
            SELECT "Id", 'My Watchlist', TRUE FROM "AspNetUsers"
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "WatchlistItems");

        migrationBuilder.DropTable(
            name: "Watchlists");
    }
}
