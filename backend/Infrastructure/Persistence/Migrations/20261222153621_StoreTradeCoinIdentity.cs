using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace backend.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261222153621_StoreTradeCoinIdentity : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "CoinName",
            table: "VirtualTransactions",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "CoinSymbol",
            table: "VirtualTransactions",
            type: "text",
            nullable: true);

        // Verified IDs present before snapshots were introduced. Leave unknown IDs unlabelled.
        migrationBuilder.Sql("""
            UPDATE "VirtualTransactions" AS t
            SET "CoinName" = coin.name, "CoinSymbol" = coin.symbol
            FROM (VALUES (1, 'Bitcoin', 'BTC'), (1027, 'Ethereum', 'ETH'), (5426, 'Solana', 'SOL'))
                AS coin(id, name, symbol)
            WHERE t."CmcCoinId" = coin.id;
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "CoinName",
            table: "VirtualTransactions");

        migrationBuilder.DropColumn(
            name: "CoinSymbol",
            table: "VirtualTransactions");
    }
}
