namespace Lovespot.Business.Accounts;

/// <summary>
/// BR-ACC-14: người dùng phải đủ 18 tuổi, tính theo ngày sinh tự khai.
/// BR-ACC-15: chỉ áp dụng cho Member; tài khoản Shop, Staff, Admin không có ngày sinh.
/// </summary>
public static class AgePolicy
{
    public const int MinimumAge = 18;

    public static bool IsOldEnough(DateOnly birthDate, DateOnly today)
    {
        var age = today.Year - birthDate.Year;
        if (birthDate > today.AddYears(-age))
        {
            age--;
        }

        return age >= MinimumAge;
    }
}
