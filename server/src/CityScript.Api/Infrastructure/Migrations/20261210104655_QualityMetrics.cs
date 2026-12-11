using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CityScript.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class QualityMetrics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "metric_snapshots",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    metric_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    value = table.Column<double>(type: "double precision", nullable: true),
                    target = table.Column<double>(type: "double precision", nullable: false),
                    sample_size = table.Column<int>(type: "integer", nullable: false),
                    computed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_metric_snapshots", x => x.id);
                    table.CheckConstraint("ck_metric_snapshots_sample", "sample_size >= 0");
                });

            migrationBuilder.CreateTable(
                name: "scenario_judgements",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    scenario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    model = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    score = table.Column<short>(type: "smallint", nullable: false),
                    reasons = table.Column<string>(type: "jsonb", nullable: false),
                    summary = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    batch_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_scenario_judgements", x => x.id);
                    table.CheckConstraint("ck_scenario_judgements_score", "score BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "fk_scenario_judgements_scenarios_scenario_id",
                        column: x => x.scenario_id,
                        principalTable: "scenarios",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_metric_snapshots_computed_at",
                table: "metric_snapshots",
                column: "computed_at");

            migrationBuilder.CreateIndex(
                name: "ix_metric_snapshots_metric_code_computed_at",
                table: "metric_snapshots",
                columns: new[] { "metric_code", "computed_at" });

            migrationBuilder.CreateIndex(
                name: "ix_scenario_judgements_created_at",
                table: "scenario_judgements",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_scenario_judgements_scenario_id_created_at",
                table: "scenario_judgements",
                columns: new[] { "scenario_id", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "metric_snapshots");

            migrationBuilder.DropTable(
                name: "scenario_judgements");
        }
    }
}
