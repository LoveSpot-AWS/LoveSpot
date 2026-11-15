using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Microsoft.Extensions.Logging;

namespace Lovespot.DataAccess.External;

/// <summary>Cấu hình Identity:Cognito (Identity:Admin = Cognito).</summary>
public sealed class CognitoIdentityOptions
{
    public const string Section = "Identity:Cognito";

    public string Region { get; init; } = string.Empty;
    public string UserPoolId { get; init; } = string.Empty;
}

/// <summary>
/// Quản trị tài khoản đăng nhập bằng Amazon Cognito (BR-ADM-13, BR-ACC-09; deploy/cognito-setup.md mục D). Credential lấy từ
/// role của máy EC2 qua IMDSv2 (chuỗi credential mặc định của AWS SDK), không có access key. Chỉ dùng 4 thao tác Admin*;
/// quyền IAM chỉ cấp đúng các thao tác này trên đúng user pool.
/// Pool đăng nhập bằng email nên username do Cognito sinh là UUID trùng "sub": các thao tác sau khi tạo gọi bằng sub.
/// </summary>
public sealed class CognitoIdentityAdmin(
    IAmazonCognitoIdentityProvider client, CognitoIdentityOptions options, ILogger<CognitoIdentityAdmin> logger) : IIdentityAdmin
{
    /// <summary>Cognito tự gửi mật khẩu tạm tới email (Staff đổi ở lần đăng nhập đầu). Email coi như đã xác minh vì Admin nhập.</summary>
    public async Task<string> CreateUserAsync(string email, string fullName, CancellationToken ct)
    {
        AdminCreateUserResponse response;
        try
        {
            response = await client.AdminCreateUserAsync(new AdminCreateUserRequest
            {
                UserPoolId = options.UserPoolId,
                Username = email,
                DesiredDeliveryMediums = ["EMAIL"],
                UserAttributes =
                [
                    new AttributeType { Name = "email", Value = email },
                    new AttributeType { Name = "email_verified", Value = "true" },
                ],
            }, ct);
        }
        catch (UsernameExistsException)
        {
            throw new IdentityUserExistsException("Email đã có tài khoản đăng nhập.");
        }

        var subject = response.User.Attributes?.FirstOrDefault(a => a.Name == "sub")?.Value
            ?? throw new InvalidOperationException("Cognito không trả về sub của tài khoản vừa tạo.");
        if (response.User.Username != subject)
        {
            // Pool không dùng email làm thuộc tính đăng nhập: các thao tác Admin* theo sub sẽ không tìm thấy user.
            logger.LogWarning("Username Cognito khác sub ({Subject}); cần đổi cách gọi Admin* (ListUsers)", subject);
        }

        return subject;
    }

    public Task DisableUserAsync(string subject, CancellationToken ct) =>
        client.AdminDisableUserAsync(new AdminDisableUserRequest { UserPoolId = options.UserPoolId, Username = subject }, ct);

    public Task EnableUserAsync(string subject, CancellationToken ct) =>
        client.AdminEnableUserAsync(new AdminEnableUserRequest { UserPoolId = options.UserPoolId, Username = subject }, ct);

    /// <summary>Không còn ở Cognito (đã xóa trước đó) thì coi như xong.</summary>
    public async Task DeleteUserAsync(string subject, CancellationToken ct)
    {
        try
        {
            await client.AdminDeleteUserAsync(new AdminDeleteUserRequest { UserPoolId = options.UserPoolId, Username = subject }, ct);
        }
        catch (UserNotFoundException)
        {
            logger.LogInformation("Tài khoản Cognito {Subject} không còn; bỏ qua", subject);
        }
    }
}
