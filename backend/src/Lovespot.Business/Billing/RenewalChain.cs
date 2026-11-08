using Lovespot.DataAccess.Entities;

namespace Lovespot.Business.Billing;

/// <summary>
/// Chuỗi gia hạn (BR-AI-12): các dòng subscriptions cùng người, cùng gói, khoảng thời gian nối tiếp nhau
/// (start_at của dòng sau = end_at của dòng trước), kết thúc ở dòng đang active. Mỗi dòng là khoảng thời gian
/// mà một lần thanh toán đã mua, nên luôn truy được thanh toán nào ứng với khoảng nào.
/// </summary>
public static class RenewalChain
{
    /// <summary>
    /// Chuỗi kết thúc ở <paramref name="active"/>, sắp theo thời gian. Chỉ dòng cùng gói có thanh toán thành công
    /// (<paramref name="paidIds"/>, chưa hoàn) mới là một mắt của chuỗi: dòng đã hoàn giữ khoảng thời gian cũ để tra cứu,
    /// nhưng không còn nối với dòng nào.
    /// </summary>
    public static IReadOnlyList<Subscription> Build(
        IReadOnlyCollection<Subscription> samePackageRows, Subscription active, IReadOnlySet<Guid> paidIds)
    {
        var chain = new List<Subscription> { active };
        var current = active;
        while (samePackageRows.FirstOrDefault(s =>
                   s.Id != current.Id
                   && s.Status == SubscriptionStatus.Cancelled
                   && paidIds.Contains(s.Id)
                   && s.EndAt is not null
                   && s.EndAt == current.StartAt
                   && !chain.Contains(s)) is { } previous)
        {
            chain.Insert(0, previous);
            current = previous;
        }

        return chain;
    }

    /// <param name="Current">Dòng giữ quyền lợi sau khi hoàn; null khi chuỗi không còn dòng nào.</param>
    /// <param name="StillValid">Current còn hạn (end_at sau thời điểm hiện tại); false thì về gói Free.</param>
    public sealed record RefundOutcome(Subscription? Current, bool StillValid);

    /// <summary>
    /// BR-AI-13: hoàn tiền một lần trong chuỗi thì chỉ trừ khoảng thời gian của lần đó. Các dòng sau lùi lại đúng độ dài
    /// khoảng đó (người dùng giữ phần đã trả); dòng bị hoàn chuyển cancelled. Dòng bị hoàn là dòng cuối thì dòng ngay trước
    /// giữ quyền lợi. Hàm không đổi trạng thái của Current: bên gọi lưu dòng bị hoàn trước, rồi mới cho Current active
    /// hoặc expired (ux_subscriptions_user_active).
    /// </summary>
    public static RefundOutcome RemovePeriod(IReadOnlyList<Subscription> chain, Subscription refunded, DateTime now)
    {
        var index = chain.ToList().IndexOf(refunded);
        if (index < 0)
        {
            throw new ArgumentException("Dòng bị hoàn không thuộc chuỗi.", nameof(refunded));
        }

        var length = refunded.EndAt!.Value - refunded.StartAt;
        foreach (var later in chain.Skip(index + 1))
        {
            later.StartAt -= length;
            later.EndAt -= length;
        }

        refunded.Status = SubscriptionStatus.Cancelled;
        var current = index == chain.Count - 1
            ? index > 0 ? chain[index - 1] : null
            : chain[^1];
        return new RefundOutcome(current, current?.EndAt > now);
    }
}
