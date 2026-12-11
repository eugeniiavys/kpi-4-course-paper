using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CityScript.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LocationStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "locations",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Pending");

            // is_hidden → status: приховані — Rejected, ручні — Published, OSM — Pending до повторного імпорту
            // (він опублікує записи з wikidata) і перевірки через Serper.
            migrationBuilder.Sql("""
                UPDATE locations SET status = CASE
                    WHEN is_hidden THEN 'Rejected'
                    WHEN source = 'Manual' THEN 'Published'
                    ELSE 'Pending' END;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "status",
                table: "locations",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16,
                oldDefaultValue: "Pending");

            migrationBuilder.DropColumn(
                name: "is_hidden",
                table: "locations");

            migrationBuilder.AddColumn<short>(
                name: "osm_completeness",
                table: "locations",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "osm_updated_at",
                table: "locations",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_locations_status",
                table: "locations",
                column: "status");

            migrationBuilder.AddCheckConstraint(
                name: "ck_locations_osm_completeness",
                table: "locations",
                sql: "osm_completeness IS NULL OR osm_completeness BETWEEN 0 AND 4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_locations_status",
                table: "locations");

            migrationBuilder.DropCheckConstraint(
                name: "ck_locations_osm_completeness",
                table: "locations");

            migrationBuilder.DropColumn(
                name: "osm_completeness",
                table: "locations");

            migrationBuilder.DropColumn(
                name: "osm_updated_at",
                table: "locations");

            migrationBuilder.AddColumn<bool>(
                name: "is_hidden",
                table: "locations",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE locations SET is_hidden = status <> 'Published';");

            migrationBuilder.DropColumn(
                name: "status",
                table: "locations");
        }
    }
}
