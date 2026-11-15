using System.Text.Json;
using Lovespot.IntegrationTests.Infrastructure;

namespace Lovespot.IntegrationTests;

/// <summary>Đặt chỗ (UC-BKG): điều kiện đặt, cọc, hủy, từ chối, đặt từ chặng plan, chặn nhau. Chuyển từ script e2e Bookings.</summary>
[Collection(ApiCollection.Name)]
public sealed class BookingTests(ApiFixture fixture)
{
    private readonly ApiClient _api = new(fixture);

    private Task<Res> Book(Who who, Guid shopId, TimeSpan fromNow, int partySize = 2, string? planItemId = null) =>
        _api.Post("/api/bookings", who.Token, planItemId is null
            ? new { shopId, bookingTime = ApiClient.At(fromNow), partySize }
            : new { shopId, bookingTime = ApiClient.At(fromNow), partySize, planItemId });

    private static readonly TimeSpan InTwoHours = TimeSpan.FromHours(2);

    [Fact]
    public async Task BR_BKG_17_booking_time_must_be_30_minutes_to_90_days_ahead()
    {
        var a = await _api.Member("bk-time");
        var (_, shopId, _) = await _api.Shop("bk-time-s");

        (await Book(a, shopId, TimeSpan.FromMinutes(10))).Fails(400, "BKG_INVALID_TIME");
        (await Book(a, shopId, TimeSpan.FromDays(100))).Fails(400, "BKG_INVALID_TIME");
        (await Book(a, shopId, InTwoHours)).Ok();
    }

    [Fact]
    public async Task BR_BKG_05_shop_with_deposit_confirms_only_after_receiving_deposit()
    {
        var a = await _api.Member("bk-dep");
        var (owner, shopId, _) = await _api.Shop("bk-dep-s", deposit: true);
        var id = (await Book(a, shopId, InTwoHours)).Ok().Id;

        (await _api.Post($"/api/shop/bookings/{id}/confirm", owner.Token, new { })).Fails(400, "BKG_DEPOSIT_NOT_CONFIRMED");
        Assert.Equal("confirmed", (await _api.Post($"/api/shop/bookings/{id}/confirm", owner.Token, new { depositReceived = true })).Ok()["status"].GetString());
    }

    [Fact]
    public async Task BR_BKG_07_BR_BKG_08_customer_cancel_refundable_when_pending_forfeited_when_confirmed()
    {
        var a = await _api.Member("bk-cancel");
        var (owner, shopId, _) = await _api.Shop("bk-cancel-s", deposit: true);

        var pending = (await Book(a, shopId, InTwoHours)).Ok().Id;
        var r1 = (await _api.Post($"/api/bookings/{pending}/cancel", a.Token, new { })).Ok();
        Assert.Equal(("cancelled", "user", "refundable"), (r1["status"].GetString(), r1["cancelledBy"].GetString(), r1["depositNote"].GetString()));

        var confirmed = (await Book(a, shopId, InTwoHours)).Ok().Id;
        (await _api.Post($"/api/shop/bookings/{confirmed}/confirm", owner.Token, new { depositReceived = true })).Ok();
        var r2 = (await _api.Post($"/api/bookings/{confirmed}/cancel", a.Token, new { reason = "bận" })).Ok();
        Assert.Equal(("cancelled", "forfeited"), (r2["status"].GetString(), r2["depositNote"].GetString()));
    }

