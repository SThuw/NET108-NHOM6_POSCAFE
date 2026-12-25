using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CafePOSManagement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRecipeSizeLQuantity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "SizeLQuantityRequired",
                table: "ProductRecipes",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProductRecipes_SizeLQty",
                table: "ProductRecipes",
                sql: "[SizeLQuantityRequired] IS NULL OR [SizeLQuantityRequired] > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ProductRecipes_SizeLQty",
                table: "ProductRecipes");

            migrationBuilder.DropColumn(
                name: "SizeLQuantityRequired",
                table: "ProductRecipes");
        }
    }
}
