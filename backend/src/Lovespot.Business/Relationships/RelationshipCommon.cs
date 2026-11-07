using System.Security.Cryptography;
using System.Text;
using FluentValidation;
using Lovespot.Business.Accounts;
using Lovespot.Business.Common;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Relationships;

// ---------- DTO dùng chung ----------

public sealed record UserLiteDto(Guid Id, string FullName, string? AvatarUrl);

/// <summary>
/// Hồ sơ công khai (BR-MAT-27): không có ngày sinh, email, số điện thoại; chỉ có tuổi.
/// CouplePartner chỉ có khi Couple đang active và cả hai đã bật công khai (BR-MAT-05).
/// </summary>
public sealed record UserCardDto(
    Guid Id,
    string FullName,
    string? AvatarUrl,
    string? Bio,
    string? Gender,
    int? Age,
    IReadOnlyList<InterestDto> Interests,
    UserLiteDto? CouplePartner);

// ---------- Kiểm tra dùng chung ----------

/// <summary>Vai trò người gọi và đối tượng hợp lệ cho các thao tác Relationships.</summary>
public sealed class RelationshipGuard(
    ICurrentUser currentUser,
    IUserRepository users,
    IRelationshipRepository relationships)
{
    /// <summary>
    /// UC-MAT: ghép đôi, Couple, kết nối, follow, tìm kiếm là của Member.
    /// BR-ACC-05: tài khoản Shop không tham gia ghép đôi.
    /// </summary>
    public Guid RequireMember()
    {
        if (currentUser.Role != Roles.Member)
        {
            throw new ForbiddenException("MAT_MEMBER_ONLY", "Chức năng chỉ dành cho Member.");
        }

        return currentUser.UserId!.Value;
    }

    /// <summary>BR-MAT-10, BR-MAT-24: Member và Shop được chặn.</summary>
    public (Guid UserId, string Role) RequireMemberOrShop()
    {
        if (currentUser.Role is not (Roles.Member or Roles.Shop))
        {
            throw new ForbiddenException("MAT_ROLE_NOT_ALLOWED", "Chức năng chỉ dành cho Member và Shop.");
        }

        return (currentUser.UserId!.Value, currentUser.Role);
    }

    /// <summary>
    /// Member khác đang active mà người xem nhìn thấy được. BR-MAT-11: chặn nhau thì không thấy nhau;
    /// BR-ACC-07: tài khoản tự khóa bị ẩn. Không thấy thì trả cùng một lỗi, không lộ lý do.
    /// </summary>
    public async Task<User> GetVisibleMemberAsync(Guid viewerId, Guid userId, CancellationToken ct)
    {
        var user = await users.GetAsync(userId, ct);
        if (user is null
            || user.Id == viewerId
            || user.Role != UserRole.Member
            || user.Status != UserStatus.Active
            || await relationships.IsBlockedEitherAsync(viewerId, userId, ct))
        {
            throw UserNotFound();
        }

        return user;
    }

    public static NotFoundException UserNotFound() => new("MAT_USER_NOT_FOUND", "Không tìm thấy người dùng.");
}

/// <summary>Quy tắc trên một dòng couples.</summary>
public static class CoupleRules
{
    /// <summary>BR-MAT-05: Couple chỉ hiện trên hồ sơ khi cả hai cùng bật công khai.</summary>
    public static bool IsPublic(Couple c) => c.User1Public && c.User2Public;

    public static bool Involves(Couple c, Guid userId) => c.User1Id == userId || c.User2Id == userId;

    public static Guid Partner(Couple c, Guid userId) => c.User1Id == userId ? c.User2Id : c.User1Id;

    public static bool MyPublic(Couple c, Guid userId) => c.User1Id == userId ? c.User1Public : c.User2Public;

    /// <summary>BR-MAT-05: mỗi người chỉ đổi phần công khai của mình.</summary>
    public static void SetMyPublic(Couple c, Guid userId, bool value)
    {
        if (c.User1Id == userId)
        {
            c.User1Public = value;
        }
        else
        {
            c.User2Public = value;
        }
    }

