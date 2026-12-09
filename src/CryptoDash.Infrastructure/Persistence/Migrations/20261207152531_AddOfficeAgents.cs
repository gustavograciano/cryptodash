using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CryptoDash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOfficeAgents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "office_agent_budgets",
                columns: table => new
                {
                    day_utc = table.Column<string>(type: "text", nullable: false),
                    spent_micros = table.Column<long>(type: "bigint", nullable: false),
                    reserved_micros = table.Column<long>(type: "bigint", nullable: false),
                    halted = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_office_agent_budgets", x => x.day_utc);
                });

            migrationBuilder.CreateTable(
                name: "office_agent_runs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    context_json = table.Column<string>(type: "text", nullable: false),
                    turns_json = table.Column<string>(type: "text", nullable: false),
                    state = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    active_agent_id = table.Column<string>(type: "text", nullable: true),
                    execution_gate = table.Column<string>(type: "text", nullable: false),
                    created_at = table.Column<long>(type: "bigint", nullable: false),
                    completed_at = table.Column<long>(type: "bigint", nullable: true),
                    lease_until = table.Column<long>(type: "bigint", nullable: false),
                    version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_office_agent_runs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "office_agent_calls",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    sequence = table.Column<int>(type: "integer", nullable: false),
                    agent_id = table.Column<string>(type: "text", nullable: false),
                    day_utc = table.Column<string>(type: "text", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    reserved_micros = table.Column<long>(type: "bigint", nullable: false),
                    actual_micros = table.Column<long>(type: "bigint", nullable: false),
                    input_tokens = table.Column<int>(type: "integer", nullable: false),
                    output_tokens = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<long>(type: "bigint", nullable: false),
                    provider_request_id = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_office_agent_calls", x => x.id);
                    table.ForeignKey(
                        name: "fk_office_agent_calls_office_agent_runs_run_id",
                        column: x => x.run_id,
                        principalTable: "office_agent_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_office_agent_calls_day_utc_user_id",
                table: "office_agent_calls",
                columns: new[] { "day_utc", "user_id" });

            migrationBuilder.CreateIndex(
                name: "ix_office_agent_calls_run_id_sequence",
                table: "office_agent_calls",
                columns: new[] { "run_id", "sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_office_agent_runs_state_created_at",
                table: "office_agent_runs",
                columns: new[] { "state", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_office_agent_runs_user_id_fingerprint",
                table: "office_agent_runs",
                columns: new[] { "user_id", "fingerprint" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "office_agent_budgets");

            migrationBuilder.DropTable(
                name: "office_agent_calls");

            migrationBuilder.DropTable(
                name: "office_agent_runs");
        }
    }
}
