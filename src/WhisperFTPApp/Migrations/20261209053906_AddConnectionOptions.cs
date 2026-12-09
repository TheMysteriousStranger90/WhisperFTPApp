using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WhisperFTPApp.Migrations
{
    /// <inheritdoc />
    public partial class AddConnectionOptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Connections saved before this migration reconnect the way the app always connected:
            // port 21, SSL on, passive mode, certificate checks on. The defaults only fill existing rows;
            // the model sets every value on insert.
            migrationBuilder.AddColumn<bool>(
                name: "AllowInvalidCertificates",
                table: "FtpConnections",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EnableSsl",
                table: "FtpConnections",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<int>(
                name: "Port",
                table: "FtpConnections",
                type: "INTEGER",
                nullable: false,
                defaultValue: 21);

            migrationBuilder.AddColumn<bool>(
                name: "UsePassive",
                table: "FtpConnections",
                type: "INTEGER",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AllowInvalidCertificates",
                table: "FtpConnections");

            migrationBuilder.DropColumn(
                name: "EnableSsl",
                table: "FtpConnections");

            migrationBuilder.DropColumn(
                name: "Port",
                table: "FtpConnections");

            migrationBuilder.DropColumn(
                name: "UsePassive",
                table: "FtpConnections");
        }
    }
}
