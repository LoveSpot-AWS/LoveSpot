using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Lovespot.DataAccess.Repositories;

/// <summary>Số lần (không đến, Shop hủy đơn) của một người dùng trong khoảng thời gian, để gắn cờ (BR-MOD-17).</summary>
public sealed record UserCount(Guid UserId, int Count);

/// <summary>Truy cập violation_types, reports, user_sanctions, appeals.</summary>
public interface IModerationRepository
{
    // ---------- Loại lỗi ----------

    Task<IReadOnlyList<ViolationType>> ListViolationTypesAsync(CancellationToken ct);

    Task<ViolationType?> GetViolationTypeAsync(int id, CancellationToken ct);

    Task<ViolationType?> GetViolationTypeForUpdateAsync(int id, CancellationToken ct);

    void AddViolationType(ViolationType type);

    // ---------- Báo cáo ----------

    void AddReport(Report report);

    Task<Report?> GetReportAsync(Guid id, CancellationToken ct);

    Task<Report?> GetReportForUpdateAsync(Guid id, CancellationToken ct);

    /// <summary>Hàng đợi báo cáo, cũ nhất trước; lọc theo trạng thái, nguồn, loại đối tượng nếu có.</summary>
    Task<IReadOnlyList<Report>> ListReportsAsync(
        ReportStatus? status, ReportSource? source, ReportTargetType? targetType, int skip, int take, CancellationToken ct);

    Task<IReadOnlyList<Report>> ListReportsByReporterAsync(Guid reporterId, int skip, int take, CancellationToken ct);

    /// <summary>Người báo cáo đã có báo cáo open cho đối tượng này.</summary>
    Task<bool> AnyOpenReportAsync(Guid reporterId, ReportTargetType targetType, Guid targetId, CancellationToken ct);

    /// <summary>Đã có cờ open của hệ thống cho đối tượng, lý do bắt đầu bằng <paramref name="reasonPrefix"/>.</summary>
    Task<bool> AnyOpenSystemFlagAsync(ReportTargetType targetType, Guid targetId, string reasonPrefix, CancellationToken ct);

    // ---------- Xử phạt ----------

    void AddSanction(UserSanction sanction);

    Task<UserSanction?> GetSanctionAsync(Guid id, CancellationToken ct);

    Task<UserSanction?> GetSanctionForUpdateAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<UserSanction>> ListSanctionsOfUserAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyList<UserSanction>> ListSanctionsByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);

    Task<IReadOnlyList<UserSanction>> ListSanctionsOfReportAsync(Guid reportId, CancellationToken ct);

    /// <summary>Xử phạt thuộc các loại cho trước, chưa gỡ, đang hiệu lực tại <paramref name="at"/>.</summary>
    Task<bool> AnyInEffectAsync(Guid userId, IReadOnlyCollection<SanctionType> types, DateTime at, CancellationToken ct);

    /// <summary>
    /// BR-MOD-06: số lần bị xử phạt bắt đầu từ <paramref name="since"/>, bỏ các lần gỡ vì xử sai (gồm kháng nghị được chấp
    /// nhận); gỡ sớm vẫn tính.
    /// </summary>
    Task<int> CountViolationsAsync(Guid userId, DateTime since, CancellationToken ct);

    /// <summary>
    /// Tài khoản có trạng thái <paramref name="status"/> mà không còn xử phạt nào thuộc <paramref name="locking"/> đang hiệu lực
    /// tại <paramref name="at"/> (BR-MOD-08); có theo dõi thay đổi.
    /// </summary>
    Task<IReadOnlyList<User>> GetUsersWithoutLockAsync(
        UserStatus status, IReadOnlyCollection<SanctionType> locking, DateTime at, int take, CancellationToken ct);

    // ---------- Kháng nghị ----------

    void AddAppeal(Appeal appeal);

    Task<Appeal?> GetAppealAsync(Guid id, CancellationToken ct);

    Task<Appeal?> GetAppealForUpdateAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<Appeal>> ListAppealsOfSanctionsAsync(IReadOnlyCollection<Guid> sanctionIds, CancellationToken ct);

    Task<IReadOnlyList<Appeal>> ListAppealsAsync(AppealStatus? status, int skip, int take, CancellationToken ct);

    Task<IReadOnlyList<Appeal>> ListAppealsOfUserAsync(Guid userId, CancellationToken ct);

    // ---------- Số liệu gắn cờ ----------

    /// <summary>Số đơn no_show của khách có giờ hẹn từ <paramref name="since"/>.</summary>
    Task<int> CountNoShowsAsync(Guid userId, DateTime since, CancellationToken ct);

    /// <summary>Số lần Shop do người dùng sở hữu hủy đơn đã xác nhận từ <paramref name="since"/> (BookingFlags.IsShopCancellation).</summary>
    Task<int> CountShopCancellationsAsync(Guid ownerUserId, DateTime since, CancellationToken ct);

    /// <summary>Khách có từ <paramref name="threshold"/> đơn no_show với giờ hẹn từ <paramref name="since"/>.</summary>
    Task<IReadOnlyList<UserCount>> FindFrequentNoShowsAsync(DateTime since, int threshold, CancellationToken ct);

    /// <summary>Chủ quán có Shop hủy từ <paramref name="threshold"/> đơn đã xác nhận từ <paramref name="since"/>.</summary>
    Task<IReadOnlyList<UserCount>> FindFrequentShopCancellationsAsync(DateTime since, int threshold, CancellationToken ct);
}

