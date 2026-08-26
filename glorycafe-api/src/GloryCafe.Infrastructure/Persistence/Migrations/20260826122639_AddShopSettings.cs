using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GloryCafe.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The barista's stop tap (GC-007 · C9 sibling).
    ///
    /// One row, pinned to Id = 1 by a check constraint: a second row would
    /// mean two answers to "are we taking orders?" and no rule for which
    /// one wins.
    ///
    /// The scaffold created the table and stopped there. The seed below is
    /// hand-added — without it a freshly migrated database has no row, and
    /// while ShopAvailability is written to read that as "running", relying
    /// on the fallback for the normal case would leave the only tested path
    /// being the exceptional one.
    /// </summary>
    public partial class AddShopSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "shop_settings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false),
                    OrdersPaused = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                    PausedReason = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PausedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "CURRENT_TIMESTAMP")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_shop_settings", x => x.Id);
                    table.CheckConstraint("CK_shop_settings_singleton", "\"Id\" = 1");
                });

            // The cafe starts taking orders. ON CONFLICT so that re-running
            // this against a database that already has the row is a no-op
            // rather than a failed deployment.
            migrationBuilder.Sql(
                """
                INSERT INTO shop_settings ("Id", "OrdersPaused", "PausedReason", "PausedAt")
                VALUES (1, false, NULL, NULL)
                ON CONFLICT ("Id") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "shop_settings");
        }
    }
}
