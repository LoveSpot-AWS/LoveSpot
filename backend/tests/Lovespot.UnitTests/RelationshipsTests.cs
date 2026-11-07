using Lovespot.Business.Accounts;
using Lovespot.Business.Common;
using Lovespot.Business.Notifications;
using Lovespot.Business.Relationships;
using Lovespot.DataAccess.Entities;

namespace Lovespot.UnitTests;

public class CouplePublicTests
{
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]   // BR-MAT-05: một người bật chưa đủ
    [InlineData(false, true, false)]
    [InlineData(true, true, true)]
    public void BR_MAT_05_visible_only_when_both_public(bool user1, bool user2, bool visible) =>
        Assert.Equal(visible, CoupleRules.IsPublic(new Couple { User1Public = user1, User2Public = user2 }));

    [Fact]
    public void BR_MAT_05_each_user_sets_only_own_flag()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var couple = new Couple { User1Id = a, User2Id = b };

        CoupleRules.SetMyPublic(couple, b, true);

        Assert.False(couple.User1Public);
        Assert.True(couple.User2Public);
        Assert.True(CoupleRules.MyPublic(couple, b));
        Assert.Equal(a, CoupleRules.Partner(couple, b));
    }
}

public class BlockRulesTests
{
    [Theory]
    [InlineData(Roles.Member, UserRole.Member, true)]
    [InlineData(Roles.Member, UserRole.Shop, true)]    // BR-MAT-24: người dùng chặn Shop
    [InlineData(Roles.Shop, UserRole.Member, true)]    // BR-MAT-24: Shop chặn khách
    [InlineData(Roles.Shop, UserRole.Shop, false)]     // Shop không chặn Shop khác
    [InlineData(Roles.Member, UserRole.Staff, false)]  // không chặn Staff, Admin
    [InlineData(Roles.Member, UserRole.Admin, false)]
    [InlineData(Roles.Staff, UserRole.Member, false)]
    public void Who_can_block_whom(string myRole, UserRole target, bool allowed) =>
        Assert.Equal(allowed, BlockService.CanBlock(myRole, target));
}

public class PairLockTests
{
    [Fact]
    public void Key_does_not_depend_on_order()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        Assert.Equal(PairLock.Key("match", a, b), PairLock.Key("match", b, a));
        Assert.NotEqual(PairLock.Key("match", a, b), PairLock.Key("other", a, b));
    }
}

public class CursorTests
{
    [Fact]
    public void Round_trip()
    {
        var createdAt = new DateTime(2026, 11, 8, 10, 30, 15, DateTimeKind.Utc).AddTicks(1230);
        var id = Guid.CreateVersion7();

        Assert.True(Cursor.TryDecode(Cursor.Encode(createdAt, id), out var decodedAt, out var decodedId));
        Assert.Equal(createdAt, decodedAt);
        Assert.Equal(id, decodedId);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("!!!")]
    [InlineData("")]
    public void Invalid_cursor_is_rejected(string cursor) =>
        Assert.False(Cursor.TryDecode(cursor, out _, out _));
}

public class PublicProfileTests
{
    [Theory]
    [InlineData("2000-11-08", "2026-11-08", 26)]  // đúng ngày sinh nhật
    [InlineData("2000-11-09", "2026-11-08", 25)]  // ngày mai mới sinh nhật
    [InlineData("2004-02-29", "2026-02-28", 21)]
    public void BR_MAT_27_age_from_birth_date(string birth, string today, int age) =>
        Assert.Equal(age, AgePolicy.AgeOn(DateOnly.Parse(birth), DateOnly.Parse(today)));

    [Fact]
    public void Search_escapes_like_wildcards() =>
        Assert.Equal("50\\%\\_a\\\\", UserDirectoryService.EscapeLike("50%_a\\"));

    [Theory]
    [InlineData("an", true)]
    [InlineData("  ", false)]
    [InlineData(null, false)]
    public void Search_requires_keyword(string? q, bool valid) =>
        Assert.Equal(valid, new SearchUsersQueryValidator().Validate(new SearchUsersQuery(q)).IsValid);

    [Theory]
    [InlineData("like", true)]
    [InlineData("skip", true)]
    [InlineData("super_like", false)]
    public void Swipe_action(string action, bool valid) =>
        Assert.Equal(valid, new SwipeRequestValidator().Validate(new SwipeRequest(Guid.NewGuid(), action)).IsValid);

    [Fact]
    public void Notification_limit_is_bounded() =>
        Assert.False(new ListNotificationsQueryValidator().Validate(new ListNotificationsQuery(Limit: 500)).IsValid);
}
