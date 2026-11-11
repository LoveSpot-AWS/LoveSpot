using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Truy cập users, consents, user_seeking_genders, user_interests. Chỉ đọc ghi; quy tắc nghiệp vụ ở lớp Business.</summary>
public interface IUserRepository
{
    /// <summary>Tài khoản chưa xóa ứng với claim "sub", không theo dõi thay đổi.</summary>
    Task<User?> FindBySubjectAsync(string cognitoSub, CancellationToken ct);

    /// <summary>Tài khoản chưa xóa, có theo dõi thay đổi để sửa.</summary>
    Task<User?> GetForUpdateAsync(Guid id, CancellationToken ct);

    Task<User?> GetAsync(Guid id, CancellationToken ct);

    /// <summary>Tài khoản chưa xóa theo danh sách id, không theo dõi thay đổi.</summary>
    Task<IReadOnlyList<User>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);

    /// <summary>Sở thích của nhiều người cùng lúc, theo id người dùng.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<Tag>>> GetInterestsOfAsync(IReadOnlyCollection<Guid> userIds, CancellationToken ct);

    /// <summary>Tính cả tài khoản đã xóa mềm, vì cột cognito_sub unique trên mọi dòng.</summary>
    Task<bool> SubjectExistsAsync(string cognitoSub, CancellationToken ct);

    /// <summary>So sánh không phân biệt hoa thường; tính cả tài khoản đã xóa mềm. <paramref name="email"/> đã viết thường.</summary>
    Task<bool> EmailExistsAsync(string email, CancellationToken ct);

    void Add(User user);

    Task<IReadOnlyList<int>> GetSeekingGenderIdsAsync(Guid userId, CancellationToken ct);

    /// <summary>Thay toàn bộ danh sách giới tính muốn tìm: thêm cái mới, bỏ cái không còn chọn.</summary>
    Task ReplaceSeekingGendersAsync(Guid userId, IReadOnlyCollection<int> genderIds, CancellationToken ct);

    Task<IReadOnlyList<Tag>> GetInterestsAsync(Guid userId, CancellationToken ct);

    /// <summary>Thay toàn bộ danh sách sở thích.</summary>
    Task ReplaceInterestsAsync(Guid userId, IReadOnlyCollection<int> tagIds, CancellationToken ct);

    void AddConsent(Consent consent);

    /// <summary>Lần đồng ý gần nhất chưa rút.</summary>
    Task<Consent?> GetLatestConsentAsync(Guid userId, CancellationToken ct);

    /// <summary>BR-ACC-19: một trong các bản băm đã bị chặn đăng ký lại.</summary>
    Task<bool> AnyBannedIdentifierAsync(IReadOnlyCollection<string> valueHashes, CancellationToken ct);

    /// <summary>Thêm bản băm bị chặn nếu chưa có (vào unit of work).</summary>
    Task AddBannedIdentifierIfMissingAsync(BannedIdentifierType type, string valueHash, CancellationToken ct);

    /// <summary>Các lần đồng ý chưa rút, có theo dõi thay đổi (rút lại đồng ý, BR-ACC-17).</summary>
    Task<IReadOnlyList<Consent>> GetActiveConsentsForUpdateAsync(Guid userId, CancellationToken ct);
}

public sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> FindBySubjectAsync(string cognitoSub, CancellationToken ct) =>
        db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.CognitoSub == cognitoSub, ct);

    public Task<User?> GetForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

    public Task<User?> GetAsync(Guid id, CancellationToken ct) =>
        db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);

    public async Task<IReadOnlyList<User>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToListAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<Tag>>> GetInterestsOfAsync(
        IReadOnlyCollection<Guid> userIds, CancellationToken ct)
    {
        var rows = await db.UserInterests.AsNoTracking()
            .Where(x => userIds.Contains(x.UserId))
            .Join(db.Tags, ui => ui.TagId, t => t.Id, (ui, t) => new { ui.UserId, Tag = t })
            .ToListAsync(ct);
        return rows.GroupBy(r => r.UserId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<Tag>)g.Select(r => r.Tag).OrderBy(t => t.Name).ToList());
    }

    public Task<bool> SubjectExistsAsync(string cognitoSub, CancellationToken ct) =>
        db.Users.IgnoreQueryFilters().AnyAsync(u => u.CognitoSub == cognitoSub, ct);

    public Task<bool> EmailExistsAsync(string email, CancellationToken ct) =>
        db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email.ToLower() == email, ct);

    public void Add(User user) => db.Users.Add(user);

    public async Task<IReadOnlyList<int>> GetSeekingGenderIdsAsync(Guid userId, CancellationToken ct) =>
        await db.UserSeekingGenders.AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderBy(x => x.GenderId)
            .Select(x => x.GenderId)
            .ToListAsync(ct);

    public async Task ReplaceSeekingGendersAsync(Guid userId, IReadOnlyCollection<int> genderIds, CancellationToken ct)
    {
        var current = await db.UserSeekingGenders.Where(x => x.UserId == userId).ToListAsync(ct);
        db.UserSeekingGenders.RemoveRange(current.Where(x => !genderIds.Contains(x.GenderId)));
        db.UserSeekingGenders.AddRange(genderIds
            .Where(id => current.All(x => x.GenderId != id))
            .Select(id => new UserSeekingGender { UserId = userId, GenderId = id }));
    }

    public async Task<IReadOnlyList<Tag>> GetInterestsAsync(Guid userId, CancellationToken ct) =>
        await db.UserInterests.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Join(db.Tags, ui => ui.TagId, t => t.Id, (_, t) => t)
            .OrderBy(t => t.Name)
            .ToListAsync(ct);

    public async Task ReplaceInterestsAsync(Guid userId, IReadOnlyCollection<int> tagIds, CancellationToken ct)
    {
        var current = await db.UserInterests.Where(x => x.UserId == userId).ToListAsync(ct);
        db.UserInterests.RemoveRange(current.Where(x => !tagIds.Contains(x.TagId)));
        db.UserInterests.AddRange(tagIds
            .Where(id => current.All(x => x.TagId != id))
            .Select(id => new UserInterest { UserId = userId, TagId = id }));
    }

    public void AddConsent(Consent consent) => db.Consents.Add(consent);

    public Task<bool> AnyBannedIdentifierAsync(IReadOnlyCollection<string> valueHashes, CancellationToken ct) =>
        db.BannedIdentifiers.AnyAsync(b => valueHashes.Contains(b.ValueHash), ct);

    public async Task AddBannedIdentifierIfMissingAsync(BannedIdentifierType type, string valueHash, CancellationToken ct)
    {
        if (!await db.BannedIdentifiers.AnyAsync(b => b.ValueHash == valueHash, ct))
        {
            db.BannedIdentifiers.Add(new BannedIdentifier { Type = type, ValueHash = valueHash });
        }
    }

    public async Task<IReadOnlyList<Consent>> GetActiveConsentsForUpdateAsync(Guid userId, CancellationToken ct) =>
        await db.Consents.Where(c => c.UserId == userId && c.RevokedAt == null).ToListAsync(ct);

    public Task<Consent?> GetLatestConsentAsync(Guid userId, CancellationToken ct) =>
        db.Consents.AsNoTracking()
            .Where(c => c.UserId == userId && c.RevokedAt == null)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);
}
