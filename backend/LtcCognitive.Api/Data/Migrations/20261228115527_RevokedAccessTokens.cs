using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LtcCognitive.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class RevokedAccessTokens : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "revoked_access_token",
                schema: "ltc",
                columns: table => new
                {
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expires_at_utc = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_revoked_access_token", x => x.token_hash);
                });

            migrationBuilder.CreateIndex(
                name: "ix_revoked_access_token_expiration",
                schema: "ltc",
                table: "revoked_access_token",
                column: "expires_at_utc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "revoked_access_token",
                schema: "ltc");
        }
    }
}
