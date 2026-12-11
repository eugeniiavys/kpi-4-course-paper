using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CityScript.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MergeGardenIntoPark : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Сади й сквери стають парками; їхній visit_minutes лишається як був.
            migrationBuilder.Sql("UPDATE locations SET category_code = 'park', updated_at = now() WHERE category_code = 'garden';");

            migrationBuilder.DeleteData(
                table: "categories",
                keyColumn: "code",
                keyValue: "garden");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "categories",
                columns: new[] { "code", "created_at", "default_price_level", "default_visit_minutes", "icon", "interest", "name_uk", "updated_at" },
                values: new object[] { "garden", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)0, 45, "flower-2", "Nature", "Сад або сквер", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) });
        }
    }
}
