using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace appdevPUPSCOUT.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddReportUrgency : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NeedsReview",
                table: "Tickets",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "SuggestedPriority",
                table: "Tickets",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "SuggestedPriorityReason",
                table: "Tickets",
                type: "TEXT",
                nullable: true);

            migrationBuilder.Sql("UPDATE Tickets SET SuggestedPriority = Priority;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NeedsReview",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "SuggestedPriority",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "SuggestedPriorityReason",
                table: "Tickets");
        }
    }
}
