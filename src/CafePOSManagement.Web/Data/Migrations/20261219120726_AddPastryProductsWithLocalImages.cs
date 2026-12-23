using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CafePOSManagement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddPastryProductsWithLocalImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "Products",
                columns: new[] { "Id", "CategoryId", "CreatedAt", "Description", "ImageUrl", "IsAvailable", "Name", "OriginalPrice", "Price" },
                values: new object[,]
                {
                    { "p26", "snack", new DateTimeOffset(new DateTime(2026, 11, 7, 8, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 7, 0, 0, 0)), "Bánh Croissant trứng muối — món đặc sắc của CafePOS.", "/images/menu/croissant-trung-muoi.jpg", true, "Bánh Croissant trứng muối", 60000m, 55000m },
                    { "p27", "snack", new DateTimeOffset(new DateTime(2026, 11, 7, 8, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 7, 0, 0, 0)), "Bánh cuộn trà xanh — món đặc sắc của CafePOS.", "/images/menu/banh-cuon-tra-xanh.jpg", true, "Bánh cuộn trà xanh", 55000m, 49000m },
                    { "p28", "snack", new DateTimeOffset(new DateTime(2026, 11, 7, 8, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 7, 0, 0, 0)), "Bánh su kem — món đặc sắc của CafePOS.", "/images/menu/banh-su-kem.jpg", true, "Bánh su kem", 45000m, 39000m },
                    { "p29", "sandwich", new DateTimeOffset(new DateTime(2026, 11, 7, 8, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 7, 0, 0, 0)), "Bánh mì bơ tỏi — món đặc sắc của CafePOS.", "/images/menu/banh-mi-bo-toi.jpg", true, "Bánh mì bơ tỏi", 55000m, 49000m }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p26");

            migrationBuilder.DeleteData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p27");

            migrationBuilder.DeleteData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p28");

            migrationBuilder.DeleteData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p29");
        }
    }
}
