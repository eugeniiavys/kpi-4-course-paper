using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CityScript.Api.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Users : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "published_at",
                table: "scenarios",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "users",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    email = table.Column<string>(type: "citext", maxLength: 254, nullable: false),
                    password_hash = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    display_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    role = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    security_stamp = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_users", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_scenarios_is_in_catalog_published_at",
                table: "scenarios",
                columns: new[] { "is_in_catalog", "published_at" });

            migrationBuilder.AddCheckConstraint(
                name: "ck_scenarios_catalog_published",
                table: "scenarios",
                sql: "NOT is_in_catalog OR public_slug IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_scenario_requests_user_id",
                table: "scenario_requests",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ix_users_email",
                table: "users",
                column: "email",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_scenario_requests_users_user_id",
                table: "scenario_requests",
                column: "user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_scenarios_users_owner_id",
                table: "scenarios",
                column: "owner_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_scenario_requests_users_user_id",
                table: "scenario_requests");

            migrationBuilder.DropForeignKey(
                name: "fk_scenarios_users_owner_id",
                table: "scenarios");

            migrationBuilder.DropTable(
                name: "users");

            migrationBuilder.DropIndex(
                name: "ix_scenarios_is_in_catalog_published_at",
                table: "scenarios");

            migrationBuilder.DropCheckConstraint(
                name: "ck_scenarios_catalog_published",
                table: "scenarios");

            migrationBuilder.DropIndex(
                name: "ix_scenario_requests_user_id",
                table: "scenario_requests");

            migrationBuilder.DropColumn(
                name: "published_at",
                table: "scenarios");
        }
    }
}
