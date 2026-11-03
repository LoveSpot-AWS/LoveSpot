namespace Lovespot.DataAccess.Entities;

public enum PlaceSource
{
    Imported,
    User,
    Shop,
}

public enum PlaceStatus
{
    Pending,
    Active,
    Hidden,
}

/// <summary>Bảng categories. Khóa int, nên không kế thừa Entity.</summary>
public class Category
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Bảng places (ERD bản 12).</summary>
public class Place : Entity, ISoftDeletable, IHasUpdatedAt
{
    /// <summary>Mã gốc của nguồn dữ liệu đã thu thập, để nạp lại không bị trùng (BR-PLC-01).</summary>
    public string? ExternalId { get; set; }

    public required string Name { get; set; }
    public required string Address { get; set; }
    public decimal Lat { get; set; }
    public decimal Lng { get; set; }
    public int CategoryId { get; set; }
    public Category? Category { get; set; }
    public int? PriceMin { get; set; }
    public int? PriceMax { get; set; }

    /// <summary>Giờ mở cửa dạng JSON (jsonb). Cấu trúc chưa chốt cùng danh sách trường dữ liệu quán.</summary>
    public string? OpenHours { get; set; }

    public string? Phone { get; set; }
    public PlaceSource Source { get; set; } = PlaceSource.Imported;

    /// <summary>Địa điểm do người dùng hoặc Shop đề xuất ở trạng thái Pending tới khi Staff duyệt (BR-PLC-02, BR-PLC-08).</summary>
    public PlaceStatus Status { get; set; } = PlaceStatus.Pending;

    public Guid? CreatedBy { get; set; }
    public DateTime? SourceUpdatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
}
