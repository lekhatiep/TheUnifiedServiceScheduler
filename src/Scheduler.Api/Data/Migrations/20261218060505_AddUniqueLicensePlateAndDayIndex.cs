using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Scheduler.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueLicensePlateAndDayIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_appointments_dealership_id",
                table: "appointments");

            migrationBuilder.CreateIndex(
                name: "ix_vehicles_license_plate",
                table: "vehicles",
                column: "license_plate",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_appointments_dealership_id_start_time",
                table: "appointments",
                columns: new[] { "dealership_id", "start_time" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_vehicles_license_plate",
                table: "vehicles");

            migrationBuilder.DropIndex(
                name: "ix_appointments_dealership_id_start_time",
                table: "appointments");

            migrationBuilder.CreateIndex(
                name: "ix_appointments_dealership_id",
                table: "appointments",
                column: "dealership_id");
        }
    }
}
