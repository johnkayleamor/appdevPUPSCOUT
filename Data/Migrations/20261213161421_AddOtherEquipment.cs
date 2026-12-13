using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace appdevPUPSCOUT.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOtherEquipment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "EquipmentId",
                table: "Tickets",
                type: "INTEGER",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "INTEGER");

            migrationBuilder.AddColumn<string>(
                name: "OtherEquipmentName",
                table: "Tickets",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OtherEquipmentNameNormalized",
                table: "Tickets",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tickets_RoomId_OtherEquipmentNameNormalized",
                table: "Tickets",
                columns: new[] { "RoomId", "OtherEquipmentNameNormalized" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Tickets_EquipmentOrOther",
                table: "Tickets",
                sql: "((EquipmentId IS NOT NULL AND OtherEquipmentName IS NULL AND OtherEquipmentNameNormalized IS NULL) OR (EquipmentId IS NULL AND OtherEquipmentName IS NOT NULL AND OtherEquipmentNameNormalized IS NOT NULL))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tickets_RoomId_OtherEquipmentNameNormalized",
                table: "Tickets");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Tickets_EquipmentOrOther",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "OtherEquipmentName",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "OtherEquipmentNameNormalized",
                table: "Tickets");

            migrationBuilder.AlterColumn<int>(
                name: "EquipmentId",
                table: "Tickets",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "INTEGER",
                oldNullable: true);
        }
    }
}