public sealed class ModerationRepository(AppDbContext db) : IModerationRepository
{
    public async Task<IReadOnlyList<ViolationType>> ListViolationTypesAsync(CancellationToken ct) =>
        await db.ViolationTypes.AsNoTracking().OrderBy(v => v.Id).ToListAsync(ct);

    public Task<ViolationType?> GetViolationTypeAsync(int id, CancellationToken ct) =>
        db.ViolationTypes.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id, ct);

    public Task<ViolationType?> GetViolationTypeForUpdateAsync(int id, CancellationToken ct) =>
        db.ViolationTypes.FirstOrDefaultAsync(v => v.Id == id, ct);

    public void AddViolationType(ViolationType type) => db.ViolationTypes.Add(type);

    public void AddReport(Report report) => db.Reports.Add(report);

    public Task<Report?> GetReportAsync(Guid id, CancellationToken ct) =>
        db.Reports.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);

    public Task<Report?> GetReportForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Reports.FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task<IReadOnlyList<Report>> ListReportsAsync(
        ReportStatus? status, ReportSource? source, ReportTargetType? targetType, int skip, int take, CancellationToken ct) =>
        await db.Reports.AsNoTracking()
            .Where(r => (status == null || r.Status == status)
                && (source == null || r.Source == source)
                && (targetType == null || r.TargetType == targetType))
            .OrderBy(r => r.CreatedAt).ThenBy(r => r.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Report>> ListReportsByReporterAsync(Guid reporterId, int skip, int take, CancellationToken ct) =>
        await db.Reports.AsNoTracking()
            .Where(r => r.ReporterId == reporterId)
            .OrderByDescending(r => r.CreatedAt).ThenBy(r => r.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);

    public Task<bool> AnyOpenReportAsync(Guid reporterId, ReportTargetType targetType, Guid targetId, CancellationToken ct) =>
        db.Reports.AnyAsync(r => r.ReporterId == reporterId && r.TargetType == targetType && r.TargetId == targetId
            && r.Status == ReportStatus.Open, ct);

    public Task<bool> AnyOpenSystemFlagAsync(ReportTargetType targetType, Guid targetId, string reasonPrefix, CancellationToken ct) =>
        db.Reports.AnyAsync(r => r.Source == ReportSource.System && r.TargetType == targetType && r.TargetId == targetId
            && r.Status == ReportStatus.Open && r.Reason.StartsWith(reasonPrefix), ct);

    public void AddSanction(UserSanction sanction) => db.UserSanctions.Add(sanction);

    public Task<UserSanction?> GetSanctionAsync(Guid id, CancellationToken ct) =>
        db.UserSanctions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id, ct);

    public Task<UserSanction?> GetSanctionForUpdateAsync(Guid id, CancellationToken ct) =>
        db.UserSanctions.FirstOrDefaultAsync(s => s.Id == id, ct);

    public async Task<IReadOnlyList<UserSanction>> ListSanctionsOfUserAsync(Guid userId, CancellationToken ct) =>
        await db.UserSanctions.AsNoTracking().Where(s => s.UserId == userId).OrderByDescending(s => s.StartAt).ToListAsync(ct);

    public async Task<IReadOnlyList<UserSanction>> ListSanctionsByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        ids.Count == 0 ? [] : await db.UserSanctions.AsNoTracking().Where(s => ids.Contains(s.Id)).ToListAsync(ct);

    public async Task<IReadOnlyList<UserSanction>> ListSanctionsOfReportAsync(Guid reportId, CancellationToken ct) =>
        await db.UserSanctions.AsNoTracking().Where(s => s.ReportId == reportId).ToListAsync(ct);

    public Task<bool> AnyInEffectAsync(Guid userId, IReadOnlyCollection<SanctionType> types, DateTime at, CancellationToken ct) =>
        db.UserSanctions.AnyAsync(s => s.UserId == userId && types.Contains(s.Type) && s.LiftedAt == null
            && s.StartAt <= at && (s.EndAt == null || s.EndAt > at), ct);

    public Task<int> CountViolationsAsync(Guid userId, DateTime since, CancellationToken ct) =>
        db.UserSanctions.CountAsync(s => s.UserId == userId && s.StartAt >= since
            && (s.LiftType == null || s.LiftType != SanctionLiftType.WrongDecision), ct);

    public async Task<IReadOnlyList<User>> GetUsersWithoutLockAsync(
        UserStatus status, IReadOnlyCollection<SanctionType> locking, DateTime at, int take, CancellationToken ct) =>
        await db.Users
            .Where(u => u.Status == status && !db.UserSanctions.Any(s => s.UserId == u.Id && locking.Contains(s.Type)
                && s.LiftedAt == null && s.StartAt <= at && (s.EndAt == null || s.EndAt > at)))
            .Take(take)
            .ToListAsync(ct);

    public void AddAppeal(Appeal appeal) => db.Appeals.Add(appeal);

    public Task<Appeal?> GetAppealAsync(Guid id, CancellationToken ct) =>
        db.Appeals.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);

    public Task<Appeal?> GetAppealForUpdateAsync(Guid id, CancellationToken ct) =>
        db.Appeals.FirstOrDefaultAsync(a => a.Id == id, ct);

    public async Task<IReadOnlyList<Appeal>> ListAppealsOfSanctionsAsync(IReadOnlyCollection<Guid> sanctionIds, CancellationToken ct) =>
        await db.Appeals.AsNoTracking().Where(a => sanctionIds.Contains(a.SanctionId)).OrderBy(a => a.CreatedAt).ToListAsync(ct);

    public async Task<IReadOnlyList<Appeal>> ListAppealsAsync(AppealStatus? status, int skip, int take, CancellationToken ct) =>
        await db.Appeals.AsNoTracking()
            .Where(a => status == null || a.Status == status)
            .OrderBy(a => a.CreatedAt).ThenBy(a => a.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Appeal>> ListAppealsOfUserAsync(Guid userId, CancellationToken ct) =>
        await db.Appeals.AsNoTracking().Where(a => a.UserId == userId).OrderByDescending(a => a.CreatedAt).ToListAsync(ct);

    public Task<int> CountNoShowsAsync(Guid userId, DateTime since, CancellationToken ct) =>
        db.Bookings.CountAsync(b => b.UserId == userId && b.Status == BookingStatus.NoShow && b.BookingTime >= since, ct);

    public Task<int> CountShopCancellationsAsync(Guid ownerUserId, DateTime since, CancellationToken ct) =>
        db.Bookings
            .Where(b => b.CancelledAt >= since && db.Shops.Any(s => s.Id == b.ShopId && s.OwnerUserId == ownerUserId))
            .CountAsync(BookingFlags.IsShopCancellation, ct);

    public async Task<IReadOnlyList<UserCount>> FindFrequentNoShowsAsync(DateTime since, int threshold, CancellationToken ct) =>
        await db.Bookings.AsNoTracking()
            .Where(b => b.Status == BookingStatus.NoShow && b.BookingTime >= since)
            .GroupBy(b => b.UserId)
            .Where(g => g.Count() >= threshold)
            .Select(g => new UserCount(g.Key, g.Count()))
            .ToListAsync(ct);

    public async Task<IReadOnlyList<UserCount>> FindFrequentShopCancellationsAsync(DateTime since, int threshold, CancellationToken ct) =>
        await db.Bookings.AsNoTracking()
            .Where(BookingFlags.IsShopCancellation)
            .Where(b => b.CancelledAt >= since)
            .Join(db.Shops, b => b.ShopId, s => s.Id, (b, s) => s.OwnerUserId)
            .GroupBy(owner => owner)
            .Where(g => g.Count() >= threshold)
            .Select(g => new UserCount(g.Key, g.Count()))
            .ToListAsync(ct);
}
