using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CryptoDash.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddParallelPaper : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "parallel_paper_experiments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    nova_wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lyra_wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_wallet_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_rules_hash = table.Column<string>(type: "text", nullable: false),
                    started_at = table.Column<long>(type: "bigint", nullable: false),
                    ends_at = table.Column<long>(type: "bigint", nullable: false),
                    protocol = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_parallel_paper_experiments", x => x.id);
                    table.ForeignKey(
                        name: "fk_parallel_paper_experiments_trading_wallets_lyra_wallet_id",
                        column: x => x.lyra_wallet_id,
                        principalTable: "trading_wallets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_parallel_paper_experiments_trading_wallets_nova_wallet_id",
                        column: x => x.nova_wallet_id,
                        principalTable: "trading_wallets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "parallel_paper_order_slots",
                columns: table => new
                {
                    user_id = table.Column<int>(type: "integer", nullable: false),
                    day_utc = table.Column<string>(type: "text", nullable: false),
                    slot = table.Column<int>(type: "integer", nullable: false),
                    intent_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_parallel_paper_order_slots", x => new { x.user_id, x.day_utc, x.slot });
                    table.CheckConstraint("ck_parallel_slot", "slot >= 0 AND slot < 6");
                    table.ForeignKey(
                        name: "fk_parallel_paper_order_slots_ai_paper_intent_intent_id",
                        column: x => x.intent_id,
                        principalTable: "ai_paper_intents",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_parallel_paper_experiments_lyra_wallet_id",
                table: "parallel_paper_experiments",
                column: "lyra_wallet_id");

            migrationBuilder.CreateIndex(
                name: "ix_parallel_paper_experiments_nova_wallet_id",
                table: "parallel_paper_experiments",
                column: "nova_wallet_id");

            migrationBuilder.CreateIndex(
                name: "ix_parallel_paper_experiments_user_id",
                table: "parallel_paper_experiments",
                column: "user_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_parallel_paper_order_slots_intent_id",
                table: "parallel_paper_order_slots",
                column: "intent_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "parallel_paper_experiments");

            migrationBuilder.DropTable(
                name: "parallel_paper_order_slots");
        }
    }
}
