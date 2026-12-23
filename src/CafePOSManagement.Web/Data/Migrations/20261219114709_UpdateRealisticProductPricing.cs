using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CafePOSManagement.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class UpdateRealisticProductPricing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Guard để an toàn trên cả DB mới lẫn DB cũ đã được Program.cs thêm cột UnitPrice
            migrationBuilder.Sql(@"
IF COL_LENGTH('dbo.Ingredients', 'UnitPrice') IS NULL
BEGIN
    ALTER TABLE [Ingredients] ADD [UnitPrice] decimal(18,2) NOT NULL CONSTRAINT [DF_Ingredients_UnitPrice] DEFAULT (0);
END");

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p1",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 35000m, 29000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p10",
                column: "Price",
                value: 35000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p11",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { null, 29000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p12",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 45000m, 39000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p13",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 45000m, 39000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p14",
                column: "Price",
                value: 25000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p15",
                column: "Price",
                value: 39000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p16",
                column: "Price",
                value: 39000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p17",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 35000m, 29000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p18",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 45000m, 39000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p19",
                column: "Price",
                value: 29000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p2",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 42000m, 35000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p20",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 35000m, 29000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p21",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 35000m, 29000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p22",
                column: "Price",
                value: 25000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p23",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 60000m, 49000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p24",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 88000m, 79000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p25",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 84000m, 75000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p4",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { null, 29000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p5",
                column: "Price",
                value: 35000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p6",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { null, 25000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p7",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 39000m, 32000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p8",
                column: "Price",
                value: 25000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p9",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 49000m, 45000m });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Giữ nguyên cột UnitPrice khi rollback vì cột này được tạo riêng trong Program.cs (commit d4bfd21)

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p1",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 55000m, 45000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p10",
                column: "Price",
                value: 49000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p11",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 55000m, 49000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p12",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 35000m, 29000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p13",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 65000m, 45000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p14",
                column: "Price",
                value: 22000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p15",
                column: "Price",
                value: 60000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p16",
                column: "Price",
                value: 45000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p17",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 65000m, 55000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p18",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 69000m, 59000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p19",
                column: "Price",
                value: 49000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p2",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 65000m, 55000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p20",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 55000m, 48000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p21",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 52000m, 45000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p22",
                column: "Price",
                value: 42000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p23",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 50000m, 35000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p24",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 59000m, 43000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p25",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 65000m, 45000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p4",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 45000m, 40000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p5",
                column: "Price",
                value: 39000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p6",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 75000m, 65000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p7",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 60000m, 55000m });

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p8",
                column: "Price",
                value: 45000m);

            migrationBuilder.UpdateData(
                table: "Products",
                keyColumn: "Id",
                keyValue: "p9",
                columns: new[] { "OriginalPrice", "Price" },
                values: new object[] { 65000m, 59000m });
        }
    }
}
