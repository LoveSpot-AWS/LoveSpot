using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Lovespot.UnitTests;

/// <summary>
/// Model EF khớp ERD bản 12 và không lệch so với migration. Không cần cơ sở dữ liệu:
/// chuỗi kết nối chỉ để dựng model, không mở kết nối.
/// </summary>
public class SchemaTests
{
    /// <summary>Bảng trong ERD bản 12, trừ audit_logs (tạo bằng db/sql/001_audit_logs.sql, không qua EF).</summary>
    private static readonly string[] ExpectedTables =
    [
        // Accounts
        "users", "genders", "user_seeking_genders", "user_interests", "consents", "banned_identifiers",
        // Places
        "categories", "places", "tags", "place_tags", "place_images", "saved_places", "shops",
        // Relationships
        "blocks", "swipes", "matches", "couples", "connections", "follows",
        // Messaging
        "conversations", "messages",
        // Social
        "posts", "post_images", "reaction_types", "reactions", "comments", "saved_posts", "mentions",
        // AiPlans
        "ai_requests", "date_plans", "plan_items",
        // Trợ lý chat AI (BR-AI-23): thêm ngoài ERD bản 12, ngày 13/11/2026
        "ai_chat_conversations", "ai_chat_messages",
        // Billing
        "packages", "subscriptions", "payments",
        // Bookings
        "bookings",
        // Moderation
        "violation_types", "reports", "user_sanctions", "appeals",
        // Notifications
        "notifications",
        // Admin
        "system_settings",
    ];

    private static AppDbContext NewContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Database=schema_test")
            .Options);

    [Fact]
    public void Tables_match_ERD_v12()
    {
        using var db = NewContext();
        var tables = db.GetService<IDesignTimeModel>().Model.GetEntityTypes()
            .Select(e => e.GetTableName()!)
            .Order()
            .ToList();

        Assert.Equal(ExpectedTables.Order().ToList(), tables);
    }

    [Fact]
    public void Model_has_no_changes_missing_from_migrations()
    {
        using var db = NewContext();
        Assert.False(
            db.Database.HasPendingModelChanges(),
            "Model đã đổi mà chưa có migration: chạy dotnet ef migrations add <Tên>.");
    }
}
