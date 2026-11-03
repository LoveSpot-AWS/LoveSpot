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

    public DbSet<User> Users => Set<User>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Place> Places => Set<Place>();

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

        return base.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>Lưu mọi thay đổi mà các repository đã ghi nhận trong cùng một request, trong một transaction.</summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
