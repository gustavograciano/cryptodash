using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CryptoDash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOfficeLearning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "etag",
                table: "office_news_feeds",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "last_modified",
                table: "office_news_feeds",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "office_learning_notes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    run_id = table.Column<Guid>(type: "uuid", nullable: false),
                    wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    agent_id = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    created_at = table.Column<long>(type: "bigint", nullable: false),
                    environment = table.Column<string>(type: "text", nullable: false),
                    symbol = table.Column<string>(type: "text", nullable: false),
                    strategy_version = table.Column<string>(type: "text", nullable: false),
                    dataset_id = table.Column<string>(type: "text", nullable: false),
                    analysis_json = table.Column<string>(type: "text", nullable: false),
                    state = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    market_return_pct = table.Column<decimal>(type: "numeric(20,6)", precision: 20, scale: 6, nullable: true),
                    direction_matched = table.Column<bool>(type: "boolean", nullable: true),
                    anchor_close_time = table.Column<long>(type: "bigint", nullable: true),
                    reviewed_at = table.Column<long>(type: "bigint", nullable: true),
                    review_note = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_office_learning_notes", x => x.id);
                    table.ForeignKey(
                        name: "fk_office_learning_notes_office_agent_run_run_id",
                        column: x => x.run_id,
                        principalTable: "office_agent_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_office_learning_notes_run_id_agent_id",
                table: "office_learning_notes",
                columns: new[] { "run_id", "agent_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_office_learning_notes_user_id_agent_id_created_at",
                table: "office_learning_notes",
                columns: new[] { "user_id", "agent_id", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "office_learning_notes");

            migrationBuilder.DropColumn(
                name: "etag",
                table: "office_news_feeds");

            migrationBuilder.DropColumn(
                name: "last_modified",
                table: "office_news_feeds");
        }
    }
}
