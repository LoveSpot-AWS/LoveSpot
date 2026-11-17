namespace Lovespot.DataAccess.Entities;

// Module Places (UC-PLC): places, categories, tags, place_tags, place_images, saved_places, shops (ERD bản 12).

public enum PlaceSource
{
    Imported,
    User,
    Shop,
}

/// <summary>BR-PLC-02, BR-PLC-10: đề xuất chờ duyệt (pending), được duyệt (active), bị Staff từ chối (rejected), bị ẩn (hidden).</summary>
public enum PlaceStatus
{
    Pending,
    Active,
    Hidden,
    Rejected,
}

/// <summary>
/// Giá trị places.data_provider (ERD bản 14) và tiền tố external_id tương ứng của bộ dữ liệu đã nhập. Khớp cả tiền tố kèm dấu "_"
/// (osm_, prod_r_, pilot_p_), không tách theo dấu "_" đầu tiên.
/// </summary>
public static class PlaceDataProviders
{
    public const string Osm = "osm";
    public const string ProdR = "prod_r";
    public const string PilotP = "pilot_p";
    public const int MaxLength = 50;

    /// <summary>Tiền tố external_id → data_provider.</summary>
    public static readonly IReadOnlyList<(string Prefix, string Provider)> Prefixes =
        [("osm_", Osm), ("prod_r_", ProdR), ("pilot_p_", PilotP)];

    /// <summary>Nguồn suy từ tiền tố external_id; tiền tố lạ trả null (không đoán).</summary>
    public static string? FromExternalId(string externalId)
    {
        foreach (var (prefix, provider) in Prefixes)
        {
            if (externalId.StartsWith(prefix, StringComparison.Ordinal) && externalId.Length > prefix.Length) return provider;
        }

        return null;
    }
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

    /// <summary>
    /// Nhà cung cấp dữ liệu của quán nhập vào (osm, prod_r, pilot_p…; ERD bản 14). Khác <see cref="Source"/> (đường vào hệ thống).
    /// Trống với quán do người dùng hoặc Shop tạo. Dùng để ghi nguồn OSM (BR-PLC-22). Xem <see cref="PlaceDataProviders"/>.
    /// </summary>
    public string? DataProvider { get; set; }

    /// <summary>Địa điểm do người dùng hoặc Shop đề xuất ở trạng thái Pending tới khi Staff duyệt (BR-PLC-02, BR-PLC-08).</summary>
    public PlaceStatus Status { get; set; } = PlaceStatus.Pending;

    /// <summary>
    /// Lý do địa điểm không hiển thị: Staff từ chối địa điểm đề xuất (BR-PLC-10, Status = Rejected) hoặc ẩn địa điểm
    /// (BR-PLC-16, Status = Hidden). Hiện lại thì xóa.
    /// </summary>
    public string? RejectReason { get; set; }

    public Guid? CreatedBy { get; set; }
    public DateTime? SourceUpdatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
}

public enum TagType
{
    Interest,
    Place,
}

/// <summary>Bảng tags: dùng chung cho sở thích người dùng (user_interests) và nhãn địa điểm (place_tags).</summary>
public class Tag
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public TagType Type { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Bảng place_tags, khóa ghép (place_id, tag_id).</summary>
public class PlaceTag
{
    public Guid PlaceId { get; set; }
    public int TagId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Bảng place_images.</summary>
public class PlaceImage : Entity
{
    public Guid PlaceId { get; set; }
    public required string Url { get; set; }
    public int SortOrder { get; set; }
}

/// <summary>Bảng saved_places (UC-PLC-03), khóa ghép (user_id, place_id).</summary>
public class SavedPlace
{
    public Guid UserId { get; set; }
    public Guid PlaceId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>BR-PLC-03: Admin duyệt hoặc từ chối Shop. BR-ACC-18: closed khi tài khoản Shop tự xóa (quán ngừng hoạt động).</summary>
public enum ShopStatus
{
    Pending,
    Approved,
    Rejected,
    Closed,
}

/// <summary>BR-BKG-02: cọc cố định mỗi đơn hoặc theo số người.</summary>
public enum DepositType
{
    PerBooking,
    PerPerson,
}

/// <summary>Bảng shops: một tài khoản Shop nhận quản lý một địa điểm có sẵn (BR-ACC-05, BR-PLC-03, BR-PLC-04).</summary>
public class Shop : Entity, IHasUpdatedAt
{
    public Guid OwnerUserId { get; set; }
    public Guid PlaceId { get; set; }
    public required string BusinessName { get; set; }
    public required string LicenseNo { get; set; }
    public ShopStatus Status { get; set; } = ShopStatus.Pending;

    /// <summary>Lý do Admin từ chối đơn đăng ký Shop (BR-PLC-12); bắt buộc khi Status = Rejected, xóa khi nộp lại.</summary>
    public string? RejectReason { get; set; }


    /// <summary>Cấu hình cọc của Shop (BR-BKG-02). Mức cọc của từng đơn được chốt ở bookings (BR-BKG-03).</summary>
    public bool DepositRequired { get; set; }
    public DepositType? DepositType { get; set; }
    public int? DepositAmount { get; set; }

    public Guid? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
}
