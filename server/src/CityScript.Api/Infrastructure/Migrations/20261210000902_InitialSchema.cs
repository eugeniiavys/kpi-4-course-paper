using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace CityScript.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:citext", ",,")
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,")
                .Annotation("Npgsql:PostgresExtension:postgis", ",,");

            migrationBuilder.CreateTable(
                name: "atmosphere_tags",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name_uk = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    in_questionnaire = table.Column<bool>(type: "boolean", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_atmosphere_tags", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "categories",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name_uk = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    interest = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    default_price_level = table.Column<short>(type: "smallint", nullable: false),
                    default_visit_minutes = table.Column<int>(type: "integer", nullable: false),
                    icon = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_categories", x => x.code);
                    table.CheckConstraint("ck_categories_default_price_level", "default_price_level BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_categories_default_visit_minutes", "default_visit_minutes > 0");
                });

            migrationBuilder.CreateTable(
                name: "districts",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name_uk = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    geom = table.Column<MultiPolygon>(type: "geography (multipolygon, 4326)", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_districts", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "settings",
                columns: table => new
                {
                    key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    value = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_settings", x => x.key);
                });

            migrationBuilder.CreateTable(
                name: "locations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    osm_type = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    osm_id = table.Column<long>(type: "bigint", nullable: true),
                    name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    category_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    district_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    address = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    point = table.Column<Point>(type: "geography (point, 4326)", nullable: false),
                    opening_hours = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    price_level = table.Column<short>(type: "smallint", nullable: false),
                    avg_check_uah = table.Column<int>(type: "integer", nullable: true),
                    visit_minutes = table.Column<int>(type: "integer", nullable: false),
                    google_place_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    serper_lookup_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    serper_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    commons_image = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    photo_paths = table.Column<List<string>>(type: "text[]", nullable: false, defaultValueSql: "'{}'::text[]"),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    is_hidden = table.Column<bool>(type: "boolean", nullable: false),
                    is_venue = table.Column<bool>(type: "boolean", nullable: false),
                    source_url = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    atmosphere_confidence = table.Column<float>(type: "real", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_locations", x => x.id);
                    table.CheckConstraint("ck_locations_atmosphere_confidence", "atmosphere_confidence IS NULL OR atmosphere_confidence BETWEEN 0 AND 1");
                    table.CheckConstraint("ck_locations_avg_check", "avg_check_uah IS NULL OR avg_check_uah >= 0");
                    table.CheckConstraint("ck_locations_kyiv_bounds", "ST_Y(point::geometry) BETWEEN 50.21 AND 50.59 AND ST_X(point::geometry) BETWEEN 30.24 AND 30.83");
                    table.CheckConstraint("ck_locations_osm_identity", "(source = 'Osm' AND osm_type IS NOT NULL AND osm_id IS NOT NULL) OR (source = 'Manual' AND osm_type IS NULL AND osm_id IS NULL)");
                    table.CheckConstraint("ck_locations_price_level", "price_level BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_locations_visit_minutes", "visit_minutes > 0");
                    table.ForeignKey(
                        name: "fk_locations_categories_category_code",
                        column: x => x.category_code,
                        principalTable: "categories",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_locations_districts_district_code",
                        column: x => x.district_code,
                        principalTable: "districts",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "location_tags",
                columns: table => new
                {
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tag_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    confidence = table.Column<float>(type: "real", nullable: false),
                    source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_location_tags", x => new { x.location_id, x.tag_code });
                    table.CheckConstraint("ck_location_tags_confidence", "confidence BETWEEN 0 AND 1");
                    table.ForeignKey(
                        name: "fk_location_tags_atmosphere_tags_tag_code",
                        column: x => x.tag_code,
                        principalTable: "atmosphere_tags",
                        principalColumn: "code",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_location_tags_locations_location_id",
                        column: x => x.location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "venue_aliases",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    location_id = table.Column<Guid>(type: "uuid", nullable: false),
                    alias = table.Column<string>(type: "citext", maxLength: 300, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_venue_aliases", x => x.id);
                    table.ForeignKey(
                        name: "fk_venue_aliases_locations_location_id",
                        column: x => x.location_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "events",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    description = table.Column<string>(type: "text", nullable: true),
                    venue_id = table.Column<Guid>(type: "uuid", nullable: true),
                    starts_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    price_min = table.Column<int>(type: "integer", nullable: true),
                    price_max = table.Column<int>(type: "integer", nullable: true),
                    ticket_url = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    image_url = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    raw_post_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_url = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    duplicate_of_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tags = table.Column<List<string>>(type: "text[]", nullable: false),
                    interest = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    atmosphere_tags = table.Column<List<string>>(type: "text[]", nullable: false),
                    atmosphere_confidence = table.Column<float>(type: "real", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_events", x => x.id);
                    table.CheckConstraint("ck_events_atmosphere_confidence", "atmosphere_confidence IS NULL OR atmosphere_confidence BETWEEN 0 AND 1");
                    table.CheckConstraint("ck_events_price_max", "price_max IS NULL OR (price_max >= 0 AND (price_min IS NULL OR price_max >= price_min))");
                    table.CheckConstraint("ck_events_price_min", "price_min IS NULL OR price_min >= 0");
                    table.CheckConstraint("ck_events_time", "ends_at IS NULL OR ends_at > starts_at");
                    table.ForeignKey(
                        name: "fk_events_events_duplicate_of_id",
                        column: x => x.duplicate_of_id,
                        principalTable: "events",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_events_locations_venue_id",
                        column: x => x.venue_id,
                        principalTable: "locations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "raw_posts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    external_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    posted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    text = table.Column<string>(type: "text", nullable: true),
                    media_urls = table.Column<List<string>>(type: "text[]", nullable: false),
                    url = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    processing_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "text", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_raw_posts", x => x.id);
                    table.CheckConstraint("ck_raw_posts_attempts", "attempts >= 0");
                });

            migrationBuilder.CreateTable(
                name: "source_runs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    started_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    finished_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    items_fetched = table.Column<int>(type: "integer", nullable: false),
                    items_created = table.Column<int>(type: "integer", nullable: false),
                    items_queued = table.Column<int>(type: "integer", nullable: false),
                    error_text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    triggered_by = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_source_runs", x => x.id);
                    table.CheckConstraint("ck_source_runs_counters", "items_fetched >= 0 AND items_created >= 0 AND items_queued >= 0");
                });

            migrationBuilder.CreateTable(
                name: "sources",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    config = table.Column<string>(type: "jsonb", nullable: false),
                    is_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    interval_minutes = table.Column<int>(type: "integer", nullable: false),
                    next_run_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_run_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sources", x => x.id);
                    table.CheckConstraint("ck_sources_interval", "interval_minutes > 0");
                    table.ForeignKey(
                        name: "fk_sources_source_runs_last_run_id",
                        column: x => x.last_run_id,
                        principalTable: "source_runs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.InsertData(
                table: "atmosphere_tags",
                columns: new[] { "code", "created_at", "in_questionnaire", "name_uk", "updated_at" },
                values: new object[,]
                {
                    { "art", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), false, "Мистецтво", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "cozy", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), false, "Затишно", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "educational", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), false, "Пізнавально", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "hidden_gem", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), true, "Приховані перлини", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "historic", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), false, "Історична атмосфера", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "instagrammable", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), true, "Інстаграмно", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "introvert", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), true, "Для інтровертів", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "live_music", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), false, "Жива музика", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "lively", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), false, "Жваво", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "loud", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), false, "Гучно", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "quiet", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), false, "Тихо", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "romantic", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), true, "Романтично", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "with_kids", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), false, "Можна з дітьми", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) }
                });

            migrationBuilder.InsertData(
                table: "categories",
                columns: new[] { "code", "created_at", "default_price_level", "default_visit_minutes", "icon", "interest", "name_uk", "updated_at" },
                values: new object[,]
                {
                    { "architecture", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)0, 20, "building", "Architecture", "Архітектура", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "arts_centre", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)1, 60, "palette", "Culture", "Арт-простір", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "artwork", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)0, 15, "brush", "Architecture", "Мистецький об'єкт", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "attraction", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)0, 30, "star", "Architecture", "Визначне місце", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "bar", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)2, 90, "wine", "Nightlife", "Бар", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "bowling", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)2, 90, "circle-dot", "Nightlife", "Боулінг", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "cafe", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)1, 45, "coffee", "Food", "Кав'ярня", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "cinema", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)1, 150, "clapperboard", "Nightlife", "Кінотеатр", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "entertainment", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)1, 90, "party-popper", "Nightlife", "Розваги", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "escape_game", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)2, 75, "key-round", "Nightlife", "Квест-кімната", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "gallery", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)0, 60, "image", "Culture", "Галерея", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "garden", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)0, 45, "flower-2", "Nature", "Сад або сквер", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "ice_cream", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)1, 15, "ice-cream-cone", "Food", "Морозиво", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "karaoke", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)2, 120, "mic", "Nightlife", "Караоке", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "landmark", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)0, 30, "landmark", "History", "Історична пам'ятка", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "monument", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)0, 15, "flag", "History", "Пам'ятник або меморіал", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "museum", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)1, 90, "building-2", "Culture", "Музей", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "nature", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)0, 45, "leaf", "Nature", "Природне місце", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "nightclub", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)2, 180, "music", "Nightlife", "Нічний клуб", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "park", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)0, 60, "trees", "Nature", "Парк", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "pub", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)2, 90, "beer", "Nightlife", "Паб", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "restaurant", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)2, 90, "utensils", "Food", "Ресторан", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "theatre", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)2, 150, "drama", "Culture", "Театр", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) },
                    { "viewpoint", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), (short)0, 20, "mountain", "Architecture", "Оглядовий майданчик", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) }
                });

            migrationBuilder.InsertData(
                table: "settings",
                columns: new[] { "key", "created_at", "updated_at", "value" },
                values: new object[,]
                {
                    { "moderation.confidence_threshold", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), "0.75" },
                    { "serper.credits_limit", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), "2400" },
                    { "serper.credits_used", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), "0" }
                });

            migrationBuilder.InsertData(
                table: "sources",
                columns: new[] { "id", "config", "created_at", "interval_minutes", "is_enabled", "kind", "last_run_id", "name", "next_run_at", "updated_at" },
                values: new object[] { new Guid("5c3a1f0e-8b1d-4a52-9d0e-0a5f0c1e0001"), "{}", new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc), 86400, true, "Osm", null, "OpenStreetMap (Overpass)", null, new DateTime(2026, 12, 10, 0, 0, 0, 0, DateTimeKind.Utc) });

            migrationBuilder.CreateIndex(
                name: "ix_districts_geom",
                table: "districts",
                column: "geom")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "ix_events_duplicate_of_id",
                table: "events",
                column: "duplicate_of_id");

            migrationBuilder.CreateIndex(
                name: "ix_events_raw_post_id",
                table: "events",
                column: "raw_post_id");

            migrationBuilder.CreateIndex(
                name: "ix_events_source_id",
                table: "events",
                column: "source_id");

            migrationBuilder.CreateIndex(
                name: "ix_events_starts_at",
                table: "events",
                column: "starts_at");

            migrationBuilder.CreateIndex(
                name: "ix_events_venue_id",
                table: "events",
                column: "venue_id");

            migrationBuilder.CreateIndex(
                name: "ix_location_tags_tag_code",
                table: "location_tags",
                column: "tag_code");

            migrationBuilder.CreateIndex(
                name: "ix_locations_category_code",
                table: "locations",
                column: "category_code");

            migrationBuilder.CreateIndex(
                name: "ix_locations_district_code",
                table: "locations",
                column: "district_code");

            migrationBuilder.CreateIndex(
                name: "ix_locations_name",
                table: "locations",
                column: "name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_locations_osm_type_osm_id",
                table: "locations",
                columns: new[] { "osm_type", "osm_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_locations_point",
                table: "locations",
                column: "point")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "ix_raw_posts_processing_status",
                table: "raw_posts",
                column: "processing_status");

            migrationBuilder.CreateIndex(
                name: "ix_raw_posts_source_id_external_id",
                table: "raw_posts",
                columns: new[] { "source_id", "external_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_source_runs_source_id_created_at",
                table: "source_runs",
                columns: new[] { "source_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "ix_sources_last_run_id",
                table: "sources",
                column: "last_run_id");

            migrationBuilder.CreateIndex(
                name: "ix_venue_aliases_location_id_alias",
                table: "venue_aliases",
                columns: new[] { "location_id", "alias" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_events_raw_posts_raw_post_id",
                table: "events",
                column: "raw_post_id",
                principalTable: "raw_posts",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_events_sources_source_id",
                table: "events",
                column: "source_id",
                principalTable: "sources",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_raw_posts_sources_source_id",
                table: "raw_posts",
                column: "source_id",
                principalTable: "sources",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_source_runs_sources_source_id",
                table: "source_runs",
                column: "source_id",
                principalTable: "sources",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            // Ключ ідемпотентності кураторського імпорту (spec §3, §4.4b): EF не описує індекси на виразах.
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX ux_locations_manual_name_address " +
                "ON locations (lower(name), lower(address)) WHERE source = 'Manual';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ux_locations_manual_name_address;");

            migrationBuilder.DropForeignKey(
                name: "fk_source_runs_sources_source_id",
                table: "source_runs");

            migrationBuilder.DropTable(
                name: "events");

            migrationBuilder.DropTable(
                name: "location_tags");

            migrationBuilder.DropTable(
                name: "settings");

            migrationBuilder.DropTable(
                name: "venue_aliases");

            migrationBuilder.DropTable(
                name: "raw_posts");

            migrationBuilder.DropTable(
                name: "atmosphere_tags");

            migrationBuilder.DropTable(
                name: "locations");

            migrationBuilder.DropTable(
                name: "categories");

            migrationBuilder.DropTable(
                name: "districts");

            migrationBuilder.DropTable(
                name: "sources");

            migrationBuilder.DropTable(
                name: "source_runs");
        }
    }
}
