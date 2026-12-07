using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEBT.Portal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddSourceChildIdHashForEnrollmentCheckLinking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SourceChildIdHash",
                table: "UserCases",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SourceChildIdHash",
                table: "DeidentifiedChildResults",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserCases_SourceChildIdHash",
                table: "UserCases",
                column: "SourceChildIdHash");

            migrationBuilder.CreateIndex(
                name: "IX_DeidentifiedChildResults_SourceChildIdHash",
                table: "DeidentifiedChildResults",
                column: "SourceChildIdHash");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_UserCases_SourceChildIdHash",
                table: "UserCases");

            migrationBuilder.DropIndex(
                name: "IX_DeidentifiedChildResults_SourceChildIdHash",
                table: "DeidentifiedChildResults");

            migrationBuilder.DropColumn(
                name: "SourceChildIdHash",
                table: "UserCases");

            migrationBuilder.DropColumn(
                name: "SourceChildIdHash",
                table: "DeidentifiedChildResults");
        }
    }
}
