using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Lovespot.DataAccess.Migrations
{
    /// <summary>
    /// Danh mục "Bánh &amp; tráng miệng" cho dữ liệu quán nạp từ AI_service: bakery, ice_cream ánh xạ vào đây (quyết định 17/11/2026,
    /// tài liệu Bàn giao, "Nhập dữ liệu quán cào"; ScrapedPlaceMapping). Không đổi cấu trúc bảng. Đã có (so không phân biệt hoa
    /// thường, như bộ nạp) thì không thêm.
    /// </summary>
    public partial class PlaceCategoryBakery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO categories (name, created_at)
                SELECT 'Bánh & tráng miệng', now()
                WHERE NOT EXISTS (SELECT 1 FROM categories WHERE lower(name) = lower('Bánh & tráng miệng'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Danh mục đã có địa điểm thì khóa ngoại chặn xóa; khi đó giữ lại.
            migrationBuilder.Sql("""
                DELETE FROM categories c
                WHERE c.name = 'Bánh & tráng miệng' AND NOT EXISTS (SELECT 1 FROM places p WHERE p.category_id = c.id);
                """);
        }
    }
}
