using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SEP490_SPORTNEXUS_BE.Repositories.Migrations
{
    /// <inheritdoc />
    public partial class TournamentRulesFileUrls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1 giải nhận nhiều file điều lệ: chuyển link cũ (1 file) sang mảng rồi bỏ cột cũ
            migrationBuilder.AddColumn<List<string>>(
                name: "RulesFileUrls",
                table: "Tournaments",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.Sql(@"UPDATE ""Tournaments"" SET ""RulesFileUrls"" = ARRAY[""RulesFileUrl""] WHERE ""RulesFileUrl"" IS NOT NULL AND ""RulesFileUrl"" <> '';");

            migrationBuilder.DropColumn(
                name: "RulesFileUrl",
                table: "Tournaments");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RulesFileUrl",
                table: "Tournaments",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.Sql(@"UPDATE ""Tournaments"" SET ""RulesFileUrl"" = LEFT(""RulesFileUrls""[1], 1000) WHERE cardinality(""RulesFileUrls"") > 0;");

            migrationBuilder.DropColumn(
                name: "RulesFileUrls",
                table: "Tournaments");
        }
    }
}
