using System.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Lovespot.DataAccess.Persistence;

/// <summary>Quy ước đặt tên snake_case cho bảng, cột và giá trị enum, khớp ERD.</summary>
public static class Naming
{
    public static string ToSnakeCase(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        var sb = new StringBuilder(name.Length + 8);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                var prevIsLowerOrDigit = i > 0 && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1]));
                var nextIsLower = i + 1 < name.Length && char.IsLower(name[i + 1]);
                var prevIsUpper = i > 0 && char.IsUpper(name[i - 1]);
                if (i > 0 && (prevIsLowerOrDigit || (prevIsUpper && nextIsLower)))
                {
                    sb.Append('_');
                }

                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}

/// <summary>Lưu enum dạng chuỗi snake_case, ví dụ PaymentGateway → "payment_gateway", khớp bảng enum của ERD.</summary>
public sealed class EnumSnakeCaseConverter<TEnum>() : ValueConverter<TEnum, string>(
    v => Naming.ToSnakeCase(v.ToString()),
    v => Parse(v))
    where TEnum : struct, Enum
{
    private static TEnum Parse(string value)
    {
        foreach (var candidate in Enum.GetValues<TEnum>())
        {
            if (Naming.ToSnakeCase(candidate.ToString()) == value)
            {
                return candidate;
            }
        }

        throw new InvalidOperationException($"Giá trị '{value}' không hợp lệ cho {typeof(TEnum).Name}.");
    }
}
