using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CityScript.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EventIngestion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_source_runs_counters",
                table: "source_runs");

            migrationBuilder.AddColumn<int>(
                name: "items_ignored",
                table: "source_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "items_skipped",
                table: "source_runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AlterColumn<string>(
                name: "last_error",
                table: "raw_posts",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "text",
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "skip_reason",
                table: "raw_posts",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "address",
                table: "events",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "venue_name",
                table: "events",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "moderation_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    raw_post_id = table.Column<Guid>(type: "uuid", nullable: true),
                    extracted = table.Column<string>(type: "jsonb", nullable: false),
                    reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    suggested_venue_id = table.Column<Guid>(type: "uuid", nullable: true),
                    suggested_duplicate_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    resolved_by_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resolved_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_moderation_items", x => x.id);
                    table.CheckConstraint("ck_moderation_items_resolved", "(status = 'Pending') = (resolved_at IS NULL)");
                    table.ForeignKey(
                        name: "fk_moderation_items_events_event_id",
                        column: x => x.event_id,
                        principalTable: "events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_moderation_items_events_suggested_duplicate_id",
                        column: x => x.suggested_duplicate_id,
                        principalTable: "events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_moderation_items_locations_suggested_venue_id",
                        column: x => x.suggested_venue_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_moderation_items_raw_posts_raw_post_id",
                        column: x => x.raw_post_id,
                        principalTable: "raw_posts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_moderation_items_sources_source_id",
                        column: x => x.source_id,
                        principalTable: "sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_moderation_items_users_resolved_by_id",
                        column: x => x.resolved_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.InsertData(
                table: "sources",
                columns: new[] { "id", "config", "created_at", "interval_minutes", "is_enabled", "kind", "last_run_id", "name", "next_run_at", "updated_at" },
                values: new object[,]
                {
                    { new Guid("5c3a1f0e-8b1d-4a52-9d0e-0a5f0c1e0002"), "{\"channel\": \"afficherkyiv\", \"maxPages\": 3, \"lookbackDays\": 10}", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), 360, true, "Telegram", null, "Telegram: Аффішер Києва (@afficherkyiv)", null, new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { new Guid("5c3a1f0e-8b1d-4a52-9d0e-0a5f0c1e0003"), "{\"catalogUrl\": \"https://concert.ua/uk/catalog/kyiv/all-categories\", \"maxPages\": 4}", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), 1440, true, "TicketSite", null, "Concert.ua — афіша Києва", null, new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) }
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_source_runs_counters",
                table: "source_runs",
                sql: "items_fetched >= 0 AND items_created >= 0 AND items_queued >= 0 AND items_skipped >= 0 AND items_ignored >= 0");

            migrationBuilder.CreateIndex(
                name: "ix_moderation_items_event_id",
                table: "moderation_items",
                column: "event_id");

            migrationBuilder.CreateIndex(
                name: "ix_moderation_items_raw_post_id",
                table: "moderation_items",
                column: "raw_post_id");

            migrationBuilder.CreateIndex(
                name: "ix_moderation_items_resolved_by_id",
                table: "moderation_items",
                column: "resolved_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_moderation_items_source_id",
                table: "moderation_items",
                column: "source_id");

            migrationBuilder.CreateIndex(
                name: "ix_moderation_items_status_created_at",
                table: "moderation_items",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_moderation_items_suggested_duplicate_id",
                table: "moderation_items",
                column: "suggested_duplicate_id");

            migrationBuilder.CreateIndex(
                name: "ix_moderation_items_suggested_venue_id",
                table: "moderation_items",
                column: "suggested_venue_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "moderation_items");

            migrationBuilder.DropCheckConstraint(
                name: "ck_source_runs_counters",
                table: "source_runs");

            migrationBuilder.DeleteData(
                table: "sources",
                keyColumn: "id",
                keyValue: new Guid("5c3a1f0e-8b1d-4a52-9d0e-0a5f0c1e0002"));

            migrationBuilder.DeleteData(
                table: "sources",
                keyColumn: "id",
                keyValue: new Guid("5c3a1f0e-8b1d-4a52-9d0e-0a5f0c1e0003"));

            migrationBuilder.DropColumn(
                name: "items_ignored",
                table: "source_runs");

            migrationBuilder.DropColumn(
                name: "items_skipped",
                table: "source_runs");

            migrationBuilder.DropColumn(
                name: "skip_reason",
                table: "raw_posts");

            migrationBuilder.DropColumn(
                name: "address",
                table: "events");

            migrationBuilder.DropColumn(
                name: "venue_name",
                table: "events");

            migrationBuilder.AlterColumn<string>(
                name: "last_error",
                table: "raw_posts",
                type: "text",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(2000)",
                oldMaxLength: 2000,
                oldNullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_source_runs_counters",
                table: "source_runs",
                sql: "items_fetched >= 0 AND items_created >= 0 AND items_queued >= 0");
        }
    }
}
