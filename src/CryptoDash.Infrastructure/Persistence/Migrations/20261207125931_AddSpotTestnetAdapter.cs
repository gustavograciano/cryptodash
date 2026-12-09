using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CryptoDash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSpotTestnetAdapter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "spot_testnet_sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    key_fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    version = table.Column<Guid>(type: "uuid", nullable: false),
                    paused = table.Column<bool>(type: "boolean", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    baseline_json = table.Column<string>(type: "text", nullable: false),
                    balances_json = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    reconciled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_spot_testnet_sessions", x => x.id);
                    table.ForeignKey(
                        name: "fk_spot_testnet_sessions_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "spot_testnet_orders",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    client_order_id = table.Column<string>(type: "character varying(36)", maxLength: 36, nullable: false),
                    exchange_order_id = table.Column<long>(type: "bigint", nullable: true),
                    side = table.Column<string>(type: "text", nullable: false),
                    type = table.Column<string>(type: "text", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    price = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    stop_price = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    reference_price = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    reserved_quote = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    executed_quantity = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    cancel_requested = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_spot_testnet_orders", x => x.id);
                    table.ForeignKey(
                        name: "fk_spot_testnet_orders_spot_testnet_sessions_session_id",
                        column: x => x.session_id,
                        principalTable: "spot_testnet_sessions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "spot_testnet_trades",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    session_id = table.Column<Guid>(type: "uuid", nullable: false),
                    exchange_trade_id = table.Column<long>(type: "bigint", nullable: false),
                    time = table.Column<long>(type: "bigint", nullable: false),
                    price = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    quote_quantity = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    commission = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    commission_asset = table.Column<string>(type: "text", nullable: false),
                    source = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_spot_testnet_trades", x => x.id);
                    table.ForeignKey(
                        name: "fk_spot_testnet_trades_spot_testnet_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "spot_testnet_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_spot_testnet_orders_client_order_id",
                table: "spot_testnet_orders",
                column: "client_order_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_spot_testnet_orders_session_id_idempotency_key",
                table: "spot_testnet_orders",
                columns: new[] { "session_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_spot_testnet_sessions_key_fingerprint",
                table: "spot_testnet_sessions",
                column: "key_fingerprint",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_spot_testnet_sessions_user_id",
                table: "spot_testnet_sessions",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_spot_testnet_trades_order_id",
                table: "spot_testnet_trades",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_spot_testnet_trades_session_id_exchange_trade_id",
                table: "spot_testnet_trades",
                columns: new[] { "session_id", "exchange_trade_id" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "spot_testnet_trades");

            migrationBuilder.DropTable(
                name: "spot_testnet_orders");

            migrationBuilder.DropTable(
                name: "spot_testnet_sessions");
        }
    }
}
