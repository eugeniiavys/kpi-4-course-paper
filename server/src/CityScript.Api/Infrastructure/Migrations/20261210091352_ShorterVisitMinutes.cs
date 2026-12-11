using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CityScript.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ShorterVisitMinutes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "code",
                keyValue: "bar",
                column: "default_visit_minutes",
                value: 60);

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "code",
                keyValue: "cafe",
                column: "default_visit_minutes",
                value: 40);

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "code",
                keyValue: "gallery",
                column: "default_visit_minutes",
                value: 50);

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "code",
                keyValue: "museum",
                column: "default_visit_minutes",
                value: 50);

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "code",
                keyValue: "park",
                column: "default_visit_minutes",
                value: 50);

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "code",
                keyValue: "restaurant",
                column: "default_visit_minutes",
                value: 70);

            // Уже імпортовані OSM-локації отримують нові типові значення (лише зменшення).
            // Кураторські (source = 'Manual') оновлює повторний прогін scripts/import_curated.py.
            migrationBuilder.Sql("""
                UPDATE locations l SET visit_minutes = c.default_visit_minutes, updated_at = now()
                FROM categories c
                WHERE l.category_code = c.code AND l.source = 'Osm'
                  AND c.code IN ('cafe', 'bar', 'restaurant', 'gallery', 'museum', 'park')
                  AND l.visit_minutes > c.default_visit_minutes;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "code",
                keyValue: "bar",
                column: "default_visit_minutes",
                value: 90);

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "code",
                keyValue: "cafe",
                column: "default_visit_minutes",
                value: 45);

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "code",
                keyValue: "gallery",
                column: "default_visit_minutes",
                value: 60);

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "code",
                keyValue: "museum",
                column: "default_visit_minutes",
                value: 90);

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "code",
                keyValue: "park",
                column: "default_visit_minutes",
                value: 60);

            migrationBuilder.UpdateData(
                table: "categories",
                keyColumn: "code",
                keyValue: "restaurant",
                column: "default_visit_minutes",
                value: 90);
        }
    }
}