    public static void End(Couple c, CoupleEndReason reason, Guid? endedBy, DateTime now)
    {
        c.Status = CoupleStatus.Ended;
        c.EndReason = reason;
        c.EndedBy = endedBy;
        c.EndedAt = now;
    }

    /// <summary>Lời mời đang chờ tự hủy (BR-MAT-11, BR-MAT-12, BR-MAT-19); lý do ghi vào end_reason.</summary>
    public static void CancelInvite(Couple c, CoupleEndReason? reason, Guid? endedBy, DateTime now)
    {
        c.Status = CoupleStatus.Cancelled;
        c.EndReason = reason;
        c.EndedBy = endedBy;
        c.EndedAt = now;
    }
}

/// <summary>Khóa advisory theo cặp người dùng, không phụ thuộc thứ tự hai người.</summary>
public static class PairLock
{
    public static long Key(string scope, Guid a, Guid b)
    {
        var (first, second) = a.CompareTo(b) < 0 ? (a, b) : (b, a);
        var hash = SHA256.HashData(Encoding.ASCII.GetBytes($"{scope}:{first:N}:{second:N}"));
        return BitConverter.ToInt64(hash, 0);
    }
}

/// <summary>Dựng hồ sơ công khai cho một danh sách người dùng, đọc dữ liệu theo lô.</summary>
public sealed class ProfileCardBuilder(
    IUserRepository users,
    IAccountCatalogRepository catalog,
    IRelationshipRepository relationships,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<UserCardDto>> BuildAsync(
        Guid viewerId, IReadOnlyList<User> people, CancellationToken ct)
    {
        if (people.Count == 0)
        {
            return [];
        }

        var ids = people.Select(p => p.Id).ToList();
        var genders = (await catalog.GetGendersAsync(ct)).ToDictionary(g => g.Id, g => g.Name);
        var interests = await users.GetInterestsOfAsync(ids, ct);

        // BR-MAT-05: Couple active, cả hai bật công khai. Người kia phải đang active và không chặn nhau với người xem.
        var couples = (await relationships.GetCouplesOfUsersAsync(ids, CoupleStatus.Active, ct))
            .Where(CoupleRules.IsPublic)
            .ToList();
        var partners = new Dictionary<Guid, User>();
        if (couples.Count > 0)
        {
            var blocked = await relationships.GetBlockedEitherIdsAsync(viewerId, ct);
            var partnerIds = couples.SelectMany(c => new[] { c.User1Id, c.User2Id }).Distinct().ToList();
            foreach (var u in await users.GetManyAsync(partnerIds, ct))
            {
                if (u.Status == UserStatus.Active && !blocked.Contains(u.Id))
                {
                    partners[u.Id] = u;
                }
            }
        }

        var today = VietnamTime.Today(clock);
        return people.Select(p =>
        {
            var couple = couples.FirstOrDefault(c => CoupleRules.Involves(c, p.Id));
            UserLiteDto? partner = null;
            if (couple is not null && partners.TryGetValue(CoupleRules.Partner(couple, p.Id), out var pu))
            {
                partner = ToLite(pu);
            }

            return new UserCardDto(
                p.Id,
                p.FullName,
                p.AvatarUrl,
                p.Bio,
                p.GenderId is { } g && genders.TryGetValue(g, out var name) ? name : null,
                p.BirthDate is { } birth ? AgePolicy.AgeOn(birth, today) : null,
                interests.TryGetValue(p.Id, out var tags)
                    ? tags.Select(t => new InterestDto(t.Id, t.Name)).ToList()
                    : [],
                partner);
        }).ToList();
    }

    public static UserLiteDto ToLite(User u) => new(u.Id, u.FullName, u.AvatarUrl);
}

/// <summary>Body có một id người dùng: lời mời Couple, lời mời kết nối.</summary>
public sealed record UserTargetRequest(Guid UserId);

public sealed class UserTargetRequestValidator : AbstractValidator<UserTargetRequest>
{
    public UserTargetRequestValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
    }
}
