using System.Globalization;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.AiPlans;

/// <summary>
/// BR-PLC-21: lý do gợi ý hiện cho người dùng chỉ dựa trên thông tin quán. Lý do của AI_service được chuyển nguyên (nhóm AI chịu trách
/// nhiệm nội dung); khi lý do rỗng thì backend dùng câu này: danh mục, khoảng giá, tag món ăn, khoảng cách tới tâm khu vực đã chọn.
/// Không nêu ý rút từ review ngoài, không nêu điểm hay số đánh giá của nguồn ngoài (BR-PLC-19). Giờ mở cửa chưa dùng vì
/// places.open_hours chưa chốt cấu trúc.
/// </summary>
public static class AiReasonFallback
{
    private const int MaxTags = 3;

    /// <summary>Lý do AI trả về nếu có chữ, ngược lại là câu dự phòng.</summary>
    public static string Resolve(string? aiReason, PlaceWithTags place, MapArea? area) =>
        string.IsNullOrWhiteSpace(aiReason) ? For(place, area) : aiReason;

    /// <summary>Ví dụ: "Quán A: nhà hàng; giá 50.000–330.000 đ; món: Món Việt, Lẩu; cách tâm khu vực đã chọn khoảng 1,2 km."</summary>
    public static string For(PlaceWithTags place, MapArea? area)
    {
        var parts = new List<string> { place.CategoryName.ToLowerInvariant() };

        var price = (place.Place.PriceMin, place.Place.PriceMax) switch
        {
            (int min, int max) when min == max => $"giá {Money(min)} đ",
            (int min, int max) => $"giá {Money(min)}–{Money(max)} đ",
            (int min, null) => $"giá từ {Money(min)} đ",
            (null, int max) => $"giá đến {Money(max)} đ",
            _ => null,
        };
        if (price is not null)
        {
            parts.Add(price);
        }

        var tags = place.Tags.Where(t => !string.IsNullOrWhiteSpace(t)).Distinct().Take(MaxTags).ToList();
        if (tags.Count > 0)
        {
            parts.Add($"món: {string.Join(", ", tags)}");
        }

        if (area is not null)
        {
            var km = DistanceKm(
                (double)(area.MinLat + area.MaxLat) / 2, (double)(area.MinLng + area.MaxLng) / 2,
                (double)place.Place.Lat, (double)place.Place.Lng);
            parts.Add($"cách tâm khu vực đã chọn khoảng {km.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',')} km");
        }

        return $"{place.Place.Name}: {string.Join("; ", parts)}.";
    }

    private static string Money(int vnd) => vnd.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '.');

    /// <summary>Khoảng cách theo đường tròn lớn (haversine), km.</summary>
    private static double DistanceKm(double lat1, double lng1, double lat2, double lng2)
    {
        const double earthKm = 6371.0;
        static double Rad(double d) => d * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLng = Rad(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return earthKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }
}
