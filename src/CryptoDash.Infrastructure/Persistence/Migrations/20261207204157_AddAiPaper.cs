using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CryptoDash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAiPaper : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "initial_asset_cost",
                table: "trading_wallets",
                type: "numeric(28,12)",
                precision: 28,
                scale: 12,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "initial_quantity",
                table: "trading_wallets",
                type: "numeric(28,12)",
                precision: 28,
                scale: 12,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "quote_asset",
                table: "trading_wallets",
                type: "text",
                nullable: false,
                defaultValue: "USDT");

            migrationBuilder.AddColumn<long>(
                name: "not_before_event_time",
                table: "trading_orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ai_paper_intents",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<long>(type: "bigint", nullable: false),
                    requested_action = table.Column<string>(type: "text", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    decision_id = table.Column<Guid>(type: "uuid", nullable: true),
                    evidence_json = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ai_paper_intents", x => x.id);
                    table.ForeignKey(
                        name: "fk_ai_paper_intents_office_agent_run_id",
                        column: x => x.id,
                        principalTable: "office_agent_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ai_paper_intents_trading_wallets_wallet_id",
                        column: x => x.wallet_id,
                        principalTable: "trading_wallets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ai_paper_scenarios",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    idempotency_key = table.Column<string>(type: "text", nullable: false),
                    policy_version = table.Column<string>(type: "text", nullable: false),
                    started_at = table.Column<long>(type: "bigint", nullable: false),
                    ends_at = table.Column<long>(type: "bigint", nullable: false),
                    local_date = table.Column<string>(type: "text", nullable: false),
                    initial_btc_brl = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    initial_cash_brl = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    seed_price = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    seed_quantity = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    seed_quote_json = table.Column<string>(type: "text", nullable: false),
                    last_mark_at = table.Column<long>(type: "bigint", nullable: false),
                    last_equity_brl = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    last_price_brl = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ai_paper_scenarios", x => x.id);
                    table.ForeignKey(
                        name: "fk_ai_paper_scenarios_trading_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "trading_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_ai_paper_scenarios_trading_wallets_wallet_id",
                        column: x => x.wallet_id,
                        principalTable: "trading_wallets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ai_paper_intents_user_id_wallet_id_created_at",
                table: "ai_paper_intents",
                columns: new[] { "user_id", "wallet_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_ai_paper_intents_wallet_id",
                table: "ai_paper_intents",
                column: "wallet_id");

            migrationBuilder.CreateIndex(
                name: "ix_ai_paper_scenarios_account_id",
                table: "ai_paper_scenarios",
                column: "account_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ai_paper_scenarios_user_id_idempotency_key",
                table: "ai_paper_scenarios",
                columns: new[] { "user_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ai_paper_scenarios_wallet_id",
                table: "ai_paper_scenarios",
                column: "wallet_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_paper_intents");

            migrationBuilder.DropTable(
                name: "ai_paper_scenarios");

            migrationBuilder.DropColumn(
                name: "initial_asset_cost",
                table: "trading_wallets");

            migrationBuilder.DropColumn(
                name: "initial_quantity",
                table: "trading_wallets");

            migrationBuilder.DropColumn(
                name: "quote_asset",
                table: "trading_wallets");

            migrationBuilder.DropColumn(
                name: "not_before_event_time",
                table: "trading_orders");
        }
    }
}
