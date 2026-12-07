using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CryptoDash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddVirtualTradingDesk : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "trading_accounts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    environment = table.Column<string>(type: "text", nullable: false),
                    paused = table.Column<bool>(type: "boolean", nullable: false),
                    pause_reason = table.Column<string>(type: "text", nullable: false),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trading_accounts", x => x.id);
                    table.ForeignKey(
                        name: "fk_trading_accounts_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trading_datasets",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    exchange = table.Column<string>(type: "text", nullable: false),
                    symbol = table.Column<string>(type: "text", nullable: false),
                    interval = table.Column<string>(type: "text", nullable: false),
                    base_asset = table.Column<string>(type: "text", nullable: false),
                    quote_asset = table.Column<string>(type: "text", nullable: false),
                    volume_unit = table.Column<string>(type: "text", nullable: false),
                    source = table.Column<string>(type: "text", nullable: false),
                    source_checksum = table.Column<string>(type: "text", nullable: false),
                    candles_json = table.Column<string>(type: "text", nullable: false),
                    imported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trading_datasets", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "trading_wallets",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dataset_id = table.Column<string>(type: "character varying(64)", nullable: false),
                    strategy_version = table.Column<string>(type: "text", nullable: false),
                    parameters_json = table.Column<string>(type: "text", nullable: false),
                    initial_cash = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    cash = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    locked_cash = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    locked_quantity = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    cost_basis = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    realized_pnl = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    fees = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    high_water = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    last_open_time = table.Column<long>(type: "bigint", nullable: true),
                    feed_state = table.Column<string>(type: "text", nullable: false),
                    feed_reason = table.Column<string>(type: "text", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trading_wallets", x => x.id);
                    table.ForeignKey(
                        name: "fk_trading_wallets_trading_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "trading_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_trading_wallets_trading_datasets_dataset_id",
                        column: x => x.dataset_id,
                        principalTable: "trading_datasets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trading_decisions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    open_time = table.Column<long>(type: "bigint", nullable: false),
                    close_time = table.Column<long>(type: "bigint", nullable: false),
                    signal = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    fast = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: true),
                    slow = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: true),
                    risk_allowed = table.Column<bool>(type: "boolean", nullable: false),
                    risk_reason = table.Column<string>(type: "text", nullable: false),
                    planned_loss = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    equity = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    benchmark = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    drawdown_pct = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    cash = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trading_decisions", x => x.id);
                    table.ForeignKey(
                        name: "fk_trading_decisions_trading_wallets_wallet_id",
                        column: x => x.wallet_id,
                        principalTable: "trading_wallets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trading_orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    decision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    side = table.Column<string>(type: "text", nullable: false),
                    kind = table.Column<string>(type: "text", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    reserved_cash = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    stop_price = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    target_price = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    eligible_open_time = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trading_orders", x => x.id);
                    table.ForeignKey(
                        name: "fk_trading_orders_trading_decisions_decision_id",
                        column: x => x.decision_id,
                        principalTable: "trading_decisions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trading_fills",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    time = table.Column<long>(type: "bigint", nullable: false),
                    price = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    commission = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    commission_asset = table.Column<string>(type: "text", nullable: false),
                    cash_delta = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    asset_delta = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    realized_pnl = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trading_fills", x => x.id);
                    table.ForeignKey(
                        name: "fk_trading_fills_trading_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "trading_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_trading_accounts_user_id",
                table: "trading_accounts",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_trading_decisions_wallet_id_open_time",
                table: "trading_decisions",
                columns: new[] { "wallet_id", "open_time" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trading_fills_order_id",
                table: "trading_fills",
                column: "order_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trading_orders_decision_id",
                table: "trading_orders",
                column: "decision_id");

            migrationBuilder.CreateIndex(
                name: "ix_trading_wallets_account_id",
                table: "trading_wallets",
                column: "account_id");

            migrationBuilder.CreateIndex(
                name: "ix_trading_wallets_dataset_id",
                table: "trading_wallets",
                column: "dataset_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "trading_fills");

            migrationBuilder.DropTable(
                name: "trading_orders");

            migrationBuilder.DropTable(
                name: "trading_decisions");

            migrationBuilder.DropTable(
                name: "trading_wallets");

            migrationBuilder.DropTable(
                name: "trading_accounts");

            migrationBuilder.DropTable(
                name: "trading_datasets");
        }
    }
}
