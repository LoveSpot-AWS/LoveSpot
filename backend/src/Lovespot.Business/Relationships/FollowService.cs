using FluentValidation;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Locking;
using Lovespot.DataAccess.Persistence;
using Lovespot.DataAccess.Repositories;

namespace Lovespot.Business.Relationships;

public sealed record FollowedUserDto(UserLiteDto User, DateTime FollowedAt);

public sealed record FollowedShopDto(
    Guid ShopId, string BusinessName, Guid PlaceId, string PlaceName, string PlaceAddress, DateTime FollowedAt);

public interface IFollowService
{
    Task FollowUserAsync(Guid userId, CancellationToken ct);
    Task UnfollowUserAsync(Guid userId, CancellationToken ct);
    Task FollowShopAsync(Guid shopId, CancellationToken ct);
    Task UnfollowShopAsync(Guid shopId, CancellationToken ct);
    Task<PageResult<FollowedUserDto>> ListFollowedUsersAsync(PageQuery page, CancellationToken ct);
    Task<PageResult<FollowedShopDto>> ListFollowedShopsAsync(PageQuery page, CancellationToken ct);
    Task<PageResult<FollowedUserDto>> ListFollowersAsync(PageQuery page, CancellationToken ct);
}

/// <summary>
/// UC-MAT-10 Follow (Member). BR-MAT-08: một chiều, không cần đồng ý; follow người dùng hoặc trang Shop.
/// Gọi lại khi đã follow (hoặc đã bỏ follow) thì không lỗi. Follow chạy dưới khóa theo cặp người (cùng khóa với
/// follow tự động khi chấp nhận kết nối): request trùng chạy sau, thấy dòng đã có, trả thành công và không thông báo.
/// </summary>
public sealed class FollowService(
    RelationshipGuard guard,
    IRelationshipRepository relationships,
    IShopRepository shops,
    IUserRepository users,
    INotifier notifier,
    INotificationDispatcher dispatcher,
    IExclusiveLock locks,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    IValidator<PageQuery> pageValidator) : IFollowService
{
    /// <summary>BR-MAT-28: người được follow nhận thông báo.</summary>
    public async Task FollowUserAsync(Guid userId, CancellationToken ct)
    {
        var me = guard.RequireMember();
        if (userId == me)
        {
            throw new AppException("MAT_CANNOT_FOLLOW_SELF", "Không follow được chính mình.");
        }

        var target = await guard.GetVisibleMemberAsync(me, userId, ct);
        await InsertFollowOnceAsync(FollowLockKey(me, target.Id), async c =>
        {
            if (await relationships.GetUserFollowForUpdateAsync(me, target.Id, c) is not null)
            {
                return;
            }

            relationships.AddFollow(new Follow { FollowerId = me, FollowingUserId = target.Id, CreatedAt = Now });
            await notifier.NotifyAsync(target.Id, me, NotificationType.Follow, NotificationTargetType.User, me, c);
        }, ct);
    }

    public async Task UnfollowUserAsync(Guid userId, CancellationToken ct)
    {
        var me = guard.RequireMember();
        if (await relationships.GetUserFollowForUpdateAsync(me, userId, ct) is { } follow)
        {
            relationships.RemoveFollow(follow);
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    /// <summary>
    /// BR-MAT-28: chỉ follow được Shop đã duyệt; tài khoản Shop nhận thông báo.
    /// BR-MAT-24: chặn nhau với tài khoản Shop thì không thấy trang Shop. BR-ACC-07: Shop tự khóa thì trang bị ẩn.
    /// </summary>
    public async Task FollowShopAsync(Guid shopId, CancellationToken ct)
    {
        var me = guard.RequireMember();
        var shop = await shops.GetAsync(shopId, ct);
        var owner = shop is null ? null : await users.GetAsync(shop.OwnerUserId, ct);
        if (shop is not { Status: ShopStatus.Approved }
            || owner is not { Status: UserStatus.Active }
            || await relationships.IsBlockedEitherAsync(me, owner.Id, ct))
        {
            throw new NotFoundException("MAT_SHOP_NOT_FOUND", "Không tìm thấy trang Shop.");
        }

        await InsertFollowOnceAsync(PairLock.Key("follow-shop", me, shop.Id), async c =>
        {
            if (await relationships.GetShopFollowForUpdateAsync(me, shop.Id, c) is not null)
            {
                return;
            }

            relationships.AddFollow(new Follow { FollowerId = me, FollowingShopId = shop.Id, CreatedAt = Now });
            await notifier.NotifyAsync(owner.Id, me, NotificationType.Follow, NotificationTargetType.User, me, c);
        }, ct);
    }

    public async Task UnfollowShopAsync(Guid shopId, CancellationToken ct)
    {
        var me = guard.RequireMember();
        if (await relationships.GetShopFollowForUpdateAsync(me, shopId, ct) is { } follow)
        {
            relationships.RemoveFollow(follow);
            await unitOfWork.SaveChangesAsync(ct);
        }
    }

    public async Task<PageResult<FollowedUserDto>> ListFollowedUsersAsync(PageQuery page, CancellationToken ct)
    {
        await pageValidator.ValidateAndThrowAsync(page, ct);
        var me = guard.RequireMember();
        var rows = await relationships.ListFollowedUsersAsync(me, UserStatus.Active, page.Skip, page.Take, ct);
        return page.ToResult(rows, ToFollowedUser);
    }

    public async Task<PageResult<FollowedShopDto>> ListFollowedShopsAsync(PageQuery page, CancellationToken ct)
    {
        await pageValidator.ValidateAndThrowAsync(page, ct);
        var me = guard.RequireMember();
        var rows = await relationships.ListFollowedShopsAsync(me, page.Skip, page.Take, ct);
        return page.ToResult(rows, r => new FollowedShopDto(
            r.Shop.Id, r.Shop.BusinessName, r.Place.Id, r.Place.Name, r.Place.Address, r.Follow.CreatedAt));
    }

    /// <summary>Member: người follow tôi. Shop: người follow trang Shop của tôi.</summary>
    public async Task<PageResult<FollowedUserDto>> ListFollowersAsync(PageQuery page, CancellationToken ct)
    {
        await pageValidator.ValidateAndThrowAsync(page, ct);
        var (me, role) = guard.RequireMemberOrShop();
        Guid? shopId = null;
        if (role == Roles.Shop)
        {
            var shop = await shops.GetByOwnerAsync(me, ct);
            if (shop is null)
            {
                return new PageResult<FollowedUserDto>([], page.Page, page.PageSize, false);
            }

            shopId = shop.Id;
        }

        var rows = await relationships.ListFollowersAsync(
            shopId is null ? me : null, shopId, UserStatus.Active, page.Skip, page.Take, ct);
        return page.ToResult(rows, ToFollowedUser);
    }

    /// <summary>Khóa follow theo cặp người dùng, không phụ thuộc chiều; ConnectionService dùng cùng khóa.</summary>
    public static long FollowLockKey(Guid a, Guid b) => PairLock.Key("follow", a, b);

    /// <summary>
    /// Chạy việc chèn follow dưới khóa, lưu và commit. Nếu unique index vẫn chặn (dòng được chèn ngoài khóa)
    /// thì coi như đã follow: transaction đã rollback, bỏ thông báo chờ đẩy.
    /// </summary>
    private async Task InsertFollowOnceAsync(long lockKey, Func<CancellationToken, Task> work, CancellationToken ct)
    {
        try
        {
            await locks.RunAsync(lockKey, work, ct);
        }
        catch (Exception ex) when (DbErrors.UniqueViolation(ex) is
            "ix_follows_follower_id_following_user_id" or "ix_follows_follower_id_following_shop_id")
        {
            dispatcher.DiscardPending();
        }
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    private static FollowedUserDto ToFollowedUser(WithUser<Follow> r) =>
        new(ProfileCardBuilder.ToLite(r.User), r.Item.CreatedAt);
}
