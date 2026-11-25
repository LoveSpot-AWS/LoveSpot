using System.Text.Json;
using Lovespot.Api.Auth;
using Lovespot.Business.Billing;
using Lovespot.Business.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Controllers;

/// <summary>Module Billing (UC-AI-04..07): gói, mua gói, thanh toán lại, lịch sử. Vai trò kiểm tra ở lớp Business.</summary>
[ApiController]
[Authorize]
public sealed class BillingController(IBillingService billing) : ControllerBase
{
    /// <summary>Gói đang bán; Guest xem được.</summary>
    [HttpGet("api/packages")]
    [AllowAnonymous]
    public Task<IReadOnlyList<PackageDto>> Packages(CancellationToken ct) => billing.ListPackagesAsync(ct);

    [HttpGet("api/me/subscription")]
    public Task<SubscriptionDto> MySubscription(CancellationToken ct) => billing.GetMySubscriptionAsync(ct);

    [HttpGet("api/me/subscriptions")]
    public Task<PageResult<SubscriptionDto>> MySubscriptions([FromQuery] PageQuery page, CancellationToken ct) =>
        billing.ListMySubscriptionsAsync(page, ct);

    /// <summary>Tạo thanh toán; web chuyển người dùng tới redirectUrl của cổng (BR-AI-08).</summary>
    [HttpPost("api/billing/checkout")]
    public Task<CheckoutDto> Checkout(CheckoutRequest request, CancellationToken ct) => billing.CheckoutAsync(request, ct);

    /// <summary>Thanh toán lại giao dịch thất bại (UC-AI-05).</summary>
    [HttpPost("api/billing/payments/{id:guid}/retry")]
    public Task<CheckoutDto> Retry(Guid id, CancellationToken ct) => billing.RetryAsync(id, ct);

    [HttpGet("api/me/payments")]
    public Task<PageResult<PaymentDto>> MyPayments([FromQuery] PageQuery page, CancellationToken ct) =>
        billing.ListMyPaymentsAsync(page, ct);

    [HttpGet("api/me/payments/{id:guid}")]
    public Task<PaymentDto> MyPayment(Guid id, CancellationToken ct) => billing.GetMyPaymentAsync(id, ct);
}

/// <summary>
/// Cổng thanh toán báo kết quả (IPN). Không cần đăng nhập; lớp Business kiểm chữ ký.
/// Nhận JSON object hoặc form; định dạng cụ thể chốt khi chọn nhà cung cấp.
/// </summary>
[ApiController]
[AllowAnonymous]
public sealed class PaymentGatewayController(IBillingService billing) : ControllerBase
{
    [HttpPost("api/billing/gateway/ipn")]
    public async Task<GatewayAckDto> Ipn(CancellationToken ct)
    {
        Dictionary<string, string> fields;
        if (Request.HasFormContentType)
        {
            var form = await Request.ReadFormAsync(ct);
            fields = form.ToDictionary(f => f.Key, f => f.Value.ToString());
        }
        else
        {
            var json = await JsonSerializer.DeserializeAsync<Dictionary<string, JsonElement>>(Request.Body, cancellationToken: ct);
            fields = (json ?? []).ToDictionary(
                f => f.Key, f => f.Value.ValueKind == JsonValueKind.String ? f.Value.GetString()! : f.Value.GetRawText());
        }

        return await billing.HandleGatewayNotificationAsync(fields, ct);
    }
}

/// <summary>UC-AI-06 Cấu hình gói, đối soát, xác nhận hoàn tiền (BR-AI-13): chỉ Admin.</summary>
[ApiController]
[Route("api/admin")]
[Authorize(Policy = Policies.AdminOnly)]
public sealed class AdminBillingController(IAdminBillingService admin) : ControllerBase
{
    [HttpGet("packages")]
    public Task<IReadOnlyList<PackageDto>> Packages(CancellationToken ct) => admin.ListPackagesAsync(ct);

    /// <summary>Tạo gói, bắt buộc lý do (BR-ADM-15).</summary>
    [HttpPost("packages")]
    public Task<PackageDto> CreatePackage(CreatePackageRequest request, CancellationToken ct) =>
        admin.CreatePackageAsync(request, ct);

    /// <summary>Đổi số lượt AI áp dụng ngay cho người đang dùng (BR-AI-10).</summary>
    [HttpPatch("packages/{id:int}")]
    public Task<PackageDto> UpdatePackage(int id, UpdatePackageRequest request, CancellationToken ct) =>
        admin.UpdatePackageAsync(id, request, ct);

    /// <summary>Ngừng bán, bắt buộc lý do (BR-ADM-15).</summary>
    [HttpPost("packages/{id:int}/deactivate")]
    public Task<PackageDto> Deactivate(int id, SetPackageActiveRequest request, CancellationToken ct) =>
        admin.SetPackageActiveAsync(id, false, request, ct);

    /// <summary>Bán lại, bắt buộc lý do (BR-ADM-15).</summary>
    [HttpPost("packages/{id:int}/activate")]
    public Task<PackageDto> Activate(int id, SetPackageActiveRequest request, CancellationToken ct) =>
        admin.SetPackageActiveAsync(id, true, request, ct);

    [HttpGet("payments")]
    public Task<PageResult<AdminPaymentDto>> Payments([FromQuery] AdminPaymentsQuery query, CancellationToken ct) =>
        admin.ListPaymentsAsync(query, ct);

    /// <summary>Xác nhận đã hoàn tiền ngoài hệ thống; bắt buộc có lý do (BR-AI-13).</summary>
    [HttpPost("payments/{id:guid}/refund")]
    public Task<AdminPaymentDto> Refund(Guid id, RefundRequest request, CancellationToken ct) =>
        admin.ConfirmRefundAsync(id, request, ct);
}

/// <summary>Công cụ thử Billing, chỉ ở Development; môi trường khác trả 404.</summary>
[ApiController]
[Route("api/dev")]
public sealed class DevBillingController(IDevBillingTools tools, IWebHostEnvironment env) : ControllerBase
{
    /// <summary>Giả lập cổng báo kết quả cho một thanh toán; đi qua đúng đường xử lý IPN.</summary>
    [HttpPost("payments/{id:guid}/simulate")]
    [AllowAnonymous]
    public async Task<IActionResult> Simulate(Guid id, SimulatePaymentRequest request, CancellationToken ct) =>
        env.IsDevelopment() ? Ok(await tools.SimulateAsync(id, request, ct)) : NotFound();

    /// <summary>Gói trả phí đang dùng của tôi hết hạn ngay, rồi chạy việc đưa gói hết hạn về Free.</summary>
    [HttpPost("billing/expire-my-subscription")]
    [Authorize]
    public async Task<IActionResult> ExpireMine(CancellationToken ct) =>
        env.IsDevelopment() ? Ok(await tools.ExpireMySubscriptionNowAsync(ct)) : NotFound();
}
