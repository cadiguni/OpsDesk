using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OpsDesk.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAutoAssignmentAndStaffAbsence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "absent_until",
                table: "users",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "last_auto_assigned_at",
                table: "users",
                type: "timestamptz",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "auto_assignment_enabled",
                table: "system_settings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<List<Guid>>(
                name: "assignee_ids",
                table: "categories",
                type: "uuid[]",
                nullable: false,
                // As categorias que já existem nascem sem responsável: a atribuição
                // automática começa desligada e sem escolha de ninguém.
                defaultValueSql: "'{}'::uuid[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "absent_until",
                table: "users");

            migrationBuilder.DropColumn(
                name: "last_auto_assigned_at",
                table: "users");

            migrationBuilder.DropColumn(
                name: "auto_assignment_enabled",
                table: "system_settings");

            migrationBuilder.DropColumn(
                name: "assignee_ids",
                table: "categories");
        }
    }
}
