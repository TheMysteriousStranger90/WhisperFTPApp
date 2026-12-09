using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WhisperFTPApp.Migrations
{
    /// <inheritdoc />
    public partial class AddTrustedCertificates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TrustedCertificates",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Host = table.Column<string>(type: "TEXT", maxLength: 255, nullable: false),
                    Port = table.Column<int>(type: "INTEGER", nullable: false),
                    Thumbprint = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Subject = table.Column<string>(type: "TEXT", maxLength: 1000, nullable: false),
                    NotAfter = table.Column<DateTime>(type: "TEXT", nullable: false),
                    TrustedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrustedCertificates", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TrustedCertificates_Host_Port_Thumbprint",
                table: "TrustedCertificates",
                columns: new[] { "Host", "Port", "Thumbprint" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TrustedCertificates");
        }
    }
}
