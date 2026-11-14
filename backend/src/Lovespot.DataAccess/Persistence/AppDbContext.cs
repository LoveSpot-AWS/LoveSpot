using System.Linq.Expressions;
using Lovespot.DataAccess.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Lovespot.DataAccess.Persistence;

/// <summary>
/// DbContext chỉ dùng bên trong lớp Data Access. Lớp Business làm việc qua repository và IUnitOfWork.
/// </summary>
public sealed class AppDbContext : DbContext, IUnitOfWork
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
        // Luôn mở transaction khi SaveChanges, kể cả khi chỉ có một câu lệnh,
        // để AuditActorInterceptor kịp gán người thay đổi cho trigger nhật ký.
        Database.AutoTransactionBehavior = AutoTransactionBehavior.Always;
    }

    // Tên bảng lấy theo tên DbSet (đổi sang snake_case), nên mỗi bảng phải có một DbSet ở đây.

    // Accounts
    public DbSet<User> Users => Set<User>();
    public DbSet<Gender> Genders => Set<Gender>();
    public DbSet<UserSeekingGender> UserSeekingGenders => Set<UserSeekingGender>();
    public DbSet<UserInterest> UserInterests => Set<UserInterest>();
    public DbSet<Consent> Consents => Set<Consent>();
    public DbSet<BannedIdentifier> BannedIdentifiers => Set<BannedIdentifier>();

    // Places
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Place> Places => Set<Place>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<PlaceTag> PlaceTags => Set<PlaceTag>();
    public DbSet<PlaceImage> PlaceImages => Set<PlaceImage>();
    public DbSet<SavedPlace> SavedPlaces => Set<SavedPlace>();
    public DbSet<Shop> Shops => Set<Shop>();

    // Relationships
    public DbSet<Block> Blocks => Set<Block>();
    public DbSet<Swipe> Swipes => Set<Swipe>();
    public DbSet<Match> Matches => Set<Match>();
    public DbSet<Couple> Couples => Set<Couple>();
    public DbSet<Connection> Connections => Set<Connection>();
    public DbSet<Follow> Follows => Set<Follow>();

    // Messaging
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Message> Messages => Set<Message>();

    // Social
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<PostImage> PostImages => Set<PostImage>();
    public DbSet<ReactionType> ReactionTypes => Set<ReactionType>();
    public DbSet<Reaction> Reactions => Set<Reaction>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<SavedPost> SavedPosts => Set<SavedPost>();
    public DbSet<Mention> Mentions => Set<Mention>();

    // AiPlans
    public DbSet<AiRequest> AiRequests => Set<AiRequest>();
    public DbSet<DatePlan> DatePlans => Set<DatePlan>();
    public DbSet<PlanItem> PlanItems => Set<PlanItem>();
    public DbSet<AiChatConversation> AiChatConversations => Set<AiChatConversation>();
    public DbSet<AiChatMessage> AiChatMessages => Set<AiChatMessage>();

    // Billing
    public DbSet<Package> Packages => Set<Package>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<Payment> Payments => Set<Payment>();

    // Bookings
    public DbSet<Booking> Bookings => Set<Booking>();

    // Moderation
    public DbSet<ViolationType> ViolationTypes => Set<ViolationType>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<UserSanction> UserSanctions => Set<UserSanction>();
    public DbSet<Appeal> Appeals => Set<Appeal>();

    // Notifications
    public DbSet<Notification> Notifications => Set<Notification>();

    // Admin
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            // Xóa mềm: truy vấn mặc định không thấy dòng có deleted_at.
            if (typeof(ISoftDeletable).IsAssignableFrom(entity.ClrType))
            {
                var parameter = Expression.Parameter(entity.ClrType, "e");
                var filter = Expression.Lambda(
                    Expression.Equal(
                        Expression.Property(parameter, nameof(ISoftDeletable.DeletedAt)),
                        Expression.Constant(null, typeof(DateTime?))),
                    parameter);
                modelBuilder.Entity(entity.ClrType).HasQueryFilter(filter);
            }

            // Tên snake_case cho bảng, cột, khóa, index.
            var tableName = entity.GetTableName();
            if (tableName is not null)
            {
                entity.SetTableName(Naming.ToSnakeCase(tableName));
            }

            foreach (var property in entity.GetProperties())
            {
                property.SetColumnName(Naming.ToSnakeCase(property.Name));

                var enumType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
                if (enumType.IsEnum && property.GetValueConverter() is null)
                {
                    var converterType = typeof(EnumSnakeCaseConverter<>).MakeGenericType(enumType);
                    property.SetValueConverter((ValueConverter)Activator.CreateInstance(converterType)!);
                    property.SetMaxLength(32);
                }
            }

            foreach (var key in entity.GetKeys())
            {
                key.SetName(Naming.ToSnakeCase(key.GetName() ?? string.Empty));
            }

            foreach (var foreignKey in entity.GetForeignKeys())
            {
                // Bảng chính chỉ xóa mềm và dữ liệu cần giữ làm bằng chứng (Bàn giao: quyết định "Xóa"),
                // nên không cho xóa cứng lan dây chuyền: xóa dòng cha còn dòng con thì cơ sở dữ liệu báo lỗi.
                foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
                foreignKey.SetConstraintName(Naming.ToSnakeCase(foreignKey.GetConstraintName() ?? string.Empty));
            }

            foreach (var index in entity.GetIndexes())
            {
                index.SetDatabaseName(Naming.ToSnakeCase(index.GetDatabaseName() ?? string.Empty));
            }
        }
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<IHasUpdatedAt>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }

        // system_settings có updated_at không rỗng (không có created_at), nên không dùng IHasUpdatedAt.
        foreach (var entry in ChangeTracker.Entries<SystemSetting>())
        {
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Lưu mọi thay đổi mà các repository đã ghi nhận trong cùng một request, trong một transaction.</summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
