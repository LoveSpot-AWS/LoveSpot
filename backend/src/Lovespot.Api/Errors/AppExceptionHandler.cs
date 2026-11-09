using FluentValidation;
using Lovespot.Business.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Lovespot.Api.Errors;

/// <summary>
/// Đổi lỗi nghiệp vụ và lỗi validation thành ProblemDetails (RFC 9457).
/// Mọi lỗi có thêm trường "code" để FE xử lý theo mã, không theo câu chữ.
/// Lỗi khác rơi về xử lý mặc định (500, không lộ chi tiết).
/// </summary>
public sealed class AppExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        ProblemDetails? details = exception switch
        {
            AppException app => ToProblem(app),
            ValidationException validation => new ValidationProblemDetails(
                validation.Errors
                    .GroupBy(e => e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray()))
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Dữ liệu không hợp lệ.",
                Extensions = { ["code"] = "VALIDATION_FAILED" },
            },
            _ => null,
        };

        if (details is null)
        {
            return false;
        }

        httpContext.Response.StatusCode = details.Status ?? StatusCodes.Status400BadRequest;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = details,
            Exception = exception,
        });
    }

    private static ProblemDetails ToProblem(AppException app)
    {
        var details = new ProblemDetails
        {
            Status = app.StatusCode,
            Title = app.Message,
            Extensions = { ["code"] = app.Code },
        };

        foreach (var (key, value) in app.Details ?? new Dictionary<string, object?>())
        {
            // Không để dữ liệu thêm đè các trường chuẩn của ProblemDetails (status, title...) hay "code".
            if (ReservedKeys.Contains(key))
            {
                throw new InvalidOperationException($"Dữ liệu thêm của lỗi {app.Code} dùng tên trường dành riêng \"{key}\".");
            }

            details.Extensions[key] = value;
        }

        return details;
    }

    private static readonly HashSet<string> ReservedKeys =
        new(["type", "title", "status", "detail", "instance", "code", "errors", "traceId"], StringComparer.OrdinalIgnoreCase);
}
