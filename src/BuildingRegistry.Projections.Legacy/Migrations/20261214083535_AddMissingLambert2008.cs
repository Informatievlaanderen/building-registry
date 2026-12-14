using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingRegistry.Projections.Legacy.Migrations
{
    /// <inheritdoc />
    public partial class AddMissingLambert2008 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "MissingLambert2008",
                schema: "BuildingRegistryLegacy",
                table: "BuildingDetailsV2",
                type: "bit",
                nullable: false,
                computedColumnSql: "CAST(CASE WHEN [IsRemoved] = 0 AND [SysGeometry] IS NOT NULL AND [SysGeometryLambert2008] IS NULL THEN 1 ELSE 0 END AS bit)",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_BuildingDetailsV2_MissingLambert2008",
                schema: "BuildingRegistryLegacy",
                table: "BuildingDetailsV2",
                column: "MissingLambert2008");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_BuildingDetailsV2_MissingLambert2008",
                schema: "BuildingRegistryLegacy",
                table: "BuildingDetailsV2");

            migrationBuilder.DropColumn(
                name: "MissingLambert2008",
                schema: "BuildingRegistryLegacy",
                table: "BuildingDetailsV2");
        }
    }
}
