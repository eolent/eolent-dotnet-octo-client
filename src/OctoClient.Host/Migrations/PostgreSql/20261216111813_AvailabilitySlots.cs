using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OctoClient.Host.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class AvailabilitySlots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "octo_availabilityslots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ProductOptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    LocalDate = table.Column<DateOnly>(type: "date", nullable: false),
                    LocalDateTimeStart = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    LocalDateTimeEnd = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    AllDay = table.Column<bool>(type: "boolean", nullable: true),
                    Available = table.Column<bool>(type: "boolean", nullable: true),
                    Status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Vacancies = table.Column<int>(type: "integer", nullable: true),
                    Capacity = table.Column<int>(type: "integer", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_octo_availabilityslots", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_octo_availabilityslots_TenantId",
                table: "octo_availabilityslots",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_octo_availabilityslots_TenantId_CreatedAt",
                table: "octo_availabilityslots",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_octo_availabilityslots_TenantId_ProductOptionId_LocalDate",
                table: "octo_availabilityslots",
                columns: new[] { "TenantId", "ProductOptionId", "LocalDate" });

            migrationBuilder.CreateIndex(
                name: "IX_octo_availabilityslots_TenantId_ProductOptionId_SupplierId",
                table: "octo_availabilityslots",
                columns: new[] { "TenantId", "ProductOptionId", "SupplierId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "octo_availabilityslots");
        }
    }
}
