using Amazon;
using Amazon.CognitoIdentityProvider;
using Amazon.CognitoIdentityProvider.Model;
using Amazon.Runtime;
using Lovespot.DataAccess.External;
using Microsoft.Extensions.Logging.Abstractions;

namespace Lovespot.UnitTests;

/// <summary>Bản Cognito của IIdentityAdmin: request gửi đúng pool, username, thuộc tính; lỗi của Cognito đổi đúng. Không gọi AWS.</summary>
public sealed class CognitoIdentityAdminTests
{
    private const string Pool = "ap-southeast-1_TestPool1";
    private const string Sub = "9a1b2c3d-0000-4000-8000-000000000001";

    /// <summary>Client giả: ghi lại request, trả kết quả hoặc ném lỗi đặt trước. Không có credential, không ra mạng.</summary>
    private sealed class FakeClient() : AmazonCognitoIdentityProviderClient(new AnonymousAWSCredentials(), RegionEndpoint.APSoutheast1)
    {
        public List<AmazonWebServiceRequest> Requests { get; } = [];
        public Exception? Throw { get; set; }
        public string ReturnedUsername { get; set; } = Sub;

        private T Record<T>(AmazonWebServiceRequest request, T response)
        {
            Requests.Add(request);
            return Throw is null ? response : throw Throw;
        }

        public override Task<AdminCreateUserResponse> AdminCreateUserAsync(AdminCreateUserRequest request, CancellationToken ct = default) =>
            Task.FromResult(Record(request, new AdminCreateUserResponse
            {
                User = new UserType { Username = ReturnedUsername, Attributes = [new AttributeType { Name = "sub", Value = Sub }] },
            }));

        public override Task<AdminDisableUserResponse> AdminDisableUserAsync(AdminDisableUserRequest request, CancellationToken ct = default) =>
            Task.FromResult(Record(request, new AdminDisableUserResponse()));

        public override Task<AdminEnableUserResponse> AdminEnableUserAsync(AdminEnableUserRequest request, CancellationToken ct = default) =>
            Task.FromResult(Record(request, new AdminEnableUserResponse()));

        public override Task<AdminDeleteUserResponse> AdminDeleteUserAsync(AdminDeleteUserRequest request, CancellationToken ct = default) =>
            Task.FromResult(Record(request, new AdminDeleteUserResponse()));
    }

    private static (CognitoIdentityAdmin Admin, FakeClient Client) Create()
    {
        var client = new FakeClient();
        return (new CognitoIdentityAdmin(client, new CognitoIdentityOptions { Region = "ap-southeast-1", UserPoolId = Pool },
            NullLogger<CognitoIdentityAdmin>.Instance), client);
    }

    /// <summary>BR-ADM-13: tạo tài khoản bằng email, Cognito gửi mật khẩu tạm qua email; trả về sub.</summary>
    [Fact]
    public async Task Create_user_sends_email_invitation_and_returns_sub()
    {
        var (admin, client) = Create();

        Assert.Equal(Sub, await admin.CreateUserAsync("staff@test.lovespot", "Nhân viên", CancellationToken.None));

        var request = Assert.IsType<AdminCreateUserRequest>(Assert.Single(client.Requests));
        Assert.Equal((Pool, "staff@test.lovespot"), (request.UserPoolId, request.Username));
        Assert.Equal(["EMAIL"], request.DesiredDeliveryMediums);
        Assert.Null(request.TemporaryPassword);
        Assert.Null(request.MessageAction);
        Assert.Equal(
            [("email", "staff@test.lovespot"), ("email_verified", "true")],
            request.UserAttributes.Select(a => (a.Name, a.Value)));
    }

    [Fact]
    public async Task Existing_email_maps_to_identity_user_exists()
    {
        var (admin, client) = Create();
        client.Throw = new UsernameExistsException("exists");

        await Assert.ThrowsAsync<IdentityUserExistsException>(() => admin.CreateUserAsync("a@test.lovespot", "A", CancellationToken.None));
    }

    /// <summary>Vô hiệu, mở lại, xóa gọi bằng sub trên đúng pool.</summary>
    [Fact]
    public async Task Disable_enable_delete_use_sub_as_username()
    {
        var (admin, client) = Create();

        await admin.DisableUserAsync(Sub, CancellationToken.None);
        await admin.EnableUserAsync(Sub, CancellationToken.None);
        await admin.DeleteUserAsync(Sub, CancellationToken.None);

        Assert.Collection(client.Requests,
            r => Assert.Equal((Pool, Sub), (((AdminDisableUserRequest)r).UserPoolId, ((AdminDisableUserRequest)r).Username)),
            r => Assert.Equal((Pool, Sub), (((AdminEnableUserRequest)r).UserPoolId, ((AdminEnableUserRequest)r).Username)),
            r => Assert.Equal((Pool, Sub), (((AdminDeleteUserRequest)r).UserPoolId, ((AdminDeleteUserRequest)r).Username)));
    }

    /// <summary>BR-ACC-09: tài khoản Cognito đã không còn thì xóa coi như xong; lỗi khác thì báo lên.</summary>
    [Fact]
    public async Task Delete_of_missing_user_is_ignored_but_other_errors_surface()
    {
        var (admin, client) = Create();
        client.Throw = new UserNotFoundException("gone");
        await admin.DeleteUserAsync(Sub, CancellationToken.None);

        client.Throw = new NotAuthorizedException("denied");
        await Assert.ThrowsAsync<NotAuthorizedException>(() => admin.DeleteUserAsync(Sub, CancellationToken.None));
    }
}
