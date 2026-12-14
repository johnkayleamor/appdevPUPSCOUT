using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace appdevPUPSCOUT.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAssignmentAvailability : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NeedsAssignment",
                table: "Tickets",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "Availability",
                table: "AspNetUsers",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastAssignedAt",
                table: "AspNetUsers",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxOpenTickets",
                table: "AspNetUsers",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE \"Tickets\" SET \"NeedsAssignment\" = 1 WHERE \"Status\" = 0 AND \"AssigneeId\" IS NULL;");

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_NeedsAssignment",
                table: "Tickets",
                column: "NeedsAssignment");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tickets_NeedsAssignment",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "NeedsAssignment",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "Availability",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "LastAssignedAt",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "MaxOpenTickets",
                table: "AspNetUsers");
        }
    }
}
