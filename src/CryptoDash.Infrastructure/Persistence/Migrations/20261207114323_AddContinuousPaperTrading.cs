using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CryptoDash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddContinuousPaperTrading : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "benchmark_cash",
                table: "trading_wallets",
                type: "numeric(28,12)",
                precision: 28,
                scale: 12,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "benchmark_observation_id",
                table: "trading_wallets",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "benchmark_quantity",
                table: "trading_wallets",
                type: "numeric(28,12)",
                precision: 28,
                scale: 12,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<Guid>(
                name: "position_decision_id",
                table: "trading_wallets",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "position_stop",
                table: "trading_wallets",
                type: "numeric(28,12)",
                precision: 28,
                scale: 12,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "position_target",
                table: "trading_wallets",
                type: "numeric(28,12)",
                precision: 28,
                scale: 12,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "observation_id",
                table: "trading_fills",
                type: "character varying(64)",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "reference_price",
                table: "trading_fills",
                type: "numeric(28,12)",
                precision: 28,
                scale: 12,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "observation_id",
                table: "trading_decisions",
                type: "character varying(64)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "trading_candles",
                columns: table => new
                {
                    dataset_id = table.Column<string>(type: "character varying(64)", nullable: false),
                    open_time = table.Column<long>(type: "bigint", nullable: false),
                    close_time = table.Column<long>(type: "bigint", nullable: false),
                    open = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    high = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    low = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    close = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    volume = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    source = table.Column<string>(type: "text", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trading_candles", x => new { x.dataset_id, x.open_time });
                    table.ForeignKey(
                        name: "fk_trading_candles_trading_datasets_dataset_id",
                        column: x => x.dataset_id,
                        principalTable: "trading_datasets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "trading_observations",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    event_time = table.Column<long>(type: "bigint", nullable: false),
                    open_time = table.Column<long>(type: "bigint", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    price = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    raw_payload = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trading_observations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "trading_paper_sessions",
                columns: table => new
                {
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    reason = table.Column<string>(type: "text", nullable: false),
                    activated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_recovery_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_event_time = table.Column<long>(type: "bigint", nullable: true),
                    last_closed_open_time = table.Column<long>(type: "bigint", nullable: true),
                    last_price = table.Column<decimal>(type: "numeric(28,12)", precision: 28, scale: 12, nullable: false),
                    reconnections = table.Column<int>(type: "integer", nullable: false),
                    duplicate_events = table.Column<long>(type: "bigint", nullable: false),
                    rejected_events = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trading_paper_sessions", x => x.account_id);
                    table.ForeignKey(
                        name: "fk_trading_paper_sessions_trading_accounts_account_id",
                        column: x => x.account_id,
                        principalTable: "trading_accounts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_trading_fills_observation_id",
                table: "trading_fills",
                column: "observation_id");

            migrationBuilder.CreateIndex(
                name: "ix_trading_decisions_observation_id",
                table: "trading_decisions",
                column: "observation_id");

            migrationBuilder.AddForeignKey(
                name: "fk_trading_decisions_trading_observation_observation_id",
                table: "trading_decisions",
                column: "observation_id",
                principalTable: "trading_observations",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_trading_fills_trading_observation_observation_id",
                table: "trading_fills",
                column: "observation_id",
                principalTable: "trading_observations",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_trading_decisions_trading_observation_observation_id",
                table: "trading_decisions");

            migrationBuilder.DropForeignKey(
                name: "fk_trading_fills_trading_observation_observation_id",
                table: "trading_fills");

            migrationBuilder.DropTable(
                name: "trading_candles");

            migrationBuilder.DropTable(
                name: "trading_observations");

            migrationBuilder.DropTable(
                name: "trading_paper_sessions");

            migrationBuilder.DropIndex(
                name: "ix_trading_fills_observation_id",
                table: "trading_fills");

            migrationBuilder.DropIndex(
                name: "ix_trading_decisions_observation_id",
                table: "trading_decisions");

            migrationBuilder.DropColumn(
                name: "benchmark_cash",
                table: "trading_wallets");

            migrationBuilder.DropColumn(
                name: "benchmark_observation_id",
                table: "trading_wallets");

            migrationBuilder.DropColumn(
                name: "benchmark_quantity",
                table: "trading_wallets");

            migrationBuilder.DropColumn(
                name: "position_decision_id",
                table: "trading_wallets");

            migrationBuilder.DropColumn(
                name: "position_stop",
                table: "trading_wallets");

            migrationBuilder.DropColumn(
                name: "position_target",
                table: "trading_wallets");

            migrationBuilder.DropColumn(
                name: "observation_id",
                table: "trading_fills");

            migrationBuilder.DropColumn(
                name: "reference_price",
                table: "trading_fills");

            migrationBuilder.DropColumn(
                name: "observation_id",
                table: "trading_decisions");
        }
    }
}
