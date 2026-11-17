using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <summary>
    /// ERD bản 14: thêm places.data_provider (nhà cung cấp dữ liệu của quán nhập vào; BR-PLC-22 ghi nguồn OSM). Điền một lần cho
    /// quán đã nhập theo tiền tố đầy đủ của external_id: osm_ → osm, prod_r_ → prod_r, pilot_p_ → pilot_p. Quán user, shop và
    /// quán nhập có tiền tố khác giữ null.
    /// </summary>
    public partial class PlaceDataProvider : Migration
    {
        /// <summary>Câu điền dữ liệu của migration này (test chạy lại đúng câu này). Chạy lại không đổi gì.</summary>
        public const string BackfillSql = """
            UPDATE places SET data_provider = substring(external_id FROM '^(osm|prod_r|pilot_p)_.')
            WHERE source = 'imported' AND data_provider IS NULL AND external_id ~ '^(osm|prod_r|pilot_p)_.';
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "data_provider",
                table: "places",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.Sql(BackfillSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "data_provider",
                table: "places");
        }
    }
}
