using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CryptoDash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddFrozenPaperExtension : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_paper_extensions",
                columns: table => new
                {
                    wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    frozen_at = table.Column<long>(type: "bigint", nullable: false),
                    previous_ends_at = table.Column<long>(type: "bigint", nullable: false),
                    ends_at = table.Column<long>(type: "bigint", nullable: false),
                    rules_json = table.Column<string>(type: "text", nullable: false),
                    rules_hash = table.Column<string>(type: "text", nullable: false),
                    baseline_json = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ai_paper_extensions", x => x.wallet_id);
                    table.ForeignKey(
                        name: "fk_ai_paper_extensions_trading_wallets_wallet_id",
                        column: x => x.wallet_id,
                        principalTable: "trading_wallets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_paper_extensions");
        }
    }
}
