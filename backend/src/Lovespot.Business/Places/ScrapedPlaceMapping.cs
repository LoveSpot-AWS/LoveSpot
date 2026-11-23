namespace Lovespot.Business.Places;

/// <summary>
/// Ánh xạ file seed của AI_service (places_seed_valid_3030.csv: danh mục là slug tiếng Anh, tag lẫn slug tiếng Anh và tag suy từ
/// review) sang danh mục, tag của Lovespot. Quyết định 17/11/2026 (tài liệu Bàn giao, "Nhập dữ liệu quán cào"):
/// - restaurant, fast_food, food_court → Nhà hàng; cafe → Cà phê; bakery, ice_cream → Bánh &amp; tráng miệng.
/// - Chỉ nhập tag món ăn tiếng Việt (danh sách cho phép bên dưới). Không nhập slug tiếng Anh, không nhập tag hẹn hò suy từ
///   review ngoài như "lãng mạn", "view đẹp", "riêng tư", "yên tĩnh", "hẹn hò": đó là tín hiệu nội bộ cho AI (BR-PLC-21), hiện
///   ra cho người dùng là hiện phân tích cảm xúc từ nguồn ngoài (BR-PLC-19).
/// Dùng khi chạy CLI với <c>--map scraped</c>; file theo đúng docs/places-import-format.md thì không cần.
/// </summary>
public static class ScrapedPlaceMapping
{
    public const string Name = "scraped";

    public const string BakeryCategory = "Bánh & tráng miệng";

    public static readonly IReadOnlyDictionary<string, string> Categories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["restaurant"] = "Nhà hàng",
        ["fast_food"] = "Nhà hàng",
        ["food_court"] = "Nhà hàng",
        ["cafe"] = "Cà phê",
        ["bakery"] = BakeryCategory,
        ["ice_cream"] = BakeryCategory,
    };

    /// <summary>Tag nguồn được nhập (so không phân biệt hoa thường, "_" coi như dấu cách) → tên tag ở Lovespot.</summary>
    public static readonly IReadOnlyDictionary<string, string> Tags = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["món việt"] = "Món Việt",
        ["món hàn"] = "Món Hàn",
        ["mỹ"] = "Món Mỹ",
        ["món bắc"] = "Món Bắc",
        ["món nhật"] = "Món Nhật",
        ["món trung hoa"] = "Món Trung Hoa",
        ["món huế"] = "Món Huế",
        ["các món ăn huế"] = "Món Huế",
        ["quốc tế"] = "Món quốc tế",
        ["đài loan"] = "Món Đài Loan",
        ["món thái"] = "Món Thái",
        ["món miền trung"] = "Món miền Trung",
        ["hà nội"] = "Món Hà Nội",
        ["món miền nam"] = "Món miền Nam",
        ["món á"] = "Món Á",
        ["miền đông"] = "Món miền Đông",
        ["món ấn độ"] = "Món Ấn Độ",
        ["pháp"] = "Món Pháp",
        ["ý"] = "Món Ý",
        ["đà lạt"] = "Món Đà Lạt",
        ["miền tây"] = "Món miền Tây",
        ["món âu"] = "Món Âu",
        ["bình định"] = "Món Bình Định",
        ["món quảng"] = "Món Quảng",
        ["tây nguyên"] = "Món Tây Nguyên",
        ["phở"] = "Phở",
        ["cơm"] = "Cơm",
        ["cơm tấm"] = "Cơm tấm",
        ["bún thịt nướng"] = "Bún thịt nướng",
        ["bún đậu mắm tôm"] = "Bún đậu mắm tôm",
        ["miến gà"] = "Miến",
        ["miến bò"] = "Miến",
        ["lẩu thái"] = "Lẩu Thái",
        ["bò tơ củ chi"] = "Bò tơ",
        ["nướng"] = "Món nướng",
        ["làng nướng"] = "Món nướng",
        ["bánh mì"] = "Bánh mì",
        ["bánh kem"] = "Bánh kem",
        ["bánh pizza"] = "Pizza",
        ["sữa chua"] = "Sữa chua",
        ["trà sữa"] = "Trà sữa",
        ["trà sữa chân châu"] = "Trà sữa",
        ["trà sữa & xiên que"] = "Trà sữa",
        ["hồng trà"] = "Hồng trà",
        ["trà trái cây"] = "Trà trái cây",
        ["trà nhiệt đới"] = "Trà trái cây",
    };

    /// <summary>Kết quả ánh xạ một dòng: dòng mới, hoặc lỗi khi danh mục nguồn chưa có ánh xạ; kèm các tag nguồn bị bỏ.</summary>
    public sealed record Result(PlaceImportRow? Row, string? Error, IReadOnlyList<string> DroppedTags);

    public static Result Apply(PlaceImportRow row)
    {
        var dropped = new List<string>();
        var tags = new List<string>();
        foreach (var raw in row.Tags)
        {
            if (Tags.TryGetValue(Normalize(raw), out var mapped))
            {
                if (!tags.Contains(mapped, StringComparer.OrdinalIgnoreCase)) tags.Add(mapped);
            }
            else
            {
                dropped.Add(raw);
            }
        }

        if (!Categories.TryGetValue(row.Category.Trim(), out var category))
        {
            return new Result(null, $"Danh mục nguồn \"{row.Category}\" chưa có trong bảng ánh xạ.", dropped);
        }

        return new Result(row with { Category = category, Tags = tags }, null, dropped);
    }

    private static string Normalize(string tag) => string.Join(' ', tag.Replace('_', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
