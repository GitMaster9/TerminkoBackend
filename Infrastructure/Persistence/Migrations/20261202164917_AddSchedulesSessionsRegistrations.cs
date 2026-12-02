using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TerminkoBackend.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261202164917_AddSchedulesSessionsRegistrations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "schedules",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                group_id = table.Column<Guid>(type: "uuid", nullable: false),
                day_of_week = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                duration = table.Column<TimeSpan>(type: "interval", nullable: false),
                location = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                capacity = table.Column<int>(type: "integer", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_schedules", x => x.id);
                table.ForeignKey(
                    name: "fk_schedules_groups_group_id",
                    column: x => x.group_id,
                    principalTable: "groups",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "sessions",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                group_id = table.Column<Guid>(type: "uuid", nullable: false),
                schedule_id = table.Column<Guid>(type: "uuid", nullable: true),
                starts_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                duration = table.Column<TimeSpan>(type: "interval", nullable: false),
                location = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                capacity = table.Column<int>(type: "integer", nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                created_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_sessions", x => x.id);
                table.ForeignKey(
                    name: "fk_sessions_groups_group_id",
                    column: x => x.group_id,
                    principalTable: "groups",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_sessions_schedules_schedule_id",
                    column: x => x.schedule_id,
                    principalTable: "schedules",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "registrations",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                session_id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                registered_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                cancelled_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_registrations", x => x.id);
                table.ForeignKey(
                    name: "fk_registrations_sessions_session_id",
                    column: x => x.session_id,
                    principalTable: "sessions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_registrations_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_registrations_session_id_user_id",
            table: "registrations",
            columns: new[] { "session_id", "user_id" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_registrations_user_id",
            table: "registrations",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_schedules_group_id",
            table: "schedules",
            column: "group_id");

        migrationBuilder.CreateIndex(
            name: "ix_sessions_group_id_starts_at_utc",
            table: "sessions",
            columns: new[] { "group_id", "starts_at_utc" });

        migrationBuilder.CreateIndex(
            name: "ix_sessions_schedule_id_starts_at_utc",
            table: "sessions",
            columns: new[] { "schedule_id", "starts_at_utc" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "registrations");

        migrationBuilder.DropTable(
            name: "sessions");

        migrationBuilder.DropTable(
            name: "schedules");
    }
}
