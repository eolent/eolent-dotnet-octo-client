using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OctoClient.Host.Migrations.PostgreSql
{
    /// <inheritdoc />
    public partial class Bookings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "octo_bookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ResellerReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Uuid = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    SupplierStatus = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    SupplierReference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    AvailabilitySlotId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductOptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    AvailabilityId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SupplierProductId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SupplierOptionId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    UtcExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    FullName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    EmailAddress = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ReadBackAttempts = table.Column<int>(type: "integer", nullable: true),
                    NextReadBackAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_octo_bookings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "octo_bookingunititems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    SupplierUnitId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    BookingId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProductUnitId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_octo_bookingunititems", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_octo_bookings_TenantId",
                table: "octo_bookings",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_octo_bookings_TenantId_AvailabilitySlotId",
                table: "octo_bookings",
                columns: new[] { "TenantId", "AvailabilitySlotId" });

            migrationBuilder.CreateIndex(
                name: "IX_octo_bookings_TenantId_CreatedAt",
                table: "octo_bookings",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_octo_bookings_TenantId_ResellerReference",
                table: "octo_bookings",
                columns: new[] { "TenantId", "ResellerReference" });

            migrationBuilder.CreateIndex(
                name: "IX_octo_bookings_TenantId_Status_NextReadBackAt",
                table: "octo_bookings",
                columns: new[] { "TenantId", "Status", "NextReadBackAt" });

            migrationBuilder.CreateIndex(
                name: "IX_octo_bookings_TenantId_Uuid",
                table: "octo_bookings",
                columns: new[] { "TenantId", "Uuid" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_octo_bookingunititems_TenantId",
                table: "octo_bookingunititems",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_octo_bookingunititems_TenantId_BookingId",
                table: "octo_bookingunititems",
                columns: new[] { "TenantId", "BookingId" });

            migrationBuilder.CreateIndex(
                name: "IX_octo_bookingunititems_TenantId_CreatedAt",
                table: "octo_bookingunititems",
                columns: new[] { "TenantId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_octo_bookingunititems_TenantId_ProductUnitId",
                table: "octo_bookingunititems",
                columns: new[] { "TenantId", "ProductUnitId" });

            migrationBuilder.CreateIndex(
                name: "IX_octo_bookingunititems_TenantId_SupplierUnitId",
                table: "octo_bookingunititems",
                columns: new[] { "TenantId", "SupplierUnitId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "octo_bookings");

            migrationBuilder.DropTable(
                name: "octo_bookingunititems");
        }
    }
}