    [Fact]
    public async Task BR_BKG_14_BR_BKG_18_shop_cancel_needs_reason_reject_reason_optional_and_customer_sees_it()
    {
        var a = await _api.Member("bk-shopcancel");
        var (owner, shopId, _) = await _api.Shop("bk-shopcancel-s");

        var rejected = (await Book(a, shopId, InTwoHours)).Ok().Id;
        (await _api.Post($"/api/shop/bookings/{rejected}/reject", owner.Token, new { })).Ok();
        var withReason = (await Book(a, shopId, InTwoHours)).Ok().Id;
        (await _api.Post($"/api/shop/bookings/{withReason}/reject", owner.Token, new { reason = "Hết bàn" })).Ok();
        Assert.Equal("Hết bàn", (await _api.Get($"/api/bookings/{withReason}", a.Token)).Ok()["cancelReason"].GetString());

        var confirmed = (await Book(a, shopId, InTwoHours)).Ok().Id;
        (await _api.Post($"/api/shop/bookings/{confirmed}/confirm", owner.Token, new { })).Ok();
        var blank = await _api.Post($"/api/shop/bookings/{confirmed}/cancel", owner.Token, new { reason = " " });
        Assert.Equal(400, blank.Status);
        (await _api.Post($"/api/shop/bookings/{confirmed}/cancel", owner.Token, new { reason = "Mất điện" })).Ok();
        var seen = (await _api.Get($"/api/bookings/{confirmed}", a.Token)).Ok();
        Assert.Equal(("shop", "Mất điện"), (seen["cancelledBy"].GetString(), seen["cancelReason"].GetString()));
    }

    /// <summary>Hai người của Couple cùng đặt một chặng của plan chung cùng lúc: chỉ một đơn đang hiệu lực.</summary>
    [Fact]
    public async Task BR_BKG_10_concurrent_bookings_of_one_plan_item_leave_exactly_one_active()
    {
        var (a, b, _) = await _api.Couple("bk-plan");
        var (owner, shopId, placeId) = await _api.Shop("bk-plan-s");
        var plan = (await _api.Post("/api/plans", a.Token, new { title = "plan", forCouple = true, items = new[] { new { placeId } } })).Ok();
        var item = plan["items"][0].GetProperty("id").GetString()!;

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Book(i % 2 == 0 ? a : b, shopId, TimeSpan.FromHours(3), planItemId: item)));

        Assert.Equal(1, results.Count(r => r.Status is >= 200 and < 300));
        Assert.All(results.Where(r => r.Status >= 300), r => Assert.Equal("BKG_ITEM_ALREADY_BOOKED", r.Code));
        Assert.Equal(1, await ApiClient.Count(
            "select count(*) from bookings where plan_item_id = @i and status not in ('cancelled','rejected')", ("i", Guid.Parse(item))));

        // Bị Shop từ chối thì chặng được đặt lại.
        var active = results.Single(r => r.Status is >= 200 and < 300).Id;
        (await _api.Post($"/api/shop/bookings/{active}/reject", owner.Token, new { })).Ok();
        (await Book(a, shopId, TimeSpan.FromHours(4), planItemId: item)).Ok();
    }

    [Fact]
    public async Task BR_MAT_29_block_cancels_upcoming_bookings_by_system()
    {
        var a = await _api.Member("bk-block");
        var (owner, shopId, _) = await _api.Shop("bk-block-s");
        var (_, otherShop, _) = await _api.Shop("bk-block-o");
        var pending = (await Book(a, shopId, TimeSpan.FromHours(5))).Ok().Id;
        var confirmed = (await Book(a, shopId, TimeSpan.FromHours(5), 3)).Ok().Id;
        (await _api.Post($"/api/shop/bookings/{confirmed}/confirm", owner.Token, new { })).Ok();
        var other = (await Book(a, otherShop, TimeSpan.FromHours(5))).Ok().Id;

        (await _api.Put($"/api/blocks/{owner.Id}", a.Token)).Ok();

        foreach (var id in new[] { pending, confirmed })
        {
            var r = (await _api.Get($"/api/bookings/{id}", a.Token)).Ok();
            Assert.Equal(("cancelled", "system"), (r["status"].GetString(), r["cancelledBy"].GetString()));
        }

        Assert.Equal("pending", (await _api.Get($"/api/bookings/{other}", a.Token)).Ok()["status"].GetString());
        Assert.NotEqual(200, (await Book(a, shopId, InTwoHours)).Status);
    }
}
