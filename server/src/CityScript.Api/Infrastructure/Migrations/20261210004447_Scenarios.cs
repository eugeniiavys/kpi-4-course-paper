using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace CityScript.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Scenarios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "scenario_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    @params = table.Column<string>(name: "params", type: "jsonb", nullable: false),
                    duration_ms = table.Column<int>(type: "integer", nullable: false),
                    routing_fallback = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_scenario_requests", x => x.id);
                    table.CheckConstraint("ck_scenario_requests_duration", "duration_ms >= 0");
                });

            migrationBuilder.CreateTable(
                name: "scenarios",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: true),
                    request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    atmosphere_text = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    @params = table.Column<string>(name: "params", type: "jsonb", nullable: false),
                    start_point = table.Column<Point>(type: "geography(Point,4326)", nullable: false),
                    start_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    total_minutes = table.Column<int>(type: "integer", nullable: false),
                    total_cost_uah = table.Column<int>(type: "integer", nullable: false),
                    is_saved = table.Column<bool>(type: "boolean", nullable: false),
                    public_slug = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    is_in_catalog = table.Column<bool>(type: "boolean", nullable: false),
                    is_hidden_by_admin = table.Column<bool>(type: "boolean", nullable: false),
                    hidden_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    copied_from_id = table.Column<Guid>(type: "uuid", nullable: true),
                    copies_count = table.Column<int>(type: "integer", nullable: false),
                    views_count = table.Column<int>(type: "integer", nullable: false),
                    routing_is_approximate = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_scenarios", x => x.id);
                    table.CheckConstraint("ck_scenarios_counters", "copies_count >= 0 AND views_count >= 0");
                    table.CheckConstraint("ck_scenarios_start_in_kyiv", "ST_Y(start_point::geometry) BETWEEN 50.21 AND 50.59 AND ST_X(start_point::geometry) BETWEEN 30.24 AND 30.83");
                    table.CheckConstraint("ck_scenarios_totals", "total_minutes >= 0 AND total_cost_uah >= 0");
                    table.ForeignKey(
                        name: "fk_scenarios_scenario_requests_request_id",
                        column: x => x.request_id,
                        principalTable: "scenario_requests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_scenarios_scenarios_copied_from_id",
                        column: x => x.copied_from_id,
                        principalTable: "scenarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "scenario_points",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    scenario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    location_id = table.Column<Guid>(type: "uuid", nullable: true),
                    event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    arrive_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    stay_minutes = table.Column<int>(type: "integer", nullable: false),
                    walk_minutes_from_prev = table.Column<int>(type: "integer", nullable: false),
                    walk_meters_from_prev = table.Column<int>(type: "integer", nullable: false),
                    est_cost_uah = table.Column<int>(type: "integer", nullable: false),
                    match_score = table.Column<float>(type: "real", nullable: false),
                    is_fixed_time = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_scenario_points", x => x.id);
                    table.CheckConstraint("ck_scenario_points_target", "(location_id IS NULL) <> (event_id IS NULL)");
                    table.CheckConstraint("ck_scenario_points_values", "position >= 0 AND stay_minutes > 0 AND walk_minutes_from_prev >= 0 AND walk_meters_from_prev >= 0 AND est_cost_uah >= 0");
                    table.ForeignKey(
                        name: "fk_scenario_points_events_event_id",
                        column: x => x.event_id,
                        principalTable: "events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_scenario_points_locations_location_id",
                        column: x => x.location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_scenario_points_scenarios_scenario_id",
                        column: x => x.scenario_id,
                        principalTable: "scenarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "scenario_route",
                columns: table => new
                {
                    scenario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    polyline = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_scenario_route", x => x.scenario_id);
                    table.ForeignKey(
                        name: "fk_scenario_route_scenarios_scenario_id",
                        column: x => x.scenario_id,
                        principalTable: "scenarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_scenario_points_event_id",
                table: "scenario_points",
                column: "event_id");

            migrationBuilder.CreateIndex(
                name: "ix_scenario_points_location_id",
                table: "scenario_points",
                column: "location_id");

            migrationBuilder.CreateIndex(
                name: "ix_scenario_points_scenario_id_position",
                table: "scenario_points",
                columns: new[] { "scenario_id", "position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_scenario_requests_created_at",
                table: "scenario_requests",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_scenarios_copied_from_id",
                table: "scenarios",
                column: "copied_from_id");

            migrationBuilder.CreateIndex(
                name: "ix_scenarios_owner_id_created_at",
                table: "scenarios",
                columns: new[] { "owner_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_scenarios_public_slug",
                table: "scenarios",
                column: "public_slug",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_scenarios_request_id",
                table: "scenarios",
                column: "request_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "scenario_points");

            migrationBuilder.DropTable(
                name: "scenario_route");

            migrationBuilder.DropTable(
                name: "scenarios");

            migrationBuilder.DropTable(
                name: "scenario_requests");
        }
    }
}
