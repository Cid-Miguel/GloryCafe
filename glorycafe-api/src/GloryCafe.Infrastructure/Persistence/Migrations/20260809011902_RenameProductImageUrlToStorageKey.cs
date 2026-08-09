using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GloryCafe.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RenameProductImageUrlToStorageKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "ImageUrl",
                table: "products",
                newName: "ImageStorageKey");

            // The column now holds keys, so the rows must stop holding
            // paths. Without this the stored "/uploads/products/x.jpg"
            // would be composed into ".../uploads//uploads/products/x.jpg".
            migrationBuilder.Sql("""
                UPDATE products
                SET "ImageStorageKey" = regexp_replace("ImageStorageKey", '^/uploads/', '')
                WHERE "ImageStorageKey" LIKE '/uploads/%';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "ImageStorageKey",
                table: "products",
                newName: "ImageUrl");

            migrationBuilder.Sql("""
                UPDATE products
                SET "ImageUrl" = '/uploads/' || "ImageUrl"
                WHERE "ImageUrl" IS NOT NULL
                  AND "ImageUrl" NOT LIKE '/uploads/%';
                """);
        }
    }
}
