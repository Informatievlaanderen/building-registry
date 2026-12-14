using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingRegistry.Consumer.Read.Parcel.Migrations
{
    /// <inheritdoc />
    public partial class AddMissingLambert2008 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "MissingLambert2008",
                schema: "BuildingRegistryConsumerReadParcel",
                table: "ParcelItemsWithCount",
                type: "bit",
                nullable: false,
                computedColumnSql: "CAST(CASE WHEN [IsRemoved] = 0 AND [GeometryLambert2008] IS NULL THEN 1 ELSE 0 END AS bit)",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_ParcelItemsWithCount_MissingLambert2008",
                schema: "BuildingRegistryConsumerReadParcel",
                table: "ParcelItemsWithCount",
                column: "MissingLambert2008");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ParcelItemsWithCount_MissingLambert2008",
                schema: "BuildingRegistryConsumerReadParcel",
                table: "ParcelItemsWithCount");

            migrationBuilder.DropColumn(
                name: "MissingLambert2008",
                schema: "BuildingRegistryConsumerReadParcel",
                table: "ParcelItemsWithCount");
        }
    }
}
