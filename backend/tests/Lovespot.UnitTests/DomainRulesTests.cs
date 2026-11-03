using Lovespot.Business.Accounts;
using Lovespot.DataAccess.Entities;
using Lovespot.DataAccess.Persistence;

namespace Lovespot.UnitTests;

public class AgePolicyTests
{
    [Theory]
    [InlineData("2008-10-27", "2026-10-27", true)]   // tròn 18 tuổi đúng hôm nay
    [InlineData("2008-10-28", "2026-10-27", false)]  // còn một ngày nữa
    [InlineData("1990-01-01", "2026-10-27", true)]
    [InlineData("2008-02-29", "2026-02-28", false)]  // sinh ngày 29/2
    [InlineData("2008-02-29", "2026-03-01", true)]
    public void BR_ACC_14_must_be_at_least_18(string birth, string today, bool expected)
    {
        Assert.Equal(expected, AgePolicy.IsOldEnough(DateOnly.Parse(birth), DateOnly.Parse(today)));
    }
}

public class NamingTests
{
    [Theory]
    [InlineData("PasswordHash", "password_hash")]
    [InlineData("Users", "users")]
    [InlineData("PaymentGateway", "payment_gateway")]
    [InlineData("NoShow", "no_show")]
    [InlineData("AiRequests", "ai_requests")]
    [InlineData("IX_Users_Email", "ix_users_email")]
    public void Converts_to_snake_case(string input, string expected)
    {
        Assert.Equal(expected, Naming.ToSnakeCase(input));
    }

    [Fact]
    public void Enum_round_trips_through_snake_case()
    {
        var converter = new EnumSnakeCaseConverter<AuditActorType>();
        var toDb = converter.ConvertToProviderExpression.Compile();
        var fromDb = converter.ConvertFromProviderExpression.Compile();

        Assert.Equal("payment_gateway", toDb(AuditActorType.PaymentGateway));
        Assert.Equal(AuditActorType.PaymentGateway, fromDb("payment_gateway"));
    }
}
