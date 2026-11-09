using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Relationships;

public sealed record BlockedUserDto(UserLiteDto User, DateTime BlockedAt);

public interface IBlockService
{
    Task BlockAsync(Guid userId, CancellationToken ct);
    Task UnblockAsync(Guid userId, CancellationToken ct);
    Task<PageResult<BlockedUserDto>> ListAsync(PageQuery page, CancellationToken ct);
}

/// <summary>UC-MAT Chặn: Member chặn Member hoặc Shop, Shop chặn khách (BR-MAT-10, BR-MAT-24).</summary>
public sealed class BlockService(
    RelationshipGuard guard,
    IRelationshipRepository relationships,
    IUserRepository users,
    IShopRepository shops,
    IBookingRepository bookings,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<PageQuery> pageValidator) : IBlockService
{
    /// <summary>
    /// Trong một transaction (BR-MAT-10, BR-MAT-11): match tự hủy; Couple đang active kết thúc (lý do blocked,
    /// không thông báo); lời mời Couple và lời mời kết nối đang chờ tự hủy; kết nối bị gỡ; follow hai chiều bị gỡ,
    /// kể cả follow trang Shop của người kia (BR-MAT-24). Chặn lại người đã chặn thì không lỗi.
    /// </summary>
    public async Task BlockAsync(Guid userId, CancellationToken ct)
    {
        var (me, myRole) = guard.RequireMemberOrShop();
        if (userId == me)
        {
            throw new AppException("MAT_CANNOT_BLOCK_SELF", "Không chặn được chính mình.");
        }

        var target = await users.GetAsync(userId, ct) ?? throw RelationshipGuard.UserNotFound();
        if (!CanBlock(myRole, target.Role))
        {
            throw new AppException("MAT_BLOCK_NOT_ALLOWED", "Không chặn được tài khoản này.");
        }

        if (await relationships.GetBlockForUpdateAsync(me, target.Id, ct) is not null)
        {
            return;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        relationships.AddBlock(new Block { BlockerId = me, BlockedId = target.Id, CreatedAt = now });

        if (await relationships.GetMatchForPairForUpdateAsync(me, target.Id, ct) is { Status: MatchStatus.Active } match)
        {
            match.Status = MatchStatus.Unmatched;
            match.UnmatchedAt = now;
        }

        foreach (var couple in await relationships.GetCouplesBetweenForUpdateAsync(
                     me, target.Id, [CoupleStatus.Pending, CoupleStatus.Active], ct))
        {
            if (couple.Status == CoupleStatus.Pending)
            {
                CoupleRules.CancelInvite(couple, CoupleEndReason.Blocked, me, now);
            }
            else
            {
                CoupleRules.End(couple, CoupleEndReason.Blocked, me, now);
            }
        }

        foreach (var connection in await relationships.GetConnectionsBetweenForUpdateAsync(
                     me, target.Id, [ConnectionStatus.Pending, ConnectionStatus.Accepted], ct))
        {
            connection.Status = connection.Status == ConnectionStatus.Pending
                ? ConnectionStatus.Cancelled
                : ConnectionStatus.Removed;
            connection.EndedAt = now;
            connection.EndedBy = me;
        }

        foreach (var follow in await relationships.GetFollowsBetweenForUpdateAsync(me, target.Id, ct))
        {
            relationships.RemoveFollow(follow);
        }

        await CancelBookingsBetweenAsync(me, myRole, target, now, ct);

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        // Hai request chặn cùng lúc: bản sau gặp khóa chính, coi như đã chặn.
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) == "pk_blocks")
        {
        }
    }

    /// <summary>BR-MAT-23: bỏ chặn không khôi phục match, Couple, kết nối, follow.</summary>
    public async Task UnblockAsync(Guid userId, CancellationToken ct)
    {
        var (me, _) = guard.RequireMemberOrShop();
        if (await relationships.GetBlockForUpdateAsync(me, userId, ct) is { } block)
        {
            relationships.RemoveBlock(block);
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    public async Task<PageResult<BlockedUserDto>> ListAsync(PageQuery page, CancellationToken ct)
    {
        await pageValidator.ValidateAndThrowAsync(page, ct);
        var (me, _) = guard.RequireMemberOrShop();
        var rows = await relationships.ListBlocksAsync(me, page.Skip, page.Take, ct);
        return page.ToResult(rows, r => new BlockedUserDto(ProfileCardBuilder.ToLite(r.User), r.Item.CreatedAt));
    }

    /// <summary>
    /// BR-MAT-29: khách và Shop chặn nhau (bất kỳ chiều nào) thì mọi đơn pending hoặc confirmed chưa tới giờ giữa họ tự hủy,
    /// hủy bởi hệ thống, trong cùng transaction với thao tác chặn. Không gửi thông báo: người bị chặn không nhận (BR-MAT-11),
    /// người chặn tự thao tác. Không tính vào số lần Shop hủy đơn (BR-BKG-16). Chặng plan gắn với đơn được đặt lại (BR-BKG-10).
    /// </summary>
    private async Task CancelBookingsBetweenAsync(Guid me, string myRole, User target, DateTime now, CancellationToken ct)
    {
        var (customerId, shopOwnerId) = myRole == Roles.Shop ? (target.Id, me) : (me, target.Id);
        if (target.Role is not (UserRole.Shop or UserRole.Member) || (myRole == Roles.Member && target.Role != UserRole.Shop))
        {
            return;
        }

        if (await shops.GetByOwnerAsync(shopOwnerId, ct) is not { } shop)
        {
            return;
        }

        foreach (var booking in await bookings.GetBetweenForUpdateAsync(
                     customerId, shop.Id, [BookingStatus.Pending, BookingStatus.Confirmed], now, ct))
        {
            booking.Status = BookingStatus.Cancelled;
            booking.CancelledBy = BookingCancelledBy.System;
            booking.CancelledAt = now;
        }
    }

    /// <summary>
    /// Member chặn Member hoặc Shop; Shop chặn Member (BR-MAT-10, BR-MAT-24).
    /// Không chặn Staff, Admin; Shop không chặn Shop khác.
    /// </summary>
    public static bool CanBlock(string myRole, UserRole targetRole) => myRole switch
    {
        Roles.Member => targetRole is UserRole.Member or UserRole.Shop,
        Roles.Shop => targetRole is UserRole.Member,
        _ => false,
    };
}
