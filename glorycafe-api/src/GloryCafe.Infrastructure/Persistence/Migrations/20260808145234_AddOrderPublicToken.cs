using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GloryCafe.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Adds the anonymous lookup token (GC-007 · C10).
    ///
    /// Hand-written rather than left as scaffolded. The generated version
    /// added the column with a single default of "" across every existing
    /// row and then created a UNIQUE index — which fails outright on a
    /// database holding two orders, and on a database holding one leaves
    /// a live order addressable by an empty token. It only ever worked on
    /// an empty database.
    ///
    /// The nullable -> backfill -> NOT NULL -> index sequence below is the
    /// same shape as AddDailyOrderNumber, and never leaves the table in a
    /// state where a token is guessable.
    /// </summary>
    public partial class AddOrderPublicToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PublicToken",
                table: "orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            // gen_random_uuid() is volatile, so each row gets its own
            // value — 122 bits of entropy, hex, URL-safe. Built in since
            // PostgreSQL 13; the project targets 18.
            migrationBuilder.Sql(
                """
                UPDATE orders
                SET "PublicToken" = replace(gen_random_uuid()::text, '-', '')
                WHERE "PublicToken" IS NULL;
                """);

            migrationBuilder.Sql(
                """
                ALTER TABLE orders ALTER COLUMN "PublicToken" SET NOT NULL;
                """);

            migrationBuilder.CreateIndex(
                name: "IX_orders_PublicToken",
                table: "orders",
                column: "PublicToken",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_orders_PublicToken",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "PublicToken",
                table: "orders");
        }
    }
}
