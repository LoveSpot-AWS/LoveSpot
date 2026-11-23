using System.Security.Cryptography;
using System.Text;

namespace Lovespot.Business.Places;

/// <summary>
/// Id của địa điểm nạp từ file = UUID v5 (RFC 4122, SHA-1) của external_id, cùng công thức với AI_service
/// (<c>uuid.uuid5(uuid.uuid5(uuid.NAMESPACE_DNS, "lovespot.app"), external_id)</c>). Nhờ vậy:
/// - AI_service nhận ra ứng viên backend gửi sang (so id với cột uuid của venues_master.csv) để dùng điểm và review nội bộ (BR-PLC-21);
/// - cùng một quán có cùng id ở mọi môi trường, nạp lại không nhân đôi (quyết định 17/11/2026, tài liệu Bàn giao).
/// Không đổi namespace: đổi là mọi id lệch với AI_service và với dữ liệu đã nạp.
/// </summary>
public static class PlaceIds
{
    /// <summary>uuid.NAMESPACE_DNS của RFC 4122.</summary>
    public static readonly Guid DnsNamespace = new("6ba7b810-9dad-11d1-80b4-00c04fd430c8");

    /// <summary>uuid5(NAMESPACE_DNS, "lovespot.app") = 0b7ce1e5-…; namespace của id địa điểm.</summary>
    public static readonly Guid Namespace = UuidV5(DnsNamespace, "lovespot.app");

    public static Guid FromExternalId(string externalId) => UuidV5(Namespace, externalId);

    /// <summary>UUID phiên bản 5: SHA-1 của (namespace theo thứ tự byte mạng + tên UTF-8), đặt bit phiên bản và biến thể.</summary>
    public static Guid UuidV5(Guid ns, string name)
    {
        Span<byte> nsBytes = stackalloc byte[16];
        ns.TryWriteBytes(nsBytes, bigEndian: true, out _);
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var input = new byte[16 + nameBytes.Length];
        nsBytes.CopyTo(input);
        nameBytes.CopyTo(input, 16);

        var hash = SHA1.HashData(input);
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash.AsSpan(0, 16), bigEndian: true);
    }
}
