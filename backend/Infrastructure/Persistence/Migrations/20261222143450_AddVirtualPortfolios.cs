using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace backend.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261222143450_AddVirtualPortfolios : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "VirtualPortfolios",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                UserId = table.Column<string>(type: "text", nullable: false),
                QuoteCurrency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VirtualPortfolios", x => x.Id);
                table.CheckConstraint("CK_VirtualPortfolios_USD", "\"QuoteCurrency\" = 'USD'");
                table.ForeignKey(
                    name: "FK_VirtualPortfolios_AspNetUsers_UserId",
                    column: x => x.UserId,
                    principalTable: "AspNetUsers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "VirtualTransactions",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                PortfolioId = table.Column<int>(type: "integer", nullable: false),
                CmcCoinId = table.Column<int>(type: "integer", nullable: false),
                Side = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                Quantity = table.Column<decimal>(type: "numeric(28,16)", precision: 28, scale: 16, nullable: false),
                UnitPriceUsd = table.Column<decimal>(type: "numeric(28,16)", precision: 28, scale: 16, nullable: false),
                OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_VirtualTransactions", x => x.Id);
                table.CheckConstraint("CK_VirtualTransactions_Coin", "\"CmcCoinId\" > 0");
                table.CheckConstraint("CK_VirtualTransactions_Price", "\"UnitPriceUsd\" > 0");
                table.CheckConstraint("CK_VirtualTransactions_Quantity", "\"Quantity\" > 0");
                table.CheckConstraint("CK_VirtualTransactions_Side", "\"Side\" IN ('BUY', 'SELL')");
                table.ForeignKey(
                    name: "FK_VirtualTransactions_VirtualPortfolios_PortfolioId",
                    column: x => x.PortfolioId,
                    principalTable: "VirtualPortfolios",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_VirtualPortfolios_UserId",
            table: "VirtualPortfolios",
            column: "UserId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_VirtualTransactions_PortfolioId_OccurredAtUtc_Id",
            table: "VirtualTransactions",
            columns: new[] { "PortfolioId", "OccurredAtUtc", "Id" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "VirtualTransactions");

        migrationBuilder.DropTable(
            name: "VirtualPortfolios");
    }
}
