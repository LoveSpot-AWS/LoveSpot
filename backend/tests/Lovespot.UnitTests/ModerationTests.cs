using Lovespot.Business.Moderation;
using Lovespot.DataAccess.Entities;

namespace Lovespot.UnitTests;

public class SanctionRequestValidationTests
{
    private readonly SanctionRequestValidator _validator = new();

    [Theory]
    [InlineData("warning", null, true)]
    [InlineData("suspend", 1, true)]
    [InlineData("suspend", 365, true)]
    [InlineData("suspend", null, false)]  // khóa có thời hạn phải có số ngày
    [InlineData("suspend", 0, false)]
    [InlineData("suspend", 366, false)]
    [InlineData("ban", null, true)]
    [InlineData("ban", 30, false)]        // ban vĩnh viễn không có thời hạn
    [InlineData("kick", null, false)]
    public void BR_MOD_03_sanction_levels(string type, int? days, bool valid) =>
        Assert.Equal(valid, _validator.Validate(new SanctionRequest(1, type, days, "Lý do")).IsValid);

    [Fact]
    public void Sanction_requires_reason() =>
        Assert.False(_validator.Validate(new SanctionRequest(1, "warning", null, " ")).IsValid);
}

public class ModerationNoteTests
{
    [Fact]
    public void BR_MOD_16_resolve_requires_note()
    {
        var validator = new ResolveReportRequestValidator();
        Assert.False(validator.Validate(new ResolveReportRequest(null, true, null)).IsValid);
        Assert.True(validator.Validate(new ResolveReportRequest("Đã ẩn bài", true, null)).IsValid);
    }

    [Fact]
    public void BR_MOD_16_reject_requires_note() =>
        Assert.False(new RejectReportRequestValidator().Validate(new RejectReportRequest("  ")).IsValid);

    [Fact]
    public void BR_MOD_07_lift_requires_reason() =>
        Assert.False(new LiftSanctionRequestValidator().Validate(new LiftSanctionRequest(null)).IsValid);

    [Theory]
    [InlineData("user", true)]
    [InlineData("booking", true)]
    [InlineData("shop", false)]  // BR-MOD-01: báo cáo Shop qua tài khoản (user), bài, tin nhắn, đơn
    public void BR_MOD_01_report_targets(string type, bool valid) =>
        Assert.Equal(valid, new CreateReportRequestValidator()
            .Validate(new CreateReportRequest(type, Guid.NewGuid(), "Lý do")).IsValid);
}

public class SanctionEffectTests
{
    private static readonly DateTime Now = new(2026, 11, 9, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Suspension_in_effect_until_end()
    {
        var s = new UserSanction { Reason = "x", Type = SanctionType.Suspend, StartAt = Now.AddDays(-1), EndAt = Now.AddDays(1) };
        Assert.True(SanctionManager.InEffect(s, Now));
        Assert.False(SanctionManager.InEffect(s, Now.AddDays(2)));  // BR-MOD-08: hết hạn
    }

    [Fact]
    public void Ban_is_permanent_until_lifted()
    {
        var s = new UserSanction { Reason = "x", Type = SanctionType.Ban, StartAt = Now.AddDays(-100) };
        Assert.True(SanctionManager.InEffect(s, Now.AddYears(10)));
        s.LiftedAt = Now;
        Assert.False(SanctionManager.InEffect(s, Now.AddDays(1)));   // BR-MOD-07: gỡ sớm
    }
}
