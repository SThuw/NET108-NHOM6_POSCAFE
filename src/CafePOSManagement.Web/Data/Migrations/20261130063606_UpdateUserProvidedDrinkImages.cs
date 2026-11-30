using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CafePOSManagement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class UpdateUserProvidedDrinkImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p17",
                column: "ImageUrl",
                value: "https://images.unsplash.com/photo-1749280447307-31a68eb38673?auto=format&fit=crop&w=800&q=85");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p18",
                column: "ImageUrl",
                value: "/images/menu/matcha-freeze.png");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p19",
                column: "ImageUrl",
                value: "/images/menu/cacao-sua.png");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p21",
                column: "ImageUrl",
                value: "/images/menu/hong-tra-macchiato.png");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p22",
                column: "ImageUrl",
                value: "/images/menu/tra-sua-lai.png");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p17",
                column: "ImageUrl",
                value: "https://images.unsplash.com/photo-1536256263959-770b48d82b0a?auto=format&fit=crop&w=800&q=85");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p18",
                column: "ImageUrl",
                value: "https://images.unsplash.com/photo-1749280447307-31a68eb38673?auto=format&fit=crop&w=800&q=85");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p19",
                column: "ImageUrl",
                value: "https://images.unsplash.com/photo-1542990253-0d0f5be5f0ed?auto=format&fit=crop&w=800&q=85");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p21",
                column: "ImageUrl",
                value: "https://images.unsplash.com/photo-1788016284566-c7f5d5dadc10?auto=format&fit=crop&w=800&q=85");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p22",
                column: "ImageUrl",
                value: "https://images.unsplash.com/photo-1575417634984-8e608b88a04b?auto=format&fit=crop&w=800&q=85");
        }
    }
}
