namespace Lovespot.DataAccess.Entities;

/// <summary>Gốc của mọi entity có khóa uuid. Id dùng UUID v7 để index theo thứ tự thời gian.</summary>
public abstract class Entity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Luôn lưu UTC.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Bảng dùng xóa mềm (cột deleted_at). DbContext tự lọc dòng đã xóa.</summary>
public interface ISoftDeletable
{
    DateTime? DeletedAt { get; set; }
}

/// <summary>Bảng hay sửa có cột updated_at, được gán tự động khi lưu.</summary>
public interface IHasUpdatedAt
{
    DateTime? UpdatedAt { get; set; }
}

/// <summary>Ai thực hiện thay đổi dữ liệu, ghi vào audit_logs.actor_type (BR-ADM-03).</summary>
public enum AuditActorType
{
    User,
    System,
    PaymentGateway,
    Import,
    Ai,
}
