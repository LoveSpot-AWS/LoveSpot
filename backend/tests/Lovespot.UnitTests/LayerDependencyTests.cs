using System.Reflection;

namespace Lovespot.UnitTests;

/// <summary>
/// Giữ đúng kiến trúc ba lớp: API → Business → Data Access, không lớp nào gọi ngược hay nhảy cóc.
/// Trình biên dịch chỉ ghi một assembly vào danh sách tham chiếu khi code thật sự dùng kiểu của nó,
/// nên test này bắt được việc lớp API dùng thẳng DbContext, entity hay repository.
/// </summary>
public class LayerDependencyTests
{
    private static readonly Assembly Api = typeof(Program).Assembly;
    private static readonly Assembly Business = typeof(Lovespot.Business.BusinessRegistration).Assembly;
    private static readonly Assembly DataAccess = typeof(Lovespot.DataAccess.DataAccessRegistration).Assembly;

    private static IReadOnlyList<string> LovespotReferences(Assembly assembly) =>
        assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(n => n.StartsWith("Lovespot.", StringComparison.Ordinal))
            .ToList();

    [Fact]
    public void Api_only_uses_Business()
    {
        Assert.Equal(new[] { "Lovespot.Business" }, LovespotReferences(Api));
    }

    [Fact]
    public void Business_only_uses_DataAccess()
    {
        Assert.Equal(new[] { "Lovespot.DataAccess" }, LovespotReferences(Business));
    }

    /// <summary>Script dòng lệnh đứng cùng vị trí lớp API: chỉ gọi lớp Business.</summary>
    [Fact]
    public void Tools_only_uses_Business() =>
        Assert.Equal(new[] { "Lovespot.Business" }, LovespotReferences(Assembly.Load("Lovespot.Tools")));

    [Fact]
    public void DataAccess_uses_no_other_layer()
    {
        Assert.Empty(LovespotReferences(DataAccess));
    }
}
