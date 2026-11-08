using System.Data.Common;
using Lovespot.DataAccess.Entities;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lovespot.DataAccess.Persistence;

/// <summary>
/// Cho biết ai đang thay đổi dữ liệu. DAL chỉ khai báo; lớp Business cài đặt từ người dùng hiện tại,
/// để DAL không phải biết gì về HTTP hay đăng nhập.
/// </summary>
public interface IAuditActorProvider
{
    (AuditActorType Type, Guid? Id) GetActor();

    /// <summary>Lý do của thao tác (ví dụ Admin xác nhận hoàn tiền), ghi vào audit_logs.reason; null khi không có.</summary>
    string? GetReason();
}

/// <summary>
/// Mỗi khi EF Core mở transaction, gán người thay đổi vào biến cục bộ của transaction:
/// lovespot.actor_type, lovespot.actor_id và lovespot.reason. Trigger nhật ký (db/sql/001_audit_logs.sql) đọc các biến này (BR-ADM-03).
/// Lưu ý: ExecuteUpdate/ExecuteDelete và SQL thô không tự mở transaction; hãy bọc chúng trong
/// Database.BeginTransactionAsync() để nhật ký có người thay đổi.
/// </summary>
public sealed class AuditActorInterceptor(IAuditActorProvider actorProvider) : DbTransactionInterceptor
{
    private const string Sql =
        "SELECT set_config('lovespot.actor_type', @actor_type, true), set_config('lovespot.actor_id', @actor_id, true), "
        + "set_config('lovespot.reason', @reason, true)";

    public override DbTransaction TransactionStarted(
        DbConnection connection, TransactionEndEventData eventData, DbTransaction result)
    {
        using var command = CreateCommand(connection, result);
        command.ExecuteNonQuery();
        return result;
    }

    public override async ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result,
        CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(connection, result);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return result;
    }

    private DbCommand CreateCommand(DbConnection connection, DbTransaction transaction)
    {
        var (type, id) = actorProvider.GetActor();

        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = Sql;

        var typeParam = command.CreateParameter();
        typeParam.ParameterName = "actor_type";
        typeParam.Value = Naming.ToSnakeCase(type.ToString());
        command.Parameters.Add(typeParam);

        var idParam = command.CreateParameter();
        idParam.ParameterName = "actor_id";
        idParam.Value = id?.ToString() ?? string.Empty;
        command.Parameters.Add(idParam);

        var reasonParam = command.CreateParameter();
        reasonParam.ParameterName = "reason";
        reasonParam.Value = actorProvider.GetReason() ?? string.Empty;
        command.Parameters.Add(reasonParam);

        return command;
    }
}
