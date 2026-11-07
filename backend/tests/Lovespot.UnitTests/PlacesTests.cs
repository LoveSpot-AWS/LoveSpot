using Lovespot.Business.Places;

namespace Lovespot.UnitTests;

public class ShopDepositValidationTests
{
    private readonly UpdateDepositRequestValidator _validator = new();

    [Theory]
    [InlineData(true, "per_person", 50000, true)]
    [InlineData(true, "per_booking", 1, true)]
    [InlineData(true, "per_person", null, false)]  // BR-BKG-02: bật cọc phải có mức tiền
    [InlineData(true, "per_person", 0, false)]
    [InlineData(true, null, 50000, false)]         // BR-BKG-02: bật cọc phải có cách tính
    [InlineData(true, "per_day", 50000, false)]
    [InlineData(false, null, null, true)]          // tắt cọc: không cần cách tính, mức tiền
    public void BR_BKG_02_deposit_config(bool required, string? type, int? amount, bool valid) =>
        Assert.Equal(valid, _validator.Validate(new UpdateDepositRequest(required, type, amount)).IsValid);
}

public class RejectRequestValidationTests
{
    [Theory]
    [InlineData("Giấy phép không khớp", true)]
    [InlineData("", false)]   // BR-PLC-10, BR-PLC-12: từ chối bắt buộc có lý do
    [InlineData("   ", false)]
    public void Reject_requires_reason(string reason, bool valid) =>
        Assert.Equal(valid, new RejectRequestValidator().Validate(new RejectRequest(reason)).IsValid);
}

public class ListPlacesQueryValidationTests
{
    private readonly ListPlacesQueryValidator _validator = new();

    [Fact]
    public void Map_bounds_must_be_ordered() =>
        Assert.False(_validator.Validate(new ListPlacesQuery(null, null, MinLat: 11, MaxLat: 10)).IsValid);

    [Fact]
    public void Price_range_must_be_ordered() =>
        Assert.False(_validator.Validate(new ListPlacesQuery(null, null, MinPrice: 100, MaxPrice: 50)).IsValid);

    [Fact]
    public void Defaults_are_valid() =>
        Assert.True(_validator.Validate(new ListPlacesQuery(null, null)).IsValid);
}
